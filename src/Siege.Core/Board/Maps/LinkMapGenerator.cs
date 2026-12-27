using System.Collections.Concurrent;
using System.Collections.Immutable;
using Siege.Core.Determinism;

namespace Siege.Core.Board.Maps;

/// <summary>
/// 链接档紧凑浮空岛生成器（compact-map-redesign）：唯一入口 <see cref="Generate(ulong, int, MapTier)"/>。
/// 取消小图/大图两档分裂，统一按人数（2 / 3 / 4）生成紧凑浮空岛：
/// 2 人 24×14（画布 28×18）、3 人 25×21（画布 29×25）、4 人 25×25（画布 29×29）；
/// 恰 n 个 6×6 出生座位（2 人东西对置间距 10，3 人西南/东南+北中横距 11/纵距 7，4 人四角间距 11），
/// 散布 1 / 1–2 / 2–3 块 6×6–7×7 中立平台；平台为 h=2 高台、四周崖壁、各有 2–3 个 h=1 坡道；
/// 平台之间是 h=0 低地与自然阶梯地貌，夹 1–2 条深水河道（各 2 座预置桥），岛缘点缀林地与少量岩石。
/// </summary>
public static partial class LinkMapGenerator
{
    public const int IslandWidthTwoPlayers = 24;
    public const int IslandHeightTwoPlayers = 14;
    public const int IslandWidthThreePlayers = 25;
    public const int IslandHeightThreePlayers = 21;
    public const int IslandWidthFourPlayers = 25;
    public const int IslandHeightFourPlayers = 25;

    public const int Margin = 2;
    public const int EdgeGap = 1;
    public const int PlateGap = 2;
    public const int SeatSide = 6;
    public const int PlateMinSide = 6;
    public const int PlateMaxSide = 7;

    public const int MinRamps = 2;
    public const int MaxRamps = 3;

    internal const int MinRiverLength = 5;
    internal const int RiverWidenOdds = 3;
    internal const int MaxRiverRedraws = 8;

    public const int MaxLayoutRedraws = 60;
    public const int MaxLowlandRedraws = 60;

    internal static readonly ImmutableArray<BoardTheme> IslandThemes = [BoardTheme.River, BoardTheme.Forest, BoardTheme.Palisade, BoardTheme.Mixed];

    private static readonly ConcurrentDictionary<(ulong Seed, int Players, string ThemeId, CampaignScale Scale), MapData> Cache = new();
    private static readonly ImmutableArray<(int Dx, int Dy)> Directions = [(0, -1), (0, 1), (-1, 0), (1, 0)];

    /// <summary>人数为 <paramref name="players"/> 时岛的宽与高（2 人 24×14，3 人 25×21，4 人 25×25；不含留白）。</summary>
    public static (int Width, int Height) IslandSize(int players)
    {
        LinkMapId.RequirePlayers(players);
        return players switch
        {
            2 => (IslandWidthTwoPlayers, IslandHeightTwoPlayers),
            3 => (IslandWidthThreePlayers, IslandHeightThreePlayers),
            _ => (IslandWidthFourPlayers, IslandHeightFourPlayers),
        };
    }

    /// <summary>人数为 <paramref name="players"/> 时的中立平台数区间（2 人 1，3 人 1–2，4 人 2–3）。</summary>
    public static (int Min, int Max) NeutralPlateCount(int players)
    {
        LinkMapId.RequirePlayers(players);
        return players switch
        {
            2 => (1, 1),
            3 => (1, 2),
            _ => (2, 3),
        };
    }

    /// <summary>人数为 <paramref name="players"/> 时两出生座位外接矩形最小间距（2 人 10、3 人 7、4 人 11）。</summary>
    public static int SeatGapOf(int players)
    {
        LinkMapId.RequirePlayers(players);
        return players switch
        {
            2 => 10,
            3 => 7,
            _ => 11,
        };
    }

    internal static int RiverReachOf(int players) => players switch
    {
        2 => 6,
        3 => 8,
        _ => 10,
    };

    public static MapData Generate(string mapId)
    {
        ParsedLinkMapId parsed = LinkMapId.ParseFull(mapId);
        return Generate(parsed.Seed, parsed.Players, parsed.ThemeId, parsed.Scale);
    }

