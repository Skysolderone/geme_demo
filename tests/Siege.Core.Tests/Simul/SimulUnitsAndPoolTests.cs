using Siege.Core.Batch;
using Siege.Core.Board;
using Siege.Core.Determinism;
using Siege.Core.Recruit;
using Siege.Core.Simul;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>openspec/changes/simul-unit-redesign —— 阶段 1.2：8 单位目录、品质映射、载体强校验与权重开局手牌。</summary>
public sealed class SimulUnitsAndPoolTests
{
    [Fact]
    public void 八单位权重总和100且属性与载体双向强校验()
    {
        Assert.Equal(8, SimulUnitCatalog.Order.Length);
        Assert.Equal(100, SimulUnitCatalog.Order.Sum(SimulUnitCatalog.WeightOf));
        Assert.Equal(
            [26, 24, 14, 14, 8, 8, 3, 3],
            [.. SimulUnitCatalog.Order.Select(SimulUnitCatalog.WeightOf)]);

        // 全部 8 个单位经载体双向映射保持唯一一一对应，无冲突与遗漏。
        var carriers = SimulUnitCatalog.Order.Select(SimulUnitCodec.ToCarrier).ToArray();
        Assert.Equal(8, carriers.Distinct().Count());
        foreach (SimulUnitType unit in SimulUnitCatalog.Order)
        {
            PieceType carrier = SimulUnitCodec.ToCarrier(unit);
            Assert.Equal(unit, SimulUnitCodec.FromCarrier(carrier));
            Assert.False(string.IsNullOrWhiteSpace(SimulUnitCatalog.DisplayName(unit)));
        }

        // 未映射到新玩法 8 单位的旧棋子类型（Chain / Sentry）强制抛 SiegeRuleException。
        Assert.False(SimulUnitCodec.IsValidCarrier(PieceType.Chain));
        Assert.False(SimulUnitCodec.IsValidCarrier(PieceType.Sentry));
        Assert.Throws<SiegeRuleException>(() => SimulUnitCodec.FromCarrier(PieceType.Chain));
        Assert.Throws<SiegeRuleException>(() => SimulUnitCodec.FromCarrier(PieceType.Sentry));

        // 品质档位 × 2 与基础数值核对。
        Assert.Equal(SimulUnitRarity.Common, SimulUnitCatalog.RarityOf(SimulUnitType.Shieldbearer));
        Assert.Equal(SimulUnitRarity.Common, SimulUnitCatalog.RarityOf(SimulUnitType.Builder));
        Assert.Equal(SimulUnitRarity.Uncommon, SimulUnitCatalog.RarityOf(SimulUnitType.Watchtower));
        Assert.Equal(SimulUnitRarity.Uncommon, SimulUnitCatalog.RarityOf(SimulUnitType.Geomancer));
        Assert.Equal(SimulUnitRarity.Rare, SimulUnitCatalog.RarityOf(SimulUnitType.Bastion));
        Assert.Equal(SimulUnitRarity.Rare, SimulUnitCatalog.RarityOf(SimulUnitType.Obelisk));
        Assert.Equal(SimulUnitRarity.Epic, SimulUnitCatalog.RarityOf(SimulUnitType.MagmaForge));
        Assert.Equal(SimulUnitRarity.Epic, SimulUnitCatalog.RarityOf(SimulUnitType.Astrolabe));
        Assert.Equal(4, SimulUnitCatalog.BaseConflictPower(SimulUnitType.Bastion));
        Assert.Equal(4, SimulUnitCatalog.BaseScorePower(SimulUnitType.Bastion));
    }

    [Fact]
    public void 新玩法开局手牌为盾卫3与筑工2_且征募池仅含八种新玩法载体()
    {
        SimulFlow simul = SimulFlow.CreateUnvalidated(Map(2), Seed, PlayersOf(2));
        simul.PlantPrototype();

        foreach (PlayerId player in PlayersOf(2))
        {
            HandPrivateView hand = simul.Hands.PrivateViewOf(player);
            Assert.Equal(5, hand.TotalCount);
            Assert.Equal(3, hand.CountOf(SimulUnitCodec.ToCarrier(SimulUnitType.Shieldbearer)));
            Assert.Equal(2, hand.CountOf(SimulUnitCodec.ToCarrier(SimulUnitType.Builder)));
            Assert.Equal(0, hand.CountOf(PieceType.Chain));
            Assert.Equal(0, hand.CountOf(PieceType.Sentry));
        }

        // 征募候选仅出自 8 种合法载体，不产出经典专属类型 Chain / Sentry；每轮各落 1 枚避免 NoDeployRound 提前终局。
        for (int round = 1; round <= 4 && simul.Phase == SimulPhase.InProgress; round++)
        {
            foreach (PlayerId p in PlayersOf(2))
            {
                SimulPrep prep = simul.PrepFor(p);
                RecruitPanelView panel = prep.HandPhase == TurnPhase.Recruit ? prep.Panel() : prep.EnterRecruit();
                Assert.All(panel.Candidates, c => Assert.True(SimulUnitCodec.IsValidCarrier(c.Type)));
                prep.Pick(0);
                Coord[] cells = [.. prep.DeployableCells()];
                if (cells.Length > (int)p.Value)
                {
                    PieceType held = simul.Hands.PrivateViewOf(p).Types.First();
                    prep.Stage(cells[p.Value == 0 ? 0 : cells.Length - 1], held);
                }

                Assert.True(prep.Submit().IsValid);
            }

            simul.ResolveRound();
        }
    }
}
