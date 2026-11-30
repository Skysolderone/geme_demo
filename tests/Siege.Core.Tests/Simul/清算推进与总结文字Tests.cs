using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Core.Simul;
using Siege.Presentation.Hud;
using Siege.Presentation.Text;
using static Siege.Core.Tests.Simul.SimulCarryFixtures;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>
/// Requirement：清算推进与总结文字（simul-c C3-S1；N3、N4）。表现层的纯函数：本机一项选择的预选、没有可选的件直接代交、清算报告的件数守恒自检、
/// 总结里每人一行 / 奖池一行 / 档案一行。
/// </summary>
public sealed class 清算推进与总结文字Tests
{
    private const RelicKind Drum = RelicKind.WarDrum;
    private const RelicKind Command = RelicKind.Command;
    private const RelicKind Watch = RelicKind.Watchtower;
    private const RelicKind Chameleon = RelicKind.Chameleon;
    private const RelicKind Banner = RelicKind.Banner;

    [Fact]
    public void 预选按AI排序取满额()
    {
        // N3：带出按"稀有优先 → 军旗 > 号令 > 战鼓 > 望台 > 百变 → 编号"取满额；持有不超过额度即全选；挑选同一排序取满额；保留 = 当前安全槽（Core 的缺省）。
        SimulEndgameRelic[] held = [R(1, Drum, P2), R(2, Command, P2), R(3, Watch, P2), R(4, Chameleon, P2), R(5, Banner, P2), R(6, Drum, P2)];
        Assert.Equal([5, 2, 1, 6, 3], SimulEndgamePanel.Preselect(Pending(P2, SimulEndgameStep.CarryOut, 5, held)));
        Assert.Equal([2, 1, 3], SimulEndgamePanel.Preselect(Pending(P2, SimulEndgameStep.CarryOut, 3, held[..3])));
        Assert.Equal([8, 9], SimulEndgamePanel.Preselect(Pending(P3, SimulEndgameStep.Pick, 2, [R(7, Chameleon, P0), R(8, Command, P0), R(9, Watch, P1)])));
        Assert.Equal([3, 1], SimulEndgamePanel.Preselect(Pending(P0, SimulEndgameStep.Retain, 2, held[..4], defaults: [3, 1])));

        // 预选都是 Core 接受的选择。
        SimulEndgameSeat winner = Seat(P2, SimulEndgameRole.Winner, held);
        SimulEndgameSeat loser = Seat(P0, SimulEndgameRole.Loser, held[..4]);
        Assert.Null(SimulEndgame.CarryOutRefusal(winner, SimulEndgamePanel.Preselect(Pending(P2, SimulEndgameStep.CarryOut, 5, held))));
        Assert.Null(SimulEndgame.RetainRefusal(loser, SimulEndgamePanel.Preselect(Pending(P0, SimulEndgameStep.Retain, 2, held[..4], defaults: [3, 1]))));
        Assert.Throws<ArgumentException>(() => SimulEndgamePanel.Preselect(Pending(P0, SimulEndgameStep.Done, 0, [])));
    }

    [Fact]
    public void 没有可选的件直接代交()
    {
        Assert.True(SimulEndgamePanel.AutoSkip(Pending(P0, SimulEndgameStep.Retain, 2, [])));
        Assert.True(SimulEndgamePanel.AutoSkip(Pending(P2, SimulEndgameStep.Pick, 0, [R(1, Drum, P0)])));
        Assert.False(SimulEndgamePanel.AutoSkip(Pending(P2, SimulEndgameStep.CarryOut, 1, [R(1, Drum, P2)])));
    }

    [Fact]
    public void 件数守恒自检()
    {
        SimulEndgameReport report = G6Report();
        Assert.Empty(SimulEndgamePanel.Audit(report));

        // 变异：剩下消失的件丢了一件 / 胜者持有比去向多一件 / 挑选了奖池外的件，都要报出来。
        Assert.NotEmpty(SimulEndgamePanel.Audit(report with { Vanished = [] }));
        SimulEndgamePlayer c = report.Of(P2);
        SimulEndgameReport extraHeld = report with { Players = report.Players.Replace(c, c with { Held = c.Held.Add(R(99, Drum, P2)) }) };
        Assert.Contains(SimulEndgamePanel.Audit(extraHeld), p => p.Contains("不守恒", StringComparison.Ordinal));
        SimulEndgameReport outside = report with { Players = report.Players.Replace(c, c with { Picked = c.Picked.Add(R(98, Drum, P0)) }) };
        Assert.Contains(SimulEndgamePanel.Audit(outside), p => p.Contains("不在奖池里", StringComparison.Ordinal));
    }

