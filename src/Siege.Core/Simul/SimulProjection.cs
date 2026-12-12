using System.Collections.Immutable;
using System.Numerics;
using Siege.Core.Batch;
using Siege.Core.Board;
using Siege.Core.Match;
using Siege.Core.PieceRelics;
using Siege.Core.Preview;
using Siege.Core.Recruit;
using Siege.Core.Scoring;

namespace Siege.Core.Simul;

/// <summary>
/// 新玩法按观察者投影出的一份载荷（simul-a A3-S1）：现有表现层只认 <see cref="MatchPublicView"/> + <see cref="PublicSupplement"/>（公开世界）、本人私有手牌与本人富预演，
/// 投影把新玩法的状态装进这些既有类型，图形侧照旧用 <c>ViewerWorld.Build(Viewer, View, Supplement, OwnHand, OwnPreview)</c> 组装观察者世界。
/// </summary>
/// <param name="Viewer">观察者。</param>
/// <param name="View">公开快照（与 <paramref name="Supplement"/> 同一时刻）。</param>
/// <param name="Supplement">公开补充载荷。</param>
/// <param name="OwnHand">观察者本人的私有手牌视图。</param>
/// <param name="OwnPreview">观察者本人此刻的暂放预演；只在本人准备中且尚未提交时有，否则为 <c>null</c>。</param>
/// <param name="OwnCheck">与 <paramref name="OwnPreview"/> 同时给出的本人校验结果（失败原因由界面直接显示文字，D4）。</param>
/// <param name="ZoneOwners">出生座位 → 玩家（插旗锁定后才有）。</param>
public sealed record SimulViewerPayload(
    PlayerId Viewer,
    MatchPublicView View,
    PublicSupplement Supplement,
    HandPrivateView OwnHand,
    BatchPreview? OwnPreview,
    SimulBatchCheck? OwnCheck,
    ImmutableSortedDictionary<int, PlayerId> ZoneOwners)
{
    /// <summary>新玩法信物的公开视图（simul-b J5）。</summary>
    public SimulRelicsView Relics { get; init; } = SimulRelicsView.Empty;

    /// <summary>新玩法全员公开手牌数量（v0.1 §6.2，不含未揭晓的暂放）。</summary>
    public ImmutableSortedDictionary<PlayerId, ImmutableSortedDictionary<PieceType, int>> PublicHandCounts { get; init; } =
        ImmutableSortedDictionary<PlayerId, ImmutableSortedDictionary<PieceType, int>>.Empty;

    /// <summary>活形内部已锁定归属的格（修复 D9：地图着色与修正势力统一）。</summary>
    public ImmutableSortedDictionary<Coord, PlayerId> LockedTerritory { get; init; } =
        ImmutableSortedDictionary<Coord, PlayerId>.Empty;

    /// <summary>只剩 1 口气且非活形的濒危整体单位（v0.1 §4.2 最后退路威胁警告）。</summary>
    public ImmutableArray<(Coord Cell, PlayerId Owner)> UrgentThreatCells { get; init; } = [];

    /// <summary>当前盘面的动态地图场域投影（供表现层直接画光带、圣域与光环）。</summary>
    public SimulFieldOverlayView Field { get; init; } = SimulFieldOverlayView.Empty;

    /// <summary>观察者本人当前暂放产生的蓝图差异；已提交或非准备阶段为空。</summary>
    public SimulBlueprintDiff Blueprint { get; init; } = SimulBlueprintDiff.Empty;
}

