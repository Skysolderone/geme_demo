using System.Collections.Immutable;
using Siege.Core.Determinism;

namespace Siege.Core.Board.Maps;

/// <summary>
/// 链接档紧凑浮空岛的岸线与内陆要素（compact-map-redesign）：
/// 矩形先切四角（直角边 1–3，座位角自动封顶），再沿四条边咬出浅海湾（向内 1–2 格、沿边 2–5 格）；
/// 内陆另放紧凑湖泊（2–5 格）与岩区（2–4 格），直到非可落子格占岛面 18%–22%。
/// </summary>
public static partial class LinkMapGenerator
{
    public const int CornerCutMin = 1;
    public const int CornerCutMax = 3;

    public const int BayMinDepth = 1;
    public const int BayMaxDepth = 2;
    public const int BayMinLength = 2;
    public const int BayMaxLength = 5;

    internal const int BayGapMin = 1;
    internal const int BayGapMax = 2;
    internal const int ReservedShore = 2;
    internal const int MaxCoastRedraws = 8;

    public const int LakeMin = 2;
    public const int LakeMax = 5;
    public const int RockClusterMin = 2;
    public const int RockClusterMax = 4;

    public const int TargetNonPlayableMin = 18;
    public const int TargetNonPlayableMax = 22;
    public const int MaxNonPlayablePercent = 28;

    internal const int MaxClusterAttempts = 3000;

    private static Island Carve(Island rect, PlateLayout layout, RandomStream coast)
    {
        bool[] guarded = GuardedCells(rect, layout);
        for (int attempt = 0; attempt <= MaxCoastRedraws; attempt++)
        {
            Island island = DraftCoast(rect, layout, guarded, coast, bays: true);
            if (Battlefields.OfLand(island.Preview()).Count == 1)
            {
                return island;
            }
        }

        return DraftCoast(rect, layout, guarded, coast, bays: false);
    }

    private static bool[] GuardedCells(Island rect, PlateLayout layout)
    {
        var guarded = new bool[rect.Width * rect.Height];
        foreach (BoardPlate plate in layout.Plates)
        {
            int gap = plate.Kind == BoardPlateKind.Birth ? EdgeGap : PlateGap;
            for (int y = plate.Origin.Y - gap; y < plate.Origin.Y + plate.Height + gap; y++)
            {
                for (int x = plate.Origin.X - gap; x < plate.Origin.X + plate.Width + gap; x++)
                {
                    if (x >= 0 && y >= 0 && rect.InRectangle(new Coord(x, y)))
                    {
                        guarded[rect.Index(new Coord(x, y))] = true;
                    }
                }
            }
        }

        foreach (Coord outlet in layout.RampOutlets)
        {
            guarded[rect.Index(outlet)] = true;
        }

        return guarded;
    }

