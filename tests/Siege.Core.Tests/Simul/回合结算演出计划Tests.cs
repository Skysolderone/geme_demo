using System.Collections.Immutable;
using Siege.Core.Batch;
using Siege.Core.Board;
using Siege.Core.Determinism;
using Siege.Core.Match;
using Siege.Core.PieceRelics;
using Siege.Core.Simul;
using Siege.Presentation.Show;
using static Siege.Core.Tests.Simul.SimulCarryFixtures;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>
/// Stage 3（2026-11-21-clash-turn-settlement-presentation-design.md）：
/// 两段六阶段回合结算演出编译器与播放控制器全部核心场景。
/// </summary>
public sealed class 回合结算演出计划Tests
{
    private static SimulSettlementPlan ResolveAndBuild(SimulFlow flow)
    {
        MatchPublicView before = flow.PublishFor(P0).View;
        SimulRoundReport report = flow.ResolveRound();
        MatchPublicView after = flow.PublishFor(P0).View;
        return SimulSettlementPlan.Build(before, report, after);
    }

    [Fact]
    public void 安静回合跳过前五阶段且总结极简()
    {
        SimulFlow flow = Started(2);
        flow.SubmitRestEmpty();
        SimulSettlementPlan plan = ResolveAndBuild(flow);

        Assert.True(plan.IsQuietRound);
        Assert.Equal(plan.OrderStartMs, plan.OrderEndMs);
        Assert.Equal(plan.PlacementStartMs, plan.PlacementEndMs);
        Assert.Equal(plan.ConflictStartMs, plan.ConflictEndMs);
        Assert.Equal(plan.CaptureStartMs, plan.CaptureEndMs);
        Assert.Equal(0, plan.TerritoryRelic.DurationMs);
        Assert.Equal(0, plan.Summary.StartMs);
        Assert.True(plan.RankingSync.DurationMs == SimulSettlementPlan.RankingSyncMs);
    }

    [Fact]
    public void 零冲突回合直接落盘跳过冲突阶段()
    {
        SimulFlow flow = Started(2);
        flow.Submit(P0, "C3");
        flow.Submit(P1, "K10");
        SimulSettlementPlan plan = ResolveAndBuild(flow);

        Assert.False(plan.IsQuietRound);
        Assert.Equal(2, plan.PlacementWaves.Length);
        Assert.Empty(plan.Conflicts);
        Assert.Equal(plan.ConflictStartMs, plan.ConflictEndMs);
        Assert.All(plan.PlacementWaves.SelectMany(w => w.Items), item => Assert.False(item.IsContested));
    }

    [Fact]
    public void 两段式落子撞车亮双剑预兆且正式棋子推迟至冲突声明后显现()
    {
        SimulFlow flow = Started(2, order: [P0, P1], extra: (PieceType.Fortress, 2));
        Coord contested = Coord.Parse("E5");
        flow.Submit(P0, new Placement(contested, PieceType.Fortress));
        flow.Submit(P1, new Placement(contested, PieceType.Basic));

        SimulSettlementPlan plan = ResolveAndBuild(flow);
        SimulPlacementItemPlan[] arrivals = [.. plan.PlacementWaves.SelectMany(w => w.Items).Where(i => i.Coord == contested)];
        Assert.Equal(2, arrivals.Length);
        Assert.True(arrivals[0].IsContested);
        Assert.True(arrivals[0].IsBuilding);
        Assert.False(arrivals[0].TriggersCollision);
        Assert.True(arrivals[1].IsContested);
        Assert.True(arrivals[1].TriggersCollision);

        var director = new SimulPresentationDirector();
        director.Start(plan);

        // 第一名落到撞车格时：无预兆，正式棋子仍隐藏
        director.Advance(arrivals[0].StartMs + arrivals[0].DurationMs);
        Assert.DoesNotContain(contested, director.State.ActiveOmenCoords);
        Assert.Contains(contested, director.State.BoardHiddenPieces);

        // 第二名撞车瞬间（过半程）：双剑预兆亮起，正式棋子依然隐藏
        director.Advance((arrivals[1].StartMs + (arrivals[1].DurationMs / 2) + 10) - director.ElapsedMs);
        Assert.Contains(contested, director.State.ActiveOmenCoords);
        Assert.Contains(contested, director.State.BoardHiddenPieces);

        // 直到冲突 ClaimEndMs 之前仍隐藏，过了 ClaimEndMs 后正式棋子显现且预兆消失
        SimulConflictPlan conf = Assert.Single(plan.Conflicts);
        director.Advance(conf.ClaimEndMs - 1 - director.ElapsedMs);
        Assert.Contains(contested, director.State.BoardHiddenPieces);

        director.Advance(2);
        Assert.DoesNotContain(contested, director.State.BoardHiddenPieces);
        Assert.DoesNotContain(contested, director.State.ActiveOmenCoords);
    }