/// <summary>
/// 新玩法的观察者投影（simul-a A3-S1）。只读对局状态、只调用既有唯一实现，盘面一律取副本；零副作用。
/// </summary>
/// <remarks>
/// <para>满足 <c>ViewerWorld.Build</c> 的全部不变量：公开快照与补充载荷同一份盘面副本、同一回合号；手牌与预演只属于观察者；
/// 有预演时公开快照里观察者就是"当前行动玩家"且处于部署阶段（新玩法里全员同时准备，这一项是按观察者投影的）。</para>
/// <para>暂放只进观察者本人的预演，公开快照的盘面是正式盘面——别人的暂放在结构上进不来。</para>
/// <para>势力换成新玩法口径（活形内部格归所有者，<see cref="SimulRules.Power"/>）：<see cref="PlayerPower"/> 的独占 / 计分格与总势力都用修正后的值，名次按修正后的总势力重排。
/// 覆盖表沿用现有算法的那一份，所以盘面层着色与修正后的领地可能不一致（A3 裁决 D9，接受）。</para>
/// </remarks>
public static class SimulProjection
{
    /// <summary>按观察者 <paramref name="viewer"/> 投影 <paramref name="flow"/> 此刻的状态。</summary>
    public static SimulViewerPayload For(SimulFlow flow, PlayerId viewer)
    {
        ArgumentNullException.ThrowIfNull(flow);
        SimulFlow.Seat seat = flow.SeatOf(viewer);

        GameBoard board = flow.Board.Clone();
        SimulRelicsView relics = flow.Relics();
        AttachRelics(board, relics);
        string serialized = board.Serialize();
        bool preparing = flow.Phase == SimulPhase.InProgress && flow.Stage == SimulStage.Prep
            && seat.Status == PlayerStatus.Active && !seat.Submitted;

        MatchPhase phase = flow.Phase switch
        {
            SimulPhase.FlagPlanting => MatchPhase.FlagPlanting,
            SimulPhase.InProgress => MatchPhase.InProgress,
            _ => MatchPhase.Ended,
        };

        PowerSnapshot? power = flow.Power is { } p ? Corrected(p) : null;
        LifeShapeReport life = LifeShapeReport.Analyze(board);
        ImmutableArray<GroupLiberties> liberties = LibertySnapshot.Compute(board);
        SimulFieldMap field = flow.Field;
        ImmutableArray<PlayerFlowState> players = [.. flow.Players.Select(id => StateOf(flow, id))];
        var view = new MatchPublicView(
            board.BaseMap.Id,
            flow.Seed.ToString(),
            phase,
            flow.Round,
            flow.Options.ArtisanWeight,
            flow.Options.ContentSet,
            preparing ? TurnStage.Deploy : TurnStage.Idle,
            preparing ? viewer : null,
            flow.Order,
            players,
            board,
            serialized,
            power,
            relics.Forecast,
            flow.Hands.PublicViews(),
            PassStreak: 0,
            Result: null,
            life,
            CarryInOut: false)
        {
            RoundCap = flow.RoundCap,
            ScoringVersion = flow.Options.ScoringVersion,
            Tier = board.BaseMap.Tier,
            RoundCapIsDefault = flow.RoundCap == MatchOptions.DefaultRoundCapFor(board.BaseMap.Tier),
        };

        var supplement = new PublicSupplement(serialized, flow.Round, liberties, Structures(flow), CurrentOrderReport: null, NextOrderForecast: null);

        SimulBatchCheck? check = preparing ? flow.Check(viewer) : null;
        BatchPreview? preview = preparing ? Preview(flow, viewer, seat, check!) : null;

        ImmutableSortedDictionary<int, PlayerId> zones = flow.Players
            .Where(id => flow.SeatOf(id).BirthZone is not null)
            .GroupBy(id => flow.SeatOf(id).BirthZone!.Value)
            .ToImmutableSortedDictionary(g => g.Key, g => g.Min());

        ImmutableSortedDictionary<PlayerId, ImmutableSortedDictionary<PieceType, int>> handCounts =
            flow.Players.ToImmutableSortedDictionary(id => id, flow.PublicHandCountsOf);

        var lockedBuilder = ImmutableSortedDictionary.CreateBuilder<Coord, PlayerId>();
        if (flow.Power is { } simulPower)
        {
            foreach (SimulPlayerPower pp in simulPower.Players)
            {
                foreach (Coord c in pp.LockedCells)
                {
                    lockedBuilder[c] = pp.Player;
                }
            }
        }

        var urgent = new SortedDictionary<Coord, PlayerId>();
        foreach (Group g in SimulCaptureResolver.EffectiveGroups(board, field))
        {
            if (g.Stones.IsEmpty || SimulCaptureResolver.EffectiveLiberties(board, field, g).Length != 1)
            {
                continue;
            }

            if (life.GroupLifeAt(g.Stones[0])?.Life == LifeState.Alive)
            {
                continue;
            }

            foreach (Coord c in g.Stones)
            {
                urgent[c] = g.Owner;
            }
        }

        SimulBlueprintDiff blueprint = preparing ? flow.PreviewBlueprint(viewer) : SimulBlueprintDiff.Empty;

        return new SimulViewerPayload(viewer, view, supplement, flow.Hands.PrivateViewOf(viewer), preview, check, zones)
        {
            Relics = relics,
            PublicHandCounts = handCounts,
            LockedTerritory = lockedBuilder.ToImmutable(),
            UrgentThreatCells = [.. urgent.Select(kv => (kv.Key, kv.Value))],
            Field = SimulFieldOverlayView.From(field),
            Blueprint = blueprint,
        };
    }

