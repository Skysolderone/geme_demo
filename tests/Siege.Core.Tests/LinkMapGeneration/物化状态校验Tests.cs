using System.Collections.Immutable;
using System.Text.Json.Nodes;
using Siege.Core.Board;
using Siege.Core.Board.Maps;
using Siege.Core.Determinism;
using Siege.Core.Match;
using Siege.Core.Tests.CaptureResolution;
using Siege.Sim.Logging;
using Siege.Sim.Running;

namespace Siege.Core.Tests.LinkMapGeneration;

/// <summary>
/// 规格：任务 10-26-map-expand-25 design D7（链接档校验改为按人数的浮空岛规则）；map-definition —— Requirement: 地图规格档（Scenario 规格档读写往返 / 规格档不改规则）。
/// 载体：生成图 <c>link:1:2</c>（合规基线），每条用例只改坏一处，断言对应的失败码被报出；另断言生成图逐张通过校验。
/// 旧的紧贴布局规则（外圈平坦、棋盘外不得有深水、可落子格都属于棋盘、连通分量恰 1、接缝气边、主题两两不同、每块至多 1 个公共信物）随 D7 删除，其用例一并删除。
/// 段 A3：浮空岛不放静态信物格（relic-redesign R29，2026-10-26 用户裁决），ISLAND_PUBLIC_RELIC 与 BIRTH_BOARD_RELIC_COUNT 删除，
/// 「公共信物在平台内或超过人数加二被拒」「每块平台恰两个出生区信物」两条随之删除（下面 M7 一项随之作废）。
/// </summary>
/// <remarks>
/// 变异验证（map-expand-25 段 A1 实跑，过滤 LinkMapGeneration 命名空间）：
/// M1 ISLAND_EXTENT 下限改 W−1 → 「可落子区外接矩形不足被拒」红 1；M2 PlatesApart 间隔改 gap−1 → 本类「平台间隔不足被拒」+ 浮空岛布局Tests「平台数与尺寸」×3 共红 4；
/// M5 坡道朝外只查在盘内 → 「平台高度与坡道不合规被拒」红 1；M6 LibertySplit 恒空 → 「全图气边不连通被拒」+ 浮空岛布局Tests「全图可落子格沿气边连通」×3 共红 4；
/// M7 公共信物上限 +10 → 「公共信物在平台内或超过人数加二被拒」红 1；M8 平台高度只查坡道 → 「平台高度与坡道不合规被拒」红 1；M9 不拒高台主题 → 「高台主题被拒」红 1。
/// </remarks>
/// <remarks>
/// seat-gap-25 段 A 变异验证（实跑，过滤 LinkMapGeneration / MapDefinition / 盲选插旗 / 信物刷新与预告 / 原型插旗，共 225 条）：
/// M-S1 ValidateSeats 的 PlatesApart 用 SeatGap−1 → 「座位间距不足被拒」红 1；M-S2 ValidateThemes 跳过公共棋盘 → 「中立平台同样适用平台规则」红 1；
/// M-S4 ValidatePlateCells 只对出生棋盘查平台地形 → 「中立平台同样适用平台规则」+ 地图静态校验规则Tests「隔断线没有通道被拒」红 2；
/// M-S7 中立平台数不查上限 → 「中立平台数越界被拒」红 1；M-S8 座位边长区间放宽到 6–8 → 「座位不是八乘八被拒」红 1。还原后逐字节比对、刷新时间戳。
/// </remarks>
public class 物化状态校验Tests
{
    private static MapData Base => LinkMapGenerator.Generate(1, 2);

    private static ImmutableArray<MapValidationFailure> Failures(MapData map) => MapValidator.Validate(map).Failures;

    /// <summary>在地图原有地形之上再加若干地表 / 栅栏 / 高度（其他测试类共用，如 构筑期内的改造范围Tests）。</summary>
    internal static TerrainData With(MapData map, (string Cell, Surface Surface)[]? surfaces = null, (string A, string B)[]? fences = null, (string Cell, int Height)[]? heights = null)
    {
        TerrainData extra = TestMaps.Terrain(heights: heights, surfaces: surfaces, fences: fences);
        TerrainData t = map.TerrainData;
        return new TerrainData(t.Heights.SetItems(extra.Heights), t.Surfaces.SetItems(extra.Surfaces), t.Bridges, t.Fences.Union(extra.Fences));
    }

