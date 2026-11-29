using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Core.Simul;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>openspec/specs/simultaneous-round —— Requirement: AI 装槽与抢信物（simul-b J6；G6 最简）。</summary>
/// <remarks>变异记录（B2 实跑，只跑 Simul 测试）：M13 部署上限写死 3 → 红 1（部署上限读句柄）；M14 不给信物格加分 → 红 1（中立信物来源格有加分）；M15 空槽不分安全 / 风险 → 红 1（按优先级装槽稀有件先放安全槽）；M16 满槽不替换 → 红 1（满槽时替换优先级更低的）。</remarks>
public sealed class AI装槽与抢信物Tests
{
    [Fact]
    public void 按优先级装槽稀有件先放安全槽()
    {
        // 列表：望台 ×3、战鼓 ×2、号令、军旗（编号依此）→ 军旗进安全槽 0；号令、战鼓、战鼓先占风险槽 2–4；剩下一个空位是安全槽 1，给望台；另两件望台留在列表。
        (SimulFlow flow, int[] ids) = 持有列表与插槽Tests.Holding(
            RelicKind.Watchtower, RelicKind.Watchtower, RelicKind.Watchtower, RelicKind.WarDrum, RelicKind.WarDrum, RelicKind.Command, RelicKind.Banner);
        SimulGreedyAi.EquipRelics(flow.PrepFor(P0));

        SimulLoadoutView l = flow.Loadout(P0);
        Assert.Equal([ids[6], ids[0], ids[5], ids[3], ids[4]], l.Slots.Select(s => s.RelicId!.Value));
        Assert.Equal([ids[1], ids[2]], l.List);
    }

    [Fact]
    public void 满槽时替换优先级更低的()
    {
        // 5 个槽全是望台，列表里有号令 → 号令替换编号最大的那件望台（槽 4），被替换的回到列表。
        (SimulFlow flow, int[] ids) = 持有列表与插槽Tests.Holding(
            RelicKind.Watchtower, RelicKind.Watchtower, RelicKind.Watchtower, RelicKind.Watchtower, RelicKind.Watchtower, RelicKind.Command, RelicKind.Chameleon);
        SimulPrep prep = flow.PrepFor(P0);
        for (int i = 0; i < 5; i++)
        {
            prep.Equip(ids[i], i);
        }

        SimulGreedyAi.EquipRelics(prep);
        SimulLoadoutView l = flow.Loadout(P0);
        Assert.Equal(ids[5], l.Slots[4].RelicId);
        Assert.Equal([ids[0], ids[1], ids[2], ids[3]], l.Slots.Take(4).Select(s => s.RelicId!.Value));
        Assert.Equal([ids[6], ids[4]], l.List);   // 百变比望台低，不替换
    }

    [Fact]
    public void 已装的稀有件换进安全槽()
    {
        (SimulFlow flow, int[] ids) = 持有列表与插槽Tests.Holding(RelicKind.WarDrum, RelicKind.Command, RelicKind.Banner);
        SimulPrep prep = flow.PrepFor(P0);
        prep.Equip(ids[0], 0);
        prep.Equip(ids[1], 1);
        prep.Equip(ids[2], 3);

        SimulGreedyAi.EquipRelics(prep);
        SimulLoadoutView l = flow.Loadout(P0);
        Assert.Equal(ids[2], l.Slots[0].RelicId);
        Assert.Equal(ids[0], l.Slots[3].RelicId);
        Assert.Equal(ids[1], l.Slots[1].RelicId);
    }

    [Fact]
    public void 部署上限读句柄()
    {
        // P0 列表里有一件号令（第 1 回合可生效）：AI 先装槽，部署上限变 4，本回合部署 4 个（四角各有单位，候选格够多）。
        SimulFlow flow = Started(2, f => f.Debug.Stones(P0, "K10", "C3", "C10", "K3"));
        flow.Debug.GrantRelic(P0, "K10", RelicKind.Command, 0);
        SimulAiDecision decision = SimulGreedyAi.Play(flow.PublicView(), flow.PrepFor(P0));

        Assert.Equal(4, flow.DeployLimitOf(P0));
        Assert.Single(decision.RelicMoves);
        Assert.Equal(4, decision.Placements.Length);
    }

    [Fact]
    public void 中立信物来源格有加分()
    {
        // 第 4 回合空图：各格增量相同、按坐标序取；M5 上有中立信物（加分）→ AI 第一枚就部署在 M5。没有信物时第一枚不在 M5。
        SimulFlow plain = Started(2, round: 4, order: [P0, P1]);
        SimulAiDecision without = SimulGreedyAi.Play(plain.PublicView(), plain.PrepFor(P0));
        Assert.NotEqual(Coord.Parse("M5"), without.Placements[0].Coord);

        SimulFlow flow = Started(2, round: 4, order: [P0, P1]);
        flow.Debug.LandRelic("M5", RelicKind.WarDrum);
        SimulAiDecision with = SimulGreedyAi.Play(flow.PublicView(), flow.PrepFor(P0));
        Assert.Equal(Coord.Parse("M5"), with.Placements[0].Coord);
    }
}
