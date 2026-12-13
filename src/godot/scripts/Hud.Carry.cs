using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Godot;
using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Core.Simul;
using Siege.Presentation.Hud;
using Siege.Presentation.Style;
using Siege.Presentation.Text;

namespace Siege.Godot;

/// <summary>
/// 开局前带入面板的一份数据（relic-redesign R25 / D8，段 C2）：档案提示、当前档案、选件状态与最近一次操作的反馈。
/// </summary>
/// <param name="Notices">档案提示（新建 / 损坏已备份 / 版本不符 / v1 迁移 / 上一局中途退出），逐行显示。</param>
/// <param name="Current">当前档案（补给点与信物库存）。</param>
/// <param name="Picker">选件状态（选 ≤ 5、勾 ≤ 2 件保险）；规则由 Core 回答，面板只按 <see cref="CarryPicker.Refusal"/> 提示并禁用"开始"。</param>
/// <param name="Feedback">最近一次兑换 / 开始的结果；无则为空串。</param>
/// <param name="CarryAllowed">本局能否带入与兑换：档案来自更新的版本时为 <c>false</c>（只剩"开始"，本局关闭带入带出）。</param>
/// <param name="Preview">只做展示（截图预览）：按钮不接任何档案操作。</param>
/// <param name="Rules">规则说明段（simul-c C3：新玩法给 <see cref="SimulTexts.SupplyRules"/>）；<c>null</c> 即经典模式的原说明，逐字不变。</param>
/// <param name="Effect">每种信物的效果说明（simul-c C3：新玩法给 <see cref="SimulTexts.RelicEffect"/>）；<c>null</c> 即经典的 <see cref="CarryTexts.Effect"/>，逐字不变。</param>
/// <param name="CanReturn">有首页可回（home-settings 裁决 6：从首页点「开始」进来）：显示「返回首页」；<c>--map=</c> 直接开局时为 <c>false</c>，不显示（截图预览恒显示）。</param>
/// <param name="SimulSlots">新玩法 5 槽位直接配置器（v0.1 §11.1）；经典模式恒为 <c>null</c>。</param>
public sealed record SupplyPanelData(
    ImmutableArray<string> Notices, RelicProfile Current, CarryPicker Picker, string Feedback, bool CarryAllowed, bool Preview, string? Rules = null, Func<RelicKind, string>? Effect = null,
    bool CanReturn = false, SimulCarrySlotPicker? SimulSlots = null);

/// <summary>带入栏里一枚暂放棋子可挂的一件带入件：清单下标（0 起）与文案。</summary>
public sealed record CarryAttachOption(int Index, string Text);

/// <summary>
/// 带入栏里的一枚暂放棋子（R14：每枚至多 1 件）：落点、棋子名、当前挂的清单下标、不能挂的原因（落点有地图信物——落子即拾取；<c>null</c> = 可挂）、可选的件。
/// </summary>
public sealed record CarryAttachRow(Coord Coord, string Piece, int? Attached, string? Blocked, ImmutableArray<CarryAttachOption> Options);

/// <summary>对局中带入栏的一份数据：本人未挂出的清单一行（私有，R22）与本批每枚暂放的挂出选择；不在本人部署阶段时 <see cref="Rows"/> 为空。</summary>
public sealed record CarryBarData(string Text, ImmutableArray<CarryAttachRow> Rows);

/// <summary>
/// HUD 的带入带出面板（carry-in-out「图形版的带入面板、挂出与结算面板」）：选图之后、插旗之前的带入面板（看档案、兑换、选件、勾保险）；
/// 对局中的带入栏（未挂出清单 + 每枚暂放的挂出下拉）与"弃赛"按钮；结算面板（本人结局 + 每件信物去向）；以及二次确认框（弃赛、有带入时关窗）。
/// 只用现有控件与文字，文案一律取 <see cref="CarryTexts"/>（与终端共用）。
/// </summary>
/// <remarks>
/// 本类<b>不持有档案、不做结算、不判合法性</b>：兑换、选件、挂出、弃赛都只经事件转发给主场景，主场景再交给 <see cref="MatchSession"/> / <see cref="RelicProfileStore"/> / <see cref="CarryPicker"/>。
/// 这些面板挂在独立的根节点上，不随对局面板的刷新重建，截图前"收起可关面板"也不会动到它们。
/// </remarks>
public sealed partial class Hud
{
    private const float SupplyMaxWidthPx = 1000f;
    private const float SupplyHorizontalMarginPx = 24f;

