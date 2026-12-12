using System.Collections.Immutable;
using Siege.Core.Board;
using Siege.Core.Match;
using Siege.Core.PieceRelics;
using Siege.Core.Simul;
using Siege.Presentation.Show;
using Siege.Presentation.Text;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>openspec/specs/simultaneous-round —— Requirement: 信物演出与冲突文案（simul-b B3 E10 / E11）。</summary>
/// <remarks>变异记录（B3-S1 实跑）：M19 不替换拾取节拍 → 红 1（取得失去节拍替换拾取节拍）；M20 横幅不写信物加成 → 红 1（冲突横幅列出信物加成）。</remarks>
public sealed class 信物演出与冲突文案Tests
{
    [Fact]
    public void 冲突横幅列出信物加成()
    {
        // F4 局面：P0 装着生效的战鼓，与 P1 争 E5 → 横幅写"3（信物 +1）"，飘字仍只写战力比与胜方。
        SimulFlow flow = Started(2, f =>
        {
            f.Debug.Stones(P0, "D5", "J9");
            f.Debug.Stones(P1, "F5");
        }, round: 5, order: [P0, P1]);
        flow.Equip(P0, flow.Debug.GrantRelic(P0, "J9", RelicKind.WarDrum, 4), 0);
        flow.Submit(P0, "E5");
        flow.Submit(P1, "E5");
        SimulConflict conflict = Assert.Single(flow.ResolveRound().Conflicts);

        Assert.Equal($"E5 冲突：{Labels.Player(P0)} 4（信物 +1） : {Labels.Player(P1)} 3，{Labels.Player(P0)} 胜", Labels.SimulConflictBanner(conflict));
        string callout = Labels.SimulConflictCallout(conflict);
        Assert.StartsWith("4 : 3 ", callout, StringComparison.Ordinal);
        Assert.DoesNotContain("信物", callout, StringComparison.Ordinal);
    }

    [Fact]
    public void 取得失去节拍替换拾取节拍()
    {
        // 第 7 回合：P1 围杀 E5（P0 持有战鼓）并部署到 H8（中立号令）。新玩法的信物节拍按报告写"失去 / 取得"，不出现按盘面之差得出的"拾取"；位置在提子之后。
        SimulFlow flow = Started(2, f =>
        {
            f.Debug.Stones(P0, "E5");
            f.Debug.Stones(P1, "D5", "F5", "E4");
        }, round: 7, order: [P0, P1]);
        int drum = flow.Debug.GrantRelic(P0, "E5", RelicKind.WarDrum, 6);
        int command = flow.Debug.LandRelic("H8", RelicKind.Command);
        MatchPublicView before = flow.PublishFor(P0).View;
        flow.Submit(P1, "E6", "H8");
        flow.SubmitRestEmpty();
        SimulRoundReport report = flow.ResolveRound();
        MatchPublicView after = flow.PublishFor(P0).View;

        ImmutableArray<SettlementBeat> beats = SimulBeats.Generate(before, after, report);
        RelicRevealBeat relics = Assert.Single(beats.OfType<RelicRevealBeat>());
        Assert.Equal(
            [(Coord.Parse("E5"), $"{Labels.Player(P0)} 失去 #{drum} 战鼓"), (Coord.Parse("H8"), $"{Labels.Player(P1)} 取得 #{command} 号令")],
            relics.Relics.Select(r => (r.Coord, r.Name)));
        int at = beats.IndexOf(relics);
        Assert.IsType<CaptureBeat>(beats[at - 1]);

        // 反面：现有节拍生成按两份投影盘面之差确实会出"拾取"（被替换掉的就是它）。
        Assert.Contains(SettlementBeats.Generate(before, after, record: null).OfType<RelicRevealBeat>().SelectMany(b => b.Relics),
            r => r.Name.StartsWith("拾取", StringComparison.Ordinal));
    }

    [Fact]
    public void 没有信物变化时没有信物节拍()
    {
        SimulFlow flow = Started(2, f => f.Debug.Stones(P0, "E5"), round: 5, order: [P0, P1]);
        flow.Debug.GrantRelic(P0, "E5", RelicKind.WarDrum, 4);
        flow.Debug.LandRelic("H8", RelicKind.Command);
        MatchPublicView before = flow.PublishFor(P0).View;
        SimulRoundReport report = flow.Play(P0, "C3");
        MatchPublicView after = flow.PublishFor(P0).View;

        Assert.Empty(report.RelicChanges);
        ImmutableArray<SettlementBeat> beats = SimulBeats.Generate(before, after, report);
        Assert.Empty(beats.OfType<RelicRevealBeat>());
        ImmutableArray<SettlementBeat> plain = SettlementBeats.Generate(before, after, record: null);
        Assert.Equal(plain.Select(b => (b.GetType(), b.DurationMs)), beats.Select(b => (b.GetType(), b.DurationMs)));
    }
}
