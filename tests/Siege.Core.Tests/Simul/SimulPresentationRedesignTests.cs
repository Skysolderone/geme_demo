using System.Collections.Immutable;
using Siege.Core.Batch;
using Siege.Core.Board;
using Siege.Core.Match;
using Siege.Core.Recruit;
using Siege.Core.Simul;
using Siege.Presentation.Hand;
using Siege.Presentation.Hud;
using Siege.Presentation.Recruit;
using Siege.Presentation.Show;
using Siege.Presentation.Text;
using Siege.Presentation.Visibility;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>
/// 阶段 3（simul-unit-redesign）：盲盒品质覆盖、新玩法 8 单位与图鉴文案禁用词、
/// Phase 2.5 共鸣/改地节拍、Phase 3 节点崩解以及悬停蓝图差异呈现测试。
/// </summary>
public sealed class SimulPresentationRedesignTests
{
    [Fact]
    public void 新玩法品质覆盖表覆盖八单位且经典默认映射保持不变()
    {
        CardQualityResolver simul = CardQualityResolver.ForSimul();

        Assert.Equal(CardQualityTier.Common, simul.Resolve(SimulUnitCodec.ToCarrier(SimulUnitType.Shieldbearer)));
        Assert.Equal(CardQualityTier.Common, simul.Resolve(SimulUnitCodec.ToCarrier(SimulUnitType.Builder)));
        Assert.Equal(CardQualityTier.Uncommon, simul.Resolve(SimulUnitCodec.ToCarrier(SimulUnitType.Watchtower)));
        Assert.Equal(CardQualityTier.Uncommon, simul.Resolve(SimulUnitCodec.ToCarrier(SimulUnitType.Geomancer)));
        Assert.Equal(CardQualityTier.Rare, simul.Resolve(SimulUnitCodec.ToCarrier(SimulUnitType.Bastion)));
        Assert.Equal(CardQualityTier.Rare, simul.Resolve(SimulUnitCodec.ToCarrier(SimulUnitType.Obelisk)));
        Assert.Equal(CardQualityTier.Epic, simul.Resolve(SimulUnitCodec.ToCarrier(SimulUnitType.MagmaForge)));
        Assert.Equal(CardQualityTier.Epic, simul.Resolve(SimulUnitCodec.ToCarrier(SimulUnitType.Astrolabe)));

        // 经典 10 兵种默认映射不得被污染（例如 Boundary 默认仍为 Common、Line 默认仍为 Uncommon、Sentry 仍为 Rare）
        Assert.Equal(CardQualityTier.Common, CardQualityResolver.DefaultFor(PieceType.Boundary));
        Assert.Equal(CardQualityTier.Uncommon, CardQualityResolver.DefaultFor(PieceType.Line));
        Assert.Equal(CardQualityTier.Rare, CardQualityResolver.DefaultFor(PieceType.Sentry));

        // Blind-box 控制器接入 ForSimul() 后：Epic(MagmaForge=Boundary) 与 Rare(Obelisk=Synergy) 具有各自顿点与高稀翻牌提示
        var panel = new RecruitPanelView(
            P0,
            [
                new RecruitCandidateView(0, SimulUnitCodec.ToCarrier(SimulUnitType.Shieldbearer), IsPicked: false, IsSelectable: true, Reason: null),
                new RecruitCandidateView(1, SimulUnitCodec.ToCarrier(SimulUnitType.MagmaForge), IsPicked: false, IsSelectable: true, Reason: null),
            ],
            FreePickCount: 2,
            PicksMade: 0,
            TypeSlots: 5,
            OccupiedSlots: 2);
        var ctrl = new RecruitRevealController(CardQualityResolver.ForSimul());
        ctrl.BeginRound(1, panel, skipBanner: true);
        Assert.Equal(CardQualityTier.Common, ctrl.Snapshot.Cards[0].Quality);
        Assert.Equal(CardQualityTier.Epic, ctrl.Snapshot.Cards[1].Quality);
        Assert.Equal(RecruitCardClickResult.Flipped, ctrl.ClickCard(1));
        Assert.Contains(RecruitRevealCue.CardFlipHighRarity, ctrl.DrainCues());
        Assert.Equal(RecruitCardFaceState.PreShake, ctrl.Snapshot.Cards[1].Face);
    }

