using System.Collections.Immutable;
using System.Numerics;
using Siege.Core.Batch;
using Siege.Core.Board;
using Siege.Core.Match;
using Siege.Core.PieceRelics;
using Siege.Core.Scoring;
using Siege.Core.Simul;
using Siege.Presentation.Text;

namespace Siege.Presentation.Show;

/// <summary>Phase 1 正在落下的单枚动画态（零浮点，进度均为千分比）。</summary>
public sealed record SimulActiveWaveItem(
    PlayerId Owner,
    PieceType Type,
    Coord Coord,
    bool IsBuilding,
    bool IsContested,
    bool TriggersCollision,
    int ProgressPermille)
{
    /// <summary>争抢同一格时的到达次序（0 起）。</summary>
    public int ArrivalIndex { get; init; }

    /// <summary>同一格总竞争人数（非争抢格为 1）。</summary>
    public int TotalContenders { get; init; } = 1;

    /// <summary>引发碰撞火花起算的碰撞进度（0..1000‰，未触发为 0）。</summary>
    public int CollisionPermille { get; init; }
}

/// <summary>Phase 1 争抢格上已落定并驻留对峙的竞争者呈现态（零浮点）。</summary>
public sealed record SimulContestedStandbyItem(
    PlayerId Owner,
    PieceType Type,
    Coord Coord,
    bool IsBuilding,
    int SlotIndex,
    int TotalContenders,
    int RecoilPermille);

/// <summary>Phase 2 冲突战中支援格供能脉冲（零浮点）。</summary>
public readonly record struct SimulSupportPulse(
    Coord SourceCell,
    PlayerId Owner,
    int ProgressPermille);

/// <summary>Phase 2 冲突战子阶段。</summary>
public enum SimulConflictSubStage
{
    ZoomIn,
    Base,
    Steps,
    Dice,
    Clash,
    Claim,
    ZoomOut,
}

/// <summary>Phase 2 冲突战中一名投入者的即时显示状态。</summary>
public sealed record SimulActiveConflictEntrant(
    PlayerId Player,
    PieceType Type,
    int DisplayedPower,
    int FinalPower,
    bool IsWinner,
    string? ActiveStepLabel,
    string? ActiveStepKind,
    int StepProgressPermille)
{
    /// <summary>该投入者是否属于建筑类别。</summary>
    public bool IsBuilding { get; init; }

    /// <summary>当前正在演绎的步骤是否为乘法倍率步。</summary>
    public bool StepIsMultiplier { get; init; }

    /// <summary>当前掷骰轮中本名投入者掷出的点数（未参与掷骰或不在掷骰阶段为 <c>null</c>）。</summary>
    public int? ActiveDieValue { get; init; }

    /// <summary>本轮掷骰中是否为最高点数领先者。</summary>
    public bool IsDiceLeader { get; init; }

    /// <summary>进入掷骰阶段时是否已因战力落后而提前淘汰。</summary>
    public bool IsEliminatedBeforeDice { get; init; }
}

/// <summary>Phase 2 冲突战即时呈现状态（零浮点）。</summary>
public sealed record SimulActiveConflictState(
    Coord Coord,
    SimulConflictSubStage SubStage,
    int CameraZoomPermille,
    int DimPermille,
    ImmutableArray<Coord> ActiveSupportCells,
    ImmutableArray<SimulActiveConflictEntrant> Entrants,
    SimulDiceRound? ActiveDice,
    int DiceProgressPermille,
    int ClashProgressPermille,
    int ClaimProgressPermille,
    PlayerId Winner)
{
    /// <summary>当前子阶段内的统一进度（0..1000‰）。</summary>
    public int SubStageProgressPermille { get; init; }

    /// <summary>当前子阶段正在供能的支援格及飞向冲突格心的脉冲进度。</summary>
    public ImmutableArray<SimulSupportPulse> ActiveSupportPulses { get; init; } = [];
}

/// <summary>Phase 3 围杀中单枚被提单位的错开退场态（零浮点）。</summary>
public sealed record SimulActiveCaptureVictim(
    Coord Coord,
    PlayerId Owner,
    PieceType Type,
    bool IsBuilding,
    int ProgressPermille,
    int PushDirX,
    int PushDirY);

/// <summary>Phase 3 围杀中周边施压单位的前压脉冲态（零浮点）。</summary>
public sealed record SimulActiveCaptureAssailant(
    Coord Coord,
    PlayerId Owner,
    PieceType Type,
    bool IsBuilding,
    Coord TargetCell,
    int StrikePermille);

/// <summary>Phase 3 围杀/自绝即时呈现状态。</summary>
public sealed record SimulActiveCaptureState(
    PlayerId? By,
    bool SelfCapture,
    string CalloutText,
    ImmutableArray<Coord> Cells,
    int ProgressPermille)
{
    /// <summary>按 80 ms 有界错开的各被提单位退场态。</summary>
    public ImmutableArray<SimulActiveCaptureVictim> Victims { get; init; } = [];

    /// <summary>触发本次敌方围杀的周边施压单位前压脉冲态（自绝时为空）。</summary>
    public ImmutableArray<SimulActiveCaptureAssailant> Assailants { get; init; } = [];
}

/// <summary>Phase 5a 居中极简结算面板单行呈现态。</summary>
public sealed record SimulSummaryRowState(
    PlayerId Player,
    PlayerStatus Status,
    int DisplayedTerritory,
    int TerritoryDelta,
    BigInteger DisplayedPower,
    BigInteger PowerDelta,
    int? OldRank,
    int? NewRank,
    int DisplayedOrderIndex);

/// <summary>Phase 5a 居中极简结算面板呈现态。</summary>
public sealed record SimulSummaryOverlayState(
    int PanelAlphaPermille,
    int HoldRemainingPermille,
    bool CanInteract,
    bool ShowDeltas,
    bool ShowRankChange,
    ImmutableArray<SimulSummaryRowState> Rows);

