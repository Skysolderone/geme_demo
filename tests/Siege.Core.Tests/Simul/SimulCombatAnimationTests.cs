using System.Collections.Immutable;
using Siege.Core.Batch;
using Siege.Core.Board;
using Siege.Core.Match;
using Siege.Core.PieceRelics;
using Siege.Core.Simul;
using Siege.Presentation.Show;
using static Siege.Core.Tests.Simul.SimulCarryFixtures;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>
/// 新玩法战斗单位与建筑动画效果（12-17-simul-combat-anim）测试：
/// 覆盖围杀施压者采集、Phase 1 撞车驻留弹开、Phase 2 全子阶段与支援脉冲、
/// Phase 3 80 ms 有界错开与防重影，以及 Godot 卡通着色器透明/水纹环隔离源码守门。
/// </summary>
public sealed class SimulCombatAnimationTests
{
    private static SimulSettlementPlan ResolveAndBuild(SimulFlow flow)
    {
        MatchPublicView before = flow.PublishFor(P0).View;
        SimulRoundReport report = flow.ResolveRound();
        MatchPublicView after = flow.PublishFor(P0).View;
        return SimulSettlementPlan.Build(before, report, after);
    }

    /// <summary>
    /// 变异验证 M-CA1（实测）：去掉 SimulCaptureResolver.ResolveDetailed 中 CollectAssailants 调用（改为空数组）→ 本组测试红 2 条（本条 + 第三阶段施压者断言）。
    /// </summary>
    [Fact]
    public void 围杀步骤在提子前准确采集周边敌方施压单位而孤立自绝为空()
    {
        // 1. 敌方围杀：P1 从四面包围 P0 的 E5
        SimulFlow captureFlow = Started(
            2,
            setup: f =>
            {
                f.Debug.Place(P0, PieceType.Basic, Coord.Parse("E5"));
                f.Debug.Place(P1, PieceType.Basic, Coord.Parse("D5"), Coord.Parse("F5"), Coord.Parse("E4"));
            },
            order: [P1, P0],
            extra: (PieceType.Fortress, 1));
        captureFlow.Submit(P1, new Placement(Coord.Parse("E6"), PieceType.Fortress));
        captureFlow.SubmitRestEmpty();
        SimulRoundReport capReport = captureFlow.ResolveRound();

        SimulCaptureStep p1Step = capReport.Captures.First(s => s.By == P1);
        Assert.Contains(p1Step.Removed, s => s.Coord == Coord.Parse("E5"));
        Assert.Equal(4, p1Step.Assailants.Length);
        Assert.All(p1Step.Assailants, a =>
        {
            Assert.Equal(P1, a.Owner);
            Assert.Equal(Coord.Parse("E5"), a.TargetCell);
        });
        Assert.Contains(p1Step.Assailants, a => a.Coord == Coord.Parse("E6") && a.Type == PieceType.Fortress);

        // 2. 孤立自绝（By == null）：P0 提走 D4 后使 P1 的 F4 因生机林域消散在 P1 顺位之后失气自绝，Assailants 必须为空
        PieceType shield = SimulUnitCodec.ToCarrier(SimulUnitType.Shieldbearer);
        PieceType geo = SimulUnitCodec.ToCarrier(SimulUnitType.Geomancer);
        TerrainData chainTerrain = new(
            ImmutableDictionary<Coord, int>.Empty,
            new[]
            {
                ("F3", Surface.DeepWater),
                ("F5", Surface.DeepWater),
                ("G4", Surface.Shallows),
            }.ToImmutableDictionary(x => Coord.Parse(x.Item1), x => x.Item2),
            [],
            []);
        SimulFlow isoFlow = Started(
            2,
            setup: f =>
            {
                f.Debug.Place(P1, geo, Coord.Parse("D4"), Coord.Parse("F4"));
                f.Debug.Place(P0, shield, Coord.Parse("D3"), Coord.Parse("E4"), Coord.Parse("D5"), Coord.Parse("C3"), Coord.Parse("E3"), Coord.Parse("D6"));
            },
            round: 4,
            order: [P0, P1],
            terrain: chainTerrain);
        isoFlow.Submit(P0, new Placement(Coord.Parse("C4"), shield));
        isoFlow.SubmitRestEmpty();
        SimulRoundReport isoReport = isoFlow.ResolveRound();

        SimulCaptureStep isoStep = isoReport.Captures.First(s => s.IsIsolation);
        Assert.Contains(isoStep.Removed, s => s.Coord == Coord.Parse("F4"));
        Assert.Empty(isoStep.Assailants);
    }

