using System.Collections.Immutable;
using Siege.Core.Board;
using Siege.Core.Simul;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>openspec/changes/simul-unit-redesign —— 阶段 1.5：节点崩解重算场域导致连锁自绝、双碑跨地形保气与冲突只读 S0Field。</summary>
public sealed class SimulChainCaptureTests
{
    [Fact]
    public void 织地师被提走后重算场域使生机浅滩失气触发同回合连锁自绝()
    {
        var terrain = new TerrainData(
            ImmutableDictionary<Coord, int>.Empty,
            new[] { "D3" }.ToImmutableDictionary(Coord.Parse, _ => Surface.Shallows),
            [],
            []);
        GameBoard board = GameBoard.LoadUnvalidated(Map(2, terrain));

        // P0 的织地师 C3 其余方向被盘边与 P1 的 C4 封死，仅凭邻格 D3(浅滩)在 D5(另一枚 P0 织地师，距 C3 切比雪夫 2) 维持的生机林域下保留 1 口气。
        // 同时 D5 自身四邻 (C5, D6, E5, D4) 全被 P1 占据（0 气）。
        board.Place(Coord.Parse("C3"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Geomancer));
        board.Place(Coord.Parse("D5"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Geomancer));
        board.Place(Coord.Parse("C4"), P1, SimulUnitCodec.ToCarrier(SimulUnitType.Shieldbearer));
        board.Place(Coord.Parse("C5"), P1, SimulUnitCodec.ToCarrier(SimulUnitType.Shieldbearer));
        board.Place(Coord.Parse("D6"), P1, SimulUnitCodec.ToCarrier(SimulUnitType.Shieldbearer));
        board.Place(Coord.Parse("E5"), P1, SimulUnitCodec.ToCarrier(SimulUnitType.Shieldbearer));
        board.Place(Coord.Parse("D4"), P1, SimulUnitCodec.ToCarrier(SimulUnitType.Shieldbearer));
        // P1 自身有外气，不被围杀。

        (ImmutableArray<SimulCaptureStep> steps, SimulFieldMap finalField) = SimulCaptureResolver.Resolve(board, [P1, P0]);

        // 顺位 P1 先提走 D5；随后重算场域消除了生机林域，C3 失去浅滩气而在同回合孤立自绝步被立刻提走。
        Assert.Contains(steps[0].Removed, s => s.Coord == Coord.Parse("D5") && s.Owner == P0);
        Assert.Contains(steps[^1].Removed, s => s.Coord == Coord.Parse("C3") && s.Owner == P0);
        Assert.Null(steps[^1].By);
        Assert.Empty(finalField.Auras);
        Assert.Null(board[Coord.Parse("C3")].Occupant);
    }

    [Fact]
    public void 双碑气脉跨地形合并整体共享退路()
    {
        var terrain = new TerrainData(
            ImmutableDictionary<Coord, int>.Empty,
            new[] { "D3", "C4" }.ToImmutableDictionary(Coord.Parse, _ => Surface.DeepWater),
            [],
            []);
        GameBoard board = GameBoard.LoadUnvalidated(Map(2, terrain));
        // C3(角上被 D3/C4 未架桥深水彻底孤立，物理 0 气) 与 G3(d=4) 各放 1 座 P0 方尖碑；
        // G3 享有 F3/G4/H3 空草地外气，借气脉合并为同一整体后 C3 存活。
        board.Place(Coord.Parse("C3"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Obelisk));
        board.Place(Coord.Parse("G3"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Obelisk));

        SimulFieldMap field = SimulFieldMap.Compute(board);
        Group merged = Assert.Single(SimulCaptureResolver.EffectiveGroups(board, field), g => g.Owner == P0);
        Assert.Contains(Coord.Parse("C3"), merged.Stones);
        Assert.Contains(Coord.Parse("G3"), merged.Stones);
        Assert.NotEmpty(SimulCaptureResolver.EffectiveLiberties(board, field, merged));

        SimulCaptureResolver.Resolve(board, [P1, P0]);
        Assert.NotNull(board[Coord.Parse("C3")].Occupant);
        Assert.NotNull(board[Coord.Parse("G3")].Occupant);
    }

    [Fact]
    public void 冲突只读S0Field且本回合新落星穹仪不参与当前冲突加持()
    {
        // S0 无星穹领域；P0 本回合在同一回合同时于 E5(星穹仪) + 3 种单位落子，同时 P1 在 E6 落 Shieldbearer(战力 2) 与 P0 的 E6 Shieldbearer(战力 2) 冲突。
        // 由于冲突仅读 S0Field，本回合 E5 新建的星穹领域不得为 P0 本回合 E6 冲突提供 +2 加成。
        SimulFlow flow = Started(2, f =>
        {
            f.Debug.Stones(P0, "D4", "F4", "F6"); // 提前只有这 3 枚普通(盾卫)在盘上
        }, round: 4, order: [P0, P1], extra:
        [
            (SimulUnitCodec.ToCarrier(SimulUnitType.Builder), 2),
            (SimulUnitCodec.ToCarrier(SimulUnitType.Watchtower), 2),
            (SimulUnitCodec.ToCarrier(SimulUnitType.Astrolabe), 2),
        ]);

        // 本回合才临时放置 E5(Astrolabe) 与另 2 个不同类尝试组成星穹领域，同时在 C5 冲突。
        flow.Submit(
            P0,
            Unit("E5", SimulUnitCodec.ToCarrier(SimulUnitType.Astrolabe)),
            Unit("C3", SimulUnitCodec.ToCarrier(SimulUnitType.Watchtower)),
            Unit("C5", SimulUnitCodec.ToCarrier(SimulUnitType.Shieldbearer)));
        flow.Submit(P1, Unit("C5", SimulUnitCodec.ToCarrier(SimulUnitType.Shieldbearer)));
        SimulRoundReport report = flow.ResolveRound();

        SimulConflict conflict = Assert.Single(report.Conflicts);
        SimulConflictEntrant p0Entrant = conflict.Entrants.Single(e => e.Player == P0);
        Assert.DoesNotContain(p0Entrant.Steps, s => s.Label.Contains("星穹领域", StringComparison.Ordinal));
    }
}
