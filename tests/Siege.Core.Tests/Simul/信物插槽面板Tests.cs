using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Core.Simul;
using Siege.Presentation.Hud;
using Siege.Presentation.Text;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>openspec/specs/simultaneous-round —— Requirement: 信物插槽面板（simul-b B3 E5–E9、E15）。</summary>
/// <remarks>变异记录（B3-S1 实跑）：M18 回合开始不记望台编号 → 红 1（中途装上的望台与军旗标本回合不起作用）。</remarks>
public sealed class 信物插槽面板Tests
{
    [Fact]
    public void 面板列出固定槽临时槽与列表()
    {
        (SimulFlow flow, int[] ids) = 持有列表与插槽Tests.Holding(RelicKind.Chameleon, RelicKind.WarDrum, RelicKind.Command);
        flow.Equip(P0, ids[0], 2);
        flow.Equip(P0, ids[1], 0);
        SimulRelicPanelView panel = SimulRelicPanel.Build(flow.Relics(), P0, P0, editable: true);

        Assert.Equal(["安全槽 1", "安全槽 2", "槽 3", "槽 4", "槽 5", "临时槽 1"], panel.Slots.Select(s => s.NameText));
        Assert.Equal([true, true, false, false, false, false], panel.Slots.Select(s => s.IsSafe));
        Assert.True(panel.Slots[5].IsTemporary);
        Assert.Equal($"#{ids[1]} 战鼓", panel.Slots[0].Relic!.NameText);
        Assert.Equal(("生效", SimulRelicStatus.Effective), (panel.Slots[0].Relic!.StatusText, panel.Slots[0].Relic!.Status));
        SimulListRowView row = Assert.Single(panel.List);
        Assert.Equal((ids[2], "未装槽", true), (row.Relic.Id, row.Relic.StatusText, row.CanEquip));
        Assert.Equal(SimulTexts.RelicPanelTitle, panel.TitleText);
        Assert.Null(panel.LockText);
        Assert.NotNull(panel.HintText);
        Assert.Null(panel.EmptyText);
        Assert.False(panel.Slots[0].CanMoveUp);
        Assert.True(panel.Slots[0].CanMoveDown && panel.Slots[0].CanUnequip);
        Assert.False(panel.Slots[5].CanMoveDown);
        Assert.False(panel.Slots[1].CanMoveUp || panel.Slots[1].CanMoveDown || panel.Slots[1].CanUnequip);   // 空槽没有上下移与卸下
    }

    [Fact]
    public void 中途装上的望台与军旗标本回合不起作用()
    {
        // E7：第 1 回合中途才装上的望台、军旗——生效判定为真，但回合开始时没有读到 → "本回合不起作用"；号令照常"生效"。
        // 第 2 回合开始读到之后，两件都只标"生效"。
        (SimulFlow flow, int[] ids) = 持有列表与插槽Tests.Holding(RelicKind.Watchtower, RelicKind.Banner, RelicKind.Command);
        flow.Equip(P0, ids[0], 2);
        flow.Equip(P0, ids[1], 0);
        flow.Equip(P0, ids[2], 3);

        SimulLoadoutView now = flow.Loadout(P0);
        Assert.Equal([true, true, false], ids.Select(id => now.Relic(id).NotAppliedThisRound));
        Assert.All(ids, id => Assert.True(now.Relic(id).Effective));
        SimulRelicPanelView panel = SimulRelicPanel.Build(flow.Relics(), P0, P0, editable: true);
        Assert.Equal(("本回合不起作用", SimulRelicStatus.NotAppliedThisRound), (panel.Slots[2].Relic!.StatusText, panel.Slots[2].Relic!.Status));

        flow.Play(P0, "C5");
        SimulLoadoutView next = flow.Loadout(P0);
        Assert.All(ids, id => Assert.False(next.Relic(id).NotAppliedThisRound));
        Assert.Contains(ids[0], flow.RelicsReadAtRoundStart);
        Assert.Contains(ids[1], flow.RelicsReadAtRoundStart);
        Assert.Equal(["生效", "生效", "生效"], ids.Select(id => SimulTexts.RelicStatus(next.Relic(id))));
    }

