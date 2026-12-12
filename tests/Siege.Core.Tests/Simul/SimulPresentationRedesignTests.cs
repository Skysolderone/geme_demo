using System.Collections.Immutable;
using Siege.Core.Batch;
using Siege.Core.Board;
using Siege.Core.Match;
using Siege.Core.Simul;
using Siege.Presentation.Recruit;
using Siege.Presentation.Show;
using Siege.Presentation.Text;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>
/// Stage 3（simul-unit-redesign）：表现层 8 单位品质映射、文案与图鉴、禁用词守门，
/// 以及 Phase 2.5 场域共鸣与改地演出时间线与跳过机制。
/// </summary>
public sealed class SimulPresentationRedesignTests
{
    private static readonly string[] BannedWords = ["棋盘", "棋子", "大回合"];

    [Fact]
    public void 新玩法八单位品质映射按稀有度且不改经典默认值()
    {
        CardQualityResolver simul = CardQualityResolver.ForSimul();
        foreach (SimulUnitType unit in SimulUnitCatalog.Order)
        {
            PieceType carrier = SimulUnitCodec.ToCarrier(unit);
            CardQualityTier expected = SimulUnitCatalog.RarityOf(unit) switch
            {
                SimulUnitRarity.Common => CardQualityTier.Common,
                SimulUnitRarity.Uncommon => CardQualityTier.Uncommon,
                SimulUnitRarity.Rare => CardQualityTier.Rare,
                SimulUnitRarity.Epic => CardQualityTier.Epic,
                _ => CardQualityTier.Common,
            };
            Assert.Equal(expected, simul.Resolve(carrier));
        }

        Assert.Equal(CardQualityTier.Uncommon, simul.Resolve(SimulUnitCodec.ToCarrier(SimulUnitType.Watchtower)));
        Assert.Equal(CardQualityTier.Uncommon, CardQualityResolver.DefaultFor(PieceType.Fortress));
        Assert.Equal(CardQualityTier.Rare, CardQualityResolver.DefaultFor(PieceType.Sentry));
        Assert.Equal(CardQualityTier.Common, CardQualityResolver.DefaultFor(PieceType.Artisan));
        Assert.Equal(CardQualityTier.Epic, CardQualityResolver.DefaultFor(PieceType.Multiplier));
    }

    [Fact]
    public void 图鉴八单位目录与新玩法文案完整且不含禁用词()
    {
        Assert.Equal(8, CodexCatalog.SimulUnits.Length);
        foreach (CodexUnitEntry entry in CodexCatalog.SimulUnits)
        {
            Assert.False(string.IsNullOrWhiteSpace(entry.Name));
            Assert.False(string.IsNullOrWhiteSpace(entry.RoleTag));
            Assert.False(string.IsNullOrWhiteSpace(entry.Effect));
            foreach (string bad in BannedWords)
            {
                Assert.DoesNotContain(bad, entry.Name, StringComparison.Ordinal);
                Assert.DoesNotContain(bad, entry.RoleTag, StringComparison.Ordinal);
                Assert.DoesNotContain(bad, entry.Effect, StringComparison.Ordinal);
            }
        }

        Assert.DoesNotContain("E 换改造目标", SimulTexts.KeysHint, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(SimulTexts.ShowPhaseLabel(SimulPhaseKind.Resonance)));
        foreach (string bad in BannedWords)
        {
            Assert.DoesNotContain(bad, SimulTexts.KeysHint, StringComparison.Ordinal);
            Assert.DoesNotContain(bad, SimulTexts.PickSeatDetail, StringComparison.Ordinal);
            Assert.DoesNotContain(bad, SimulTexts.ShowPhaseLabel(SimulPhaseKind.Resonance), StringComparison.Ordinal);
        }

        var sampleDiff = new SimulBlueprintDiff(
            [new SimulLineEffect(P0, SimulLineKind.ShieldWall, Coord.Parse("C4"), Coord.Parse("F4"), [Coord.Parse("C4"), Coord.Parse("F4")])],
            [],
            [],
            [],
            []);
        string bpSummary = SimulTexts.BlueprintSummary(sampleDiff);
        Assert.Contains("新连线 1", bpSummary, StringComparison.Ordinal);
        Assert.Equal(string.Empty, SimulTexts.BlueprintSummary(SimulBlueprintDiff.Empty));
    }