    [Fact]
    public void 三人部分并列重投骰与音效提示完整触发()
    {
        // 寻找一个会出现多轮并列重投的三人冲突种子
        GameSeed foundSeed = Seed;
        for (uint s = 1; s <= 120; s++)
        {
            var probe = Started(3, seed: new GameSeed(s));
            probe.Submit(P0, "E5");
            probe.Submit(P1, "E5");
            probe.Submit(P2, "E5");
            SimulRoundReport rep = probe.ResolveRound();
            if (rep.Conflicts.Length == 1 && rep.Conflicts[0].Rolls.Length >= 2)
            {
                foundSeed = new GameSeed(s);
                break;
            }
        }

        SimulFlow flow = Started(3, seed: foundSeed);
        flow.Submit(P0, "E5");
        flow.Submit(P1, "E5");
        flow.Submit(P2, "E5");
        SimulSettlementPlan plan = ResolveAndBuild(flow);

        SimulConflictPlan conf = Assert.Single(plan.Conflicts);
        Assert.NotNull(conf.Dice);
        Assert.True(conf.Dice!.Rounds.Length >= 2);
        Assert.True(conf.Dice.Rounds[^1].IsFinal);

        var director = new SimulPresentationDirector();
        director.Start(plan);
        ImmutableArray<SimulShowCue> cues = director.Advance(plan.TotalDurationMs);
        Assert.Contains(SimulShowCue.DiceRoll, cues);
        Assert.Contains(SimulShowCue.DiceWin, cues);
        Assert.Contains(SimulShowCue.ConflictOmen, cues);
        Assert.Contains(SimulShowCue.ClashAttack, cues);
        Assert.Contains(SimulShowCue.SettlementOpen, cues);
        Assert.Contains(SimulShowCue.RankingSync, cues);
    }

    [Fact]
    public void 槽位顺序战鼓与军旗节拍序列不同且乘法步保底520毫秒()
    {
        // P0: [WarDrum, Banner] => (2+1)*2 = 6; P1: [Banner, WarDrum] => 2*2+1 = 5
        SimulFlow flow = Started(
            2,
            order: [P0, P1],
            options: Carry(
                (P0, CarryList(Insured(RelicKind.WarDrum), Insured(RelicKind.Banner))),
                (P1, CarryList(Insured(RelicKind.Banner), Insured(RelicKind.WarDrum)))));
        flow.Submit(P0, "E5");
        flow.Submit(P1, "E5");
        SimulSettlementPlan plan = ResolveAndBuild(flow);

        SimulConflictPlan conf = Assert.Single(plan.Conflicts);
        SimulConflictEntrantPlan e0 = conf.Entrants.First(e => e.Player == P0);
        SimulConflictEntrantPlan e1 = conf.Entrants.First(e => e.Player == P1);
        Assert.Equal(6, e0.FinalPower);
        Assert.Equal(5, e1.FinalPower);

        SimulConflictStepBeat[] p0Relics = [.. e0.Steps.Where(s => s.Kind == "relic")];
        SimulConflictStepBeat[] p1Relics = [.. e1.Steps.Where(s => s.Kind == "relic")];
        Assert.Equal(RelicKind.WarDrum, p0Relics[0].RelicKind);
        Assert.Equal(RelicKind.Banner, p0Relics[1].RelicKind);
        Assert.Equal(RelicKind.Banner, p1Relics[0].RelicKind);
        Assert.Equal(RelicKind.WarDrum, p1Relics[1].RelicKind);
        Assert.All(p0Relics.Concat(p1Relics).Where(s => s.RelicKind == RelicKind.Banner), s => Assert.True(s.DurationMs >= SimulSettlementPlan.MinMulStepMs));

        var director = new SimulPresentationDirector();
        director.Start(plan);
        ImmutableArray<SimulShowCue> cues = director.Advance(plan.TotalDurationMs);
        Assert.Contains(SimulShowCue.RelicPulse, cues);
        Assert.Contains(SimulShowCue.RelicMultPulse, cues);
    }