/// <summary>某帧回合结算演出的完整呈现状态（纯呈现模型，零浮点，零规则计算）。</summary>
public sealed record SimulPresentationState(
    SimulPhaseKind Phase,
    int PhaseElapsedMs,
    int PhaseDurationMs,
    bool RankingFrozen,
    ImmutableDictionary<PlayerId, BigInteger> FrozenPower,
    ImmutableHashSet<Coord> BoardHiddenPieces,
    ImmutableDictionary<Coord, Occupant> BoardRestoredCaptures,
    ImmutableHashSet<Coord> ActiveOmenCoords,
    ImmutableArray<SimulActiveWaveItem> ActiveWaveItems,
    SimulActiveConflictState? ActiveConflict,
    SimulActiveCaptureState? ActiveCapture,
    SimulTerritoryRelicPlan? ActiveTerritoryRelic,
    int TerritoryRelicPermille,
    SimulSummaryOverlayState? SummaryOverlay,
    int RankingSyncPermille,
    ShowMask BoardMask)
{
    /// <summary>Phase 2.5 正在播放的永久改地与多子共鸣节拍。</summary>
    public SimulResonancePlan? ActiveResonance { get; init; }

    /// <summary>Phase 2.5 进度（0..1000）。</summary>
    public int ResonancePermille { get; init; }

    /// <summary>当前帧盘面应绘制的动态场域层。</summary>
    public SimulFieldOverlayView ActiveFieldOverlay { get; init; } = SimulFieldOverlayView.Empty;

    /// <summary>Phase 3 围杀导致节点碎裂消散中的场域。</summary>
    public SimulFieldCollapsePlan? CollapsingFields { get; init; }

    /// <summary>Phase 3 崩解消散进度（0..1000）。</summary>
    public int CollapsePermille { get; init; }

    /// <summary>Phase 0 当前正在播放的顺位调整步（若有）。</summary>
    public SimulOrderStepPlan? ActiveOrderStep { get; init; }

    /// <summary>Phase 1 当前正在播放的席位部署波次（若有）。</summary>
    public SimulPlacementWavePlan? ActiveWave { get; init; }

    /// <summary>非冲突阶段自动跟随镜头的焦点标识；为 null 时不触发新跟随目标。</summary>
    public string? CameraFocusKey { get; init; }

    /// <summary>非冲突阶段自动跟随镜头关注的棋盘坐标集合。</summary>
    public ImmutableArray<Coord> CameraFocusCoords { get; init; } = [];

    /// <summary>Phase 1 争抢格上落定等待至 Phase 2 开打前的对峙单位。</summary>
    public ImmutableArray<SimulContestedStandbyItem> ContestedStandbys { get; init; } = [];

    public static readonly SimulPresentationState Idle = new(
        SimulPhaseKind.None,
        0,
        0,
        RankingFrozen: false,
        ImmutableDictionary<PlayerId, BigInteger>.Empty,
        [],
        ImmutableDictionary<Coord, Occupant>.Empty,
        [],
        [],
        null,
        null,
        null,
        0,
        null,
        0,
        ShowMask.Empty);
}

/// <summary>
/// 两段六阶段回合结算演出控制器（2026-11-21-clash-turn-settlement-presentation-design.md）：
/// 管播放时钟、跳过 / 提前点击总结、音效触发以及右侧排行在 Phase 0–5a 的防剧透冻结；
/// 处理“先赢冲突后被围杀”的临时呈现，确保全程视觉与权威结果严格一致。全整数毫秒/千分比，零浮点。
/// </summary>
public sealed class SimulPresentationDirector
{
    public const int FullPermille = 1000;
    public const int CollisionRecoilMs = 220;
    public const int CaptureAssailantStrikeMs = 460;

    private SimulSettlementPlan? _plan;
    private int _elapsedMs;
    private bool _finished = true;

    public int Generation { get; private set; }
    public bool IsFinished => _finished;
    public int ElapsedMs => _elapsedMs;
    public int TotalDurationMs => _plan?.TotalDurationMs ?? 0;
    public SimulSettlementPlan? Plan => _plan;

    public SimulPresentationState State { get; private set; } = SimulPresentationState.Idle;

    public void Start(SimulSettlementPlan plan, bool instant = false)
    {
        ArgumentNullException.ThrowIfNull(plan);
        Generation++;
        _plan = plan;
        _elapsedMs = instant ? plan.TotalDurationMs : 0;
        _finished = instant || plan.TotalDurationMs <= 0;
        State = _finished ? SimulPresentationState.Idle : EvaluateAt(plan, _elapsedMs);
    }

    /// <summary>推进演出时钟并导出 <c>(prevMs, newMs]</c> 跨过的关键音效提示。</summary>
    public ImmutableArray<SimulShowCue> Advance(int deltaMs)
    {
        if (_finished || _plan is null)
        {
            return [];
        }

        int prev = _elapsedMs;
        int next = Math.Min(_plan.TotalDurationMs, prev + Math.Max(0, deltaMs));
        _elapsedMs = next;

        ImmutableArray<SimulShowCue> cues = CollectCues(_plan, prev, next);
        if (next >= _plan.TotalDurationMs)
        {
            _finished = true;
            State = SimulPresentationState.Idle;
        }
        else
        {
            State = EvaluateAt(_plan, next);
        }

        return cues;
    }

    /// <summary>Phase 5a 期间玩家点击面板或按空格提前结束 3.60s 停留，直接进入淡出与右侧同步。</summary>
    public bool InteractSummaryPanel()
    {
        if (_finished || _plan is null)
        {
            return false;
        }

        SimulSummaryPlan sum = _plan.Summary;
        if (_elapsedMs >= sum.StartMs && _elapsedMs < sum.HoldEndMs)
        {
            _elapsedMs = sum.HoldEndMs;
            State = EvaluateAt(_plan, _elapsedMs);
            return true;
        }

        return false;
    }

    /// <summary>一键跳过剩余结算演出：立即结束并解冻右侧排名。</summary>
    public void Skip()
    {
        if (_finished || _plan is null)
        {
            return;
        }

        _elapsedMs = _plan.TotalDurationMs;
        _finished = true;
        State = SimulPresentationState.Idle;
    }

    public void Stop()
    {
        Generation++;
        _plan = null;
        _elapsedMs = 0;
        _finished = true;
        State = SimulPresentationState.Idle;
    }

