using Siege.Core.Board;
using Siege.Core.Board.Maps;
using Siege.Core.Determinism;
using Xunit.Abstractions;

namespace Siege.Core.Tests.LinkMapGeneration;

/// <summary>
/// 规格：openspec/specs/link-map-generation —— Requirement: 岛形（任务 10-31-map-coastline 裁决 1–3、5）：矩形切四角（直角边 4–7，有平台的角封顶）再沿边咬海湾（深 1–4、长 3–9），
/// 不挖内部虚空、掩码 4 邻连通；座位 + 2、中立平台 + 3、坡道朝外格不被海湾咬；非可落子格占岛面 25%–35%；只读岸线子流、同标识同岛形。
/// 种子 1–20 × 人数 2 / 3 / 4。岛面有两个口径：生成器的掩码（<see cref="LinkMapGenerator.IslandGeneration.IslandCells"/>）与测试内独立求的留白泛洪（<see cref="浮空岛布局Tests.IslandOf"/>，
/// 与 Godot 段 G 同一定义）——两者只差贴岸的零星岩石（掩码内、但与留白连通），占比按留白泛洪口径算。湖泊 / 岩区的格数、内陆、河道宽度见 浮空岛布局Tests。
/// </summary>
/// <remarks>
/// 保护区只断言代码保证的部分（map-coastline 段 F 实测）：海湾不咬保护区、平台格与坡道朝外格不被切角 / 海湾 / 湖泊 / 岩区占用。
/// 湖泊 / 岩区（map-coastline 裁决 F1）：座位外 2 格那一圈不放；中立平台外 3 格那一圈允许（样本里确实放到了，防止排除范围被误扩到中立平台）。
/// 变异验证（段 F 实跑，过滤 岛形Tests，共 16 条用例；裁决 F1 加一条后 19 条）：记录在各方法注释里。
/// </remarks>
public class 岛形Tests(ITestOutputHelper output)
{
    private const int M = 2;

    public static IEnumerable<object[]> Players() => [[2], [3], [4]];

    private static IEnumerable<(ulong Seed, LinkMapGenerator.IslandGeneration Gen)> Generations(int players)
    {
        for (ulong seed = 1; seed <= 20; seed++)
        {
            yield return (seed, LinkMapGenerator.GenerateDetailed(seed, players));
        }
    }

    /// <summary>格到第 <paramref name="corner"/> 角（西南 0、东南 1、西北 2、东北 3）两条边的距离之和（测试内独立算式；小于该角切角即在切角三角里）。</summary>
    private static int CornerDistance(Coord c, (int W, int H) size, int corner)
    {
        int dx = corner is 0 or 2 ? c.X - M : M + size.W - 1 - c.X;
        int dy = corner is 0 or 1 ? c.Y - M : M + size.H - 1 - c.Y;
        return dx + dy;
    }

    private static bool InCornerCut(Coord c, (int W, int H) size, IReadOnlyList<int> cuts) =>
        Enumerable.Range(0, 4).Any(k => CornerDistance(c, size, k) < cuts[k]);

    private static bool InRectangle(Coord c, (int W, int H) size) => c.X >= M && c.X < M + size.W && c.Y >= M && c.Y < M + size.H;

    /// <summary>平台外圈非角格朝外的格（坐标算术）；角格或不在外圈为 <c>null</c>。</summary>
    private static Coord? Outward(BoardPlate p, Coord c)
    {
        int l = p.Origin.X, r = p.Origin.X + p.Width - 1, b = p.Origin.Y, t = p.Origin.Y + p.Height - 1;
        bool corner = (c.X == l || c.X == r) && (c.Y == b || c.Y == t);
        return corner ? null
            : c.X == l ? new Coord(c.X - 1, c.Y)
            : c.X == r ? new Coord(c.X + 1, c.Y)
            : c.Y == b ? new Coord(c.X, c.Y - 1)
            : c.Y == t ? new Coord(c.X, c.Y + 1)
            : null;
    }

