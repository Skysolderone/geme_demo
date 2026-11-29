using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Core.Simul;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>openspec/specs/simultaneous-round —— Requirement: 生效时机（simul-b J2；v0.1 §11.4；Q04）。算例 F1、F2、F5 取自 design.md。</summary>
/// <remarks>
/// 变异记录（B1 实跑）：M1 生效判定改成"取得回合 ≤ 本回合" → 红 2（本回合新取得的已装槽也要下回合生效、生效判定只看装槽与取得回合）。
/// 按 J2，取得只发生在结算末尾、随后立即进入下一回合，所以走正常接口时"本回合取得、已装槽"的状态到不了；
/// <see cref="本回合新取得的已装槽也要下回合生效"/> 用测试接缝直接给出这一状态，守住生效判定本身。
/// </remarks>
public sealed class 生效时机Tests
{
    [Fact]
    public void 本回合新取得的已装槽也要下回合生效()
    {
        // F1 后半：P0 第 5 回合取得号令（取得回合 5）并装进槽 → 第 5 回合不生效（部署上限仍 3，标"下回合生效"），第 6 回合生效（上限 4）。
        SimulFlow flow = Started(2, f => f.Debug.Stones(P0, "E5"), round: 5, order: [P0, P1]);
        int id = flow.Debug.GrantRelic(P0, "E5", RelicKind.Command, 5);
        flow.Equip(P0, id, 0);

        SimulHeldRelic relic = flow.Loadout(P0).Relic(id);
        Assert.Equal((0, false, true), (relic.Slot, relic.Effective, relic.EffectiveNextRound));
        Assert.Equal(3, flow.DeployLimitOf(P0));
        Assert.True(flow.CheckOf(P0, "C3", "E3", "G3", "J3").Has(SimulRejectKind.OverLimit));

        flow.CheckOf(P0);   // 清空暂放
        flow.Play(P0, "C3");
        Assert.Equal(6, flow.Round);
        relic = flow.Loadout(P0).Relic(id);
        Assert.Equal((true, false), (relic.Effective, relic.EffectiveNextRound));
        Assert.Equal(4, flow.DeployLimitOf(P0));
    }

    [Fact]
    public void 换装当回合生效()
    {
        // F2：P0 在第 5 回合取得号令（进列表），第 6 回合准备阶段装进槽 → 第 6 回合部署上限 4。
        SimulFlow flow = Started(2, round: 5, order: [P0, P1]);
        int id = flow.Debug.LandRelic("E5", RelicKind.Command);
        flow.Play(P0, "E5");
        Assert.Equal(3, flow.DeployLimitOf(P0));

        flow.Equip(P0, id, 1);
        Assert.Equal(4, flow.DeployLimitOf(P0));
        Assert.Equal(4, flow.PrepFor(P0).DeployLimit);
        Assert.True(flow.CheckOf(P0, "C3", "E3", "G3", "J3").IsValid);
        Assert.True(flow.CheckOf(P0, "C3", "E3", "G3", "J3", "C7").Has(SimulRejectKind.OverLimit));
        Assert.Equal(3, flow.DeployLimitOf(P1));
        Assert.Equal(3, SimulRules.DeployLimit);

        SimulViewerPayload payload = flow.PublishFor(P0);
        Assert.Equal(4, payload.OwnPreview!.DeployLimit);
        Assert.Equal(4, payload.Supplement.Structures.Single(s => s.Player == P0).Parameters!.DeployLimit.Value);
        Assert.Equal(3, payload.Supplement.Structures.Single(s => s.Player == P0).Parameters!.DeployLimit.Base);
    }

    [Fact]
    public void 本回合新取得不加成()
    {
        // F5：P0 同一回合部署到战鼓来源格 Y = H8（取得）和冲突格 X = E5；X 的战力不含这件战鼓（1 + 2 = 3，信物 0）。
        SimulFlow flow = Started(2, f =>
        {
            f.Debug.Stones(P0, "D5", "E4");
            f.Debug.Stones(P1, "F5");
        }, round: 5, order: [P0, P1]);
        int id = flow.Debug.LandRelic("H8", RelicKind.WarDrum);
        flow.Submit(P0, "E5", "H8");
        flow.Submit(P1, "E5");
        SimulRoundReport report = flow.ResolveRound();

        SimulConflictEntrant p0 = Assert.Single(report.Conflicts).EntrantOf(P0);
        Assert.Equal((1, 2, 0, 3), (p0.BasePower, p0.Support, p0.RelicBonus, p0.Power));
        Assert.Equal(SimulRelicChangeKind.Acquired, Assert.Single(report.ChangesOf(id)).Change);
        Assert.Equal(5, flow.Loadout(P0).Relic(id).AcquiredRound);
    }

    [Fact]
    public void 列表中的信物不提供效果()
    {
        SimulFlow flow = Started(2, f => f.Debug.Stones(P0, "E5", "C3"), round: 5, order: [P0, P1]);
        int command = flow.Debug.GrantRelic(P0, "E5", RelicKind.Command, 1);
        flow.Debug.GrantRelic(P0, "C3", RelicKind.Chameleon, 1);

        SimulLoadoutView loadout = flow.Loadout(P0);
        Assert.All(loadout.Held, h => Assert.False(h.Effective || h.EffectiveNextRound));
        Assert.Equal(0, loadout.TemporarySlots);
        Assert.Equal(3, flow.DeployLimitOf(P0));

        flow.Equip(P0, command, 4);
        Assert.Equal(4, flow.DeployLimitOf(P0));
    }

    [Fact]
    public void 生效判定只看装槽与取得回合()
    {
        Assert.True(SimulRelicRules.IsEffective(0, 4, 5));
        Assert.False(SimulRelicRules.IsEffective(0, 5, 5));
        Assert.False(SimulRelicRules.IsEffective(null, 1, 5));
        Assert.True(SimulRelicRules.IsEffective(SimulRelicRules.FixedSlots, 1, 5));
    }
}