    public static MapData Generate(ulong mapSeed, int players) =>
        Generate(mapSeed, players, MapThemes.DefaultThemeId, CampaignScale.Compact2x2);

    public static MapData Generate(ulong mapSeed, int players, MapTier tier)
    {
        LinkMapId.RequirePlayers(players);
        if (tier == MapTier.Large)
        {
            throw new ArgumentOutOfRangeException(nameof(tier), tier, "大图档已移除，请使用三段紧凑浮空岛标识 link:<地图种子>:<人数>。");
        }

        return Generate(mapSeed, players, MapThemes.DefaultThemeId, CampaignScale.Compact2x2);
    }

    /// <summary>
    /// 按种子、人数、主题与战役规模生成链接档紧凑浮空岛（uiux-redesign-v3）：
    /// 中央圣域盐为 0（与改动前逐格一致），其余主题以互异非零盐混入四条地图随机子流；规格只写入分区行列，不改变岛几何。
    /// </summary>
    public static MapData Generate(ulong mapSeed, int players, string themeId, CampaignScale scale)
    {
        LinkMapId.RequirePlayers(players);
        string normalizedTheme = MapThemes.NormalizeId(themeId);
        _ = CampaignScales.Code(scale);
        return Cache.GetOrAdd((mapSeed, players, normalizedTheme, scale), static key => Layout(key.Seed, key.Players, key.ThemeId, key.Scale, overlaySurfaces: true).Map);
    }

    internal sealed record IslandGeneration(
        MapData Map,
        ImmutableArray<BoardTerrain> Boards,
        ImmutableHashSet<Coord> Ramps,
        int LayoutRedraws,
        int LowlandRedraws,
        ImmutableArray<Coord> IslandCells,
        ImmutableArray<int> CornerCuts,
        int BayCells,
        ImmutableHashSet<Coord> Lakes,
        ImmutableHashSet<Coord> RockClusters);

    internal static IslandGeneration GenerateDetailed(ulong mapSeed, int players, MapTier tier = MapTier.Small)
    {
        LinkMapId.RequirePlayers(players);
        if (tier == MapTier.Large)
        {
            throw new ArgumentOutOfRangeException(nameof(tier), tier, "大图档已移除。");
        }

        return Layout(mapSeed, players, MapThemes.DefaultThemeId, CampaignScale.Compact2x2, overlaySurfaces: true);
    }

    internal static MapData GenerateWithoutSurfaces(ulong mapSeed, int players, MapTier tier = MapTier.Small)
    {
        LinkMapId.RequirePlayers(players);
        if (tier == MapTier.Large)
        {
            throw new ArgumentOutOfRangeException(nameof(tier), tier, "大图档已移除。");
        }

        return Layout(mapSeed, players, MapThemes.DefaultThemeId, CampaignScale.Compact2x2, overlaySurfaces: false).Map;
    }

    private static IslandGeneration Layout(ulong mapSeed, int players, string themeId, CampaignScale scale, bool overlaySurfaces)
    {
        string id = LinkMapId.Format(mapSeed, players, themeId, scale);
        ulong effectiveSeed = mapSeed ^ MapThemes.SeedSaltOf(themeId);
        (int width, int height) = IslandSize(players);
        Island rect = Island.Rectangle(width, height);
        RandomStream rng = MapRandom.ForLinkLayout(effectiveSeed, players);
        RandomStream coast = MapRandom.ForLinkCoast(effectiveSeed, players);
        for (int layoutRedraw = 0; layoutRedraw <= MaxLayoutRedraws; layoutRedraw++)
        {
            if (TryLayout(rect, players, rng) is not { } layout)
            {
                continue;
            }

            Island island = Carve(rect, layout, coast);
            for (int lowlandRedraw = 0; lowlandRedraw <= MaxLowlandRedraws; lowlandRedraw++)
            {
                if (TryLowland(island, players, layout, rng, coast) is not { } lowland)
                {
                    continue;
                }

                BoardTerrain[] boards = overlaySurfaces
                    ? OverlaySurfaces(layout.Boards, MapRandom.ForLinkSurfaces(effectiveSeed, players))
                    : [.. layout.Boards];
                LandscapeOverlay landscape = SculptLandscape(island, players, layout, lowland, MapRandom.ForLinkLandscape(effectiveSeed, players));
                MapData map = Assemble(id, players, island, layout, boards, lowland, rocksAsSurface: true, landscape: landscape, themeId: themeId, scale: scale);

                MapValidationResult validation = MapValidator.Validate(map);
                if (!validation.IsValid)
                {
                    throw new MapGenerationException($"地图 {id} 未通过链接档静态校验（生成器缺陷）：{string.Join("；", validation.Failures)}");
                }

                return new IslandGeneration(map, [.. boards], layout.Ramps, layoutRedraw, lowlandRedraw, island.Cells(), island.CornerCuts, island.BayCells, lowland.Lakes, lowland.RockClusters);
            }
        }

        throw new MapGenerationException($"地图 {id} 的布局重抽 {MaxLayoutRedraws} 次仍未得到合规的浮空岛（生成器缺陷）。");
    }

