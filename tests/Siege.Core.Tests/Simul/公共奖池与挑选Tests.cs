using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Core.Simul;
using static Siege.Core.Tests.Simul.SimulCarryFixtures;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>Requirement：公共奖池与挑选（simul-c J3 第 3、5 步；v0.1 §12.4–12.6；Q07、Q13、M4、M5）。算例 G6、G7、G8 取自 design.md。</summary>
public sealed class 公共奖池与挑选Tests
{
    private const RelicKind Drum = RelicKind.WarDrum;
    private const RelicKind Command = RelicKind.Command;
    private const RelicKind Watch = RelicKind.Watchtower;
    private const RelicKind Chameleon = RelicKind.Chameleon;
    private const RelicKind Banner = RelicKind.Banner;

    [Fact]
    public void 第一名选完再轮第二名()
    {
        // G6：4 人局，胜者 C（P2，第 1）、D（P3，第 2）；奖池 6 件（A、B 各 3 件，都不保留）。
        // C 的意愿 [1, 2, 3]，D 的意愿 [3, 4, 5]：C 先拿满 3 件，再到 D——3 已被拿走跳过，D 拿 4、5；剩 1 件（6）消失。
        // C 的带出 5 件与挑选 3 件分别计数，合计写回 8 件（§12.6）。
        SimulEndgameReport report = SimulEndgame.Settle(G6Input(), SimulEndgameChoices.Empty
            .WithRetain(P0).WithRetain(P1)
            .WithCarryOut(P2, 31, 32, 33, 34, 35).WithCarryOut(P3)
            .WithPicks(P2, 1, 2, 3).WithPicks(P3, 3, 4, 5));

        Assert.Equal([1, 2, 3, 4, 5, 6], report.Pool.Ids());
        Assert.Equal([1, 2, 3], report.Of(P2).Picked.Ids());
        Assert.Equal([4, 5], report.Of(P3).Picked.Ids());
        Assert.Equal([6], report.Vanished.Ids());
        Assert.Equal((1, 2), (report.Of(P2).WinnerRank, report.Of(P3).WinnerRank));
        Assert.Equal(5, report.Of(P2).CarriedOut.Length);
        Assert.Equal(8, report.Of(P2).Gains.Length);
        Assert.Equal(8, report.ProfileSettlementFor(P2).BroughtOut.Length);
    }

    [Fact]
    public void 挑选额度第一名三件第二名两件()
    {
        // Q07：基础额度 3 / 2；意愿多于额度只取到额度为止。
        Assert.Equal((3, 2), (SimulEndgame.PickQuota(0), SimulEndgame.PickQuota(1)));
        SimulEndgameReport report = SimulEndgame.Settle(G6Input(), SimulEndgameChoices.Empty
            .WithCarryOut(P2).WithCarryOut(P3)
            .WithPicks(P2, 6, 5, 4, 3, 2, 1).WithPicks(P3, 1, 2, 3, 4, 5, 6));
        Assert.Equal([6, 5, 4], report.Of(P2).Picked.Ids());
        Assert.Equal([1, 2], report.Of(P3).Picked.Ids());
        Assert.Equal([3], report.Vanished.Ids());
    }

    [Fact]
    public void 奖池不足时选到空为止()
    {
        // G7：奖池只有 2 件，第一名选 2 件；第二名交了意愿也只得 0 件；没有剩余。
        var input = new SimulEndgameInput(
        [
            Seat(P2, SimulEndgameRole.Winner),
            Seat(P3, SimulEndgameRole.Winner),
            Seat(P0, SimulEndgameRole.Loser, R(1, Drum, P0), R(2, Command, P0)),
            Seat(P1, SimulEndgameRole.Loser),
        ], [P2, P3]);
        SimulEndgameReport report = SimulEndgame.Settle(input, SimulEndgameChoices.Empty
            .WithRetain(P0).WithCarryOut(P2).WithCarryOut(P3).WithPicks(P2, 1, 2).WithPicks(P3, 1, 2));
        Assert.Equal([1, 2], report.Of(P2).Picked.Ids());
        Assert.Empty(report.Of(P3).Picked);
        Assert.Empty(report.Vanished);
    }

