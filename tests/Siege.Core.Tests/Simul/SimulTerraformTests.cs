using System.Collections.Immutable;
using Siege.Core.Board;
using Siege.Core.Simul;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>
/// openspec/changes/simul-unit-redesign —— Requirement: 多子协同永久地形改造（D3 / D5）。
/// 验证 5 类全自动改地配方、筑工防重复触发（守卫 M1）、三筑工高地上限 2、破壁工坊拆桥高于抬崖、双熔炉焦土碎栅与 D5 构筑期范围拦截。
/// </summary>
public sealed class SimulTerraformTests
{
    private static readonly PieceType Shield = SimulUnitCodec.ToCarrier(SimulUnitType.Shieldbearer);
    private static readonly PieceType Builder = SimulUnitCodec.ToCarrier(SimulUnitType.Builder);
    private static readonly PieceType Forge = SimulUnitCodec.ToCarrier(SimulUnitType.MagmaForge);

    [Fact]
    public void 双筑工永久架桥且下回合老筑工不重复触发()
    {
        // OpenSpec 算例：C4 与 F4 之间为未架桥深水 D4/E4；筑工同步落盘后 D4/E4 永久架桥。
        TerrainData deepWater = new(
            ImmutableDictionary<Coord, int>.Empty,
            new[] { ("D4", Surface.DeepWater), ("E4", Surface.DeepWater) }.ToImmutableDictionary(x => Coord.Parse(x.Item1), x => x.Item2),
            [],
            []);

        SimulFlow flow = Started(2, round: 4, terrain: deepWater, extra: [(Builder, 4)]);
        flow.Submit(P0, Unit("C4", Builder), Unit("F4", Builder));
        flow.SubmitRestEmpty();
        SimulRoundReport r4 = flow.ResolveRound();

        Assert.Equal(2, r4.Terraforms.Count(t => t.Applied && t.Recipe == SimulTerraformRecipe.DualBuilderBridge));
        Assert.True(flow.Map.HasBridge(Coord.Parse("D4")));
        Assert.True(flow.Map.HasBridge(Coord.Parse("E4")));

        // 守卫 M1（单次触发铁律）：若老筑工已存在在 S0 上（D7/G7），本回合没有新筑工落盘、只落一枚无关盾卫 K10，
        // 纵使 D7-G7 中间是未架桥深水 E7/F7，也绝对不得再自动触发双筑工改地！
        TerrainData extraWater = new(
            ImmutableDictionary<Coord, int>.Empty,
            new[] { ("E7", Surface.DeepWater), ("F7", Surface.DeepWater) }.ToImmutableDictionary(x => Coord.Parse(x.Item1), x => x.Item2),
            [],
            []);
        SimulFlow oldBuilders = Started(2, f =>
        {
            f.Debug.Place(P0, Builder, Coord.Parse("D7"), Coord.Parse("G7"));
        }, round: 4, terrain: extraWater);

        oldBuilders.Submit(P0, Unit("K10", Shield));
        oldBuilders.SubmitRestEmpty();
        SimulRoundReport noRetrigger = oldBuilders.ResolveRound();

        Assert.Empty(noRetrigger.Terraforms);
        Assert.True(oldBuilders.Map.TerrainData.IsUnbridgedDeepWater(Coord.Parse("E7")));
        Assert.True(oldBuilders.Map.TerrainData.IsUnbridgedDeepWater(Coord.Parse("F7")));
    }

    [Fact]
    public void 双筑工直连开垦林地与沼泽为土路()
    {
        TerrainData wilds = new(
            ImmutableDictionary<Coord, int>.Empty,
            new[] { ("D4", Surface.Forest), ("E4", Surface.Marsh) }.ToImmutableDictionary(x => Coord.Parse(x.Item1), x => x.Item2),
            [],
            []);

        SimulFlow flow = Started(2, round: 4, terrain: wilds, extra: [(Builder, 2)]);
        flow.Submit(P0, Unit("C4", Builder), Unit("F4", Builder));
        flow.SubmitRestEmpty();
        SimulRoundReport report = flow.ResolveRound();

        Assert.Equal(2, report.Terraforms.Count(t => t.Applied && t.Recipe == SimulTerraformRecipe.DualBuilderRoad));
        Assert.Equal(Surface.Road, flow.Map.SurfaceAt(Coord.Parse("D4")));
        Assert.Equal(Surface.Road, flow.Map.SurfaceAt(Coord.Parse("E4")));
    }

