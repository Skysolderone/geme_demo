using System;
using System.Linq;
using Godot;
using Siege.Core.Board;
using Siege.Core.Simul;
using Siege.Presentation.Hud;
using Siege.Presentation.Layers;
using Siege.Presentation.Style;
using Siege.Presentation.Text;

namespace Siege.Godot;

/// <summary>
/// 新玩法信物（simul-b B3 E4 / E5 / E6 / E8 / E9 / E15）的 HUD：左侧中央面板里的信物插槽面板、座位行的信物摘要、顺序栏下方的军旗调序一行、信物层面板的新玩法文案。
/// 内容一律取自表现层视图模型（<see cref="SimulRelicPanel"/>）与 <see cref="SimulTexts"/>；本类只摆放、取色、转发点击，不判任何规则。经典模式从不调用。
/// </summary>
public sealed partial class Hud
{
    private const float SimulRelicWidthPx = 520f;
    private const float SimulRelicRowPx = 40f;

    private Label? _simulFormation;
    private PanelContainer? _simulFormationPanel;
    private PanelContainer? _simulRelicBelt;
    private VBoxContainer? _simulRelicBeltSlots;

    /// <summary>开 / 关信物插槽面板（"信物 [R]"按钮）。</summary>
    public event Action? SimulRelicPanelToggled;

    /// <summary>点座位行的信物摘要：面板切到该玩家的配置（E8）。</summary>
    public event Action<PlayerId>? SimulRelicSeatPressed;

    /// <summary>点列表里的一件信物（选中 / 取消）。</summary>
    public event Action<int>? SimulRelicListPressed;

    /// <summary>点一个插槽（装入 / 选中 / 交换）。</summary>
    public event Action<int>? SimulRelicSlotPressed;

    /// <summary>面板按钮给出的命令（装入第一个空槽、卸下、上下移）；<c>null</c> 即无可执行（如没有空槽）。</summary>
    public event Action<SimulRelicCommand?>? SimulRelicCommandPressed;

    /// <summary>座位行右侧的信物摘要按钮（E8）。</summary>
    private Button SimulRelicSeatButton(SimulSession session, PlayerId player)
    {
        Button button = Ui.Action(SimulTexts.LoadoutSummary(session.Relics.LoadoutOf(player)), 96);
        button.AddThemeFontSizeOverride("font_size", UiTheme.Small);
        button.Pressed += () => SimulRelicSeatPressed?.Invoke(player);
        return button;
    }

    /// <summary>
    /// 新玩法的行动面板多了座位行的信物摘要按钮与"信物 [R]"一行，比锚定高度高：贴右下角的面板改为向上长（缺省向下长会把底部按钮挤出屏幕）。只在新玩法刷新里调用。
    /// </summary>
    private void SimulActionPanelGrowsUp()
    {
        for (Node? node = _actionBody.GetParent(); node is not null; node = node.GetParent())
        {
            if (node is PanelContainer panel)
            {
                panel.GrowVertical = Control.GrowDirection.Begin;
                return;
            }
        }
    }

    /// <summary>行动面板里的"信物 [R]"开关。</summary>
    private Button SimulRelicToggleButton(SimulSession session)
    {
        Button button = Ui.Toggle(SimulTexts.RelicPanelToggle, session.RelicPanelOpen, 92);
        button.Pressed += () => SimulRelicPanelToggled?.Invoke();
        return button;
    }