    [Theory]
    [InlineData("link:1:2", "230–320")]
    [InlineData("link:1:3", "370–500")]
    [InlineData("link:1:4", "470–600")]
    public void 可落子格区间按人数钉值(string mapId, string range)
    {
        // terrain-bonus 段 B（实现决策 J4）：岩石写成陆地后小样本重钉的四行区间（MapValidator 声明表；种子 1–10 小图 / 1–5 大图实测，见声明表注释）。
        // 期望取自规格 link-map-generation「物化状态校验」的数字，不读校验器：把画布全部开放（陆地远超上界）后报文里的区间文本即声明表的取值。
        // 生成图本身在带内（同一张图不报这一条）。
        // 变异验证（段 B 阶段 1 实跑）：M3 小图 2 人行放空 → 地图静态校验规则Tests「可落子格越界」红 1；M3b 小图 4 人行放空 → 本条红 1（加本条之前 0 红）；
        // M3c 大图 4 人行放空 → 本条红 1；T3 只改测试、把 3 人的期望区间写成 4 人的 → 本条红 1（不是照抄实现）。
        MapData map = MapCatalog.Resolve(mapId);
        Assert.DoesNotContain(Failures(map), f => f.Code == "PLAYABLE_COUNT_OUT_OF_RANGE");
        MapData open = map with { Obstacles = [] };
        MapValidationFailure high = Assert.Single(Failures(open), f => f.Code == "PLAYABLE_COUNT_OUT_OF_RANGE");
        Assert.Contains(range, high.Message, StringComparison.Ordinal);
    }

    private static MapData WithHeights(MapData map, params (Coord Cell, int Height)[] heights)
    {
        TerrainData t = map.TerrainData;
        return map with { TerrainData = new TerrainData(t.Heights.SetItems(heights.Select(h => KeyValuePair.Create(h.Cell, h.Height))), t.Surfaces, t.Bridges, t.Fences) };
    }

    private static Coord[] Ramps(MapData map, BoardPlate plate) => [.. plate.Cells().Where(c => map.IsLand(c) && map.HeightAt(c) == 1)];

    [Theory]
    [InlineData(1ul, 2)]
    [InlineData(7ul, 2)]
    [InlineData(20ul, 2)]
    [InlineData(1ul, 3)]
    [InlineData(7ul, 3)]
    [InlineData(20ul, 3)]
    [InlineData(1ul, 4)]
    [InlineData(7ul, 4)]
    [InlineData(20ul, 4)]
    public void 生成后校验(ulong seed, int players)
    {
        // Scenario：由任一 (种子, 人数) 生成地图 → 通过校验，版本号为 0，没有报告项；能直接加载。
        MapData map = LinkMapGenerator.Generate(seed, players);
        MapValidationResult result = MapValidator.Validate(map);
        Assert.True(result.IsValid, result.ToString());
        Assert.Empty(result.Reports);
        Assert.Equal(0, map.MapVersion);
        _ = GameBoard.Load(map);
    }

    [Fact]
    public void 删除的紧贴布局规则不再报出()
    {
        // D7：低地是棋盘之外的可落子格、低地上有深水河道，主题可重复——这些在旧规则下分别报 SCENERY_CELL_PLAYABLE / BOARD_MAP_DEEP_WATER / BOARD_THEME_INVALID，现在合法。
        MapData map = Base;
        Assert.Contains(map.AllCoords(), c => map.IsLand(c) && !map.Boards.Any(p => p.Contains(c)));
        Assert.Contains(map.AllCoords(), c => map.SurfaceAt(c) == Surface.DeepWater && !map.Boards.Any(p => p.Contains(c)));
        MapData repeated = Enumerable.Range(1, 20).Select(s => LinkMapGenerator.Generate((ulong)s, 2)).First(m => m.Boards.GroupBy(p => p.Theme).Any(g => g.Count() > 1));
        Assert.True(MapValidator.Validate(repeated).IsValid);
        string[] retired = ["BOARD_RIM_NOT_FLAT", "BOARD_MAP_DEEP_WATER", "RELIC_OUTSIDE_BOARD", "SCENERY_CELL_PLAYABLE", "BOARD_OVERLAP", "BATTLEFIELD_WITHOUT_BIRTH_BOARD", "BATTLEFIELD_COUNT_MISMATCH", "LINK_SEAM_NO_LIBERTY", "BOARD_THEME_INVALID"];
        string source = File.ReadAllText(Path.Combine(TestPaths.RepoRoot(), "src", "Siege.Core", "Board", "MapValidator.cs"));
        Assert.All(retired, code => Assert.DoesNotContain($"\"{code}\"", source, StringComparison.Ordinal));
        Assert.Contains("\"ISLAND_LIBERTY_SPLIT\"", source, StringComparison.Ordinal);   // 反面：扫的确实是校验器
    }