    private Control? _carryRoot;
    private Control? _supplyOverlay;
    private PanelContainer? _supplyPanel;
    private VBoxContainer? _supplyBody;
    private PanelContainer? _carryBar;
    private VBoxContainer? _carryBarBody;
    private PanelContainer? _settlementPanel;
    private VBoxContainer? _settlementBody;
    private PanelContainer? _confirmPanel;
    private VBoxContainer? _confirmBody;

    /// <summary>点某种普通信物的"兑换"。</summary>
    public event Action<RelicKind>? SupplyExchangePressed;

    /// <summary>点某种信物的"带入 1 件"。</summary>
    public event Action<RelicKind>? SupplyAddPressed;

    /// <summary>点已选第 N 件（0 起）的"移除"。</summary>
    public event Action<int>? SupplyRemovePressed;

    /// <summary>点已选第 N 件（0 起）的"保险"开关。</summary>
    public event Action<int>? SupplyInsurePressed;

    /// <summary>点"开始"（按当前选件开局；没选即不带入）。</summary>
    public event Action? SupplyStartPressed;

    /// <summary>点"返回首页"（home-settings 裁决 6：不开局、不扣库存、不写在途记录）。</summary>
    public event Action? SupplyBackPressed;

    /// <summary>新玩法带入面板：交换两个槽位（0–4）。</summary>
    public event Action<int, int>? SupplySlotSwapPressed;

    /// <summary>新玩法带入面板：移除某槽位里的信物（0–4）。</summary>
    public event Action<int>? SupplySlotRemovePressed;

    private int? _selectedSupplySlot;

    /// <summary>在带入栏给某枚暂放选了挂出件（<c>null</c> = 不挂）。</summary>
    public event Action<Coord, int?>? AttachPicked;

    /// <summary>弃赛已二次确认。</summary>
    public event Action? ResignConfirmed;

    /// <summary>带入面板此刻是否显示。</summary>
    public bool SupplyOpen => _supplyPanel is { Visible: true };

    /// <summary>结算面板此刻是否显示。</summary>
    public bool SettlementOpen => _settlementPanel is { Visible: true };

    /// <summary>确认框此刻是否显示。</summary>
    public bool ConfirmOpen => _confirmPanel is { Visible: true };

    /// <summary>带入面板在屏幕上的矩形（截图取景自证）。</summary>
    public Rect2 SupplyRect => _supplyPanel?.GetGlobalRect() ?? default;

    /// <summary>结算面板在屏幕上的矩形（截图取景自证）。</summary>
    public Rect2 SettlementRect => _settlementPanel?.GetGlobalRect() ?? default;

