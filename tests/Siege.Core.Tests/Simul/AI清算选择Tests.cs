using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Core.Simul;
using static Siege.Core.Tests.Simul.SimulCarryFixtures;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>Requirement：AI 清算选择（simul-c J3 / J5：败者沿用安全槽；胜者带出与挑选按"稀有优先 → 军旗 &gt; 号令 &gt; 战鼓 &gt; 望台 &gt; 百变 → 编号"；不消费随机）。</summary>
public sealed class AI清算选择Tests
{
    private const RelicKind Drum = RelicKind.WarDrum;
    private const RelicKind Command = RelicKind.Command;
    private const RelicKind Watch = RelicKind.Watchtower;
    private const RelicKind Chameleon = RelicKind.Chameleon;
    private const RelicKind Banner = RelicKind.Banner;

    [Fact]
    public void 败者沿用当前安全槽()
    {
        // J3：AI 败者交"不调整"，按当前安全槽保留。
        SimulFlow flow = Started(2, f => f.Debug.Stones(P0, "E5"),
            options: Carry((P1, CarryList(Plain(Drum), Insured(Banner), Plain(Command)))));
        flow.EndByNoDeploy();
        SimulEndgamePending retain = Assert.Single(flow.Endgame!.Pending);
        Assert.Null(SimulEndgameAi.Choose(retain));

        SimulEndgameAi.Advance(flow.Endgame, new HashSet<PlayerId> { P1 });
        Assert.Equal([Banner], SimulEndgame.DefaultRetain(flow.Endgame.Input.Seat(P1)).Select(id => flow.LoadoutOf(P1).Relic(id).Kind));
        Assert.Equal([Drum, Command], flow.Endgame.Pool!.Value.Select(r => r.Kind));
    }

    [Fact]
    public void 带出按稀有与优先级取前五件()
    {
        // 持有 7 件（编号与种类次序故意打乱）：军旗 #6 → 号令 #4、#7 → 战鼓 #2、#5；望台 #3、百变 #1 没选进。
        SimulEndgameRelic[] held =
        [
            R(1, Chameleon, P0), R(2, Drum, P0), R(3, Watch, P0), R(4, Command, P0), R(5, Drum, P0), R(6, Banner, P0), R(7, Command, P0),
        ];
        Assert.Equal([6, 4, 7, 2, 5], SimulEndgameAi.CarryOut(held));
        Assert.Equal([6, 4, 7, 2, 5, 3, 1], SimulEndgameAi.Ranked(held).Ids());
        Assert.Equal([3, 1], SimulEndgameAi.CarryOut([R(1, Chameleon, P0), R(3, Watch, P0)]));
    }

    [Fact]
    public void 挑选按同一排序取到额度为止()
    {
        // 剩余奖池 5 件，额度 3 → 军旗、号令、战鼓；额度大于剩余件数时取到空为止。
        SimulEndgameRelic[] remaining = [R(10, Chameleon, P2), R(11, Drum, P2), R(12, Watch, P3), R(13, Banner, P3), R(14, Command, P3)];
        Assert.Equal([13, 14, 11], SimulEndgameAi.Picks(remaining, 3));
        Assert.Equal([13, 14], SimulEndgameAi.Picks(remaining, 2));
        Assert.Equal(5, SimulEndgameAi.Picks(remaining, 9).Length);
        Assert.Empty(SimulEndgameAi.Picks([], 3));
    }

