using Siege.Core.Board.Maps;
using Siege.Core.Determinism;
using Siege.Core.Simul;
using Siege.Core.Tests.SimulationHarness;
using Siege.Sim.Simul;

namespace Siege.Core.Tests.Simul;

/// <summary>Requirement：清算跑局与日志（simul-c J5 Sim 部分；M8）。</summary>
[Collection(ConsoleRedirect.Collection)]   // 参数错误一条经 Program.Execute 重定向 Console
public sealed class 清算跑局与日志Tests
{
    /// <summary>4 人小图 <c>link:5:4</c>、种子 5、全员带入 3 件、跑 8 回合后强制终局（几条测试共用一次跑局）。</summary>
    private static readonly Lazy<(SimulFlow Flow, string Log)> Finished = new(() =>
    {
        var lines = new List<string>();
        SimulFlow flow = SimulCommand.Play(MapCatalog.Resolve("link:5:4"), new GameSeed(5), 4, 8, carry: 3, finish: true, lines.Add);
        return (flow, string.Join("\n", lines));
    });

    [Fact]
    public void 四人小图八回合强制终局后件数守恒()
    {
        // 冒烟：--finish 复用回合上限终局（原因为回合上限、第 8 回合），全员按 AI 规则走完清算；
        // 每人 持有 = 保留 + 入池（败者）/ 带出 + 未带出消失（胜者）；挑选件只从奖池出；奖池 = 挑选 + 剩余消失。
        (SimulFlow flow, _) = Finished.Value;
        SimulResult result = flow.Result!;
        Assert.Equal((SimulEndReason.RoundCap, 8), (result.Reason, result.Round));
        SimulEndgameSession endgame = flow.Endgame!;
        Assert.Equal(SimulEndgameStep.Done, endgame.Step);
        SimulEndgameReport report = endgame.Report!;

        foreach (SimulEndgamePlayer p in report.Players)
        {
            IEnumerable<int> parts = p.Role == SimulEndgameRole.Winner ? p.CarriedOut.Concat(p.Dropped).Ids() : p.Retained.Concat(p.Pooled).Ids();
            Assert.Equal(p.Held.Ids().Order(), parts.Order());
            Assert.True(p.Held.Length >= 3, $"{p.Player} 带入 3 件、带入件不会失地");   // 样本下界：每人至少有自己的带入件
        }

        int[] pool = [.. report.Pool.Ids()];
        int[] picked = [.. report.Players.SelectMany(p => p.Picked).Ids()];
        Assert.Equal(report.Players.SelectMany(p => p.Pooled).Ids().Order(), pool.Order());
        Assert.All(picked, id => Assert.Contains(id, pool));
        Assert.Equal(pool.Order(), picked.Concat(report.Vanished.Ids()).Order());
        Assert.NotEmpty(pool);     // 样本下界：奖池非空、确实有挑选
        Assert.NotEmpty(picked);
    }

    [Fact]
    public void simul日志写清算()
    {
        (SimulFlow flow, string log) = Finished.Value;
        Assert.Equal(4, log.Split('\n').Count(l => l.StartsWith("带入 P", StringComparison.Ordinal)));
        Assert.Contains("终局：原因 RoundCap，第 8 回合", log, StringComparison.Ordinal);
        Assert.Contains("清算 奖池 [", log, StringComparison.Ordinal);
        foreach (SimulEndgamePlayer p in flow.Endgame!.Report!.Players)
        {
            Assert.Contains(p.Role == SimulEndgameRole.Winner
                ? $"  {p.Player} 胜者第 {p.WinnerRank} 名 持有 ["
                : $"  {p.Player} 败者 持有 [", log, StringComparison.Ordinal);
        }

        Assert.Contains(" 保留 [", log, StringComparison.Ordinal);
        Assert.Contains(" 入池 [", log, StringComparison.Ordinal);
        Assert.Contains(" 带出 [", log, StringComparison.Ordinal);
        Assert.Contains(" 挑选 [", log, StringComparison.Ordinal);
        Assert.Contains("清算摘要：持有 ", log, StringComparison.Ordinal);
        Assert.DoesNotContain("棋盘", log, StringComparison.Ordinal);
        Assert.DoesNotContain("棋子", log, StringComparison.Ordinal);
    }

    [Fact]
    public void 带入与强制终局参数错误报错退出()
    {
        Assert.Equal(1, LinkSimFixtures.RunMain(null, null, "simul", "--players", "2", "--map", "link:1:2", "--rounds", "2", "--carry", "6").Code);
        Assert.Equal(1, LinkSimFixtures.RunMain(null, null, "simul", "--players", "2", "--map", "link:1:2", "--rounds", "2", "--carry", "-1").Code);
        Assert.Equal(1, LinkSimFixtures.RunMain(null, null, "simul", "--players", "2", "--map", "link:1:2", "--finish").Code);
    }
}
