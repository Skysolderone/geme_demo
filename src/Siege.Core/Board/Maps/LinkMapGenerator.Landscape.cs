using System.Collections.Immutable;
using Siege.Core.Determinism;

namespace Siege.Core.Board.Maps;

/// <summary>
/// 链接档自然地貌塑形：用纯整数定点数噪声与距离算术把平坦低地塑造成
/// 「自然阶梯高地（h=0→1→2 坡麓与脊顶） + 古土路动脉 + 河湾浅滩 + 成片生态群落（林地 / 沼泽 / 荒漠 / 岩台）」。
/// <para>
/// 硬边界：零浮点、零时钟、零外部 RNG；绝不直接调用 <see cref="Adjacency.Neighbors"/>（邻格算术只用坐标偏移，满足 <c>四邻接Tests</c>），
/// 不新增障碍或岩石，不修改平台顶与崖下保护圈（h=0），不改动既有布局 / 岸线 / 叠加 / 遗址四条流的随机消费。
/// </para>
/// </summary>
public static partial class LinkMapGenerator
{
    private sealed record LandscapeOverlay(
        ImmutableDictionary<Coord, int> Heights,
        ImmutableDictionary<Coord, Surface> Surfaces);

    private static LandscapeOverlay SculptLandscape(
        Island island,
        PlateLayout layout,
        Lowland lowland,
        RandomStream rng,
        MapTier tier)
    {
        ulong elevSeed = NextSeed64(rng);
        ulong bioSeed = NextSeed64(rng);
        ulong subSeed = NextSeed64(rng);
        ulong bankSeed = NextSeed64(rng);
        ulong gradSeed = NextSeed64(rng);
        ulong roadSeed = NextSeed64(rng);

        var openGrass = new HashSet<Coord>();
        var plateCollar = new HashSet<Coord>();
        var waterAll = new HashSet<Coord>(lowland.Water);
        waterAll.UnionWith(lowland.Lakes);

        var nearWater1 = new HashSet<Coord>();
        var nearWater2 = new HashSet<Coord>();
        foreach (Coord w in waterAll)
        {
            foreach ((int dx, int dy) in Directions)
            {
                nearWater1.Add(new Coord(w.X + dx, w.Y + dy));
            }

            for (int dy = -2; dy <= 2; dy++)
            {
                for (int dx = -2; dx <= 2; dx++)
                {
                    int nx = w.X + dx;
                    int ny = w.Y + dy;
                    if (nx >= 0 && ny >= 0)
                    {
                        nearWater2.Add(new Coord(nx, ny));
                    }
                }
            }
        }

        // 平台外一圈保持 h=0，确保非坡道边缘的崖壁压制与坡道独一出口不变。
        foreach (BoardPlate plate in layout.Plates)
        {
            for (int y = plate.Origin.Y - 1; y <= plate.Origin.Y + plate.Height; y++)
            {
                for (int x = plate.Origin.X - 1; x <= plate.Origin.X + plate.Width; x++)
                {
                    if (x >= 0 && y >= 0 && !plate.Contains(new Coord(x, y)))
                    {
                        plateCollar.Add(new Coord(x, y));
                    }
                }
            }
        }

        foreach (Coord c in island.Cells())
        {
            if (layout.InPlate(c)
                || layout.InReserved(c)
                || waterAll.Contains(c)
                || lowland.Bridges.Contains(c)
                || lowland.Forest.Contains(c)
                || lowland.Rocks.Contains(c)
                || lowland.RockClusters.Contains(c)
                || layout.RampOutlets.Contains(c))
            {
                continue;
            }

            openGrass.Add(c);
        }

        // ---------- A. 自然阶梯高地（h=0 → h=1 山麓 → h=2 山脊顶）----------
        var foothill = new HashSet<Coord>();
        int elevScale = tier == MapTier.Large ? 8 : 7;
        int elevThreshold = tier == MapTier.Large ? 635 : 595;
        foreach (Coord c in openGrass)
        {
            if (plateCollar.Contains(c) || island.OnEdge(c) || nearWater1.Contains(c))
            {
                continue;
            }

            if (Fbm1024(elevSeed, c.X, c.Y, elevScale) >= elevThreshold)
            {
                foothill.Add(c);
            }
        }

        var heights = new Dictionary<Coord, int>(foothill.Count);
        foreach (Coord c in foothill)
        {
            bool interior = true;
            foreach ((int dx, int dy) in Directions)
            {
                if (!foothill.Contains(new Coord(c.X + dx, c.Y + dy)))
                {
                    interior = false;
                    break;
                }
            }

            heights[c] = interior ? 2 : 1;
        }

        // ---------- B. 古土路动脉（出生出口 / 预留旗心 → 最近桥渡口 → 岛中心）----------
        var surfaces = new Dictionary<Coord, Surface>();
        var roadCandidates = new List<Coord>();
        ImmutableArray<Coord> sortedOutlets = [.. layout.RampOutlets.Order()];
        foreach (BoardPlate plate in layout.Plates)
        {
            foreach (Coord outlet in sortedOutlets)
            {
                if (UnderCliff(plate, outlet))
                {
                    roadCandidates.Add(outlet);
                    break;
                }
            }
        }

        if (tier == MapTier.Large)
        {
            roadCandidates.AddRange(LargeReservedFlags);
        }

        var islandCenter = new Coord(Margin + (island.Width / 2), Margin + (island.Height / 2));
        Coord hub = openGrass
            .OrderBy(c => Math.Abs(c.X - islandCenter.X) + Math.Abs(c.Y - islandCenter.Y))
            .ThenBy(c => c.Y)
            .ThenBy(c => c.X)
            .FirstOrDefault(islandCenter);

        List<Coord> anchors = [.. lowland.Bridges.Order(), hub];
        const int maxRoadCells = 140;
        var seenPairs = new HashSet<(Coord A, Coord B)>();
        for (int i = 0; i < roadCandidates.Count && surfaces.Count < maxRoadCells; i++)
        {
            Coord src = roadCandidates[i];
            Coord dst = anchors
                .OrderBy(a => Math.Abs(a.X - src.X) + Math.Abs(a.Y - src.Y))
                .ThenBy(a => a.Y)
                .ThenBy(a => a.X)
                .First();
            if (src == dst || !seenPairs.Add((src, dst)))
            {
                continue;
            }

            TraceRoad(src, dst, roadSeed + (ulong)i * 31UL, openGrass, surfaces, maxRoadCells);
        }

        // 连接各桥到中心枢纽，形成完整路网
        foreach (Coord b in lowland.Bridges.Order())
        {
            if (surfaces.Count >= maxRoadCells)
            {
                break;
            }

            TraceRoad(b, hub, roadSeed + 997UL, openGrass, surfaces, maxRoadCells);
        }

        // ---------- C. 河湾浅滩渡岸（Surface.Shallows）----------
        foreach (Coord c in island.Cells())
        {
            if (!openGrass.Contains(c) || surfaces.ContainsKey(c) || heights.GetValueOrDefault(c) != 0 || !nearWater1.Contains(c))
            {
                continue;
            }

            if (Fbm1024(bankSeed, c.X, c.Y, 4) >= 470)
            {
                surfaces[c] = Surface.Shallows;
            }
        }

        // ---------- D. 成片生态群落（林地 / 沼泽 / 荒漠 / 岩台）----------
        int dryQuadrant = Hash1024(gradSeed, 3, 7) & 3;
        int bioScale = tier == MapTier.Large ? 11 : 9;
        int midX = Margin + (island.Width / 2);
        int midY = Margin + (island.Height / 2);

        foreach (Coord c in island.Cells())
        {
            if (!openGrass.Contains(c) || surfaces.ContainsKey(c))
            {
                continue;
            }

            int h = heights.GetValueOrDefault(c);
            int bio = Fbm1024(bioSeed, c.X, c.Y, bioScale);
            int sub = Fbm1024(subSeed, c.X, c.Y, 5);

            bool drySide = dryQuadrant switch
            {
                0 => (c.X - midX) + (midY - c.Y) > 4,
                1 => (midX - c.X) + (midY - c.Y) > 4,
                2 => (c.X - midX) + (c.Y - midY) > 4,
                _ => (midX - c.X) + (c.Y - midY) > 4,
            };

            if (h == 2)
            {
                if (sub >= 500)
                {
                    surfaces[c] = Surface.Crag;
                }

                continue;
            }

            if (!drySide && nearWater2.Contains(c) && h == 0 && bio < 480)
            {
                surfaces[c] = Surface.Marsh;
            }
            else if (!drySide && bio >= 530)
            {
                surfaces[c] = Surface.Forest;
            }
            else if (drySide && bio >= 545)
            {
                surfaces[c] = sub >= 640 ? Surface.Crag : Surface.Desert;
            }
        }

        return new LandscapeOverlay(heights.ToImmutableDictionary(), surfaces.ToImmutableDictionary());
    }