    [Fact]
    public void 推进到轮到本机为止()
    {
        // 4 人局胜者 P0（第 1）、P1（第 2），败者 P2、P3。
        // 本机 = P2（败者）：AI 交完其余保留后停在 P2 的保留；本机 = P1（第二名）：AI 交完保留与 P0 的带出后停在 P1 的带出，交完再推进，P0 先挑，停在 P1 的挑选。
        SimulFlow flow = FourWithPool();
        SimulEndgameSession endgame = flow.Endgame!;
        var aiButP2 = new HashSet<PlayerId> { P0, P1, P3 };
        SimulEndgamePending stop = SimulEndgameAi.Advance(endgame, aiButP2)!;
        Assert.Equal((P2, SimulEndgameStep.Retain), (stop.Player, stop.Step));
        Assert.Equal([P2], endgame.Pending.Select(p => p.Player));
        endgame.Submit(P2, null);

        var aiButP1 = new HashSet<PlayerId> { P0, P2, P3 };
        stop = SimulEndgameAi.Advance(endgame, aiButP1)!;
        Assert.Equal((P1, SimulEndgameStep.CarryOut), (stop.Player, stop.Step));
        endgame.Submit(P1, []);
        stop = SimulEndgameAi.Advance(endgame, aiButP1)!;
        Assert.Equal((P1, SimulEndgameStep.Pick), (stop.Player, stop.Step));
        int pickedByP0 = endgame.Pool!.Value.Length - endgame.Remaining.Length;
        Assert.Equal(Math.Min(3, endgame.Pool.Value.Length), pickedByP0);
        endgame.Submit(P1, []);
        Assert.Null(SimulEndgameAi.Advance(endgame, aiButP1));
        Assert.Equal(SimulEndgameStep.Done, endgame.Step);
    }

    [Fact]
    public void 全员AI推进到完成且不消费随机()
    {
        // 全员 AI：一路交到完成；结果等于纯函数对同一组 AI 选择的输出；掷骰与征召子流的消费次数不变。
        SimulFlow flow = FourWithPool();
        long dice = flow.DiceConsumed;
        long recruit = flow.Hands.RecruitStreamConsumed;
        SimulEndgameSession endgame = flow.Endgame!;
        Assert.Null(SimulEndgameAi.Advance(endgame, Four.ToHashSet()));
        SimulEndgameReport report = endgame.Report!;

        SimulEndgameInput input = endgame.Input;
        SimulEndgameRelic[] pool = [.. SimulEndgame.Pool(input, new Dictionary<PlayerId, System.Collections.Immutable.ImmutableArray<int>>())];
        int[] first = [.. SimulEndgameAi.Picks(pool, 3)];
        int[] second = [.. SimulEndgameAi.Picks(pool.Where(r => !first.Contains(r.Id)), 2)];
        SimulEndgameReport expected = SimulEndgame.Settle(input, SimulEndgameChoices.Empty
            .WithCarryOut(P0, [.. SimulEndgameAi.CarryOut(input.Seat(P0).Held)])
            .WithCarryOut(P1, [.. SimulEndgameAi.CarryOut(input.Seat(P1).Held)])
            .WithPicks(P0, first).WithPicks(P1, second));
        foreach (PlayerId p in Four)
        {
            Assert.Equal(expected.Of(p).Gains.Ids(), report.Of(p).Gains.Ids());
        }

        Assert.Equal([Banner, Command, Drum], report.Of(P0).Picked.Select(r => r.Kind));   // 奖池 5 件，第一名挑走前 3 件
        Assert.Equal(2, report.Of(P1).Picked.Length);
        Assert.Empty(report.Vanished);
        Assert.Equal((dice, recruit), (flow.DiceConsumed, flow.Hands.RecruitStreamConsumed));
    }

    /// <summary>4 人局 P0 &gt; P1 胜；P1 带入望台（保险）、号令；P2 带入百变、战鼓、军旗，P3 带入望台、号令，都不在安全槽，全部入池（5 件）。</summary>
    private static SimulFlow FourWithPool()
    {
        SimulFlow flow = Started(4, f =>
        {
            f.Debug.Stones(P0, "E5", "G5", "J5");
            f.Debug.Stones(P1, "E8", "G8");
        }, options: Carry(
            (P1, CarryList(Insured(Watch), Plain(Command))),
            (P2, CarryList(Plain(Chameleon), Plain(Drum), Plain(Banner))),
            (P3, CarryList(Plain(Watch), Plain(Command)))));
        flow.EndByNoDeploy();
        Assert.Equal([P0, P1], flow.Result!.Winners);
        return flow;
    }
}