    private static Island DraftCoast(Island rect, PlateLayout layout, bool[] guarded, RandomStream coast, bool bays)
    {
        int w = rect.Width, h = rect.Height;
        var mask = new bool[w * h];
        Array.Fill(mask, true);

        var cuts = ImmutableArray.CreateBuilder<int>(4);
        for (int corner = 0; corner < 4; corner++)
        {
            int k = CornerCutMin + coast.NextInt(CornerCutMax - CornerCutMin + 1);
            int cap = CornerCutMax;
            foreach (Coord c in layout.Plates.SelectMany(p => p.Cells()).Concat(layout.RampOutlets))
            {
                cap = Math.Min(cap, CornerDistance(rect, corner, c));
            }

            k = Math.Min(k, cap);
            cuts.Add(k);
            foreach (Coord c in rect.Cells())
            {
                if (CornerDistance(rect, corner, c) < k)
                {
                    mask[rect.Index(c)] = false;
                }
            }
        }

        int bitten = 0;
        if (bays)
        {
            var reserved = new bool[4][];
            for (int edge = 0; edge < 4; edge++)
            {
                int length = edge < 2 ? w : h;
                (int cutA, int cutB) = edge switch { 0 => (cuts[0], cuts[1]), 1 => (cuts[2], cuts[3]), 2 => (cuts[0], cuts[2]), _ => (cuts[1], cuts[3]) };
                reserved[edge] = new bool[length];
                int span = Math.Max(1, length - cutA - cutB - ReservedShore + 1);
                int start = cutA + coast.NextInt(span);
                for (int t = start; t < Math.Min(length, start + ReservedShore); t++)
                {
                    reserved[edge][t] = true;
                }
            }

            for (int edge = 0; edge < 4; edge++)
            {
                int length = edge < 2 ? w : h;
                var depthCap = new int[length];
                for (int t = 0; t < length; t++)
                {
                    if (reserved[edge][t])
                    {
                        continue;
                    }

                    int d = 0;
                    while (d < BayMaxDepth)
                    {
                        int index = rect.Index(ShoreCell(rect, edge, t, d + 1));
                        if (!mask[index] || guarded[index])
                        {
                            break;
                        }

                        d++;
                    }

                    depthCap[t] = d;
                }

                int pos = 0;
                while (pos < length)
                {
                    if (depthCap[pos] == 0)
                    {
                        pos++;
                        continue;
                    }

                    int runEnd = pos;
                    while (runEnd < length && depthCap[runEnd] > 0)
                    {
                        runEnd++;
                    }

                    int cursor = pos;
                    while (runEnd - cursor >= BayGapMin + BayMinLength)
                    {
                        int gap = BayGapMin + coast.NextInt(BayGapMax - BayGapMin + 1);
                        int bayLength = BayMinLength + coast.NextInt(BayMaxLength - BayMinLength + 1);
                        int bayDepth = BayMinDepth + coast.NextInt(BayMaxDepth - BayMinDepth + 1);
                        int start = cursor + gap;
                        if (start + BayMinLength > runEnd)
                        {
                            break;
                        }

                        int end = Math.Min(start + bayLength, runEnd);
                        for (int t = start; t < end; t++)
                        {
                            int toEnd = Math.Min(t - start, end - 1 - t);
                            int noise = coast.NextInt(4) switch { 0 => -1, 3 => 1, _ => 0 };
                            int depth = Math.Clamp(Math.Min(bayDepth, toEnd + 1) + noise, 0, depthCap[t]);
                            for (int j = 1; j <= depth; j++)
                            {
                                int index = rect.Index(ShoreCell(rect, edge, t, j));
                                if (mask[index])
                                {
                                    mask[index] = false;
                                    bitten++;
                                }
                            }
                        }

                        cursor = end;
                    }

                    pos = runEnd;
                }
            }
        }

        return Island.FromMask(w, h, mask, cuts.ToImmutable(), bitten);
    }

    private static int CornerDistance(Island rect, int corner, Coord c)
    {
        int dx = corner is 0 or 2 ? c.X - Margin : Margin + rect.Width - 1 - c.X;
        int dy = corner is 0 or 1 ? c.Y - Margin : Margin + rect.Height - 1 - c.Y;
        return dx + dy;
    }

    private static Coord ShoreCell(Island rect, int edge, int t, int depth) => edge switch
    {
        0 => new Coord(Margin + t, Margin + depth - 1),
        1 => new Coord(Margin + t, Margin + rect.Height - depth),
        2 => new Coord(Margin + depth - 1, Margin + t),
        _ => new Coord(Margin + rect.Width - depth, Margin + t),
    };

