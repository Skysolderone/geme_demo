using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Siege.Core.Board;
using Siege.Core.Board.Maps;
using Siege.Core.Match;
using Siege.Core.PieceRelics;
using Siege.Core.Simul;
using Siege.Presentation.Hud;
using Siege.Presentation.MapSelect;
using Siege.Presentation.Visibility;

namespace Siege.Core.Tests.MapSelection;

/// <summary>
/// 选图页右侧手绘海图选出生座位视图模型（<see cref="SeatPickModel"/>）测试：
/// 绑定 2–4 人紧凑浮空岛后按命令行 / 上一局 / 缺省预选、按坐标 / 编号选座、带主题名的实际文案校验、空带入清单开局路径、所有文案不含禁用词。
/// </summary>
public class 选图选座模型Tests
{
    private static readonly Regex Banned = new("棋盘|棋子|大回合|看盘", RegexOptions.CultureInvariant);

    private static DefaultBoardView SeatPreviewWithThemes(string id)
    {
        MapData map = MapCatalog.Resolve(id);
        MatchFlow match = MatchFlow.CreateUnvalidated(
            map, TestMaps.Seed, [.. Enumerable.Range(0, map.MaxPlayers).Select(i => new PlayerId(i))],
            MatchOptions.Immediate with { ContentSet = ContentSet.V1 });
        return DefaultBoardView.From(match.PublicWorldOf()).ForSeat(match.PublishFor(new PlayerId(0)), null);
    }

    private static DefaultBoardView SeatPreview(string id) =>
        MapPreviewInfo.Backdrop(SeatPreviewWithThemes(id));

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void 绑定紧凑浮空岛后默认选中一号位且座位齐全(int players)
    {
        DefaultBoardView board = SeatPreview($"link:1:{players}");
        var model = new SeatPickModel();
        model.Bind(board);

        Assert.True(model.Enabled);
        Assert.Equal(players, model.Seats.Length);
        Assert.Equal(0, model.PickedZone);
        Assert.NotEmpty(model.NeutralPlates);
        Assert.Equal("从 1 号出生点开始", model.StartText);
        Assert.DoesNotMatch(Banned, model.StartText);
        Assert.DoesNotMatch(Banned, model.HoverReadout);
    }

    [Fact]
    public void 点选海图格与快捷编号可切换出生点_点非出生格不丢失选中()
    {
        DefaultBoardView board = SeatPreview("link:1:4");
        var model = new SeatPickModel();
        model.Bind(board);

        SeatOption third = model.Seats[2];
        Assert.True(model.PickCell(third.Center));
        Assert.Equal(third.Zone, model.PickedZone);
        Assert.Equal("从 3 号出生点开始", model.StartText);
        Assert.Equal(string.Empty, model.Notice);

        BoardPlate neutral = model.NeutralPlates[0];
        var neutralCell = new Coord(neutral.Origin.X + 1, neutral.Origin.Y + 1);
        Assert.True(model.IsNeutral(neutralCell));
        Assert.False(model.PickCell(neutralCell));
        Assert.Equal(third.Zone, model.PickedZone);
        Assert.NotEmpty(model.Notice);
        Assert.DoesNotMatch(Banned, model.Notice);

        model.SetHover(neutralCell);
        Assert.Null(model.HoverZone);
        Assert.Contains("中立平台", model.HoverReadout, StringComparison.Ordinal);
        Assert.DoesNotMatch(Banned, model.HoverReadout);

        SeatOption second = model.Seats[1];
        model.SetHover(second.Center);
        Assert.Equal(second.Zone, model.HoverZone);
        Assert.Contains("出生座位 2", model.HoverReadout, StringComparison.Ordinal);

        Assert.True(model.PickZone(3));
        Assert.Equal(3, model.PickedZone);
        Assert.Equal("从 4 号出生点开始", model.StartText);
        Assert.False(model.PickZone(9));
        Assert.Equal(3, model.PickedZone);
    }

    [Fact]
    public void 带主题名的海图显示文案包含主题且不含禁用词()
    {
        DefaultBoardView board = SeatPreviewWithThemes("link:1:4");
        var model = new SeatPickModel();
        model.Bind(board);

        Assert.All(model.Seats, seat => Assert.False(string.IsNullOrWhiteSpace(seat.ThemeName)));

        SeatOption first = model.Seats[0];
        SeatOption second = model.Seats[1];

        Assert.Contains(first.ThemeName!, model.HoverReadout, StringComparison.Ordinal);

        model.SetHover(first.Center);
        Assert.Contains(first.ThemeName!, model.HoverReadout, StringComparison.Ordinal);
        Assert.Contains("当前已选", model.HoverReadout, StringComparison.Ordinal);

        model.SetHover(second.Center);
        Assert.Contains(second.ThemeName!, model.HoverReadout, StringComparison.Ordinal);
        Assert.Contains("点击选择此出生点", model.HoverReadout, StringComparison.Ordinal);

        string[] shown =
        [
            model.StartText,
            model.HoverReadout,
            .. model.Seats.Select(s => s.ThemeName!),
        ];
        Assert.All(shown, text => Assert.DoesNotMatch(Banned, text));

        model.SetHover(null);
        Assert.DoesNotMatch(Banned, model.HoverReadout);
        Assert.Matches(Banned, "棋盘");
        Assert.Matches(Banned, "棋子");
        Assert.Matches(Banned, "看盘");
    }