    [Theory]
    [MemberData(nameof(Players))]
    public void 非可落子格占岛面比例在紧凑区间(int players)
    {
        // compact-map-redesign：非可落子格（障碍 + 未架桥深水，外加岩石地表）占岛面约 18%–30%。
        var permille = new List<int>();
        foreach ((ulong seed, LinkMapGenerator.IslandGeneration gen) in Generations(players))
        {
            MapData map = gen.Map;
            HashSet<Coord> face = 浮空岛布局Tests.IslandOf(map);
            int nonPlayable = face.Count(c => !map.IsLand(c) || map.SurfaceAt(c) == Surface.Rock);
            Assert.True(nonPlayable * 100 >= 15 * face.Count && nonPlayable * 100 <= 32 * face.Count,
                $"link:{seed}:{players}：非可落子 {nonPlayable} / 岛面 {face.Count}");
            Assert.All(map.AllCoords().Where(map.IsLand), c => Assert.Contains(c, face));   // 可落子格都在岛面上（分子分母同一片）
            permille.Add(nonPlayable * 1000 / face.Count);
        }

        permille.Sort();
        output.WriteLine($"{players} 人 种子 1–20：非可落子占岛面 最小 {permille[0]}‰ 中位 {permille[permille.Count / 2]}‰ 最大 {permille[^1]}‰");
    }

    [Theory]
    [MemberData(nameof(Players))]
    public void 岛面四邻连通且没有内部虚空(int players)
    {
        // 裁决 1：只啃岛缘、不挖内部虚空；掩码 4 邻连通。掩码外（岛外、切角、海湾）全是障碍，且全部与留白连通（留白泛洪求出的岛面 ⊆ 掩码）。
        // terrain-bonus 段 B（裁决 1 / 2，实现决策 J1）：障碍只剩虚空——掩码内一格障碍都没有（原先贴岸的零星岩石是掩码内的障碍、被留白泛洪划成虚空；现在岩石是地表），
        // 所以留白泛洪的岛面恰等于掩码。
        // 变异：DraftCoast 返回前在掩码中间一行挖 2 格洞 → 本条 ×3 红（同批 保护区 / 切角海湾 / 占比 一起红，共 10）。掩码不连通这一半没有单独变异：掩码断开即可落子格断开，生成器自检先抛异常。
        (int W, int H) size = LinkMapGenerator.IslandSize(players);
        foreach ((ulong seed, LinkMapGenerator.IslandGeneration gen) in Generations(players))
        {
            string at = $"link:{seed}:{players}";
            MapData map = gen.Map;
            HashSet<Coord> mask = [.. gen.IslandCells];
            HashSet<Coord> face = 浮空岛布局Tests.IslandOf(map);
            Assert.All(mask, c => Assert.True(InRectangle(c, size), $"{at}：掩码格 {c.ToNotation()} 越出外接矩形"));
            Assert.All(map.AllCoords().Where(c => !mask.Contains(c)), c => Assert.True(map.Obstacles.Contains(c), $"{at}：掩码外 {c.ToNotation()} 不是障碍"));
            Assert.True(face.IsSubsetOf(mask), $"{at}：留白泛洪的岛面越出掩码（掩码外有不与留白连通的格，即内部虚空）");
            Assert.All(mask, c => Assert.False(map.Obstacles.Contains(c), $"{at}：掩码内 {c.ToNotation()} 是障碍（障碍只许是虚空）"));
            Assert.True(face.SetEquals(mask), $"{at}：留白泛洪的岛面（{face.Count}）与掩码（{mask.Count}）不等");

            // 掩码 4 邻连通（测试内独立泛洪）。
            var reached = new HashSet<Coord> { gen.IslandCells[0] };
            var queue = new Queue<Coord>(reached);
            while (queue.Count > 0)
            {
                foreach (Coord n in Adjacency.Neighbors(map.Width, map.Height, queue.Dequeue()))
                {
                    if (mask.Contains(n) && reached.Add(n))
                    {
                        queue.Enqueue(n);
                    }
                }
            }

            Assert.True(reached.Count == mask.Count, $"{at}：掩码分成多片（首片 {reached.Count} / {mask.Count}）");
        }
    }