    [Fact]
    public void 争抢格先到者在第一阶段保持驻留并在后到者撞车时触发弹开进度()
    {
        SimulFlow flow = Started(2, order: [P0, P1], extra: (PieceType.Fortress, 2));
        Coord contested = Coord.Parse("E5");
        flow.Submit(P0, new Placement(contested, PieceType.Fortress));
        flow.Submit(P1, new Placement(contested, PieceType.Basic));

        SimulSettlementPlan plan = ResolveAndBuild(flow);
        SimulPlacementItemPlan[] arrivals = [.. plan.PlacementWaves.SelectMany(w => w.Items).Where(i => i.Coord == contested)];
        Assert.Equal(2, arrivals.Length);

        var director = new SimulPresentationDirector();
        director.Start(plan);

        // 第一名落定 70% 后转入 ContestedStandbys 驻留对峙，尚未发生撞车
        int standbyMs = arrivals[0].StartMs + (arrivals[0].DurationMs * 7 / 10) + 10;
        director.Advance(standbyMs);
        SimulContestedStandbyItem p0Standby = Assert.Single(director.State.ContestedStandbys);
        Assert.Equal(P0, p0Standby.Owner);
        Assert.True(p0Standby.IsBuilding);
        Assert.Equal(0, p0Standby.RecoilPermille);

        // 第二名落到中点之后：同时出现 CollisionPermille > 0 与先到者 RecoilPermille > 0
        int hitMs = arrivals[1].StartMs + (arrivals[1].DurationMs / 2) + 20;
        director.Advance(hitMs - director.ElapsedMs);
        SimulActiveWaveItem p1Wave = Assert.Single(director.State.ActiveWaveItems, w => w.Coord == contested && w.Owner == P1);
        Assert.False(p1Wave.IsBuilding);
        Assert.True(p1Wave.CollisionPermille > 0);
        Assert.Contains(director.State.ContestedStandbys, s => s.Owner == P0 && s.RecoilPermille > 0);

        // 进入 Phase 2 冲突后清空第一阶段驻留列表
        director.Advance(plan.ConflictStartMs + 1 - director.ElapsedMs);
        Assert.Empty(director.State.ContestedStandbys);
    }