    [Fact]
    public void 冲突胜者落子后紧接在第三阶段被围杀移除时仍保持两阶段完整过渡()
    {
        // E5 四邻 D5/F5/E4/E6 在 S0 已被 P1 围满（各自均有外气）；P0 带军旗用 Fortress 战力 4×2=8 在 E5 战胜 P1 (1+4=5)，
        // 两段式先在 Phase 2 ClaimEnd 落下 P0 Fortress，紧接在 Phase 3 被 P1 围杀移除。
        SimulFlow flow = Started(
            2,
            setup: f => f.Debug.Stones(P1, "D5", "F5", "E4", "E6"),
            order: [P1, P0],
            options: Carry((P0, CarryList(Insured(RelicKind.Banner)))),
            extra: (PieceType.Fortress, 1));
        Coord e5 = Coord.Parse("E5");
        flow.Submit(P0, new Placement(e5, PieceType.Fortress));
        flow.Submit(P1, new Placement(e5, PieceType.Basic));

        SimulSettlementPlan plan = ResolveAndBuild(flow);
        SimulConflictPlan conf = Assert.Single(plan.Conflicts);
        Assert.Equal(P0, conf.Winner);
        Assert.Contains(plan.CaptureGroups, g => g.Stones.Any(s => s.Coord == e5));

        var director = new SimulPresentationDirector();
        director.Start(plan);

        // ClaimEndMs 之前 E5 不出现在 RestoredCaptures
        director.Advance(conf.ClaimEndMs - 1);
        Assert.False(director.State.BoardRestoredCaptures.ContainsKey(e5));

        // ClaimEndMs .. CaptureEnd 之间 E5 由 RestoredCaptures 暂留展示
        director.Advance(2);
        Assert.True(director.State.BoardRestoredCaptures.ContainsKey(e5));

        // Phase 3 结束后彻底移除
        director.Advance(plan.CaptureEndMs - director.ElapsedMs);
        Assert.False(director.State.BoardRestoredCaptures.ContainsKey(e5));
    }

    [Fact]
    public void 右侧排名在Phase0至5a严格冻结直至Phase5b解冻并支持提前结束停留与跳过()
    {
        SimulFlow flow = Started(2);
        flow.Submit(P0, "E5", "E7");
        flow.Submit(P1, "K10");
        SimulSettlementPlan plan = ResolveAndBuild(flow);

        var director = new SimulPresentationDirector();
        director.Start(plan);

        // Phase 1 & Phase 5a 期间：RankingFrozen 必须为 true，且 BoardMask.Power 保持旧总势力
        director.Advance(plan.PlacementStartMs + 10);
        Assert.True(director.State.RankingFrozen);
        Assert.Equal(0, director.State.BoardMask.Power[P0].Value);

        director.Advance(plan.Summary.ReorderEndMs + 100 - director.ElapsedMs);
        Assert.Equal(SimulPhaseKind.Summary, director.State.Phase);
        Assert.True(director.State.RankingFrozen);
        Assert.NotNull(director.State.SummaryOverlay);
        Assert.True(director.State.SummaryOverlay!.CanInteract);

        // 点击面板或按空格提前结束 3.60s 停留，直接进入淡出
        Assert.True(director.InteractSummaryPanel());
        Assert.Equal(plan.Summary.HoldEndMs, director.ElapsedMs);
        Assert.True(director.State.RankingFrozen);

        // 过淡出进入 Phase 5b RankingSync：解冻排名
        director.Advance(SimulSettlementPlan.SummaryFadeMs + 100);
        Assert.Equal(SimulPhaseKind.RankingSync, director.State.Phase);
        Assert.False(director.State.RankingFrozen);
        Assert.True(director.State.RankingSyncPermille > 0);

        // 另一轮测试 Skip() 立即完结并解冻
        var director2 = new SimulPresentationDirector();
        director2.Start(plan);
        director2.Advance(50);
        director2.Skip();
        Assert.True(director2.IsFinished);
        Assert.False(director2.State.RankingFrozen);
        Assert.Equal(SimulPhaseKind.None, director2.State.Phase);
    }

