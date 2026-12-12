using System.Numerics;
using Siege.Core.Batch;
using Siege.Core.Board;
using Siege.Core.Board.Maps;
using Siege.Core.Match;
using Siege.Core.Recruit;
using Siege.Core.Scoring;
using Siege.Core.Simul;

namespace Siege.Core.Tests.Simul;

/// <summary>
/// 验证新玩法 8 单位与多子重设计对经典模式（MatchFlow / RecruitWeights / PowerCalculator / TerrainWriter）100% 零侵入。
/// </summary>
public sealed class SimulClassicIsolationTests
{
    [Fact]
    public void 经典模式开局手牌权重表与地形改写均未受新玩法影响()
    {
        MapData map = MapCatalog.Resolve("link:1:2");
        var players = new[] { TestMaps.P0, TestMaps.P1 };
        MatchFlow classic = MatchFlow.Create(map, TestMaps.Seed, players);

        HandPrivateView hand = classic.Hands.PrivateViewOf(TestMaps.P0);
        Assert.Equal(5, hand.TotalCount);
        Assert.Equal(5, hand.CountOf(PieceType.Basic));
        Assert.Equal(0, hand.CountOf(PieceType.Artisan));

        // RecruitWeights 经典 10 子权重与总数不变
        Assert.Equal(10, RecruitWeights.Order.Length);
        Assert.Equal(40, RecruitWeights.BaseWeightOf(PieceType.Basic));
        Assert.Equal(20, RecruitWeights.BaseWeightOf(PieceType.Fortress));
        Assert.Equal(10, RecruitWeights.BaseWeightOf(PieceType.Artisan));
        Assert.Equal(8, RecruitWeights.BaseWeightOf(PieceType.Chain));
        Assert.Equal(8, RecruitWeights.BaseWeightOf(PieceType.Sentry));

        // 经典 PowerCalculator 仍然按旧倍增子/连珠子规则计算
        GameBoard board = TestMaps.Blank(size: 9)
            .Place("C3", TestMaps.P0, PieceType.Line)
            .Place("D3", TestMaps.P0, PieceType.Line)
            .Place("E3", TestMaps.P0, PieceType.Multiplier);
        PlayerPower p0 = PowerCalculator.Compute(board).Of(TestMaps.P0);
        Assert.Equal(2, p0.Groups[0].LineBonus);
        Assert.Equal(1, p0.Groups[0].MultiplierCount);
        Assert.True(p0.Total > BigInteger.Zero);

        // 经典 TerrainWriter.Apply 仍正常工作
        TerrainData edited = TerrainWriter.Apply(TerrainData.Flat, TerrainEdit.Fence(Coord.Parse("C3"), Coord.Parse("C4")));
        Assert.True(edited.HasFence(Coord.Parse("C3"), Coord.Parse("C4")));
    }
}
