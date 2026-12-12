using Siege.Core.Batch;
using Siege.Core.Board;
using Siege.Core.Recruit;
using Siege.Core.Simul;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>
/// openspec/changes/simul-unit-redesign —— Requirement: 新玩法八单位与征募池（D1 / D3 / D6）。
/// 验证 8 单位目录、权重总和 100、开局手牌 盾卫×3 + 筑工×2、视觉载体编解码与手工改地/非专属棋种拦截。
/// </summary>
public sealed class SimulUnitsAndPoolTests
{
    [Fact]
    public void 八单位目录与未校准数值符合设计()
    {
        Assert.Equal(8, SimulUnitCatalog.Order.Length);
        int[] weights = SimulUnitCatalog.SamplingTable();
        Assert.Equal(8, weights.Length);
        Assert.Equal(100 * RecruitWeights.SamplingScale, weights.Sum());

        int[] expectedWeights = [26, 24, 14, 14, 8, 8, 3, 3];
        int[] expectedConflict = [2, 1, 2, 1, 4, 1, 3, 2];
        int[] expectedScore = [1, 1, 1, 1, 4, 1, 2, 2];
        for (int i = 0; i < 8; i++)
        {
            SimulUnitType unit = SimulUnitCatalog.Order[i];
            Assert.Equal(expectedWeights[i], SimulUnitCatalog.WeightOf(unit));
            Assert.Equal(expectedWeights[i] * RecruitWeights.SamplingScale, weights[i]);
            Assert.Equal(expectedConflict[i], SimulUnitCatalog.BaseConflictPower(unit));
            Assert.Equal(expectedScore[i], SimulUnitCatalog.BaseScorePower(unit));
        }

        Assert.Equal(SimulUnitCategory.Unit, SimulUnitCatalog.CategoryOf(SimulUnitType.Shieldbearer));
        Assert.Equal(SimulUnitCategory.Unit, SimulUnitCatalog.CategoryOf(SimulUnitType.Builder));
        Assert.Equal(SimulUnitCategory.Unit, SimulUnitCatalog.CategoryOf(SimulUnitType.Geomancer));
        Assert.Equal(SimulUnitCategory.Building, SimulUnitCatalog.CategoryOf(SimulUnitType.Watchtower));
        Assert.Equal(SimulUnitCategory.Building, SimulUnitCatalog.CategoryOf(SimulUnitType.Bastion));
        Assert.Equal(SimulUnitCategory.Building, SimulUnitCatalog.CategoryOf(SimulUnitType.Obelisk));
        Assert.Equal(SimulUnitCategory.Building, SimulUnitCatalog.CategoryOf(SimulUnitType.MagmaForge));
        Assert.Equal(SimulUnitCategory.Building, SimulUnitCatalog.CategoryOf(SimulUnitType.Astrolabe));
    }

    [Fact]
    public void 新玩法开局手牌严格为盾卫三加筑工二()
    {
        SimulFlow flow = SimulFlow.CreateUnvalidated(Map(2), Seed, PlayersOf(2));
        flow.PlantPrototype();

        HandPrivateView hand = flow.Hands.PrivateViewOf(P0);
        Assert.Equal(5, hand.TotalCount);
        Assert.Equal(3, hand.CountOf(SimulUnitCodec.ToCarrier(SimulUnitType.Shieldbearer)));
        Assert.Equal(2, hand.CountOf(SimulUnitCodec.ToCarrier(SimulUnitType.Builder)));
        Assert.All(SimulUnitCatalog.Order.Skip(2), u => Assert.Equal(0, hand.CountOf(SimulUnitCodec.ToCarrier(u))));
    }

    [Fact]
    public void 载体编解码一一映射且拒绝经典独占棋种()
    {
        var carriers = new HashSet<PieceType>();
        foreach (SimulUnitType unit in SimulUnitCatalog.Order)
        {
            PieceType carrier = SimulUnitCodec.ToCarrier(unit);
            Assert.True(carriers.Add(carrier));
            Assert.True(SimulUnitCodec.IsValidCarrier(carrier));
            Assert.True(SimulUnitCodec.TryFromCarrier(carrier, out SimulUnitType roundTrip));
            Assert.Equal(unit, roundTrip);
            Assert.Equal(unit, SimulUnitCodec.FromCarrier(carrier));
        }

        Assert.False(SimulUnitCodec.IsValidCarrier(PieceType.Chain));
        Assert.False(SimulUnitCodec.IsValidCarrier(PieceType.Sentry));
        Assert.False(SimulUnitCodec.TryFromCarrier(PieceType.Chain, out _));
        Assert.False(SimulUnitCodec.TryFromCarrier(PieceType.Sentry, out _));
        Assert.Throws<SiegeRuleException>(() => SimulUnitCodec.FromCarrier(PieceType.Chain));
        Assert.Throws<SiegeRuleException>(() => SimulUnitCodec.FromCarrier(PieceType.Sentry));
    }

    [Fact]
    public void 批次校验拒绝旧棋种与手工地形改造()
    {
        SimulFlow flow = Started(2, extra: [(PieceType.Chain, 1), (PieceType.Sentry, 1), (PieceType.Artisan, 1)]);
        SimulPrep prep = flow.PrepFor(P0);

        prep.Stage(new Placement(Coord.Parse("D4"), PieceType.Chain));
        SimulBatchCheck chainCheck = prep.Check();
        Assert.False(chainCheck.IsValid);
        Assert.True(chainCheck.Has(SimulRejectKind.UnsupportedUnitType));

        prep.Clear();
        prep.Stage(new Placement(Coord.Parse("D4"), PieceType.Sentry));
        Assert.True(prep.Check().Has(SimulRejectKind.UnsupportedUnitType));

        prep.Clear();
        prep.Stage(new Placement(Coord.Parse("D4"), PieceType.Artisan, TerrainEdit.Fence(Coord.Parse("D4"), Coord.Parse("D5"))));
        SimulBatchCheck editCheck = prep.Check();
        Assert.False(editCheck.IsValid);
        Assert.True(editCheck.Has(SimulRejectKind.ManualEditNotAllowed));
    }
}
