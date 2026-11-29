using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Core.Simul;
using static Siege.Core.Tests.Simul.SimulCarryFixtures;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>Requirement：终局清算（simul-c J1 / J3；v0.1 §12.1–12.3、§12.7；Q11、M5）。算例 G3、G4、G5 取自 design.md。</summary>
public sealed class 终局清算Tests
{
    private const RelicKind Drum = RelicKind.WarDrum;
    private const RelicKind Command = RelicKind.Command;
    private const RelicKind Watch = RelicKind.Watchtower;
    private const RelicKind Chameleon = RelicKind.Chameleon;
    private const RelicKind Banner = RelicKind.Banner;

    [Fact]
    public void 认输者按认输时的安全槽保留()
    {
        // G3：A（P0）在第 5 回合认输，当时安全槽是军旗、号令；之后 A 不再操作。清算时 A 保留军旗、号令，其余（战鼓）入池；A 没有保留这一步可选。
        SimulFlow flow = Started(3, f => f.Debug.Stones(P1, "E5"), round: 5,
            options: Carry((P0, CarryList(Insured(Banner), Insured(Command), Plain(Drum)))));
        int banner = flow.IdOf(P0, Banner);
        int command = flow.IdOf(P0, Command);
        int drum = flow.IdOf(P0, Drum);

        flow.Resign(P0);
        flow.EndByNoDeploy();

        SimulEndgameSession endgame = flow.Endgame!;
        Assert.Equal(SimulEndgameRole.Resigned, endgame.Input.Seat(P0).Role);
        Assert.DoesNotContain(endgame.Pending, p => p.Player == P0);
        Assert.NotNull(endgame.Refusal(P0, [drum]));
        Assert.Throws<SiegeRuleException>(() => endgame.Submit(P0, [drum]));

        SimulEndgameReport report = Finish(endgame);
        Assert.Equal([banner, command], report.Of(P0).Retained.Ids());
        Assert.Equal([drum], report.Of(P0).Pooled.Ids());
        Assert.Contains(drum, report.Pool.Ids());
    }

    [Fact]
    public void 认输后失去的件不保留()
    {
        // G3 补充：认输时安全槽里的件在认输后失地（单位留场可被围杀），清算时已不属于他 → 既不保留也不入他的池。
        SimulEndgameSeat a = Resigned(P0, [10, 11], R(11, Command, P0, slot: 1), R(12, Drum, P0));
        var input = new SimulEndgameInput([Seat(P1, SimulEndgameRole.Winner), a], [P1]);
        SimulEndgameReport report = SimulEndgame.Settle(input, SimulEndgameChoices.Empty.WithCarryOut(P1).WithPicks(P1));
        Assert.Equal([11], report.Of(P0).Retained.Ids());
        Assert.Equal([12], report.Of(P0).Pooled.Ids());
    }

    [Fact]
    public void 正常终局败者选择保留()
    {
        // G4：B 判负，持有 4 件（百变在列表、战鼓在槽 3、号令与望台在安全槽）；选择保留列表里的百变和槽 3 的战鼓 → 另外 2 件入池。
        SimulEndgameInput input = G4Input();
        SimulEndgameReport report = SimulEndgame.Settle(input, SimulEndgameChoices.Empty.WithRetain(P1, 20, 21).WithCarryOut(P0).WithPicks(P0));
        Assert.Equal([20, 21], report.Of(P1).Retained.Ids());
        Assert.Equal([22, 23], report.Of(P1).Pooled.Ids());
        Assert.Equal([22, 23], report.Pool.Ids());
        Assert.Equal([20, 21], report.Of(P1).Gains.Ids());
    }

    [Fact]
    public void 败者不选沿用当前安全槽()
    {
        // G4 后半：B 不选时按当前安全槽（号令、望台）保留，百变与战鼓入池。
        SimulEndgameInput input = G4Input();
        Assert.Equal([22, 23], SimulEndgame.DefaultRetain(input.Seat(P1)));
        SimulEndgameReport report = SimulEndgame.Settle(input, SimulEndgameChoices.Empty.WithCarryOut(P0).WithPicks(P0));
        Assert.Equal([22, 23], report.Of(P1).Retained.Ids());
        Assert.Equal([20, 21], report.Pool.Ids());
    }

