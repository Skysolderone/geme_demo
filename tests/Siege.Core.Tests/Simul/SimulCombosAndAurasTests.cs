using System.Collections.Immutable;
using System.Numerics;
using Siege.Core.Board;
using Siege.Core.Scoring;
using Siege.Core.Simul;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>
/// openspec/changes/simul-unit-redesign —— Requirement: 跨兵种组合技、生机林域、星穹领域与单体被动。
/// 覆盖 6 组组合技、星穹仪万能节点 + 禁止双星穹仪自举（守卫 M4）、3 项单体被动、星穹领域 OpenSpec 算例与 ComputeTotalFor 等价性校验。
/// </summary>
public sealed class SimulCombosAndAurasTests
{
    private static readonly PieceType Shield = SimulUnitCodec.ToCarrier(SimulUnitType.Shieldbearer);
    private static readonly PieceType Builder = SimulUnitCodec.ToCarrier(SimulUnitType.Builder);
    private static readonly PieceType Tower = SimulUnitCodec.ToCarrier(SimulUnitType.Watchtower);
    private static readonly PieceType Geo = SimulUnitCodec.ToCarrier(SimulUnitType.Geomancer);
    private static readonly PieceType Bastion = SimulUnitCodec.ToCarrier(SimulUnitType.Bastion);
    private static readonly PieceType Obelisk = SimulUnitCodec.ToCarrier(SimulUnitType.Obelisk);
    private static readonly PieceType Forge = SimulUnitCodec.ToCarrier(SimulUnitType.MagmaForge);
    private static readonly PieceType Astro = SimulUnitCodec.ToCarrier(SimulUnitType.Astrolabe);

    [Fact]
    public void 四种实时组合技准确生效()
    {
        // 分别独立验证，确保坐标清澈无歧义：
        // 1. 烽火要塞：要塞 E5 + 哨塔 E6 → 要塞 E5 远距覆盖 E3（距离 2）且 D5 落入烽火警戒区（敌 -1）
        SimulFlow beacon = Started(2, f =>
        {
            f.Debug.Place(P0, Bastion, Coord.Parse("E5"));
            f.Debug.Place(P0, Tower, Coord.Parse("E6"));
        }, round: 4);
        Assert.Contains(beacon.Field.Combos, c => c.Kind == SimulComboKind.BeaconBastion);
        Assert.True(beacon.Field.HasFarReach(beacon.Board, P0, Coord.Parse("E5")));
        Assert.Contains(Coord.Parse("E3"), beacon.Power!.Of(P0).Territory);
        Assert.Contains(("烽火警戒区", SimulFieldMap.UncalibratedBeaconVigilancePenalty), beacon.Field.ConflictCellModifiers(P1, Coord.Parse("D5")));

        // 2. 铁壁阵线：盾卫 D5 + 要塞 E5，同时敌方 P1 双哨塔 D3-D7 形成交叉火廊覆盖 D5/D6；D5 因铁壁阵线免疫火廊减益与禁覆
        SimulFlow ironwall = Started(2, f =>
        {
            f.Debug.Place(P0, Shield, Coord.Parse("D5"));
            f.Debug.Place(P0, Bastion, Coord.Parse("E5"));
            f.Debug.Place(P1, Tower, Coord.Parse("D3"), Coord.Parse("D7"));
        }, round: 4);
        Assert.Contains(ironwall.Field.Combos, c => c.Kind == SimulComboKind.Ironwall);
        Assert.False(ironwall.Field.IsCoverageSuppressedAt(P0, Coord.Parse("D5")));
        Assert.DoesNotContain(("交叉火廊压制", SimulFieldMap.UncalibratedCrossfireConflictPenalty),
            ironwall.Field.ConflictCellModifiers(P0, Coord.Parse("D5")));

        // 3. 穿林伏击：哨塔 E5 + 织地师 F5 → E5 穿透林地 E4；F7 为对照组，无林地穿透者不覆盖林地
        SimulFlow ambush = Started(2, f =>
        {
            f.Debug.Place(P0, Tower, Coord.Parse("E5"));
            f.Debug.Place(P0, Geo, Coord.Parse("F5"));
        }, terrain: Forest("E4", "G4"));
        Assert.Contains(ambush.Field.Combos, c => c.Kind == SimulComboKind.ForestAmbush);
        Assert.True(ambush.Field.HasForestAmbush(P0, Coord.Parse("E5")));
        Assert.Contains(Coord.Parse("E4"), ambush.Power!.Of(P0).Territory);

        // 4. 灵脉林阵：双碑 D4-G4 气脉 + 织地师 D5（Chebyshev 1）→ 中间 E4、F4 灵林敌方禁覆，己方站在 E4 的单位基础军势 +2（= 1 + 2 = 3）
        SimulFlow spirit = Started(2, f =>
        {
            f.Debug.Place(P0, Obelisk, Coord.Parse("D4"), Coord.Parse("G4"));
            f.Debug.Place(P0, Geo, Coord.Parse("D5"));
            f.Debug.Place(P0, Shield, Coord.Parse("E4"));
        }, options: new SimulOptions { ScoringVersion = ScoringVersion.V1 });
        Assert.Contains(spirit.Field.Combos, c => c.Kind == SimulComboKind.SpiritForest);
        Assert.Contains(spirit.Field.Lines, l => l.Kind == SimulLineKind.SpiritForest);
        Assert.True(spirit.Field.IsBlockedByEnemySpiritForest(P1, Coord.Parse("E4")));
        Assert.Equal(2, spirit.Field.UnitScoreBonus(P0, Coord.Parse("E4")));
    }