    private sealed class Island
    {
        private readonly bool[] _mask;
        private readonly ImmutableArray<Coord> _cells;

        private Island(int width, int height, bool[] mask, ImmutableArray<int> cornerCuts, int bayCells)
        {
            Width = width;
            Height = height;
            _mask = mask;
            CornerCuts = cornerCuts;
            BayCells = bayCells;
            var cells = ImmutableArray.CreateBuilder<Coord>();
            for (int y = Margin; y < Margin + Height; y++)
            {
                for (int x = Margin; x < Margin + Width; x++)
                {
                    var c = new Coord(x, y);
                    if (mask[Index(c)])
                    {
                        cells.Add(c);
                    }
                }
            }

            _cells = cells.ToImmutable();
        }

        internal static Island Rectangle(int width, int height)
        {
            var mask = new bool[width * height];
            Array.Fill(mask, true);
            return new Island(width, height, mask, [], 0);
        }

        internal static Island FromMask(int width, int height, bool[] mask, ImmutableArray<int> cornerCuts, int bayCells) => new(width, height, mask, cornerCuts, bayCells);

        internal int Width { get; }
        internal int Height { get; }
        internal int CanvasWidth => Width + (2 * Margin);
        internal int CanvasHeight => Height + (2 * Margin);
        internal ImmutableArray<int> CornerCuts { get; }
        internal int BayCells { get; }
        internal int Count => _cells.Length;

        internal bool InRectangle(Coord c) => c.X >= Margin && c.X < Margin + Width && c.Y >= Margin && c.Y < Margin + Height;
        internal int Index(Coord c) => ((c.Y - Margin) * Width) + (c.X - Margin);
        internal bool Contains(Coord c) => InRectangle(c) && _mask[Index(c)];
        internal bool OnEdge(Coord c) => Contains(c) && Directions.Any(d => !Contains(Step(c, d, 1)));
        internal ImmutableArray<Coord> Cells() => _cells;

        internal MapData Preview()
        {
            var obstacles = ImmutableHashSet.CreateBuilder<Coord>();
            for (int y = 0; y < CanvasHeight; y++)
            {
                for (int x = 0; x < CanvasWidth; x++)
                {
                    var c = new Coord(x, y);
                    if (!Contains(c))
                    {
                        obstacles.Add(c);
                    }
                }
            }

            return new MapData
            {
                Id = "link-coast-preview",
                Width = CanvasWidth,
                Height = CanvasHeight,
                MaxPlayers = 4,
                Profile = MapProfile.Link,
                Obstacles = obstacles.ToImmutable(),
                BirthZones = [],
                ChokePoints = [],
                CentralEntrance = new Coord(0, 0),
            };
        }