    private static void TraceRoad(
        Coord src,
        Coord dst,
        ulong seed,
        HashSet<Coord> openGrass,
        Dictionary<Coord, Surface> surfaces,
        int maxRoads)
    {
        Coord cur = src;
        int guard = 0;
        int limit = (Math.Abs(dst.X - src.X) + Math.Abs(dst.Y - src.Y)) * 3 + 12;
        while (cur != dst && guard++ < limit && surfaces.Count < maxRoads)
        {
            if (openGrass.Contains(cur) && !surfaces.ContainsKey(cur))
            {
                surfaces[cur] = Surface.Road;
            }

            int dx = dst.X - cur.X;
            int dy = dst.Y - cur.Y;
            bool preferX = Math.Abs(dx) > Math.Abs(dy)
                || (Math.Abs(dx) == Math.Abs(dy) && (Hash1024(seed, cur.X, cur.Y) & 1) == 0);

            Coord primary = preferX
                ? new Coord(cur.X + Math.Sign(dx), cur.Y)
                : new Coord(cur.X, cur.Y + Math.Sign(dy));
            Coord secondary = !preferX && dx != 0
                ? new Coord(cur.X + Math.Sign(dx), cur.Y)
                : (dy != 0 ? new Coord(cur.X, cur.Y + Math.Sign(dy)) : primary);

            if (openGrass.Contains(primary))
            {
                cur = primary;
            }
            else if (openGrass.Contains(secondary))
            {
                cur = secondary;
            }
            else
            {
                // 绕行避让水体与平台时仍保持纯 4 邻前进
                cur = primary;
            }
        }

        if (openGrass.Contains(cur) && !surfaces.ContainsKey(cur) && surfaces.Count < maxRoads)
        {
            surfaces[cur] = Surface.Road;
        }
    }

