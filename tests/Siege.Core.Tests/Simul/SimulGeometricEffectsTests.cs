using System.Collections.Immutable;
using System.Numerics;
using Siege.Core.Batch;
using Siege.Core.Board;
using Siege.Core.Scoring;
using Siege.Core.Simul;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>openspec/changes/simul-unit-redesign —— 阶段 1.4/1.5：空间几何联动地图效果与三角圣域整数计算。</summary>
public sealed class SimulGeometricEffectsTests
{
    [Fact]
    public void 盾墙单向切断敌方气边且不阻断己方连通与呼吸()
    {
        GameBoard board = GameBoard.LoadUnvalidated(Map(2));
        // P0 盾卫在 C4(2,3) 与 F4(5,3)，d=3，形成 D4-F4 线段盾墙。
        board.Place(Coord.Parse("C4"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Shieldbearer));
        board.Place(Coord.Parse("F4"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Shieldbearer));
        // P1 单位放在 D5(3,4)，C5/D6/E5 全被 P0 占住，只剩南面隔着盾墙的 D4(3,3) 空着；
        // D4 的同方向另一侧放 P0 单位与己方验证己方畅通，而 P1 在 D5 跨越 D5-D4 的气边应被切断。
        board.Place(Coord.Parse("C5"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Bastion));
        board.Place(Coord.Parse("D6"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Bastion));
        board.Place(Coord.Parse("E5"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Bastion));
        board.Place(Coord.Parse("D5"), P1, SimulUnitCodec.ToCarrier(SimulUnitType.Builder));

        SimulFieldMap field = SimulFieldMap.Compute(board);
        Assert.Contains(field.Lines, l => l.Owner == P0 && l.Kind == SimulLineKind.ShieldWall);
        Assert.True(field.IsShieldWallBlockedFor(P1, Coord.Parse("D5"), Coord.Parse("D4")));
        Assert.False(field.IsShieldWallBlockedFor(P0, Coord.Parse("D5"), Coord.Parse("D4")));

        Group p1Group = Assert.Single(SimulCaptureResolver.EffectiveGroups(board, field), g => g.Owner == P1);
        Assert.Empty(SimulCaptureResolver.EffectiveLiberties(board, field, p1Group));
    }

    [Fact]
    public void 交叉火廊压制敌方冲突并赋予额外覆盖与禁用敌覆_高脊阻断时失效()
    {
        GameBoard open = GameBoard.LoadUnvalidated(Map(2));
        open.Place(Coord.Parse("C4"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Watchtower));
        open.Place(Coord.Parse("G4"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Watchtower)); // d=4
        open.Place(Coord.Parse("E4"), P1, SimulUnitCodec.ToCarrier(SimulUnitType.Shieldbearer));

        SimulFieldMap field = SimulFieldMap.Compute(open);
        Assert.Contains(field.Lines, l => l.Owner == P0 && l.Kind == SimulLineKind.CrossfireCorridor);
        Assert.True(field.IsCoverageSuppressedAt(P1, Coord.Parse("E4")));
        var mods = field.ConflictCellModifiers(P1, Coord.Parse("E4"));
        Assert.Contains(mods, m => m.Delta == SimulFieldMap.UncalibratedCrossfireConflictPenalty);

        SimulPowerSnapshot snap = SimulPowerCalculator.Compute(
            open,
            LifeShapeReport.Analyze(open),
            new Dictionary<PlayerId, PlayerStatus> { [P0] = PlayerStatus.Active, [P1] = PlayerStatus.Active },
            ScoringVersions.Default,
            field);
        // P1 处于火廊内丧失覆盖能力，E3/E5 不被 P1 覆盖。
        Assert.DoesNotContain(Coord.Parse("E3"), snap.Players.Single(p => p.Player == P1).ScoredTerritory);

        // 在中间 D4 放入 h=2 山脊（严格高于两端 h=0 + 1）→ 遮挡火廊不激活。
        var highRidge = new TerrainData(
            new Dictionary<Coord, int> { [Coord.Parse("D4")] = 2 }.ToImmutableDictionary(),
            ImmutableDictionary<Coord, Surface>.Empty,
            [],
            []);
        GameBoard blocked = GameBoard.LoadUnvalidated(Map(2, highRidge));
        blocked.Place(Coord.Parse("C4"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Watchtower));
        blocked.Place(Coord.Parse("G4"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Watchtower));
        Assert.DoesNotContain(SimulFieldMap.Compute(blocked).Lines, l => l.Kind == SimulLineKind.CrossfireCorridor);
    }