        /// <summary>
        /// 出生座位（不消费随机）：6×6、距岛边 <see cref="EdgeGap"/>=1，按左下角先行后列。
        /// 2 人西、东各一（纵向居中，间距 10）；3 人西南、东南 + 北边横向居中（间距 11/7）；4 人四角（间距 11）。
        /// </summary>
        internal ImmutableArray<BoardPlate> Seats(int players)
        {
            int west = Margin + EdgeGap;
            int east = Margin + Width - EdgeGap - SeatSide;
            int south = Margin + EdgeGap;
            int north = Margin + Height - EdgeGap - SeatSide;
            Coord[] origins = players switch
            {
                2 => [new(west, Margin + ((Height - SeatSide) / 2)), new(east, Margin + ((Height - SeatSide) / 2))],
                3 => [new(west, south), new(east, south), new(Margin + ((Width - SeatSide) / 2), north)],
                _ => [new(west, south), new(east, south), new(west, north), new(east, north)],
            };
            return [.. origins.Select(o => new BoardPlate(o, SeatSide, SeatSide, BoardPlateKind.Birth))];
        }
    }

    private sealed record PlateLayout(
        ImmutableArray<BoardPlate> Plates,
        ImmutableArray<BoardTerrain> Boards,
        ImmutableHashSet<Coord> Ramps,
        ImmutableHashSet<Coord> RampOutlets)
    {
        internal bool InPlate(Coord c) => Plates.Any(p => p.Contains(c));
    }

    private sealed record Lowland(
        ImmutableHashSet<Coord> Water,
        ImmutableHashSet<Coord> Bridges,
        ImmutableHashSet<Coord> Forest,
        ImmutableHashSet<Coord> Rocks,
        ImmutableHashSet<Coord> Lakes,
        ImmutableHashSet<Coord> RockClusters);

    private static PlateLayout? TryLayout(Island island, int players, RandomStream rng)
    {
        if (PlacePlates(island, players, rng) is not { } rects)
        {
            return null;
        }

        BoardPlate[] plates = [.. rects.Select(r => r with { Theme = IslandThemes[rng.NextInt(IslandThemes.Length)] })];
        var boards = new BoardTerrain[plates.Length];
        for (int zone = 0; zone < plates.Length; zone++)
        {
            boards[zone] = DraftBoard(plates[zone], rng);
        }

        var ramps = ImmutableHashSet.CreateBuilder<Coord>();
        var outlets = ImmutableHashSet.CreateBuilder<Coord>();
        foreach (BoardTerrain board in boards)
        {
            int count = MinRamps + rng.NextInt(MaxRamps - MinRamps + 1);
            int[] sides = [0, 1, 2, 3];
            for (int i = sides.Length - 1; i > 0; i--)
            {
                int j = rng.NextInt(i + 1);
                (sides[i], sides[j]) = (sides[j], sides[i]);
            }

            int placed = 0;
            foreach (int side in sides)
            {
                if (placed == count)
                {
                    break;
                }

                List<Coord> spots = [.. RampSpots(board, side)];
                if (spots.Count == 0)
                {
                    continue;
                }

                Coord ramp = spots[rng.NextInt(spots.Count)];
                ramps.Add(ramp);
                outlets.Add(Step(ramp, Directions[side], 1));
                placed++;
            }

            if (placed < MinRamps)
            {
                return null;
            }
        }

        return new PlateLayout([.. plates], [.. boards], ramps.ToImmutable(), outlets.ToImmutable());
    }

    private static List<BoardPlate>? PlacePlates(Island island, int players, RandomStream rng)
    {
        (int min, int max) = NeutralPlateCount(players);
        int target = min + rng.NextInt(max - min + 1);
        List<BoardPlate> plates = [.. island.Seats(players)];
        int seats = plates.Count;
        var neutral = new List<BoardPlate>();
        int maxSide = players == 4 ? PlateMaxSide : PlateMinSide;
        while (neutral.Count < target)
        {
            int width = PlateMinSide + rng.NextInt(maxSide - PlateMinSide + 1);
            int height = PlateMinSide + rng.NextInt(maxSide - PlateMinSide + 1);
            List<BoardPlate> spots = PlateSpots(island, plates, width, height);
            if (spots.Count == 0 && (width, height) != (PlateMinSide, PlateMinSide))
            {
                spots = PlateSpots(island, plates, PlateMinSide, PlateMinSide);
            }

            BoardPlate? chosen = spots.Count == 0 ? null : spots[rng.NextInt(spots.Count)];
            if (chosen is not { } plate)
            {
                break;
            }

            plates.Add(plate);
            neutral.Add(plate);
        }

        return neutral.Count >= min
            ? [.. plates.Take(seats).OrderBy(p => p.Origin.Y).ThenBy(p => p.Origin.X), .. neutral.OrderBy(p => p.Origin.Y).ThenBy(p => p.Origin.X)]
            : null;
    }