    [Fact]
    public void 保留至多两件()
    {
        // §12.3：保留至多 2 件；3 件被拒绝（纯函数、清算阶段都拒绝，状态不变）。
        SimulEndgameInput input = G4Input();
        Assert.NotNull(SimulEndgame.RetainRefusal(input.Seat(P1), [20, 21, 22]));
        Assert.Null(SimulEndgame.RetainRefusal(input.Seat(P1), [20, 21]));
        Assert.Throws<ArgumentException>(() =>
            SimulEndgame.Settle(input, SimulEndgameChoices.Empty.WithRetain(P1, 20, 21, 22).WithCarryOut(P0).WithPicks(P0)));

        // 经真实对局：P1 判负、持有 3 件带入件。
        SimulFlow flow = Started(2, f => f.Debug.Stones(P0, "E5"),
            options: Carry((P1, CarryList(Plain(Drum), Plain(Command), Plain(Watch)))));
        flow.EndByNoDeploy();
        SimulEndgameSession endgame = flow.Endgame!;
        int[] all = [.. flow.LoadoutOf(P1).Held.Select(h => h.Id)];
        Assert.Throws<SiegeRuleException>(() => endgame.Submit(P1, all));
        Assert.Equal(SimulEndgameStep.Retain, endgame.Step);
        Assert.Throws<SiegeRuleException>(() => endgame.Submit(P1, [all[0], all[0]]));
        Assert.Throws<SiegeRuleException>(() => endgame.Submit(P1, [99]));
        endgame.Submit(P1, all[..2]);
        Assert.Equal(SimulEndgameStep.CarryOut, endgame.Step);
    }

    [Fact]
    public void 胜者带出至多五件其余消失()
    {
        // G5：C 获胜，持有 7 件，选 5 件带出；剩下 2 件不入池、不写回。另有败者 A 的 1 件入池（奖池非空，对照）。
        SimulEndgameSeat c = Seat(P2, SimulEndgameRole.Winner,
            R(1, Drum, P2), R(2, Command, P2), R(3, Watch, P2), R(4, Chameleon, P2), R(5, Banner, P2), R(6, Drum, P2), R(7, Command, P2));
        var input = new SimulEndgameInput([c, Seat(P0, SimulEndgameRole.Loser, R(8, Watch, P0))], [P2]);
        Assert.NotNull(SimulEndgame.CarryOutRefusal(c, [1, 2, 3, 4, 5, 6]));

        SimulEndgameReport report = SimulEndgame.Settle(input, SimulEndgameChoices.Empty.WithCarryOut(P2, 1, 2, 3, 4, 5).WithPicks(P2));
        SimulEndgamePlayer winner = report.Of(P2);
        Assert.Equal([1, 2, 3, 4, 5], winner.CarriedOut.Ids());
        Assert.Equal([6, 7], winner.Dropped.Ids());
        Assert.Equal([8], report.Pool.Ids());
        Assert.DoesNotContain(6, report.Pool.Ids());
        Assert.DoesNotContain(7, report.Pool.Ids());
        Assert.Equal([1, 2, 3, 4, 5], report.ProfileSettlementFor(P2).BroughtOut.Select(t => t.Id));
        Assert.Throws<ArgumentException>(() =>
            SimulEndgame.Settle(input, SimulEndgameChoices.Empty.WithCarryOut(P2, 1, 2, 3, 4, 5, 6).WithPicks(P2)));
    }

    /// <summary>G4：P0 胜；P1 判负，持有 百变 #20（列表）、战鼓 #21（槽 3 = 下标 2）、号令 #22（安全槽 1）、望台 #23（安全槽 2）。</summary>
    private static SimulEndgameInput G4Input() => new(
        [
            Seat(P0, SimulEndgameRole.Winner),
            Seat(P1, SimulEndgameRole.Loser, R(20, Chameleon, P1), R(21, Drum, P1, slot: 2), R(22, Command, P1, slot: 0), R(23, Watch, P1, slot: 1)),
        ],
        [P0]);

    /// <summary>剩下的人都按"不调整 / 一件不选"交完，返回报告。</summary>
    internal static SimulEndgameReport Finish(SimulEndgameSession endgame)
    {
        while (endgame.Step != SimulEndgameStep.Done)
        {
            SimulEndgamePending next = endgame.Pending[0];
            endgame.Submit(next.Player, next.Step == SimulEndgameStep.Retain ? null : []);
        }

        return endgame.Report!;
    }
}