    [Fact]
    public void 绑定与开局按命令行与上局优先级解析出生座位_无效时回落缺省()
    {
        DefaultBoardView fourSeats = SeatPreviewWithThemes("link:1:4");
        DefaultBoardView twoSeats = SeatPreviewWithThemes("link:1:2");
        var model = new SeatPickModel();

        // 命令行有效时优先于上一局与缺省 1 号位。
        model.Bind(fourSeats, commandLineZone: 2, previousZone: 1);
        Assert.Equal(2, model.PickedZone);
        Assert.Equal("从 3 号出生点开始", model.StartText);
        Assert.Equal(2, model.ResolveStartZone(commandLineZone: 2));

        // 命令行无效时回落到上一局有效座位。
        model.Bind(fourSeats, commandLineZone: 9, previousZone: 3);
        Assert.Equal(3, model.PickedZone);

        // 切换为 2 人图后，原 4 号位（索引 3）失效，回到缺省 1 号位（索引 0）。
        model.Bind(twoSeats, commandLineZone: null, previousZone: 3);
        Assert.Equal(0, model.PickedZone);

        // 玩家在界面手选 2 号位后，未给命令行则开局沿用 2 号位；给了有效命令行覆盖之；给了无效命令行仍保持已选有效位。
        Assert.True(model.PickZone(1));
        Assert.Equal(1, model.ResolveStartZone(commandLineZone: null));
        Assert.Equal(0, model.ResolveStartZone(commandLineZone: 0));
        Assert.Equal(1, model.ResolveStartZone(commandLineZone: 9));

        model.Bind(null);
        Assert.Null(model.PickedZone);
        Assert.Null(model.DefaultZone);
        Assert.Null(model.ResolveStartZone());
    }

    [Fact]
    public void 新玩法空带入清单开局应正常进入第1回合()
    {
        MapData map = MapCatalog.Resolve("link:1:4");
        PlayerId[] players = [.. Enumerable.Range(0, map.MaxPlayers).Select(i => new PlayerId(i))];
        PlayerId me = players[0];
        ImmutableSortedDictionary<PlayerId, RelicLoadout> carryIn = RelicCarryAi.ForHumanMatch(TestMaps.Seed, players, me, RelicLoadout.Empty);
        ImmutableSortedDictionary<PlayerId, ImmutableArray<int?>> explicitSlots =
            SimulCarrySlotPicker.BuildExplicitSlots(me, RelicLoadout.Empty, ImmutableArray<int?>.Empty);

        Assert.Empty(carryIn);
        Assert.Empty(explicitSlots);
        SimulFlow flow = SimulFlow.Create(map, TestMaps.Seed, players, new SimulOptions
        {
            CarryIn = carryIn,
            CarrySlots = explicitSlots,
        });
        flow.PlantPrototype((me, 0));

        Assert.Equal(SimulPhase.InProgress, flow.Phase);
        Assert.Equal(1, flow.Round);

        // 对比：非空带入清单配合显式槽位时，BuildExplicitSlots 返回本机槽位映射并把信物放入对应槽位。
        var nonEmpty = new RelicLoadout([new CarriedRelic(RelicKind.WarDrum, Insured: false)]);
        ImmutableSortedDictionary<PlayerId, ImmutableArray<int?>> nonEmptySlots =
            SimulCarrySlotPicker.BuildExplicitSlots(me, nonEmpty, [2]);
        Assert.True(nonEmptySlots.ContainsKey(me));
        SimulFlow withCarry = SimulFlow.Create(map, TestMaps.Seed, players, new SimulOptions
        {
            CarryIn = RelicCarryAi.ForHumanMatch(TestMaps.Seed, players, me, nonEmpty),
            CarrySlots = nonEmptySlots,
        });
        withCarry.PlantPrototype((me, 1));
        SimulLoadoutView loadout = withCarry.LoadoutOf(me);
        int relicId = Assert.IsType<int>(loadout.Slots[2].RelicId);
        Assert.Equal(RelicKind.WarDrum, loadout.Relic(relicId).Kind);

        string simulSession = File.ReadAllText(Path.Combine(TestPaths.RepoRoot(), "src", "godot", "scripts", "SimulSession.cs"));
        Assert.Contains("SimulCarrySlotPicker.BuildExplicitSlots(", simulSession, StringComparison.Ordinal);
    }
}
