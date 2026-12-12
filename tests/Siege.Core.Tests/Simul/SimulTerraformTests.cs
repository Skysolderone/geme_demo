using System.Collections.Immutable;
using Siege.Core.Batch;
using Siege.Core.Board;
using Siege.Core.Simul;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>openspec/changes/simul-unit-redesign —— 阶段 1.3：5 类多子协同永久改地、老单位不重复触发铁律、D5 构筑期范围拦截与顺位优先级。</summary>
public sealed class SimulTerraformTests
{
    [Fact]
    public void 双筑工直连全深水自动架桥_且下一回合老筑工不重复触发()
    {
        var terrain = new TerrainData(
            ImmutableDictionary<Coord, int>.Empty,
            new[] { "D4", "E4" }.ToImmutableDictionary(Coord.Parse, _ => Surface.DeepWater),
            [],
            []);
        SimulFlow flow = Started(2, round: 4, order: [P0, P1], terrain: terrain, extra: [(SimulUnitCodec.ToCarrier(SimulUnitType.Builder), 4)]);

        // 第 4 回合：C4 与 F4（中间全是未架桥深水 D4/E4）落定 2 枚筑工 → 自动永久架桥。
        flow.Submit(P0, Unit("C4", SimulUnitCodec.ToCarrier(SimulUnitType.Builder)), Unit("F4", SimulUnitCodec.ToCarrier(SimulUnitType.Builder)));
        flow.SubmitRestEmpty();
        SimulRoundReport r4 = flow.ResolveRound();

        Assert.Equal(2, r4.Terraforms.Count(t => t.Applied && t.Recipe == SimulTerraformRecipe.DualBuilderBridge));
        Assert.True(flow.Map.HasBridge(Coord.Parse("D4")));
        Assert.True(flow.Map.HasBridge(Coord.Parse("E4")));

        // 第 5 回合：仅在邻格落盾卫，C4/F4 两枚老筑工不因停留原位而重复触发改地。
        flow.Submit(P0, Unit("C6", SimulUnitCodec.ToCarrier(SimulUnitType.Shieldbearer)));
        flow.SubmitRestEmpty();
        SimulRoundReport r5 = flow.ResolveRound();
        Assert.Empty(r5.Terraforms);
    }

    [Fact]
    public void 双筑工直连含林地沼泽开垦土路_与三筑工L形抬高地并封顶h2()
    {
        var terrain = new TerrainData(
            new Dictionary<Coord, int> { [Coord.Parse("H6")] = 2 }.ToImmutableDictionary(),
            new Dictionary<Coord, Surface>
            {
                [Coord.Parse("D4")] = Surface.Forest,
                [Coord.Parse("E4")] = Surface.Marsh,
            }.ToImmutableDictionary(),
            [],
            []);
        SimulFlow flow = Started(2, round: 4, order: [P0, P1], terrain: terrain, extra: [(SimulUnitCodec.ToCarrier(SimulUnitType.Builder), 6)]);

        // 第 4 回合：C4/F4 之间 D4(Forest)/E4(Marsh) 开垦为 Road；第 5 回合：G7/H7/G6 成 2×2 L 形，空缺第 4 格 H6 已达 h=2 → 退而抬高直角顶点 G7(+1)。
        flow.Submit(
            P0,
            Unit("C4", SimulUnitCodec.ToCarrier(SimulUnitType.Builder)),
            Unit("F4", SimulUnitCodec.ToCarrier(SimulUnitType.Builder)),
            Unit("H7", SimulUnitCodec.ToCarrier(SimulUnitType.Builder)));
        flow.SubmitRestEmpty();
        SimulRoundReport report4 = flow.ResolveRound();
        Assert.Contains(report4.Terraforms, t => t.Applied && t.Recipe == SimulTerraformRecipe.DualBuilderRoad && t.Op.Cell == Coord.Parse("D4"));
        Assert.Contains(report4.Terraforms, t => t.Applied && t.Recipe == SimulTerraformRecipe.DualBuilderRoad && t.Op.Cell == Coord.Parse("E4"));
        Assert.Equal(Surface.Road, flow.Map.SurfaceAt(Coord.Parse("D4")));
        Assert.Equal(Surface.Road, flow.Map.SurfaceAt(Coord.Parse("E4")));

        // 第 5–6 回合跨回合落定 G6 与 G7 成 2×2 L 形（遵守八邻禁落），空缺第 4 格 H6 已达 h=2 → 第 6 回合抬高直角顶点 G7(+1)。
        flow.Submit(P0, Unit("G6", SimulUnitCodec.ToCarrier(SimulUnitType.Builder)));
        flow.SubmitRestEmpty();
        flow.ResolveRound();

        flow.Submit(P0, Unit("G7", SimulUnitCodec.ToCarrier(SimulUnitType.Builder)));
        flow.SubmitRestEmpty();
        SimulRoundReport report6 = flow.ResolveRound();
        Assert.Contains(report6.Terraforms, t => t.Applied && t.Recipe == SimulTerraformRecipe.TripleBuilderRaise && t.Op.Cell == Coord.Parse("G7"));
        Assert.Equal(1, flow.Map.HeightAt(Coord.Parse("G7")));
        Assert.Equal(2, flow.Map.HeightAt(Coord.Parse("H6")));
    }

