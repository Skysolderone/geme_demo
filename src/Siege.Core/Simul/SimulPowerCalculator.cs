using System.Collections.Immutable;
using System.Numerics;
using Siege.Core.Board;
using Siege.Core.Scoring;

namespace Siege.Core.Simul;

/// <summary>
/// 新玩法（simul-unit-redesign D4）专属全整数 + <see cref="BigInteger"/> 势力计算器。
/// 保留「计分领地 + 全部整体军势之和」骨架，移除旧纯数值棋串加值（连珠/倍增/协同/旗手/铁链/哨兵/界碑），
/// 全面接入多子地图场域（交叉火廊、石城防线、三角圣域、生机林域、灵脉林阵、穿林伏击、铁壁阵线、星穹领域）。
/// </summary>
public static class SimulPowerCalculator
{
    /// <summary>按当前盘面、活形、名册与动态场域计算新玩法完整势力快照。</summary>
    public static SimulPowerSnapshot Compute(
        GameBoard board,
        LifeShapeReport life,
        IReadOnlyDictionary<PlayerId, PlayerStatus> roster,
        ScoringVersion scoring,
        SimulFieldMap? field = null)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(life);
        ArgumentNullException.ThrowIfNull(roster);
        ScoringVersions.RequireValid(scoring);

        SimulFieldMap resolvedField = field ?? SimulFieldMap.Compute(board);
        CoverageMap physicalCoverage = CoverageMap.Compute(board);

        // 1. 计算每名玩家有效覆盖目标集合
        var coveredByPlayer = new Dictionary<Coord, HashSet<PlayerId>>();
        var playerCovers = new Dictionary<PlayerId, HashSet<Coord>>();
        foreach (PlayerId p in roster.Keys)
        {
            playerCovers[p] = [];
        }

        foreach (Coord s in board.OccupiedCoords())
        {
            if (board[s].Occupant is not { } occ)
            {
                continue;
            }

            SimulUnitType unit = SimulUnitCodec.FromCarrier(occ.Type);
            if (!roster.ContainsKey(occ.Owner))
            {
                throw new SiegeRuleException($"盘面上出现名册外的玩家 {occ.Owner}。");
            }

            if (resolvedField.IsCoverageSuppressedAt(occ.Owner, s))
            {
                continue;
            }

            foreach (Coord target in EffectiveCoverTargets(board, resolvedField, occ.Owner, unit, s))
            {
                AddCover(coveredByPlayer, playerCovers, occ.Owner, target);
            }
        }

        // 交叉火廊内的空格（及廊内格）视作己方额外覆盖目标
        foreach (PlayerId p in roster.Keys)
        {
            foreach (Coord c in resolvedField.CrossfireExtraCoverageCells(p))
            {
                if (!resolvedField.IsBlockedByEnemySpiritForest(p, c))
                {
                    AddCover(coveredByPlayer, playerCovers, p, c);
                }
            }
        }

        // 2. 活形内部锁定格
        var lockedOwner = new SortedDictionary<Coord, PlayerId>();
        foreach (EyeSpace space in life.EyeSpaces)
        {
            if (!life.IsProtected(space))
            {
                continue;
            }

            foreach (Coord c in space.Cells)
            {
                lockedOwner[c] = space.Owner;
            }
        }

        // 3. 逐玩家推导出占领地、计分领地、星穹领地奖励与整体军势
        ImmutableArray<Group> groups = SimulCaptureResolver.EffectiveGroups(board, resolvedField);
        var playerPowerList = ImmutableArray.CreateBuilder<PlayerPower>(roster.Count);
        var simulPlayers = ImmutableArray.CreateBuilder<SimulPlayerPower>(roster.Count);

        foreach (PlayerId p in roster.Keys.Order())
        {
            PlayerStatus status = roster[p];
            var exclusive = new SortedSet<Coord>();

            foreach (Coord c in playerCovers[p])
            {
                if (board.Map.IsPlayable(c)
                    && board[c].Occupant is null
                    && coveredByPlayer.TryGetValue(c, out HashSet<PlayerId>? coverers)
                    && coverers.Count == 1)
                {
                    exclusive.Add(c);
                }
            }

            // 石城防线空中间格直接归己方独占
            foreach (Coord c in resolvedField.BastionClaimedCells(p))
            {
                if (board.Map.IsPlayable(c) && board[c].Occupant is null)
                {
                    exclusive.Add(c);
                }
            }

            // 三角圣域内的中立可落子空格归己方独占
            foreach (Coord c in resolvedField.SanctuaryCells(p))
            {
                if (board.Map.IsPlayable(c)
                    && board[c].Occupant is null
                    && (!coveredByPlayer.TryGetValue(c, out HashSet<PlayerId>? coverers) || coverers.Count == 0))
                {
                    exclusive.Add(c);
                }
            }

            // 扣除别人活形内部格，并上本人活形内部格
            var territory = new SortedSet<Coord>();
            foreach (Coord c in exclusive)
            {
                if (!lockedOwner.TryGetValue(c, out PlayerId lo) || lo == p)
                {
                    territory.Add(c);
                }
            }

            ImmutableArray<Coord> locked = [.. lockedOwner.Where(kv => kv.Value == p).Select(kv => kv.Key)];
            territory.UnionWith(locked);

            ImmutableArray<Coord> territoryArr = [.. territory];
            ImmutableArray<Coord> scored =
            [
                .. territoryArr.Where(c =>
                    PowerCalculator.ScoresTerritory(board.Map, c) || resolvedField.IsInVerdantGrove(p, c)),
            ];

            int domainBonus = 0;
            foreach (Coord c in scored)
            {
                domainBonus += resolvedField.DomainTerritoryBonusAt(p, c);
            }

            var groupPowers = ImmutableArray.CreateBuilder<GroupPower>();
            BigInteger groupTotal = BigInteger.Zero;
            foreach (Group g in groups)
            {
                if (g.Owner != p)
                {
                    continue;
                }

                GroupPower gp = EvaluateGroup(board, resolvedField, g, scoring);
                groupPowers.Add(gp);
                groupTotal += gp.Power;
            }

            ImmutableArray<GroupPower> groupPowerArr = groupPowers.ToImmutable();
            // Base 保持未施加新玩法活形/场域领地修正前的物理基线（供活形与投影对照）
            ImmutableArray<Coord> rawExclusive = physicalCoverage.ExclusiveCellsOf(p);
            ImmutableArray<Coord> rawScored = [.. rawExclusive.Where(c => PowerCalculator.ScoresTerritory(board.Map, c))];
            BigInteger rawTotal = rawScored.Length + groupTotal;
            var basePlayerPower = new PlayerPower(p, status, rawExclusive, rawScored, groupPowerArr, rawTotal);

            playerPowerList.Add(basePlayerPower);
            simulPlayers.Add(new SimulPlayerPower(p, status, territoryArr, scored, locked, groupTotal, basePlayerPower)
            {
                DomainTerritoryBonus = domainBonus,
            });
        }