    private static List<BoardPlate> PlateSpots(Island island, List<BoardPlate> placed, int width, int height)
    {
        int low = Margin + EdgeGap;
        int highX = Margin + island.Width - EdgeGap - width;
        int highY = Margin + island.Height - EdgeGap - height;
        HashSet<int> xs = [low, highX, Margin + ((island.Width - width) / 2), .. placed.Select(p => p.Origin.X + p.Width + PlateGap), .. placed.Select(p => p.Origin.X - PlateGap - width)];
        HashSet<int> ys = [low, highY, Margin + ((island.Height - height) / 2), .. placed.Select(p => p.Origin.Y + p.Height + PlateGap), .. placed.Select(p => p.Origin.Y - PlateGap - height)];
        var spots = new List<BoardPlate>();
        foreach (int y in ys.Where(y => y >= low && y <= highY).Order())
        {
            foreach (int x in xs.Where(x => x >= low && x <= highX).Order())
            {
                var plate = new BoardPlate(new Coord(x, y), width, height, BoardPlateKind.Public);
                if (placed.All(p => MapValidator.PlatesApart(p, plate, PlateGap)))
                {
                    spots.Add(plate);
                }
            }
        }

        return spots;
    }

    private static IEnumerable<Coord> RampSpots(BoardTerrain board, int side)
    {
        BoardPlate plate = board.Plate;
        int left = plate.Origin.X, right = plate.Origin.X + plate.Width - 1, bottom = plate.Origin.Y, top = plate.Origin.Y + plate.Height - 1;
        foreach (Coord c in plate.Cells().Where(plate.OnRim))
        {
            bool onSide = side switch
            {
                0 => c.Y == bottom,
                1 => c.Y == top,
                2 => c.X == left,
                _ => c.X == right,
            };
            bool corner = (c.X == left || c.X == right) && (c.Y == bottom || c.Y == top);
            Coord inward = Step(c, Directions[side], -1);
            if (onSide && !corner
                && !board.Rocks.Contains(c) && !board.Surfaces.ContainsKey(c)
                && !board.Rocks.Contains(inward) && board.Surfaces.GetValueOrDefault(inward) != Surface.DeepWater)
            {
                yield return c;
            }
        }
    }

