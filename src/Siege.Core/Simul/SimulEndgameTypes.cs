using System.Collections.Immutable;
using Siege.Core.Board;
using Siege.Core.PieceRelics;

namespace Siege.Core.Simul;

/// <summary>终局清算里一名玩家的身份（simul-c J3）：胜者、正常终局判负者、认输者（认输者也是败者，排名固定末位，Q11）。</summary>
public enum SimulEndgameRole
{
    Winner,
    Loser,
    Resigned,
}

/// <summary>清算阶段的步骤（J3 / J4，按 §12.7 的先后）：败者保留 → 胜者带出 → 奖池挑选（按名次）→ 完成。</summary>
public enum SimulEndgameStep
{
    /// <summary>正常终局判负者选保留件（至多 2 件，不调整即沿用当前安全槽）。全部交齐后奖池名单固定。</summary>
    Retain,

    /// <summary>胜者从终局仍持有的信物里选带出件（至多 5 件）；其余消失，不入池（M5）。</summary>
    CarryOut,

    /// <summary>胜者按名次从奖池挑选：第一名选完再到第二名（Q13 / M4）。</summary>
    Pick,

    /// <summary>清算完成，报告已出。</summary>
    Done,
}

/// <summary>
/// 终局时一名玩家仍持有的一件信物（列表、固定槽、临时槽都算）：编号、种类、持有者、所在插槽（列表里为 <c>null</c>）、是否带入件、是否带入时勾了保险。
/// 进了奖池的件 <see cref="Holder"/> 仍是原持有者（败者）。
/// </summary>
public sealed record SimulEndgameRelic(int Id, RelicKind Kind, PlayerId Holder, int? Slot, bool Carried, bool Insured)
{
    /// <summary>终局时装在安全槽（下标 0、1）里。</summary>
    public bool InSafeSlot => Slot is { } slot && SimulRelicRules.IsSafeSlot(slot);

    /// <summary>写回档案用的信物实例：带入件按带入者与保险标记，地图信物按刷出件。档案只按种类入库。</summary>
    public RelicToken Token => Carried ? RelicToken.Carried(Id, Kind, Holder, Insured) : RelicToken.Spawned(Id, Kind);

    /// <summary>终局时这件信物是否生效装槽（v0.1 §12.1：用于计算终局奖池挑选额度；之后胜者整理带出不回溯修改）。</summary>
    public bool EffectiveAtEnd { get; init; }

    public override string ToString() => $"#{Id} {Kind.DisplayName()}{(Carried ? "（带入）" : string.Empty)}";
}

/// <summary>
/// 清算输入里的一名玩家：身份、终局仍持有的信物（按编号）、认输那一刻安全槽里的信物编号（只对认输者有意义，按槽位顺序）、档案写回用的结局。
/// </summary>
public sealed record SimulEndgameSeat(
    PlayerId Player,
    SimulEndgameRole Role,
    ImmutableArray<SimulEndgameRelic> Held,
    ImmutableArray<int> SafeAtResign,
    RelicPlayerOutcome Outcome)
{
    public SimulEndgameRelic? Find(int id) => Held.FirstOrDefault(h => h.Id == id);
}

/// <summary>
/// 清算输入（J1 纯函数的输入）：全部玩家（按终局严格名次）与胜者名单（按名次，第一名在前）。终局的有效配置只用于显示与审计，本阶段不重算战力、势力和名次（J3 第 1 步）。
/// </summary>
public sealed record SimulEndgameInput(ImmutableArray<SimulEndgameSeat> Seats, ImmutableArray<PlayerId> Winners)
{
    public SimulEndgameSeat Seat(PlayerId player) =>
        Seats.FirstOrDefault(s => s.Player == player) ?? throw new KeyNotFoundException($"清算输入中没有玩家 {player}。");
}

