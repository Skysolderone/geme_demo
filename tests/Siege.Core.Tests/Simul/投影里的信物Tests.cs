using System.Text.RegularExpressions;
using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Core.Scoring;
using Siege.Core.Simul;
using Siege.Presentation.Text;
using Siege.Presentation.Visibility;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>openspec/specs/simultaneous-round —— Requirement: 投影里的信物（simul-b B3 E1–E4）。</summary>
/// <remarks>变异记录（B3-S1 实跑，只跑 Simul 测试）：M17 投影势力按挂了信物的副本重算 → 红 1（投影势力与结算口径相同）；M21 投影不挂信物 → 红 5（本类 4 条 + 取得失去节拍替换拾取节拍）。</remarks>
public sealed class 投影里的信物Tests
{
    private static ViewerWorld Build(SimulViewerPayload p) => ViewerWorld.Build(p.Viewer, p.View, p.Supplement, p.OwnHand, p.OwnPreview);

    /// <summary>2 人局自然跑到第 3 回合（有预告）；P0 在 E5 持有战鼓并装上、M5 有一件中立号令。</summary>
    private static SimulFlow RelicScene(out int held, out int neutral)
    {
        SimulFlow flow = Started(2, f => f.Debug.Stones(P0, "E5"));
        flow.Play(P0, "C3");
        flow.Play(P1, "K10");
        held = flow.Debug.GrantRelic(P0, "E5", RelicKind.WarDrum, 1);
        neutral = flow.Debug.LandRelic("M5", RelicKind.Command);
        flow.Equip(P0, held, 0);
        return flow;
    }

    [Fact]
    public void 投影盘面挂信物层并给出预告()
    {
        SimulFlow flow = RelicScene(out int held, out int neutral);
        SimulViewerPayload payload = flow.PublishFor(P0);

        Assert.Equal(new RelicToken(held, RelicKind.WarDrum, null, false), payload.View.Board.RelicAt(Coord.Parse("E5")));
        Assert.Equal(new RelicToken(neutral, RelicKind.Command, null, false), payload.View.Board.RelicAt(Coord.Parse("M5")));
        Assert.Equal(payload.View.BoardSerialized, payload.Supplement.BoardSerialized);
        Assert.Equal(flow.Relics().Forecast, payload.View.RelicForecast);
        Assert.NotNull(payload.View.RelicForecast);

        DefaultBoardView board = Build(payload).Board();
        Assert.Equal(RelicMarker.Held, board.Cells.Single(c => c.Coord == Coord.Parse("E5")).Relic);
        Assert.Equal(RelicMarker.OnMap, board.Cells.Single(c => c.Coord == Coord.Parse("M5")).Relic);
        Assert.Equal(payload.View.RelicForecast!.Slots.Length, board.Cells.Count(c => c.Relic == RelicMarker.Forecast));
        Assert.Equal(4, board.RelicForecastRound);
    }

    [Fact]
    public void 信物层不改布局指纹()
    {
        // 默认盘面视图的布局指纹只看画布、格的地形 / 高度 / 地表 / 桥、栅栏与占位，不含信物标记：挂上信物不触发整盘重搭。
        SimulFlow plain = Started(2, f => f.Debug.Stones(P0, "E5"));
        SimulFlow relics = Started(2, f => f.Debug.Stones(P0, "E5"));
        relics.Debug.GrantRelic(P0, "E5", RelicKind.WarDrum, 0);
        relics.Debug.LandRelic("M5", RelicKind.Command);

        DefaultBoardView a = Build(plain.PublishFor(P0)).Board();
        DefaultBoardView b = Build(relics.PublishFor(P0)).Board();
        Assert.NotEqual(a.Cells.Count(c => c.Relic != RelicMarker.None), b.Cells.Count(c => c.Relic != RelicMarker.None));
        Assert.Equal(a.LayoutKey(), b.LayoutKey());
    }

    [Fact]
    public void 投影势力与结算口径相同()
    {
        // 投影盘面副本挂着战鼓：现有势力算法若按这份副本重算，会把它当成挂在单位上的信物加军势。投影的势力必须逐人等于 flow.Power。
        SimulFlow flow = RelicScene(out _, out _);
        SimulViewerPayload payload = flow.PublishFor(P0);

        Assert.All(flow.Players, p => Assert.Equal(flow.Power!.Of(p).Total, payload.View.Power!.Players.Single(x => x.Player == p).Total));
        PowerSnapshot recomputed = PowerCalculator.Compute(payload.View.Board, flow.Roster, flow.Options.ScoringVersion);
        Assert.NotEqual(flow.Power!.Of(P0).Base.Total, recomputed.Players.Single(x => x.Player == P0).Total);   // 反面：副本确实会让重算偏离
        Assert.False(flow.Board.HasRelics);
        Assert.False(flow.PublicView().Board.HasRelics);
        Assert.False(flow.RoundStartBoard.HasRelics);
    }

    [Fact]
    public void AI读的仍是不带信物的公开视图()
    {
        // AI 的入口只收 SimulPublicView（盘面不挂信物）；全仓库调用 AI 的地方都传 flow.PublicView()，不传投影。
        SimulFlow flow = RelicScene(out _, out _);
        Assert.True(flow.PublishFor(P0).View.Board.HasRelics);
        Assert.False(flow.PublicView().Board.HasRelics);

        string root = TestPaths.RepoRoot();
        string[] files = [.. new[] { Path.Combine("src", "godot", "scripts"), Path.Combine("src", "Siege.Sim"), Path.Combine("src", "Siege.Presentation") }
            .SelectMany(d => Directory.GetFiles(Path.Combine(root, d), "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))];
        int calls = 0;
        foreach (string file in files)
        {
            string text = File.ReadAllText(file);
            int all = Regex.Matches(text, @"SimulGreedyAi\.Play\(").Count;
            int viaPublicView = Regex.Matches(text, @"SimulGreedyAi\.Play\(_?flow\.PublicView\(\)").Count;
            Assert.True(all == viaPublicView, $"{Path.GetFileName(file)}：AI 必须读 flow.PublicView()");
            calls += all;
        }

        Assert.True(calls >= 4, $"只找到 {calls} 处 AI 调用，口径可疑");
    }

    [Fact]
    public void 预告标签按回合写()
    {
        Assert.Equal("战鼓·第4回合", SimulTexts.RelicForecastTag(RelicKind.WarDrum, 4));
        Assert.Equal("预告：第 6 回合开始时刷新 军旗", SimulTexts.RelicForecastRow(RelicKind.Banner, 6));
    }

    [Fact]
    public void 信物层面板行写单位与中立()
    {
        SimulFlow flow = RelicScene(out int held, out int neutral);
        SimulRelicsView view = flow.Relics();
        Assert.Equal($"#{held} 战鼓，在 {Labels.Player(P0)} 的单位上", SimulTexts.RelicLayerRow(view.OnMap.Single(r => r.Id == held)));
        Assert.Equal($"#{neutral} 号令，中立", SimulTexts.RelicLayerRow(view.OnMap.Single(r => r.Id == neutral)));
        Assert.All(view.OnMap.Select(SimulTexts.RelicLayerRow), t => Assert.DoesNotContain("棋子", t, StringComparison.Ordinal));
    }
}