    [Fact]
    public void 平台间隔不足被拒()
    {
        // ISLAND_PLATE_GAP：两块平台外接矩形在横纵两个方向上的间隔都小于 2（含重叠）即拒。判定式先单测边界（恰 2 通过、1 不通过、重叠不通过）。
        var a = new BoardPlate(new Coord(4, 4), 6, 6, BoardPlateKind.Birth);
        Assert.True(MapValidator.PlatesApart(a, a with { Origin = new Coord(12, 4) }, 2));    // 间隔 2
        Assert.False(MapValidator.PlatesApart(a, a with { Origin = new Coord(11, 4) }, 2));   // 间隔 1
        Assert.True(MapValidator.PlatesApart(a, a with { Origin = new Coord(11, 12) }, 2));   // 纵向间隔 2 即可（斜对角）
        Assert.False(MapValidator.PlatesApart(a, a with { Origin = new Coord(7, 7) }, 2));    // 重叠

        MapData map = Base;
        BoardPlate first = map.Boards[0];
        var near = new BoardPlate(new Coord(first.Origin.X + first.Width + 1, first.Origin.Y), 6, 6, BoardPlateKind.Public);
        MapData bad = map with { Boards = map.Boards.Add(near) };
        Assert.Contains(Failures(bad), f => f.Code == "ISLAND_PLATE_GAP" && f.Coords.SequenceEqual([first.Origin, near.Origin]));
        Assert.DoesNotContain(Failures(map), f => f.Code == "ISLAND_PLATE_GAP");
    }

    [Fact]
    public void 平台高度与坡道不合规被拒()
    {
        // PLATE_HEIGHT（D3 / D7）：平台内可落子格除坡道外须 h=2；坡道 2–3 个、外圈非角格、草地、朝外是 h=0 可落子低地。
        MapData map = Base;
        BoardPlate plate = map.Boards[0];
        Coord[] ramps = Ramps(map, plate);
        Assert.InRange(ramps.Length, 2, 3);

        // ① 只剩 1 个坡道。
        MapData fewer = WithHeights(map, [.. ramps.Skip(1).Select(r => (r, 2))]);
        Assert.Contains(Failures(fewer), f => f.Code == "PLATE_HEIGHT" && f.Message.Contains("有 1 个坡道", StringComparison.Ordinal));

        // ② 中间带一格降到 0。
        Coord middle = plate.Cells().First(c => plate.InMiddleBand(c) && map.IsLand(c));
        Assert.Contains(Failures(WithHeights(map, (middle, 0))), f => f.Code == "PLATE_HEIGHT" && f.Coords.SequenceEqual([middle]));

        // ③ 坡道朝外的低地格改成深水（不可落子）。
        Coord ramp = ramps[0];
        Coord outlet = Outlets(map, plate)[ramp];
        TerrainData t = map.TerrainData;
        MapData flooded = map with { TerrainData = new TerrainData(t.Heights, t.Surfaces.SetItem(outlet, Surface.DeepWater), t.Bridges, t.Fences) };
        Assert.Contains(Failures(flooded), f => f.Code == "PLATE_HEIGHT" && f.Coords.SequenceEqual([ramp]));

        // ④ 坡道放在中间带（不在外圈）。
        MapData inner = WithHeights(map, (middle, 1));
        Assert.Contains(Failures(inner), f => f.Code == "PLATE_HEIGHT" && f.Coords.Contains(middle) && f.Message.Contains("外圈非角格", StringComparison.Ordinal));

        Assert.DoesNotContain(Failures(map), f => f.Code == "PLATE_HEIGHT");
    }