    /// <summary>信物插槽面板（E6）：标题 / 锁定 → 插槽行 → 持有列表 → 提示 → 顺位形成过程。</summary>
    private void BuildSimulRelicPanel(SimulSession session)
    {
        SimulRelicPanelView panel = session.RelicPanel;
        int rows = panel.Slots.Length + Math.Max(1, panel.List.Length) + panel.FormationSteps.Length;
        CenterBox(0.5f, SimulRelicWidthPx, 216f + (SimulRelicRowPx * rows) + (panel.FormationLine is null ? 0f : 28f));

        _centerBody.AddChild(Ui.Heading(panel.TitleText));
        if (panel.LockText is { } locked)
        {
            _centerBody.AddChild(Ui.Text(locked, Ui.Accent, UiTheme.Small, wrap: true));
        }

        if (panel.EmptyText is { } empty)
        {
            _centerBody.AddChild(Ui.Text(empty, Ui.MutedText, UiTheme.Small, wrap: true));
        }

        foreach (SimulSlotRowView slot in panel.Slots)
        {
            _centerBody.AddChild(SimulSlotRow(slot, panel.Editable));
        }

        _centerBody.AddChild(Ui.OrnateDivider(8f));
        var listDrop = new RelicDropTarget(
            panel.Editable,
            canDrop: payload => payload.StartsWith("slot:", StringComparison.Ordinal),
            onDrop: payload =>
            {
                if (int.TryParse(payload.AsSpan("slot:".Length), out int fromSlot))
                {
                    SimulRelicCommandPressed?.Invoke(new UnequipRelicCommand(fromSlot));
                }
            });
        listDrop.AddThemeConstantOverride("separation", UiTheme.Space1);
        listDrop.AddChild(Ui.Heading(SimulTexts.RelicListTitle));
        if (panel.List.IsEmpty)
        {
            listDrop.AddChild(Ui.Text(SimulTexts.RelicListEmpty, Ui.MutedText, UiTheme.Small));
        }

        SimulLoadoutView loadout = session.Relics.LoadoutOf(panel.Owner);
        foreach (SimulListRowView row in panel.List)
        {
            var line = new HBoxContainer();
            line.AddThemeConstantOverride("separation", UiTheme.Space2);
            int id = row.Relic.Id;
            Button item = new RelicDragButton(
                $"{row.Relic.NameText}　{row.Relic.StatusText}",
                row.Relic.Selected,
                panel.Editable,
                dragPayload: $"list:{id}",
                canDrop: _ => false,
                onDrop: _ => { });
            item.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            item.Disabled = !panel.Editable;
            item.Pressed += () => SimulRelicListPressed?.Invoke(id);
            line.AddChild(item);
            Button equip = Ui.Action(SimulTexts.RelicEquip, 72);
            equip.Disabled = !row.CanEquip;
            equip.Pressed += () => SimulRelicCommandPressed?.Invoke(SimulRelicPanel.EquipToFirstEmpty(loadout, id));
            line.AddChild(equip);
            listDrop.AddChild(line);
        }

        _centerBody.AddChild(listDrop);

        if (panel.HintText is { } hint)
        {
            _centerBody.AddChild(Ui.Text(hint, Ui.MutedText, UiTheme.Caption, wrap: true));
        }

        if (panel.FormationLine is { } formation)
        {
            _centerBody.AddChild(Ui.OrnateDivider(8f));
            _centerBody.AddChild(Ui.Text(formation, Ui.InfoText, UiTheme.Small, wrap: true));
            foreach (string step in panel.FormationSteps)
            {
                _centerBody.AddChild(Ui.Text(step, Ui.MutedText, UiTheme.Caption, wrap: true));
            }
        }

        Button close = Ui.Action(SimulTexts.RelicPanelToggle);
        Ui.Primary(close);
        close.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        close.Pressed += () => SimulRelicPanelToggled?.Invoke();
        _centerBody.AddChild(close);
    }