    private static bool PlaceClusters(
        Island island,
        PlateLayout layout,
        HashSet<Coord> water,
        HashSet<Coord> bridges,
        HashSet<Coord> lakes,
        HashSet<Coord> rockClusters,
        int fixedNonPlayable,
        RandomStream coast)
    {
        int face = island.Count;
        int target = TargetNonPlayableMin + coast.NextInt(TargetNonPlayableMax - TargetNonPlayableMin + 1);
        int nonPlayable = fixedNonPlayable + water.Count - bridges.Count;
        ImmutableArray<Coord> cells = island.Cells();

        var seatRing = new HashSet<Coord>();
        foreach (BoardPlate seat in layout.Plates.Where(p => p.Kind == BoardPlateKind.Birth))
        {
            for (int y = seat.Origin.Y - EdgeGap; y < seat.Origin.Y + seat.Height + EdgeGap; y++)
            {
                for (int x = seat.Origin.X - EdgeGap; x < seat.Origin.X + seat.Width + EdgeGap; x++)
                {
                    seatRing.Add(new Coord(x, y));
                }
            }
        }

        HashSet<Coord> lowland = [.. island.Cells().Where(c => !layout.InPlate(c) && !layout.RampOutlets.Contains(c) && !seatRing.Contains(c))];

        bool Occupied(Coord c) => water.Contains(c) || lakes.Contains(c) || rockClusters.Contains(c);
        bool Land(Coord c) => island.Contains(c) && !layout.InPlate(c) && !lakes.Contains(c) && !rockClusters.Contains(c) && (!water.Contains(c) || bridges.Contains(c));

        bool Eligible(Coord c, HashSet<Coord> current, HashSet<Coord> sameKind) =>
            lowland.Contains(c) && !island.OnEdge(c) && !Occupied(c) && !current.Contains(c)
            && Directions.All(d => !water.Contains(Step(c, d, 1)) && !sameKind.Contains(Step(c, d, 1)));

        List<Coord>? lakeSeeds = null;
        List<Coord>? rockSeeds = null;
        for (int attempt = 0; attempt < MaxClusterAttempts && nonPlayable * 100 < target * face; attempt++)
        {
            bool lake = coast.NextInt(2) == 0;
            int size = lake ? LakeMin + coast.NextInt(LakeMax - LakeMin + 1) : RockClusterMin + coast.NextInt(RockClusterMax - RockClusterMin + 1);
            HashSet<Coord> sameKind = lake ? lakes : rockClusters;
            var current = new HashSet<Coord>();
            List<Coord> seeds = (lake ? lakeSeeds : rockSeeds) ?? [.. cells.Where(c => Eligible(c, current, sameKind))];
            if (lake)
            {
                lakeSeeds = seeds;
            }
            else
            {
                rockSeeds = seeds;
            }

            if (seeds.Count == 0)
            {
                break;
            }

            Coord first = seeds[coast.NextInt(seeds.Count)];
            var cluster = new List<Coord> { first };
            current.Add(cluster[0]);
            while (cluster.Count < size)
            {
                List<Coord> grow = [.. cluster.SelectMany(t => Directions.Select(d => Step(t, d, 1))).Distinct().Where(c => Eligible(c, current, sameKind)).Order()];
                if (grow.Count == 0)
                {
                    break;
                }

                Coord next = grow[coast.NextInt(grow.Count)];
                cluster.Add(next);
                current.Add(next);
            }

            if (cluster.Count < (lake ? LakeMin : RockClusterMin) || !RingConnected(current, Land))
            {
                continue;
            }

            sameKind.UnionWith(cluster);
            nonPlayable += cluster.Count;
            lakeSeeds = null;
            rockSeeds = null;
        }

        return nonPlayable * 100 <= MaxNonPlayablePercent * face;
    }

    private static bool RingConnected(HashSet<Coord> cluster, Func<Coord, bool> land)
    {
        var ring = new List<Coord>();
        foreach (Coord c in cluster.Order())
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    var n = new Coord(c.X + dx, c.Y + dy);
                    if (!cluster.Contains(n) && land(n) && !ring.Contains(n))
                    {
                        ring.Add(n);
                    }
                }
            }
        }

        if (ring.Count == 0)
        {
            return false;
        }

        var reached = new HashSet<Coord> { ring[0] };
        var queue = new Queue<Coord>(reached);
        while (queue.Count > 0)
        {
            Coord here = queue.Dequeue();
            foreach (Coord n in ring)
            {
                if (!reached.Contains(n) && Adjacency.AreAdjacent(here, n))
                {
                    reached.Add(n);
                    queue.Enqueue(n);
                }
            }
        }

        return reached.Count == ring.Count;
    }
}