    [Fact]
    public void 核心区不是高二草地被拒()
    {
        MapData map = Base;
        Coord core = map.Boards[1].CoreCells().First();
        MapData lowered = WithHeights(map, (core, 1));
        Assert.Contains(Failures(lowered), f => f.Code == "BIRTH_CORE_NOT_FLAT" && f.Coords.SequenceEqual([core]));
        Assert.DoesNotContain(Failures(map), f => f.Code == "BIRTH_CORE_NOT_FLAT");
    }

    [Fact]
    public void 高台主题被拒()
    {
        // PLATE_THEME（R3）：平台主题不得为高台；缺主题照旧被拒。
        MapData map = Base;
        MapData plateau = map with { Boards = map.Boards.SetItem(0, map.Boards[0] with { Theme = BoardTheme.Plateau }) };
        Assert.Contains(Failures(plateau), f => f.Code == "PLATE_THEME" && f.Message.Contains("高台", StringComparison.Ordinal) && f.Coords.SequenceEqual([map.Boards[0].Origin]));
        MapData none = map with { Boards = map.Boards.SetItem(0, map.Boards[0] with { Theme = null }) };
        Assert.Contains(Failures(none), f => f.Code == "PLATE_THEME");
        Assert.DoesNotContain(Failures(map), f => f.Code == "PLATE_THEME");
    }

    [Fact]
    public void 座位间距不足被拒()
    {
        // SEAT_GAP：2 人图两座位间隔须 ≥ 10。
        var a = new BoardPlate(new Coord(4, 4), 6, 6, BoardPlateKind.Birth);
        Assert.True(MapValidator.PlatesApart(a, a with { Origin = new Coord(20, 4) }, 10));    // 横向间隔 10
        Assert.False(MapValidator.PlatesApart(a, a with { Origin = new Coord(19, 4) }, 10));   // 横向间隔 9
        Assert.True(MapValidator.PlatesApart(a, a with { Origin = new Coord(12, 20) }, 10));   // 横向重叠、纵向间隔 10

        MapData map = Base;
        BoardPlate east = map.Boards[1];
        Assert.Equal(BoardPlateKind.Birth, east.Kind);
        BoardPlate moved = east with { Origin = new Coord(east.Origin.X - 1, east.Origin.Y) };
        MapValidationFailure gap = Assert.Single(Failures(map with { Boards = map.Boards.SetItem(1, moved) }), f => f.Code == "SEAT_GAP");
        Assert.Equal([map.Boards[0].Origin, moved.Origin], gap.Coords);
        Assert.Contains("不足 10 格", gap.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Failures(map), f => f.Code == "SEAT_GAP");
    }

    [Fact]
    public void 座位不是六乘六被拒()
    {
        MapData map = Base;
        BoardPlate seat = map.Boards[0];
        MapValidationFailure size = Assert.Single(Failures(map with { Boards = map.Boards.SetItem(0, seat with { Width = 7 }) }), f => f.Code == "SEAT_SIZE");
        Assert.Equal([seat.Origin], size.Coords);
        Assert.DoesNotContain(Failures(map), f => f.Code == "SEAT_SIZE");
    }

    [Fact]
    public void 中立平台数越界被拒()
    {
        // NEUTRAL_PLATE_COUNT：2 人图中立平台恰 1 块。
        MapData map = Base;
        BoardPlate[] neutral = [.. map.Boards.Where(p => p.Kind == BoardPlateKind.Public)];
        Assert.Single(neutral);
        MapValidationFailure low = Assert.Single(Failures(map with { Boards = map.Boards.RemoveAt(map.Boards.Length - 1) }), f => f.Code == "NEUTRAL_PLATE_COUNT");
        Assert.Contains("中立平台为 0 块", low.Message, StringComparison.Ordinal);
        Assert.Contains("1–1", low.Message, StringComparison.Ordinal);
        MapData two = map with { Boards = map.Boards.Add(neutral[0] with { Origin = new Coord(neutral[0].Origin.X, neutral[0].Origin.Y + 8) }) };
        MapValidationFailure high = Assert.Single(Failures(two), f => f.Code == "NEUTRAL_PLATE_COUNT");
        Assert.Contains("中立平台为 2 块", high.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Failures(map), f => f.Code == "NEUTRAL_PLATE_COUNT");
    }

