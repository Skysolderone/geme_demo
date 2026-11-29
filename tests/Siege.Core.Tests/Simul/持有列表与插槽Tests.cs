using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Core.Simul;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>openspec/specs/simultaneous-round —— Requirement: 持有列表与插槽（simul-b J2 / J4；v0.1 §11.3、§11.5；Q12、G4）。算例 F8 取自 design.md。</summary>
public sealed class 持有列表与插槽Tests
{
    [Fact]
    public void 五个固定槽前两个是安全槽()
    {
        SimulFlow flow = Started(2);
        SimulLoadoutView loadout = flow.Loadout(P0);

        Assert.Equal(SimulRelicRules.FixedSlots, loadout.Slots.Length);
        Assert.Equal([true, true, false, false, false], loadout.Slots.Select(s => s.IsSafe));
        Assert.All(loadout.Slots, s => Assert.False(s.IsTemporary));
        Assert.All(loadout.Slots, s => Assert.Null(s.RelicId));
        Assert.Empty(loadout.List);
    }

    [Fact]
    public void 满槽换装旧物回到列表末尾()
    {
        // F8：5 个槽全满时，把列表里的军旗装进槽 2 → 原槽 2 那件回到列表末尾。
        (SimulFlow flow, int[] ids) = Holding(RelicKind.WarDrum, RelicKind.Command, RelicKind.Watchtower, RelicKind.WarDrum, RelicKind.Command, RelicKind.Banner, RelicKind.WarDrum);
        for (int slot = 0; slot < 5; slot++)
        {
            flow.Equip(P0, ids[slot], slot);
        }

        Assert.Equal([ids[5], ids[6]], flow.Loadout(P0).List);
        flow.Equip(P0, ids[5], 2);

        SimulLoadoutView after = flow.Loadout(P0);
        Assert.Equal(ids[5], after.Slots[2].RelicId);
        Assert.Equal([ids[6], ids[2]], after.List);
        Assert.Equal(7, after.HeldCount);
    }

    [Fact]
    public void 卸下与交换调整槽位顺序()
    {
        (SimulFlow flow, int[] ids) = Holding(RelicKind.WarDrum, RelicKind.Banner);
        SimulPrep prep = flow.PrepFor(P0);
        prep.Equip(ids[0], 0);
        prep.Equip(ids[1], 3);

        prep.SwapSlots(0, 3);
        Assert.Equal([ids[1], null, null, ids[0], null], flow.Loadout(P0).Slots.Select(s => s.RelicId));
        prep.SwapSlots(3, 4);
        Assert.Equal([ids[1], null, null, null, ids[0]], flow.Loadout(P0).Slots.Select(s => s.RelicId));

        prep.Unequip(0);
        Assert.Equal([ids[1]], flow.Loadout(P0).List);
        Assert.Null(flow.Loadout(P0).Slots[0].RelicId);
    }

    [Fact]
    public void 每件只在列表或一个槽里出现一次()
    {
        (SimulFlow flow, int[] ids) = Holding(RelicKind.WarDrum, RelicKind.Command, RelicKind.Watchtower);
        SimulPrep prep = flow.PrepFor(P0);
        prep.Equip(ids[0], 0);
        prep.Equip(ids[1], 1);
        prep.SwapSlots(1, 4);
        prep.Equip(ids[2], 4);
        prep.Unequip(0);

        SimulLoadoutView loadout = flow.Loadout(P0);
        int[] placed = [.. loadout.List, .. loadout.Slots.Where(s => s.RelicId is not null).Select(s => s.RelicId!.Value)];
        Assert.Equal(ids.Order(), placed.Order());
        Assert.Equal(ids.Order(), loadout.Held.Select(h => h.Id).Order());
    }

    [Fact]
    public void 非法换装给出可读原因()
    {
        (SimulFlow flow, int[] ids) = Holding(RelicKind.WarDrum);
        int others = flow.Debug.GrantRelic(P1, "C9", RelicKind.Banner, 0);
        SimulPrep prep = flow.PrepFor(P0);

        Assert.Contains("不在你的持有列表里", Assert.Throws<SiegeRuleException>(() => prep.Equip(others, 0)).Message);
        Assert.Contains("没有插槽 6", Assert.Throws<SiegeRuleException>(() => prep.Equip(ids[0], 5)).Message);
        Assert.Contains("是空的", Assert.Throws<SiegeRuleException>(() => prep.Unequip(1)).Message);
        prep.Equip(ids[0], 0);
        Assert.Contains("已装在插槽 1", Assert.Throws<SiegeRuleException>(() => prep.Equip(ids[0], 1)).Message);
        Assert.Contains("都是空的", Assert.Throws<SiegeRuleException>(() => prep.SwapSlots(1, 2)).Message);
        Assert.All(new[] { "棋盘", "棋子" }, w => Assert.DoesNotContain(w, Assert.Throws<SiegeRuleException>(() => prep.Equip(others, 0)).Message));
    }

    /// <summary>2 人局第 1 回合：P0 在出生岛 0 的第 3 行起逐格摆单位，并按 <paramref name="kinds"/> 依次持有这些格上的信物（取得回合 0，本回合即可生效）。</summary>
    internal static (SimulFlow Flow, int[] Ids) Holding(params RelicKind[] kinds)
    {
        string[] cells = [.. Enumerable.Range(0, kinds.Length).Select(i => $"{"CDEFGHJK"[i % 8]}{3 + (i / 8)}")];
        SimulFlow flow = Started(2, f => f.Debug.Stones(P0, cells));
        int[] ids = [.. kinds.Select((k, i) => flow.Debug.GrantRelic(P0, cells[i], k, 0))];
        return (flow, ids);
    }
}