    private static ImmutableArray<SimulShowCue> CollectCues(SimulSettlementPlan plan, int prev, int next)
    {
        if (next <= prev)
        {
            return [];
        }

        bool Crossed(int at) => (prev == 0 && at == 0 && next > 0) || (at > prev && at <= next);
        var cues = ImmutableArray.CreateBuilder<SimulShowCue>();

        foreach (SimulOrderStepPlan step in plan.OrderSteps)
        {
            if (Crossed(step.StartMs))
            {
                cues.Add(SimulShowCue.OrderShift);
            }
        }

        foreach (SimulPlacementWavePlan wave in plan.PlacementWaves)
        {
            foreach (SimulPlacementItemPlan item in wave.Items)
            {
                if (Crossed(item.StartMs))
                {
                    cues.Add(item.IsBuilding ? SimulShowCue.PlaceBuilding : SimulShowCue.PlaceUnit);
                }

                if (item.TriggersCollision && Crossed(item.StartMs + (item.DurationMs / 2)))
                {
                    cues.Add(SimulShowCue.ConflictOmen);
                }
            }
        }

        foreach (SimulConflictPlan c in plan.Conflicts)
        {
            if (Crossed(c.StartMs))
            {
                cues.Add(SimulShowCue.ConflictZoomIn);
            }

            if (Crossed(c.CameraInEndMs))
            {
                cues.Add(SimulShowCue.PowerTick);
            }

            foreach (SimulConflictEntrantPlan e in c.Entrants)
            {
                foreach (SimulConflictStepBeat s in e.Steps)
                {
                    if (s.Kind != "base" && Crossed(s.StartMs))
                    {
                        if (s.Kind == "relic")
                        {
                            cues.Add(s.RelicKind == RelicKind.Banner ? SimulShowCue.RelicMultPulse : SimulShowCue.RelicPulse);
                        }
                        else
                        {
                            cues.Add(SimulShowCue.PowerTick);
                        }
                    }
                }
            }

            if (c.Dice is { } dice)
            {
                foreach (SimulDiceRound round in dice.Rounds)
                {
                    if (Crossed(round.StartMs))
                    {
                        cues.Add(SimulShowCue.DiceRoll);
                    }

                    if (round.IsFinal && Crossed(round.StartMs + Math.Max(0, round.DurationMs - SimulSettlementPlan.DiceWinMs)))
                    {
                        cues.Add(SimulShowCue.DiceWin);
                    }
                }
            }

            if (Crossed(c.ClashStartMs))
            {
                cues.Add(SimulShowCue.ClashAttack);
            }

            if (Crossed(c.ClashStartMs + (SimulSettlementPlan.ClashAttackMs / 2)))
            {
                cues.Add(SimulShowCue.ClashKo);
            }
        }

        if (!plan.Resonance.IsEmpty && Crossed(plan.Resonance.StartMs))
        {
            if (!plan.Resonance.AppliedTerraforms.IsEmpty)
            {
                cues.Add(SimulShowCue.TerraformApply);
            }

            if (plan.Resonance.HasNewFields)
            {
                cues.Add(SimulShowCue.FieldResonance);
            }
        }

        if (!plan.CaptureGroups.IsEmpty && !plan.CollapsedFields.IsEmpty && Crossed(plan.CaptureStartMs))
        {
            cues.Add(SimulShowCue.FieldCollapse);
        }

        foreach (SimulCaptureGroupPlan g in plan.CaptureGroups)
        {
            if (Crossed(g.StartMs))
            {
                cues.Add(SimulShowCue.CaptureBoom);
            }
        }

        if (plan.TerritoryRelic.DurationMs > 0 && Crossed(plan.TerritoryRelic.StartMs))
        {
            if (!plan.TerritoryRelic.LockedAdded.IsEmpty)
            {
                cues.Add(SimulShowCue.TerritoryLock);
            }

            if (!plan.TerritoryRelic.Picked.IsEmpty)
            {
                cues.Add(SimulShowCue.RelicGain);
            }

            if (!plan.TerritoryRelic.Dropped.IsEmpty)
            {
                cues.Add(SimulShowCue.RelicLost);
            }
        }

        SimulSummaryPlan sum = plan.Summary;
        if (Crossed(sum.StartMs))
        {
            cues.Add(SimulShowCue.SettlementOpen);
        }

        if (sum.ScoreEndMs > sum.BaselineEndMs && Crossed(sum.BaselineEndMs))
        {
            cues.Add(SimulShowCue.ScoreRoll);
        }

        if (sum.ReorderEndMs > sum.ScoreEndMs && Crossed(sum.ScoreEndMs))
        {
            cues.Add(SimulShowCue.RankSwap);
        }

        if (Crossed(plan.RankingSync.StartMs))
        {
            cues.Add(SimulShowCue.RankingSync);
        }

        return cues.ToImmutable();
    }