    [Fact]
    public void 中立平台同样适用平台规则()
    {
        // seat-gap-25 E2 / E5：中立平台（公共棋盘）不是出生区，但主题、高度与坡道、核心区等平台规则与座位一视同仁：缺主题、高台主题、中间带降到 h=0 都被拒。
        MapData map = Base;
        int index = map.Boards.Length - 1;
        BoardPlate plate = map.Boards[index];
        Assert.Equal(BoardPlateKind.Public, plate.Kind);
        Assert.NotNull(plate.Theme);   // 中立平台带主题（基图合规）
        Assert.Contains(Failures(map with { Boards = map.Boards.SetItem(index, plate with { Theme = null }) }), f => f.Code == "PLATE_THEME" && f.Coords.SequenceEqual([plate.Origin]));
        Assert.Contains(Failures(map with { Boards = map.Boards.SetItem(index, plate with { Theme = BoardTheme.Plateau }) }), f => f.Code == "PLATE_THEME" && f.Message.Contains("高台", StringComparison.Ordinal));
        Coord middle = plate.Cells().First(c => plate.InMiddleBand(c) && map.IsLand(c));
        Assert.Contains(Failures(WithHeights(map, (middle, 0))), f => f.Code == "PLATE_HEIGHT" && f.Coords.SequenceEqual([middle]) && f.Message.Contains("公共棋盘", StringComparison.Ordinal));
        Coord core = plate.CoreCells().First();
        Assert.Contains(Failures(WithHeights(map, (core, 1))), f => f.Code == "BIRTH_CORE_NOT_FLAT" && f.Coords.SequenceEqual([core]));
        Assert.Null(map.BirthZoneOf(core));   // 中立平台的核心区不是出生区
    }

    [Fact]
    public void 全图气边不连通被拒()
    {
        // ISLAND_LIBERTY_SPLIT：把平台 0 的坡道全部抬到 h=2，平台四周全成崖壁 → 平台 0 的可落子格与低地隔开，失败项指出这些格。
        MapData map = Base;
        BoardPlate plate = map.Boards[0];
        MapData sealedOff = WithHeights(map, [.. Ramps(map, plate).Select(r => (r, 2))]);
        // 段 B 追加裁决 P1：对局口径，平台内的未架桥深水也是可落子格，一并被隔开。
        MapValidationFailure split = Assert.Single(Failures(sealedOff), f => f.Code == "ISLAND_LIBERTY_SPLIT");
        Assert.Equal(plate.Cells().Where(sealedOff.IsPlayable).Order(), split.Coords);
        Assert.Contains(Failures(sealedOff), f => f.Code == "PLATE_HEIGHT");   // 同时坡道数为 0
        Assert.Empty(MapValidator.PlaySplit(map));
    }

    [Fact]
    public void 被深水与崖壁围住的岩区按对局口径连通_校验通过()
    {
        // 构造一处四邻只剩未架桥深水与崖壁（对主陆地按陆地口径断开、按对局口径经深水连通）的低地岩格，校验器放行。
        MapData map = Base;
        Coord cell = map.AllCoords().First(c => !map.Boards.Any(b => b.Contains(c))
            && map.IsLand(c) && map.HeightAt(c) == 0 && !map.HasBridge(c) && c != map.CentralEntrance
            && Adjacency.Neighbors(map.Width, map.Height, c).All(n => map.IsLand(n) && map.HeightAt(n) == 0 && !map.HasBridge(n) && !map.Boards.Any(b => b.Contains(n))));
        Coord[] neighbors = [.. Adjacency.Neighbors(map.Width, map.Height, cell)];
        TerrainData t = map.TerrainData;
        var surfaces = t.Surfaces.SetItem(cell, Surface.Rock);
        foreach (Coord n in neighbors)
        {
            surfaces = surfaces.SetItem(n, Surface.DeepWater);
        }

        MapData enclosed = map with { TerrainData = new TerrainData(t.Heights, surfaces, t.Bridges, t.Fences) };
        Assert.Contains(cell, MapValidator.LibertySplit(enclosed));
        Assert.Empty(MapValidator.PlaySplit(enclosed));
        Assert.DoesNotContain(Failures(enclosed), f => f.Code == "ISLAND_LIBERTY_SPLIT");
    }

