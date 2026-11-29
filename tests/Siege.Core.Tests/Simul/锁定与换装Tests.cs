using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Core.Simul;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>openspec/specs/simultaneous-round —— Requirement: 锁定与换装（simul-b J4；v0.1 §7.3、§7.4；Q01、L5）。算例 F10 取自 design.md。</summary>
/// <remarks>变异记录（B1 实跑）：M3 换装只查准备阶段、不查本人已提交 → 红 2（提交后不能换装撤回后可以、全员提交后配置不变直到结算完成）。</remarks>
public sealed class 锁定与换装Tests
{
    [Fact]
    public void 提交后不能换装撤回后可以()
    {
        // F10 前半：P0 已提交后，装槽请求被拒绝；撤回提交后可以装。
        (SimulFlow flow, int[] ids) = 持有列表与插槽Tests.Holding(RelicKind.WarDrum, RelicKind.Banner);
        SimulPrep prep = flow.PrepFor(P0);
        prep.Equip(ids[0], 0);
        Assert.True(prep.Submit().IsValid);

        Assert.Contains("信物配置已锁定", Assert.Throws<SiegeRuleException>(() => prep.Equip(ids[1], 1)).Message);
        Assert.Throws<SiegeRuleException>(() => prep.Unequip(0));
        Assert.Throws<SiegeRuleException>(() => prep.SwapSlots(0, 1));
        Assert.Equal([ids[1]], flow.Loadout(P0).List);

        prep.Withdraw();
        prep.Equip(ids[1], 1);
        Assert.Equal(ids[1], flow.Loadout(P0).Slots[1].RelicId);
    }

    [Fact]
    public void 全员提交后配置不变直到结算完成()
    {
        // F10 后半：全员提交后任何人都改不了配置；结算按锁定的配置（报告记下），结算完成后新回合才能再改。
        (SimulFlow flow, int[] ids) = 持有列表与插槽Tests.Holding(RelicKind.WarDrum, RelicKind.Command);
        int theirs = flow.Debug.GrantRelic(P1, "C9", RelicKind.Banner, 0);
        flow.Debug.Stones(P1, "C9");
        flow.Equip(P0, ids[0], 0);
        flow.Submit(P0, "C5");
        flow.SubmitRestEmpty();
        Assert.True(flow.AllSubmitted);
        SimulLoadoutView before = flow.Loadout(P0);

        Assert.Throws<SiegeRuleException>(() => flow.PrepFor(P0).Equip(ids[1], 1));
        Assert.Throws<SiegeRuleException>(() => flow.PrepFor(P1).Equip(theirs, 0));
        Assert.Equal(before.Slots, flow.Loadout(P0).Slots);
        Assert.Equal(before.List, flow.Loadout(P0).List);

        SimulRoundReport report = flow.ResolveRound();
        SimulLoadoutView locked = report.Loadouts.Single(l => l.Player == P0);
        Assert.Equal(before.Slots, locked.Slots);
        Assert.Equal(before.List, locked.List);
        Assert.Empty(report.Loadouts.Single(l => l.Player == P1).Slots.Where(s => s.RelicId is not null));

        flow.Equip(P0, ids[1], 1);
        Assert.Equal(ids[1], flow.Loadout(P0).Slots[1].RelicId);
    }

    [Fact]
    public void 锁定从统一揭晓起算()
    {
        // 口径：统一揭晓即 ResolveRound。全员提交之后、揭晓之前，撤回提交的玩家回到可编辑状态（段 A Q09 的撤回语义不变），可以再换装；揭晓按那一刻的配置锁定。
        (SimulFlow flow, int[] ids) = 持有列表与插槽Tests.Holding(RelicKind.WarDrum, RelicKind.Command);
        flow.Submit(P0, "C5");
        flow.SubmitRestEmpty();
        Assert.True(flow.AllSubmitted);

        SimulPrep prep = flow.PrepFor(P0);
        prep.Withdraw();
        Assert.False(flow.AllSubmitted);
        prep.Equip(ids[1], 0);
        Assert.True(prep.Submit().IsValid);

        SimulRoundReport report = flow.ResolveRound();
        Assert.Equal(ids[1], report.Loadouts.Single(l => l.Player == P0).Slots[0].RelicId);
    }

    [Fact]
    public void 换装不消费任何随机()
    {
        (SimulFlow flow, int[] ids) = 持有列表与插槽Tests.Holding(RelicKind.WarDrum, RelicKind.Command, RelicKind.Chameleon);
        long recruit = flow.Hands.RecruitStreamConsumed;
        long dice = flow.DiceConsumed;
        SimulPrep prep = flow.PrepFor(P0);
        prep.Equip(ids[2], 0);
        prep.Equip(ids[0], 5);
        prep.SwapSlots(5, 1);
        prep.Equip(ids[1], 2);
        prep.Unequip(0);

        Assert.Equal(recruit, flow.Hands.RecruitStreamConsumed);
        Assert.Equal(dice, flow.DiceConsumed);
    }
}