    [Fact]
    public void 总结每人一行()
    {
        SimulEndgameReport report = G6Report();
        Assert.Equal("你：胜者第 1 名 · 带出 #31 战鼓、#32 号令 · 挑选 #1 战鼓、#2 号令、#3 望台 · 没带出而消失 #33 望台",
            SimulTexts.EndgameRow(report.Of(P2), P2));
        Assert.Equal($"{Labels.Player(P3)}：胜者第 2 名 · 带出 — · 挑选 #4 百变、#5 军旗 · 没带出而消失 —", SimulTexts.EndgameRow(report.Of(P3), P2));
        Assert.Equal($"{Labels.Player(P0)}：败者 · 保留 — · 入池 #1 战鼓、#2 号令、#3 望台", SimulTexts.EndgameRow(report.Of(P0), P2));

        // 认输者按认输时的安全槽保留；带入件带标记。
        var input = new SimulEndgameInput(
        [
            Seat(P2, SimulEndgameRole.Winner),
            Resigned(P1, [7], R(7, Drum, P1, slot: 0, carried: true, insured: true), R(8, Command, P1, slot: 2, carried: true)),
        ],
        [P2]);
        SimulEndgameReport resigned = SimulEndgame.Settle(input, SimulEndgameChoices.Empty.WithCarryOut(P2).WithPicks(P2));
        Assert.Equal($"{Labels.Player(P1)}：认输 · 按认输时的安全槽保留 #7 战鼓（带入·保） · 入池 #8 号令（带入）", SimulTexts.EndgameRow(resigned.Of(P1), P2));
    }

    [Fact]
    public void 奖池一行()
    {
        Assert.Equal("公共奖池 6 件：#1 战鼓、#2 号令、#3 望台、#4 百变、#5 军旗、#6 战鼓；被挑走 5 件，剩下消失：#6 战鼓", SimulTexts.EndgamePoolLine(G6Report()));
        var input = new SimulEndgameInput([Seat(P2, SimulEndgameRole.Winner), Seat(P0, SimulEndgameRole.Loser)], [P2]);
        Assert.Equal("公共奖池 0 件", SimulTexts.EndgamePoolLine(SimulEndgame.Settle(input, SimulEndgameChoices.Empty.WithCarryOut(P2).WithPicks(P2))));
    }

    [Fact]
    public void 档案行四种情形()
    {
        RelicProfile after = RelicProfile.New.WithStock(Drum, 2).WithStock(Command, 1);
        string written = SimulTexts.EndgameProfileLine(SimulProfileWrite.Written, [R(1, Drum, P0), R(2, Command, P0), R(6, Drum, P1)], after);
        Assert.StartsWith("写入档案：库存 +3（", written, StringComparison.Ordinal);
        Assert.Contains("战鼓 ×2", written, StringComparison.Ordinal);
        Assert.EndsWith($"→ 结算后：{CarryTexts.Stock(after)}", written, StringComparison.Ordinal);
        Assert.Equal($"写入档案：没有入库的信物 → 结算后：{CarryTexts.Stock(after)}", SimulTexts.EndgameProfileLine(SimulProfileWrite.Written, [], after));
        Assert.Equal("本局未开启带入带出，不写档案", SimulTexts.EndgameProfileLine(SimulProfileWrite.CarryOff, [], null));
        Assert.Equal("档案来自更新的版本，本局不写回", SimulTexts.EndgameProfileLine(SimulProfileWrite.ReadOnly, [], null));
        Assert.Equal("档案没有本局的在途记录（可能已按中途退出结算），未写入", SimulTexts.EndgameProfileLine(SimulProfileWrite.NoInFlight, [], null));
    }

    [Fact]
    public void 总结文案不含禁用词()
    {
        SimulEndgameReport report = G6Report();
        string[] texts =
        [
            SimulTexts.EndgameDoneTitle,
            SimulTexts.EndgamePoolLine(report),
            .. report.Players.Select(p => SimulTexts.EndgameRow(p, P0)),
            .. Enum.GetValues<SimulProfileWrite>().Select(w => SimulTexts.EndgameProfileLine(w, [], RelicProfile.New)),
        ];
        Assert.All(texts, t => Assert.False(string.IsNullOrWhiteSpace(t)));
        Assert.All(texts, t => Assert.DoesNotContain("棋盘", t, StringComparison.Ordinal));
        Assert.All(texts, t => Assert.DoesNotContain("棋子", t, StringComparison.Ordinal));
        Assert.All(texts, t => Assert.DoesNotContain("大回合", t, StringComparison.Ordinal));
    }

    private static SimulEndgamePending Pending(PlayerId player, SimulEndgameStep step, int limit, SimulEndgameRelic[] candidates, int[]? defaults = null) =>
        new(player, step, limit, [.. candidates], [.. defaults ?? []]);

    /// <summary>G6 的变体：胜者 C（P2，第 1）带出 31、32（33 没带出而消失），挑选 1–3；D（P3，第 2）挑选 4、5；剩 6 消失。</summary>
    private static SimulEndgameReport G6Report() => SimulEndgame.Settle(
        new SimulEndgameInput(
        [
            Seat(P2, SimulEndgameRole.Winner, R(31, Drum, P2), R(32, Command, P2), R(33, Watch, P2)),
            Seat(P3, SimulEndgameRole.Winner),
            Seat(P0, SimulEndgameRole.Loser, R(1, Drum, P0), R(2, Command, P0), R(3, Watch, P0)),
            Seat(P1, SimulEndgameRole.Loser, R(4, Chameleon, P1), R(5, Banner, P1), R(6, Drum, P1)),
        ],
        [P2, P3]),
        SimulEndgameChoices.Empty
            .WithRetain(P0).WithRetain(P1)
            .WithCarryOut(P2, 31, 32).WithCarryOut(P3)
            .WithPicks(P2, 1, 2, 3).WithPicks(P3, 4, 5));
}