    /// <summary>一个插槽行：木框徽章 + 槽名（安全槽强调色、临时槽弱化，E15）| 信物按钮（点它装入 / 选中 / 交换）| ↑ ↓ 卸下。</summary>
    private Control SimulSlotRow(SimulSlotRowView slot, bool editable)
    {
        var line = new HBoxContainer();
        line.AddThemeConstantOverride("separation", UiTheme.Space2);
        (PanelContainer badge, VBoxContainer badgeBody) = Ui.WoodSlotPanel(slot.IsSafe, slot.IsTemporary, UiTheme.Space0);
        badge.CustomMinimumSize = new Vector2(92f, UiTheme.ButtonHeightPx);
        badgeBody.Alignment = BoxContainer.AlignmentMode.Center;
        Label name = Ui.Text(slot.NameText, slot.IsSafe ? Ui.PanelTop : slot.IsTemporary ? Ui.SecondaryMutedText : Ui.SecondaryText, UiTheme.Caption);
        name.HorizontalAlignment = HorizontalAlignment.Center;
        badgeBody.AddChild(name);
        line.AddChild(badge);

        string text = slot.Relic is { } relic ? $"{relic.NameText}　{relic.StatusText}" : SimulTexts.SlotEmpty;
        int index = slot.Index;
        Button item = new RelicDragButton(
            text,
            slot.Selected || slot.IsTarget,
            canDrag: editable && slot.Relic is not null,
            dragPayload: $"slot:{index}",
            canDrop: payload => editable && (payload.StartsWith("list:", StringComparison.Ordinal)
                || (payload.StartsWith("slot:", StringComparison.Ordinal) && int.TryParse(payload.AsSpan("slot:".Length), out int from) && from != index)),
            onDrop: payload =>
            {
                if (payload.StartsWith("list:", StringComparison.Ordinal) && int.TryParse(payload.AsSpan("list:".Length), out int relicId))
                {
                    SimulRelicCommandPressed?.Invoke(new EquipRelicCommand(relicId, index));
                }
                else if (payload.StartsWith("slot:", StringComparison.Ordinal) && int.TryParse(payload.AsSpan("slot:".Length), out int fromSlot) && fromSlot != index)
                {
                    SimulRelicCommandPressed?.Invoke(new SwapSlotsCommand(fromSlot, index));
                }
            });
        item.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        item.Disabled = !editable;
        item.Pressed += () => SimulRelicSlotPressed?.Invoke(index);
        line.AddChild(item);

        line.AddChild(SlotButton(SimulTexts.SlotUp, slot.CanMoveUp, () => SimulRelicPanel.Move(index, up: true)));
        line.AddChild(SlotButton(SimulTexts.SlotDown, slot.CanMoveDown, () => SimulRelicPanel.Move(index, up: false)));
        line.AddChild(SlotButton(SimulTexts.RelicUnequip, slot.CanUnequip, () => new UnequipRelicCommand(index)));
        return line;
    }

    private Button SlotButton(string text, bool enabled, Func<SimulRelicCommand> command)
    {
        Button button = Ui.Action(text, text.Length > 1 ? 56 : 32);
        button.Disabled = !enabled;
        button.Pressed += () => SimulRelicCommandPressed?.Invoke(command());
        return button;
    }

    /// <summary>
    /// 顺序栏下方的军旗调序一行（E9）：有军旗调整时显示 <see cref="SimulTexts.FormationLine"/>，并把提示条下移一行让出位置；没有调整时收起并恢复提示条原位。
    /// </summary>
    private void RefreshSimulFormation(SimulSession session)
    {
        string? line = SimulTexts.FormationLine(session.Relics.OrderFormation);
        if (_simulFormation is null || _simulFormationPanel is null)
        {
            if (line is null)
            {
                return;
            }

            // 与顺序栏同一档的次级深板岩木面板（有黄铜边，压在地图上高对比）；宽于顺序栏，四人局的全名一行放得下。
            (PanelContainer panel, VBoxContainer body) = Ui.Panel(PanelTier.Secondary, UiTheme.Space3, UiTheme.Space0);
            panel.MouseFilter = Control.MouseFilterEnum.Ignore;
            _simulFormation = Ui.Text(string.Empty, Ui.PanelTop, UiTheme.Caption);
            _simulFormation.AddThemeFontOverride("font", Ui.ChineseBoldFont);
            _simulFormation.HorizontalAlignment = HorizontalAlignment.Center;
            _simulFormation.MouseFilter = Control.MouseFilterEnum.Ignore;
            body.AddChild(_simulFormation);
            Ui.Anchor(panel, 0.5f, 0f, -460f, 64f, 460f, 92f);
            _root.AddChild(panel);
            _simulFormationPanel = panel;
        }

        _simulFormationPanel.Visible = line is not null;
        _simulFormation.Text = line ?? string.Empty;
        // 提示条（_notice）原锚点 66–90，与 BuildHud 里的同一组数；有调序行时下移到 98–122。
        Ui.Anchor(_notice, 0.5f, 0f, -420f, line is null ? 66f : 98f, 420f, line is null ? 90f : 122f);
    }