    private static SimulPresentationState EvaluateAt(SimulSettlementPlan plan, int t)
    {
        SimulPhaseKind phase = ResolvePhase(plan, t, out int phaseElapsed, out int phaseDuration);
        bool rankingFrozen = t < plan.RankingSync.StartMs;

        // 建立基础冻结势力 & ShowMask.Power（用于 Phase 0–5a 冻结右侧排行 + Phase 5b 平滑过渡）
        ImmutableDictionary<PlayerId, BigInteger>.Builder frozenPowerBuilder = ImmutableDictionary.CreateBuilder<PlayerId, BigInteger>();
        ImmutableDictionary<PlayerId, PowerDisplay>.Builder rankPowerBuilder = ImmutableDictionary.CreateBuilder<PlayerId, PowerDisplay>();
        int syncPermille = t >= plan.RankingSync.StartMs
            ? RatioPermille(t - plan.RankingSync.StartMs, plan.RankingSync.DurationMs)
            : 0;

        foreach (SimulSummaryRowPlan row in plan.Summary.Rows)
        {
            frozenPowerBuilder[row.Player] = row.OldPower;
            BigInteger shownVal = rankingFrozen
                ? row.OldPower
                : PowerInterpolation.Lerp(row.OldPower, row.NewPower, syncPermille);
            var change = new PowerChange(row.Player, row.OldPower, row.NewPower, row.OldRank, row.NewRank, row.TerritoryDelta, row.GroupDelta);
            rankPowerBuilder[row.Player] = new PowerDisplay(
                shownVal,
                change,
                ProgressPermille: rankingFrozen ? 0 : syncPermille,
                Rolling: !rankingFrozen,
                Stage: rankingFrozen ? PowerStage.Pending : syncPermille >= FullPermille ? PowerStage.Hold : PowerStage.Group,
                StagePermille: rankingFrozen ? 0 : syncPermille,
                StageText: null);
        }

        // 1) 哪些格尚未到落定时刻（Hidden in after.Board）
        // 2) 哪些被提棋子此刻仍需保持可见（StillShown：S0 被提子 + 冲突获胜后被围杀的新子在 ClaimEnd..CaptureEnd 期间）
        HashSet<Coord> contestedCoords = [.. plan.Conflicts.Select(c => c.Coord)];
        Dictionary<Coord, int> nonContestedArrivalEnd = [];
        foreach (SimulPlacementWavePlan wave in plan.PlacementWaves)
        {
            foreach (SimulPlacementItemPlan item in wave.Items)
            {
                if (!item.IsContested)
                {
                    nonContestedArrivalEnd[item.Coord] = item.StartMs + item.DurationMs;
                }
            }
        }

        Dictionary<Coord, (int ClaimMs, PlayerId Winner, PieceType Type)> conflictClaims = [];
        foreach (SimulConflictPlan c in plan.Conflicts)
        {
            conflictClaims[c.Coord] = (c.ClaimEndMs, c.Winner, c.WinnerType);
        }

        HashSet<Coord> hidden = [];
        foreach (Coord c in plan.PostBoardPieces.Keys)
        {
            if (nonContestedArrivalEnd.TryGetValue(c, out int arriveEnd) && t < arriveEnd)
            {
                hidden.Add(c);
            }
            else if (conflictClaims.TryGetValue(c, out var claim) && t < claim.ClaimMs)
            {
                hidden.Add(c);
            }
        }

        Dictionary<Coord, Occupant> restored = [];
        foreach (SimulCaptureGroupPlan grp in plan.CaptureGroups)
        {
            int capEnd = grp.StartMs + grp.DurationMs;
            if (t >= capEnd)
            {
                continue;
            }

            foreach (CapturedStone stone in grp.Stones)
            {
                if (plan.PreBoardPieces.TryGetValue(stone.Coord, out Occupant pre))
                {
                    restored[stone.Coord] = pre;
                }
                else if (nonContestedArrivalEnd.TryGetValue(stone.Coord, out int arrEnd) && t >= arrEnd)
                {
                    restored[stone.Coord] = new Occupant(stone.Owner, stone.Type);
                }
                else if (conflictClaims.TryGetValue(stone.Coord, out var claim) && t >= claim.ClaimMs)
                {
                    restored[stone.Coord] = new Occupant(claim.Winner, claim.Type);
                }
            }
        }

        // 活跃预兆格：第一次触发碰撞火花起亮，直到该格冲突进入 Clash/Claim 完成时熄灭
        HashSet<Coord> omenCoords = [];
        foreach (SimulPlacementWavePlan wave in plan.PlacementWaves)
        {
            foreach (SimulPlacementItemPlan item in wave.Items)
            {
                if (item.TriggersCollision && t >= item.StartMs + (item.DurationMs / 2))
                {
                    int resolvedAt = item.ConflictIndex >= 0 ? plan.Conflicts[item.ConflictIndex].ClaimEndMs : int.MaxValue;
                    if (t < resolvedAt)
                    {
                        omenCoords.Add(item.Coord);
                    }
                }
            }
        }

        // Phase 0 活跃顺位步
        SimulOrderStepPlan? activeOrderStep = null;
        foreach (SimulOrderStepPlan step in plan.OrderSteps)
        {
            if (t >= step.StartMs && t < step.StartMs + step.DurationMs)
            {
                activeOrderStep = step;
                break;
            }
        }

        // Phase 1 活跃部署波次与落子动画
        SimulPlacementWavePlan? activeWave = null;
        int activeWaveIndex = -1;
        for (int i = 0; i < plan.PlacementWaves.Length; i++)
        {
            SimulPlacementWavePlan wave = plan.PlacementWaves[i];
            if (t >= wave.StartMs && t < wave.StartMs + wave.DurationMs)
            {
                activeWave = wave;
                activeWaveIndex = i;
                break;
            }
        }

        var activeWaves = ImmutableArray.CreateBuilder<SimulActiveWaveItem>();
        foreach (SimulPlacementWavePlan wave in plan.PlacementWaves)
        {
            foreach (SimulPlacementItemPlan item in wave.Items)
            {
                if (t >= item.StartMs && t < item.StartMs + item.DurationMs)
                {
                    int hitMs = item.StartMs + (item.DurationMs / 2);
                    int collisionP = item.TriggersCollision && t >= hitMs
                        ? RatioPermille(t - hitMs, Math.Max(1, item.DurationMs - (item.DurationMs / 2)))
                        : 0;
                    activeWaves.Add(new SimulActiveWaveItem(
                        item.Owner,
                        item.Type,
                        item.Coord,
                        item.IsBuilding,
                        item.IsContested,
                        item.TriggersCollision,
                        RatioPermille(t - item.StartMs, item.DurationMs))
                    {
                        ArrivalIndex = item.ArrivalIndex,
                        TotalContenders = item.TotalContenders,
                        CollisionPermille = collisionP,
                    });
                }
            }
        }

        // Phase 1 争抢格驻留对峙态（落定 ≥ 70% 至 ConflictStartMs 之间）
        ImmutableArray<SimulContestedStandbyItem>.Builder standbys = ImmutableArray.CreateBuilder<SimulContestedStandbyItem>();
        if (t < plan.ConflictStartMs && !plan.Conflicts.IsEmpty)
        {
            Dictionary<Coord, List<SimulPlacementItemPlan>> byContestedCell = [];
            foreach (SimulPlacementWavePlan wave in plan.PlacementWaves)
            {
                foreach (SimulPlacementItemPlan item in wave.Items)
                {
                    if (!item.IsContested)
                    {
                        continue;
                    }

                    if (!byContestedCell.TryGetValue(item.Coord, out List<SimulPlacementItemPlan>? list))
                    {
                        list = [];
                        byContestedCell[item.Coord] = list;
                    }

                    list.Add(item);
                }
            }

            foreach ((Coord coord, List<SimulPlacementItemPlan> itemsOnCell) in byContestedCell)
            {
                int latestHitMs = -1;
                foreach (SimulPlacementItemPlan other in itemsOnCell)
                {
                    if (!other.TriggersCollision)
                    {
                        continue;
                    }

                    int hitMs = other.StartMs + (other.DurationMs / 2);
                    if (t >= hitMs && hitMs > latestHitMs)
                    {
                        latestHitMs = hitMs;
                    }
                }

                int recoilP = latestHitMs >= 0 && t < latestHitMs + CollisionRecoilMs
                    ? RatioPermille(t - latestHitMs, CollisionRecoilMs)
                    : 0;

                foreach (SimulPlacementItemPlan item in itemsOnCell)
                {
                    int standbyAt = item.StartMs + (item.DurationMs * 7 / 10);
                    if (t >= standbyAt)
                    {
                        standbys.Add(new SimulContestedStandbyItem(
                            item.Owner,
                            item.Type,
                            item.Coord,
                            item.IsBuilding,
                            item.ArrivalIndex,
                            item.TotalContenders,
                            recoilP));
                    }
                }
            }
        }

        // Phase 2 活跃冲突状态
        SimulActiveConflictState? activeConflict = EvaluateConflict(plan, t);

        // Phase 2.5 活跃共鸣与自动改地状态
        SimulResonancePlan? activeResonance = !plan.Resonance.IsEmpty
            && t >= plan.Resonance.StartMs
            && t < plan.Resonance.StartMs + plan.Resonance.DurationMs
            ? plan.Resonance
            : null;
        int resonancePermille = activeResonance is not null
            ? RatioPermille(t - activeResonance.StartMs, activeResonance.DurationMs)
            : 0;

        int fieldShiftMs = !plan.Resonance.IsEmpty ? plan.Resonance.StartMs : plan.ConflictEndMs;
        SimulFieldOverlayView activeFieldOverlay = t < fieldShiftMs
            ? plan.FieldBeforeOverlay
            : t < plan.CaptureEndMs
                ? plan.FieldPreCaptureOverlay
                : plan.FieldAfterOverlay;

        // Phase 3 活跃围杀动画 & 80 ms 错开渐隐千分比
        SimulActiveCaptureState? activeCapture = null;
        int activeCaptureIndex = -1;
        int captureFade = 0;
        for (int i = 0; i < plan.CaptureGroups.Length; i++)
        {
            SimulCaptureGroupPlan grp = plan.CaptureGroups[i];
            if (t >= grp.StartMs && t < grp.StartMs + grp.DurationMs)
            {
                int elapsed = t - grp.StartMs;
                int p = RatioPermille(elapsed, grp.DurationMs);
                captureFade = p;
                activeCaptureIndex = i;

                int stoneCount = grp.Stones.Length;
                int maxStagger = grp.DurationMs / 3;
                var victims = ImmutableArray.CreateBuilder<SimulActiveCaptureVictim>(stoneCount);
                for (int sIdx = 0; sIdx < stoneCount; sIdx++)
                {
                    CapturedStone stone = grp.Stones[sIdx];
                    int delayMs = stoneCount <= 1
                        ? 0
                        : Math.Min(sIdx * SimulSettlementPlan.CaptureStaggerMs, maxStagger * sIdx / (stoneCount - 1));
                    int durMs = Math.Max(1, grp.DurationMs - delayMs);
                    int stoneP = elapsed <= delayMs ? 0 : RatioPermille(elapsed - delayMs, durMs);
                    (int pushX, int pushY) = ComputePushDirection(stone.Coord, grp);
                    victims.Add(new SimulActiveCaptureVictim(
                        stone.Coord,
                        stone.Owner,
                        stone.Type,
                        SimulSettlementPlan.IsBuildingPiece(stone.Type),
                        stoneP,
                        pushX,
                        pushY));
                }

                var assailants = ImmutableArray.CreateBuilder<SimulActiveCaptureAssailant>();
                if (!grp.SelfCapture && !grp.Assailants.IsEmpty)
                {
                    HashSet<Coord> victimCoordSet = [.. grp.Stones.Select(s => s.Coord)];
                    int strikeP = RatioPermille(elapsed, Math.Min(CaptureAssailantStrikeMs, grp.DurationMs));
                    foreach (SimulCaptureAssailant a in grp.Assailants)
                    {
                        if (!victimCoordSet.Contains(a.Coord)
                            && (plan.PostBoardPieces.ContainsKey(a.Coord) || restored.ContainsKey(a.Coord)))
                        {
                            assailants.Add(new SimulActiveCaptureAssailant(
                                a.Coord,
                                a.Owner,
                                a.Type,
                                SimulSettlementPlan.IsBuildingPiece(a.Type),
                                a.TargetCell,
                                strikeP));
                        }
                    }
                }

                activeCapture = new SimulActiveCaptureState(
                    grp.By,
                    grp.SelfCapture,
                    SimulTexts.ShowCaptureCallout(grp.SelfCapture),
                    [.. grp.Stones.Select(s => s.Coord)],
                    p)
                {
                    Victims = victims.MoveToImmutable(),
                    Assailants = assailants.ToImmutable(),
                };
                break;
            }
        }

        SimulFieldCollapsePlan? collapsingFields = activeCapture is not null && !plan.CollapsedFields.IsEmpty
            ? plan.CollapsedFields
            : null;
        int collapsePermille = collapsingFields is not null ? activeCapture!.ProgressPermille : 0;

        // Phase 4
        SimulTerritoryRelicPlan? activeTr = plan.TerritoryRelic.DurationMs > 0
            && t >= plan.TerritoryRelic.StartMs
            && t < plan.TerritoryRelic.StartMs + plan.TerritoryRelic.DurationMs
            ? plan.TerritoryRelic
            : null;
        int trPermille = activeTr is not null
            ? RatioPermille(t - activeTr.StartMs, activeTr.DurationMs)
            : 0;

        // Phase 5a
        SimulSummaryOverlayState? summaryOverlay = EvaluateSummary(plan.Summary, t);

        (string? focusKey, ImmutableArray<Coord> focusCoords) = ResolveCameraFocus(
            phase,
            t,
            activeWave,
            activeWaveIndex,
            activeResonance,
            activeCapture,
            activeCaptureIndex,
            activeTr);

        // 组装可用于 BoardView.RefreshShow / Hud.RefreshSimul 的 ShowMask
        // 注意：BoardRestoredCaptures 保留全部未播完的被提子契约，但 StillShown 排除此刻由舞台接管动画的格避免重影。
        HashSet<Coord> activeVictimCoords = activeCapture is not null ? [.. activeCapture.Cells] : [];
        ImmutableArray<CapturedPiece> stillShown =
        [
            .. restored
                .Where(kv => !activeVictimCoords.Contains(kv.Key))
                .Select(kv => new CapturedPiece(kv.Key, kv.Value.Owner, kv.Value.Type)),
        ];
        ShowMask mask = ShowMask.Empty with
        {
            Hidden = [.. hidden],
            StillShown = stillShown,
            CaptureFadePermille = captureFade,
            Power = rankPowerBuilder.ToImmutable(),
        };

        return new SimulPresentationState(
            phase,
            phaseElapsed,
            phaseDuration,
            rankingFrozen,
            frozenPowerBuilder.ToImmutable(),
            [.. hidden],
            restored.ToImmutableDictionary(),
            [.. omenCoords],
            activeWaves.ToImmutable(),
            activeConflict,
            activeCapture,
            activeTr,
            trPermille,
            summaryOverlay,
            syncPermille,
            mask)
        {
            ActiveResonance = activeResonance,
            ResonancePermille = resonancePermille,
            ActiveFieldOverlay = activeFieldOverlay,
            CollapsingFields = collapsingFields,
            CollapsePermille = collapsePermille,
            ActiveOrderStep = activeOrderStep,
            ActiveWave = activeWave,
            CameraFocusKey = focusKey,
            CameraFocusCoords = focusCoords,
            ContestedStandbys = standbys.ToImmutable(),
        };
    }