    private static Lowland? TryLowland(Island island, int players, PlateLayout layout, RandomStream rng, RandomStream coast)
    {
        var water = new HashSet<Coord>();
        var bridges = new HashSet<Coord>();
        int rivers = players switch
        {
            2 => 1,
            3 => 1 + rng.NextInt(2),
            _ => 2,
        };
        for (int k = 0; k < rivers; k++)
        {
            bool placed = false;
            for (int redraw = 0; !placed && redraw <= MaxRiverRedraws; redraw++)
            {
                if (DrawRiver(island, players, layout, water, rng) is not { } river)
                {
                    continue;
                }

                Coord[] inner = [.. river.Skip(1).Take(river.Count - 2)];
                bool Bank(Coord c) => island.Contains(c) && !layout.InPlate(c) && !water.Contains(c) && !river.Contains(c);
                Coord[] straight = [.. Enumerable.Range(1, river.Count - 2)
                    .Where(i => river[i - 1].X == river[i + 1].X || river[i - 1].Y == river[i + 1].Y)
                    .Where(i => river[i - 1].X == river[i + 1].X ? Bank(new Coord(river[i].X - 1, river[i].Y)) && Bank(new Coord(river[i].X + 1, river[i].Y)) : Bank(new Coord(river[i].X, river[i].Y - 1)) && Bank(new Coord(river[i].X, river[i].Y + 1)))
                    .Select(i => river[i])];
                Coord[] twoBanks = [.. inner.Where(c => Directions.Count(d => Bank(Step(c, d, 1))) >= 2)];
                Coord[] pool = straight.Any(a => straight.Any(b => b != a && !Adjacency.AreAdjacent(a, b))) ? straight : twoBanks;
                if (pool.Length == 0)
                {
                    continue;
                }

                Coord first = pool[rng.NextInt(pool.Length)];
                Coord[] apart = [.. pool.Where(c => c != first && !Adjacency.AreAdjacent(c, first))];
                if (apart.Length == 0)
                {
                    apart = [.. twoBanks.Where(c => c != first && !Adjacency.AreAdjacent(c, first))];
                }

                if (apart.Length == 0)
                {
                    continue;
                }

                Coord second = apart[rng.NextInt(apart.Length)];
                HashSet<Coord> widened = WidenRiver(island, layout, water, river, [first, second], coast);
                HashSet<Coord> trialWater = [.. water, .. river, .. widened];
                HashSet<Coord> trialBridges = [.. bridges, first, second];
                bool split = !MapValidator.LibertySplit(Assemble("link-island-preview", players, island, layout, layout.Boards, new Lowland([.. trialWater], [.. trialBridges], [], [], [], []))).IsEmpty;
                if (split)
                {
                    continue;
                }

                water = trialWater;
                bridges = trialBridges;
                placed = true;
            }

            if (!placed)
            {
                return null;
            }
        }

        int plateNonPlayable = layout.Boards.Sum(b => b.Rocks.Count + b.Surfaces.Count(kv => kv.Value == Surface.DeepWater && !b.Bridges.Contains(kv.Key)));
        var lakes = new HashSet<Coord>();
        var rockClusters = new HashSet<Coord>();
        if (!PlaceClusters(island, layout, water, bridges, lakes, rockClusters, plateNonPlayable, coast))
        {
            return null;
        }

        var rocks = new HashSet<Coord>();
        bool Free(Coord c) => island.OnEdge(c) && !layout.InPlate(c) && !water.Contains(c) && !layout.RampOutlets.Contains(c) && !lakes.Contains(c) && !rockClusters.Contains(c);
        bool Land(Coord c) => island.Contains(c) && !layout.InPlate(c) && !lakes.Contains(c) && !rockClusters.Contains(c) && !rocks.Contains(c) && (!water.Contains(c) || bridges.Contains(c));
        var forest = new HashSet<Coord>();
        foreach (Coord c in island.Cells().Where(Free))
        {
            if (rng.NextInt(5) == 0)
            {
                forest.Add(c);
            }
        }

        int rockCount = 1 + rng.NextInt(players);
        for (int k = 0; k < rockCount; k++)
        {
            List<Coord> spots = [.. island.Cells().Where(c => Free(c) && !forest.Contains(c) && !rocks.Contains(c)
                && !bridges.Any(b => Adjacency.AreAdjacent(b, c)) && !rockClusters.Any(r => Adjacency.AreAdjacent(r, c)) && RingConnected([c], Land))];
            if (spots.Count == 0)
            {
                break;
            }

            rocks.Add(spots[rng.NextInt(spots.Count)]);
        }

        var lowland = new Lowland([.. water], [.. bridges], [.. forest], [.. rocks], [.. lakes], [.. rockClusters]);
        MapData preview = Assemble("link-island-preview", players, island, layout, layout.Boards, lowland);
        return MapValidator.LibertySplit(preview).IsEmpty ? lowland : null;
    }

    private static HashSet<Coord> WidenRiver(Island island, PlateLayout layout, HashSet<Coord> others, List<Coord> river, Coord[] bridges, RandomStream coast)
    {
        bool left = coast.NextInt(2) == 0;
        var sides = new HashSet<Coord>();
        Coord? previous = null;
        for (int i = 1; i < river.Count - 1; i++)
        {
            Coord here = river[i];
            int heading = Directions.IndexOf((here.X - river[i - 1].X, here.Y - river[i - 1].Y));
            Coord side = Step(here, Directions[left ? Left(heading) : Right(heading)], 1);
            bool roll = coast.NextInt(RiverWidenOdds) != 0;
            if (!roll || bridges.Contains(here)
                || !island.Contains(side) || island.OnEdge(side) || layout.InPlate(side) || layout.RampOutlets.Contains(side) || others.Contains(side) || river.Contains(side) || sides.Contains(side)
                || layout.Plates.Any(p => UnderCliff(p, side))
                || bridges.Any(b => Adjacency.AreAdjacent(b, side))
                || others.Any(w => Adjacency.AreAdjacent(w, side))
                || river.Any(r => r != here && Adjacency.AreAdjacent(r, side))
                || sides.Any(s => s != previous && Adjacency.AreAdjacent(s, side)))
            {
                previous = null;
                continue;
            }

            sides.Add(side);
            previous = side;
        }

        return sides;
    }

