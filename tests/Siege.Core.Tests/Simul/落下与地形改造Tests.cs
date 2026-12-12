using System.Collections.Immutable;
using Siege.Core.Board;
using Siege.Core.Simul;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>openspec/specs/simultaneous-round —— Requirement: 落下与地形改造（v0.1 §8.4；K2；simul-unit-redesign D3 / D5）。</summary>
public sealed class 落下与地形改造Tests
{
    private static TerrainData DeepWaterD4E4() => new(
        ImmutableDictionary<Coord, int>.Empty,
        new[] { "D4", "E4" }.ToImmutableDictionary(Coord.Parse, _ => Surface.DeepWater),
        [],
        []);

    [Fact]
    public void 冲突落败导致多子工程未成型()
    {
        // P0 打算 C4 与 F4 双筑工直连给 D4/E4 架桥；但 F4 上 P1 在 F5/G4 有支援以盾卫 2+2=4 战胜 P0 筑工(1)。仅 C4 落盘，未成双筑工直连，D4/E4 保持未架桥深水。
        SimulFlow flow = Started(2, f =>
        {
            f.Debug.Stones(P1, "F5", "G4");
        }, round: 4, order: [P0, P1], terrain: DeepWaterD4E4(), extra: [(PieceType.Artisan, 2)]);

        flow.Submit(P0, Unit("C4", PieceType.Artisan), Unit("F4", PieceType.Artisan));
        flow.Submit(P1, "F4");
        SimulRoundReport report = flow.ResolveRound();

        Assert.Equal(P1, Assert.Single(report.Conflicts).Winner);
        Assert.Empty(report.Terraforms);
        Assert.True(flow.Map.TerrainData.IsUnbridgedDeepWater(Coord.Parse("D4")));
        Assert.True(flow.Map.TerrainData.IsUnbridgedDeepWater(Coord.Parse("E4")));
        Assert.Equal(20, flow.HandCount(P0)); // 20 + 2 筑工 - 2 支出（C4 照常保留，F4 落败照样扣牌）
    }

    [Fact]
    public void 冲突胜出触发多子永久架桥()
    {
        // P0 在 F4 四邻有己方支援 2+2（以筑工 1 + 2 = 3 胜过 P1 筑工 1），双筑工 C4 与 F4 均落盘并永久架通 D4/E4 木桥。
        SimulFlow flow = Started(2, f =>
        {
            f.Debug.Stones(P0, "F5", "G4");
        }, round: 4, order: [P0, P1], terrain: DeepWaterD4E4(), extra: [(PieceType.Artisan, 2)]);

        flow.Submit(P0, Unit("C4", PieceType.Artisan), Unit("F4", PieceType.Artisan));
        flow.Submit(P1, Unit("F4", PieceType.Artisan));
        SimulRoundReport report = flow.ResolveRound();

        Assert.Equal(P0, Assert.Single(report.Conflicts).Winner);
        Assert.Equal(2, report.Terraforms.Count(t => t.Applied && t.Recipe == SimulTerraformRecipe.DualBuilderBridge));
        Assert.True(flow.Map.HasBridge(Coord.Parse("D4")));
        Assert.True(flow.Map.HasBridge(Coord.Parse("E4")));
    }

    [Fact]
    public void 同目标永久改地顺位靠前者生效()
    {
        // 顺位 P1、P0：S0 上 P1 在 D5 有盾卫、P0 在 E5 有盾卫；本回合 P1 在 D4 落筑工，P0 在 E6 落筑工。
        // 对 P1(D4, D5) 而言外缘指向 E5(敌占最高优先级) 的边 D5-E5；对 P0(E5, E6) 而言外缘指向 D5(敌占最高优先级) 的边也是 D5-E5。
        // 顺位 P1 先声明 D5-E5 并生效，P0 指向同一条边记为 DuplicateTarget 作废，双方单位照常留在盘面。
        SimulFlow flow = Started(2, f =>
        {
            f.Debug.Stones(P1, "D5", "C5", "D6");   // 给 P1 的 D5 与 D4 留足气，避免围杀
            f.Debug.Stones(P0, "E5", "F5", "F6");   // E4 留空，使 P1 与 P0 的磐石工程都优先指向唯一敌占外缘边 D5-E5
        }, order: [P1, P0], extra: [(PieceType.Artisan, 1)]);
        // 注：在 Started(..., extra: [(Artisan, 1)]) 里 P0/P1 都会发到 1 个 Artisan（Debug.SeedHand 对全员生效）
        flow.Submit(P1, Unit("D4", PieceType.Artisan));
        flow.Submit(P0, Unit("E6", PieceType.Artisan));
        SimulRoundReport report = flow.ResolveRound();

        Assert.Empty(report.Conflicts);
        Assert.Equal(2, report.Landed.Length);
        var expectedEdge = new FenceEdge(Coord.Parse("D5"), Coord.Parse("E5"));
        Assert.Contains(report.Terraforms, t => t.Player == P1 && t.Applied && t.Op.Edge == expectedEdge);
        Assert.Contains(report.Terraforms, t => t.Player == P0 && t.VoidReason == SimulEditVoidReason.DuplicateTarget && t.Op.Edge == expectedEdge);
        Assert.True(flow.Map.HasFence(Coord.Parse("D5"), Coord.Parse("E5")));
        Assert.Equal(P1, flow.OwnerAt("D4"));
        Assert.Equal(P0, flow.OwnerAt("E6"));
    }
}
