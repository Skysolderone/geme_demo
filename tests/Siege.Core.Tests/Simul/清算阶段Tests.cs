using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Core.Simul;
using static Siege.Core.Tests.Simul.SimulCarryFixtures;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>Requirement：清算阶段（simul-c J3 / J4；v0.1 §12.7）——对局结束后的状态机、对外接口与公开视图。</summary>
public sealed class 清算阶段Tests
{
    [Fact]
    public void 对局结束才建立清算阶段且阶段仍为已结束()
    {
        // J4：进行中没有清算；结束后对局阶段仍是"已结束"，清算作为独立对象挂出，公开视图同步给出。
        SimulFlow flow = Started(2, f => f.Debug.Stones(P0, "E5"));
        Assert.Null(flow.Endgame);
        Assert.Null(flow.PublicView().Endgame);

        flow.EndByNoDeploy();
        Assert.Equal(SimulPhase.Ended, flow.Phase);
        Assert.NotNull(flow.Endgame);
        Assert.Equal(flow.Result!.Placing, flow.Endgame!.Input.Seats.Select(s => s.Player));
        Assert.Equal(flow.Result.Winners, flow.Endgame.Input.Winners);
        Assert.NotNull(flow.PublicView().Endgame);
    }

    [Fact]
    public void 败者保留交齐后奖池名单才固定()
    {
        // §12.7：败者保留名单确定后奖池名单才固定；公开视图在此之前不给奖池。
        SimulFlow flow = Started(2, f => f.Debug.Stones(P0, "E5"),
            options: Carry((P1, CarryList(Insured(RelicKind.Banner), Plain(RelicKind.WarDrum), Plain(RelicKind.Command)))));
        flow.EndByNoDeploy();
        SimulEndgameSession endgame = flow.Endgame!;

        Assert.Equal(SimulEndgameStep.Retain, endgame.Step);
        Assert.Null(endgame.Pool);
        Assert.Null(flow.PublicView().Endgame!.Pool);
        SimulEndgamePending retain = Assert.Single(endgame.Pending);
        Assert.Equal((P1, 2, 3), (retain.Player, retain.Limit, retain.Candidates.Length));
        Assert.Equal([flow.IdOf(P1, RelicKind.Banner)], retain.Default);   // 不调整即沿用当前安全槽

        endgame.Submit(P1, null);
        Assert.Equal(SimulEndgameStep.CarryOut, endgame.Step);
        Assert.Equal([RelicKind.WarDrum, RelicKind.Command], endgame.Pool!.Value.Select(r => r.Kind));
        Assert.Equal(endgame.Pool.Value.Ids(), flow.PublicView().Endgame!.Pool!.Value.Ids());
    }

    [Fact]
    public void 按保留带出挑选的先后推进()
    {
        // J3：保留（败者）→ 带出（胜者）→ 挑选（按名次）→ 完成；每一步只接受当前待选名单里的人；完成后出报告。
        SimulFlow flow = Started(2, f => f.Debug.Stones(P0, "E5"), options: Carry(
            (P0, CarryList(Plain(RelicKind.WarDrum))),
            (P1, CarryList(Plain(RelicKind.Command), Plain(RelicKind.Watchtower)))));
        flow.EndByNoDeploy();
        SimulEndgameSession endgame = flow.Endgame!;
        int drum = flow.IdOf(P0, RelicKind.WarDrum);
        int command = flow.IdOf(P1, RelicKind.Command);

        Assert.Throws<SiegeRuleException>(() => endgame.Submit(P0, [drum]));   // 保留这一步胜者不能交
        endgame.Submit(P1, []);
        Assert.Equal(SimulEndgameStep.CarryOut, endgame.Step);
        Assert.Equal((P0, 1), (endgame.Pending[0].Player, endgame.Pending[0].Limit));
        Assert.Throws<SiegeRuleException>(() => endgame.Submit(P0, null));     // 带出要给出所选的件
        endgame.Submit(P0, [drum]);
        Assert.Equal(SimulEndgameStep.Pick, endgame.Step);
        Assert.Equal(2, endgame.Pending[0].Limit);
        endgame.Submit(P0, [command]);

        Assert.Equal(SimulEndgameStep.Done, endgame.Step);
        Assert.Empty(endgame.Pending);
        SimulEndgameReport report = endgame.Report!;
        Assert.Equal([drum, command], report.Of(P0).Gains.Ids());
        Assert.Equal(report, flow.PublicView().Endgame!.Report);
        Assert.NotNull(endgame.Refusal(P0, []));
    }

