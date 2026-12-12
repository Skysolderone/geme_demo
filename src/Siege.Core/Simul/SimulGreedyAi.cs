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

    /// <summary>选点时形成多子地图效果与永久改地的未校准引导加分（simul-unit-redesign Stage 2）。</summary>
    internal const int UncalibratedLineBonus = 2;
    internal const int UncalibratedSanctuaryBonus = 4;
    internal const int UncalibratedComboBonus = 2;
    internal const int UncalibratedAuraBonus = 3;
    internal const int UncalibratedTerraformBonus = 3;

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
        SimulFieldMap baseField = view.Field ?? SimulFieldMap.Empty;
        var baseLines = baseField.Lines.Where(l => l.Owner == me).ToHashSet();
        var baseSanctuaries = baseField.Sanctuaries.Where(s => s.Owner == me).ToHashSet();
        var baseCombos = baseField.Combos.Where(c => c.Owner == me).ToHashSet();
        var baseAuras = baseField.Auras.Where(a => a.Owner == me).ToHashSet();

        IReadOnlyDictionary<PlayerId, PlayerStatus> roster = view.Seats.ToImmutableSortedDictionary(s => s.Player, s => s.Status);
        ImmutableArray<Coord> deployable = prep.DeployableCells();
        ImmutableHashSet<Coord> relicCells = [.. view.Relics.OnMap.Where(r => r.Holder is null).Select(r => r.Cell).Where(deployable.Contains)];
        ImmutableArray<Coord> candidates = [.. Candidates(s0, me, deployable).Union(relicCells).Order()];
        int limit = prep.DeployLimit;
        prep.Clear();

        BigInteger start = EvaluateMove(view, roster, prep, [], me, baseLines, baseSanctuaries, baseCombos, baseAuras, relicCells).Power;
        BigInteger current = start;
        int evaluated = 0;
        while (prep.Placements.Length < limit)
        {
            Dictionary<PieceType, int> stock = Remaining(prep);
            if (stock.Count == 0)
            {
                break;
            }

            // 代表类型：剩余最多的类型（同数按枚举序）。先用它给候选格排序，选定格后再比较各类型。
            PieceType probe = stock.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key).First().Key;
            ImmutableArray<Placement> staged = prep.Placements;
            var scored = new List<(Coord Cell, BigInteger Score)>();
            foreach (Coord c in candidates)
            {
                if (staged.Any(p => p.Coord == c))
                {
                    continue;
                }

                var candidate = new Placement(c, probe);
                (BigInteger nextPower, BigInteger bonus) = EvaluateMove(
                    view, roster, prep, [.. staged, candidate], me, baseLines, baseSanctuaries, baseCombos, baseAuras, relicCells);
                scored.Add((c, nextPower - current + bonus));
                evaluated++;
            }

            Coord? chosen = null;
            foreach ((Coord cell, BigInteger score) in scored.OrderByDescending(s => s.Score).ThenBy(s => s.Cell))
            {
                if (score <= BigInteger.Zero)
                {
                    break;
                }

                prep.Stage(cell, probe);
                if (prep.Check().IsValid)
                {
                    chosen = cell;
                    break;
                }

                prep.Unstage(cell);
            }

            if (chosen is not { } at)
            {
                break;
            }

            // 在选定格上比较手里各类型（兼顾势力与多子协同引导，同时确保最终势力不倒扣）。
            PieceType? best = null;
            BigInteger bestScore = BigInteger.Zero;
            BigInteger bestPower = current;
            foreach (PieceType type in stock.Keys.Order())
            {
                prep.ChangeType(at, type);
                evaluated++;
                if (!prep.Check().IsValid)
                {
                    continue;
                }

                (BigInteger nextPower, BigInteger nextBonus) = EvaluateMove(
                    view, roster, prep, prep.Placements, me, baseLines, baseSanctuaries, baseCombos, baseAuras, relicCells);
                if (nextPower < current)
                {
                    continue;
                }

                BigInteger nextScore = nextPower - current + nextBonus;
                if (nextScore > BigInteger.Zero && (best is null || nextScore > bestScore || (nextScore == bestScore && type < best.Value)))
                {
                    best = type;
                    bestScore = nextScore;
                    bestPower = nextPower;
                }
            }

            if (best is not { } pickedType)
            {
                prep.Unstage(at);
                break;
            }

            prep.ChangeType(at, pickedType);
            current = bestPower;
        }

        ImmutableArray<Placement> placements = prep.Placements;
        SimulBatchCheck check = prep.Submit();
        if (!check.IsValid)
        {
            throw new SiegeRuleException($"AI {me} 的批次未通过校验：{check.FirstReason}");
        }

        return new SimulAiDecision(me, recruited, placements, evaluated, current - start) { RelicMoves = moves };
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

    /// <summary>征召：按盲盒品质与基础战力从高到低（同值按面板下标）逐个选取可选的候选，选满免费选取数为止。</summary>
    private static ImmutableArray<PieceType> Recruit(SimulPrep prep)
    {
        RecruitPanelView panel = prep.HandPhase == TurnPhase.Recruit ? prep.Panel() : prep.EnterRecruit();
        var picked = ImmutableArray.CreateBuilder<PieceType>();
        foreach (RecruitCandidateView candidate in panel.Candidates
            .OrderByDescending(c => (int)SimulUnitCatalog.RarityOf(SimulUnitCodec.FromCarrier(c.Type)))
            .ThenByDescending(c => SimulUnitCatalog.BaseConflictPower(c.Type))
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

    /// <summary>候选格：可部署格中离任一单位切比雪夫距离 ≤ <see cref="CandidateReach"/> 的格，加上同排同列距己方单位 ≤ 4 格的直线延伸格；附近无单位时取全部可部署格。</summary>
    private static ImmutableArray<Coord> Candidates(GameBoard s0, PlayerId me, ImmutableArray<Coord> deployable)
    {
        ImmutableArray<Coord> near =
        [
            .. deployable.Where(c =>
            {
                for (int dy = -CandidateReach; dy <= CandidateReach; dy++)
                {
                    for (int dx = -CandidateReach; dx <= CandidateReach; dx++)
                    {
                        int x = c.X + dx;
                        int y = c.Y + dy;
                        if (x >= 0 && y >= 0 && x < s0.Width && y < s0.Height && s0[new Coord(x, y)].Occupant is not null)
                        {
                            return true;
                        }
                    }
                }

                for (int d = CandidateReach + 1; d <= 4; d++)
                {
                    if ((c.X - d >= 0 && s0[new Coord(c.X - d, c.Y)].Occupant is { Owner: var o1 } && o1 == me)
                        || (c.X + d < s0.Width && s0[new Coord(c.X + d, c.Y)].Occupant is { Owner: var o2 } && o2 == me)
                        || (c.Y - d >= 0 && s0[new Coord(c.X, c.Y - d)].Occupant is { Owner: var o3 } && o3 == me)
                        || (c.Y + d < s0.Height && s0[new Coord(c.X, c.Y + d)].Occupant is { Owner: var o4 } && o4 == me))
                    {
                        return true;
                    }
                }

                return false;
            }),
        ];
        return near.IsEmpty ? deployable : near;
    }

    /// <summary>单次推演 <paramref name="placements"/> 后的新玩法势力与多子场域/改地/抢点引导分（避免重复克隆盘面）。</summary>
    private static (BigInteger Power, BigInteger Bonus) EvaluateMove(
        SimulPublicView view,
        IReadOnlyDictionary<PlayerId, PlayerStatus> roster,
        SimulPrep prep,
        IReadOnlyList<Placement> placements,
        PlayerId me,
        HashSet<SimulLineEffect> baseLines,
        HashSet<SimulSanctuaryEffect> baseSanctuaries,
        HashSet<SimulComboEffect> baseCombos,
        HashSet<SimulAuraEffect> baseAuras,
        ImmutableHashSet<Coord> relicCells)
    {
        (GameBoard board, SimulFieldMap field, int appliedTerraforms) =
            SimulRules.ProjectAloneWithDetails(view.Board, me, placements, prep.BirthZone, view.Round);
        BigInteger power = SimulPowerCalculator.Compute(board, LifeShapeReport.Analyze(board), roster, view.ScoringVersion, field).Of(me).Total;

        BigInteger bonus = placements.Count > 0 && relicCells.Contains(placements[^1].Coord)
            ? UncalibratedRelicCellBonus
            : BigInteger.Zero;
        bonus += field.Lines.Count(l => l.Owner == me && !baseLines.Contains(l)) * UncalibratedLineBonus;
        bonus += field.Sanctuaries.Count(s => s.Owner == me && !baseSanctuaries.Contains(s)) * UncalibratedSanctuaryBonus;
        bonus += field.Combos.Count(c => c.Owner == me && !baseCombos.Contains(c)) * UncalibratedComboBonus;
        bonus += field.Auras.Count(a => a.Owner == me && !baseAuras.Contains(a)) * UncalibratedAuraBonus;
        bonus += appliedTerraforms * UncalibratedTerraformBonus;
        return (power, bonus);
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

}
