using System.Collections.Immutable;
using Siege.Core.Board;
using Siege.Core.PieceRelics;

namespace Siege.Core.Simul;

/// <summary>
/// 新玩法地图上的一件信物（simul-b J2）：编号、种类、来源格、当前持有者（<c>null</c> 即中立）与取得回合（最近一次被取得的回合；中立为 <c>null</c>）。
/// 信物绑定来源格，不随单位移动：单位占据来源格即取得，失去来源格即移除。
/// </summary>
public sealed record SimulMapRelic(int Id, RelicKind Kind, Coord Cell, PlayerId? Holder, int? AcquiredRound)
{
    public override string ToString() =>
        $"#{Id} {Kind.DisplayName()}@{Cell.ToNotation()}{(Holder is { } h ? $"（{h}，第 {AcquiredRound} 回合取得）" : "（中立）")}";
}

/// <summary>一名玩家的一个插槽：下标（0–4 固定槽，5 起临时槽）、是否安全槽（下标 0、1）、是否临时槽、装着的信物编号（空槽为 <c>null</c>）。</summary>
public sealed record SimulSlotView(int Index, bool IsSafe, bool IsTemporary, int? RelicId);

/// <summary>
/// 一名玩家持有的一件信物：所在位置（<see cref="Slot"/> 为 <c>null</c> 即在持有列表里）、
/// 本回合是否生效（<see cref="Effective"/>：装在槽里且取得回合早于本回合）、是否"下回合生效"（装在槽里、本回合才取得）。
/// 来源格 <see cref="Cell"/>：地图信物为它的来源格；带入件（simul-c J2，<see cref="Carried"/>）没有来源格，为 <c>null</c>，取得回合记 0。
/// </summary>
/// <remarks>
/// <see cref="Effective"/> 只是生效判定（J2）。望台、军旗只在回合开始读一次（L5）：回合中途才装上的望台 / 军旗此处为真，但本回合的候选与顺位不变，下回合开始才起作用；
/// 本回合实际读到的望台见结构参数、军旗见顺位形成过程。号令、战鼓、百变按当前 / 锁定的配置读，与本字段一致。
/// </remarks>
public sealed record SimulHeldRelic(int Id, RelicKind Kind, Coord? Cell, int AcquiredRound, int? Slot, bool Effective, bool EffectiveNextRound)
{
    /// <summary>带入件（simul-c J2）：开局从局外带入、直接入槽，没有来源格、不会失地；界面显示"带入"标记用。</summary>
    public bool Carried { get; init; }

    /// <summary>带入时勾了保险（只对带入件可能为真；中途退出只归还这些件，M6）。</summary>
    public bool Insured { get; init; }

    /// <summary>
    /// 本回合不起作用（L5 / B3 E7）：生效的望台或军旗，但回合开始时没有被读到（回合中途才装上）——本回合的候选与顺位不变，下回合开始才起作用。
    /// 只对望台、军旗可能为真。
    /// </summary>
    public bool NotAppliedThisRound { get; init; }
}

/// <summary>
/// 一名玩家的信物配置（simul-b J2 / J5，v0.1 §6.2 对所有玩家公开）：持有列表（按进入列表的先后）、全部插槽（5 个固定槽 + 临时槽）、每件持有信物的状态。
/// </summary>
public sealed record SimulLoadoutView(
    PlayerId Player,
    ImmutableArray<int> List,
    ImmutableArray<SimulSlotView> Slots,
    ImmutableArray<SimulHeldRelic> Held)
{
    /// <summary>持有件数（列表 + 插槽，L7：排名的"信物数"）。</summary>
    public int HeldCount => Held.Length;

    /// <summary>临时槽个数。</summary>
    public int TemporarySlots => Slots.Count(s => s.IsTemporary);

    /// <summary>本回合生效的件数。</summary>
    public int EffectiveCount => Held.Count(h => h.Effective);

    /// <summary>某种信物本回合生效的件数。</summary>
    public int EffectiveOf(RelicKind kind) => Held.Count(h => h.Effective && h.Kind == kind);

    public SimulHeldRelic Relic(int id) =>
        Held.FirstOrDefault(h => h.Id == id) ?? throw new KeyNotFoundException($"{Player} 没有信物 #{id}。");
}

/// <summary>顺位形成过程的一步（simul-b J3 军旗）：<see cref="Player"/> 装在插槽 <see cref="Slot"/> 的军旗 #<see cref="RelicId"/> 把他与前一名对调；已在第 1 位时 <see cref="Moved"/> 为假、顺位不变。</summary>
public sealed record SimulOrderStep(PlayerId Player, int RelicId, int Slot, bool Moved, ImmutableArray<PlayerId> After)
{
    public override string ToString() =>
        $"{Player} 军旗#{RelicId}(槽 {Slot}){(Moved ? "前移" : "已在第 1 位")} → {string.Join(">", After)}";
}

/// <summary>顺位形成过程（v0.1 §6.4）：基础顺位（Q05）→ 每件生效军旗的调整（按基础顺位逐人、同一人按槽位顺序）→ 最终顺位。</summary>
public sealed record SimulOrderFormation(ImmutableArray<PlayerId> Base, ImmutableArray<SimulOrderStep> Steps, ImmutableArray<PlayerId> Final)
{
    public override string ToString() =>
        $"基础 {string.Join(">", Base)}{string.Concat(Steps.Select(s => $"；{s}"))}；最终 {string.Join(">", Final)}";
}

/// <summary>信物归属变化的类别。</summary>
public enum SimulRelicChangeKind
{
    /// <summary>单位占据来源格，信物归该玩家（放进持有列表末尾）。</summary>
    Acquired,

    /// <summary>来源格上已没有持有者的单位：从持有者的列表或插槽移除，变成中立（Q04）。</summary>
    Lost,

    /// <summary>临时槽缩减（Q12 / L6）：信物从被取消的临时槽退回持有列表。</summary>
    ReturnedToList,
}

/// <summary>一条信物归属变化记录。<see cref="Cell"/> 是来源格；带入件（simul-c，没有来源格，只会出现"退回列表"）为 <c>null</c>。</summary>
public sealed record SimulRelicChange(SimulRelicChangeKind Change, int RelicId, RelicKind Kind, Coord? Cell, PlayerId Player)
{
    public override string ToString()
    {
        string verb = Change switch
        {
            SimulRelicChangeKind.Acquired => "取得",
            SimulRelicChangeKind.Lost => "失去",
            _ => "退回列表",
        };
        return $"{Player} {verb} #{RelicId} {Kind.DisplayName()}@{(Cell is { } cell ? cell.ToNotation() : "带入")}";
    }
}

/// <summary>
/// 新玩法信物的公开视图（simul-b J5）：地图上的全部信物（中立与有主）、全员的信物配置、待落位的刷新预告、本回合的顺位形成过程。
/// </summary>
public sealed record SimulRelicsView(
    ImmutableArray<SimulMapRelic> OnMap,
    ImmutableArray<SimulLoadoutView> Loadouts,
    RelicForecast? Forecast,
    SimulOrderFormation? OrderFormation)
{
    public static readonly SimulRelicsView Empty = new([], [], null, null);

    public SimulLoadoutView LoadoutOf(PlayerId player) =>
        Loadouts.FirstOrDefault(l => l.Player == player) ?? throw new KeyNotFoundException($"没有 {player} 的信物配置。");
}
