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
    /// <summary>仅计算单一目标玩家的新玩法总势力（AI 推演专用，采用扁平位掩码跳过无关玩家字典/集合分配，数值与 <see cref="Compute"/> 逐项一致）。</summary>
    internal static BigInteger ComputeTotalFor(
        GameBoard board,
        LifeShapeReport life,
        PlayerId target,
        IReadOnlyDictionary<PlayerId, PlayerStatus> roster,
        ScoringVersion scoring,
        SimulFieldMap? field = null,
        ImmutableArray<Group>? cachedGroups = null)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(life);
        ArgumentNullException.ThrowIfNull(roster);
        ScoringVersions.RequireValid(scoring);

        foreach (PlayerId p in roster.Keys)
        {
            if (p.Value < 0 || p.Value >= 28)
            {
                return Compute(board, life, roster, scoring, field).Of(target).Total;
            }
        }

        if (target.Value < 0 || target.Value >= 28 || !roster.ContainsKey(target))
        {
            return Compute(board, life, roster, scoring, field).Of(target).Total;
        }

        SimulFieldMap resolvedField = field ?? SimulFieldMap.Compute(board);
        int width = board.Width;
        int size = width * board.Height;
        var coverMask = new int[size];
        var targetCovers = new List<Coord>();

        foreach (Coord s in board.OccupiedCoords())
        {
            if (board.OccupantAt(s) is not { } occ)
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

            int bit = 1 << occ.Owner.Value;
            bool isTarget = occ.Owner == target;
            int sourceHeight = board.Map.HeightAt(s);
            ImmutableArray<Coord> raw = RawReachCells(board, resolvedField, occ.Owner, unit, s);
            foreach (Coord t in raw)
            {
                if (!IsReachTargetAllowed(board, resolvedField, occ.Owner, s, sourceHeight, t))
                {
                    continue;
                }

                coverMask[(t.Y * width) + t.X] |= bit;
                if (isTarget)
                {
                    targetCovers.Add(t);
                }
            }
        }

        foreach (PlayerId p in roster.Keys)
        {
            int bit = 1 << p.Value;
            bool isTarget = p == target;
            foreach (Coord c in resolvedField.CrossfireExtraCoverageCells(p))
            {
                if (!resolvedField.IsBlockedByEnemySpiritForest(p, c))
                {
                    coverMask[(c.Y * width) + c.X] |= bit;
                    if (isTarget)
                    {
                        targetCovers.Add(c);
                    }
                }
            }
        }

        int[]? lockedOwner = null;
        bool hasProtectedEyes = false;
        foreach (EyeSpace space in life.EyeSpaces)
        {
            if (!life.IsProtected(space))
            {
                continue;
            }

            if (!hasProtectedEyes)
            {
                lockedOwner = new int[size];
                hasProtectedEyes = true;
            }

            int encoded = space.Owner.Value + 1;
            foreach (Coord c in space.Cells)
            {
                lockedOwner![(c.Y * width) + c.X] = encoded;
            }
        }

        const int CountedBit = 1 << 30;
        const int MaskBits = (1 << 28) - 1;
        int targetBit = 1 << target.Value;
        int targetLockedVal = target.Value + 1;
        long territoryScore = 0;

        void TryScoreCell(Coord c, int idx)
        {
            int cur = coverMask[idx];
            if ((cur & CountedBit) != 0)
            {
                return;
            }

            coverMask[idx] = cur | CountedBit;
            bool scores = PowerCalculator.ScoresTerritory(board.Map, c)
                || (board.Map.IsLand(c) && !PowerCalculator.ScoresTerritory(board.Map, c) && resolvedField.IsInVerdantGrove(target, c));
            if (scores)
            {
                territoryScore += 1 + resolvedField.DomainTerritoryBonusAt(target, c);
            }
        }

        for (int i = 0; i < targetCovers.Count; i++)
        {
            Coord c = targetCovers[i];
            int idx = (c.Y * width) + c.X;
            if ((coverMask[idx] & MaskBits) == targetBit
                && board.Map.IsPlayable(c)
                && board.OccupantAt(c) is null
                && (lockedOwner is null || lockedOwner[idx] == 0 || lockedOwner[idx] == targetLockedVal))
            {
                TryScoreCell(c, idx);
            }
        }

        foreach (Coord c in resolvedField.BastionClaimedCells(target))
        {
            int idx = (c.Y * width) + c.X;
            if (board.Map.IsLand(c)
                && board.OccupantAt(c) is null
                && (lockedOwner is null || lockedOwner[idx] == 0 || lockedOwner[idx] == targetLockedVal))
            {
                TryScoreCell(c, idx);
            }
        }

        foreach (Coord c in resolvedField.SanctuaryCells(target))
        {
            int idx = (c.Y * width) + c.X;
            if (board.Map.IsLand(c)
                && board.OccupantAt(c) is null
                && (coverMask[idx] & MaskBits) == 0
                && (lockedOwner is null || lockedOwner[idx] == 0 || lockedOwner[idx] == targetLockedVal))
            {
                TryScoreCell(c, idx);
            }
        }

        if (hasProtectedEyes)
        {
            foreach (EyeSpace space in life.EyeSpaces)
            {
                if (space.Owner != target || !life.IsProtected(space))
                {
                    continue;
                }

                foreach (Coord c in space.Cells)
                {
                    int idx = (c.Y * width) + c.X;
                    if (lockedOwner![idx] == targetLockedVal)
                    {
                        TryScoreCell(c, idx);
                    }
                }
            }
        }

        ImmutableArray<Group> groups = cachedGroups ?? SimulCaptureResolver.EffectiveGroups(board, resolvedField);
        BigInteger groupTotal = BigInteger.Zero;
        foreach (Group g in groups)
        {
            if (g.Owner == target)
            {
                groupTotal += EvaluateGroupCore(board, resolvedField, g, scoring).Power;
            }
        }

        return territoryScore + groupTotal;
    }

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
        (Dictionary<Coord, HashSet<PlayerId>> coveredByPlayer, Dictionary<PlayerId, HashSet<Coord>> playerCovers) =
            CollectCoverage(board, roster, resolvedField);
        SortedDictionary<Coord, PlayerId> lockedOwner = CollectLockedOwners(life);
        ImmutableArray<Group> groups = SimulCaptureResolver.EffectiveGroups(board, resolvedField);

        var playerPowerList = ImmutableArray.CreateBuilder<PlayerPower>(roster.Count);
        var simulPlayers = ImmutableArray.CreateBuilder<SimulPlayerPower>(roster.Count);
        foreach (PlayerId p in roster.Keys.Order())
        {
            (SimulPlayerPower simulPower, PlayerPower basePower) = EvaluatePlayer(
                board,
                resolvedField,
                p,
                roster[p],
                coveredByPlayer,
                playerCovers[p],
                lockedOwner,
                groups,
                scoring);
            playerPowerList.Add(basePower);
            simulPlayers.Add(simulPower);
        }

        ImmutableArray<PlayerPower> basePlayers = playerPowerList.ToImmutable();
        var baseSnapshot = new PowerSnapshot(physicalCoverage, basePlayers, PowerCalculator.Rank(basePlayers));
        return new SimulPowerSnapshot(baseSnapshot, simulPlayers.ToImmutable());
    }

    private static (Dictionary<Coord, HashSet<PlayerId>> CoveredByPlayer, Dictionary<PlayerId, HashSet<Coord>> PlayerCovers) CollectCoverage(
        GameBoard board,
        IReadOnlyDictionary<PlayerId, PlayerStatus> roster,
        SimulFieldMap resolvedField)
    {
        var coveredByPlayer = new Dictionary<Coord, HashSet<PlayerId>>();
        var playerCovers = new Dictionary<PlayerId, HashSet<Coord>>(roster.Count);
        foreach (PlayerId p in roster.Keys)
        {
            playerCovers[p] = [];
        }

        foreach (Coord s in board.OccupiedCoords())
        {
            if (board.OccupantAt(s) is not { } occ)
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

            int sourceHeight = board.Map.HeightAt(s);
            ImmutableArray<Coord> raw = RawReachCells(board, resolvedField, occ.Owner, unit, s);
            foreach (Coord target in raw)
            {
                if (IsReachTargetAllowed(board, resolvedField, occ.Owner, s, sourceHeight, target))
                {
                    AddCover(coveredByPlayer, playerCovers, occ.Owner, target);
                }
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

        return (coveredByPlayer, playerCovers);
    }

    private static SortedDictionary<Coord, PlayerId> CollectLockedOwners(LifeShapeReport life)
    {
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

        return lockedOwner;
    }

    private static (SimulPlayerPower Simul, PlayerPower Base) EvaluatePlayer(
        GameBoard board,
        SimulFieldMap resolvedField,
        PlayerId p,
        PlayerStatus status,
        Dictionary<Coord, HashSet<PlayerId>> coveredByPlayer,
        HashSet<Coord> pCovers,
        SortedDictionary<Coord, PlayerId> lockedOwner,
        ImmutableArray<Group> groups,
        ScoringVersion scoring)
    {
        var exclusive = new SortedSet<Coord>();
        foreach (Coord c in pCovers)
        {
            if (board.Map.IsPlayable(c)
                && board[c].Occupant is null
                && coveredByPlayer.TryGetValue(c, out HashSet<PlayerId>? coverers)
                && coverers.Count == 1)
            {
                exclusive.Add(c);
            }
        }

        ImmutableArray<Coord> rawExclusive = [.. exclusive];

        // 石城防线空中间格直接归己方独占
        foreach (Coord c in resolvedField.BastionClaimedCells(p))
        {
            if (board.Map.IsLand(c) && board[c].Occupant is null)
            {
                exclusive.Add(c);
            }
        }

        // 三角圣域内的中立可落子空格归己方独占
        foreach (Coord c in resolvedField.SanctuaryCells(p))
        {
            if (board.Map.IsLand(c)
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
                PowerCalculator.ScoresTerritory(board.Map, c)
                || (board.Map.IsLand(c) && !PowerCalculator.ScoresTerritory(board.Map, c) && resolvedField.IsInVerdantGrove(p, c))),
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
        ImmutableArray<Coord> rawScored = [.. rawExclusive.Where(c => PowerCalculator.ScoresTerritory(board.Map, c))];
        BigInteger rawTotal = rawScored.Length + groupTotal;
        var basePlayerPower = new PlayerPower(p, status, rawExclusive, rawScored, groupPowerArr, rawTotal);

        var simulPlayerPower = new SimulPlayerPower(p, status, territoryArr, scored, locked, groupTotal, basePlayerPower)
        {
            DomainTerritoryBonus = domainBonus,
        };
        return (simulPlayerPower, basePlayerPower);
    }

    private static GroupPower EvaluateGroup(
        GameBoard board,
        SimulFieldMap field,
        Group group,
        ScoringVersion scoring)
    {
        (int baseTotal, int rawBaseSum, int highGround, int formationTier, int sanctuaryExponent, BigInteger power) =
            EvaluateGroupCore(board, field, group, scoring);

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

    private static (int BaseTotal, int RawBaseSum, int HighGround, int FormationTier, int SanctuaryExponent, BigInteger Power) EvaluateGroupCore(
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
            SimulUnitType unit = SimulUnitCodec.FromCarrier(board.OccupantAt(stone)!.Value.Type);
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
                ImmutableArray<Coord> raw = RawReachCells(board, field, group.Owner, unit, stone);
                foreach (Coord target in raw)
                {
                    if (!IsReachTargetAllowed(board, field, group.Owner, stone, myHeight, target))
                    {
                        continue;
                    }

                    if (board.OccupantAt(target) is { } enemy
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
        return (baseTotal, rawBaseSum, highGround, formationTier, sanctuaryExponent, power);
    }

    private static ImmutableArray<Coord> RawReachCells(
        GameBoard board,
        SimulFieldMap field,
        PlayerId owner,
        SimulUnitType unit,
        Coord source)
    {
        bool farReach = field.HasFarReach(board, owner, source);
        bool ambush = field.HasForestAmbush(owner, source);
        bool ignoreSourceSuppression = unit == SimulUnitType.Geomancer;

        return (!farReach && !ignoreSourceSuppression && !ambush)
            ? board.BaseReach(source)
            : Adjacency.SimulReach(board.Map, source, farReach, ignoreSourceSuppression, ambush);
    }

    private static bool IsReachTargetAllowed(
        GameBoard board,
        SimulFieldMap field,
        PlayerId owner,
        Coord source,
        int sourceHeight,
        Coord target)
    {
        if (field.IsBlockedByEnemySpiritForest(owner, target))
        {
            return false;
        }

        if (field.IsProtectedFromFarOrCliffByOther(owner, target))
        {
            bool isFar = Math.Abs(target.X - source.X) + Math.Abs(target.Y - source.Y) > 1;
            bool isCliffDrop = sourceHeight - board.Map.HeightAt(target) >= TerrainData.CliffDrop;
            if (isFar || isCliffDrop)
            {
                return false;
            }
        }

        return true;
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