    private static ulong NextSeed64(RandomStream rng) =>
        ((ulong)rng.NextInt(int.MaxValue) << 32) | (uint)rng.NextInt(int.MaxValue);

    private static int Hash1024(ulong seed, int x, int y)
    {
        ulong k = SplitMix64.Mix(seed ^ ((ulong)(uint)x * 0x9E37_79B1_85EB_CA87UL) ^ ((ulong)(uint)y * 0xC2B2_AE3D_27D4_EB4FUL));
        return (int)(k & 1023UL);
    }

    private static int Smooth1024(int t) =>
        (int)(((long)t * t * (3072 - (2 * t))) / (1024L * 1024L));

    private static int ValueNoise1024(ulong seed, int x, int y, int period)
    {
        int gx = x / period;
        int gy = y / period;
        int tx = ((x % period) * 1024) / period;
        int ty = ((y % period) * 1024) / period;
        int ux = Smooth1024(tx);
        int uy = Smooth1024(ty);
        int v00 = Hash1024(seed, gx, gy);
        int v10 = Hash1024(seed, gx + 1, gy);
        int v01 = Hash1024(seed, gx, gy + 1);
        int v11 = Hash1024(seed, gx + 1, gy + 1);
        int a = v00 + (((v10 - v00) * ux) / 1024);
        int b = v01 + (((v11 - v01) * ux) / 1024);
        return a + (((b - a) * uy) / 1024);
    }

    private static int Fbm1024(ulong seed, int x, int y, int scale)
    {
        int half = Math.Max(2, scale / 2);
        int n1 = ValueNoise1024(seed, x, y, scale);
        int n2 = ValueNoise1024(seed ^ 0x517C_C1B7_2722_0A95UL, x, y, half);
        return ((n1 * 700) + (n2 * 324)) / 1024;
    }
}