    private static List<Coord>? DrawRiver(Island island, int players, PlateLayout layout, HashSet<Coord> water, RandomStream rng)
    {
        int reach = RiverReachOf(players);
        bool Open(Coord c) => island.Contains(c) && !layout.InPlate(c) && !layout.RampOutlets.Contains(c) && !water.Contains(c)
            && !water.Any(w => Adjacency.AreAdjacent(w, c));
        bool Cliff(Coord c) => layout.Plates.Any(p => UnderCliff(p, c));
        List<Coord> starts = [.. island.Cells().Where(c => island.OnEdge(c) && Open(c) && !Cliff(c))];
        if (starts.Count == 0)
        {
            return null;
        }

        Coord start = starts[rng.NextInt(starts.Count)];
        List<int> inward = [.. Enumerable.Range(0, Directions.Length).Where(d => !island.Contains(Step(start, Directions[d], -1)) && Open(Step(start, Directions[d], 1)) && !island.OnEdge(Step(start, Directions[d], 1)) && !Cliff(Step(start, Directions[d], 1)))];
        if (inward.Count == 0)
        {
            inward = [.. Enumerable.Range(0, Directions.Length).Where(d => !island.Contains(Step(start, Directions[d], -1)) && Open(Step(start, Directions[d], 1)) && !island.OnEdge(Step(start, Directions[d], 1)))];
            if (inward.Count == 0)
            {
                return null;
            }
        }

        int heading = inward[rng.NextInt(inward.Count)];
        List<Coord> path = [start];
        for (int step = 0; step < 2 * (island.Width + island.Height); step++)
        {
            Coord here = path[^1];
            bool Next(Coord c) => Open(c) && !path.Contains(c) && !path.Take(path.Count - 1).Any(p => Adjacency.AreAdjacent(p, c))
                && (path.Count + 1 >= MinRiverLength || !island.OnEdge(c));
            int roll = rng.NextInt(6);
            int[] order = roll < 4 ? [heading, Left(heading), Right(heading)] : roll == 4 ? [Left(heading), heading, Right(heading)] : [Right(heading), heading, Left(heading)];
            int chosen = Array.FindIndex(order, d => Next(Step(here, Directions[d], 1)));
            if (chosen < 0)
            {
                return path.Count >= MinRiverLength && path.Count < 2 * (island.Width + island.Height) ? path : null;
            }

            heading = order[chosen];
            Coord next = Step(here, Directions[heading], 1);
            path.Add(next);
            if ((path.Count >= MinRiverLength && island.OnEdge(next)) || (path.Count >= reach && Cliff(next)))
            {
                return path;
            }
        }

        return path.Count >= MinRiverLength ? path : null;
    }

    private static Coord Step(Coord c, (int Dx, int Dy) d, int k) => new(c.X + (d.Dx * k), c.Y + (d.Dy * k));
    private static int Left(int d) => d switch { 0 => 3, 1 => 2, 2 => 0, _ => 1 };
    private static int Right(int d) => d switch { 0 => 2, 1 => 3, 2 => 1, _ => 0 };

    private static bool UnderCliff(BoardPlate p, Coord c) =>
        Math.Max(Math.Max(p.Origin.X - c.X, c.X - (p.Origin.X + p.Width - 1)), 0) + Math.Max(Math.Max(p.Origin.Y - c.Y, c.Y - (p.Origin.Y + p.Height - 1)), 0) == 1;