    private static (int PushX, int PushY) ComputePushDirection(Coord victim, SimulCaptureGroupPlan grp)
    {
        if (grp.SelfCapture || grp.Assailants.IsEmpty)
        {
            return (0, 0);
        }

        int dx = 0;
        int dy = 0;
        foreach (SimulCaptureAssailant a in grp.Assailants)
        {
            if (a.TargetCell == victim || Math.Abs(victim.X - a.Coord.X) + Math.Abs(victim.Y - a.Coord.Y) <= 2)
            {
                dx += victim.X - a.Coord.X;
                dy += victim.Y - a.Coord.Y;
            }
        }

        if (dx == 0 && dy == 0)
        {
            dx = victim.X - grp.Assailants[0].Coord.X;
            dy = victim.Y - grp.Assailants[0].Coord.Y;
        }

        int sx = Math.Sign(dx);
        int sy = Math.Sign(dy);
        return sx == 0 && sy == 0 ? (0, 1) : (sx, sy);
    }

    private static (string? Key, ImmutableArray<Coord> Coords) ResolveCameraFocus(
        SimulPhaseKind phase,
        int t,
        SimulPlacementWavePlan? activeWave,
        int activeWaveIndex,
        SimulResonancePlan? activeResonance,
        SimulActiveCaptureState? activeCapture,
        int activeCaptureIndex,
        SimulTerritoryRelicPlan? activeTr)
    {
        switch (phase)
        {
            case SimulPhaseKind.Placement when activeWave is { Items.IsEmpty: false }:
            {
                (int spanX, int spanY) = CoordSpan(activeWave.Items.Select(i => i.Coord));
                if (spanX <= 10 && spanY <= 10)
                {
                    return ($"wave:{activeWaveIndex}", [.. activeWave.Items.Select(i => i.Coord)]);
                }

                int idx = -1;
                for (int i = 0; i < activeWave.Items.Length; i++)
                {
                    SimulPlacementItemPlan item = activeWave.Items[i];
                    if (t >= item.StartMs && t < item.StartMs + item.DurationMs)
                    {
                        idx = i;
                        break;
                    }
                }

                if (idx < 0)
                {
                    for (int i = 0; i < activeWave.Items.Length; i++)
                    {
                        SimulPlacementItemPlan item = activeWave.Items[i];
                        if (t < item.StartMs + item.DurationMs)
                        {
                            idx = i;
                            break;
                        }
                    }
                }

                if (idx < 0)
                {
                    idx = activeWave.Items.Length - 1;
                }

                return ($"wave-item:{activeWaveIndex}:{idx}", [activeWave.Items[idx].Coord]);
            }

            case SimulPhaseKind.Resonance when activeResonance is not null:
            {
                var coords = new List<Coord>();
                var seen = new HashSet<Coord>();
                void AddUnique(Coord c)
                {
                    if (seen.Add(c))
                    {
                        coords.Add(c);
                    }
                }

                foreach (SimulTerraformOutcome tf in activeResonance.AppliedTerraforms)
                {
                    AddUnique(tf.Op.Kind is SimulTerraformKind.AddFence or SimulTerraformKind.RemoveFence
                        ? tf.Op.Edge.A
                        : tf.Op.Cell);
                }

                foreach (SimulLineEffect line in activeResonance.NewLines)
                {
                    AddUnique(line.Cells.Length > 0 ? line.Cells[line.Cells.Length / 2] : line.Start);
                }

                foreach (SimulSanctuaryEffect s in activeResonance.NewSanctuaries)
                {
                    AddUnique(s.Cells.Length > 0 ? s.Cells[s.Cells.Length / 2] : s.A);
                }

                foreach (SimulComboEffect combo in activeResonance.NewCombos)
                {
                    AddUnique(combo.Primary);
                }

                foreach (SimulAuraEffect aura in activeResonance.NewAuras)
                {
                    if (aura.Anchors.Length > 0)
                    {
                        AddUnique(aura.Anchors[0]);
                    }
                    else if (aura.Cells.Length > 0)
                    {
                        AddUnique(aura.Cells[0]);
                    }
                }

                if (coords.Count == 0)
                {
                    return (null, []);
                }

                (int spanX, int spanY) = CoordSpan(coords);
                return spanX <= 12 && spanY <= 12
                    ? ("resonance", [.. coords])
                    : ("resonance", [coords[0]]);
            }

            case SimulPhaseKind.Capture when activeCapture is { Cells.IsEmpty: false }:
                return ($"capture:{activeCaptureIndex}", activeCapture.Cells);

            case SimulPhaseKind.TerritoryRelic when activeTr is not null:
            {
                var coords = new List<Coord>();
                var seen = new HashSet<Coord>();
                foreach (SimulRelicChange p in activeTr.Picked)
                {
                    if (p.Cell is { } c && seen.Add(c))
                    {
                        coords.Add(c);
                    }
                }

                foreach (SimulRelicChange d in activeTr.Dropped)
                {
                    if (d.Cell is { } c && seen.Add(c))
                    {
                        coords.Add(c);
                    }
                }

                if (coords.Count == 0)
                {
                    foreach ((Coord c, PlayerId _) in activeTr.LockedAdded)
                    {
                        if (seen.Add(c))
                        {
                            coords.Add(c);
                        }
                    }
                }

                if (coords.Count == 0)
                {
                    return (null, []);
                }

                (int spanX, int spanY) = CoordSpan(coords);
                return spanX <= 12 && spanY <= 12
                    ? ("territory-relic", [.. coords])
                    : ("territory-relic", [coords[0]]);
            }

            default:
                return (null, []);
        }
    }