    [Fact]
    public void 可落子区外接矩形不足被拒()
    {
        // ISLAND_EXTENT：2 人岛 24×14，最南一行改为障碍后外接矩形变成 24×13 → 拒。
        MapData map = Base;
        int bottom = map.AllCoords().Where(map.IsLand).Min(c => c.Y);
        MapData cut = map with { Obstacles = map.Obstacles.Union(map.AllCoords().Where(c => c.Y == bottom)) };
        MapValidationFailure extent = Assert.Single(Failures(cut), f => f.Code == "ISLAND_EXTENT");
        Assert.Contains("24×13", extent.Message, StringComparison.Ordinal);
        Assert.Contains("至少 24×14", extent.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Failures(map), f => f.Code == "ISLAND_EXTENT");
    }

    [Fact]
    public void 画布不合人数被拒()
    {
        // 2 人图（28×18）标成 3 人（29×25）→ MAP_TOO_NARROW；人数 5 没有预算行 → UNSUPPORTED_PLAYER_COUNT，画布不查。
        MapData map = Base;
        ImmutableArray<MapValidationFailure> three = Failures(map with { MaxPlayers = 3 });
        Assert.Equal(["MAP_TOO_NARROW"], three.Select(f => f.Code));
        Assert.Contains("28", three[0].Message, StringComparison.Ordinal);
        Assert.Contains("29", three[0].Message, StringComparison.Ordinal);
        ImmutableArray<MapValidationFailure> five = Failures(map with { MaxPlayers = 5 });
        Assert.Contains(five, f => f.Code == "UNSUPPORTED_PLAYER_COUNT");
        Assert.DoesNotContain(five, f => f.Code.StartsWith("MAP_TOO_", StringComparison.Ordinal));
    }

    [Fact]
    public void 规格档读写往返()
    {
        // Scenario：把一张链接档地图的初始状态导出为文件再读入 → 规格档仍为链接，棋盘清单与其余字段逐项相等；版本号零时省略。
        MapData map = Base;
        string json = MapFile.ToJson(map);
        Assert.Contains("\"Profile\": \"Link\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"MapVersion\"", json, StringComparison.Ordinal);
        MapData restored = MapFile.FromJson(json);
        Assert.Equal(MapProfile.Link, restored.Profile);
        Assert.Equal(0, restored.MapVersion);
        Assert.Equal(2, restored.MaxPlayers);
        Assert.Equal(map.Boards, restored.Boards);
        Assert.Equal(map.Obstacles.Order(), restored.Obstacles.Order());
        Assert.Equal(json, MapFile.ToJson(restored));
        Assert.True(MapValidator.Validate(restored).IsValid);
    }

    [Fact]
    public void 规格档不改规则()
    {
        // Scenario：在链接档地图上，一条棋串的全部气边邻格均被敌子占据 → 无气，判定与标准档相同。
        MapData map = Base;
        GameBoard board = GameBoard.Load(map);
        var a = new PlayerId(0);
        var b = new PlayerId(1);
        Coord center = map.Boards[0].CoreCells().ElementAt(4);
        board.Place(center, a, PieceType.Basic);
        foreach (Coord n in board.LibertyNeighbors(center))
        {
            board.Place(n, b, PieceType.Basic);
        }

        Group group = board.GroupAt(center)!;
        Assert.Empty(board.LibertiesOf(group));
        Assert.True(board.IsCaptured(group));

        // 崖壁（D3）：平台外圈非坡道格与朝外的低地格几何相邻，但没有气边；坡道格与朝外格之间有气边。
        BoardPlate plate = map.Boards[0];
        Dictionary<Coord, Coord> outlets = Outlets(map, plate);
        Coord ramp = outlets.Keys.First();
        Assert.Contains(outlets[ramp], Adjacency.LibertyNeighbors(map, ramp));
        Coord wall = plate.Cells().First(c => plate.OnRim(c) && map.IsLand(c) && map.HeightAt(c) == 2 && c.Y == plate.Origin.Y && c.X > plate.Origin.X && c.X < plate.Origin.X + plate.Width - 1 && map.IsLand(new Coord(c.X, c.Y - 1)));
        var below = new Coord(wall.X, wall.Y - 1);
        Assert.True(map.IsLand(below) && map.HeightAt(below) == 0);
        Assert.True(Adjacency.AreAdjacent(wall, below));
        Assert.DoesNotContain(below, Adjacency.LibertyNeighbors(map, wall));
    }