    [Fact]
    public void 三筑工L形抬高地与拐点回退且封顶高度二()
    {
        // 1. 标准 L 形：D4、E4 在 S0，新落 D5 → 2×2 块 (D4,E4,D5,E5) 的空对角 E5 抬高 +1（0 → 1）
        SimulFlow flow = Started(2, f =>
        {
            f.Debug.Place(P0, Builder, Coord.Parse("D4"), Coord.Parse("E4"));
        }, round: 4, extra: [(Builder, 2)]);

        flow.Submit(P0, Unit("D5", Builder));
        flow.SubmitRestEmpty();
        SimulRoundReport report = flow.ResolveRound();

        Assert.Contains(report.Terraforms, t => t.Applied && t.Recipe == SimulTerraformRecipe.TripleBuilderRaise && t.Op.Cell == Coord.Parse("E5"));
        Assert.Equal(1, flow.Map.HeightAt(Coord.Parse("E5")));

        // 2. 对角已达 MaxHeight(2) 时回退抬高直角顶点 D4（不得超过 TerrainData.MaxHeight = 2）
        TerrainData cappedCorner = new(
            new[] { ("E5", TerrainData.MaxHeight), ("D4", 1) }.ToImmutableDictionary(x => Coord.Parse(x.Item1), x => x.Item2),
            ImmutableDictionary<Coord, Surface>.Empty,
            [],
            []);
        SimulFlow fallback = Started(2, f =>
        {
            f.Debug.Place(P0, Builder, Coord.Parse("D4"), Coord.Parse("E4"));
        }, round: 4, terrain: cappedCorner, extra: [(Builder, 2)]);

        fallback.Submit(P0, Unit("D5", Builder));
        fallback.SubmitRestEmpty();
        SimulRoundReport fbReport = fallback.ResolveRound();

        Assert.Contains(fbReport.Terraforms, t => t.Applied && t.Recipe == SimulTerraformRecipe.TripleBuilderRaise && t.Op.Cell == Coord.Parse("D4"));
        Assert.Equal(TerrainData.MaxHeight, fallback.Map.HeightAt(Coord.Parse("E5")));
        Assert.Equal(TerrainData.MaxHeight, fallback.Map.HeightAt(Coord.Parse("D4")));
    }

    [Fact]
    public void 破壁工坊优先拆邻敌木桥无桥时隆起崖壁()
    {
        // Case A：筑工 E5 + 熔炉 D5（先放 D5），邻格 E4 有木桥、F5 邻接敌子 → 优先拆毁 E4 木桥
        TerrainData withBridge = new(
            ImmutableDictionary<Coord, int>.Empty,
            new[] { ("E4", Surface.DeepWater) }.ToImmutableDictionary(x => Coord.Parse(x.Item1), x => x.Item2),
            [Coord.Parse("E4")],
            []);
        SimulFlow demolish = Started(2, f =>
        {
            f.Debug.Place(P0, Forge, Coord.Parse("D5"));
            f.Debug.Place(P1, Shield, Coord.Parse("G5"));
        }, round: 4, terrain: withBridge, extra: [(Builder, 1)]);

        demolish.Submit(P0, Unit("E5", Builder));
        demolish.SubmitRestEmpty();
        SimulRoundReport demolishReport = demolish.ResolveRound();

        Assert.Contains(demolishReport.Terraforms, t => t.Applied && t.Recipe == SimulTerraformRecipe.BreachDemolishBridge && t.Op.Cell == Coord.Parse("E4"));
        Assert.False(demolish.Map.HasBridge(Coord.Parse("E4")));

        // Case B：无木桥，F5 为空且邻敌 G5（且给 G5 留足外气），破壁工坊将 F5 隆起为 h=2 陡崖
        SimulFlow raiseCliff = Started(2, f =>
        {
            f.Debug.Place(P0, Forge, Coord.Parse("D5"));
            f.Debug.Place(P1, Shield, Coord.Parse("G5"), Coord.Parse("H5"));
        }, round: 4, extra: [(Builder, 1)]);

        raiseCliff.Submit(P0, Unit("E5", Builder));
        raiseCliff.SubmitRestEmpty();
        SimulRoundReport cliffReport = raiseCliff.ResolveRound();

        Assert.Contains(cliffReport.Terraforms, t => t.Applied && t.Recipe == SimulTerraformRecipe.BreachRaiseCliff && t.Op.Cell == Coord.Parse("F5"));
        Assert.Equal(TerrainData.MaxHeight, raiseCliff.Map.HeightAt(Coord.Parse("F5")));
    }

