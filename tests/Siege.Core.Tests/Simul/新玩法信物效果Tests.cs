using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Core.Recruit;
using Siege.Core.Simul;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>openspec/specs/simultaneous-round —— Requirement: 新玩法信物效果（simul-b J3；v0.1 §5.3、§8.1、§9.1；Q06、Q07、L2、L5）。算例 F4、F7 取自 design.md。</summary>
/// <remarks>变异记录（B1 实跑）：M7 战鼓不加成 → 红 2（战鼓加成计入冲突战力、同种信物按件数叠加）；M8 望台不读 → 红 1（望台在回合开始读取）。</remarks>
public sealed class 新玩法信物效果Tests
{
    [Fact]
    public void 战鼓加成计入冲突战力()
    {
        // F4：P0 装着 1 件生效的战鼓，与 P1 争 E5：基础 1 + 支援 1 + 信物 1 = 3，对 P1 的 1 + 1 = 2 胜出；战力构成里列出信物 +1。
        SimulFlow flow = Started(2, f =>
        {
            f.Debug.Stones(P0, "D5", "J9");
            f.Debug.Stones(P1, "F5");
        }, round: 5, order: [P0, P1]);
        int drum = flow.Debug.GrantRelic(P0, "J9", RelicKind.WarDrum, 4);
        flow.Equip(P0, drum, 0);
        flow.Submit(P0, "E5");
        flow.Submit(P1, "E5");
        SimulConflict conflict = Assert.Single(flow.ResolveRound().Conflicts);

        SimulConflictEntrant p0 = conflict.EntrantOf(P0);
        Assert.Equal((1, 1, 1, 3), (p0.BasePower, p0.Support, p0.RelicBonus, p0.Power));
        Assert.Equal((0, 2), (conflict.EntrantOf(P1).RelicBonus, conflict.EntrantOf(P1).Power));
        Assert.Equal(P0, conflict.Winner);
        Assert.Empty(conflict.Rolls);
        Assert.Equal("E5：P0 3 : P1 2，P0 胜", conflict.Describe());
    }

    [Fact]
    public void 同种信物按件数叠加()
    {
        // 两件生效的号令：部署上限 3 + 2 = 5；两件生效的战鼓：每个投入冲突的单位 +2。
        (SimulFlow flow, int[] ids) = 持有列表与插槽Tests.Holding(RelicKind.Command, RelicKind.Command, RelicKind.WarDrum, RelicKind.WarDrum);
        SimulPrep prep = flow.PrepFor(P0);
        for (int i = 0; i < ids.Length; i++)
        {
            prep.Equip(ids[i], i);
        }

        Assert.Equal(5, flow.DeployLimitOf(P0));
        flow.Submit(P0, "C5", "E5", "G5", "J5", "C7");
        flow.Submit(P1, "E5");
        SimulConflictEntrant p0 = Assert.Single(flow.ResolveRound().Conflicts).EntrantOf(P0);
        Assert.Equal(2, p0.RelicBonus);
    }

    [Fact]
    public void 望台在回合开始读取()
    {
        // F7：P0 回合开始时已装生效的望台 → 本回合候选展示 6、可选 4；P1 回合中途才换入 → 本回合仍是 5 / 3，下回合起才是 6 / 4。
        SimulFlow flow = Started(2, f =>
        {
            f.Debug.Stones(P0, "K10");
            f.Debug.Stones(P1, "C10");
        });
        int mine = flow.Debug.GrantRelic(P0, "K10", RelicKind.Watchtower, 0);
        int theirs = flow.Debug.GrantRelic(P1, "C10", RelicKind.Watchtower, 0);
        flow.Equip(P0, mine, 0);
        Assert.Equal((5, 3), Shape(flow.PrepFor(P0).EnterRecruit()));   // 第 1 回合开始时 P0 还没装
        flow.Play(P0, "C3");

        Assert.Equal((6, 4), Shape(flow.PrepFor(P0).EnterRecruit()));
        flow.Equip(P1, theirs, 0);
        Assert.True(flow.Loadout(P1).Relic(theirs).Effective);
        Assert.Equal((5, 3), Shape(flow.PrepFor(P1).EnterRecruit()));
        Assert.Equal([(6, 4), (5, 3)], flow.PublishFor(P0).Supplement.Structures
            .Select(s => (s.Parameters!.RevealCount.Value, s.Parameters.FreePickCount.Value)));   // 结构参数与本回合实际读到的一致
        flow.Play(P0, "E3");

        Assert.Equal((6, 4), Shape(flow.PrepFor(P1).EnterRecruit()));
        Assert.Equal((6, 4), Shape(flow.PrepFor(P0).EnterRecruit()));
    }

    [Fact]
    public void 百变加临时槽()
    {
        (SimulFlow flow, int[] ids) = 持有列表与插槽Tests.Holding(RelicKind.Chameleon, RelicKind.Chameleon);
        flow.Equip(P0, ids[0], 4);
        SimulLoadoutView one = flow.Loadout(P0);
        Assert.Equal(1, one.TemporarySlots);
        SimulSlotView temp = one.Slots[SimulRelicRules.FixedSlots];
        Assert.Equal((true, false, null), (temp.IsTemporary, temp.IsSafe, temp.RelicId));

        flow.Equip(P0, ids[1], SimulRelicRules.FixedSlots);
        Assert.Equal(2, flow.Loadout(P0).TemporarySlots);
    }

    private static (int Reveal, int Picks) Shape(RecruitPanelView panel) => (panel.Candidates.Length, panel.FreePickCount);
}
