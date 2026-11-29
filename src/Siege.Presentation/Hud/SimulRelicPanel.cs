using System.Collections.Immutable;
using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Core.Simul;
using Siege.Presentation.Text;

namespace Siege.Presentation.Hud;

/// <summary>一件信物在面板里的状态（E6 / E7）。</summary>
public enum SimulRelicStatus
{
    /// <summary>在持有列表里，不提供效果。</summary>
    InList,

    /// <summary>装在槽里、本回合生效。</summary>
    Effective,

    /// <summary>装在槽里、本回合才取得：下回合生效。</summary>
    NextRound,

    /// <summary>生效的望台 / 军旗，但回合开始时没有读到（中途才装上）：本回合不起作用（L5）。</summary>
    NotAppliedThisRound,
}

/// <summary>面板里的一件信物：编号、种类、名字、状态与文字、是否被选中。</summary>
public sealed record SimulRelicItemView(int Id, RelicKind Kind, string NameText, SimulRelicStatus Status, string StatusText, bool Selected);

/// <summary>
/// 面板里的一个插槽（E6）：下标、名字（安全槽 / 槽 / 临时槽）、装着的信物（空槽为 <c>null</c>），以及本人可编辑时各按钮是否可用（空槽没有上下移与卸下）。
/// <see cref="IsTarget"/>：已选中一件列表里的信物时为真（点它即装入）；<see cref="Selected"/>：这个槽被选中、等待点另一个槽交换。
/// </summary>
public sealed record SimulSlotRowView(
    int Index,
    string NameText,
    bool IsSafe,
    bool IsTemporary,
    SimulRelicItemView? Relic,
    bool CanMoveUp,
    bool CanMoveDown,
    bool CanUnequip,
    bool IsTarget,
    bool Selected);

/// <summary>列表里的一件信物与"装入"按钮是否可用（有空槽时装进第一个空槽）。</summary>
public sealed record SimulListRowView(SimulRelicItemView Relic, bool CanEquip);

/// <summary>
/// 信物插槽面板（simul-b B3 E5 / E6 / E8 / E9）的全部内容。只读视图模型：文字都已排好，引擎层只摆放、取色与转发点击。
/// </summary>
/// <param name="Owner">面板显示的是谁的配置。</param>
/// <param name="IsOwn">是不是本机玩家自己的（别人的只读）。</param>
/// <param name="Editable">本人且可编辑（准备阶段、未提交）；为假时全部按钮禁用。</param>
/// <param name="TitleText">标题："我的信物" / "银方(P1) 的信物（只读）"。</param>
/// <param name="LockText">本人已锁定时的标签；否则 <c>null</c>。</param>
/// <param name="Slots">全部插槽（5 个固定槽 + 临时槽），按下标。</param>
/// <param name="List">持有列表（按进入列表的先后）。</param>
/// <param name="EmptyText">一件都没有时的说明；有信物为 <c>null</c>。</param>
/// <param name="HintText">操作提示；不可编辑时为 <c>null</c>。</param>
/// <param name="FormationLine">本回合顺位形成过程的摘要；没有军旗调整为 <c>null</c>。</param>
/// <param name="FormationSteps">顺位形成过程的逐步文字。</param>
public sealed record SimulRelicPanelView(
    PlayerId Owner,
    bool IsOwn,
    bool Editable,
    string TitleText,
    string? LockText,
    ImmutableArray<SimulSlotRowView> Slots,
    ImmutableArray<SimulListRowView> List,
    string? EmptyText,
    string? HintText,
    string? FormationLine,
    ImmutableArray<string> FormationSteps);

/// <summary>面板操作翻译成的一条信物命令（由引擎层经准备句柄执行，见 <see cref="SimulRelicPanel.Execute"/>）。</summary>
public abstract record SimulRelicCommand;

/// <summary>把列表里的信物装进插槽（满槽替换，原件回列表）。</summary>
public sealed record EquipRelicCommand(int RelicId, int Slot) : SimulRelicCommand;

/// <summary>把插槽里的信物卸回列表。</summary>
public sealed record UnequipRelicCommand(int Slot) : SimulRelicCommand;

/// <summary>交换两个插槽（调整顺序）。</summary>
public sealed record SwapSlotsCommand(int A, int B) : SimulRelicCommand;

/// <summary>
/// 面板的选择状态（E6"先选信物、再点槽"）：点列表里的信物选中它，再点插槽即装入；没选信物时点一个有信物的槽选中它，再点另一个槽即交换；
/// 再点同一个即取消。只记选择，不做规则判断——命令合不合法由 Core 回答（引擎层把拒绝原因显示成提示）。
/// </summary>
public sealed class SimulRelicSelection
{
    /// <summary>选中的列表信物编号。</summary>
    public int? Relic { get; private set; }

    /// <summary>选中的插槽下标。</summary>
    public int? Slot { get; private set; }

    /// <summary>清空选择（提交、回合切换、面板收起时）。</summary>
    public void Clear()
    {
        Relic = null;
        Slot = null;
    }

    /// <summary>点列表里的一件：选中或取消（与插槽选择互斥）。不产生命令。</summary>
    public void ClickList(int relicId)
    {
        Relic = Relic == relicId ? null : relicId;
        Slot = null;
    }

