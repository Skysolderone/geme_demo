using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Core.Simul;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>openspec/specs/simultaneous-round —— Requirement: 临时槽（simul-b J3；v0.1 §5.3；Q12、L6）。算例 F9 取自 design.md。</summary>
/// <remarks>变异记录（B1 实跑）：M5 临时槽缩减不退回 → 红 3（本类全部）；M9 缩减后连锁重算 → 红 1（临时槽缩减只退一次不连锁）；M11 回合开始不重算临时槽 → 红 1（同上）；M12 回合开始先读军旗再重算临时槽（L6-b 改回去）→ 红 1（回合开始先重算临时槽再读军旗与望台）。</remarks>
public sealed class 临时槽Tests
{
    [Fact]
    public void 百变失地临时槽里的信物退回列表()
    {
        // F9：P0 有 1 件生效的百变（来源格 E5，临时槽 1 个，装着望台）。第 5 回合 E5 被 P1 围杀 → 临时槽变 0，望台退回列表。
        SimulFlow flow = Started(2, f =>
        {
            f.Debug.Stones(P0, "E5", "K10");
            f.Debug.Stones(P1, "D5", "F5", "E4");
        }, round: 5, order: [P0, P1]);
        int chameleon = flow.Debug.GrantRelic(P0, "E5", RelicKind.Chameleon, 4);
        int watch = flow.Debug.GrantRelic(P0, "K10", RelicKind.Watchtower, 4);
        flow.Equip(P0, chameleon, 0);
        flow.Equip(P0, watch, SimulRelicRules.FixedSlots);
        Assert.Equal(1, flow.Loadout(P0).TemporarySlots);

        SimulRoundReport report = flow.Play(P1, "E6");

        Assert.Equal(
            [(SimulRelicChangeKind.Lost, chameleon), (SimulRelicChangeKind.ReturnedToList, watch)],
            report.RelicChanges.Select(c => (c.Change, c.RelicId)));
        SimulLoadoutView after = flow.Loadout(P0);
        Assert.Equal(0, after.TemporarySlots);
        Assert.Equal([watch], after.List);
        Assert.Equal(SimulRelicRules.FixedSlots, after.Slots.Length);
    }

    [Fact]
    public void 卸下百变从末槽往前退回()
    {
        // 两件百变（槽 0、槽 1）→ 临时槽 2 个（槽 6、7），各装一件；卸下槽 0 的百变 → 只剩 1 个临时槽，末槽（槽 7）那件退回列表，槽 6 那件留下。
        (SimulFlow flow, int[] ids) = 持有列表与插槽Tests.Holding(RelicKind.Chameleon, RelicKind.Chameleon, RelicKind.WarDrum, RelicKind.Command);
        SimulPrep prep = flow.PrepFor(P0);
        prep.Equip(ids[0], 0);
        prep.Equip(ids[1], 1);
        prep.Equip(ids[2], 5);
        prep.Equip(ids[3], 6);

        SimulRelicChange returned = Assert.Single(prep.Unequip(0));
        Assert.Equal((SimulRelicChangeKind.ReturnedToList, ids[3]), (returned.Change, returned.RelicId));
        SimulLoadoutView after = flow.Loadout(P0);
        Assert.Equal(1, after.TemporarySlots);
        Assert.Equal(ids[2], after.Slots[5].RelicId);
        Assert.Equal([ids[0], ids[3]], after.List);
    }

    [Fact]
    public void 临时槽缩减只退一次不连锁()
    {
        // L6：百变 C1、C2 在槽 0、1，临时槽里装着百变 C3（槽 6）与望台 W（槽 5）→ 临时槽 3 个。
        // 卸下 C1、C2 后件数按调整前算为 1（只剩 C3）→ 取消槽 7、槽 6，C3 退回列表；C3 退回后不再重算，槽 5 的 W 留下。
        (SimulFlow flow, int[] ids) = 持有列表与插槽Tests.Holding(RelicKind.Chameleon, RelicKind.Chameleon, RelicKind.Chameleon, RelicKind.Watchtower);
        SimulPrep prep = flow.PrepFor(P0);
        prep.Equip(ids[0], 0);
        prep.Equip(ids[1], 1);
        prep.Equip(ids[3], 5);
        prep.Equip(ids[2], 6);
        Assert.Equal(3, flow.Loadout(P0).TemporarySlots);

        Assert.Empty(prep.Unequip(0));
        Assert.Equal(2, flow.Loadout(P0).TemporarySlots);
        Assert.Equal(ids[2], Assert.Single(prep.Unequip(1)).RelicId);

        SimulLoadoutView after = flow.Loadout(P0);
        Assert.Equal(1, after.TemporarySlots);
        Assert.Equal(ids[3], after.Slots[5].RelicId);
        Assert.Equal([ids[0], ids[1], ids[2]], after.List);

        // 多出的那个临时槽留到下一次调整：回合开始重算时（生效百变 0 件）退回 W，记在该回合报告的回合开始记录里。
        flow.Play(P0, "C5");
        Assert.Equal(0, flow.Loadout(P0).TemporarySlots);
        Assert.Equal([ids[0], ids[1], ids[2], ids[3]], flow.Loadout(P0).List);
        SimulRoundReport two = flow.Play(P0, "E5");
        SimulRelicChange back = Assert.Single(two.RoundStartRelicChanges);
        Assert.Equal((SimulRelicChangeKind.ReturnedToList, ids[3], P0), (back.Change, back.RelicId, back.Player));
        Assert.Empty(two.RelicChanges);
    }

    [Fact]
    public void 回合开始先重算临时槽再读军旗与望台()
    {
        // L6-b：同上的局面，但留在多出的临时槽（槽 5）里的是军旗 B。第 2 回合开始先重算临时槽（B 退回列表），再按顺位应用军旗——
        // 基础顺位 P1 > P0（P1 单位多），B 不再生效，顺位不变、形成过程没有调整。
        SimulFlow flow = Started(2, f =>
        {
            f.Debug.Stones(P0, "C3", "D3", "E3", "F3");
            f.Debug.Stones(P1, "C8", "D8", "E8", "F8", "G8", "H8", "J8", "K8");
        });
        int c1 = flow.Debug.GrantRelic(P0, "C3", RelicKind.Chameleon, 0);
        int c2 = flow.Debug.GrantRelic(P0, "D3", RelicKind.Chameleon, 0);
        int c3 = flow.Debug.GrantRelic(P0, "E3", RelicKind.Chameleon, 0);
        int banner = flow.Debug.GrantRelic(P0, "F3", RelicKind.Banner, 0);
        SimulPrep prep = flow.PrepFor(P0);
        prep.Equip(c1, 0);
        prep.Equip(c2, 1);
        prep.Equip(banner, 5);
        prep.Equip(c3, 6);
        prep.Unequip(0);
        prep.Unequip(1);
        Assert.Equal(banner, flow.Loadout(P0).Slots[5].RelicId);
        Assert.True(flow.Loadout(P0).Relic(banner).Effective);

        flow.Play(P0, "C5");
        SimulOrderFormation formation = flow.Relics().OrderFormation!;
        Assert.Equal([P1, P0], formation.Base);
        Assert.Empty(formation.Steps);
        Assert.Equal([P1, P0], flow.Order);
        Assert.Null(flow.Loadout(P0).Relic(banner).Slot);
    }
}