    [Fact]
    public void 第二阶段冲突全子阶段输出兵种类别支援脉冲倍率标记与掷骰状态()
    {
        // P0: Artisan(基础 1) + D5 支援(+1) = 2（进掷骰前淘汰）；
        // P1: Basic(基础 2) × 军旗(2) = 4（进掷骰）；
        // P2: Fortress(建筑，基础 4) = 4（进掷骰）。
        SimulFlow flow = Started(
            3,
            setup: f => f.Debug.Place(P0, PieceType.Basic, Coord.Parse("D5")),
            order: [P0, P1, P2],
            options: Carry((P1, CarryList(Insured(RelicKind.Banner)))),
            extra: [(PieceType.Artisan, 2), (PieceType.Fortress, 2)]);
        Coord contested = Coord.Parse("E5");
        flow.Submit(P0, new Placement(contested, PieceType.Artisan));
        flow.Submit(P1, new Placement(contested, PieceType.Basic));
        flow.Submit(P2, new Placement(contested, PieceType.Fortress));

        SimulSettlementPlan plan = ResolveAndBuild(flow);
        SimulConflictPlan conf = Assert.Single(plan.Conflicts);
        Assert.NotNull(conf.Dice);

        var director = new SimulPresentationDirector();
        director.Start(plan);

        // 1. 支援步：P0 的支援步触发 ActiveSupportPulses 指向 D5
        SimulConflictStepBeat supportBeat = conf.Entrants.First(e => e.Player == P0).Steps.First(s => s.Kind == "support");
        director.Advance(supportBeat.StartMs + (supportBeat.DurationMs / 2));
        SimulActiveConflictState stepState = director.State.ActiveConflict!;
        Assert.Equal(SimulConflictSubStage.Steps, stepState.SubStage);
        Assert.True(stepState.SubStageProgressPermille > 0);
        Assert.Contains(stepState.ActiveSupportPulses, p => p.SourceCell == Coord.Parse("D5") && p.Owner == P0 && p.ProgressPermille > 0);

        // 2. 军旗倍率步：StepIsMultiplier 为真
        SimulConflictStepBeat bannerBeat = conf.Entrants.First(e => e.Player == P1).Steps.First(s => s.IsMultiplier);
        director.Advance(bannerBeat.StartMs + (bannerBeat.DurationMs / 2) - director.ElapsedMs);
        SimulActiveConflictEntrant p1BannerEntrant = director.State.ActiveConflict!.Entrants.First(e => e.Player == P1);
        Assert.True(p1BannerEntrant.StepIsMultiplier);

        // 3. 掷骰子阶段：P0 标记提前淘汰，P1/P2 有点数，P2 标记 IsBuilding，且至少一人 IsDiceLeader
        SimulDiceRound round0 = conf.Dice!.Rounds[0];
        director.Advance(round0.StartMs + (round0.DurationMs / 2) - director.ElapsedMs);
        SimulActiveConflictState diceState = director.State.ActiveConflict!;
        Assert.Equal(SimulConflictSubStage.Dice, diceState.SubStage);
        SimulActiveConflictEntrant p0Dice = diceState.Entrants.First(e => e.Player == P0);
        SimulActiveConflictEntrant p1Dice = diceState.Entrants.First(e => e.Player == P1);
        SimulActiveConflictEntrant p2Dice = diceState.Entrants.First(e => e.Player == P2);
        Assert.True(p0Dice.IsEliminatedBeforeDice);
        Assert.Null(p0Dice.ActiveDieValue);
        Assert.False(p1Dice.IsEliminatedBeforeDice);
        Assert.NotNull(p1Dice.ActiveDieValue);
        Assert.True(p2Dice.IsBuilding);
        Assert.Contains(diceState.Entrants, e => e.IsDiceLeader);

        // 4. 交锋与落定阶段都有非零 SubStageProgressPermille
        director.Advance(conf.ClashStartMs + 100 - director.ElapsedMs);
        Assert.Equal(SimulConflictSubStage.Clash, director.State.ActiveConflict!.SubStage);
        Assert.True(director.State.ActiveConflict!.SubStageProgressPermille > 0);
    }