    [Fact]
    public void 破壁工坊优先拆敌桥_无桥时隆起邻敌低平格为h2陡崖()
    {
        var terrain = new TerrainData(
            ImmutableDictionary<Coord, int>.Empty,
            new Dictionary<Coord, Surface> { [Coord.Parse("D5")] = Surface.DeepWater }.ToImmutableDictionary(),
            [Coord.Parse("D5")],
            []);
        SimulFlow withBridge = Started(2, f =>
        {
            f.Debug.Stones(P1, "D6", "E6", "D7");
        }, round: 4, order: [P0, P1], terrain: terrain, extra:
        [
            (SimulUnitCodec.ToCarrier(SimulUnitType.Builder), 2),
            (SimulUnitCodec.ToCarrier(SimulUnitType.MagmaForge), 2),
        ]);

        // 第 4 回合先落 D4(Builder)，第 5 回合落 E4(MagmaForge) 与之邻接，共同邻居含桥 D5 → 优先拆 D5 桥。
        withBridge.Submit(P0, Unit("D4", SimulUnitCodec.ToCarrier(SimulUnitType.Builder)));
        withBridge.SubmitRestEmpty();
        withBridge.ResolveRound();

        withBridge.Submit(P0, Unit("E4", SimulUnitCodec.ToCarrier(SimulUnitType.MagmaForge)));
        withBridge.SubmitRestEmpty();
        SimulRoundReport r1 = withBridge.ResolveRound();
        Assert.Contains(r1.Terraforms, t => t.Applied && t.Recipe == SimulTerraformRecipe.BreachDemolishBridge && t.Op.Cell == Coord.Parse("D5"));
        Assert.False(withBridge.Map.HasBridge(Coord.Parse("D5")));

        // 无桥时，第 4 回合落 F4(Builder)，第 5 回合落 G4(MagmaForge) 邻接敌方 H5 → 隆起邻敌格中令敌串剩余气最少格为 h=2。
        SimulFlow cliffOnly = Started(2, f =>
        {
            f.Debug.Stones(P1, "G6", "H5", "H6");
        }, round: 4, order: [P0, P1], extra:
        [
            (SimulUnitCodec.ToCarrier(SimulUnitType.Builder), 2),
            (SimulUnitCodec.ToCarrier(SimulUnitType.MagmaForge), 2),
        ]);
        cliffOnly.Submit(P0, Unit("F4", SimulUnitCodec.ToCarrier(SimulUnitType.Builder)));
        cliffOnly.SubmitRestEmpty();
        cliffOnly.ResolveRound();

        cliffOnly.Submit(P0, Unit("G4", SimulUnitCodec.ToCarrier(SimulUnitType.MagmaForge)));
        cliffOnly.SubmitRestEmpty();
        SimulRoundReport r2 = cliffOnly.ResolveRound();
        SimulTerraformOutcome cliff = Assert.Single(r2.Terraforms, t => t.Applied && t.Recipe == SimulTerraformRecipe.BreachRaiseCliff);
        Assert.Equal(2, cliffOnly.Map.HeightAt(cliff.Op.Cell));
    }