    [Fact]
    public void 有永久改地回合插入七百毫秒共鸣阶段并可正常推进与跳过()
    {
        PieceType builder = SimulUnitCodec.ToCarrier(SimulUnitType.Builder);
        TerrainData terrain = new(
            ImmutableDictionary<Coord, int>.Empty,
            ImmutableDictionary<Coord, Surface>.Empty
                .Add(Coord.Parse("D4"), Surface.DeepWater)
                .Add(Coord.Parse("E4"), Surface.DeepWater),
            [],
            []);
        SimulFlow flow = Started(2, terrain: terrain, extra: (builder, 4));
        flow.Submit(P0, new Placement(Coord.Parse("C4"), builder), new Placement(Coord.Parse("F4"), builder));
        flow.SubmitRestEmpty();

        MatchPublicView before = flow.PublishFor(P0).View;
        SimulRoundReport report = flow.ResolveRound();
        MatchPublicView after = flow.PublishFor(P0).View;

        Assert.Contains(report.Terraforms, t => t.Applied && t.Recipe == SimulTerraformRecipe.DualBuilderBridge);
        SimulSettlementPlan plan = SimulSettlementPlan.Build(before, report, after);

        Assert.False(plan.IsQuietRound);
        Assert.NotNull(plan.Resonance);
        Assert.Equal(SimulSettlementPlan.ResonanceMs, plan.Resonance!.DurationMs);
        Assert.Equal(plan.ConflictEndMs, plan.Resonance.StartMs);
        Assert.Equal(plan.Resonance.StartMs + plan.Resonance.DurationMs, plan.CaptureStartMs);

        string resSummary = SimulTexts.ResonanceSummary(plan.Resonance.Terraforms, plan.Resonance.FieldAfter);
        Assert.Contains("双筑工架桥", resSummary, StringComparison.Ordinal);
        foreach (string bad in BannedWords)
        {
            Assert.DoesNotContain(bad, resSummary, StringComparison.Ordinal);
        }

        var director = new SimulPresentationDirector();
        director.Start(plan, instant: false);
        ImmutableArray<SimulShowCue> pulseCues = director.Advance(plan.Resonance.StartMs + 100);
        Assert.Contains(SimulShowCue.ResonancePulse, pulseCues);
        Assert.Equal(SimulPhaseKind.Resonance, director.State.Phase);
        Assert.NotNull(director.State.ActiveResonance);
        Assert.InRange(director.State.ResonancePermille, 1, 999);

        ImmutableArray<SimulShowCue> applyCues = director.Advance(SimulSettlementPlan.ResonanceMs / 2);
        Assert.Contains(SimulShowCue.TerraformApply, applyCues);

        director.Skip();
        Assert.True(director.IsFinished);
        Assert.Equal(SimulPhaseKind.None, director.State.Phase);
    }

    [Fact]
    public void 无改地回合不插入共鸣阶段且零额外耗时()
    {
        SimulFlow flow = Started(2);
        flow.Submit(P0, "C3");
        flow.Submit(P1, "K10");

        MatchPublicView before = flow.PublishFor(P0).View;
        SimulRoundReport report = flow.ResolveRound();
        MatchPublicView after = flow.PublishFor(P0).View;

        Assert.DoesNotContain(report.Terraforms, t => t.Applied);
        SimulSettlementPlan plan = SimulSettlementPlan.Build(before, report, after);
        Assert.Null(plan.Resonance);
        Assert.Equal(plan.ConflictEndMs, plan.CaptureStartMs);
    }
}
