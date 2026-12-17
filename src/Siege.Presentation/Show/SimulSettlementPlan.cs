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

/// <summary>两段六阶段回合结算演出的阶段枚举（2026-11-21-clash-turn-settlement-presentation-design.md）。</summary>
public enum SimulPhaseKind
{
    None,
    Order,
    Placement,
    Conflict,
    Resonance,
    Capture,
    TerritoryRelic,
    Summary,
    RankingSync,
}

/// <summary>回合结算演出中跨过关键帧时发出的音效提示。</summary>
public enum SimulShowCue
{
    OrderShift,
    PlaceUnit,
    PlaceBuilding,
    ConflictOmen,
    ConflictZoomIn,
    PowerTick,
    DiceRoll,
    DiceWin,
    ClashAttack,
    ClashKo,
    TerraformApply,
    FieldResonance,
    FieldCollapse,
    CaptureBoom,
    TerritoryLock,
    RelicGain,
    RelicLost,
    RelicPulse,
    RelicMultPulse,
    SettlementOpen,
    ScoreRoll,
    RankSwap,
    RankingSync,
}

/// <summary>Phase 0：军旗导致的顺位调整单步计划（900 ms）。</summary>
public sealed record SimulOrderStepPlan(
    PlayerId Player,
    int FromRank,
    int ToRank,
    int BannerCount,
    int StartMs,
    int DurationMs);

/// <summary>Phase 1：单枚部署落子计划（撞车格在此只亮预兆不正式落盘）。</summary>
public sealed record SimulPlacementItemPlan(
    PlayerId Owner,
    PieceType Type,
    Coord Coord,
    bool IsBuilding,
    bool IsContested,
    int ArrivalIndex,
    int TotalContenders,
    bool TriggersCollision,
    int ConflictIndex,
    int StartMs,
    int DurationMs);

/// <summary>Phase 1：单个非空席位的连续落子波次。</summary>
public sealed record SimulPlacementWavePlan(
    PlayerId Player,
    int StartMs,
    int DurationMs,
    ImmutableArray<SimulPlacementItemPlan> Items);

/// <summary>Phase 2：冲突中一名投入者的一步战力演绎节拍。</summary>
public sealed record SimulConflictStepBeat(
    string Kind,
    string Label,
    int DeltaOrFactor,
    int RunningPower,
    int? RelicId,
    RelicKind? RelicKind,
    ImmutableArray<Coord> SupportCells,
    int StartMs,
    int DurationMs)
{
    /// <summary>该步骤是否为乘法倍率步（如军旗 ×2）。</summary>
    public bool IsMultiplier { get; init; }
}

/// <summary>Phase 2：冲突中一名投入者的完整战力展示计划。</summary>
public sealed record SimulConflictEntrantPlan(
    PlayerId Player,
    PieceType Type,
    int FinalPower,
    bool IsWinner,
    ImmutableArray<SimulConflictStepBeat> Steps);

/// <summary>Phase 2：并列掷骰单轮。</summary>
public sealed record SimulDiceRound(
    int RoundIndex,
    ImmutableArray<SimulDieRoll> Rolls,
    bool IsFinal,
    int StartMs,
    int DurationMs);

/// <summary>Phase 2：并列掷骰全程。</summary>
public sealed record SimulConflictDicePlan(
    ImmutableArray<SimulDiceRound> Rounds,
    int StartMs,
    int DurationMs);

/// <summary>Phase 2：单格冲突战完整时间线计划。</summary>
public sealed record SimulConflictPlan(
    Coord Coord,
    PlayerId Winner,
    PieceType WinnerType,
    bool IsFirstConflict,
    int StartMs,
    int CameraInEndMs,
    int BaseEndMs,
    int RevealEndMs,
    int? DiceStartMs,
    int? DiceEndMs,
    int ClashStartMs,
    int ClashEndMs,
    int ClaimEndMs,
    int EndMs,
    ImmutableArray<SimulConflictEntrantPlan> Entrants,
    SimulConflictDicePlan? Dice);

