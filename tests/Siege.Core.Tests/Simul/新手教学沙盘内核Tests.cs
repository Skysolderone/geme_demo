using System.Collections.Immutable;
using Siege.Core.Batch;
using Siege.Core.Board;
using Siege.Core.Board.Maps;
using Siege.Core.Recruit;
using Siege.Core.Simul;

namespace Siege.Core.Tests.Simul;

/// <summary>
/// 新玩法教学沙盘（12-18-simul-tutorial）Core 内核验证：
/// 固定座位/手牌/预置棋子/盲盒候选、第 2 关确定性冲突零掷骰、第 3 关确定性 2 子围杀提子与势力提升、非法参数响亮拒绝。
/// </summary>
public class 新手教学沙盘内核Tests
{
    private static readonly PlayerId P0 = new(0);
    private static readonly PlayerId P1 = new(1);

    private static PieceType Unit(SimulUnitType unit) => SimulUnitCodec.ToCarrier(unit);

    private static SimulTutorialSetup Lesson1() => new(
        MapCatalog.DefaultId[..^1] + "2",
        Seed: 10001UL,
        Seats: [(P0, 0), (P1, 1)],
        StartRound: 1,
        StartOrder: [P0, P1],
        InitialStones: [],
        InitialHands:
        [
            new(P0, [(Unit(SimulUnitType.Shieldbearer), 2), (Unit(SimulUnitType.Builder), 1)]),
            new(P1, [(Unit(SimulUnitType.Shieldbearer), 3), (Unit(SimulUnitType.Builder), 2)]),
        ],
        RecruitOffers:
        [
            new(P0, [Unit(SimulUnitType.Shieldbearer), Unit(SimulUnitType.Watchtower), Unit(SimulUnitType.Builder), Unit(SimulUnitType.Shieldbearer), Unit(SimulUnitType.Bastion)]),
        ]);

    private static SimulTutorialSetup Lesson2() => new(
        "link:1:2",
        Seed: 10002UL,
        Seats: [(P0, 0), (P1, 1)],
        StartRound: 4,
        StartOrder: [P0, P1],
        InitialStones:
        [
            new(P0, Coord.Parse("N6"), Unit(SimulUnitType.Shieldbearer)),
            new(P0, Coord.Parse("O7"), Unit(SimulUnitType.Shieldbearer)),
            new(P1, Coord.Parse("P6"), Unit(SimulUnitType.Builder)),
            new(P1, Coord.Parse("V9"), Unit(SimulUnitType.Shieldbearer)),
        ],
        InitialHands:
        [
            new(P0, [(Unit(SimulUnitType.Bastion), 1), (Unit(SimulUnitType.Shieldbearer), 2)]),
            new(P1, [(Unit(SimulUnitType.Builder), 2)]),
        ],
        RecruitOffers: []);

    private static SimulTutorialSetup Lesson3() => new(
        "link:1:2",
        Seed: 10003UL,
        Seats: [(P0, 0), (P1, 1)],
        StartRound: 4,
        StartOrder: [P0, P1],
        InitialStones:
        [
            new(P1, Coord.Parse("O5"), Unit(SimulUnitType.Shieldbearer)),
            new(P1, Coord.Parse("O6"), Unit(SimulUnitType.Builder)),
            new(P1, Coord.Parse("V9"), Unit(SimulUnitType.Shieldbearer)),
            new(P0, Coord.Parse("N5"), Unit(SimulUnitType.Builder)),
            new(P0, Coord.Parse("N6"), Unit(SimulUnitType.Shieldbearer)),
            new(P0, Coord.Parse("P5"), Unit(SimulUnitType.Shieldbearer)),
            new(P0, Coord.Parse("P6"), Unit(SimulUnitType.Builder)),
        ],
        InitialHands:
        [
            new(P0, [(Unit(SimulUnitType.Shieldbearer), 2), (Unit(SimulUnitType.Watchtower), 1)]),
            new(P1, [(Unit(SimulUnitType.Builder), 2)]),
        ],
        RecruitOffers: []);

    [Fact]
    public void 第1关_固定盲盒候选与隔格落子结算()
    {
        MapData map = MapCatalog.Resolve("link:1:2");
        SimulTutorialSetup setup = Lesson1();
        SimulFlow flow = SimulFlow.CreateTutorial(map, setup);

        Assert.Equal(SimulPhase.InProgress, flow.Phase);
        Assert.Equal(1, flow.Round);
        Assert.Equal([P0, P1], flow.Order);
        Assert.Null(flow.Relics().Forecast);
        Assert.Empty(flow.Relics().OnMap);

        SimulPrep p0 = flow.PrepFor(P0);
        RecruitPanelView panel = p0.EnterRecruit();
        PieceType[] expectedOffer =
        [
            Unit(SimulUnitType.Shieldbearer),
            Unit(SimulUnitType.Watchtower),
            Unit(SimulUnitType.Builder),
            Unit(SimulUnitType.Shieldbearer),
            Unit(SimulUnitType.Bastion),
        ];
        Assert.Equal(expectedOffer, panel.Candidates.Select(c => c.Type));

        p0.Pick(1); // 哨塔
        p0.Pick(4); // 要塞
        p0.Stage(Coord.Parse("E9"), Unit(SimulUnitType.Shieldbearer));
        p0.Stage(Coord.Parse("G9"), Unit(SimulUnitType.Shieldbearer));
        Assert.True(p0.Submit().IsValid);

        SimulPrep p1 = flow.PrepFor(P1);
        p1.Stage(Coord.Parse("V9"), Unit(SimulUnitType.Shieldbearer));
        Assert.True(p1.Submit().IsValid);

        SimulRoundReport report = flow.ResolveRound();
        Assert.Empty(report.Conflicts);
        Assert.Equal(0, report.DiceRolled);
        Assert.Equal(3, report.Landed.Length);
        Assert.True(report.Power.Of(P0).Total > 0);
        Assert.Null(report.RelicForecast);
    }