    [Fact]
    public void 只有一名胜者时第二名不挑选()
    {
        // G8：3 人局只有 1 名胜者；第二名不是胜者，不参与挑选（§12.5）——交挑选被拒，奖池里第一名没选的全部消失。
        SimulFlow flow = Started(3, f =>
        {
            f.Debug.Stones(P0, "E5", "G5");
            f.Debug.Stones(P1, "E7");
        }, options: Carry(
            (P1, CarryList(Plain(Drum), Plain(Command))),
            (P2, CarryList(Plain(Watch), Plain(Chameleon)))));
        flow.EndByNoDeploy();
        Assert.Equal([P0], flow.Result!.Winners);
        Assert.Equal(P1, flow.Result.Placing[1]);
        SimulEndgameSession endgame = flow.Endgame!;
        Assert.Equal(SimulEndgameRole.Loser, endgame.Input.Seat(P1).Role);

        endgame.Submit(P1, []);
        endgame.Submit(P2, []);
        endgame.Submit(P0, []);
        Assert.Equal(SimulEndgameStep.Pick, endgame.Step);
        SimulEndgamePending pick = Assert.Single(endgame.Pending);
        Assert.Equal((P0, 3), (pick.Player, pick.Limit));
        int first = endgame.Remaining[0].Id;
        Assert.NotNull(endgame.Refusal(P1, [first]));
        Assert.Throws<SiegeRuleException>(() => endgame.Submit(P1, [first]));

        endgame.Submit(P0, [first]);
        SimulEndgameReport report = endgame.Report!;
        Assert.Equal(4, report.Pool.Length);
        Assert.Equal([first], report.Of(P0).Picked.Ids());
        Assert.Equal(3, report.Vanished.Length);
        Assert.Throws<ArgumentException>(() => SimulEndgame.Settle(endgame.Input, SimulEndgameChoices.Empty
            .WithCarryOut(P0).WithPicks(P0).WithPicks(P1, first)));
    }

    [Fact]
    public void 第二名只能从剩下的奖池里挑()
    {
        // Q13：清算阶段第一名挑完才轮到第二名；第二名的候选不含第一名已挑的件，额度 = min(2, 剩余件数)。
        SimulFlow flow = Started(4, f =>
        {
            f.Debug.Stones(P0, "E5", "G5", "J5");
            f.Debug.Stones(P1, "E8", "G8");
        }, options: Carry(
            (P2, CarryList(Plain(Drum), Plain(Command))),
            (P3, CarryList(Plain(Watch)))));
        flow.EndByNoDeploy();
        Assert.Equal([P0, P1], flow.Result!.Winners);
        SimulEndgameSession endgame = flow.Endgame!;
        endgame.Submit(P2, []);
        endgame.Submit(P3, []);
        endgame.Submit(P1, []);
        endgame.Submit(P0, []);

        Assert.Equal((P0, 3), (endgame.Pending[0].Player, endgame.Pending[0].Limit));
        Assert.Throws<SiegeRuleException>(() => endgame.Submit(P1, []));   // 还没轮到第二名
        int[] pool = [.. endgame.Pool!.Value.Ids()];
        Assert.Equal(3, pool.Length);
        endgame.Submit(P0, pool[..2]);

        SimulEndgamePending second = Assert.Single(endgame.Pending);
        Assert.Equal((P1, 1), (second.Player, second.Limit));
        Assert.Equal([pool[2]], second.Candidates.Ids());
        Assert.Throws<SiegeRuleException>(() => endgame.Submit(P1, [pool[0]]));
        endgame.Submit(P1, [pool[2]]);
        Assert.Empty(endgame.Report!.Vanished);
    }

    [Fact]
    public void 没有胜者时奖池全部消失()
    {
        // J3 边界：胜者名单为空（例如只剩认输者）时不抛异常，奖池全部消失。
        var input = new SimulEndgameInput([Resigned(P0, [], R(1, Drum, P0)), Seat(P1, SimulEndgameRole.Loser, R(2, Banner, P1))], []);
        SimulEndgameReport report = SimulEndgame.Settle(input, SimulEndgameChoices.Empty);
        Assert.Equal([1, 2], report.Pool.Ids());
        Assert.Equal([1, 2], report.Vanished.Ids());
    }

    /// <summary>G6：胜者 P2（第 1）持有 #31–#35，P3（第 2）不持有；败者 P0 持有 #1–#3、P1 持有 #4–#6，都不在安全槽（不调整也全部入池）。</summary>
    private static SimulEndgameInput G6Input() => new(
        [
            Seat(P2, SimulEndgameRole.Winner, R(31, Drum, P2), R(32, Command, P2), R(33, Watch, P2), R(34, Chameleon, P2), R(35, Banner, P2)),
            Seat(P3, SimulEndgameRole.Winner),
            Seat(P0, SimulEndgameRole.Loser, R(1, Drum, P0), R(2, Command, P0), R(3, Watch, P0)),
            Seat(P1, SimulEndgameRole.Loser, R(4, Chameleon, P1), R(5, Banner, P1), R(6, Drum, P1)),
        ],
        [P2, P3]);
}