    /// <summary>经典模式 / 选座 / 信息层展开时隐藏左侧常驻 5 槽木框信物架。</summary>
    private void HideSimulRelicBelt()
    {
        if (_simulRelicBelt is not null && GodotObject.IsInstanceValid(_simulRelicBelt))
        {
            _simulRelicBelt.Visible = false;
        }
    }

    /// <summary>
    /// 新玩法左侧常驻紧凑 5 槽木框信物架：顶部 2 安全槽带黄铜锁标、底部 3 槽，展示当前已装备信物；点任一槽打开信物配置面板。
    /// 信息层面板在左列展开时自动隐藏，避免碰撞。
    /// </summary>
    private void RefreshSimulRelicBelt(SimulSession session, TacticalLayerState layers)
    {
        if (TutorialActive || layers.Active is not null || session.IsOver)
        {
            HideSimulRelicBelt();
            return;
        }

        if (_simulRelicBelt is null || !GodotObject.IsInstanceValid(_simulRelicBelt))
        {
            (PanelContainer belt, VBoxContainer body) = Ui.Panel(PanelTier.Secondary, UiTheme.Space2, UiTheme.Space1);
            belt.MouseFilter = Control.MouseFilterEnum.Stop;
            Label head = Ui.HeadingOnDark("信物");
            head.HorizontalAlignment = HorizontalAlignment.Center;
            body.AddChild(head);
            _simulRelicBeltSlots = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            _simulRelicBeltSlots.AddThemeConstantOverride("separation", UiTheme.Space1);
            body.AddChild(_simulRelicBeltSlots);
            Ui.Anchor(belt, 0f, 0.5f, 14f, -162f, 90f, 140f);
            _root.AddChild(belt);
            _simulRelicBelt = belt;
        }

        _simulRelicBelt.Visible = true;
        Ui.Clear(_simulRelicBeltSlots!);
        SimulRelicPanelView panel = SimulRelicPanel.Build(session.Relics, session.Me, session.Me, editable: session.CanEdit);
        int visibleSlots = Math.Min(SimulRelicRules.FixedSlots, panel.Slots.Length);
        for (int i = 0; i < visibleSlots; i++)
        {
            SimulSlotRowView slot = panel.Slots[i];
            (PanelContainer frame, VBoxContainer slotBody) = Ui.WoodSlotPanel(slot.IsSafe, slot.IsTemporary, UiTheme.Space0);
            frame.CustomMinimumSize = new Vector2(58f, 44f);
            slotBody.Alignment = BoxContainer.AlignmentMode.Center;
            var hit = new Button
            {
                Flat = true,
                MouseFilter = Control.MouseFilterEnum.Stop,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(48f, 34f),
                TooltipText = slot.Relic is { } r ? $"{slot.NameText} · {r.NameText}（{r.StatusText}）" : $"{slot.NameText} · {SimulTexts.SlotEmpty}（点击配置）",
            };
            hit.Pressed += () => SimulRelicPanelToggled?.Invoke();
            var emptyBtnBox = new StyleBoxEmpty();
            hit.AddThemeStyleboxOverride("normal", emptyBtnBox);
            hit.AddThemeStyleboxOverride("hover", emptyBtnBox);
            hit.AddThemeStyleboxOverride("pressed", emptyBtnBox);
            hit.AddThemeStyleboxOverride("focus", emptyBtnBox);

            string shortText = slot.Relic is { } equipped
                ? (equipped.NameText.Length > 2 ? equipped.NameText[..2] : equipped.NameText)
                : (slot.IsSafe ? "保" : "空");
            Label lbl = Ui.Text(shortText, slot.Relic is not null ? Ui.PanelTop : Ui.SecondaryMutedText, UiTheme.Caption);
            lbl.AddThemeFontOverride("font", Ui.ChineseBoldFont);
            lbl.HorizontalAlignment = HorizontalAlignment.Center;
            lbl.VerticalAlignment = VerticalAlignment.Center;
            lbl.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            hit.AddChild(lbl);
            slotBody.AddChild(hit);
            _simulRelicBeltSlots!.AddChild(frame);
        }
    }