/// <summary>Phase 2.5：落盘与冲突声明之后的自动永久改地及多子场域共鸣节拍（无变化时 0 ms 自动跳过）。</summary>
public sealed record SimulResonancePlan(
    int StartMs,
    int DurationMs,
    ImmutableArray<SimulTerraformOutcome> AppliedTerraforms,
    ImmutableArray<SimulLineEffect> NewLines,
    ImmutableArray<SimulSanctuaryEffect> NewSanctuaries,
    ImmutableArray<SimulComboEffect> NewCombos,
    ImmutableArray<SimulAuraEffect> NewAuras)
{
    public static readonly SimulResonancePlan Empty = new(0, 0, [], [], [], [], []);

    public bool HasNewFields =>
        !NewLines.IsEmpty || !NewSanctuaries.IsEmpty || !NewCombos.IsEmpty || !NewAuras.IsEmpty;

    public bool IsEmpty => DurationMs <= 0 || (AppliedTerraforms.IsEmpty && !HasNewFields);
}

/// <summary>Phase 3：因关键节点被围杀移除而断裂消散的多子地图效果。</summary>
public sealed record SimulFieldCollapsePlan(
    ImmutableArray<SimulLineEffect> CollapsedLines,
    ImmutableArray<SimulSanctuaryEffect> CollapsedSanctuaries,
    ImmutableArray<SimulAuraEffect> CollapsedAuras)
{
    public static readonly SimulFieldCollapsePlan Empty = new([], [], []);

    /// <summary>Phase 3 节点移除导致失活的跨兵种组合。</summary>
    public ImmutableArray<SimulComboEffect> CollapsedCombos { get; init; } = [];

    public bool IsEmpty =>
        CollapsedLines.IsEmpty && CollapsedSanctuaries.IsEmpty && CollapsedAuras.IsEmpty && CollapsedCombos.IsEmpty;
}

/// <summary>Phase 3：围杀或孤立自绝的一步（900 ms，多枚按 80 ms 错开）。</summary>
public sealed record SimulCaptureGroupPlan(
    PlayerId? By,
    bool SelfCapture,
    ImmutableArray<CapturedStone> Stones,
    int StartMs,
    int DurationMs)
{
    /// <summary>执行本组围杀时周边的施压单位快照（自绝时为空）。</summary>
    public ImmutableArray<SimulCaptureAssailant> Assailants { get; init; } = [];
}

/// <summary>Phase 4：活形锁定与地图信物变化计划（800 ms，无变化时为 0 ms）。</summary>
public sealed record SimulTerritoryRelicPlan(
    int StartMs,
    int DurationMs,
    ImmutableArray<(Coord Coord, PlayerId Owner)> LockedAdded,
    ImmutableArray<Coord> LockedRemoved,
    ImmutableArray<SimulRelicChange> Picked,
    ImmutableArray<SimulRelicChange> Dropped);

/// <summary>Phase 5a/5b：极简结算面板与右侧排行同步的单名玩家数据。</summary>
public sealed record SimulSummaryRowPlan(
    PlayerId Player,
    PlayerStatus Status,
    int OldTerritory,
    int NewTerritory,
    BigInteger OldPower,
    BigInteger NewPower,
    BigInteger TerritoryDelta,
    BigInteger GroupDelta,
    int? OldRank,
    int? NewRank);

/// <summary>Phase 5a：居中极简结算面板时间线计划。</summary>
public sealed record SimulSummaryPlan(
    int StartMs,
    int OpenEndMs,
    int BaselineEndMs,
    int LandEndMs,
    int ScoreEndMs,
    int ReorderEndMs,
    int HoldEndMs,
    int FadeEndMs,
    ImmutableArray<SimulSummaryRowPlan> Rows)
{
    public int DurationMs => FadeEndMs - StartMs;
}

/// <summary>Phase 5b：关闭总结面板后右侧排行同步时间线（900 ms）。</summary>
public sealed record SimulRankingSyncPlan(
    int StartMs,
    int DurationMs,
    ImmutableArray<SimulSummaryRowPlan> Rows)
{
    public int EndMs => StartMs + DurationMs;
}