    [Fact]
    public void 没有人要选的步骤直接跳过()
    {
        // J4：两人局败者已认输（没有保留这一步）、胜者交完带出与挑选即完成；奖池为空时挑选额度为 0。
        SimulFlow flow = Started(2, options: Carry((P1, CarryList(Insured(RelicKind.WarDrum)))));
        flow.Resign(P1);
        SimulEndgameSession endgame = flow.Endgame!;
        Assert.Equal(SimulEndgameStep.CarryOut, endgame.Step);
        Assert.Empty(endgame.Pool!.Value);   // 认输者的保险件在安全槽，全部保留
        endgame.Submit(P0, []);
        Assert.Equal(0, Assert.Single(endgame.Pending).Limit);
        endgame.Submit(P0, []);
        Assert.Equal([RelicKind.WarDrum], endgame.Report!.Of(P1).Retained.Select(r => r.Kind));
    }

    [Fact]
    public void 清算结果与纯函数一致且不消费随机()
    {
        // J1：清算阶段只攒选择，结果就是同一个纯函数对同一组选择的输出；整个清算不消费任何随机（掷骰与征召子流的消费次数不变）。
        SimulFlow flow = Started(4, f =>
        {
            f.Debug.Stones(P0, "E5", "G5", "J5");
            f.Debug.Stones(P1, "E8", "G8");
        }, options: Carry(
            (P1, CarryList(Insured(RelicKind.Command))),
            (P2, CarryList(Plain(RelicKind.WarDrum), Insured(RelicKind.Banner))),
            (P3, CarryList(Plain(RelicKind.Watchtower), Plain(RelicKind.Chameleon)))));
        flow.EndByNoDeploy();
        long dice = flow.DiceConsumed;
        long recruit = flow.Hands.RecruitStreamConsumed;
        SimulEndgameSession endgame = flow.Endgame!;
        int drum = flow.IdOf(P2, RelicKind.WarDrum);
        int watch = flow.IdOf(P3, RelicKind.Watchtower);
        int chameleon = flow.IdOf(P3, RelicKind.Chameleon);

        endgame.Submit(P3, [watch]);
        endgame.Submit(P2, null);
        endgame.Submit(P1, [flow.IdOf(P1, RelicKind.Command)]);
        endgame.Submit(P0, []);
        endgame.Submit(P0, [chameleon]);
        endgame.Submit(P1, [drum]);

        SimulEndgameReport expected = SimulEndgame.Settle(endgame.Input, SimulEndgameChoices.Empty
            .WithRetain(P3, watch).WithRetain(P2, flow.IdOf(P2, RelicKind.Banner))
            .WithCarryOut(P0).WithCarryOut(P1, flow.IdOf(P1, RelicKind.Command))
            .WithPicks(P0, chameleon).WithPicks(P1, drum));
        SimulEndgameReport actual = endgame.Report!;
        foreach (PlayerId p in Four)
        {
            Assert.Equal(expected.Of(p).Gains.Ids(), actual.Of(p).Gains.Ids());
            Assert.Equal(expected.Of(p).Pooled.Ids(), actual.Of(p).Pooled.Ids());
        }

        Assert.Equal([drum, chameleon], actual.Pool.Ids());
        Assert.Empty(actual.Vanished);
        Assert.Equal((dice, recruit), (flow.DiceConsumed, flow.Hands.RecruitStreamConsumed));
    }
}