    [Fact]
    public void 双地脉熔炉直连焦化岩台蒸发浅滩并震碎栅栏()
    {
        var terrain = new TerrainData(
            ImmutableDictionary<Coord, int>.Empty,
            new Dictionary<Coord, Surface>
            {
                [Coord.Parse("D4")] = Surface.Forest,
                [Coord.Parse("E4")] = Surface.DeepWater,
            }.ToImmutableDictionary(),
            [],
            [new FenceEdge(Coord.Parse("C4"), Coord.Parse("D4")), new FenceEdge(Coord.Parse("D4"), Coord.Parse("E4"))]);
        SimulFlow flow = Started(2, round: 4, order: [P0, P1], terrain: terrain, extra: [(SimulUnitCodec.ToCarrier(SimulUnitType.MagmaForge), 2)]);

        flow.Submit(P0, Unit("C4", SimulUnitCodec.ToCarrier(SimulUnitType.MagmaForge)), Unit("F4", SimulUnitCodec.ToCarrier(SimulUnitType.MagmaForge)));
        flow.SubmitRestEmpty();
        SimulRoundReport report = flow.ResolveRound();

        Assert.Contains(report.Terraforms, t => t.Applied && t.Recipe == SimulTerraformRecipe.DualMagmaForge && t.Op.Kind == SimulTerraformKind.SetSurface);
        Assert.Equal(Surface.Crag, flow.Map.SurfaceAt(Coord.Parse("D4")));
        Assert.Equal(Surface.Shallows, flow.Map.SurfaceAt(Coord.Parse("E4")));
        Assert.False(flow.Map.HasFence(Coord.Parse("C4"), Coord.Parse("D4")));
        Assert.False(flow.Map.HasFence(Coord.Parse("D4"), Coord.Parse("E4")));
    }

    [Fact]
    public void 构筑期永久改地不得越出本人出生岛()
    {
        // SimulFixtures.Map(2): P0 出生岛 0 = C3..K10 (X=2..9)，L3..N10 (X=10..12) 为公共平台。
        // 让第 2 回合处于岛缘：在 K4(X=9,Y=3) 与 J4(X=8,Y=3) 各放单位不可跨岛，而直接用 SimulTerraformResolver 传入 J4(X=8)+N4(X=12) 跨 L4/M4 深水验证 scope 拦截。
        var terrain = new TerrainData(
            ImmutableDictionary<Coord, int>.Empty,
            new[] { "K4", "L4" }.ToImmutableDictionary(Coord.Parse, _ => Surface.DeepWater),
            [],
            []);
        GameBoard board = GameBoard.LoadUnvalidated(Map(2, terrain));
        Coord j4 = Coord.Parse("J4");
        Coord m4 = Coord.Parse("M4");
        board.Place(j4, P0, SimulUnitCodec.ToCarrier(SimulUnitType.Builder));
        board.Place(m4, P0, SimulUnitCodec.ToCarrier(SimulUnitType.Builder));

        (ImmutableArray<SimulTerraformOp> ops, _) = SimulTerraformResolver.Resolve(
            board,
            [P0],
            [new SimulLanded(P0, new Placement(j4, SimulUnitCodec.ToCarrier(SimulUnitType.Builder))), new SimulLanded(P0, new Placement(m4, SimulUnitCodec.ToCarrier(SimulUnitType.Builder)))],
            _ => 0,
            round: 2);
        Assert.Empty(ops);

        // 第 4 回合起解禁后同局面合法架桥。
        (ImmutableArray<SimulTerraformOp> openOps, _) = SimulTerraformResolver.Resolve(
            board,
            [P0],
            [new SimulLanded(P0, new Placement(j4, SimulUnitCodec.ToCarrier(SimulUnitType.Builder))), new SimulLanded(P0, new Placement(m4, SimulUnitCodec.ToCarrier(SimulUnitType.Builder)))],
            _ => 0,
            round: 4);
        Assert.Equal(2, openOps.Length);
    }
}
