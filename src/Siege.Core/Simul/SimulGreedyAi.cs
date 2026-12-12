using System.Collections.Immutable;
using System.Numerics;
using Siege.Core.Batch;
using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Core.Recruit;
using Siege.Core.Scoring;

namespace Siege.Core.Simul;

/// <summary>一名 AI 玩家一个回合的决策结果（供日志）：征召选取的类型、提交的批次、评价过的候选格数与"只有自己落下"时的预期势力增量。</summary>
public sealed record SimulAiDecision(
    PlayerId Player,
    ImmutableArray<PieceType> Recruited,
    ImmutableArray<Placement> Placements,
    int Evaluated,
    BigInteger ExpectedGain)
{
    /// <summary>本回合准备阶段做的信物换装（simul-b J6，按先后；"#编号→槽 n" / "#编号↔槽 a,b"）。</summary>
    public ImmutableArray<string> RelicMoves { get; init; } = [];
}

/// <summary>
/// 新玩法的最简贪心 AI（simul-a G6 / design J4）。只读三样东西：公开视图（回合开始盘面 S0、活形、势力、名册）、本人的准备句柄（手牌、征召面板、
/// 可部署格与校验）、对局计分版本；<b>不读</b>任何人的暂放，<b>不消费</b>任何随机。合法性只经句柄（<see cref="SimulPrep.Check"/>）判定，提交也走句柄。
/// </summary>
/// <remarks>
/// <para>simul-b（J6）：征召之前先装槽——按"军旗 &gt; 号令 &gt; 战鼓 &gt; 望台 &gt; 百变"把持有列表里的信物装进空槽，满了就替换优先级更低的；
/// 稀有件优先放安全槽（槽 0、1）。部署上限读句柄（<see cref="SimulPrep.DeployLimit"/>，含生效号令）。
/// 选点时给中立信物的来源格一个固定加分 <see cref="UncalibratedRelicCellBonus"/>（只为让 AI 会去抢信物，数值未校准、只记录不调）。</para>
/// <para>三步：① 征召——按基础战力从高到低（同值按面板下标）选满免费选取数；② 选点——逐枚贪心：对每个候选格推演"只有自己落下"
/// （<see cref="SimulRules.ProjectAlone"/>）后的新玩法势力，取增量最大且校验通过的格，再在该格上比较手里各类型的增量取最大者；增量 ≤ 0 即停；③ 提交。</para>
/// <para>候选格：可部署格中与任一单位切比雪夫距离 ≤ <see cref="CandidateReach"/> 的格；盘面附近没有单位时取全部可部署格。并列一律按坐标字典序、类型枚举序打破。</para>
/// <para>不带地形改造、不考虑冲突与别人的部署。强度与权重问题只记录不修（"AI 放最后"）。</para>
/// </remarks>
public static class SimulGreedyAi
{
    /// <summary>候选格预筛的半径（切比雪夫距离）。</summary>
    public const int CandidateReach = 2;

    /// <summary>选点时中立信物来源格的固定加分（势力单位），<b>未校准的初值 2</b>（simul-b J6：只记录，不调）。</summary>
    public const int UncalibratedRelicCellBonus = 2;

    /// <summary>选点时多子地图效果与自动改地的新玩法未校准启发式引导加分。</summary>
    public const int UncalibratedLineEffectBonus = 2;
    public const int UncalibratedSanctuaryBonus = 4;
    public const int UncalibratedComboBonus = 2;
    public const int UncalibratedAuraBonus = 3;
    public const int UncalibratedTerraformBonus = 2;

