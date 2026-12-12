using System.Collections.Immutable;
using Siege.Core.Board;
using Siege.Core.Simul;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>
/// openspec/changes/simul-unit-redesign —— Requirement: 动态链式围杀、S0Field 冲突隔离与蓝图零副作用。
/// 验证生机林域塌缩与双碑气脉断裂的同回合连锁断气提子（守卫 M3）、新部署同格冲突只读 S0Field，以及蓝图增量与深水悬停安全。
/// </summary>
public sealed class SimulChainCaptureTests
{
    private static readonly PieceType Shield = SimulUnitCodec.ToCarrier(SimulUnitType.Shieldbearer);
    private static readonly PieceType Tower = SimulUnitCodec.ToCarrier(SimulUnitType.Watchtower);
    private static readonly PieceType Geo = SimulUnitCodec.ToCarrier(SimulUnitType.Geomancer);
    private static readonly PieceType Obelisk = SimulUnitCodec.ToCarrier(SimulUnitType.Obelisk);
    private static readonly PieceType Builder = SimulUnitCodec.ToCarrier(SimulUnitType.Builder);
    private static readonly PieceType Bastion = SimulUnitCodec.ToCarrier(SimulUnitType.Bastion);

    [Fact]
    public void 织地师被提导致生机林域消散并引发同回合浅滩失气连锁自绝()
    {
        // 守卫 M3：
        // P1 两名织地师 D4 与 F4（Chebyshev=2）维持生机林域：
        // - D4 已被 P0（E4、D3、D5，外加本人 C4 等下回合封最后气 C4）包围，本回合 P0 落 C4 封死 D4 最后一口气。
        // - F4 四邻：E4（P0）、F3（深水未架桥）、F5（深水未架桥）、G4（空浅滩！）。
        // - P0 顺位在前：P0 在自己的围杀步提走无气的 D4 → 立刻重算 SimulFieldMap → F4 失去生机林域 →
        //   浅滩 G4 不再给 F4 算气 → F4 变为 0 气并在同回合孤立自绝步被一并提走！
        TerrainData terrain = new(
            ImmutableDictionary<Coord, int>.Empty,
            new[]
            {
                ("F3", Surface.DeepWater),
                ("F5", Surface.DeepWater),
                ("G4", Surface.Shallows),
            }.ToImmutableDictionary(x => Coord.Parse(x.Item1), x => x.Item2),
            [],
            []);

        SimulFlow flow = Started(2, f =>
        {
            f.Debug.Place(P1, Geo, Coord.Parse("D4"), Coord.Parse("F4"));
            f.Debug.Place(P0, Shield, Coord.Parse("D3"), Coord.Parse("E4"), Coord.Parse("D5"));
            // 确保 P0 的包围子全都有外气（C3 在出生岛 0 内，y=2 为有效格）
            f.Debug.Place(P0, Shield, Coord.Parse("C3"), Coord.Parse("E3"), Coord.Parse("D6"));
        }, round: 4, order: [P0, P1], terrain: terrain);

        Assert.True(flow.Field.IsInVerdantGrove(P1, Coord.Parse("G4")));

        flow.Submit(P0, Unit("C4", Shield));
        flow.SubmitRestEmpty();
        SimulRoundReport report = flow.ResolveRound();

        // P0 步先提走 D4，同回合孤立自绝步再提走 F4
        Assert.Contains(report.Captures, step => step.By == P0 && step.Removed.Any(s => s.Coord == Coord.Parse("D4")));
        Assert.Contains(report.Captures, step => step.IsIsolation && step.Removed.Any(s => s.Coord == Coord.Parse("F4")));
        Assert.Null(flow.OwnerAt("D4"));
        Assert.Null(flow.OwnerAt("F4"));
    }

