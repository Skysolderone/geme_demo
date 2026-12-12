using System.Collections.Immutable;
using Siege.Core.Batch;
using Siege.Core.Board;
using Siege.Core.Board.Maps;
using Siege.Core.Determinism;
using Siege.Core.Recruit;
using Siege.Core.Simul;
using Siege.Sim.Simul;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>
/// Stage 2（simul-unit-redesign）：新玩法贪心 AI 适配与 Sim 跑局日志输出验证。
/// </summary>
public sealed class SimulAiRedesignTests
{
    private static readonly PieceType Shield = SimulUnitCodec.ToCarrier(SimulUnitType.Shieldbearer);
    private static readonly PieceType Builder = SimulUnitCodec.ToCarrier(SimulUnitType.Builder);
    private static readonly PieceType Tower = SimulUnitCodec.ToCarrier(SimulUnitType.Watchtower);

    [Fact]
    public void 征召按品质与基础战力从高到低选取()
    {
        // 多找几个种子直到出现含多种不同品质可选卡的征召面板，验证 AI 严格先选品质/基础战力更高者
        for (uint s = 1; s <= 10; s++)
        {
            SimulFlow probe = SimulFlow.Create(MapCatalog.Resolve("link:1:2"), new GameSeed(s), PlayersOf(2));
            probe.PlantPrototype();
            RecruitPanelView panel = probe.PrepFor(P0).EnterRecruit();
            RecruitCandidateView[] ordered =
            [
                .. panel.Candidates
                    .Where(c => c.IsSelectable)
                    .OrderByDescending(c => (int)SimulUnitCatalog.RarityOf(SimulUnitCodec.FromCarrier(c.Type)))
                    .ThenByDescending(c => SimulUnitCatalog.BaseConflictPower(c.Type))
                    .ThenByDescending(c => SimulUnitCatalog.BaseScorePower(c.Type))
                    .ThenBy(c => c.Index),
            ];
            if (ordered.Length >= 2 && ordered[0].Type != ordered[^1].Type)
            {
                SimulFlow actual = SimulFlow.Create(MapCatalog.Resolve("link:1:2"), new GameSeed(s), PlayersOf(2));
                actual.PlantPrototype();
                SimulAiDecision decision = SimulGreedyAi.Play(actual.PublicView(), actual.PrepFor(P0));
                Assert.NotEmpty(decision.Recruited);
                Assert.Equal(ordered[0].Type, decision.Recruited[0]);
                return;
            }
        }

        Assert.Fail("前 10 个种子未出现多品质候选面板。");
    }

    [Fact]
    public void AI确定性与信息边界成立()
    {
        SimulFlow a = SimulFlow.Create(MapCatalog.Resolve("link:1:2"), new GameSeed(7), PlayersOf(2));
        SimulFlow b = SimulFlow.Create(MapCatalog.Resolve("link:1:2"), new GameSeed(7), PlayersOf(2));
        a.PlantPrototype();
        b.PlantPrototype();

        // 在 b 里提前放入 P1 的未提交暂放，不应影响 P0 决策
        Coord p1Cell = b.PrepFor(P1).DeployableCells()[0];
        b.PrepFor(P1).Stage(p1Cell, Shield);

        SimulAiDecision da = SimulGreedyAi.Play(a.PublicView(), a.PrepFor(P0));
        SimulAiDecision db = SimulGreedyAi.Play(b.PublicView(), b.PrepFor(P0));

        Assert.Equal(da.Recruited, db.Recruited);
        Assert.Equal(da.Placements, db.Placements);
        Assert.Equal(da.ExpectedGain, db.ExpectedGain);
    }

    [Fact]
    public void AI主动凑成双哨塔交叉火廊()
    {
        SimulFlow flow = Started(2, f =>
        {
            f.Debug.Place(P0, Tower, Coord.Parse("D4"));
            f.Debug.SeedHand(P0, [(Shield, 3), (Tower, 1)]);
        }, round: 4, order: [P0, P1]);

        SimulAiDecision decision = SimulGreedyAi.Play(flow.PublicView(), flow.PrepFor(P0));

        Assert.Contains(decision.Placements, p => p.Type == Tower);
        flow.SubmitRestEmpty();
        SimulRoundReport report = flow.ResolveRound();
        Assert.Contains(report.FieldAfter!.Lines, l => l.Owner == P0 && l.Kind == SimulLineKind.CrossfireCorridor);
    }

    [Fact]
    public void AI主动完成双筑工永久架桥()
    {
        TerrainData deep = new(
            ImmutableDictionary<Coord, int>.Empty,
            new[] { ("D4", Surface.DeepWater), ("E4", Surface.DeepWater) }.ToImmutableDictionary(x => Coord.Parse(x.Item1), x => x.Item2),
            [],
            []);

        SimulFlow flow = Started(2, f =>
        {
            f.Debug.Place(P0, Builder, Coord.Parse("C4"));
            f.Debug.SeedHand(P0, [(Shield, 3), (Builder, 1)]);
        }, round: 4, order: [P0, P1], terrain: deep);

        SimulAiDecision decision = SimulGreedyAi.Play(flow.PublicView(), flow.PrepFor(P0));

        Assert.Contains(decision.Placements, p => p.Coord == Coord.Parse("F4") && p.Type == Builder);
        flow.SubmitRestEmpty();
        SimulRoundReport report = flow.ResolveRound();
        Assert.Equal(2, report.Terraforms.Count(t => t.Applied && t.Recipe == SimulTerraformRecipe.DualBuilderBridge));
        Assert.True(flow.Map.HasBridge(Coord.Parse("D4")));
        Assert.True(flow.Map.HasBridge(Coord.Parse("E4")));
    }

    [Fact]
    public void Sim日志输出八单位中文名与场域改地摘要且不含禁用词()
    {
        var lines = new List<string>();
        SimulFlow flow = SimulCommand.Play(MapCatalog.Resolve("link:1:2"), new GameSeed(1), 2, 4, lines.Add);
        string log = string.Join("\n", lines);

        Assert.Equal(4, lines.Count(l => l.StartsWith("  场域摘要 回合 ", StringComparison.Ordinal)));
        Assert.True(log.Contains("盾卫@", StringComparison.Ordinal) || log.Contains("筑工@", StringComparison.Ordinal));
        Assert.DoesNotContain("棋盘", log, StringComparison.Ordinal);
        Assert.DoesNotContain("棋子", log, StringComparison.Ordinal);
    }
}