    /// <summary>
    /// 变异验证 M-CA2（实测）：SimulPresentationDirector 中将受害者错开延迟 delayMs 改为恒 0 → 本测试红 1 条。
    /// </summary>
    [Fact]
    public void 第三阶段多枚被提单位按80毫秒有界错开并输出远离施压方的推力方向且不重影()
    {
        // 1. 3 枚连串被提：验证 80 ms 有界错开与 StillShown 排重影
        SimulFlow groupFlow = Started(
            2,
            setup: f =>
            {
                f.Debug.Stones(P0, "E5", "F5", "G5");
                f.Debug.Stones(P1, "D5", "E4", "F4", "G4", "H5", "E6", "F6");
            },
            order: [P1, P0]);
        groupFlow.Submit(P1, "G6");
        groupFlow.SubmitRestEmpty();
        SimulSettlementPlan groupPlan = ResolveAndBuild(groupFlow);

        var director = new SimulPresentationDirector();
        director.Start(groupPlan);
        director.Advance(groupPlan.CaptureStartMs + 120);

        SimulActiveCaptureState cap = director.State.ActiveCapture!;
        Assert.False(cap.SelfCapture);
        Assert.Equal(3, cap.Victims.Length);
        Assert.True(cap.Victims[0].ProgressPermille > cap.Victims[1].ProgressPermille);
        Assert.True(cap.Victims[1].ProgressPermille > cap.Victims[2].ProgressPermille);
        Assert.Equal(0, cap.Victims[2].ProgressPermille);
        Assert.NotEmpty(cap.Assailants);
        Assert.All(cap.Assailants, a => Assert.True(a.StrikePermille > 0));

        // 契约：BoardRestoredCaptures 仍保留全部未播完被提子，但 StillShown 排除本组舞台正在演绎的格避免重影
        Assert.True(director.State.BoardRestoredCaptures.ContainsKey(Coord.Parse("E5")));
        Assert.True(director.State.BoardRestoredCaptures.ContainsKey(Coord.Parse("F5")));
        Assert.True(director.State.BoardRestoredCaptures.ContainsKey(Coord.Parse("G5")));
        Assert.DoesNotContain(director.State.BoardMask.StillShown, s => s.Coord == Coord.Parse("E5") || s.Coord == Coord.Parse("F5") || s.Coord == Coord.Parse("G5"));

        // 2. 西/南/北三侧敌子 + 东侧 F5 崖壁：推力方向应指向正东 (+1, 0) 远离施压方
        TerrainData eastCliff = new(
            ImmutableDictionary<Coord, int>.Empty.Add(Coord.Parse("F5"), 2),
            ImmutableDictionary<Coord, Surface>.Empty,
            [],
            []);
        SimulFlow dirFlow = Started(
            2,
            setup: f =>
            {
                f.Debug.Stones(P0, "E5");
                f.Debug.Stones(P1, "D5", "E4");
            },
            order: [P1, P0],
            terrain: eastCliff);
        dirFlow.Submit(P1, "E6");
        dirFlow.SubmitRestEmpty();
        SimulSettlementPlan dirPlan = ResolveAndBuild(dirFlow);

        var dirDirector = new SimulPresentationDirector();
        dirDirector.Start(dirPlan);
        dirDirector.Advance(dirPlan.CaptureStartMs + 200);
        SimulActiveCaptureVictim victim = Assert.Single(dirDirector.State.ActiveCapture!.Victims);
        Assert.Equal(1, victim.PushDirX);
        Assert.Equal(0, victim.PushDirY);
    }

    /// <summary>
    /// 变异验证 M-CA3（实测）：将 PieceModels.ApplyMeshVisualState 中 `"WaterRing"` 隔离分支改为 `"WaterRing_Disabled"` → 本测试红 1 条。
    /// </summary>
    [Fact]
    public void 卡通着色器透明材质保留水纹环隔离且不透明帧不含闪光混入()
    {
        string godotDir = Path.Combine(TestPaths.RepoRoot(), "src", "godot", "scripts");
        string visuals = File.ReadAllText(Path.Combine(godotDir, "Visuals.cs"));
        string pieceModels = File.ReadAllText(Path.Combine(godotDir, "PieceModels.cs"));
        string boardView = File.ReadAllText(Path.Combine(godotDir, "BoardView.cs"));
        string simulShow = File.ReadAllText(Path.Combine(godotDir, "BoardView.SimulShow.cs"));

        // 1. Toon / Translucent 着色器支持 u_flash 与 u_flash_mix，常态为 0
        Assert.Contains("uniform float u_flash_mix = 0.0;", visuals, StringComparison.Ordinal);
        Assert.Contains("uniform vec4 u_flash : source_color = vec4(1.0);", visuals, StringComparison.Ordinal);
        Assert.Contains("ALPHA = u_alpha;", visuals, StringComparison.Ordinal);

        // 2. WaterRing 显式隔离，不污染共享 WaterRingMaterial
        Assert.Contains("if (instance.Name == \"WaterRing\")", pieceModels, StringComparison.Ordinal);
        Assert.Contains("instance.Transparency = Mathf.Clamp(1f - alpha, 0f, 1f);", pieceModels, StringComparison.Ordinal);

        // 3. 经典 PosePiece 与新玩法舞台共同走 ApplyVisualState，且帧首和清场调用 ResetPosedBoardPieces
        Assert.Contains("PieceModels.ApplyVisualState(piece, 1f - fade, Colors.White, 0f);", boardView, StringComparison.Ordinal);
        Assert.Contains("PieceModels.ApplyVisualState(", simulShow, StringComparison.Ordinal);
        Assert.Contains("ResetPosedBoardPieces();", simulShow, StringComparison.Ordinal);
    }
}
