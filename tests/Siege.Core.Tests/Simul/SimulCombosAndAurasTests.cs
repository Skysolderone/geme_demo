using System.Collections.Immutable;
using System.Numerics;
using Siege.Core.Batch;
using Siege.Core.Board;
using Siege.Core.Scoring;
using Siege.Core.Simul;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>openspec/changes/simul-unit-redesign —— 阶段 1.4/1.5：跨兵种组合技、星穹仪万能补位与反自举、生机林域与星穹领域。</summary>
public sealed class SimulCombosAndAurasTests
{
    [Fact]
    public void 星穹仪可顶替单枚非史诗单位但双星穹仪不自举虚空连线()
    {
        GameBoard valid = GameBoard.LoadUnvalidated(Map(2));
        valid.Place(Coord.Parse("C4"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Watchtower));
        valid.Place(Coord.Parse("F4"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Astrolabe));
        SimulFieldMap validField = SimulFieldMap.Compute(valid);
        Assert.Contains(validField.Lines, l => l.Owner == P0 && l.Kind == SimulLineKind.CrossfireCorridor);

        // 反面守门：仅两枚星穹仪不得互相顶替成虚空效果。
        GameBoard voidPair = GameBoard.LoadUnvalidated(Map(2));
        voidPair.Place(Coord.Parse("C4"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Astrolabe));
        voidPair.Place(Coord.Parse("F4"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Astrolabe));
        SimulFieldMap voidField = SimulFieldMap.Compute(voidPair);
        Assert.Empty(voidField.Lines);
        Assert.Empty(voidField.Combos);
        Assert.Empty(voidField.Sanctuaries);
        Assert.Empty(voidField.Auras);
    }

    [Fact]
    public void 灵脉林阵赋予气脉连线防敌覆与己方军势加2()
    {
        GameBoard board = GameBoard.LoadUnvalidated(Map(2));
        board.Place(Coord.Parse("C4"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Obelisk));
        board.Place(Coord.Parse("G4"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Obelisk));
        board.Place(Coord.Parse("C5"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Geomancer)); // 与 C4 气边相邻
        board.Place(Coord.Parse("E4"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Shieldbearer)); // 站在气脉连线上
        board.Place(Coord.Parse("D5"), P1, SimulUnitCodec.ToCarrier(SimulUnitType.Shieldbearer)); // 敌方尝试覆盖 D4

        SimulFieldMap field = SimulFieldMap.Compute(board);
        Assert.Contains(field.Combos, c => c.Owner == P0 && c.Kind == SimulComboKind.SpiritForest);
        Assert.True(field.IsBlockedByEnemySpiritForest(P1, Coord.Parse("D4")));
        Assert.True(field.IsBlockedByEnemySpiritForest(P1, Coord.Parse("F4")));
        Assert.Equal(SimulFieldMap.UncalibratedSpiritForestPowerBonus, field.UnitScoreBonus(P0, Coord.Parse("E4")));

        SimulPowerSnapshot snap = SimulPowerCalculator.Compute(
            board,
            LifeShapeReport.Analyze(board),
            new Dictionary<PlayerId, PlayerStatus> { [P0] = PlayerStatus.Active, [P1] = PlayerStatus.Active },
            ScoringVersions.Default,
            field);
        Assert.DoesNotContain(Coord.Parse("D4"), snap.Players.Single(p => p.Player == P1).ScoredTerritory);
    }

    [Fact]
    public void 穿林伏击_烽火要塞与铁壁阵线组合技正确激活()
    {
        GameBoard board = GameBoard.LoadUnvalidated(Map(2, Forest("F5")));
        // E4(Watchtower) + E5(Geomancer) → 穿林伏击（允许 E5/E4 穿透 F5 林地）；E4 + D4(Bastion) → 烽火要塞；D4 + D5(Shieldbearer) → 铁壁阵线
        board.Place(Coord.Parse("E4"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Watchtower));
        board.Place(Coord.Parse("E5"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Geomancer));
        board.Place(Coord.Parse("D4"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Bastion));
        board.Place(Coord.Parse("D5"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Shieldbearer));
        board.Place(Coord.Parse("D3"), P1, SimulUnitCodec.ToCarrier(SimulUnitType.Shieldbearer)); // 在 D4 警戒区内

        SimulFieldMap field = SimulFieldMap.Compute(board);
        Assert.Contains(field.Combos, c => c.Kind == SimulComboKind.ForestAmbush);
        Assert.Contains(field.Combos, c => c.Kind == SimulComboKind.BeaconBastion);
        Assert.Contains(field.Combos, c => c.Kind == SimulComboKind.Ironwall);
        Assert.True(field.HasForestAmbush(P0, Coord.Parse("E5")));
        Assert.True(field.HasFarReach(board, P0, Coord.Parse("D4")));
        Assert.True(field.IsProtectedFromFarOrCliff(P0, Coord.Parse("D5")));
        Assert.Contains(field.ConflictCellModifiers(P1, Coord.Parse("D3")), m => m.Delta == SimulFieldMap.UncalibratedBeaconVigilancePenalty);

        SimulPowerSnapshot snap = SimulPowerCalculator.Compute(
            board,
            LifeShapeReport.Analyze(board),
            new Dictionary<PlayerId, PlayerStatus> { [P0] = PlayerStatus.Active, [P1] = PlayerStatus.Active },
            ScoringVersions.Default,
            field);
        Assert.Contains(Coord.Parse("F5"), snap.Players.Single(p => p.Player == P0).ScoredTerritory);
    }