    private static MapData Assemble(
        string id,
        int players,
        Island island,
        PlateLayout layout,
        IReadOnlyList<BoardTerrain> boards,
        Lowland lowland,
        bool rocksAsSurface = false,
        LandscapeOverlay? landscape = null,
        string themeId = MapThemes.DefaultThemeId,
        CampaignScale scale = CampaignScale.Compact2x2)
    {
        ImmutableHashSet<Coord> rocks = [.. boards.SelectMany(b => b.Rocks), .. lowland.Rocks, .. lowland.RockClusters];
        var obstacles = ImmutableHashSet.CreateBuilder<Coord>();
        for (int y = 0; y < island.CanvasHeight; y++)
        {
            for (int x = 0; x < island.CanvasWidth; x++)
            {
                var c = new Coord(x, y);
                if (!island.Contains(c) || (!rocksAsSurface && rocks.Contains(c)))
                {
                    obstacles.Add(c);
                }
            }
        }

        IEnumerable<KeyValuePair<Coord, Surface>> rockSurfaces = rocksAsSurface ? rocks.Order().Select(c => KeyValuePair.Create(c, Surface.Rock)) : [];
        ImmutableDictionary<Coord, int> heights = layout.Plates
            .SelectMany(p => p.Cells())
            .ToImmutableDictionary(c => c, c => layout.Ramps.Contains(c) ? 1 : 2);
        if (landscape is not null)
        {
            ImmutableDictionary<Coord, int>.Builder hb = heights.ToBuilder();
            foreach ((Coord c, int hVal) in landscape.Heights)
            {
                hb.TryAdd(c, hVal);
            }

            heights = hb.ToImmutable();
        }

        ImmutableDictionary<Coord, Surface> surfaces = boards.SelectMany(b => b.Surfaces)
            .Concat(lowland.Water.Select(c => KeyValuePair.Create(c, Surface.DeepWater)))
            .Concat(lowland.Lakes.Select(c => KeyValuePair.Create(c, Surface.DeepWater)))
            .Concat(lowland.Forest.Select(c => KeyValuePair.Create(c, Surface.Forest)))
            .Concat(rockSurfaces)
            .ToImmutableDictionary();
        if (landscape is not null)
        {
            ImmutableDictionary<Coord, Surface>.Builder sb = surfaces.ToBuilder();
            foreach ((Coord c, Surface sVal) in landscape.Surfaces)
            {
                sb.TryAdd(c, sVal);
            }

            surfaces = sb.ToImmutable();
        }

        var terrain = new TerrainData(
            heights,
            surfaces,
            [.. boards.SelectMany(b => b.Bridges), .. lowland.Bridges],
            [.. boards.SelectMany(b => b.Fences)]);

        var map = new MapData
        {
            Id = id,
            Width = island.CanvasWidth,
            Height = island.CanvasHeight,
            MaxPlayers = players,
            Profile = MapProfile.Link,
            Tier = MapTier.Small,
            ThemeId = themeId,
            SectorCols = CampaignScales.SectorCols(scale),
            SectorRows = CampaignScales.SectorRows(scale),
            Obstacles = obstacles.ToImmutable(),
            TerrainData = terrain,
            BirthZones = [.. layout.Plates.Where(p => p.Kind == BoardPlateKind.Birth).Select(p => (ImmutableHashSet<Coord>)[.. p.CoreCells()])],
            Boards = layout.Plates,
            ChokePoints = [],
            CentralEntrance = new Coord(0, 0),
            MapVersion = 0,
        };
        return map with { CentralEntrance = CentralEntranceOf(map, island) };
    }

    private static Coord CentralEntranceOf(MapData map, Island island)
    {
        var centre = new Coord(Margin + ((island.Width - 1) / 2), Margin + ((island.Height - 1) / 2));
        if (map.IsLand(centre))
        {
            return centre;
        }

        return island.Cells()
            .Where(c => map.IsLand(c) && map.HeightAt(c) == 0)
            .OrderBy(c => Math.Abs(c.X - centre.X) + Math.Abs(c.Y - centre.Y))
            .ThenBy(c => c.Y)
            .ThenBy(c => c.X)
            .First();
    }
}