    /// <summary>点一个插槽：已选信物 → 装入；已选另一个槽 → 交换；同一个 → 取消；否则有信物即选中。返回要执行的命令（没有为 <c>null</c>）。</summary>
    public SimulRelicCommand? ClickSlot(int slot, bool occupied)
    {
        if (Relic is { } relic)
        {
            Clear();
            return new EquipRelicCommand(relic, slot);
        }

        if (Slot is { } selected)
        {
            Clear();
            return selected == slot ? null : new SwapSlotsCommand(selected, slot);
        }

        Slot = occupied ? slot : null;
        return null;
    }
}

/// <summary>信物插槽面板的构建与命令执行。</summary>
public static class SimulRelicPanel
{
    /// <summary>
    /// 构建 <paramref name="owner"/> 的面板。<paramref name="editable"/> 只对本人有意义（准备阶段、未提交）；别人的面板恒为只读。
    /// 状态全部取自 Core 的信物视图（<see cref="SimulHeldRelic"/>），本层不重算生效。
    /// </summary>
    public static SimulRelicPanelView Build(SimulRelicsView relics, PlayerId owner, PlayerId viewer, bool editable, SimulRelicSelection? selection = null)
    {
        ArgumentNullException.ThrowIfNull(relics);
        SimulLoadoutView loadout = relics.LoadoutOf(owner);
        bool own = owner == viewer;
        bool canEdit = own && editable;
        SimulRelicSelection? sel = canEdit ? selection : null;
        int count = loadout.Slots.Length;

        ImmutableArray<SimulSlotRowView> slots =
        [
            .. loadout.Slots.Select(s => new SimulSlotRowView(
                s.Index,
                SimulTexts.SlotName(s),
                s.IsSafe,
                s.IsTemporary,
                s.RelicId is { } id ? Item(loadout.Relic(id), false) : null,
                CanMoveUp: canEdit && s.RelicId is not null && s.Index > 0,
                CanMoveDown: canEdit && s.RelicId is not null && s.Index < count - 1,
                CanUnequip: canEdit && s.RelicId is not null,
                IsTarget: sel?.Relic is not null,
                Selected: sel?.Slot == s.Index)),
        ];
        bool hasEmpty = loadout.Slots.Any(s => s.RelicId is null);
        ImmutableArray<SimulListRowView> list =
        [
            .. loadout.List.Select(id => new SimulListRowView(Item(loadout.Relic(id), sel?.Relic == id), CanEquip: canEdit && hasEmpty)),
        ];

        return new SimulRelicPanelView(
            owner,
            own,
            canEdit,
            own ? SimulTexts.RelicPanelTitle : SimulTexts.RelicPanelTitleOf(owner),
            own && !editable ? SimulTexts.RelicLocked : null,
            slots,
            list,
            loadout.HeldCount == 0 ? SimulTexts.RelicNone : null,
            canEdit ? SimulTexts.RelicHint : null,
            SimulTexts.FormationLine(relics.OrderFormation),
            relics.OrderFormation is { } f ? [.. f.Steps.Select(SimulTexts.FormationStep)] : []);
    }

    /// <summary>"装入"按钮：装进第一个空槽（按下标）；没有空槽为 <c>null</c>。</summary>
    public static SimulRelicCommand? EquipToFirstEmpty(SimulLoadoutView loadout, int relicId)
    {
        ArgumentNullException.ThrowIfNull(loadout);
        SimulSlotView? empty = loadout.Slots.FirstOrDefault(s => s.RelicId is null);
        return empty is null ? null : new EquipRelicCommand(relicId, empty.Index);
    }

    /// <summary>"↑" / "↓"：与相邻插槽交换。</summary>
    public static SimulRelicCommand Move(int slot, bool up) => new SwapSlotsCommand(slot, up ? slot - 1 : slot + 1);

    /// <summary>经本人准备句柄执行一条命令（合法性由 Core 判定，不合法抛 <see cref="SiegeRuleException"/>，由调用方显示原因）。</summary>
    public static void Execute(SimulRelicCommand command, SimulPrep prep)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(prep);
        _ = command switch
        {
            EquipRelicCommand e => prep.Equip(e.RelicId, e.Slot),
            UnequipRelicCommand u => prep.Unequip(u.Slot),
            SwapSlotsCommand s => prep.SwapSlots(s.A, s.B),
            _ => throw new ArgumentOutOfRangeException(nameof(command), command, "未知信物命令。"),
        };
    }

    private static SimulRelicItemView Item(SimulHeldRelic relic, bool selected)
    {
        SimulRelicStatus status = relic.Slot is null ? SimulRelicStatus.InList
            : relic.NotAppliedThisRound ? SimulRelicStatus.NotAppliedThisRound
            : relic.Effective ? SimulRelicStatus.Effective
            : SimulRelicStatus.NextRound;
        return new SimulRelicItemView(relic.Id, relic.Kind, SimulTexts.RelicName(relic.Id, relic.Kind), status, SimulTexts.RelicStatus(relic), selected);
    }
}