    [Fact]
    public void 双熔炉焦化草林并蒸发深水且震碎沿线栅栏()
    {
        TerrainData terrain = new(
            ImmutableDictionary<Coord, int>.Empty,
            new[] { ("D4", Surface.Forest), ("E4", Surface.DeepWater) }.ToImmutableDictionary(x => Coord.Parse(x.Item1), x => x.Item2),
            [],
            [new FenceEdge(Coord.Parse("D4"), Coord.Parse("E4"))]);

        SimulFlow flow = Started(2, round: 4, terrain: terrain, extra: [(Forge, 2)]);
        flow.Submit(P0, Unit("C4", Forge), Unit("F4", Forge));
        flow.SubmitRestEmpty();
        SimulRoundReport report = flow.ResolveRound();

        Assert.Equal(Surface.Crag, flow.Map.SurfaceAt(Coord.Parse("D4")));
        Assert.Equal(Surface.Shallows, flow.Map.SurfaceAt(Coord.Parse("E4")));
        Assert.False(flow.Map.HasFence(Coord.Parse("D4"), Coord.Parse("E4")));
        Assert.True(report.Terraforms.Count(t => t.Applied && t.Recipe == SimulTerraformRecipe.DualMagmaForge) >= 3);
    }

    [Fact]
    public void 构筑保护期第1到3回合改地范围限本方出生岛()
    {
        // Round 2：K5 在出生岛 0 边缘，公共平台 L5 有筑工；实际上前 3 回合 P0 只能落出生岛 0（K5 内），
        // 直接测试第 2 回合筑工位于 K5、已有 K6 筑工? 若在出生岛 0 东缘 K5(x=9) 筑工 + 盾卫 K6 均合法，但公共平台上的 L5 在 EditScope 外。
        // 让 P0 在 Round 2（zone 0）中 L5 有一枚己方预置盾卫（Debug），K5 落筑工：磐石工程外缘边若指向 L5（跨出出生岛 0 到 L5）应被 D5 拦截！
        SimulFlow r2 = Started(2, f =>
        {
            f.Debug.Place(P0, Shield, Coord.Parse("K6"), Coord.Parse("J5"), Coord.Parse("K7"));
            // 令 K5（岛 0 东缘）落筑工时，唯一邻接己方盾卫在 K6；若 K6 与 K5 仅有 L5 / L6 作为跨岛外缘、岛内其余全被占或已有栅栏：
        }, round: 2, terrain: new TerrainData(
            ImmutableDictionary<Coord, int>.Empty,
            ImmutableDictionary<Coord, Surface>.Empty,
            [],
            [
                new FenceEdge(Coord.Parse("K5"), Coord.Parse("K4")),
                new FenceEdge(Coord.Parse("K5"), Coord.Parse("J5")),
                new FenceEdge(Coord.Parse("K6"), Coord.Parse("J6")),
                new FenceEdge(Coord.Parse("K6"), Coord.Parse("K7")),
            ]), extra: [(Builder, 1)]);

        r2.Submit(P0, Unit("K5", Builder));
        r2.SubmitRestEmpty();
        SimulRoundReport r2Report = r2.ResolveRound();

        // K5-L5 与 K6-L6 跨越到公共平台 L 列（出生岛 0 外），第 2 回合 D5 范围拦截使两者均不触发立栅
        Assert.Empty(r2Report.Terraforms);
        Assert.False(r2.Map.HasFence(Coord.Parse("K5"), Coord.Parse("L5")));
        Assert.False(r2.Map.HasFence(Coord.Parse("K6"), Coord.Parse("L6")));

        // Round 4 起全图开放，同样拓扑立刻成功立出栅栏
        SimulFlow r4 = Started(2, f =>
        {
            f.Debug.Place(P0, Shield, Coord.Parse("K6"), Coord.Parse("J5"), Coord.Parse("K7"));
        }, round: 4, terrain: r2.Map.TerrainData, extra: [(Builder, 1)]);
        r4.Submit(P0, Unit("K5", Builder));
        r4.SubmitRestEmpty();
        SimulRoundReport r4Report = r4.ResolveRound();
        Assert.Contains(r4Report.Terraforms, t => t.Applied && t.Recipe == SimulTerraformRecipe.StoneworkFence);
    }
}