    private static (int SpanX, int SpanY) CoordSpan(IEnumerable<Coord> coords)
    {
        int minX = int.MaxValue;
        int maxX = int.MinValue;
        int minY = int.MaxValue;
        int maxY = int.MinValue;
        foreach (Coord c in coords)
        {
            if (c.X < minX) minX = c.X;
            if (c.X > maxX) maxX = c.X;
            if (c.Y < minY) minY = c.Y;
            if (c.Y > maxY) maxY = c.Y;
        }

        return minX <= maxX ? (maxX - minX, maxY - minY) : (0, 0);
    }

    private static SimulActiveConflictState? EvaluateConflict(SimulSettlementPlan plan, int t)
    {
        if (plan.Conflicts.IsEmpty || t < plan.ConflictStartMs || t >= plan.ConflictEndMs)
        {
            return null;
        }

        // 末尾统一拉回镜头
        SimulConflictPlan last = plan.Conflicts[^1];
        if (t >= last.EndMs)
        {
            int outP = RatioPermille(t - last.EndMs, SimulSettlementPlan.CameraZoomOutMs);
            return new SimulActiveConflictState(
                last.Coord,
                SimulConflictSubStage.ZoomOut,
                FullPermille - outP,
                FullPermille - outP,
                [],
                [],
                null,
                0,
                0,
                0,
                last.Winner)
            {
                SubStageProgressPermille = outP,
            };
        }

        SimulConflictPlan? active = null;
        foreach (SimulConflictPlan c in plan.Conflicts)
        {
            if (t >= c.StartMs && t < c.EndMs)
            {
                active = c;
                break;
            }
        }

        if (active is null)
        {
            return null;
        }

        SimulConflictSubStage sub;
        int subP = 0;
        int camZoom = FullPermille;
        int dim = FullPermille;
        int diceP = 0;
        int clashP = 0;
        int claimP = 0;
        SimulDiceRound? activeDice = null;
        ImmutableArray<Coord>.Builder supportCells = ImmutableArray.CreateBuilder<Coord>();
        ImmutableArray<SimulSupportPulse>.Builder supportPulses = ImmutableArray.CreateBuilder<SimulSupportPulse>();

        if (t < active.CameraInEndMs)
        {
            sub = SimulConflictSubStage.ZoomIn;
            int p = RatioPermille(t - active.StartMs, active.CameraInEndMs - active.StartMs);
            subP = p;
            camZoom = active.IsFirstConflict ? p : FullPermille;
            dim = active.IsFirstConflict ? p : FullPermille;
        }
        else if (t < active.BaseEndMs)
        {
            sub = SimulConflictSubStage.Base;
            subP = RatioPermille(t - active.CameraInEndMs, active.BaseEndMs - active.CameraInEndMs);
        }
        else if (t < active.RevealEndMs)
        {
            sub = SimulConflictSubStage.Steps;
            subP = RatioPermille(t - active.BaseEndMs, active.RevealEndMs - active.BaseEndMs);
        }
        else if (active.Dice is { } dice && t < active.DiceEndMs)
        {
            sub = SimulConflictSubStage.Dice;
            subP = active.DiceStartMs is int ds && active.DiceEndMs is int de
                ? RatioPermille(t - ds, de - ds)
                : 0;
            foreach (SimulDiceRound dr in dice.Rounds)
            {
                if (t >= dr.StartMs && t < dr.StartMs + dr.DurationMs)
                {
                    activeDice = dr;
                    diceP = RatioPermille(t - dr.StartMs, dr.DurationMs);
                    break;
                }
            }
        }
        else if (t < active.ClashEndMs)
        {
            sub = SimulConflictSubStage.Clash;
            clashP = RatioPermille(t - active.ClashStartMs, active.ClashEndMs - active.ClashStartMs);
            subP = clashP;
        }
        else
        {
            sub = SimulConflictSubStage.Claim;
            claimP = RatioPermille(t - active.ClashEndMs, active.ClaimEndMs - active.ClashEndMs);
            subP = claimP;
        }

        int maxDie = activeDice is { Rolls.IsEmpty: false }
            ? activeDice.Rolls.Max(r => r.Value)
            : 0;

        ImmutableArray<SimulActiveConflictEntrant>.Builder entrants = ImmutableArray.CreateBuilder<SimulActiveConflictEntrant>(active.Entrants.Length);
        foreach (SimulConflictEntrantPlan e in active.Entrants)
        {
            int shownPower = 0;
            string? activeLabel = null;
            string? activeKind = null;
            int stepP = 0;
            bool stepIsMul = false;

            foreach (SimulConflictStepBeat beat in e.Steps)
            {
                if (t >= beat.StartMs)
                {
                    shownPower = beat.RunningPower;
                    if (t < beat.StartMs + beat.DurationMs)
                    {
                        activeLabel = beat.Label;
                        activeKind = beat.Kind;
                        stepP = RatioPermille(t - beat.StartMs, beat.DurationMs);
                        stepIsMul = beat.IsMultiplier;
                        if (!beat.SupportCells.IsDefaultOrEmpty)
                        {
                            supportCells.AddRange(beat.SupportCells);
                            foreach (Coord sc in beat.SupportCells)
                            {
                                supportPulses.Add(new SimulSupportPulse(sc, e.Player, stepP));
                            }
                        }
                    }
                }
            }

            if (sub == SimulConflictSubStage.ZoomIn)
            {
                shownPower = 0;
            }

            int? dieVal = null;
            bool isDiceLeader = false;
            bool elimBeforeDice = false;
            if (activeDice is not null)
            {
                bool rolled = false;
                foreach (SimulDieRoll dr in activeDice.Rolls)
                {
                    if (dr.Player == e.Player)
                    {
                        dieVal = dr.Value;
                        isDiceLeader = dr.Value == maxDie;
                        rolled = true;
                        break;
                    }
                }

                elimBeforeDice = !rolled;
            }

            entrants.Add(new SimulActiveConflictEntrant(
                e.Player,
                e.Type,
                shownPower,
                e.FinalPower,
                e.IsWinner,
                activeLabel,
                activeKind,
                stepP)
            {
                IsBuilding = SimulSettlementPlan.IsBuildingPiece(e.Type),
                StepIsMultiplier = stepIsMul,
                ActiveDieValue = dieVal,
                IsDiceLeader = isDiceLeader,
                IsEliminatedBeforeDice = elimBeforeDice,
            });
        }

        return new SimulActiveConflictState(
            active.Coord,
            sub,
            camZoom,
            dim,
            supportCells.ToImmutable(),
            entrants.ToImmutable(),
            activeDice,
            diceP,
            clashP,
            claimP,
            active.Winner)
        {
            SubStageProgressPermille = subP,
            ActiveSupportPulses = supportPulses.ToImmutable(),
        };
    }

