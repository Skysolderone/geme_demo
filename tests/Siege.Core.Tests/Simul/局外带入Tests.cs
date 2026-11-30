using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Core.Recruit;
using Siege.Core.Simul;
using static Siege.Core.Tests.Simul.SimulCarryFixtures;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>Requirement：局外带入（simul-c J2；v0.1 §11.1；G4、L1、M1、M2）。</summary>
public sealed class 局外带入Tests
{
    [Fact]
    public void 保险件进安全槽其余进风险槽()
    {
        // G1：清单 [战鼓(保), 望台, 军旗(保), 号令] → 安全槽 1 = 战鼓、安全槽 2 = 军旗、槽 3 = 望台、槽 4 = 号令；第 1 回合望台就生效（展示 6、可选 4）。
        SimulFlow flow = Started(2, options: Carry((P0, CarryList(
            Insured(RelicKind.WarDrum), Plain(RelicKind.Watchtower), Insured(RelicKind.Banner), Plain(RelicKind.Command)))));

        SimulLoadoutView loadout = flow.LoadoutOf(P0);
        Assert.Equal(
            [RelicKind.WarDrum, RelicKind.Banner, RelicKind.Watchtower, RelicKind.Command, null],
            loadout.Slots.Select(s => s.RelicId is { } id ? loadout.Relic(id).Kind : (RelicKind?)null));
        Assert.Empty(loadout.List);
        Assert.All(loadout.Held, h =>
        {
            Assert.True(h.Carried);
            Assert.Null(h.Cell);
            Assert.Equal(0, h.AcquiredRound);
            Assert.True(h.Effective);
        });
        Assert.Equal([true, true, false, false], loadout.Held.OrderBy(h => h.Slot).Select(h => h.Insured));
        Assert.Equal(1, flow.Round);
        Assert.Equal(1, flow.RoundStartWatchtowersOf(P0));
        Assert.Equal((6, 4), Shape(flow.PrepFor(P0).EnterRecruit()));
        Assert.Equal((5, 3), Shape(flow.PrepFor(P1).EnterRecruit()));
        Assert.Equal(4, flow.DeployLimitOf(P0));   // 号令在槽 4，第 1 回合起生效
        Assert.Empty(flow.Relics().OnMap);          // 带入件不在地图上
    }

    [Fact]
    public void 风险槽放不下的进持有列表()
    {
        // J2 补充（歧义，待主会话裁决）：清单只限"至多 5 件、保险至多 2 件"，5 件都不勾保险时风险槽只有 3 个 → 多出的 2 件按清单顺序进持有列表，不占安全槽。
        RelicLoadout loadout = CarryList(
            Plain(RelicKind.WarDrum), Plain(RelicKind.Command), Plain(RelicKind.Watchtower), Plain(RelicKind.Chameleon), Plain(RelicKind.Banner));
        Assert.Equal([2, 3, 4, null, null], SimulCarry.TargetSlots(loadout));
        Assert.Equal([0, 2, 3, 4, null], SimulCarry.TargetSlots(CarryList(
            Insured(RelicKind.WarDrum), Plain(RelicKind.Command), Plain(RelicKind.Watchtower), Plain(RelicKind.Chameleon), Plain(RelicKind.Banner))));

        SimulFlow flow = Started(2, options: Carry((P0, loadout)));
        SimulLoadoutView view = flow.LoadoutOf(P0);
        Assert.Equal([null, null], view.Slots.Take(2).Select(s => s.RelicId));
        Assert.Equal([RelicKind.Chameleon, RelicKind.Banner], view.List.Select(id => view.Relic(id).Kind));
        Assert.Equal(5, view.HeldCount);
    }

    [Fact]
    public void 带入件不会失地()
    {
        // G2：带入的战鼓装在安全槽，P0 的单位全被围杀 → 战鼓仍在 P0 的配置里；同一回合 P0 另一件地图信物（来源格 E5）失去，作对照。
        SimulFlow flow = Started(2, f =>
        {
            f.Debug.Stones(P0, "E5");
            f.Debug.Stones(P1, "D5", "F5", "E4");
        }, round: 7, order: [P0, P1], options: Carry((P0, CarryList(Insured(RelicKind.WarDrum)))));
        int carried = flow.SlotOf(P0, 0)!.Value;
        int map = flow.Debug.GrantRelic(P0, "E5", RelicKind.Command, 6);
        flow.Equip(P0, map, 2);

        SimulRoundReport seven = flow.Play(P1, "E6");

        Assert.Empty(flow.Board.GroupsOf(P0));                       // 全灭
        Assert.Contains(seven.RelicChanges, c => c.RelicId == map && c.Change == SimulRelicChangeKind.Lost);
        Assert.DoesNotContain(seven.RelicChanges, c => c.RelicId == carried);
        Assert.Equal(carried, flow.SlotOf(P0, 0));
        Assert.Null(flow.SlotOf(P0, 2));
        Assert.Equal(1, flow.LoadoutOf(P0).HeldCount);
        Assert.True(flow.LoadoutOf(P0).Relic(carried).Effective);
    }