    /// <summary>信物层面板（3 键）在新玩法下的内容（E4）：地图上的信物与预告逐行，文案取 <see cref="SimulTexts"/>（经典的"挂在…上"文案不用）。</summary>
    private void RefreshSimulRelicLayer(SimulSession session, TacticalLayerState layers)
    {
        if (layers.Active != TacticalLayer.Relics)
        {
            return;
        }

        SimulRelicsView relics = session.Relics;
        Ui.Clear(_layerBody);
        _layerBody.AddChild(Ui.Heading($"{Names.Layer(TacticalLayer.Relics)}层"));
        var rows = relics.OnMap
            .OrderBy(r => r.Cell)
            .Select(r => ($"{r.Cell.ToNotation()}　{SimulTexts.RelicLayerRow(r)}", Ui.InfoText))
            .ToList();
        if (relics.Forecast is { } forecast)
        {
            rows.AddRange(forecast.Slots.Select(s => ($"{s.Cell.ToNotation()}　{SimulTexts.RelicForecastRow(s.Kind, forecast.LandingRound)}", Ui.MutedText)));
        }

        AddScroll(_layerBody, rows);
    }

    /// <summary>支持拖拽装槽 / 换位 / 卸下的按钮（v0.1 §11.3）；点击仍保留原有选中与交换行为。</summary>
    private sealed partial class RelicDragButton : Button
    {
        private readonly bool _canDrag;
        private readonly string _dragPayload;
        private readonly Func<string, bool> _canDrop;
        private readonly Action<string> _onDrop;

        public RelicDragButton(
            string text,
            bool pressed,
            bool canDrag,
            string dragPayload,
            Func<string, bool> canDrop,
            Action<string> onDrop)
        {
            Text = text;
            ToggleMode = true;
            ButtonPressed = pressed;
            CustomMinimumSize = new Vector2(0f, UiTheme.ButtonHeightPx);
            _canDrag = canDrag;
            _dragPayload = dragPayload;
            _canDrop = canDrop;
            _onDrop = onDrop;
            Ui.Select(this, pressed);
        }

        public override Variant _GetDragData(Vector2 atPosition)
        {
            if (!_canDrag)
            {
                return default;
            }

            Label preview = Ui.Text(Text, Ui.PanelBorder, UiTheme.Small);
            SetDragPreview(preview);
            return _dragPayload;
        }

        public override bool _CanDropData(Vector2 atPosition, Variant data) =>
            data.VariantType == Variant.Type.String && _canDrop(data.AsString());

        public override void _DropData(Vector2 atPosition, Variant data)
        {
            if (data.VariantType == Variant.Type.String && _canDrop(data.AsString()))
            {
                _onDrop(data.AsString());
            }
        }
    }

    /// <summary>持有列表拖放区：把槽位里的信物拖到这里即卸回列表（v0.1 §11.3）。</summary>
    private sealed partial class RelicDropTarget : VBoxContainer
    {
        private readonly bool _editable;
        private readonly Func<string, bool> _canDrop;
        private readonly Action<string> _onDrop;

        public RelicDropTarget(bool editable, Func<string, bool> canDrop, Action<string> onDrop)
        {
            _editable = editable;
            _canDrop = canDrop;
            _onDrop = onDrop;
        }

        public override bool _CanDropData(Vector2 atPosition, Variant data) =>
            _editable && data.VariantType == Variant.Type.String && _canDrop(data.AsString());

        public override void _DropData(Vector2 atPosition, Variant data)
        {
            if (_editable && data.VariantType == Variant.Type.String && _canDrop(data.AsString()))
            {
                _onDrop(data.AsString());
            }
        }
    }
}
