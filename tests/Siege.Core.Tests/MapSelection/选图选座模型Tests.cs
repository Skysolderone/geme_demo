using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Siege.Core.Board;
using Siege.Core.Board.Maps;
using Siege.Core.Match;
using Siege.Core.PieceRelics;
using Siege.Core.Simul;
using Siege.Presentation.MapSelect;
using Siege.Presentation.Visibility;

namespace Siege.Core.Tests.MapSelection;

/// <summary>
/// 选图页右侧手绘海图选出生座位视图模型（<see cref="SeatPickModel"/>）测试：
/// 绑定 2–4 人紧凑浮空岛后默认预选 1 号位、按坐标 / 编号选座、点击中立平台或普通地形格不覆盖已选并提示、所有文案不含禁用词。
/// </summary>
public class 选图选座模型Tests
{
    private static readonly Regex Banned = new("棋盘|棋子|大回合", RegexOptions.CultureInvariant);

    private static DefaultBoardView SeatPreview(string id)
    {
        MapData map = MapCatalog.Resolve(id);
        MatchFlow match = MatchFlow.CreateUnvalidated(
            map, TestMaps.Seed, [.. Enumerable.Range(0, map.MaxPlayers).Select(i => new PlayerId(i))],
            MatchOptions.Immediate with { ContentSet = ContentSet.V1 });
        return MapPreviewInfo.Backdrop(DefaultBoardView.From(match.PublicWorldOf()).ForSeat(match.PublishFor(new PlayerId(0)), null));
    }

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
    public void 新玩法空带入清单开局应正常进入第1回合()
    {
        MapData map = MapCatalog.Resolve("link:1:4");
        PlayerId[] players = [.. Enumerable.Range(0, map.MaxPlayers).Select(i => new PlayerId(i))];
        PlayerId me = players[0];
        ImmutableSortedDictionary<PlayerId, RelicLoadout> carryIn = RelicCarryAi.ForHumanMatch(TestMaps.Seed, players, me, RelicLoadout.Empty);

        Assert.Empty(carryIn);
        SimulFlow flow = SimulFlow.Create(map, TestMaps.Seed, players, new SimulOptions { CarryIn = carryIn });
        flow.PlantPrototype((me, 0));

        Assert.Equal(SimulPhase.InProgress, flow.Phase);
        Assert.Equal(1, flow.Round);
    }
}