    private void EnsureCarryRoot()
    {
        if (_carryRoot is not null)
        {
            return;
        }

        _carryRoot = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, Theme = Ui.BuildTheme() };
        _carryRoot.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_carryRoot);

        // 带入面板：居中双栏模态框（与设置 / 图鉴同套暖暗褐压暗衬底，背景留给完整 3D 岛屿地形）。
        _supplyOverlay = new Control
        {
            Name = "SupplyOverlay",
            MouseFilter = Control.MouseFilterEnum.Stop,
            Visible = false,
        };
        _supplyOverlay.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _supplyOverlay.Resized += LayoutSupplyPanel;
        _carryRoot.AddChild(_supplyOverlay);
        var supplyDim = new ColorRect { Color = new Color(0.10f, 0.08f, 0.07f, 0.58f), MouseFilter = Control.MouseFilterEnum.Ignore };
        supplyDim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _supplyOverlay.AddChild(supplyDim);

        (PanelContainer supply, VBoxContainer supplyBody) = Ui.Panel(PanelTier.Primary, UiTheme.Space5, UiTheme.Space2);
        supply.AnchorLeft = 0.5f;
        supply.AnchorRight = 0.5f;
        supply.AnchorTop = 0f;
        supply.AnchorBottom = 1f;
        supply.OffsetTop = 26f;
        supply.OffsetBottom = -26f;
        supply.Visible = false;
        _supplyOverlay.AddChild(supply);
        _supplyPanel = supply;
        _supplyBody = supplyBody;
        LayoutSupplyPanel();

        // 对局中的带入栏 + 弃赛按钮：左下、横排手牌卡片之上，向上生长。
        (PanelContainer bar, VBoxContainer barBody) = Ui.Panel(PanelTier.Primary, UiTheme.Space3, UiTheme.Space1);
        Ui.Anchor(bar, 0f, 1f, 14f, -294f, 440f, -234f);
        bar.GrowVertical = Control.GrowDirection.Begin;
        bar.Visible = false;
        _carryRoot.AddChild(bar);
        _carryBar = bar;
        _carryBarBody = barBody;

        // 结算面板：居中偏上，不整块盖住中心。
        (PanelContainer settlement, VBoxContainer settlementBody) = Ui.Panel(PanelTier.Primary, UiTheme.Space5, UiTheme.Space3);
        Ui.Anchor(settlement, 0.5f, 0f, -300f, 110f, 300f, 110f);
        settlement.GrowVertical = Control.GrowDirection.End;
        settlement.Visible = false;
        _carryRoot.AddChild(settlement);
        _settlementPanel = settlement;
        _settlementBody = settlementBody;

        // 二次确认框：居中。
        (PanelContainer confirm, VBoxContainer confirmBody) = Ui.Panel(PanelTier.Primary, UiTheme.Space5, UiTheme.Space3);
        Ui.Anchor(confirm, 0.5f, 0.5f, -240f, -70f, 240f, -70f);
        confirm.GrowVertical = Control.GrowDirection.End;
        confirm.Visible = false;
        _carryRoot.AddChild(confirm);
        _confirmPanel = confirm;
        _confirmBody = confirmBody;
    }

    /// <summary>显示 / 刷新带入面板，并隐藏对局面板（居中双栏模态框，衬托完整 3D 岛屿背景）。</summary>
    public void ShowSupply(SupplyPanelData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        EnsureCarryRoot();
        _root.Visible = false;
        _carryBar!.Visible = false;
        _supplyOverlay!.Visible = true;
        _supplyPanel!.Visible = true;
        LayoutSupplyPanel();
        VBoxContainer outer = _supplyBody!;
        Ui.Clear(outer);

        ImmutableArray<CarriedRelic> items = data.Picker.Items;
        int totalStock = RelicKinds.Order.Sum(data.Current.StockOf);
        bool interactive = data.CarryAllowed && !data.Preview;

        // 1. 顶栏（深板岩木）：标题 + 模式副标题 + 右侧三枚状态徽章（补给点 / 库存 / 已选）。
        (PanelContainer headBar, VBoxContainer headBody) = Ui.Panel(PanelTier.Secondary, UiTheme.Space3, UiTheme.Space1);
        var headRow = new HBoxContainer();
        headRow.AddThemeConstantOverride("separation", UiTheme.Space2);
        var headLeft = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        };
        headLeft.AddThemeConstantOverride("separation", 2);
        Label supTitle = Ui.Text("信物带入（开局前）" + (data.Preview ? "　· 预览" : string.Empty), Ui.PanelTop, UiTheme.Title);
        supTitle.AddThemeFontOverride("font", Ui.ChineseBoldFont);
        headLeft.AddChild(supTitle);
        string subtitleText = data.SimulSlots is not null
            ? "同时决策 · 开局按 5 槽位顺序生效，槽 1–2 为保险安全槽"
            : "经典模式 · 部署时挂到新落单位生效，至多 2 件可勾保险";
        headLeft.AddChild(Ui.Text(subtitleText, Ui.SecondaryMutedText, UiTheme.Caption, wrap: true));
        headRow.AddChild(headLeft);

        var statsRow = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        statsRow.AddThemeConstantOverride("separation", 8);
        statsRow.AddChild(SupplyStatPill(
            "补给点",
            $"{data.Current.Points}",
            tooltip: $"普通信物每件 {RelicKinds.UncalibratedExchangePrice} 点兑换"));
        statsRow.AddChild(SupplyStatPill("库存", $"{totalStock} 件"));
        statsRow.AddChild(SupplyStatPill("已选", $"{items.Length}/{RelicKinds.MaxCarried}", accent: items.Length > 0));
        headRow.AddChild(statsRow);
        headBody.AddChild(headRow);
        outer.AddChild(headBar);

        // 2. 拆出正常档案路径（放到底栏弱化显示），仅把告警 / 提示 / 操作反馈留在顶部提示条。
        string? archiveNote = null;
        List<string> alerts = [];
        foreach (string notice in data.Notices)
        {
            if (archiveNote is null && notice.StartsWith("档案：", StringComparison.Ordinal))
            {
                archiveNote = notice;
            }
            else
            {
                alerts.Add(notice);
            }
        }

        if (alerts.Count > 0 || data.Feedback.Length > 0)
        {
            if (alerts.Count > 0)
            {
                bool isWarning = !data.CarryAllowed || alerts.Any(n =>
                    n.Contains("中途退出", StringComparison.Ordinal)
                    || n.Contains("损坏", StringComparison.Ordinal)
                    || n.Contains("更新的版本", StringComparison.Ordinal));
                (PanelContainer alertCard, VBoxContainer alertBody) = Ui.Panel(
                    isWarning ? PanelTier.Card : PanelTier.Secondary,
                    UiTheme.Space3,
                    UiTheme.Space0);
                Color alertColor = isWarning ? Ui.DangerText : Ui.SecondaryText;
                foreach (string alert in alerts)
                {
                    alertBody.AddChild(Ui.Text(alert, alertColor, UiTheme.BodyFontPx - 2, wrap: true));
                }

                outer.AddChild(alertCard);
            }

            if (data.Feedback.Length > 0)
            {
                bool isErrorFeedback = data.Feedback.StartsWith("不能", StringComparison.Ordinal)
                    || data.Feedback.StartsWith("兑换失败", StringComparison.Ordinal);
                outer.AddChild(Ui.Text(data.Feedback, isErrorFeedback ? Ui.DangerText : Ui.Accent, UiTheme.BodyFontPx - 1, wrap: true));
            }
        }

        // 3. 双栏主体：左栏「信物仓库与兑换」（5 张卡片），右栏「开局配置 + 规则说明」。
        var workspace = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        workspace.AddThemeConstantOverride("separation", UiTheme.Space3);
        outer.AddChild(workspace);

        // 左栏
        var leftCol = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 1.15f,
        };
        leftCol.AddThemeConstantOverride("separation", UiTheme.Space1);
        var leftHead = new HBoxContainer();
        leftHead.AddThemeConstantOverride("separation", UiTheme.Space2);
        Label stockHeading = Ui.Heading("信物仓库与兑换");
        stockHeading.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        leftHead.AddChild(stockHeading);
        leftHead.AddChild(Ui.Text($"普通 {RelicKinds.UncalibratedExchangePrice} 点兑换 · 军旗仅局内带出", Ui.MutedText, UiTheme.Caption));
        leftCol.AddChild(leftHead);

        var leftScroll = new ScrollContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        leftCol.AddChild(leftScroll);
        var stockList = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        stockList.AddThemeConstantOverride("separation", UiTheme.Space1);
        leftScroll.AddChild(stockList);

        foreach (RelicKind kind in RelicKinds.Order)
        {
            int stock = data.Current.StockOf(kind);
            int picked = data.Picker.CountOf(kind);
            bool isRare = RelicKinds.TierOf(kind) != RelicTier.Common;
            (PanelContainer card, VBoxContainer cardBody) = Ui.Panel(PanelTier.Card, UiTheme.Space3, UiTheme.Space1);
            card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;

            var topRow = new HBoxContainer();
            topRow.AddThemeConstantOverride("separation", 6);
            Label relicName = Ui.Text(CarryTexts.Relic(kind), Ui.InfoText, UiTheme.BodyFontPx + 1);
            relicName.AddThemeFontOverride("font", Ui.ChineseBoldFont);
            relicName.VerticalAlignment = VerticalAlignment.Center;
            topRow.AddChild(relicName);

            (PanelContainer tierPill, VBoxContainer tierBody) = Ui.Panel(PanelTier.Secondary, UiTheme.Space1, UiTheme.Space0);
            tierPill.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            tierBody.AddChild(Ui.Text(isRare ? "稀有" : "普通", isRare ? Ui.PanelTop : Ui.SecondaryText, UiTheme.Caption));
            topRow.AddChild(tierPill);

            topRow.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
            Label stockLbl = Ui.Text($"库存 {stock}", stock > 0 ? Ui.InfoText : Ui.MutedText, UiTheme.Small);
            stockLbl.VerticalAlignment = VerticalAlignment.Center;
            topRow.AddChild(stockLbl);
            Label pickedLbl = Ui.Text($"已选 {picked}", picked > 0 ? Ui.Accent : Ui.MutedText, UiTheme.Small);
            pickedLbl.VerticalAlignment = VerticalAlignment.Center;
            topRow.AddChild(pickedLbl);
            cardBody.AddChild(topRow);

            cardBody.AddChild(Ui.Text((data.Effect ?? CarryTexts.Effect)(kind), Ui.MutedText, UiTheme.Caption, wrap: true));

            var btnRow = new HBoxContainer();
            btnRow.AddThemeConstantOverride("separation", 6);
            Button add = Ui.Action("带入 1 件", 104);
            add.Disabled = !interactive || !data.Picker.CanAdd(kind, data.Current);
            RelicKind captured = kind;
            add.Pressed += () => SupplyAddPressed?.Invoke(captured);
            btnRow.AddChild(add);

            if (!isRare)
            {
                int price = RelicKinds.UncalibratedExchangePrice;
                Button exchange = Ui.Action($"兑换（{price} 点）", 112);
                exchange.Disabled = !interactive || data.Current.Points < price;
                exchange.Pressed += () => SupplyExchangePressed?.Invoke(captured);
                btnRow.AddChild(exchange);
            }
            else
            {
                Label rareHint = Ui.Text("稀有信物 · 局内获取", Ui.MutedText, UiTheme.Caption);
                rareHint.VerticalAlignment = VerticalAlignment.Center;
                btnRow.AddChild(rareHint);
            }

            cardBody.AddChild(btnRow);
            stockList.AddChild(card);
        }

        workspace.AddChild(leftCol);

        // 右栏
        var rightScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 0.95f,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        workspace.AddChild(rightScroll);
        var rightCol = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        rightCol.AddThemeConstantOverride("separation", UiTheme.Space2);
        rightScroll.AddChild(rightCol);

        // 右栏上部：开局配置卡片（新玩法 5 槽位 / 经典已选清单）。
        (PanelContainer loadoutCard, VBoxContainer loadoutBody) = Ui.Panel(PanelTier.Card, UiTheme.Space3, UiTheme.Space2);
        loadoutCard.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        if (data.SimulSlots is { } simulSlots)
        {
            ImmutableArray<RelicKind?> slots = simulSlots.Slots;
            var loadoutHead = new HBoxContainer();
            loadoutHead.AddThemeConstantOverride("separation", 6);
            Label loadoutTitle = Ui.Heading("开局 5 槽配置");
            loadoutTitle.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            loadoutHead.AddChild(loadoutTitle);
            loadoutHead.AddChild(Ui.Text(
                $"{simulSlots.Count} / {SimulRelicRules.FixedSlots} 件 · 保险 {simulSlots.InsuredCount} / {RelicKinds.MaxInsured}",
                Ui.InfoText,
                UiTheme.Caption));
            loadoutBody.AddChild(loadoutHead);
            loadoutBody.AddChild(Ui.Text(
                "槽 1–2 为安全槽（保险），点击两槽可互换顺位；槽位顺序决定冲突触发先后。",
                Ui.MutedText,
                UiTheme.Caption,
                wrap: true));

            for (int i = 0; i < slots.Length; i++)
            {
                bool isSafe = SimulRelicRules.IsSafeSlot(i);
                var row = new HBoxContainer();
                row.AddThemeConstantOverride("separation", 6);
                (PanelContainer badge, VBoxContainer badgeBody) = Ui.WoodSlotPanel(safe: isSafe, temporary: false, separation: UiTheme.Space0);
                badge.CustomMinimumSize = new Vector2(84f, UiTheme.ButtonHeightPx);
                badgeBody.Alignment = BoxContainer.AlignmentMode.Center;
                Label slotLabel = Ui.Text(isSafe ? $"安全槽 {i + 1}" : $"槽 {i + 1}", isSafe ? Ui.PanelTop : Ui.SecondaryText, UiTheme.Caption);
                slotLabel.HorizontalAlignment = HorizontalAlignment.Center;
                badgeBody.AddChild(slotLabel);
                row.AddChild(badge);

                string itemLabel = slots[i] is { } k ? CarryTexts.Relic(k) + (isSafe ? " · 保" : string.Empty) : "（空槽）";
                bool selected = _selectedSupplySlot == i;
                Button slotBtn = Ui.Toggle(itemLabel, selected);
                slotBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                slotBtn.Disabled = !interactive;
                int slotIndex = i;
                slotBtn.Pressed += () =>
                {
                    if (_selectedSupplySlot is { } prev)
                    {
                        _selectedSupplySlot = null;
                        if (prev != slotIndex)
                        {
                            SupplySlotSwapPressed?.Invoke(prev, slotIndex);
                            return;
                        }
                    }
                    else
                    {
                        _selectedSupplySlot = slotIndex;
                    }

                    ShowSupply(data);
                };
                row.AddChild(slotBtn);

                Button up = Ui.Action("↑", 30);
                up.Disabled = !interactive || i == 0 || (slots[i] is null && slots[i - 1] is null);
                up.Pressed += () =>
                {
                    _selectedSupplySlot = null;
                    SupplySlotSwapPressed?.Invoke(slotIndex, slotIndex - 1);
                };
                row.AddChild(up);

                Button down = Ui.Action("↓", 30);
                down.Disabled = !interactive || i == slots.Length - 1 || (slots[i] is null && slots[i + 1] is null);
                down.Pressed += () =>
                {
                    _selectedSupplySlot = null;
                    SupplySlotSwapPressed?.Invoke(slotIndex, slotIndex + 1);
                };
                row.AddChild(down);

                Button remove = Ui.Action("移除", 52);
                remove.Disabled = !interactive || slots[i] is null;
                remove.Pressed += () =>
                {
                    _selectedSupplySlot = null;
                    SupplySlotRemovePressed?.Invoke(slotIndex);
                };
                row.AddChild(remove);
                loadoutBody.AddChild(row);
            }
        }
        else
        {
            var loadoutHead = new HBoxContainer();
            loadoutHead.AddThemeConstantOverride("separation", 6);
            Label loadoutTitle = Ui.Heading("已选带入清单");
            loadoutTitle.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            loadoutHead.AddChild(loadoutTitle);
            loadoutHead.AddChild(Ui.Text(
                $"{items.Length} / {RelicKinds.MaxCarried} 件 · 保险 {data.Picker.InsuredCount} / {RelicKinds.MaxInsured}",
                Ui.InfoText,
                UiTheme.Caption));
            loadoutBody.AddChild(loadoutHead);

            if (items.Length == 0)
            {
                loadoutBody.AddChild(Ui.Text(
                    "尚未选择信物，可从左侧点击「带入 1 件」，或直接不带入开局。",
                    Ui.MutedText,
                    UiTheme.Caption,
                    wrap: true));
            }
            else
            {
                for (int i = 0; i < items.Length; i++)
                {
                    var row = new HBoxContainer();
                    row.AddThemeConstantOverride("separation", 6);
                    Label name = Ui.Text($"[{i + 1}] {CarryTexts.Carried(items[i])}", Ui.InfoText);
                    name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                    name.VerticalAlignment = VerticalAlignment.Center;
                    row.AddChild(name);
                    Button insure = Ui.Toggle("保险", items[i].Insured, 72);
                    insure.Disabled = !interactive || !data.Picker.CanToggleInsured(i);
                    int index = i;
                    insure.Pressed += () => SupplyInsurePressed?.Invoke(index);
                    row.AddChild(insure);
                    Button remove = Ui.Action("移除", 64);
                    remove.Disabled = !interactive;
                    remove.Pressed += () => SupplyRemovePressed?.Invoke(index);
                    row.AddChild(remove);
                    loadoutBody.AddChild(row);
                }
            }
        }

        // 即时校验拒绝原因（AC4）：超限或库存不足直接来自 Core，有原因时禁用「开始」。
        string? refusal = data.CarryAllowed ? data.Picker.Refusal(data.Current) : null;
        if (refusal is not null)
        {
            loadoutBody.AddChild(Ui.Text($"不能这样带入：{refusal}。", Ui.DangerText, UiTheme.BodyFontPx - 1, wrap: true));
        }

        rightCol.AddChild(loadoutCard);

        // 右栏下部：规则摘要卡（按句号拆成条列，方便扫读）。
        (PanelContainer rulesCard, VBoxContainer rulesBody) = Ui.Panel(PanelTier.Secondary, UiTheme.Space3, UiTheme.Space1);
        rulesCard.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        rulesBody.AddChild(Ui.HeadingOnDark("带入与清算规则"));
        string classicRules = $"每局至多带入 {RelicKinds.MaxCarried} 件，其中至多 {RelicKinds.MaxInsured} 件勾为保险；部署时挂到新落的单位上才生效，挂上即公开。"
            + "完赛（任何名次）带出带入的与终局挂在你单位上的信物；出局 / 弃赛 / 中途退出只带回保险件。"
            + $"局终按名次带出补给点，普通信物 {RelicKinds.UncalibratedExchangePrice} 点兑换 1 件，军旗只能局内带出。";
        string rulesText = data.Rules ?? classicRules;
        foreach (string sentence in rulesText.Split('。', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            rulesBody.AddChild(Ui.Text($"• {sentence}。", Ui.SecondaryMutedText, UiTheme.Caption, wrap: true));
        }

        rightCol.AddChild(rulesCard);

        // 4. 底栏：弱化档案路径 + 返回首页 + 主开始按钮。
        outer.AddChild(Ui.OrnateDivider(6f));
        var footer = new HBoxContainer();
        footer.AddThemeConstantOverride("separation", UiTheme.Space2);
        Label archiveLabel = Ui.Text(archiveNote ?? string.Empty, Ui.MutedText, UiTheme.Caption);
        archiveLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        archiveLabel.VerticalAlignment = VerticalAlignment.Center;
        archiveLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        archiveLabel.TooltipText = archiveNote ?? string.Empty;
        archiveLabel.MouseFilter = Control.MouseFilterEnum.Pass;
        footer.AddChild(archiveLabel);

        if (data.CanReturn)
        {
            Button back = Ui.Action("返回首页", 118);
            back.Pressed += () => SupplyBackPressed?.Invoke();
            footer.AddChild(back);
        }

        Button start = Ui.Action(!data.CarryAllowed || items.Length == 0 ? "开始（不带入）" : $"开始（带入 {items.Length} 件）", 196);
        Ui.Primary(start);
        start.Disabled = refusal is not null || data.Preview;
        start.Pressed += () => SupplyStartPressed?.Invoke();
        footer.AddChild(start);
        outer.AddChild(footer);
    }

    private static PanelContainer SupplyStatPill(string label, string value, bool accent = false, string? tooltip = null)
    {
        (PanelContainer pill, VBoxContainer body) = Ui.Panel(PanelTier.Card, UiTheme.Space2, UiTheme.Space0);
        pill.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        if (tooltip is not null)
        {
            pill.TooltipText = tooltip;
            pill.MouseFilter = Control.MouseFilterEnum.Pass;
        }

        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 5);
        Label k = Ui.Text(label, Ui.MutedText, UiTheme.Caption);
        k.VerticalAlignment = VerticalAlignment.Center;
        Label v = Ui.Text(value, accent ? Ui.Accent : Ui.InfoText, UiTheme.BodyFontPx);
        v.AddThemeFontOverride("font", Ui.ChineseBoldFont);
        v.VerticalAlignment = VerticalAlignment.Center;
        row.AddChild(k);
        row.AddChild(v);
        body.AddChild(row);
        return pill;
    }

    /// <summary>确认带入之后：撤掉带入面板，恢复对局面板。</summary>
    public void HideSupply()
    {
        if (_supplyOverlay is not null)
        {
            _supplyOverlay.Visible = false;
        }

        if (_supplyPanel is not null)
        {
            _supplyPanel.Visible = false;
        }

        _selectedSupplySlot = null;
        _root.Visible = true;
    }

    private void LayoutSupplyPanel()
    {
        if (_supplyPanel is null)
        {
            return;
        }

        float available = _supplyOverlay?.Size.X > 0f
            ? _supplyOverlay.Size.X
            : GetViewport()?.GetVisibleRect().Size.X ?? SupplyMaxWidthPx + (SupplyHorizontalMarginPx * 2f);
        float width = MathF.Min(SupplyMaxWidthPx, MathF.Max(320f, available - (SupplyHorizontalMarginPx * 2f)));
        _supplyPanel.OffsetLeft = -width * 0.5f;
        _supplyPanel.OffsetRight = width * 0.5f;
    }

    /// <summary>
    /// 对局中的带入栏（本人未挂出的清单，私有，R22）、本批每枚暂放的挂出下拉（R14）与弃赛按钮；<paramref name="data"/> 为 <c>null</c> 时整栏隐藏。
    /// 下拉第 0 项恒为"不挂"，其后是 <see cref="CarryAttachRow.Options"/>；落点有地图信物时下拉禁用并写原因。
    /// </summary>
    public void RefreshCarryBar(CarryBarData? data, bool canResign)
    {
        EnsureCarryRoot();
        VBoxContainer body = _carryBarBody!;
        Ui.Clear(body);
        _carryBar!.Visible = data is not null;
        if (data is null)
        {
            return;
        }

        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 6);
        Label text = Ui.Text(data.Text, Ui.InfoText, UiTheme.BodyFontPx - 2, wrap: true);
        text.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        head.AddChild(text);
        Button resign = Ui.Action("弃赛", 64);
        Ui.Danger(resign);
        resign.Visible = canResign;
        resign.Pressed += () => ShowConfirm(
            "确认弃赛？弃赛后不再行动，AI 继续把对局下完。带入带出开启时：带回保险件（未挂出的非保险件掉到地图），并按弃赛时的势力名次带出一半补给点（构筑保护期内为 0）。",
            "确认弃赛", () => ResignConfirmed?.Invoke());
        head.AddChild(resign);
        body.AddChild(head);

        foreach (CarryAttachRow row in data.Rows)
        {
            var line = new HBoxContainer();
            line.AddThemeConstantOverride("separation", 6);
            Label piece = Ui.Text($"{row.Coord.ToNotation()} {row.Piece}", Ui.InfoText, UiTheme.BodyFontPx - 2);
            piece.CustomMinimumSize = new Vector2(96f, 0f);
            line.AddChild(piece);
            var pick = new OptionButton { CustomMinimumSize = new Vector2(200f, 0f) };
            Ui.Field(pick);
            pick.AddItem("不挂", 0);
            int selected = 0;
            for (int i = 0; i < row.Options.Length; i++)
            {
                pick.AddItem(row.Options[i].Text, i + 1);
                if (row.Attached == row.Options[i].Index)
                {
                    selected = i + 1;
                }
            }

            pick.Selected = selected;
            pick.Disabled = row.Blocked is not null;
            Coord coord = row.Coord;
            ImmutableArray<CarryAttachOption> options = row.Options;
            pick.ItemSelected += index => AttachPicked?.Invoke(coord, index <= 0 ? null : options[(int)index - 1].Index);
            line.AddChild(pick);
            if (row.Blocked is { } blocked)
            {
                line.AddChild(Ui.Text(blocked, Ui.MutedText, UiTheme.BodyFontPx - 2, wrap: true));
            }

            body.AddChild(line);
        }
    }

    /// <summary>
    /// 弹出结算面板：<paramref name="headline"/> 是本人一行（如"完赛 · 第 2 名 · 带出 16 点 · 带出信物 …"），<paramref name="lines"/> 是每件信物的去向
    /// （终局：谁带走了哪些、哪些消失；中途：R17 的说明），<paramref name="detail"/> 为结算后的补给点与库存。
    /// </summary>
    public void ShowSettlement(string headline, IReadOnlyList<string> lines, string detail)
    {
        ArgumentNullException.ThrowIfNull(lines);
        EnsureCarryRoot();
        VBoxContainer body = _settlementBody!;
        Ui.Clear(body);
        body.AddChild(Ui.Text("带出结算", Ui.PanelBorder, UiTheme.BodyFontPx + 4));
        body.AddChild(Ui.Text(headline, Ui.InfoText, UiTheme.BodyFontPx + 2, wrap: true));
        if (lines.Count > 0)
        {
            body.AddChild(Ui.Separator());
            foreach (string line in lines)
            {
                body.AddChild(Ui.Text(line, Ui.InfoText, UiTheme.BodyFontPx - 1, wrap: true));
            }
        }

        body.AddChild(Ui.Text(detail, Ui.MutedText, UiTheme.BodyFontPx - 1, wrap: true));
        Button close = Ui.Action("关闭");
        close.Pressed += () => _settlementPanel!.Visible = false;
        body.AddChild(close);
        _settlementPanel!.Visible = true;
    }

    /// <summary>二次确认框：点"<paramref name="yes"/>"执行 <paramref name="onYes"/>，点"取消"只关闭。</summary>
    public void ShowConfirm(string text, string yes, Action onYes)
    {
        ArgumentNullException.ThrowIfNull(onYes);
        EnsureCarryRoot();
        VBoxContainer body = _confirmBody!;
        Ui.Clear(body);
        body.AddChild(Ui.Text(text, Ui.InfoText, wrap: true));
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        Button ok = Ui.Action(yes, 110);
        Ui.Danger(ok);
        ok.Pressed += () =>
        {
            _confirmPanel!.Visible = false;
            onYes();
        };
        row.AddChild(ok);
        Button cancel = Ui.Action("取消", 80);
        cancel.Pressed += () => _confirmPanel!.Visible = false;
        row.AddChild(cancel);
        body.AddChild(row);
        _confirmPanel!.Visible = true;
    }

    /// <summary>关闭二次确认框（与"取消"按钮同效；simul-c C3 有人值守自检用）。</summary>
    public void HideConfirm()
    {
        if (_confirmPanel is not null)
        {
            _confirmPanel.Visible = false;
        }
    }

    /// <summary>确认框的正文（自检核对文案用）；没有显示时为空串。</summary>
    public string ConfirmText => ConfirmOpen && _confirmBody!.GetChildCount() > 0 && _confirmBody.GetChild(0) is Label label ? label.Text : string.Empty;

    /// <summary>信物库存名单（供主场景打印取景自证）。</summary>
    internal static IEnumerable<string> SupplyLines(RelicProfile current) =>
        RelicKinds.Order.Select(k => $"{CarryTexts.Relic(k)} 库存 {current.StockOf(k)}");
}