    [Fact]
    public void 双碑被提后另一端同串整体不残留旧气脉()
    {
        // 双碑 D4-D7 跨未架桥深水（D5/D6）合并 P1 整体；P1 仅剩 D3 一口气（C4/E4/C7/E7/D8 全为 P0，保留外气）。
        // 本回合 P0 落 D3 堵死唯一共享气，整条跨地形合并的双碑整体同回合全提，不留残子，气脉立即消失。
        TerrainData deep = new(
            ImmutableDictionary<Coord, int>.Empty,
            new[] { ("D5", Surface.DeepWater), ("D6", Surface.DeepWater) }.ToImmutableDictionary(x => Coord.Parse(x.Item1), x => x.Item2),
            [],
            []);

        SimulFlow flow = Started(2, f =>
        {
            f.Debug.Place(P1, Obelisk, Coord.Parse("D4"), Coord.Parse("D7"));
            f.Debug.Place(P0, Shield, Coord.Parse("C4"), Coord.Parse("E4"), Coord.Parse("C7"), Coord.Parse("E7"), Coord.Parse("D8"));
        }, round: 4, order: [P0, P1], terrain: deep);

        Assert.Contains(flow.Field.Lines, l => l.Owner == P1 && l.Kind == SimulLineKind.ObeliskLeyline);

        flow.Submit(P0, Unit("D3", Shield));
        flow.SubmitRestEmpty();
        SimulRoundReport report = flow.ResolveRound();

        Assert.Contains(report.Removed, s => s.Coord == Coord.Parse("D4") && s.Owner == P1);
        Assert.Contains(report.Removed, s => s.Coord == Coord.Parse("D7") && s.Owner == P1);
        Assert.DoesNotContain(flow.Field.Lines, l => l.Owner == P1 && l.Kind == SimulLineKind.ObeliskLeyline);
    }

    [Fact]
    public void 同格冲突只读回合开始S0Field不受本回合新成型的交叉火廊影响()
    {
        // P1 在 J5 有哨塔（给 K5 +2 支援），P0 在 K4 有盾卫（给 K5 +1 支援），L5 尚未摆出。
        // 本回合 P1 跨区同时落 L5（公共平台，与 J5 成交叉火廊覆盖 K5）+ K5 盾卫(2 + 2 = 4)；
        // P0 同时落 K5 要塞(4 + 1 = 5)。由于同格冲突只读 S0Field，J5-L5 火廊 −2 压制尚未生效，P0(5) > P1(4) → P0 胜出！
        SimulFlow flow = Started(2, f =>
        {
            f.Debug.Place(P1, Tower, Coord.Parse("J5"));
            f.Debug.Place(P0, Shield, Coord.Parse("K4"));
        }, round: 4, extra: [(Tower, 1), (Bastion, 1)]);

        flow.Submit(P1, Unit("L5", Tower), Unit("K5", Shield));
        flow.Submit(P0, Unit("K5", Bastion));
        SimulRoundReport report = flow.ResolveRound();

        SimulConflict conflict = Assert.Single(report.Conflicts);
        Assert.Equal(Coord.Parse("K5"), conflict.Cell);
        Assert.Equal(P0, conflict.Winner);
        Assert.DoesNotContain(conflict.EntrantOf(P0).Steps, s => s.Label.Contains("交叉火廊"));
    }

    [Fact]
    public void 蓝图推演零副作用只报增量场域与预期改地且深水悬停安全()
    {
        TerrainData terrain = new(
            ImmutableDictionary<Coord, int>.Empty,
            new[] { ("D5", Surface.DeepWater), ("E5", Surface.DeepWater) }.ToImmutableDictionary(x => Coord.Parse(x.Item1), x => x.Item2),
            [],
            []);

        // S0 上已有 D4-F4 盾墙，避免蓝图把旧盾墙误算作 NewLines
        SimulFlow flow = Started(2, f =>
        {
            f.Debug.Place(P0, Shield, Coord.Parse("D4"), Coord.Parse("F4"));
            f.Debug.Place(P0, Builder, Coord.Parse("C5"));
        }, round: 4, terrain: terrain, extra: [(Builder, 2), (Shield, 2)]);

        string beforeBoard = flow.Board.Serialize();
        int beforeLineCount = flow.Field.Lines.Length;

        SimulPrep prep = flow.PrepFor(P0);
        prep.Stage(Unit("H4", Shield));

        // 悬停 F5 筑工 → 预计与 C5 触发双筑工永久架桥 D5/E5，同时蓝图里不含已有的 D4-F4 旧盾墙
        SimulBlueprintDiff diff = flow.PreviewBlueprint(P0, Unit("F5", Builder));
        Assert.Equal(beforeBoard, flow.Board.Serialize());
        Assert.Equal(beforeLineCount, flow.Field.Lines.Length);
        Assert.Equal(2, diff.ExpectedTerraforms.Count(t => t.Recipe == SimulTerraformRecipe.DualBuilderBridge));
        Assert.DoesNotContain(diff.NewLines, l => l.Start == Coord.Parse("D4") && l.End == Coord.Parse("F4"));

        // 悬停在未架桥深水 D5 上必须安全不抛异常，且不改变正式盘面
        SimulBlueprintDiff waterHover = flow.PreviewBlueprint(P0, Unit("D5", Builder));
        Assert.Empty(waterHover.ExpectedTerraforms);
        Assert.Equal(beforeBoard, flow.Board.Serialize());
    }
}