    [Theory]
    [InlineData(SimulUnitType.Bastion)]
    [InlineData(SimulUnitType.Shieldbearer)]
    public void 第2关_同格冲突与支援确定性胜出_零掷骰(SimulUnitType p0Unit)
    {
        MapData map = MapCatalog.Resolve("link:1:2");
        SimulFlow flow = SimulFlow.CreateTutorial(map, Lesson2());

        Assert.Equal(4, flow.Round);
        Assert.Equal(P0, flow.Board[Coord.Parse("N6")].Occupant!.Value.Owner);
        Assert.Equal(P0, flow.Board[Coord.Parse("O7")].Occupant!.Value.Owner);
        Assert.Equal(P1, flow.Board[Coord.Parse("P6")].Occupant!.Value.Owner);

        SimulPrep p0 = flow.PrepFor(P0);
        p0.Stage(Coord.Parse("O6"), Unit(p0Unit));
        Assert.True(p0.Submit().IsValid);

        SimulPrep p1 = flow.PrepFor(P1);
        p1.Stage(Coord.Parse("O6"), Unit(SimulUnitType.Builder));
        Assert.True(p1.Submit().IsValid);

        SimulRoundReport report = flow.ResolveRound();
        SimulConflict conflict = Assert.Single(report.Conflicts);
        Assert.Equal(Coord.Parse("O6"), conflict.Cell);
        Assert.Equal(P0, conflict.Winner);
        Assert.Equal(0, report.DiceRolled);
        Assert.Equal(P0, flow.Board[Coord.Parse("O6")].Occupant!.Value.Owner);
        Assert.Equal(P1, flow.Board[Coord.Parse("P6")].Occupant!.Value.Owner);
        Assert.All(report.Captures, c => Assert.Empty(c.Removed));
    }

    [Fact]
    public void 第3关_围杀提子二枚与势力跃升()
    {
        MapData map = MapCatalog.Resolve("link:1:2");
        SimulFlow flow = SimulFlow.CreateTutorial(map, Lesson3());

        Assert.Equal(4, flow.Round);
        Group enemy = flow.Board.GroupAt(Coord.Parse("O5"))!;
        Assert.Equal(2, enemy.Size);
        Assert.Equal([Coord.Parse("O4"), Coord.Parse("O7")], flow.Board.LibertiesOf(enemy).Order());

        System.Numerics.BigInteger p0PowerBefore = flow.Power!.Of(P0).Total;
        System.Numerics.BigInteger p1PowerBefore = flow.Power!.Of(P1).Total;

        SimulPrep p0 = flow.PrepFor(P0);
        p0.Stage(Coord.Parse("O4"), Unit(SimulUnitType.Shieldbearer));
        p0.Stage(Coord.Parse("O7"), Unit(SimulUnitType.Shieldbearer));
        Assert.True(p0.Submit().IsValid);

        SimulPrep p1 = flow.PrepFor(P1);
        p1.Stage(Coord.Parse("W9"), Unit(SimulUnitType.Builder));
        Assert.True(p1.Submit().IsValid);

        SimulRoundReport report = flow.ResolveRound();
        Assert.Empty(report.Conflicts);
        Assert.Equal(0, report.DiceRolled);

        Coord[] removed = [.. report.Captures.SelectMany(c => c.Removed).Select(s => s.Coord).Order()];
        Assert.Equal([Coord.Parse("O5"), Coord.Parse("O6")], removed);
        Assert.Null(flow.Board[Coord.Parse("O5")].Occupant);
        Assert.Null(flow.Board[Coord.Parse("O6")].Occupant);
        Assert.Equal(P0, flow.Board[Coord.Parse("O4")].Occupant!.Value.Owner);
        Assert.Equal(P0, flow.Board[Coord.Parse("O7")].Occupant!.Value.Owner);
        Assert.True(report.Power.Of(P0).Total > p0PowerBefore);
        Assert.True(report.Power.Of(P1).Total < p1PowerBefore);
        Assert.True(report.Power.Of(P0).Total > report.Power.Of(P1).Total);
    }

    [Fact]
    public void 非法教学配置响亮拒绝()
    {
        MapData map = MapCatalog.Resolve("link:1:2");

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SimulFlow.CreateTutorial(map, Lesson1() with { StartRound = 0 }));

        Assert.Throws<ArgumentException>(() =>
            SimulFlow.CreateTutorial(map, Lesson1() with
            {
                InitialStones = [new(P0, Coord.Parse("E9"), PieceType.Sentry)],
            }));

        Assert.Throws<ArgumentException>(() =>
            SimulFlow.CreateTutorial(map, Lesson1() with
            {
                RecruitOffers = [new(P0, [Unit(SimulUnitType.Shieldbearer)])],
            }));
    }
}