    [Fact]
    public void 先选信物再点槽装入()
    {
        (SimulFlow flow, int[] ids) = 持有列表与插槽Tests.Holding(RelicKind.WarDrum, RelicKind.Banner);
        flow.Equip(P0, ids[0], 1);
        var selection = new SimulRelicSelection();

        selection.ClickList(ids[1]);
        SimulRelicPanelView picking = SimulRelicPanel.Build(flow.Relics(), P0, P0, editable: true, selection);
        Assert.True(picking.List.Single().Relic.Selected);
        Assert.All(picking.Slots, s => Assert.True(s.IsTarget));

        SimulRelicCommand command = selection.ClickSlot(1, occupied: true)!;
        Assert.Equal(new EquipRelicCommand(ids[1], 1), command);
        SimulRelicPanel.Execute(command, flow.PrepFor(P0));
        Assert.Equal(ids[1], flow.Loadout(P0).Slots[1].RelicId);
        Assert.Equal([ids[0]], flow.Loadout(P0).List);   // 满槽替换，原件回列表
        Assert.Null(selection.Relic);

        Assert.Equal(new EquipRelicCommand(ids[0], 0), SimulRelicPanel.EquipToFirstEmpty(flow.Loadout(P0), ids[0]));
    }

    [Fact]
    public void 点两个插槽交换再点同一个取消()
    {
        (SimulFlow flow, int[] ids) = 持有列表与插槽Tests.Holding(RelicKind.WarDrum, RelicKind.Banner);
        flow.Equip(P0, ids[0], 0);
        flow.Equip(P0, ids[1], 3);
        var selection = new SimulRelicSelection();

        Assert.Null(selection.ClickSlot(2, occupied: false));   // 空槽不选中
        Assert.Null(selection.Slot);
        Assert.Null(selection.ClickSlot(3, occupied: true));
        Assert.True(SimulRelicPanel.Build(flow.Relics(), P0, P0, true, selection).Slots[3].Selected);
        Assert.Null(selection.ClickSlot(3, occupied: true));    // 再点同一个取消
        Assert.Null(selection.Slot);

        selection.ClickSlot(3, occupied: true);
        SimulRelicCommand swap = selection.ClickSlot(0, occupied: true)!;
        Assert.Equal(new SwapSlotsCommand(3, 0), swap);
        SimulRelicPanel.Execute(swap, flow.PrepFor(P0));
        SimulRelicPanel.Execute(SimulRelicPanel.Move(0, up: false), flow.PrepFor(P0));
        Assert.Equal([null, ids[1], null, ids[0], null], flow.Loadout(P0).Slots.Select(s => s.RelicId));
        SimulRelicPanel.Execute(new UnequipRelicCommand(1), flow.PrepFor(P0));
        Assert.Equal([ids[1]], flow.Loadout(P0).List);
    }

    [Fact]
    public void 提交后锁定按钮全禁用()
    {
        (SimulFlow flow, int[] ids) = 持有列表与插槽Tests.Holding(RelicKind.WarDrum, RelicKind.Banner);
        flow.Equip(P0, ids[0], 0);
        flow.Submit(P0, "C5");
        var selection = new SimulRelicSelection();
        selection.ClickList(ids[1]);
        SimulRelicPanelView panel = SimulRelicPanel.Build(flow.Relics(), P0, P0, editable: false, selection);

        Assert.Equal(SimulTexts.RelicLocked, panel.LockText);
        Assert.False(panel.Editable);
        Assert.Null(panel.HintText);
        Assert.All(panel.Slots, s => Assert.False(s.CanMoveUp || s.CanMoveDown || s.CanUnequip || s.IsTarget || s.Selected));
        Assert.All(panel.List, r => Assert.False(r.CanEquip || r.Relic.Selected));
        Assert.Throws<SiegeRuleException>(() => SimulRelicPanel.Execute(new EquipRelicCommand(ids[1], 1), flow.PrepFor(P0)));
    }