    [Theory]
    [MemberData(nameof(Players))]
    public void 切角1到3且海湾从岸线向内咬(int players)
    {
        (int W, int H) size = LinkMapGenerator.IslandSize(players);
        var cutsSeen = new SortedSet<int>();
        int baysTotal = 0;
        foreach ((ulong seed, LinkMapGenerator.IslandGeneration gen) in Generations(players))
        {
            string at = $"link:{seed}:{players}";
            Assert.Equal(4, gen.CornerCuts.Length);
            Assert.All(gen.CornerCuts, k => Assert.InRange(k, 1, 3));
            cutsSeen.UnionWith(gen.CornerCuts);

            HashSet<Coord> mask = [.. gen.IslandCells];
            Coord[] bays = [.. Enumerable.Range(M, size.H).SelectMany(y => Enumerable.Range(M, size.W).Select(x => new Coord(x, y)))
                .Where(c => !mask.Contains(c) && !InCornerCut(c, size, gen.CornerCuts))];
            Assert.Equal(gen.BayCells, bays.Length);
            baysTotal += bays.Length;
            foreach (Coord c in bays)
            {
                int[] distance = [c.Y - M, M + size.H - 1 - c.Y, c.X - M, M + size.W - 1 - c.X];   // 南、北、西、东；0 = 岸格
                int edge = Array.IndexOf(distance, distance.Min());
                Assert.True(distance[edge] < 2, $"{at}：海湾格 {c.ToNotation()} 深 {distance[edge] + 1}");
                (int dx, int dy) = edge switch { 0 => (0, -1), 1 => (0, 1), 2 => (-1, 0), _ => (1, 0) };
                for (int j = 1; j <= distance[edge]; j++)
                {
                    Assert.DoesNotContain(new Coord(c.X + (dx * j), c.Y + (dy * j)), mask);
                }
            }
        }

        Assert.True(baysTotal > 0, $"样本口径：{players} 人 20 张图没有海湾");

        output.WriteLine($"{players} 人切角取到：{string.Join("/", cutsSeen)}");
        if (players < 4)
        {
            Assert.True(cutsSeen.Max > 1, $"样本口径：{players} 人 20 张图切角只取到 {string.Join("/", cutsSeen)}");
        }
    }

    [Theory]
    [MemberData(nameof(Players))]
    public void 保护区不被海湾咬且平台与坡道口不被内陆要素占用(int players)
    {
        // EdgeGap = 1, PlateGap = 2。
        (int W, int H) size = LinkMapGenerator.IslandSize(players);
        foreach ((ulong seed, LinkMapGenerator.IslandGeneration gen) in Generations(players))
        {
            string at = $"link:{seed}:{players}";
            MapData map = gen.Map;
            HashSet<Coord> mask = [.. gen.IslandCells];
            var guarded = new HashSet<Coord>();
            foreach (BoardPlate p in map.Boards)
            {
                int gap = p.Kind == BoardPlateKind.Birth ? 1 : 2;
                for (int y = p.Origin.Y - gap; y < p.Origin.Y + p.Height + gap; y++)
                {
                    for (int x = p.Origin.X - gap; x < p.Origin.X + p.Width + gap; x++)
                    {
                        if (InRectangle(new Coord(x, y), size))
                        {
                            guarded.Add(new Coord(x, y));
                        }
                    }
                }
            }

            Coord[] outlets = [.. map.Boards.SelectMany(p => p.Cells().Where(c => map.IsLand(c) && map.HeightAt(c) == 1).Select(c => Outward(p, c)!.Value))];
            Assert.NotEmpty(outlets);
            Assert.All(guarded, c => Assert.True(mask.Contains(c) || InCornerCut(c, size, gen.CornerCuts), $"{at}：保护区格 {c.ToNotation()} 被海湾咬掉"));
            Coord[] kept = [.. map.Boards.SelectMany(p => p.Cells()), .. outlets];
            Assert.All(kept, c => Assert.True(mask.Contains(c), $"{at}：平台 / 坡道朝外格 {c.ToNotation()} 不在岛上"));
            Assert.All(kept, c => Assert.False(gen.Lakes.Contains(c) || gen.RockClusters.Contains(c), $"{at}：平台 / 坡道朝外格 {c.ToNotation()} 被湖泊 / 岩区占用"));
            Assert.All(outlets, c => Assert.True(map.IsLand(c) && map.HeightAt(c) == 0, $"{at}：坡道朝外格 {c.ToNotation()} 不是可落子低地"));
        }
    }