    private static SimulSummaryOverlayState? EvaluateSummary(SimulSummaryPlan sum, int t)
    {
        if (t < sum.StartMs || t >= sum.FadeEndMs)
        {
            return null;
        }

        int alpha = FullPermille;
        if (t < sum.OpenEndMs)
        {
            alpha = RatioPermille(t - sum.StartMs, sum.OpenEndMs - sum.StartMs);
        }
        else if (t >= sum.HoldEndMs)
        {
            alpha = FullPermille - RatioPermille(t - sum.HoldEndMs, sum.FadeEndMs - sum.HoldEndMs);
        }

        int landP = sum.LandEndMs > sum.BaselineEndMs
            ? RatioPermille(t - sum.BaselineEndMs, sum.LandEndMs - sum.BaselineEndMs)
            : (t >= sum.BaselineEndMs ? FullPermille : 0);
        int scoreP = sum.ScoreEndMs > sum.LandEndMs
            ? RatioPermille(t - sum.LandEndMs, sum.ScoreEndMs - sum.LandEndMs)
            : (t >= sum.LandEndMs ? FullPermille : 0);
        int reorderP = sum.ReorderEndMs > sum.ScoreEndMs
            ? RatioPermille(t - sum.ScoreEndMs, sum.ReorderEndMs - sum.ScoreEndMs)
            : (t >= sum.ScoreEndMs ? FullPermille : 0);

        int holdRemaining = t >= sum.HoldEndMs
            ? 0
            : t <= sum.ReorderEndMs
                ? FullPermille
                : FullPermille - RatioPermille(t - sum.ReorderEndMs, sum.HoldEndMs - sum.ReorderEndMs);

        bool canInteract = t >= sum.OpenEndMs && t < sum.HoldEndMs;
        bool showDeltas = t >= sum.BaselineEndMs;
        bool showRankChange = reorderP > 0;

        ImmutableArray<SimulSummaryRowState>.Builder rows = ImmutableArray.CreateBuilder<SimulSummaryRowState>(sum.Rows.Length);
        for (int i = 0; i < sum.Rows.Length; i++)
        {
            SimulSummaryRowPlan r = sum.Rows[i];
            int shownLand = r.OldTerritory + ((r.NewTerritory - r.OldTerritory) * landP / FullPermille);
            BigInteger shownPower = PowerInterpolation.Lerp(r.OldPower, r.NewPower, scoreP);
            rows.Add(new SimulSummaryRowState(
                r.Player,
                r.Status,
                shownLand,
                r.NewTerritory - r.OldTerritory,
                shownPower,
                r.NewPower - r.OldPower,
                r.OldRank,
                r.NewRank,
                i));
        }

        return new SimulSummaryOverlayState(
            alpha,
            holdRemaining,
            canInteract,
            showDeltas,
            showRankChange,
            rows.MoveToImmutable());
    }