    [Fact]
    public void 他人面板只读与座位摘要()
    {
        (SimulFlow flow, int[] ids) = 持有列表与插槽Tests.Holding(RelicKind.WarDrum, RelicKind.Banner);
        flow.Equip(P0, ids[0], 0);
        SimulRelicPanelView theirs = SimulRelicPanel.Build(flow.Relics(), P0, P1, editable: true);

        Assert.False(theirs.IsOwn || theirs.Editable);
        Assert.Equal(SimulTexts.RelicPanelTitleOf(P0), theirs.TitleText);
        Assert.Null(theirs.LockText);
        Assert.All(theirs.Slots, s => Assert.False(s.CanMoveUp || s.CanMoveDown || s.CanUnequip));
        Assert.Equal($"#{ids[0]} 战鼓", theirs.Slots[0].Relic!.NameText);
        Assert.Equal("信物 2（装 1）", SimulTexts.LoadoutSummary(flow.Loadout(P0)));
        Assert.Equal("信物 0", SimulTexts.LoadoutSummary(flow.Loadout(P1)));
        Assert.Equal(SimulTexts.RelicNone, SimulRelicPanel.Build(flow.Relics(), P1, P1, true).EmptyText);
    }

    [Fact]
    public void 顺位形成过程文字()
    {
        var formation = new SimulOrderFormation([P1, P0], [new SimulOrderStep(P0, 3, 0, true, [P0, P1]), new SimulOrderStep(P0, 4, 1, false, [P0, P1])], [P0, P1]);
        Assert.Equal($"军旗调序：基础 {Labels.Player(P1)} › {Labels.Player(P0)} → 最终 {Labels.Player(P0)} › {Labels.Player(P1)}", SimulTexts.FormationLine(formation));
        Assert.Equal($"{Labels.Player(P0)} #3 军旗（槽 1）前移 → {Labels.Player(P0)} › {Labels.Player(P1)}", SimulTexts.FormationStep(formation.Steps[0]));
        Assert.Equal($"{Labels.Player(P0)} #4 军旗（槽 2）已在第 1 位，顺位不变", SimulTexts.FormationStep(formation.Steps[1]));
        Assert.Null(SimulTexts.FormationLine(new SimulOrderFormation([P0, P1], [], [P0, P1])));
        Assert.Null(SimulTexts.FormationLine(null));
    }

    [Fact]
    public void 面板文案不含禁用词()
    {
        (SimulFlow flow, int[] ids) = 持有列表与插槽Tests.Holding(RelicKind.WarDrum, RelicKind.Chameleon, RelicKind.Banner);
        flow.Equip(P0, ids[1], 0);
        SimulRelicPanelView panel = SimulRelicPanel.Build(flow.Relics(), P0, P0, editable: true);
        string[] texts =
        [
            SimulTexts.RelicPanelToggle, SimulTexts.RelicPanelTitle, SimulTexts.RelicLocked, SimulTexts.RelicHint, SimulTexts.RelicListTitle,
            SimulTexts.RelicListEmpty, SimulTexts.RelicNone, SimulTexts.SlotEmpty, SimulTexts.RelicEquip, SimulTexts.RelicUnequip,
            SimulTexts.RelicPanelTitleOf(P1), SimulTexts.RelicForecastTag(RelicKind.Command, 4), SimulTexts.RelicForecastRow(RelicKind.Command, 4),
            .. panel.Slots.Select(s => s.NameText), .. panel.List.Select(r => r.Relic.StatusText),
        ];
        Assert.All(texts, t => Assert.False(string.IsNullOrWhiteSpace(t)));
        foreach (string banned in new[] { "棋盘", "棋子", "大回合" })
        {
            Assert.All(texts, t => Assert.DoesNotContain(banned, t, StringComparison.Ordinal));
        }
    }
}