    [Fact]
    public void 带入件可以换装与卸回()
    {
        // J2：对局中带入件与地图信物一样可以换装、卸回列表；暂放挂带入仍然拒绝（见"部署校验"）。
        SimulFlow flow = Started(2, options: Carry((P0, CarryList(Insured(RelicKind.WarDrum), Plain(RelicKind.Command)))));
        int drum = flow.SlotOf(P0, 0)!.Value;
        int command = flow.SlotOf(P0, 2)!.Value;

        flow.PrepFor(P0).Unequip(0);
        flow.PrepFor(P0).SwapSlots(2, 4);
        Assert.Equal([drum], flow.LoadoutOf(P0).List);
        Assert.Equal(command, flow.SlotOf(P0, 4));
        flow.Equip(P0, drum, 1);
        Assert.Equal(drum, flow.SlotOf(P0, 1));
        Assert.True(flow.LoadoutOf(P0).Relic(drum).Insured);   // 保险标记随件，与所在槽无关
    }

    [Fact]
    public void AI带入件数与本机相同()
    {
        // M2：AI 的带入沿用 RelicCarryAi.ForHumanMatch（子流 carry-ai），件数等于本机带入件数；本机不带入时 AI 也不带入。
        RelicLoadout mine = CarryList(Insured(RelicKind.Banner), Plain(RelicKind.Command), Plain(RelicKind.WarDrum));
        var all = RelicCarryAi.ForHumanMatch(Seed, PlayersOf(4), P0, mine);
        SimulFlow flow = Started(4, options: new SimulOptions { CarryIn = all });

        Assert.Equal(mine, all[P0]);
        foreach (PlayerId ai in new[] { P1, P2, P3 })
        {
            SimulLoadoutView view = flow.LoadoutOf(ai);
            Assert.Equal(3, view.HeldCount);
            Assert.All(view.Held, h => Assert.True(h.Carried));
            Assert.Equal(all[ai].InsuredCount, view.Held.Count(h => h.Slot is 0 or 1));
            Assert.All(view.Held.Where(h => h.Slot is 0 or 1), h => Assert.True(h.Insured));
        }

        Assert.Empty(RelicCarryAi.ForHumanMatch(Seed, PlayersOf(4), P0, RelicLoadout.Empty));
    }

    [Fact]
    public void 带入件先分配编号不带入时编号不变()
    {
        // J2：带入件在开局时先于一切地图信物分配编号；不带入（含空清单）时地图信物编号与段 B 逐位相同。
        SimulFlow plain = Started(2);
        SimulFlow empty = Started(2, options: Carry((P0, RelicLoadout.Empty)));
        SimulFlow carried = Started(2, options: Carry((P0, CarryList(Plain(RelicKind.WarDrum), Plain(RelicKind.Command)))));

        Assert.Equal(0, plain.Debug.LandRelic("H8", RelicKind.Watchtower));
        Assert.Equal(0, empty.Debug.LandRelic("H8", RelicKind.Watchtower));
        Assert.Equal([0, 1], carried.LoadoutOf(P0).Held.Select(h => h.Id).Order());
        Assert.Equal(2, carried.Debug.LandRelic("H8", RelicKind.Watchtower));
        Assert.Single(carried.Relics().OnMap);
    }

    [Fact]
    public void 带入清单不合规拒绝建局()
    {
        // M1：至多 5 件、保险至多 2 件；清单里的玩家必须在本局名单中。
        RelicLoadout six = new([.. Enumerable.Repeat(Plain(RelicKind.WarDrum), 6)]);
        RelicLoadout threeInsured = CarryList(Insured(RelicKind.WarDrum), Insured(RelicKind.Command), Insured(RelicKind.Watchtower));
        Assert.Throws<ArgumentException>(() => Started(2, options: Carry((P0, six))));
        Assert.Throws<ArgumentException>(() => Started(2, options: Carry((P0, threeInsured))));
        Assert.Throws<ArgumentException>(() => Started(2, options: Carry((P2, CarryList(Plain(RelicKind.WarDrum))))));
    }

    private static (int Reveal, int Picks) Shape(RecruitPanelView panel) => (panel.Candidates.Length, panel.FreePickCount);
}