    [Theory]
    [MemberData(nameof(Players))]
    public void 座位外1格不放湖泊岩区且中立平台外圈允许(int players)
    {
        int neutralRingCells = 0;
        foreach ((ulong seed, LinkMapGenerator.IslandGeneration gen) in Generations(players))
        {
            string at = $"link:{seed}:{players}";
            MapData map = gen.Map;
            HashSet<Coord> SeatOrNeutralRing(BoardPlateKind kind, int gap) =>
            [
                .. map.Boards.Where(p => kind == BoardPlateKind.Birth ? p.Kind == BoardPlateKind.Birth : p.Kind != BoardPlateKind.Birth)
                    .SelectMany(p => Enumerable.Range(p.Origin.Y - gap, p.Height + (2 * gap))
                        .SelectMany(y => Enumerable.Range(p.Origin.X - gap, p.Width + (2 * gap)).Select(x => new Coord(x, y))))
                    .Where(map.Contains),
            ];

            HashSet<Coord> seatRing = SeatOrNeutralRing(BoardPlateKind.Birth, 1);
            Assert.Equal(players, map.Boards.Count(p => p.Kind == BoardPlateKind.Birth));
            Assert.All(seatRing, c => Assert.False(gen.Lakes.Contains(c), $"{at}：座位外 1 格 {c.ToNotation()} 是湖泊"));
            Assert.All(seatRing, c => Assert.False(gen.RockClusters.Contains(c), $"{at}：座位外 1 格 {c.ToNotation()} 是岩区"));
            neutralRingCells += SeatOrNeutralRing(BoardPlateKind.Public, 2).Count(c => !seatRing.Contains(c) && (gen.Lakes.Contains(c) || gen.RockClusters.Contains(c)));
        }

        output.WriteLine($"{players} 人 种子 1–20：中立平台外 2 格内（不含座位外 1 格）的湖泊 / 岩区格 共 {neutralRingCells}");
        Assert.True(neutralRingCells > 0, $"样本口径：{players} 人 20 张图中立平台外 2 格内一格湖泊 / 岩区都没有");
    }

    [Theory]
    [MemberData(nameof(Players))]
    public void 岩石是可落子地表且只在合规位置(int players)
    {
        int plateRocks = 0, clusterRocks = 0, edgeRocks = 0;
        for (ulong seed = 1; seed <= 20UL; seed++)
        {
            string at = LinkMapId.Format(seed, players);
            LinkMapGenerator.IslandGeneration gen = LinkMapGenerator.GenerateDetailed(seed, players);
            MapData map = gen.Map;
            HashSet<Coord> mask = [.. gen.IslandCells];
            HashSet<Coord> rocks = [.. map.AllCoords().Where(c => map.SurfaceAt(c) == Surface.Rock)];
            HashSet<Coord> fromPlates = [.. gen.Boards.SelectMany(b => b.Rocks)];
            Coord[] edge = [.. rocks.Where(c => !fromPlates.Contains(c) && !gen.RockClusters.Contains(c))];

            Assert.All(rocks, c => Assert.True(map.IsPlayable(c) && map.IsLand(c) && !map.Obstacles.Contains(c), $"{at}：岩石 {c.ToNotation()} 不是可落子陆地"));
            Assert.True(fromPlates.IsSubsetOf(rocks) && gen.RockClusters.IsSubsetOf(rocks), $"{at}：生成器的平台岩石 / 岩区没有全部写成岩石地表");
            Assert.All(edge, c => Assert.True(mask.Contains(c) && Adjacency.Neighbors(map.Width, map.Height, c).Any(n => !mask.Contains(n)), $"{at}：岩石 {c.ToNotation()} 不属于任何来源（不是平台岩石、岩区，也不贴岸）"));

            HashSet<Coord> ramps = [.. gen.Ramps];
            HashSet<Coord> outlets = [.. map.Boards.SelectMany(p => p.Cells().Where(ramps.Contains).Select(c => Outward(p, c)!.Value))];
            HashSet<Coord> seatRing = [.. map.BirthBoards().SelectMany(p => Enumerable.Range(p.Origin.Y - 1, p.Height + 2).SelectMany(y => Enumerable.Range(p.Origin.X - 1, p.Width + 2).Select(x => new Coord(x, y))))];
            foreach (Coord c in rocks)
            {
                Assert.False(map.BirthZoneOf(c) is not null || ramps.Contains(c) || outlets.Contains(c) || map.HasBridge(c), $"{at}：岩石 {c.ToNotation()} 在出生区 / 坡道 / 坡道朝外格 / 桥上");
                BoardPlate[] onPlate = [.. map.Boards.Where(q => q.Contains(c))];
                if (onPlate.Length > 0)
                {
                    BoardPlate p = onPlate[0];
                    Assert.True(fromPlates.Contains(c) && p.InMiddleBand(c) && map.HeightAt(c) == 2, $"{at}：平台岩石 {c.ToNotation()} 不在中间带或高度不是 2");
                }
                else
                {
                    Assert.True(!fromPlates.Contains(c) && map.HeightAt(c) == 0, $"{at}：低地岩石 {c.ToNotation()} 高度不是 0");
                }
            }

            Assert.All(gen.RockClusters, c => Assert.False(seatRing.Contains(c), $"{at}：岩区 {c.ToNotation()} 在座位外 1 格内"));
            plateRocks += fromPlates.Count;
            clusterRocks += gen.RockClusters.Count;
            edgeRocks += edge.Length;
        }

        output.WriteLine($"{players} 人：平台岩石 {plateRocks}、岩区 {clusterRocks}、岛缘零星岩石 {edgeRocks}");
        Assert.True(clusterRocks > 0 && edgeRocks > 0, "样本口径：低地岩石都要出现");
    }

