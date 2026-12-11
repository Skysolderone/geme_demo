using Siege.Core.Board.Maps;
using Siege.Core.Determinism;
using Siege.Core.Simul;
using Siege.Sim.Simul;

namespace Siege.Core.Tests.Simul;

/// <summary>openspec/specs/simultaneous-round —— Requirement: 信物跑局与日志（simul-b J6 Sim 部分）。</summary>
public sealed class 信物跑局与日志Tests
{
    /// <summary>4 人小图 <c>link:1:4</c>、种子 1、全 AI 跑 8 回合（两条测试共用一次跑局）。</summary>
    private static readonly Lazy<(SimulFlow Flow, string Log)> EightRounds = new(() =>
    {
        var lines = new List<string>();
        SimulFlow flow = SimulCommand.Play(MapCatalog.Resolve("link:1:4"), new GameSeed(1), 4, 8, lines.Add);
        return (flow, string.Join("\n", lines));
    });

    [Fact]
    public void 四人小图八回合有信物被取得()
    {
        (SimulFlow flow, _) = EightRounds.Value;
        Assert.Equal(8, flow.Reports.Count);
        Assert.Contains(flow.Reports, r => !r.RelicsLanded.IsEmpty);
        Assert.Contains(flow.Reports.SelectMany(r => r.RelicChanges), c => c.Change == SimulRelicChangeKind.Acquired);
        Assert.False(flow.Board.HasRelics);
    }

    [Fact]
    public void simul日志写信物()
    {
        (_, string log) = EightRounds.Value;
        Assert.Contains("  信物预告 第 4 回合落位 [", log, StringComparison.Ordinal);
        Assert.Contains("  信物落位 [", log, StringComparison.Ordinal);
        Assert.Contains(" 取得 #", log, StringComparison.Ordinal);
        Assert.Contains("  信物配置 ", log, StringComparison.Ordinal);
        Assert.Contains("换装 [", log, StringComparison.Ordinal);
        Assert.Equal(8, log.Split('\n').Count(l => l.StartsWith("  信物摘要 回合 ", StringComparison.Ordinal)));
        Assert.DoesNotContain("棋盘", log, StringComparison.Ordinal);
        Assert.DoesNotContain("棋子", log, StringComparison.Ordinal);
    }
}