    [Fact]
    public void 演出导演在部署阶段暴露波次与镜头焦点并在总结阶段清空()
    {
        // 1. 紧凑波次（同岛两格 E5, E7，跨度 <= 10）：整波共享 wave:0 焦点
        SimulFlow compactFlow = Started(2, order: [P0, P1]);
        compactFlow.Submit(P0, "E5", "E7");
        compactFlow.Submit(P1, "K10");
        SimulSettlementPlan compactPlan = ResolveAndBuild(compactFlow);

        var director = new SimulPresentationDirector();
        director.Start(compactPlan);
        director.Advance(compactPlan.PlacementWaves[0].StartMs + SimulSettlementPlan.WaveLeadMs + 50);

        Assert.Equal(SimulPhaseKind.Placement, director.State.Phase);
        Assert.NotNull(director.State.ActiveWave);
        Assert.Equal(P0, director.State.ActiveWave!.Player);
        Assert.Equal("wave:0", director.State.CameraFocusKey);
        Assert.Equal([Coord.Parse("E5"), Coord.Parse("E7")], director.State.CameraFocusCoords);

        string header = Siege.Presentation.Text.SimulTexts.ShowRoundHeader(compactPlan.Round, director.State.Phase);
        string detail = Siege.Presentation.Text.SimulTexts.ShowPhaseDetail(director.State);
        Assert.Contains("揭晓部署", header, StringComparison.Ordinal);
        Assert.Contains("E5", detail, StringComparison.Ordinal);

        // 总结阶段焦点清空
        director.Advance(compactPlan.Summary.StartMs + 50 - director.ElapsedMs);
        Assert.Equal(SimulPhaseKind.Summary, director.State.Phase);
        Assert.Null(director.State.ActiveWave);
        Assert.Null(director.State.CameraFocusKey);
        Assert.Empty(director.State.CameraFocusCoords);

        // 2. 跨岛分散波次（第 4 回合全图开放，C3 与 x=18 跨度 16 > 10）：逐子切换 wave-item:0:0 → wave-item:0:1
        SimulFlow wideFlow = Started(2, round: 4, order: [P0, P1]);
        Coord left = Coord.Parse("C3");
        Coord right = new(18, 2);
        wideFlow.Submit(P0, new Placement(left, PieceType.Basic), new Placement(right, PieceType.Basic));
        wideFlow.SubmitRestEmpty();
        SimulSettlementPlan widePlan = ResolveAndBuild(wideFlow);

        var wideDirector = new SimulPresentationDirector();
        wideDirector.Start(widePlan);
        SimulPlacementWavePlan wave0 = widePlan.PlacementWaves[0];
        wideDirector.Advance(wave0.Items[0].StartMs + 50);
        Assert.Equal("wave-item:0:0", wideDirector.State.CameraFocusKey);
        Assert.Equal([left], wideDirector.State.CameraFocusCoords);

        wideDirector.Advance((wave0.Items[1].StartMs + SimulSettlementPlan.PieceDropMs - 50) - wideDirector.ElapsedMs);
        Assert.Equal("wave-item:0:1", wideDirector.State.CameraFocusKey);
        Assert.Equal([right], wideDirector.State.CameraFocusCoords);
    }
}