/// <summary>
/// 回合结算两段六阶段纯呈现时间线编译器（2026-11-21-clash-turn-settlement-presentation-design.md）：
/// 所有无变化阶段均自动压缩为 0 ms 跳过；全程仅用整数毫秒，不含任何浮点数。
/// </summary>
public sealed record SimulSettlementPlan(
    int Round,
    bool IsQuietRound,
    int TotalDurationMs,
    ImmutableDictionary<Coord, Occupant> PreBoardPieces,
    ImmutableDictionary<Coord, Occupant> PostBoardPieces,
    ImmutableArray<SimulOrderStepPlan> OrderSteps,
    int OrderStartMs,
    int OrderEndMs,
    ImmutableArray<SimulPlacementWavePlan> PlacementWaves,
    int PlacementStartMs,
    int PlacementEndMs,
    ImmutableArray<SimulConflictPlan> Conflicts,
    int ConflictStartMs,
    int ConflictEndMs,
    ImmutableArray<SimulCaptureGroupPlan> CaptureGroups,
    int CaptureStartMs,
    int CaptureEndMs,
    SimulTerritoryRelicPlan TerritoryRelic,
    SimulSummaryPlan Summary,
    SimulRankingSyncPlan RankingSync)
{
    /// <summary>Phase 2.5 多子共鸣与自动改地节拍（无变化自动跳过）。</summary>
    public SimulResonancePlan Resonance { get; init; } = SimulResonancePlan.Empty;

    /// <summary>Phase 3 因节点移除而碎裂消散的连线/圣域/光环。</summary>
    public SimulFieldCollapsePlan CollapsedFields { get; init; } = SimulFieldCollapsePlan.Empty;

    /// <summary>回合开始时（S0）盘面的动态场域叠层。</summary>
    public SimulFieldOverlayView FieldBeforeOverlay { get; init; } = SimulFieldOverlayView.Empty;

    /// <summary>Phase 2.5 落盘与改地之后、围杀之前的新增动态场域叠层。</summary>
    public SimulFieldOverlayView FieldPreCaptureOverlay { get; init; } = SimulFieldOverlayView.Empty;

    /// <summary>Phase 3 围杀重算并稳定后的终态动态场域叠层。</summary>
    public SimulFieldOverlayView FieldAfterOverlay { get; init; } = SimulFieldOverlayView.Empty;

    public const int OrderShiftMs = 900;
    public const int ResonanceMs = 1350;
    public const int SeatGapMs = 500;
    public const int WaveLeadMs = 300;
    public const int PieceDropMs = 400;
    public const int PieceStaggerMs = 300;
    public const int CameraZoomInMs = 680;
    public const int CameraPanMs = 600;
    public const int CameraZoomOutMs = 600;
    public const int ConflictBaseBeatMs = 440;
    public const int MinMulStepMs = 520;
    public const int DiceAnnounceMs = 360;
    public const int DiceFirstRollMs = 1100;
    public const int DiceRerollMs = 700;
    public const int DiceWinMs = 360;
    public const int ClashAttackMs = 840;
    public const int ClashClaimMs = 680;
    public const int CaptureGroupMs = 900;
    public const int CaptureStaggerMs = 80;
    public const int TerritoryRelicMs = 800;
    public const int SummaryOpenMs = 360;
    public const int SummaryBaselineMs = 420;
    public const int SummaryLandCascadeMs = 320;
    public const int SummaryScoreCascadeMs = 480;
    public const int SummaryReorderMs = 850;
    public const int SummaryHoldMs = 3600;
    public const int SummaryFadeMs = 280;
    public const int RankingSyncMs = 900;

    private static readonly int[] StepAccelerationMs = [560, 500, 440, 380, 320, 280];

    /// <summary>判断某载体类型在新玩法（或经典回退）中是否属于建筑类别。</summary>
    public static bool IsBuildingPiece(PieceType type) =>
        SimulUnitCodec.TryFromCarrier(type, out SimulUnitType unit)
            ? SimulUnitCatalog.CategoryOf(unit) == SimulUnitCategory.Building
            : type == PieceType.Fortress;

    public static int StepDurationFor(int stepIndex, bool isMul)
    {
        int raw = stepIndex < StepAccelerationMs.Length ? StepAccelerationMs[stepIndex] : StepAccelerationMs[^1];
        return isMul ? Math.Max(raw, MinMulStepMs) : raw;
    }

    public static SimulSettlementPlan Build(MatchPublicView before, SimulRoundReport report, MatchPublicView after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(after);

        ImmutableDictionary<Coord, Occupant> prePieces = SnapshotPieces(before.Board);
        ImmutableDictionary<Coord, Occupant> postPieces = SnapshotPieces(after.Board);

        int cursor = 0;

        // Phase 0: 顺位变动（本回合军旗调序）
        int orderStart = cursor;
        ImmutableArray<SimulOrderStepPlan>.Builder orderSteps = ImmutableArray.CreateBuilder<SimulOrderStepPlan>();
        if (report.OrderFormation is { Steps.IsEmpty: false } formation)
        {
            ImmutableArray<PlayerId> runningOrder = formation.Base;
            foreach (SimulOrderStep step in formation.Steps)
            {
                if (!step.Moved)
                {
                    runningOrder = step.After;
                    continue;
                }

                int fromIdx = runningOrder.IndexOf(step.Player);
                int toIdx = step.After.IndexOf(step.Player);
                orderSteps.Add(new SimulOrderStepPlan(step.Player, fromIdx + 1, toIdx + 1, 1, cursor, OrderShiftMs));
                cursor += OrderShiftMs;
                runningOrder = step.After;
            }
        }

        int orderEnd = cursor;

        // 冲突索引映射（按坐标序排列，与两段式一致）
        ImmutableArray<SimulConflict> sortedConflicts = [.. report.Conflicts.OrderBy(c => c.Cell)];
        Dictionary<Coord, int> conflictIndexByCell = [];
        for (int i = 0; i < sortedConflicts.Length; i++)
        {
            conflictIndexByCell[sortedConflicts[i].Cell] = i;
        }

        Dictionary<Coord, int> totalContenders = [];
        foreach (SimulRevealedBatch batch in report.Batches)
        {
            foreach (Placement p in batch.Placements)
            {
                totalContenders[p.Coord] = totalContenders.TryGetValue(p.Coord, out int cur) ? cur + 1 : 1;
            }
        }

        // Phase 1: 按顺位落子波次（撞车格仅在到达序号 >= 1 时亮起火花与交叉双剑预兆，不落正式盘面）
        int placementStart = cursor;
        ImmutableArray<SimulPlacementWavePlan>.Builder waves = ImmutableArray.CreateBuilder<SimulPlacementWavePlan>();
        Dictionary<Coord, int> arrivals = [];
        int waveCount = 0;
        foreach (SimulRevealedBatch batch in report.Batches)
        {
            if (batch.Placements.IsEmpty)
            {
                continue;
            }

            if (waveCount > 0)
            {
                cursor += SeatGapMs;
            }

            int waveStart = cursor;
            ImmutableArray<SimulPlacementItemPlan>.Builder items = ImmutableArray.CreateBuilder<SimulPlacementItemPlan>(batch.Placements.Length);
            int maxEnd = waveStart + WaveLeadMs;
            for (int i = 0; i < batch.Placements.Length; i++)
            {
                Placement p = batch.Placements[i];
                int itemStart = waveStart + WaveLeadMs + (i * PieceStaggerMs);
                int itemEnd = itemStart + PieceDropMs;
                if (itemEnd > maxEnd)
                {
                    maxEnd = itemEnd;
                }

                bool contested = conflictIndexByCell.TryGetValue(p.Coord, out int cIdx);
                int arr = contested ? (arrivals.TryGetValue(p.Coord, out int prevArr) ? prevArr : 0) : 0;
                if (contested)
                {
                    arrivals[p.Coord] = arr + 1;
                }

                int total = totalContenders.TryGetValue(p.Coord, out int tc) ? tc : 1;
                items.Add(new SimulPlacementItemPlan(
                    batch.Player,
                    p.Type,
                    p.Coord,
                    IsBuilding: IsBuildingPiece(p.Type),
                    IsContested: contested,
                    ArrivalIndex: arr,
                    TotalContenders: total,
                    TriggersCollision: contested && arr >= 1,
                    ConflictIndex: contested ? cIdx : -1,
                    StartMs: itemStart,
                    DurationMs: PieceDropMs));
            }

            waves.Add(new SimulPlacementWavePlan(batch.Player, waveStart, maxEnd - waveStart, items.MoveToImmutable()));
            cursor = maxEnd;
            waveCount++;
        }

        int placementEnd = cursor;

        // 建立信物 ID -> 种类查询表，供冲突节拍识别战鼓/军旗
        Dictionary<int, RelicKind> relicKinds = [];
        foreach (SimulLoadoutView lo in report.Loadouts)
        {
            foreach (SimulHeldRelic h in lo.Held)
            {
                relicKinds[h.Id] = h.Kind;
            }
        }

        // Phase 2: 冲突战逐格推演（镜推入 → 基础战力 → 加速步骤 → 掷骰 → 交锋与KO → 胜者落定 → 镜拉回）
        int conflictStart = cursor;
        ImmutableArray<SimulConflictPlan>.Builder conflictPlans = ImmutableArray.CreateBuilder<SimulConflictPlan>(sortedConflicts.Length);
        if (!sortedConflicts.IsEmpty)
        {
            for (int i = 0; i < sortedConflicts.Length; i++)
            {
                SimulConflict c = sortedConflicts[i];
                bool isFirst = i == 0;
                int cStart = cursor;
                cursor += isFirst ? CameraZoomInMs : CameraPanMs;
                int cameraInEnd = cursor;
                int baseStart = cursor;
                cursor += ConflictBaseBeatMs;
                int baseEnd = cursor;

                // 先建每人步骤（按结算顺位排，找不到顺位时按玩家号），同时按顺序给非 base 步骤分配起止时刻。
                List<SimulConflictEntrant> orderedEntrants =
                [
                    .. c.Entrants.OrderBy(e =>
                    {
                        int ord = report.Order.IndexOf(e.Player);
                        return ord >= 0 ? ord : int.MaxValue;
                    }).ThenBy(e => e.Player.Value),
                ];

                Dictionary<PlayerId, List<SimulConflictStepBeat>> entrantBeats = orderedEntrants.ToDictionary(e => e.Player, _ => new List<SimulConflictStepBeat>());
                int stepGlobalIndex = 0;

                foreach (SimulConflictEntrant entrant in orderedEntrants)
                {
                    ImmutableArray<SimulConflictStep> steps = entrant.Steps;
                    if (steps.IsDefaultOrEmpty)
                    {
                        entrantBeats[entrant.Player].Add(new SimulConflictStepBeat(
                            "base",
                            $"{SimulTexts.UnitName(entrant.Type)} 基础 {entrant.BasePower}",
                            entrant.BasePower,
                            entrant.BasePower,
                            null,
                            null,
                            [],
                            baseStart,
                            ConflictBaseBeatMs));

                        int running = entrant.BasePower;
                        if (entrant.Support > 0)
                        {
                            running += entrant.Support;
                            int dur = StepDurationFor(stepGlobalIndex++, isMul: false);
                            entrantBeats[entrant.Player].Add(new SimulConflictStepBeat(
                                "support",
                                $"邻接支援 +{entrant.Support}",
                                entrant.Support,
                                running,
                                null,
                                null,
                                [],
                                cursor,
                                dur));
                            cursor += dur;
                        }

                        if (entrant.RelicBonus != 0)
                        {
                            running += entrant.RelicBonus;
                            int dur = StepDurationFor(stepGlobalIndex++, isMul: false);
                            entrantBeats[entrant.Player].Add(new SimulConflictStepBeat(
                                "relic",
                                $"信物 +{entrant.RelicBonus}",
                                entrant.RelicBonus,
                                running,
                                null,
                                null,
                                [],
                                cursor,
                                dur));
                            cursor += dur;
                        }

                        continue;
                    }

                    foreach (SimulConflictStep step in steps)
                    {
                        if (step.Kind == "base")
                        {
                            entrantBeats[entrant.Player].Add(new SimulConflictStepBeat(
                                "base",
                                step.Label,
                                step.Operand,
                                step.After,
                                null,
                                null,
                                [],
                                baseStart,
                                ConflictBaseBeatMs));
                        }
                        else
                        {
                            bool isMul = step.Op == "mul";
                            int dur = StepDurationFor(stepGlobalIndex++, isMul);
                            RelicKind? rk = step.RelicId is { } rid && relicKinds.TryGetValue(rid, out RelicKind foundKind)
                                ? foundKind
                                : isMul ? RelicKind.Banner : step.Kind == "relic" ? RelicKind.WarDrum : null;
                            ImmutableArray<Coord> src = step.SourceCell is { } sc ? [sc] : [];
                            entrantBeats[entrant.Player].Add(new SimulConflictStepBeat(
                                step.Kind,
                                step.Label,
                                step.Operand,
                                step.After,
                                step.RelicId,
                                rk,
                                src,
                                cursor,
                                dur)
                            {
                                IsMultiplier = isMul,
                            });
                            cursor += dur;
                        }
                    }
                }

                int revealEnd = cursor;
                SimulConflictDicePlan? dicePlan = null;
                int? diceStart = null;
                int? diceEnd = null;
                if (!c.Rolls.IsEmpty)
                {
                    int dStart = cursor;
                    diceStart = dStart;
                    ImmutableArray<SimulDiceRound>.Builder roundBuilders = ImmutableArray.CreateBuilder<SimulDiceRound>(c.Rolls.Length);
                    for (int r = 0; r < c.Rolls.Length; r++)
                    {
                        bool isLast = r == c.Rolls.Length - 1;
                        int dur = (r == 0 ? DiceAnnounceMs + DiceFirstRollMs : DiceRerollMs) + (isLast ? DiceWinMs : 0);
                        roundBuilders.Add(new SimulDiceRound(r, c.Rolls[r], isLast, cursor, dur));
                        cursor += dur;
                    }

                    diceEnd = cursor;
                    dicePlan = new SimulConflictDicePlan(roundBuilders.MoveToImmutable(), dStart, cursor - dStart);
                }

                int clashStart = cursor;
                cursor += ClashAttackMs;
                int clashEnd = cursor;
                cursor += ClashClaimMs;
                int claimEnd = cursor;

                PieceType winnerType = c.EntrantOf(c.Winner).Type;
                ImmutableArray<SimulConflictEntrantPlan> entrantPlans =
                [
                    .. orderedEntrants.Select(e => new SimulConflictEntrantPlan(
                        e.Player,
                        e.Type,
                        e.Power,
                        e.Player == c.Winner,
                        [.. entrantBeats[e.Player]])),
                ];

                conflictPlans.Add(new SimulConflictPlan(
                    c.Cell,
                    c.Winner,
                    winnerType,
                    isFirst,
                    cStart,
                    cameraInEnd,
                    baseEnd,
                    revealEnd,
                    diceStart,
                    diceEnd,
                    clashStart,
                    clashEnd,
                    claimEnd,
                    claimEnd,
                    entrantPlans,
                    dicePlan));
            }

            cursor += CameraZoomOutMs;
        }

        int conflictEnd = cursor;

        // Phase 2.5: 多子自动永久改地与动态场域共鸣节拍（无变化则 0 ms 自动跳过）
        SimulFieldOverlayView fieldBeforeOverlay = ToOverlay(report.FieldBefore);
        SimulFieldOverlayView fieldPreCaptureOverlay = ToOverlay(report.FieldPreCapture ?? report.FieldAfter);
        SimulFieldOverlayView fieldAfterOverlay = ToOverlay(report.FieldAfter);
        ImmutableArray<SimulTerraformOutcome> appliedTerraforms = [.. report.Terraforms.Where(t => t.Applied)];
        SimulResonancePlan resonance = BuildResonance(
            cursor,
            appliedTerraforms,
            report.FieldBefore is not null ? fieldBeforeOverlay : SimulFieldOverlayView.Empty,
            report.FieldBefore is not null && (report.FieldPreCapture ?? report.FieldAfter) is not null
                ? fieldPreCaptureOverlay
                : SimulFieldOverlayView.Empty);
        cursor += resonance.DurationMs;

        // Phase 3: 按顺位围杀 + 孤立自绝
        int captureStart = cursor;
        ImmutableArray<SimulCaptureGroupPlan>.Builder capturePlans = ImmutableArray.CreateBuilder<SimulCaptureGroupPlan>();
        foreach (SimulCaptureStep cap in report.Captures)
        {
            if (cap.Removed.IsEmpty)
            {
                continue;
            }

            capturePlans.Add(new SimulCaptureGroupPlan(cap.By, cap.IsIsolation, cap.Removed, cursor, CaptureGroupMs)
            {
                Assailants = cap.Assailants,
            });
            cursor += CaptureGroupMs;
        }

        int captureEnd = cursor;
        SimulFieldCollapsePlan collapsedFields = capturePlans.Count > 0 && report.FieldPreCapture is not null && report.FieldAfter is not null
            ? DiffCollapse(fieldPreCaptureOverlay, fieldAfterOverlay)
            : SimulFieldCollapsePlan.Empty;

        // Phase 4: 活形锁定与地图信物变化
        ImmutableArray<SimulRelicChange> gained = [.. report.RelicChanges.Where(r => r.Change == SimulRelicChangeKind.Acquired)];
        ImmutableArray<SimulRelicChange> lost = [.. report.RelicChanges.Where(r => r.Change == SimulRelicChangeKind.Lost)];
        bool hasTerritoryRelic = !report.LockedAdded.IsEmpty || !report.LockedRemoved.IsEmpty || !gained.IsEmpty || !lost.IsEmpty;
        int trStart = cursor;
        int trDur = hasTerritoryRelic ? TerritoryRelicMs : 0;
        cursor += trDur;
        var territoryRelic = new SimulTerritoryRelicPlan(trStart, trDur, report.LockedAdded, report.LockedRemoved, gained, lost);

        // Phase 5a: 极简结算面板 + Phase 5b: 右侧排行同步
        ImmutableArray<SimulSummaryRowPlan> summaryRows = BuildSummaryRows(before, report);
        bool anyLandDelta = summaryRows.Any(r => r.TerritoryDelta != BigInteger.Zero);
        bool anyPowerDelta = summaryRows.Any(r => r.NewPower != r.OldPower);
        bool anyRankChanged = summaryRows.Any(r => r.OldRank != r.NewRank);

        int sumStart = cursor;
        int openEnd = sumStart + SummaryOpenMs;
        int baselineEnd = openEnd + SummaryBaselineMs;
        int landEnd = baselineEnd + (anyLandDelta ? SummaryLandCascadeMs : 0);
        int scoreEnd = landEnd + (anyPowerDelta ? SummaryScoreCascadeMs : 0);
        int reorderEnd = scoreEnd + (anyRankChanged ? SummaryReorderMs : 0);
        int holdEnd = reorderEnd + SummaryHoldMs;
        int fadeEnd = holdEnd + SummaryFadeMs;
        cursor = fadeEnd;

        var summaryPlan = new SimulSummaryPlan(sumStart, openEnd, baselineEnd, landEnd, scoreEnd, reorderEnd, holdEnd, fadeEnd, summaryRows);

        int syncStart = cursor;
        cursor += RankingSyncMs;
        var rankingSync = new SimulRankingSyncPlan(syncStart, RankingSyncMs, summaryRows);

        bool quiet = orderSteps.Count == 0 && waves.Count == 0 && conflictPlans.Count == 0 && resonance.IsEmpty && capturePlans.Count == 0 && !hasTerritoryRelic;
        return new SimulSettlementPlan(
            report.Round,
            quiet,
            cursor,
            prePieces,
            postPieces,
            orderSteps.ToImmutable(),
            orderStart,
            orderEnd,
            waves.ToImmutable(),
            placementStart,
            placementEnd,
            conflictPlans.ToImmutable(),
            conflictStart,
            conflictEnd,
            capturePlans.ToImmutable(),
            captureStart,
            captureEnd,
            territoryRelic,
            summaryPlan,
            rankingSync)
        {
            Resonance = resonance,
            CollapsedFields = collapsedFields,
            FieldBeforeOverlay = fieldBeforeOverlay,
            FieldPreCaptureOverlay = fieldPreCaptureOverlay,
            FieldAfterOverlay = fieldAfterOverlay,
        };
    }

    private static SimulFieldOverlayView ToOverlay(SimulFieldMap? field) =>
        field is null ? SimulFieldOverlayView.Empty : new SimulFieldOverlayView(field.Lines, field.Sanctuaries, field.Combos, field.Auras);

    private static SimulResonancePlan BuildResonance(
        int startMs,
        ImmutableArray<SimulTerraformOutcome> appliedTerraforms,
        SimulFieldOverlayView before,
        SimulFieldOverlayView after)
    {
        ImmutableArray<SimulLineEffect> newLines = DiffNewLines(before.Lines, after.Lines);
        ImmutableArray<SimulSanctuaryEffect> newSanctuaries = DiffNewSanctuaries(before.Sanctuaries, after.Sanctuaries);
        ImmutableArray<SimulComboEffect> newCombos = DiffNewCombos(before.Combos, after.Combos);
        ImmutableArray<SimulAuraEffect> newAuras = DiffNewAuras(before.Auras, after.Auras);

        bool hasAny = !appliedTerraforms.IsEmpty || !newLines.IsEmpty || !newSanctuaries.IsEmpty || !newCombos.IsEmpty || !newAuras.IsEmpty;
        return hasAny
            ? new SimulResonancePlan(startMs, ResonanceMs, appliedTerraforms, newLines, newSanctuaries, newCombos, newAuras)
            : SimulResonancePlan.Empty;
    }

    private static SimulFieldCollapsePlan DiffCollapse(SimulFieldOverlayView preCapture, SimulFieldOverlayView postCapture) =>
        new(
            DiffNewLines(postCapture.Lines, preCapture.Lines),
            DiffNewSanctuaries(postCapture.Sanctuaries, preCapture.Sanctuaries),
            DiffNewAuras(postCapture.Auras, preCapture.Auras))
        {
            CollapsedCombos = DiffNewCombos(postCapture.Combos, preCapture.Combos),
        };

    private static ImmutableArray<SimulLineEffect> DiffNewLines(
        ImmutableArray<SimulLineEffect> baseline,
        ImmutableArray<SimulLineEffect> target)
    {
        if (target.IsEmpty) return [];
        var seen = baseline.Select(l => (l.Owner, l.Kind, l.Start, l.End)).ToHashSet();
        return [.. target.Where(l => !seen.Contains((l.Owner, l.Kind, l.Start, l.End)))];
    }

    private static ImmutableArray<SimulSanctuaryEffect> DiffNewSanctuaries(
        ImmutableArray<SimulSanctuaryEffect> baseline,
        ImmutableArray<SimulSanctuaryEffect> target)
    {
        if (target.IsEmpty) return [];
        var seen = baseline.Select(s => (s.Owner, s.A, s.B, s.C)).ToHashSet();
        return [.. target.Where(s => !seen.Contains((s.Owner, s.A, s.B, s.C)))];
    }

    private static ImmutableArray<SimulComboEffect> DiffNewCombos(
        ImmutableArray<SimulComboEffect> baseline,
        ImmutableArray<SimulComboEffect> target)
    {
        if (target.IsEmpty) return [];
        var seen = baseline.Select(c => (c.Owner, c.Kind, c.Primary, c.Secondary)).ToHashSet();
        return [.. target.Where(c => !seen.Contains((c.Owner, c.Kind, c.Primary, c.Secondary)))];
    }

    private static ImmutableArray<SimulAuraEffect> DiffNewAuras(
        ImmutableArray<SimulAuraEffect> baseline,
        ImmutableArray<SimulAuraEffect> target)
    {
        if (target.IsEmpty) return [];
        return [.. target.Where(a => !baseline.Any(b => b.Owner == a.Owner && b.Kind == a.Kind && b.Anchors.SequenceEqual(a.Anchors)))];
    }

    private static ImmutableDictionary<Coord, Occupant> SnapshotPieces(GameBoard board)
    {
        ImmutableDictionary<Coord, Occupant>.Builder b = ImmutableDictionary.CreateBuilder<Coord, Occupant>();
        foreach (Coord c in board.AllCoords())
        {
            if (board[c].Occupant is { } occ)
            {
                b[c] = occ;
            }
        }

        return b.ToImmutable();
    }

    private static ImmutableArray<SimulSummaryRowPlan> BuildSummaryRows(MatchPublicView before, SimulRoundReport report)
    {
        SimulPowerSnapshot now = report.Power;
        Dictionary<PlayerId, int> rankBefore = [];
        if (report.PrevPower is { } prevSimul)
        {
            foreach (SimulPlayerPower pp in prevSimul.Players)
            {
                if (prevSimul.RankOf(pp.Player) is int r)
                {
                    rankBefore[pp.Player] = r;
                }
            }
        }
        else if (before.Power is { } prevSnap)
        {
            foreach (PlayerPower pp in prevSnap.Players)
            {
                if (prevSnap.RankOf(pp.Player) is int r)
                {
                    rankBefore[pp.Player] = r;
                }
            }
        }

        ImmutableArray<SimulPlayerPower> ordered =
        [
            .. now.Players
                .OrderBy(p => p.Status != PlayerStatus.Active ? 1 : 0)
                .ThenBy(p => now.RankOf(p.Player) ?? int.MaxValue)
                .ThenByDescending(p => p.Total)
                .ThenBy(p => p.Player.Value),
        ];

        ImmutableArray<SimulSummaryRowPlan>.Builder rows = ImmutableArray.CreateBuilder<SimulSummaryRowPlan>(ordered.Length);
        foreach (SimulPlayerPower pp in ordered)
        {
            int newLand = pp.ScoredTerritory.Length;
            int oldLand = report.PrevPower?.Of(pp.Player).ScoredTerritory.Length
                ?? (before.Power?.Of(pp.Player)?.TerritoryScore ?? newLand);
            BigInteger oldPower = report.PrevPower?.Of(pp.Player).Total
                ?? (before.Power?.Of(pp.Player)?.Total ?? pp.Total);
            int? oldRank = rankBefore.TryGetValue(pp.Player, out int rb) ? rb : null;
            int? newRank = now.RankOf(pp.Player);

            rows.Add(new SimulSummaryRowPlan(
                pp.Player,
                pp.Status,
                oldLand,
                newLand,
                oldPower,
                pp.Total,
                new BigInteger(newLand - oldLand),
                pp.Total - oldPower - new BigInteger(newLand - oldLand),
                oldRank,
                newRank));
        }

        return rows.MoveToImmutable();
    }
}