/// <summary>
/// 各方的选择（按玩家）：败者的保留件（不给即沿用当前安全槽）、胜者的带出件、胜者的挑选意愿（按先后，取到额度为止；已被名次更前者选走的跳过）。
/// </summary>
public sealed record SimulEndgameChoices(
    ImmutableSortedDictionary<PlayerId, ImmutableArray<int>> Retain,
    ImmutableSortedDictionary<PlayerId, ImmutableArray<int>> CarryOut,
    ImmutableSortedDictionary<PlayerId, ImmutableArray<int>> Picks)
{
    public static readonly SimulEndgameChoices Empty = new(
        ImmutableSortedDictionary<PlayerId, ImmutableArray<int>>.Empty,
        ImmutableSortedDictionary<PlayerId, ImmutableArray<int>>.Empty,
        ImmutableSortedDictionary<PlayerId, ImmutableArray<int>>.Empty);

    public SimulEndgameChoices WithRetain(PlayerId player, params int[] ids) => this with { Retain = Retain.SetItem(player, [.. ids]) };

    public SimulEndgameChoices WithCarryOut(PlayerId player, params int[] ids) => this with { CarryOut = CarryOut.SetItem(player, [.. ids]) };

    public SimulEndgameChoices WithPicks(PlayerId player, params int[] ids) => this with { Picks = Picks.SetItem(player, [.. ids]) };
}

/// <summary>
/// 一名玩家的清算结果：终局持有、保留件（败者）、入池件（败者）、带出件与挑选件（胜者，分别计数，§12.6）、没选进带出而消失的件（胜者，M5）。
/// <see cref="WinnerRank"/> 是胜者名次（1 = 第一名）；败者为 <c>null</c>。
/// </summary>
public sealed record SimulEndgamePlayer(
    PlayerId Player,
    SimulEndgameRole Role,
    int? WinnerRank,
    ImmutableArray<SimulEndgameRelic> Held,
    ImmutableArray<SimulEndgameRelic> Retained,
    ImmutableArray<SimulEndgameRelic> Pooled,
    ImmutableArray<SimulEndgameRelic> CarriedOut,
    ImmutableArray<SimulEndgameRelic> Picked,
    ImmutableArray<SimulEndgameRelic> Dropped,
    RelicPlayerOutcome Outcome)
{
    /// <summary>要写回档案的件（按编号）：胜者 = 带出 + 挑选，败者 = 保留（J3 第 6 步）。</summary>
    public ImmutableArray<SimulEndgameRelic> Gains =>
        [.. (Role == SimulEndgameRole.Winner ? CarriedOut.Concat(Picked) : Retained).OrderBy(r => r.Id)];
}

/// <summary>
/// 清算报告（J4）：每人的终局持有、保留、入池、带出、挑选、消失；公共奖池（败者保留名单确定后固定，按编号）与挑选后剩下而消失的件。
/// </summary>
public sealed record SimulEndgameReport(
    ImmutableArray<SimulEndgamePlayer> Players,
    ImmutableArray<SimulEndgameRelic> Pool,
    ImmutableArray<SimulEndgameRelic> Vanished)
{
    public SimulEndgamePlayer Of(PlayerId player) =>
        Players.FirstOrDefault(p => p.Player == player) ?? throw new KeyNotFoundException($"清算报告中没有玩家 {player}。");

    /// <summary>
    /// 档案写回（只写本机玩家，M3）：补给点 0，<see cref="RelicPlayerSettlement.BroughtOut"/> = <see cref="SimulEndgamePlayer.Gains"/>（按编号升序）。
    /// 交给 <see cref="RelicProfileStore.Settle"/>（见 <see cref="SimulCarry.WriteBack"/>）。
    /// </summary>
    public RelicPlayerSettlement ProfileSettlementFor(PlayerId player)
    {
        SimulEndgamePlayer me = Of(player);
        return new RelicPlayerSettlement(player, me.Outcome, 0, [.. me.Gains.Select(r => r.Token)]);
    }
}

/// <summary>
/// 一项待做的选择：谁、哪一步、至多几件、候选清单；<see cref="Default"/> 是不调整时沿用的结果（败者保留 = 当前安全槽里的件；其余为空）。
/// </summary>
public sealed record SimulEndgamePending(
    PlayerId Player,
    SimulEndgameStep Step,
    int Limit,
    ImmutableArray<SimulEndgameRelic> Candidates,
    ImmutableArray<int> Default);

/// <summary>
/// 清算阶段的公开视图（J4）：当前步骤、待做的选择、公共奖池（败者保留交齐前为 <c>null</c>，§12.7）、奖池里尚未被挑走的件、完成后的报告。
/// </summary>
public sealed record SimulEndgameView(
    SimulEndgameStep Step,
    ImmutableArray<SimulEndgamePending> Pending,
    ImmutableArray<SimulEndgameRelic>? Pool,
    ImmutableArray<SimulEndgameRelic> Remaining,
    SimulEndgameReport? Report);