    /// <summary>装槽优先级（J6）：军旗 &gt; 号令 &gt; 战鼓 &gt; 望台 &gt; 百变。数小者优先。</summary>
    internal static int EquipPriority(RelicKind kind) => kind switch
    {
        RelicKind.Banner => 0,
        RelicKind.Command => 1,
        RelicKind.WarDrum => 2,
        RelicKind.Watchtower => 3,
        RelicKind.Chameleon => 4,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "未知信物种类。"),
    };

    /// <summary>为 <paramref name="prep"/> 的玩家做完本回合的征召、暂放并提交，返回决策记录。</summary>
    public static SimulAiDecision Play(SimulPublicView view, SimulPrep prep)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(prep);
        if (view.Phase != SimulPhase.InProgress)
        {
            throw new SiegeRuleException($"对局阶段为 {view.Phase}，AI 无从决策。");
        }

        if (prep.IsSubmitted)
        {
            throw new SiegeRuleException($"玩家 {prep.Player} 本回合已提交。");
        }

        PlayerId me = prep.Player;
        ImmutableArray<string> moves = EquipRelics(prep);
        ImmutableArray<PieceType> recruited = Recruit(prep);

        GameBoard s0 = view.Board;
        IReadOnlyDictionary<PlayerId, PlayerStatus> roster = view.Seats.ToImmutableSortedDictionary(s => s.Player, s => s.Status);
        ImmutableArray<Coord> deployable = prep.DeployableCells();
        ImmutableHashSet<Coord> deployableSet = [.. deployable];
        ImmutableHashSet<Coord> relicCells = [.. view.Relics.OnMap.Where(r => r.Holder is null).Select(r => r.Cell).Where(deployableSet.Contains)];
        int birthZone = deployable.Length > 0 && s0.Map.BirthBoardAt(deployable[0]) is { } z
            ? z
            : (s0.Map.BirthBoardAt(s0.Map.CentralEntrance) ?? 0);
        int baseFieldBonus = FieldBonusOf(view.Field ?? SimulFieldMap.Compute(s0), me);

        ImmutableArray<Coord> candidates = [.. Candidates(s0, deployable, deployableSet, me).Union(relicCells).Order()];
        int limit = prep.DeployLimit;
        prep.Clear();

        BigInteger start = view.Power is not null
            ? view.Power.Of(me).Total
            : PowerAfter(view, roster, me, [], birthZone, baseFieldBonus);
        BigInteger current = start;
        int evaluated = 0;
        while (prep.Placements.Length < limit)
        {
            Dictionary<PieceType, int> stock = Remaining(prep);
            if (stock.Count == 0)
            {
                break;
            }

            // 代表类型：剩余最多的类型（同数按枚举序）。先全量扫描候选格，再对手里其他单位定向探测可能成阵/改地的格。
            PieceType probe = stock.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key).First().Key;
            ImmutableArray<Placement> staged = prep.Placements;
            var probed = new Dictionary<(Coord Cell, PieceType Type), BigInteger>();
            var scored = new List<(Coord Cell, PieceType Type, BigInteger Gain)>();

            void EvaluateCandidate(Coord c, PieceType t)
            {
                if (!probed.ContainsKey((c, t)))
                {
                    BigInteger bonus = relicCells.Contains(c)
                        ? (BigInteger)UncalibratedRelicCellBonus + (current / 2)
                        : BigInteger.Zero;
                    BigInteger gain = PowerAfter(view, roster, me, [.. staged, new Placement(c, t)], birthZone, baseFieldBonus) - current + bonus;
                    probed[(c, t)] = gain;
                    scored.Add((c, t, gain));
                    evaluated++;
                }
            }

            foreach (Coord c in candidates)
            {
                if (staged.Any(p => p.Coord == c))
                {
                    continue;
                }

                EvaluateCandidate(c, probe);
            }

            if (stock.Count > 1)
            {
                List<(Coord Coord, SimulUnitType Type)> friendlyAnchors = CollectFriendlyAnchors(s0, me, staged);
                if (friendlyAnchors.Count > 0)
                {
                    foreach (PieceType type in stock.Keys.Order())
                    {
                        if (type == probe)
                        {
                            continue;
                        }

                        SimulUnitType targetUnit = SimulUnitCodec.FromCarrier(type);
                        foreach ((Coord c, PieceType t) in CollectSynergyProbes(s0, deployable, staged, friendlyAnchors, type, targetUnit))
                        {
                            EvaluateCandidate(c, t);
                        }
                    }
                }
            }

            (Coord Cell, PieceType Type)? chosen = null;
            foreach ((Coord cell, PieceType type, BigInteger gain) in scored
                .OrderByDescending(s => s.Gain)
                .ThenBy(s => s.Cell)
                .ThenBy(s => s.Type))
            {
                if (gain <= BigInteger.Zero)
                {
                    break;
                }

                prep.Stage(cell, type);
                if (prep.Check().IsValid)
                {
                    chosen = (cell, type);
                    break;
                }

                prep.Unstage(cell);
            }

            if (chosen is not { } picked)
            {
                break;
            }

            // 在选定格上补比尚未测过的手里其余类型（同增量按枚举序）。
            PieceType best = picked.Type;
            BigInteger bestScore = PowerAfter(view, roster, me, prep.Placements, birthZone, baseFieldBonus);
            foreach (PieceType type in stock.Keys.Order())
            {
                if (type == picked.Type)
                {
                    continue;
                }

                prep.ChangeType(picked.Cell, type);
                BigInteger score = prep.Check().IsValid
                    ? PowerAfter(view, roster, me, prep.Placements, birthZone, baseFieldBonus)
                    : BigInteger.MinusOne;
                evaluated++;
                if (score > bestScore || (score == bestScore && type < best))
                {
                    best = type;
                    bestScore = score;
                }
            }

            prep.ChangeType(picked.Cell, best);
            current = bestScore;
        }

        ImmutableArray<Placement> placements = prep.Placements;
        SimulBatchCheck check = prep.Submit();
        if (!check.IsValid)
        {
            throw new SiegeRuleException($"AI {me} 的批次未通过校验：{check.FirstReason}");
        }

        BigInteger expectedGain = current > start ? current - start : BigInteger.Zero;
        return new SimulAiDecision(me, recruited, placements, evaluated, expectedGain) { RelicMoves = moves };
    }

    /// <summary>
    /// 装槽（J6，最简）：持有列表里的信物按优先级（<see cref="EquipPriority"/>，同级按编号）逐件处理——有空槽就装进空槽，没有就替换已装件里优先级最低、且比它低的那件
    /// （被替换的回到列表）；之后把稀有件换进安全槽（与安全槽里的普通件或空位交换）。不消费随机；只经句柄操作。
    /// 空槽的选择：稀有件先安全槽，普通件先风险槽（槽 2 起，含临时槽）再安全槽。
    /// </summary>
    internal static ImmutableArray<string> EquipRelics(SimulPrep prep)
    {
        var moves = ImmutableArray.CreateBuilder<string>();
        for (int guard = 0; guard < 64; guard++)
        {
            SimulLoadoutView loadout = prep.Loadout;
            SimulHeldRelic? next = loadout.Held
                .Where(h => h.Slot is null)
                .OrderBy(h => EquipPriority(h.Kind)).ThenBy(h => h.Id)
                .FirstOrDefault(h => TargetSlot(loadout, h) is not null);
            if (next is null)
            {
                break;
            }

            int slot = TargetSlot(loadout, next)!.Value;
            prep.Equip(next.Id, slot);
            moves.Add($"#{next.Id}{next.Kind.DisplayName()}→槽{slot + 1}");
        }

        for (int guard = 0; guard < SimulRelicRules.SafeSlots; guard++)
        {
            SimulLoadoutView loadout = prep.Loadout;
            SimulHeldRelic? rare = loadout.Held
                .Where(h => h.Slot is int s && !SimulRelicRules.IsSafeSlot(s) && RelicKinds.TierOf(h.Kind) == RelicTier.Rare)
                .OrderBy(h => h.Slot).FirstOrDefault();
            SimulSlotView? safe = loadout.Slots.Where(s => s.IsSafe)
                .FirstOrDefault(s => s.RelicId is not { } id || RelicKinds.TierOf(loadout.Relic(id).Kind) != RelicTier.Rare);
            if (rare is null || safe is null)
            {
                break;
            }

            prep.SwapSlots(rare.Slot!.Value, safe.Index);
            moves.Add($"#{rare.Id}{rare.Kind.DisplayName()}↔槽{rare.Slot.Value + 1},{safe.Index + 1}");
        }

        return moves.ToImmutable();
    }

    /// <summary>某件列表里的信物该装到哪个槽：有空槽取空槽（稀有先安全槽，普通先风险槽）；否则取已装件里优先级最低（同级编号最大）且比它低的那件所在槽；都没有为 <c>null</c>。</summary>
    private static int? TargetSlot(SimulLoadoutView loadout, SimulHeldRelic relic)
    {
        bool rare = RelicKinds.TierOf(relic.Kind) == RelicTier.Rare;
        SimulSlotView? empty = loadout.Slots.Where(s => s.RelicId is null)
            .OrderBy(s => s.IsSafe == rare ? 0 : 1).ThenBy(s => s.Index).FirstOrDefault();
        if (empty is not null)
        {
            return empty.Index;
        }

        SimulHeldRelic? worst = loadout.Held.Where(h => h.Slot is not null)
            .OrderByDescending(h => EquipPriority(h.Kind)).ThenByDescending(h => h.Id).FirstOrDefault();
        return worst is not null && EquipPriority(worst.Kind) > EquipPriority(relic.Kind) ? worst.Slot : null;
    }

    /// <summary>征召：按品质档位从高到低、同档再按冲突基础战力与基础军势从高到低（同值按面板下标）选取可选候选，选满免费选取数为止。</summary>
    private static ImmutableArray<PieceType> Recruit(SimulPrep prep)
    {
        RecruitPanelView panel = prep.HandPhase == TurnPhase.Recruit ? prep.Panel() : prep.EnterRecruit();
        var picked = ImmutableArray.CreateBuilder<PieceType>();
        foreach (RecruitCandidateView candidate in panel.Candidates
            .OrderByDescending(c => (int)SimulUnitCatalog.RarityOf(SimulUnitCodec.FromCarrier(c.Type)))
            .ThenByDescending(c => SimulUnitCatalog.BaseConflictPower(c.Type))
            .ThenByDescending(c => SimulUnitCatalog.BaseScorePower(c.Type))
            .ThenBy(c => c.Index))
        {
            RecruitPanelView now = prep.Panel();
            if (now.PicksMade >= now.FreePickCount)
            {
                break;
            }

            if (now.Candidates[candidate.Index].IsSelectable)
            {
                prep.Pick(candidate.Index);
                picked.Add(candidate.Type);
            }
        }

        return picked.ToImmutable();
    }

    /// <summary>候选格：可部署格中离任一单位切比雪夫距离 ≤ <see cref="CandidateReach"/> 的格，并补上己方单位正交共线距离 2–4 的协同格；附近无单位时取全部可部署格。</summary>
    private static ImmutableArray<Coord> Candidates(
        GameBoard s0,
        ImmutableArray<Coord> deployable,
        ImmutableHashSet<Coord> deployableSet,
        PlayerId me)
    {
        var result = new SortedSet<Coord>();
        foreach (Coord c in deployable)
        {
            bool nearAny = false;
            for (int dy = -CandidateReach; dy <= CandidateReach && !nearAny; dy++)
            {
                for (int dx = -CandidateReach; dx <= CandidateReach; dx++)
                {
                    int x = c.X + dx;
                    int y = c.Y + dy;
                    if (x >= 0 && y >= 0 && x < s0.Width && y < s0.Height && s0.OccupantAt(new Coord(x, y)) is not null)
                    {
                        nearAny = true;
                        break;
                    }
                }
            }

            if (nearAny)
            {
                result.Add(c);
            }
        }

        if (result.Count == 0)
        {
            return deployable;
        }

        foreach (Coord s in s0.OccupiedCoords())
        {
            if (s0.OccupantAt(s) is not { } occ || occ.Owner != me)
            {
                continue;
            }

            for (int d = 2; d <= 4; d++)
            {
                TryAddDeployable(s.X + d, s.Y, s0, deployableSet, result);
                TryAddDeployable(s.X - d, s.Y, s0, deployableSet, result);
                TryAddDeployable(s.X, s.Y + d, s0, deployableSet, result);
                TryAddDeployable(s.X, s.Y - d, s0, deployableSet, result);
            }
        }

        return [.. result];
    }

    private static void TryAddDeployable(int x, int y, GameBoard s0, ImmutableHashSet<Coord> deployableSet, SortedSet<Coord> result)
    {
        if (x >= 0 && y >= 0 && x < s0.Width && y < s0.Height)
        {
            var c = new Coord(x, y);
            if (deployableSet.Contains(c))
            {
                result.Add(c);
            }
        }
    }

    private static List<(Coord Coord, SimulUnitType Type)> CollectFriendlyAnchors(GameBoard s0, PlayerId me, ImmutableArray<Placement> staged)
    {
        var anchors = new List<(Coord Coord, SimulUnitType Type)>();
        foreach (Coord c in s0.OccupiedCoords())
        {
            if (s0.OccupantAt(c) is { } occ && occ.Owner == me)
            {
                anchors.Add((c, SimulUnitCodec.FromCarrier(occ.Type)));
            }
        }

        foreach (Placement p in staged)
        {
            anchors.Add((p.Coord, SimulUnitCodec.FromCarrier(p.Type)));
        }

        return anchors;
    }

    private static IEnumerable<(Coord Cell, PieceType Type)> CollectSynergyProbes(
        GameBoard s0,
        ImmutableArray<Coord> deployable,
        ImmutableArray<Placement> staged,
        List<(Coord Coord, SimulUnitType Type)> anchors,
        PieceType carrierType,
        SimulUnitType targetUnit)
    {
        foreach (Coord c in deployable)
        {
            if (staged.Any(p => p.Coord == c))
            {
                continue;
            }

            bool hit = false;
            foreach ((Coord anchorCoord, SimulUnitType anchorType) in anchors)
            {
                int dx = Math.Abs(c.X - anchorCoord.X);
                int dy = Math.Abs(c.Y - anchorCoord.Y);
                int manhattan = dx + dy;
                int chebyshev = Math.Max(dx, dy);

                if (manhattan == 1)
                {
                    hit = true;
                    break;
                }

                if ((dx == 0 || dy == 0) && manhattan is >= 2 and <= 4
                    && (anchorType == targetUnit || anchorType == SimulUnitType.Astrolabe || targetUnit == SimulUnitType.Astrolabe))
                {
                    hit = true;
                    break;
                }

                if (chebyshev <= 2 && targetUnit is SimulUnitType.Geomancer or SimulUnitType.Obelisk or SimulUnitType.Astrolabe)
                {
                    hit = true;
                    break;
                }
            }

            if (hit)
            {
                yield return (c, carrierType);
            }
        }
    }

    /// <summary>手里每类型扣掉已暂放之后的剩余数（只列 &gt; 0 的）。</summary>
    private static Dictionary<PieceType, int> Remaining(SimulPrep prep)
    {
        HandPrivateView hand = prep.Hand();
        var stock = new Dictionary<PieceType, int>();
        foreach (PieceType type in hand.Types)
        {
            int left = hand.CountOf(type) - prep.Placements.Count(p => p.Type == type);
            if (left > 0)
            {
                stock[type] = left;
            }
        }

        return stock;
    }

    private static int FieldBonusOf(SimulFieldMap field, PlayerId me)
    {
        int bonus = 0;
        foreach (SimulLineEffect line in field.Lines)
        {
            if (line.Owner == me)
            {
                bonus += UncalibratedLineEffectBonus;
            }
        }

        foreach (SimulSanctuaryEffect s in field.Sanctuaries)
        {
            if (s.Owner == me)
            {
                bonus += UncalibratedSanctuaryBonus;
            }
        }

        foreach (SimulComboEffect combo in field.Combos)
        {
            if (combo.Owner == me)
            {
                bonus += UncalibratedComboBonus;
            }
        }

        foreach (SimulAuraEffect aura in field.Auras)
        {
            if (aura.Owner == me)
            {
                bonus += UncalibratedAuraBonus;
            }
        }

        return bonus;
    }

    /// <summary>"只有自己落下" <paramref name="placements"/> 之后，本人的新玩法势力与新成型的多子联动/改地启发分之和。</summary>
    private static BigInteger PowerAfter(
        SimulPublicView view,
        IReadOnlyDictionary<PlayerId, PlayerStatus> roster,
        PlayerId me,
        IEnumerable<Placement> placements,
        int birthZone,
        int baseFieldBonus)
    {
        (GameBoard board, SimulFieldMap field, ImmutableArray<Group> groups, int appliedTerraforms) =
            SimulRules.ProjectAloneWithField(view.Board, me, placements, birthZone, view.Round);
        BigInteger power = SimulPowerCalculator.ComputeTotalFor(board, LifeShapeReport.Analyze(board), me, roster, view.ScoringVersion, field, groups);
        int synergyDelta = Math.Max(0, FieldBonusOf(field, me) - baseFieldBonus) + (appliedTerraforms * UncalibratedTerraformBonus);
        return power + synergyDelta;
    }
}