    /// <summary>
    /// B3 E1：把新玩法的信物挂进<b>投影盘面副本</b>的信物层（编号与种类原样，地图刷出件），供现有默认盘面视图画地图信物 / 有主信物；来源格不可落子或已有信物时跳过。
    /// 只用于显示：投影的势力取 <see cref="SimulFlow.Power"/>（结算口径，读不带信物的正式盘面），不按这份副本重算；正式盘面与 <see cref="SimulFlow.PublicView"/> 的盘面都不挂信物。
    /// </summary>
    internal static void AttachRelics(GameBoard board, SimulRelicsView relics)
    {
        foreach (SimulMapRelic relic in relics.OnMap)
        {
            if (board.Map.IsPlayable(relic.Cell) && board.RelicAt(relic.Cell) is null)
            {
                board.AttachRelic(relic.Cell, RelicToken.Spawned(relic.Id, relic.Kind));
            }
        }
    }

    /// <summary>把新玩法势力装回既有的势力快照：独占 / 计分格与总势力换成修正后的值，棋串军势原样，名次按修正后的总势力重排（与现有名次同一实现）。</summary>
    internal static PowerSnapshot Corrected(SimulPowerSnapshot power)
    {
        ImmutableArray<PlayerPower> players =
        [
            .. power.Players.Select(p => new PlayerPower(p.Player, p.Status, p.Territory, p.ScoredTerritory, p.Base.Groups, p.Total)),
        ];
        return new PowerSnapshot(power.Base.Coverage, players, PowerCalculator.Rank(players));
    }

    private static PlayerFlowState StateOf(SimulFlow flow, PlayerId player)
    {
        SimulFlow.Seat seat = flow.SeatOf(player);
        BigInteger total = flow.Power?.Of(player).Total ?? BigInteger.Zero;
        int position = flow.Order.IndexOf(player);
        return new PlayerFlowState(
            player,
            seat.Status,
            HasEstablishedPower: total > BigInteger.Zero,
            seat.BirthZone,
            LastRoundPosition: position >= 0 ? position : null,
            EliminationOrder: null,
            EliminatedInMajorRound: null,
            seat.ResignedInRound,
            seat.Status == PlayerStatus.Resigned ? seat.PowerAtResign : null);
    }

    /// <summary>
    /// 结构参数：类型槽取默认基础值；展示数 / 选取数的当前值含本回合开始时读到的生效望台（simul-b，L5：回合中途换入不改）；
    /// 部署上限的基础值为 <see cref="SimulRules.DeployLimit"/>、当前值含此刻生效的号令（simul-b）；认输者为 <c>null</c>。
    /// </summary>
    private static ImmutableArray<PlayerStructure> Structures(SimulFlow flow) =>
    [
        .. flow.Players.Select(p => flow.SeatOf(p).Status != PlayerStatus.Active
            ? new PlayerStructure(p, flow.SeatOf(p).Status, null)
            : new PlayerStructure(p, PlayerStatus.Active, new StructureParameters(
                new StructureParameter(EffectSnapshot.BaseRevealCount,
                    EffectSnapshot.BaseRevealCount + (flow.SeatOf(p).RoundStartWatchtowers * SimulRelicRules.UncalibratedWatchtowerReveal)),
                new StructureParameter(EffectSnapshot.BaseFreePickCount,
                    EffectSnapshot.BaseFreePickCount + (flow.SeatOf(p).RoundStartWatchtowers * SimulRelicRules.UncalibratedWatchtowerPick)),
                new StructureParameter(EffectSnapshot.BaseTypeSlots, EffectSnapshot.BaseTypeSlots),
                new StructureParameter(SimulRules.DeployLimit, flow.DeployLimitOf(p))))),
    ];

    /// <summary>
    /// 本人暂放的预演：只装暂放、手牌消耗与部署上限，合法性取新玩法校验；
    /// 新玩法改由多子协同自动改地，不预测提子与冲突结果。<see cref="BatchPreview.IsPass"/> 恒为 <c>false</c>。
    /// </summary>
    private static BatchPreview Preview(SimulFlow flow, PlayerId viewer, SimulFlow.Seat seat, SimulBatchCheck check)
    {
        ImmutableArray<Placement> placements = [.. seat.Staged];
        HandPrivateView hand = flow.Hands.PrivateViewOf(viewer);
        ImmutableArray<HandCost> costs =
        [
            .. placements.GroupBy(p => p.Type).OrderBy(g => g.Key).Select(g => new HandCost(g.Key, g.Count(), hand.CountOf(g.Key))),
        ];

        return new BatchPreview(viewer, check.IsValid, IsPass: false, Failure: null, placements, costs, flow.DeployLimitOf(viewer),
            [], [], [], [], []);
    }
}