    [Fact]
    public void 石城防线中间格独占且整条防线免疫远距与跨崖压制()
    {
        var elevated = new TerrainData(
            new Dictionary<Coord, int> { [Coord.Parse("E5")] = 2 }.ToImmutableDictionary(),
            ImmutableDictionary<Coord, Surface>.Empty,
            [],
            []);
        GameBoard board = GameBoard.LoadUnvalidated(Map(2, elevated));
        board.Place(Coord.Parse("C4"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Bastion));
        board.Place(Coord.Parse("F4"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Bastion)); // D4/E4 归石城防线
        // P1 高台上的哨塔从 E5(h=2) 试图跨崖并远距覆盖 E4 与 C4(防线节点)。
        board.Place(Coord.Parse("E5"), P1, SimulUnitCodec.ToCarrier(SimulUnitType.Watchtower));

        SimulFieldMap field = SimulFieldMap.Compute(board);
        Assert.Contains(field.Lines, l => l.Owner == P0 && l.Kind == SimulLineKind.BastionLine);
        Assert.True(field.IsProtectedFromFarOrCliff(P0, Coord.Parse("C4")));
        Assert.True(field.IsProtectedFromFarOrCliff(P0, Coord.Parse("D4")));
        Assert.True(field.IsProtectedFromFarOrCliff(P0, Coord.Parse("E4")));
        Assert.True(field.BastionClaimedCells(P0).Contains(Coord.Parse("D4")));
    }

    [Fact]
    public void 三碑三角圣域按纯整数叉积计分且不叠乘倍率()
    {
        GameBoard board = GameBoard.LoadUnvalidated(Map(2));
        // 规格算例：C3(2,2), G3(6,2), E7(4,6)，外加第 4 座方尖碑 G7(6,6) 形成重叠的第二个三角圣域 (G3, E7, G7 / C3, G3, G7)。
        board.Place(Coord.Parse("C3"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Obelisk));
        board.Place(Coord.Parse("G3"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Obelisk));
        board.Place(Coord.Parse("E7"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Obelisk));
        board.Place(Coord.Parse("G7"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Obelisk));
        // E4(4,3) 与 E5(4,4) 两枚基础军势 1 单位，构成独立整体（均处于 C3-G3-E7 与 overlapping triangle 内）。
        board.Place(Coord.Parse("E4"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Builder));
        board.Place(Coord.Parse("E5"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Builder));

        SimulFieldMap field = SimulFieldMap.Compute(board);
        Assert.True(field.Sanctuaries.Count(s => s.Owner == P0) >= 2);
        Assert.True(field.IsInSanctuary(P0, Coord.Parse("E4")));
        Assert.True(field.IsInSanctuary(P0, Coord.Parse("E5")));

        SimulPowerSnapshot snap = SimulPowerCalculator.Compute(
            board,
            LifeShapeReport.Analyze(board),
            new Dictionary<PlayerId, PlayerStatus> { [P0] = PlayerStatus.Active, [P1] = PlayerStatus.Active },
            ScoringVersions.Default,
            field);

        GroupPower groupPower = snap.Base.Of(P0).Groups.Single(g => g.Stones.Contains(Coord.Parse("E4")));
        // 不叠乘 ×2.25（仍只算 1 次指数 +1 → ⌊(1 + 1) × 3 / 2⌋ = 3）。
        Assert.Equal(1, groupPower.RelicExponent);
        Assert.Equal(new BigInteger(3), groupPower.Power);
    }
}