        ImmutableArray<PlayerPower> basePlayers = playerPowerList.ToImmutable();
        var baseSnapshot = new PowerSnapshot(physicalCoverage, basePlayers, PowerCalculator.Rank(basePlayers));
        return new SimulPowerSnapshot(baseSnapshot, simulPlayers.ToImmutable());
    }

    private static GroupPower EvaluateGroup(
        GameBoard board,
        SimulFieldMap field,
        Group group,
        ScoringVersion scoring)
    {
        int baseTotal = 0;
        int rawBaseSum = 0;
        int highGround = 0;
        bool inSanctuary = false;

        foreach (Coord stone in group.Stones)
        {
            SimulUnitType unit = SimulUnitCodec.FromCarrier(board[stone].Occupant!.Value.Type);
            int unitBase = SimulUnitCatalog.BaseScorePower(unit);
            rawBaseSum += unitBase;
            int eff = Math.Max(0, unitBase + TerrainEffects.ModifierAt(board.Map, stone) + field.UnitScoreBonus(group.Owner, stone));
            baseTotal += eff;

            if (field.IsInSanctuary(group.Owner, stone))
            {
                inSanctuary = true;
            }

            if (!field.IsCoverageSuppressedAt(group.Owner, stone))
            {
                int myHeight = board.Map.HeightAt(stone);
                foreach (Coord target in EffectiveCoverTargets(board, field, group.Owner, unit, stone))
                {
                    if (board[target].Occupant is { } enemy
                        && enemy.Owner != group.Owner
                        && board.Map.HeightAt(target) < myHeight)
                    {
                        highGround++;
                        break;
                    }
                }
            }
        }

        int formationTier = FormationTiers.TierOf(scoring, group.Size);
        int sanctuaryExponent = inSanctuary ? 1 : 0;
        BigInteger power = PowerCalculator.GroupPowerOf(baseTotal, highGround, multiplierCount: 0, formationTier, sanctuaryExponent);

        return new GroupPower(
            group.Owner,
            group.Stones,
            baseTotal,
            LineBonus: 0,
            SynergyBonus: 0,
            highGround,
            BannerBonus: 0,
            ChainBonus: 0,
            SentryBonus: 0,
            BoundaryBonus: 0,
            MultiplierCount: 0,
            power)
        {
            FormationTier = formationTier,
            RelicExponent = sanctuaryExponent,
            TerrainBonus = baseTotal - rawBaseSum,
        };
    }

    private static IEnumerable<Coord> EffectiveCoverTargets(
        GameBoard board,
        SimulFieldMap field,
        PlayerId owner,
        SimulUnitType unit,
        Coord source)
    {
        bool farReach = field.HasFarReach(board, owner, source);
        bool ambush = field.HasForestAmbush(owner, source);

        // 织地师无视沼泽/岩石禁覆盖限制，穿林伏击允许穿透林地；几何判定经 GameBoard.SimulCoverTargets 唯一实现。
        ImmutableArray<Coord> targets = board.SimulCoverTargets(
            source,
            farReach,
            ignoreSourceSurface: unit == SimulUnitType.Geomancer,
            includeForest: ambush);

        int sourceHeight = board.Map.HeightAt(source);
        foreach (Coord target in targets)
        {
            if (field.IsBlockedByEnemySpiritForest(owner, target))
            {
                continue;
            }

            if (field.IsProtectedFromFarOrCliffByOther(owner, target))
            {
                bool isFar = Math.Abs(target.X - source.X) + Math.Abs(target.Y - source.Y) > 1;
                bool isCliffDrop = sourceHeight - board.Map.HeightAt(target) >= TerrainData.CliffDrop;
                if (isFar || isCliffDrop)
                {
                    continue;
                }
            }

            yield return target;
        }
    }

    private static void AddCover(
        Dictionary<Coord, HashSet<PlayerId>> coveredByPlayer,
        Dictionary<PlayerId, HashSet<Coord>> playerCovers,
        PlayerId owner,
        Coord target)
    {
        if (!coveredByPlayer.TryGetValue(target, out HashSet<PlayerId>? set))
        {
            set = [];
            coveredByPlayer[target] = set;
        }

        set.Add(owner);
        playerCovers[owner].Add(target);
    }
}