    [Fact]
    public void 生机林域激活后荒漠计分_浅滩供气且阻断域内敌军支援()
    {
        var terrain = new TerrainData(
            ImmutableDictionary<Coord, int>.Empty,
            new Dictionary<Coord, Surface>
            {
                [Coord.Parse("D3")] = Surface.Desert,
                [Coord.Parse("F5")] = Surface.Shallows,
            }.ToImmutableDictionary(),
            [],
            []);
        GameBoard board = GameBoard.LoadUnvalidated(Map(2, terrain));
        board.Place(Coord.Parse("D4"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Geomancer));
        board.Place(Coord.Parse("E4"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Geomancer)); // 同整体 2 织地师展开生机林域（D4/E4/F4 及四邻 D3/F5/E5）
        board.Place(Coord.Parse("F4"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Geomancer));
        board.Place(Coord.Parse("E5"), P1, SimulUnitCodec.ToCarrier(SimulUnitType.Shieldbearer)); // 处于 P0 生机林域内

        SimulFieldMap field = SimulFieldMap.Compute(board);
        Assert.Contains(field.Auras, a => a.Owner == P0 && a.Kind == SimulAuraKind.VerdantGrove);
        Assert.True(field.IsInVerdantGrove(P0, Coord.Parse("D3")));
        Assert.True(field.IsSupportBlocked(P1, Coord.Parse("E5")));
        // F5 是浅滩，在 P0 生机林域内恢复为有效气。
        Assert.True(SimulCaptureResolver.EffectiveGivesLiberty(board, field, P0, Coord.Parse("F5")));
        Assert.False(SimulCaptureResolver.EffectiveGivesLiberty(board, field, P1, Coord.Parse("F5")));

        SimulPowerSnapshot snap = SimulPowerCalculator.Compute(
            board,
            LifeShapeReport.Analyze(board),
            new Dictionary<PlayerId, PlayerStatus> { [P0] = PlayerStatus.Active, [P1] = PlayerStatus.Active },
            ScoringVersions.Default,
            field);
        // D3 荒漠处于己方生机林域内且由 P0 独占，应计入 P0 领地分。
        Assert.Contains(Coord.Parse("D3"), snap.Players.Single(p => p.Player == P0).ScoredTerritory);
    }

    [Fact]
    public void 星穹领域集齐3种其他类型后为5x5域内计分领地按激活效果数加分()
    {
        GameBoard board = GameBoard.LoadUnvalidated(Map(2));
        // E5(4,4) 为星穹仪，5×5 为 C3..G7（X=2..6, Y=2..6）。
        board.Place(Coord.Parse("E5"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Astrolabe));
        // 在切比雪夫距离 ≤ 2 内放 3 种其他类型，并顺便凑双盾卫盾墙 + 双哨塔火廊（注意避免跨到彼此，独立放在域内两侧）。
        board.Place(Coord.Parse("C3"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Shieldbearer));
        board.Place(Coord.Parse("F3"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Shieldbearer)); // 盾墙（另有 星穹仪在 E5 也会补哨塔，实际多子效果 >= 2）
        board.Place(Coord.Parse("C7"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Watchtower));
        board.Place(Coord.Parse("G7"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Watchtower)); // 交叉火廊
        board.Place(Coord.Parse("E4"), P0, SimulUnitCodec.ToCarrier(SimulUnitType.Builder));

        SimulFieldMap field = SimulFieldMap.Compute(board);
        SimulAuraEffect domain = Assert.Single(field.Auras, a => a.Owner == P0 && a.Kind == SimulAuraKind.AstrolabeDomain);
        Assert.True(domain.EffectCount >= 2);
        Assert.Contains(field.ConflictCellModifiers(P0, Coord.Parse("E5")), m => m.Delta == SimulFieldMap.UncalibratedAstrolabeConflictBonus);

        SimulPowerSnapshot snap = SimulPowerCalculator.Compute(
            board,
            LifeShapeReport.Analyze(board),
            new Dictionary<PlayerId, PlayerStatus> { [P0] = PlayerStatus.Active, [P1] = PlayerStatus.Active },
            ScoringVersions.Default,
            field);
        SimulPlayerPower p0 = snap.Players.Single(p => p.Player == P0);
        Assert.True(p0.DomainTerritoryBonus > 0);
        Assert.Equal(new BigInteger(p0.ScoredTerritory.Length + p0.DomainTerritoryBonus) + p0.GroupScore, p0.Total);
    }
}