    private static SimulPhaseKind ResolvePhase(SimulSettlementPlan plan, int t, out int elapsed, out int duration)
    {
        if (t < plan.OrderEndMs && plan.OrderEndMs > plan.OrderStartMs)
        {
            elapsed = t - plan.OrderStartMs;
            duration = plan.OrderEndMs - plan.OrderStartMs;
            return SimulPhaseKind.Order;
        }

        if (t < plan.PlacementEndMs && plan.PlacementEndMs > plan.PlacementStartMs)
        {
            elapsed = t - plan.PlacementStartMs;
            duration = plan.PlacementEndMs - plan.PlacementStartMs;
            return SimulPhaseKind.Placement;
        }

        if (t < plan.ConflictEndMs && plan.ConflictEndMs > plan.ConflictStartMs)
        {
            elapsed = t - plan.ConflictStartMs;
            duration = plan.ConflictEndMs - plan.ConflictStartMs;
            return SimulPhaseKind.Conflict;
        }

        if (!plan.Resonance.IsEmpty && t < plan.Resonance.StartMs + plan.Resonance.DurationMs)
        {
            elapsed = t - plan.Resonance.StartMs;
            duration = plan.Resonance.DurationMs;
            return SimulPhaseKind.Resonance;
        }

        if (t < plan.CaptureEndMs && plan.CaptureEndMs > plan.CaptureStartMs)
        {
            elapsed = t - plan.CaptureStartMs;
            duration = plan.CaptureEndMs - plan.CaptureStartMs;
            return SimulPhaseKind.Capture;
        }

        if (plan.TerritoryRelic.DurationMs > 0 && t < plan.TerritoryRelic.StartMs + plan.TerritoryRelic.DurationMs)
        {
            elapsed = t - plan.TerritoryRelic.StartMs;
            duration = plan.TerritoryRelic.DurationMs;
            return SimulPhaseKind.TerritoryRelic;
        }

        if (t < plan.Summary.FadeEndMs)
        {
            elapsed = t - plan.Summary.StartMs;
            duration = plan.Summary.DurationMs;
            return SimulPhaseKind.Summary;
        }

        if (t < plan.RankingSync.EndMs)
        {
            elapsed = t - plan.RankingSync.StartMs;
            duration = plan.RankingSync.DurationMs;
            return SimulPhaseKind.RankingSync;
        }

        elapsed = 0;
        duration = 0;
        return SimulPhaseKind.None;
    }

    private static int RatioPermille(int elapsed, int total) =>
        total <= 0 ? FullPermille : Math.Clamp(elapsed * FullPermille / total, 0, FullPermille);
}