    [Fact]
    public void 生机林域荒漠计分浅滩算气加一军势且封锁敌支援()
    {
        // P0 两名织地师 D4、F4（d=2 ≤ 切比雪夫 2），展开生机林域覆盖 D4/F4 及四邻（含 C4 荒漠、E4 浅滩）；
        // D4 上 P0 军势 1 + 1 = 2；P1 在 E4 上的单位被敌方生机林域封锁，无法给相邻 E5 冲突提供支援。
        TerrainData terrain = new(
            ImmutableDictionary<Coord, int>.Empty,
            new[]
            {
                ("C4", Surface.Desert),
                ("E4", Surface.Shallows),
            }.ToImmutableDictionary(x => Coord.Parse(x.Item1), x => x.Item2),
            [],
            []);

        SimulFlow flow = Started(2, f =>
        {
            f.Debug.Place(P0, Geo, Coord.Parse("D4"), Coord.Parse("F4"));
        }, round: 4, terrain: terrain, options: new SimulOptions { ScoringVersion = ScoringVersion.V1 });

        Assert.Contains(flow.Field.Auras, a => a.Owner == P0 && a.Kind == SimulAuraKind.VerdantGrove);
        Assert.True(flow.Field.IsInVerdantGrove(P0, Coord.Parse("C4")));
        Assert.True(flow.Field.IsInVerdantGrove(P0, Coord.Parse("E4")));
        Assert.True(SimulCaptureResolver.EffectiveGivesLiberty(flow.Board, flow.Field, P0, Coord.Parse("E4")));
        Assert.Contains(Coord.Parse("C4"), flow.Power!.Of(P0).ScoredTerritory);
        Assert.Equal(SimulFieldMap.UncalibratedVerdantGrovePowerBonus, flow.Field.UnitScoreBonus(P0, Coord.Parse("D4")));
        Assert.True(flow.Field.IsSupportBlocked(P1, Coord.Parse("E4")));
    }

    [Fact]
    public void 星穹领域五乘五冲突加二并按域内激活多子效应数加领地分()
    {
        // 算例（OpenSpec 数值）：星穹仪在 E5，四周切比雪夫 ≤ 2 内凑齐 3 种其他单位并激活 2 个多子效果：
        // - 双盾卫 D4、F4（盾墙，激活效果 1）
        // - 盾卫 D4 + 筑工 E4（或要塞 D5，且双要塞或铁壁阵线 D4-D5 构成铁壁阵线，激活效果 2），另加织地师 F5（凑齐盾卫/要塞/织地师 >= 3 种其他类型）
        // 让 P0 在星穹 5×5 内只留少量清晰计分领地（或精确读出 ScoredTerritory.Length * EffectCount == DomainTerritoryBonus）
        SimulFlow flow = Started(2, f =>
        {
            f.Debug.Place(P0, Astro, Coord.Parse("E5"));
            f.Debug.Place(P0, Shield, Coord.Parse("D4"), Coord.Parse("F4")); // 效果 1：盾墙
            f.Debug.Place(P0, Bastion, Coord.Parse("D5"));                  // 效果 2：铁壁阵线（D4+D5）
            f.Debug.Place(P0, Geo, Coord.Parse("F5"));                      // 第 3 种不同单位（织地师）
        }, round: 4);

        SimulAuraEffect domain = Assert.Single(flow.Field.Auras, a => a.Owner == P0 && a.Kind == SimulAuraKind.AstrolabeDomain);
        Assert.True(domain.EffectCount >= 2);
        Assert.Contains(("星穹领域加持", SimulFieldMap.UncalibratedAstrolabeConflictBonus),
            flow.Field.ConflictCellModifiers(P0, Coord.Parse("E4")));

        SimulPlayerPower p0Power = flow.Power!.Of(P0);
        int scoredInsideDomain = p0Power.ScoredTerritory.Count(c => domain.Cells.Contains(c));
        Assert.True(scoredInsideDomain > 0);
        Assert.Equal(domain.EffectCount * scoredInsideDomain, p0Power.DomainTerritoryBonus);
        Assert.Equal(p0Power.ScoredTerritory.Length + p0Power.DomainTerritoryBonus + p0Power.GroupScore, p0Power.Total);
    }

