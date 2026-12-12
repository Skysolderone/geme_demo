using System.Collections.Immutable;
using Siege.Core.Batch;
using Siege.Core.Board;
using Siege.Core.Board.Maps;
using Siege.Core.Determinism;
using Siege.Core.Match;
using Siege.Core.Recruit;
using Siege.Core.Simul;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>openspec/changes/simul-unit-redesign —— 阶段 1.6：经典模式零回归隔离、拒绝旧手动改地指令与蓝图纯计算零副作用。</summary>
public sealed class SimulClassicIsolationTests
{
    [Fact]
    public void 经典模式开局仍为5枚普通子且权重池未被新玩法改写()
    {
        MapData map = LinkMapGenerator.Generate(1, 2);
        MatchFlow classic = MatchFlow.Create(map, new GameSeed(7), PlayersOf(2), MatchOptions.Default);
        Assert.Equal(5, classic.Hands.PrivateViewOf(P0).TotalCount);
        Assert.Equal(5, classic.Hands.PrivateViewOf(P0).CountOf(PieceType.Basic));

        var ledger = new HandLedger([P0, P1], new GameSeed(7));
        foreach (PlayerId p in PlayersOf(2))
        {
            Assert.Equal(5, ledger.PrivateViewOf(p).CountOf(PieceType.Basic));
        }

        // 默认 WeightPool 仍覆盖旧 10 种 ContentSet V2 棋子表，总和仍一致且 Basic/Chain/Sentry 未被挪用。
        ReadOnlySpan<int> pool = RecruitWeights.BaseWeightsOf(ContentSets.Default);
        Assert.Equal(Enum.GetValues<PieceType>().Length, pool.Length);
        Assert.True(pool[(int)PieceType.Chain] > 0);
        Assert.True(pool[(int)PieceType.Sentry] > 0);
    }

    [Fact]
    public void 新玩法拒绝手动携带TerrainEdit且拒绝非8种专属载体类型()
    {
        SimulFlow flow = Started(2, round: 4);
        SimulPrep prep = flow.PrepFor(P0);
        prep.Stage(new Placement(Coord.Parse("D4"), PieceType.Artisan, TerrainEdit.Fence(Coord.Parse("D4"), Coord.Parse("D5"))));
        SimulBatchCheck editCheck = prep.Check();
        Assert.False(editCheck.IsValid);
        Assert.True(editCheck.Has(SimulRejectKind.ManualEditNotAllowed));

        prep.Clear();
        prep.Stage(new Placement(Coord.Parse("D4"), PieceType.Chain));
        SimulBatchCheck unitCheck = prep.Check();
        Assert.False(unitCheck.IsValid);
        Assert.True(unitCheck.Has(SimulRejectKind.UnsupportedUnitType));
    }

    [Fact]
    public void 暂放与悬停蓝图差异纯计算无副作用且正确返回预期效果与改地()
    {
        var terrain = new TerrainData(
            ImmutableDictionary<Coord, int>.Empty,
            new[] { "D4", "E4" }.ToImmutableDictionary(Coord.Parse, _ => Surface.DeepWater),
            [],
            []);
        GameBoard s0 = GameBoard.LoadUnvalidated(Map(2, terrain));
        s0.Place(Coord.Parse("C4"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Builder));
        s0.Place(Coord.Parse("C6"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Shieldbearer));
        SimulFieldMap s0Field = SimulFieldMap.Compute(s0);

        // 悬停 F4(筑工) 与 C3(盾卫? wait C6-C3 距离 3 盾墙) → 预计激活 C4-F4 架桥 + C3-C6 盾墙，且 s0 原盘面零修改。
        SimulBlueprintDiff diff = SimulBlueprintPreview.Compute(
            s0,
            s0Field,
            P0,
            birthZone: 0,
            round: 4,
            staged: [new Placement(Coord.Parse("C3"), SimulUnitCodec.ToCarrier(SimulUnitType.Shieldbearer))],
            hover: new Placement(Coord.Parse("F4"), SimulUnitCodec.ToCarrier(SimulUnitType.Builder)));

        Assert.Contains(diff.NewLines, l => l.Kind == SimulLineKind.ShieldWall);
        Assert.Equal(2, diff.ExpectedTerraforms.Count(t => t.Recipe == SimulTerraformRecipe.DualBuilderBridge));
        Assert.Null(s0[Coord.Parse("F4")].Occupant);
        Assert.Null(s0[Coord.Parse("C3")].Occupant);
        Assert.False(s0.Map.HasBridge(Coord.Parse("D4")));
    }
}