    [Fact]
    public void 新玩法图鉴与手牌及文案不含禁用词且完整覆盖八单位四大联动()
    {
        Assert.Equal(8, CodexCatalog.SimulUnits.Length);
        Assert.Equal(16, CodexCatalog.SimulSynergies.Length);

        var texts = new List<string> { Labels.SimulIntro, SimulTexts.KeysHint, SimulTexts.FieldCollapseCallout };
        foreach (CodexSection section in CodexCatalog.CoreRules)
        {
            texts.Add(section.Title);
            texts.Add(section.Badge);
            texts.Add(section.Summary);
            texts.AddRange(section.Bullets);
        }

        Assert.Contains("8", CodexCatalog.CoreRules[0].Summary, StringComparison.Ordinal);
        foreach (CodexSimulUnitEntry u in CodexCatalog.SimulUnits)
        {
            Assert.False(string.IsNullOrWhiteSpace(u.Name));
            Assert.False(string.IsNullOrWhiteSpace(u.Effect));
            texts.Add(u.Name);
            texts.Add(u.KindTag);
            texts.Add(u.RoleTag);
            texts.Add(u.StatsTag);
            texts.Add(u.Effect);
        }

        foreach (CodexSimulSynergyEntry s in CodexCatalog.SimulSynergies)
        {
            Assert.False(string.IsNullOrWhiteSpace(s.Trigger));
            Assert.False(string.IsNullOrWhiteSpace(s.Effect));
            texts.Add(s.Category);
            texts.Add(s.Name);
            texts.Add(s.Trigger);
            texts.Add(s.Effect);
        }

        foreach (SimulUnitType u in SimulUnitCatalog.Order)
        {
            PieceType carrier = SimulUnitCodec.ToCarrier(u);
            Assert.Equal(SimulUnitCatalog.DisplayName(u), SimulTexts.UnitName(carrier));
            texts.Add(SimulTexts.UnitEffect(carrier));
        }

        foreach (string bad in new[] { "棋盘", "棋子", "大回合", "看盘" })
        {
            Assert.All(texts, t => Assert.DoesNotContain(bad, t, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void 回合结算计划在有改地或新场域时插入Phase25并在跳过时一键同步()
    {
        // 1. 安静回合：Phase 2.5Duration == 0 自动跳过
        SimulFlow quietFlow = Started(2);
        MatchPublicView quietBefore = quietFlow.PublishFor(P0).View;
        quietFlow.SubmitRestEmpty();
        SimulRoundReport quietReport = quietFlow.ResolveRound();
        MatchPublicView quietAfter = quietFlow.PublishFor(P0).View;
        SimulSettlementPlan quietPlan = SimulSettlementPlan.Build(quietBefore, quietReport, quietAfter);
        Assert.True(quietPlan.IsQuietRound);
        Assert.True(quietPlan.Resonance.IsEmpty);
        Assert.Equal(0, quietPlan.Resonance.DurationMs);

        // 2. 双筑工隔水架桥 + 双哨塔交叉火廊：插入 Phase 2.5 (900ms)
        TerrainData terrain = new(
            ImmutableDictionary<Coord, int>.Empty,
            ImmutableDictionary<Coord, Surface>.Empty
                .Add(Coord.Parse("D4"), Surface.DeepWater)
                .Add(Coord.Parse("E4"), Surface.DeepWater),
            [],
            []);
        SimulFlow bridgeFlow = Started(
            2,
            setup: f => f.Debug.Place(P0, PieceType.Line, Coord.Parse("C7")),
            round: 4,
            terrain: terrain,
            extra: [(PieceType.Artisan, 5), (PieceType.Line, 5)]);

        MatchPublicView before = bridgeFlow.PublishFor(P0).View;
        bridgeFlow.Submit(
            P0,
            new Placement(Coord.Parse("C4"), PieceType.Artisan),
            new Placement(Coord.Parse("F4"), PieceType.Artisan),
            new Placement(Coord.Parse("F7"), PieceType.Line));
        bridgeFlow.SubmitRestEmpty();
        SimulRoundReport report = bridgeFlow.ResolveRound();
        MatchPublicView after = bridgeFlow.PublishFor(P0).View;

        SimulSettlementPlan plan = SimulSettlementPlan.Build(before, report, after);
        Assert.False(plan.IsQuietRound);
        Assert.False(plan.Resonance.IsEmpty);
        Assert.Equal(SimulSettlementPlan.ResonanceMs, plan.Resonance.DurationMs);
        Assert.Equal(2, plan.Resonance.AppliedTerraforms.Length);
        Assert.Contains(plan.Resonance.NewLines, l => l.Kind == SimulLineKind.CrossfireCorridor);

        var director = new SimulPresentationDirector();
        director.Start(plan);

        // Phase 2.5 开始瞬间触发改地与共鸣音效，场域切换为 FieldPreCaptureOverlay
        ImmutableArray<SimulShowCue> cues = director.Advance(plan.Resonance.StartMs + 100);
        Assert.Equal(SimulPhaseKind.Resonance, director.State.Phase);
        Assert.NotNull(director.State.ActiveResonance);
        Assert.True(director.State.ResonancePermille > 0);
        Assert.Equal("resonance", director.State.CameraFocusKey);
        Assert.NotEmpty(director.State.CameraFocusCoords);
        Assert.Contains(SimulShowCue.TerraformApply, cues);
        Assert.Contains(SimulShowCue.FieldResonance, cues);
        Assert.Contains(director.State.ActiveFieldOverlay.Lines, l => l.Kind == SimulLineKind.CrossfireCorridor);

        // 一键跳过：立即可用并解冻
        director.Skip();
        Assert.True(director.IsFinished);
        Assert.False(director.State.RankingFrozen);
        Assert.Equal(SimulPhaseKind.None, director.State.Phase);
    }

    [Fact]
    public void 围杀移除支撑节点时在Phase3暴露场域崩解并在结束后切换终算场域()
    {
        // P0 场上两座哨塔 C4 与 F4 激活交叉火廊；F4 三侧已有 P1 单位，P1 本回合补上 F5 提走 F4
        SimulFlow flow = Started(
            2,
            setup: f =>
            {
                f.Debug.Place(P0, PieceType.Line, Coord.Parse("C4"), Coord.Parse("F4"));
                f.Debug.Place(P1, PieceType.Basic, Coord.Parse("E4"), Coord.Parse("G4"), Coord.Parse("F3"));
            },
            round: 4,
            order: [P1, P0]);

        MatchPublicView before = flow.PublishFor(P0).View;
        flow.Submit(P1, new Placement(Coord.Parse("F5"), PieceType.Basic));
        flow.SubmitRestEmpty();
        SimulRoundReport report = flow.ResolveRound();
        MatchPublicView after = flow.PublishFor(P0).View;

        SimulSettlementPlan plan = SimulSettlementPlan.Build(before, report, after);
        Assert.Contains(plan.CollapsedFields.CollapsedLines, l => l.Kind == SimulLineKind.CrossfireCorridor);
        Assert.DoesNotContain(plan.FieldAfterOverlay.Lines, l => l.Kind == SimulLineKind.CrossfireCorridor);

        var director = new SimulPresentationDirector();
        director.Start(plan);
        ImmutableArray<SimulShowCue> cues = director.Advance(plan.CaptureStartMs + 100);
        Assert.Equal(SimulPhaseKind.Capture, director.State.Phase);
        Assert.NotNull(director.State.CollapsingFields);
        Assert.Equal("capture:0", director.State.CameraFocusKey);
        Assert.NotEmpty(director.State.CameraFocusCoords);
        Assert.Contains(SimulShowCue.FieldCollapse, cues);

        director.Advance(plan.CaptureEndMs - director.ElapsedMs + 1);
        Assert.DoesNotContain(director.State.ActiveFieldOverlay.Lines, l => l.Kind == SimulLineKind.CrossfireCorridor);
    }

    [Fact]
    public void 跨兵种组合在Phase25暴露NewCombos且节点被提后在Phase3暴露CollapsedCombos()
    {
        PieceType bastion = SimulUnitCodec.ToCarrier(SimulUnitType.Bastion);
        PieceType tower = SimulUnitCodec.ToCarrier(SimulUnitType.Watchtower);
        SimulFlow flow = Started(
            2,
            setup: f =>
            {
                f.Debug.Place(P0, bastion, Coord.Parse("D4"));
                f.Debug.Place(P1, PieceType.Basic, Coord.Parse("E3"), Coord.Parse("F4"));
            },
            round: 4,
            order: [P1, P0],
            extra: [(tower, 2)]);

        // 第 4 回合 P0 在 E4 落哨塔与 D4 要塞构成烽火要塞，E5 尚空有一口气存活
        MatchPublicView before1 = flow.PublishFor(P0).View;
        flow.Submit(P0, new Placement(Coord.Parse("E4"), tower));
        flow.SubmitRestEmpty();
        SimulRoundReport report1 = flow.ResolveRound();
        MatchPublicView after1 = flow.PublishFor(P0).View;

        SimulSettlementPlan plan1 = SimulSettlementPlan.Build(before1, report1, after1);
        Assert.Contains(plan1.Resonance.NewCombos, c => c.Kind == SimulComboKind.BeaconBastion);
        Assert.Equal(SimulSettlementPlan.ResonanceMs, plan1.Resonance.DurationMs);

        // 第 5 回合 P1 在 E5 落子围杀 E4 哨塔，烽火要塞在 Phase 3 崩解
        MatchPublicView before2 = flow.PublishFor(P0).View;
        flow.Submit(P1, new Placement(Coord.Parse("E5"), PieceType.Basic));
        flow.SubmitRestEmpty();
        SimulRoundReport report2 = flow.ResolveRound();
        MatchPublicView after2 = flow.PublishFor(P0).View;

        SimulSettlementPlan plan2 = SimulSettlementPlan.Build(before2, report2, after2);
        Assert.False(plan2.CollapsedFields.IsEmpty);
        Assert.Contains(plan2.CollapsedFields.CollapsedCombos, c => c.Kind == SimulComboKind.BeaconBastion);
        Assert.DoesNotContain(plan2.FieldAfterOverlay.Combos, c => c.Kind == SimulComboKind.BeaconBastion);

        var director = new SimulPresentationDirector();
        director.Start(plan2);
        ImmutableArray<SimulShowCue> cues = director.Advance(plan2.CaptureStartMs + 100);
        Assert.Equal(SimulPhaseKind.Capture, director.State.Phase);
        Assert.NotNull(director.State.CollapsingFields);
        Assert.Contains(SimulShowCue.FieldCollapse, cues);

        director.Advance(plan2.CaptureEndMs - director.ElapsedMs + 1);
        Assert.DoesNotContain(director.State.ActiveFieldOverlay.Combos, c => c.Kind == SimulComboKind.BeaconBastion);
    }

    [Fact]
    public void 悬停蓝图预览纯投影返回新增多子效果与格式化文案且无副作用()
    {
        SimulFlow flow = Started(
            2,
            setup: f => f.Debug.Place(P0, PieceType.Line, Coord.Parse("C4")),
            round: 4,
            extra: [(PieceType.Line, 3)]);

        string beforeSerialized = flow.Board.Serialize();
        SimulBlueprintDiff diff = flow.PrepFor(P0).PreviewBlueprint(new Placement(Coord.Parse("F4"), PieceType.Line));
        Assert.Contains(diff.NewLines, l => l.Kind == SimulLineKind.CrossfireCorridor && l.Start == Coord.Parse("C4") && l.End == Coord.Parse("F4"));

        ImmutableArray<string> lines = SimulTexts.BlueprintSummaryLines(diff);
        Assert.Contains(lines, s => s.Contains("交叉火廊", StringComparison.Ordinal) && s.Contains("C4–F4", StringComparison.Ordinal));
        Assert.Equal(beforeSerialized, flow.Board.Serialize());
    }

    [Fact]
    public void 结算演出提示文案含操作说明且不含禁用词()
    {
        string[] texts =
        [
            SimulTexts.ShowControlsHint,
            SimulTexts.ShowTurnSubtitle,
            SimulTexts.ShowTurnTitle(3),
            SimulTexts.ShowRelicGained(P0),
            SimulTexts.ShowRelicLost(P1),
            SimulTexts.ShowRoundHeader(3, SimulPhaseKind.Placement),
            SimulTexts.ShowRoundHeader(3, SimulPhaseKind.Conflict),
        ];

        Assert.All(texts, t => Assert.False(string.IsNullOrWhiteSpace(t)));
        Assert.Contains("全局预览", SimulTexts.ShowControlsHint, StringComparison.Ordinal);
        Assert.Contains("全局预览", SimulTexts.ShowTurnSubtitle, StringComparison.Ordinal);
        foreach (string bad in new[] { "棋盘", "棋子", "大回合", "看盘" })
        {
            Assert.All(texts, t => Assert.DoesNotContain(bad, t, StringComparison.Ordinal));
        }
    }
}