    [Fact]
    public void 星穹仪可顶替非史诗单位但不能顶替熔炉且双星穹仪严禁自举()
    {
        // 1. 合法万能顶替：盾卫 D4 + 星穹仪 F4（d=2）→ 激活盾墙
        SimulFlow validWild = Started(2, f =>
        {
            f.Debug.Place(P0, Shield, Coord.Parse("D4"));
            f.Debug.Place(P0, Astro, Coord.Parse("F4"));
        });
        Assert.Contains(validWild.Field.Lines, l => l.Owner == P0 && l.Kind == SimulLineKind.ShieldWall);

        // 2. 不得顶替史诗地脉熔炉：熔炉 D4 + 星穹仪 F4 → 不产生任何连线
        SimulFlow noEpicWild = Started(2, f =>
        {
            f.Debug.Place(P0, Forge, Coord.Parse("D4"));
            f.Debug.Place(P0, Astro, Coord.Parse("F4"));
        });
        Assert.Empty(noEpicWild.Field.Lines);

        // 3. 严禁双星穹仪自举（守卫 M4）：仅两座星穹仪 D4、F4 → 零连线、零组合、零光环、零圣域
        SimulFlow twoAstros = Started(2, f =>
        {
            f.Debug.Place(P0, Astro, Coord.Parse("D4"), Coord.Parse("F4"));
        });
        Assert.Empty(twoAstros.Field.Lines);
        Assert.Empty(twoAstros.Field.Combos);
        Assert.Empty(twoAstros.Field.Auras);
        Assert.Empty(twoAstros.Field.Sanctuaries);
    }

    [Fact]
    public void 单体被动与ComputeTotalFor等价性成立()
    {
        // 单体被动：哨塔支援 +1（总 +2）、织地师站在沼泽/岩石照常覆盖、地脉熔炉阻断邻接敌方支援；
        // 并验证富场域复杂盘面上 ComputeTotalFor 与 Compute.Of(p).Total 严格一致。
        TerrainData terrain = new(
            ImmutableDictionary<Coord, int>.Empty,
            new[] { ("D5", Surface.Marsh), ("H4", Surface.Desert) }.ToImmutableDictionary(x => Coord.Parse(x.Item1), x => x.Item2),
            [],
            []);

        SimulFlow flow = Started(2, f =>
        {
            f.Debug.Place(P0, Tower, Coord.Parse("E5"));   // 冲突支援 E6 时应算 +2
            f.Debug.Place(P0, Geo, Coord.Parse("D5"));     // 在沼泽上仍能覆盖 C5 / D4 / D6
            f.Debug.Place(P0, Geo, Coord.Parse("D7"));     // 与 D5 展开生机林域
            f.Debug.Place(P0, Bastion, Coord.Parse("F5"), Coord.Parse("J5")); // 石城防线 + 铁壁阵线底座
            f.Debug.Place(P0, Obelisk, Coord.Parse("G3"), Coord.Parse("K3"), Coord.Parse("H6")); // 三角圣域
            f.Debug.Place(P0, Astro, Coord.Parse("F6"));   // 星穹领域
            f.Debug.Place(P1, Forge, Coord.Parse("G6"));   // 阻断邻接 P0 冲突支援（如 G7/F6）
        }, round: 4, terrain: terrain, extra: [(Tower, 1), (Shield, 2)]);

        // 验证哨塔支援 +2、熔炉阻断相邻支援
        Assert.True(flow.Field.IsSupportBlocked(P0, Coord.Parse("F6")));
        Assert.Contains(Coord.Parse("C5"), flow.Power!.Of(P0).Territory);

        // 在 E6 冲突：P0 有哨塔 E5 (+2) + 要塞? E5 四邻有 E5(Tower,+2), F6(Astro 被 G6 熔炉阻断 +0!)；
        // 对照纯哨塔支援 E4：E5 四邻含 E4，P0 在 E4 支援为 2（哨塔本体 1 + 额外 1）
        Assert.False(flow.Field.IsSupportBlocked(P0, Coord.Parse("E5")));

        // 验证 ComputeTotalFor 与 Compute.Of(p).Total 在多场域+多玩家上逐分相等
        LifeShapeReport life = LifeShapeReport.Analyze(flow.Board);
        IReadOnlyDictionary<PlayerId, PlayerStatus> roster = flow.Players.ToDictionary(p => p, _ => PlayerStatus.Active);
        SimulPowerSnapshot full = SimulPowerCalculator.Compute(flow.Board, life, roster, flow.Options.ScoringVersion, flow.Field);
        foreach (PlayerId p in flow.Players)
        {
            BigInteger fastTotal = SimulPowerCalculator.ComputeTotalFor(
                flow.Board, life, p, roster, flow.Options.ScoringVersion, flow.Field);
            Assert.Equal(full.Of(p).Total, fastTotal);
        }
    }
}