    /// <summary>平台的坡道 → 朝外格（坐标算术，测试内独立实现）。</summary>
    private static Dictionary<Coord, Coord> Outlets(MapData map, BoardPlate p)
    {
        int l = p.Origin.X, r = p.Origin.X + p.Width - 1, b = p.Origin.Y, t = p.Origin.Y + p.Height - 1;
        return Ramps(map, p).ToDictionary(
            c => c,
            c => c.X == l ? new Coord(c.X - 1, c.Y) : c.X == r ? new Coord(c.X + 1, c.Y) : c.Y == b ? new Coord(c.X, c.Y - 1) : new Coord(c.X, c.Y + 1));
    }

    [Fact]
    public void 旧版大图档_旧大图存档与旧大图回放日志均显式拒绝()
    {
        // compact-map-redesign D3：旧大图 JSON（Tier=Large 或含 RelicSites）、旧大图存档（MapTier=Large 或含 FlagCell）与旧大图日志首部均显式抛 FormatException。
        MapData compact = Base;

        JsonObject largeMapJson = JsonNode.Parse(MapFile.ToJson(compact))!.AsObject();
        largeMapJson["Tier"] = "Large";
        Assert.Throws<FormatException>(() => MapFile.FromJson(largeMapJson.ToJsonString()));

        JsonObject relicMapJson = JsonNode.Parse(MapFile.ToJson(compact))!.AsObject();
        relicMapJson["RelicSites"] = new JsonArray(new JsonObject { ["Cell"] = "E5", ["Tier"] = "Rare" });
        Assert.Throws<FormatException>(() => MapFile.FromJson(relicMapJson.ToJsonString()));

        MatchFlow match = MatchFlow.Create(compact, new GameSeed(1), [new PlayerId(0), new PlayerId(1)], MatchOptions.Default);
        JsonObject saveJson = JsonNode.Parse(match.Serialize())!.AsObject();
        saveJson["MapTier"] = "Large";
        Assert.Throws<FormatException>(() => MatchFlow.Restore(compact, saveJson.ToJsonString()));

        JsonObject flagSaveJson = JsonNode.Parse(match.Serialize())!.AsObject();
        flagSaveJson["Players"]![0]!.AsObject()["FlagCell"] = "C4";
        Assert.Throws<FormatException>(() => MatchFlow.Restore(compact, flagSaveJson.ToJsonString()));

        LogHeader baseHeader = new()
        {
            MapId = compact.Id,
            Seed = new GameSeed(1).ToString(),
            Config = SimFixtures.Config(players: 2, turnLimit: 1),
        };
        Assert.Throws<FormatException>(() => SeatedMap.Of(compact, baseHeader with { MapTier = "Large" }));
        Assert.Throws<FormatException>(() => SeatedMap.Of(compact, baseHeader with { Flags = ["C4", "U4"] }));
        Assert.Throws<FormatException>(() => SeatedMap.Of(compact, baseHeader with { RelicSites = ["E5"] }));
    }

    [SlowFact]
    [Trait("Category", "Slow")]
    public void 紧凑浮空岛全量种子0到1000均通过校验()
    {
        foreach (int p in new[] { 2, 3, 4 })
        {
            for (ulong seed = 0; seed <= 1000; seed++)
            {
                MapData map = LinkMapGenerator.Generate(seed, p);
                MapValidationResult result = MapValidator.Validate(map);
                Assert.True(result.IsValid, $"link:{seed}:{p} failed: {string.Join("; ", result.Failures.Select(f => f.Code))}");
                foreach (Coord b in map.AllCoords().Where(c => map.HasBridge(c) && !map.Boards.Any(board => board.Contains(c))))
                {
                    Assert.True(
                        Adjacency.LibertyNeighbors(map, b).Count(n => map.IsLand(n) && !map.HasBridge(n)) >= 2,
                        $"link:{seed}:{p} bridge {b} has <2 land liberty banks");
                }
            }
        }
    }
}