    [Theory]
    [MemberData(nameof(Players))]
    public void 同标识两次生成岛形逐格相同(int players)
    {
        // 裁决 5 / 规格 Requirement 岛形「确定性」：同一 (种子, 人数) 两次生成，掩码、切角、海湾格数、湖泊、岩区与整张地图逐格相同（GenerateDetailed 不缓存，两次是真生成）。
        foreach (ulong seed in new ulong[] { 1, 7, 12345 })
        {
            LinkMapGenerator.IslandGeneration a = LinkMapGenerator.GenerateDetailed(seed, players);
            LinkMapGenerator.IslandGeneration b = LinkMapGenerator.GenerateDetailed(seed, players);
            Assert.NotSame(a.Map, b.Map);
            Assert.Equal(a.IslandCells, b.IslandCells);
            Assert.Equal(a.CornerCuts, b.CornerCuts);
            Assert.Equal(a.BayCells, b.BayCells);
            Assert.True(a.Lakes.SetEquals(b.Lakes));
            Assert.True(a.RockClusters.SetEquals(b.RockClusters));
            Assert.Equal(MapFile.ToJson(a.Map), MapFile.ToJson(b.Map));
            Assert.Equal(MapFile.ToJson(LinkMapGenerator.Generate(seed, players)), MapFile.ToJson(a.Map));
        }

        // 样本口径：不同种子的岛形不同（上面的"相同"不是因为岛形恒定）。
        Assert.NotEqual(LinkMapGenerator.GenerateDetailed(1, players).IslandCells, LinkMapGenerator.GenerateDetailed(2, players).IslandCells);
    }

    [Fact]
    public void 岸线子流与布局子流新地表子流互不扰动()
    {
        // map-coastline：岸线与内陆要素只读独立子流 MapRandom.ForLinkCoast（只由地图种子与人数派生、域常量不同）——同种子可复现；与布局流、新地表流、对局各条命名子流都不同构。
        foreach (ulong seed in new ulong[] { 1, 7, 12345 })
        {
            ulong[] coast = Take(MapRandom.ForLinkCoast(seed, 4), 8);
            Assert.Equal(coast, Take(MapRandom.ForLinkCoast(seed, 4), 8));
            Assert.NotEqual(Take(MapRandom.ForLinkLayout(seed, 4), 8), coast);
            Assert.NotEqual(Take(MapRandom.ForLinkSurfaces(seed, 4), 8), coast);
            Assert.NotEqual(Take(MapRandom.ForLinkCoast(seed + 1, 4), 8), coast);
            Assert.NotEqual(Take(MapRandom.ForLinkCoast(seed, 2), 8), coast);
            var game = new GameSeed(seed);
            foreach (string name in new[] { GameSeed.RelicSpawn(4), GameSeed.Recruit, GameSeed.Setup, GameSeed.FlagPick, GameSeed.CarryAi })
            {
                Assert.NotEqual(Take(game.Stream(name), 8), coast);
            }
        }

        Assert.Equal("map-link-coast", MapRandom.ForLinkCoast(1, 4).Name);
        Assert.Contains("MapRandom.ForLinkCoast(", File.ReadAllText(Path.Combine(TestPaths.RepoRoot(), "src", "Siege.Core", "Board", "Maps", "LinkMapGenerator.cs")), StringComparison.Ordinal);
    }

    private static ulong[] Take(RandomStream stream, int count) => [.. Enumerable.Range(0, count).Select(_ => stream.NextUInt64())];
}
