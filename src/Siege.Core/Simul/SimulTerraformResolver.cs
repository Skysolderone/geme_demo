using System.Collections.Immutable;
using Siege.Core.Board;
using Siege.Core.Match;

namespace Siege.Core.Simul;

/// <summary>多子协同永久地形改造的配方种类。</summary>
public enum SimulTerraformRecipe
{
    /// <summary>双筑工直连：中间全未架桥深水永久架桥。</summary>
    DualBuilderBridge,

    /// <summary>双筑工直连：中间林地/沼泽永久开垦为土路。</summary>
    DualBuilderRoad,

    /// <summary>三筑工 2×2 L 形：目标格永久抬高 +1（上限 h=2）。</summary>
    TripleBuilderRaise,

    /// <summary>磐石工程（筑工 + 盾卫气边相邻）：永久立石栅栏。</summary>
    StoneworkFence,

    /// <summary>破壁工坊（筑工 + 地脉熔炉气边相邻）：永久炸毁敌方附近木桥还原为深水。</summary>
    BreachDemolishBridge,

    /// <summary>破壁工坊（筑工 + 地脉熔炉气边相邻）：无桥可炸时将邻敌空格隆起为 h=2 陡崖。</summary>
    BreachRaiseCliff,

    /// <summary>双地脉熔炉直连：中间林地/沼泽焦化为岩台、深水蒸发为浅滩，并震碎沿线栅栏。</summary>
    DualMagmaForge,
}

/// <summary>一条多子协同永久改地指令的结算去向（应用或因顺位冲突作废）。</summary>
public sealed record SimulTerraformOutcome(
    PlayerId Player,
    SimulTerraformRecipe Recipe,
    ImmutableArray<Coord> Anchors,
    SimulTerraformOp Op,
    SimulEditVoidReason? VoidReason)
{
    public bool Applied => VoidReason is null;
}

/// <summary>
/// 新玩法多子协同永久改地结算器（D3 全自动确定性优先级 + D5 构筑期范围约束）。
/// 只有构成配方的锚点集合中至少有 1 枚本回合新落盘单位时才触发，老单位跨回合不重复触发。
/// </summary>
public static class SimulTerraformResolver
{
    public const int DualBuilderMaxDist = 4;
    public const int DualForgeMaxDist = 4;

    /// <summary>
    /// 按本回合结算顺位解析全部多子永久改地，返回按顺位待应用的原子操作清单与全部去向记录。
    /// 不直接修改传入 <paramref name="board"/>；由调用方在获知结果后经唯一写入口应用。
    /// </summary>
    public static (ImmutableArray<SimulTerraformOp> AppliedOps, ImmutableArray<SimulTerraformOutcome> Outcomes) Resolve(
        GameBoard board,
        ImmutableArray<PlayerId> order,
        ImmutableArray<SimulLanded> landedThisRound,
        Func<PlayerId, int> birthZoneOf,
        int round)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(birthZoneOf);

        if (landedThisRound.IsEmpty)
        {
            return ([], []);
        }

        var landedByPlayer = new Dictionary<PlayerId, HashSet<Coord>>();
        foreach (SimulLanded item in landedThisRound)
        {
            if (!landedByPlayer.TryGetValue(item.Player, out HashSet<Coord>? set))
            {
                set = [];
                landedByPlayer[item.Player] = set;
            }

            set.Add(item.Placement.Coord);
        }

        var allUnitsByPlayer = new Dictionary<PlayerId, List<(Coord Coord, SimulUnitType Type)>>();
        var allUnits = new List<(Coord Coord, PlayerId Owner, SimulUnitType Type)>();
        foreach (Coord c in board.OccupiedCoords())
        {
            if (board[c].Occupant is { } occ)
            {
                SimulUnitType unit = SimulUnitCodec.FromCarrier(occ.Type);
                allUnits.Add((c, occ.Owner, unit));
                if (!allUnitsByPlayer.TryGetValue(occ.Owner, out List<(Coord, SimulUnitType)>? list))
                {
                    list = [];
                    allUnitsByPlayer[occ.Owner] = list;
                }

                list.Add((c, unit));
            }
        }

        var claimedCells = new HashSet<Coord>();
        var claimedEdges = new HashSet<FenceEdge>();
        var appliedOps = ImmutableArray.CreateBuilder<SimulTerraformOp>();
        var outcomes = ImmutableArray.CreateBuilder<SimulTerraformOutcome>();

        void TryEmit(PlayerId player, SimulTerraformRecipe recipe, ImmutableArray<Coord> anchors, SimulTerraformOp op, bool isEdge)
        {
            bool conflict = isEdge ? !claimedEdges.Add(op.Edge) : !claimedCells.Add(op.Cell);
            if (conflict)
            {
                outcomes.Add(new SimulTerraformOutcome(player, recipe, anchors, op, SimulEditVoidReason.DuplicateTarget));
                return;
            }

            appliedOps.Add(op);
            outcomes.Add(new SimulTerraformOutcome(player, recipe, anchors, op, null));
        }

        foreach (PlayerId player in order)
        {
            if (!landedByPlayer.TryGetValue(player, out HashSet<Coord>? newlyLanded)
                || !allUnitsByPlayer.TryGetValue(player, out List<(Coord Coord, SimulUnitType Type)>? units))
            {
                continue;
            }

            BoardPlate? buildPlate = round <= PublicRules.BuildProtectionRounds ? board.Map.BirthBoard(birthZoneOf(player)) : null;
            bool InScope(Coord c) => buildPlate is { } bp ? bp.Contains(c) : board.Contains(c);

            int[] counts = new int[8];
            var unitTypeAt = new Dictionary<Coord, SimulUnitType>(units.Count);
            foreach ((Coord uc, SimulUnitType ut) in units)
            {
                unitTypeAt[uc] = ut;
                counts[(int)ut]++;
            }

            int builderN = counts[(int)SimulUnitType.Builder];
            int shieldN = counts[(int)SimulUnitType.Shieldbearer];
            int forgeN = counts[(int)SimulUnitType.MagmaForge];
            int astroN = counts[(int)SimulUnitType.Astrolabe];

            // 1. 双筑工直连（d ∈ [2, 4]，贴地物理连线）
            if (builderN > 0 && builderN + astroN >= 2)
            {
                foreach ((Coord start, Coord end, ImmutableArray<Coord> segCells) in
                    SimulFieldMap.FindLineSegments(board, units, SimulUnitType.Builder, 2, DualBuilderMaxDist, SimulFieldMap.LineBlocker.GroundPhysical))
                {
                    if (!newlyLanded.Contains(start) && !newlyLanded.Contains(end))
                    {
                        continue;
                    }

                    Coord[] inner = [.. segCells.Where(c => c != start && c != end)];
                    if (inner.Length == 0 || inner.Any(c => !InScope(c)))
                    {
                        continue;
                    }

                    if (inner.All(c => board.Map.TerrainData.IsUnbridgedDeepWater(c)))
                    {
                        foreach (Coord c in inner)
                        {
                            TryEmit(player, SimulTerraformRecipe.DualBuilderBridge, [start, end], SimulTerraformOp.SetBridge(c), isEdge: false);
                        }
                    }
                    else
                    {
                        foreach (Coord c in inner)
                        {
                            if (board.Map.TerrainData.IsReclaimableWilds(c))
                            {
                                TryEmit(player, SimulTerraformRecipe.DualBuilderRoad, [start, end], SimulTerraformOp.SetSurface(c, Surface.Road), isEdge: false);
                            }
                        }
                    }
                }
            }

            // 2. 三筑工 2×2 L 形抬高地（含至少 2 枚真实筑工 + 至多 1 枚星穹仪；仅扫含新落盘筑工/星穹仪的局部 2×2 块）
            if (builderN >= 2 && builderN + astroN >= 3)
            {
                var candidateOrigins = new SortedSet<(int Y, int X)>();
                foreach (Coord anchor in newlyLanded)
                {
                    if (!unitTypeAt.TryGetValue(anchor, out SimulUnitType anchorType)
                        || anchorType is not (SimulUnitType.Builder or SimulUnitType.Astrolabe))
                    {
                        continue;
                    }

                    for (int dy = -1; dy <= 0; dy++)
                    {
                        for (int dx = -1; dx <= 0; dx++)
                        {
                            int ox = anchor.X + dx;
                            int oy = anchor.Y + dy;
                            if (ox >= 0 && oy >= 0 && ox + 1 < board.Width && oy + 1 < board.Height)
                            {
                                candidateOrigins.Add((oy, ox));
                            }
                        }
                    }
                }

                foreach ((int y, int x) in candidateOrigins)
                {
                    Coord c00 = new(x, y);
                    Coord c10 = new(x + 1, y);
                    Coord c01 = new(x, y + 1);
                    Coord c11 = new(x + 1, y + 1);
                    Coord[] quad = [c00, c10, c01, c11];

                    var builders = new List<Coord>(3);
                    Coord? emptyCorner = null;
                    bool invalid = false;
                    int astrolabes = 0;

                    foreach (Coord q in quad)
                    {
                        if (unitTypeAt.TryGetValue(q, out SimulUnitType ut) && ut is SimulUnitType.Builder or SimulUnitType.Astrolabe)
                        {
                            builders.Add(q);
                            if (ut == SimulUnitType.Astrolabe)
                            {
                                astrolabes++;
                            }
                        }
                        else if (emptyCorner is null)
                        {
                            emptyCorner = q;
                        }
                        else
                        {
                            invalid = true;
                            break;
                        }
                    }

                    if (invalid || builders.Count != 3 || astrolabes > 1 || emptyCorner is not { } corner)
                    {
                        continue;
                    }

                    // 直角顶点是与空缺对角相对的那一格
                    Coord pivot = new(
                        corner.X == x ? x + 1 : x,
                        corner.Y == y ? y + 1 : y);

                    Coord? target = null;
                    if (board.Map.IsPlayable(corner)
                        && !board.Map.TerrainData.IsUnbridgedDeepWater(corner)
                        && board.Map.HeightAt(corner) < TerrainData.MaxHeight)
                    {
                        target = corner;
                    }
                    else if (board.Map.IsPlayable(pivot)
                        && !board.Map.TerrainData.IsUnbridgedDeepWater(pivot)
                        && board.Map.HeightAt(pivot) < TerrainData.MaxHeight)
                    {
                        target = pivot;
                    }

                    if (target is { } t && InScope(t))
                    {
                        TryEmit(player, SimulTerraformRecipe.TripleBuilderRaise, [.. builders], SimulTerraformOp.RaiseHeight(t, 1), isEdge: false);
                    }
                }
            }

            // 3. 磐石工程（筑工 + 盾卫气边相邻，允许星穹仪代其一）
            if ((builderN > 0 || astroN > 0) && (shieldN > 0 || astroN > 0) && builderN + shieldN > 0)
            {
                for (int i = 0; i < units.Count; i++)
                {
                    (Coord a, SimulUnitType ta) = units[i];
                    if (ta is not (SimulUnitType.Builder or SimulUnitType.Shieldbearer or SimulUnitType.Astrolabe))
                    {
                        continue;
                    }

                    foreach (Coord b in board.LibertyNeighbors(a))
                    {
                        if (b <= a || !unitTypeAt.TryGetValue(b, out SimulUnitType tb))
                        {
                            continue;
                        }

                        if (!SimulFieldMap.MatchesPair(ta, tb, SimulUnitType.Builder, SimulUnitType.Shieldbearer, out _))
                        {
                            continue;
                        }

                        if (!newlyLanded.Contains(a) && !newlyLanded.Contains(b))
                        {
                            continue;
                        }

                        var candidateEdges = new HashSet<FenceEdge>();
                        foreach (Coord anchor in new[] { a, b })
                        {
                            foreach (Coord n in board.LibertyNeighbors(anchor))
                            {
                                if (n == a || n == b)
                                {
                                    continue;
                                }

                                if (!InScope(anchor) || !InScope(n))
                                {
                                    continue;
                                }

                                if (!board.Map.HasFence(anchor, n))
                                {
                                    candidateEdges.Add(new FenceEdge(anchor, n));
                                }
                            }
                        }

                        if (candidateEdges.Count == 0)
                        {
                            continue;
                        }

                        FenceEdge chosen = candidateEdges
                            .OrderByDescending(e =>
                            {
                                Coord outer = e.A == a || e.A == b ? e.B : e.A;
                                return board[outer].Occupant is { } occ && occ.Owner != player ? 1 : 0;
                            })
                            .ThenByDescending(e =>
                            {
                                Coord outer = e.A == a || e.A == b ? e.B : e.A;
                                return IsCoveredByEnemy(board, allUnits, player, outer) ? 1 : 0;
                            })
                            .ThenBy(e => e.A)
                            .ThenBy(e => e.B)
                            .First();

                        TryEmit(player, SimulTerraformRecipe.StoneworkFence, [a, b], SimulTerraformOp.AddFence(chosen), isEdge: true);
                    }
                }
            }

            // 4. 破壁工坊（筑工/星穹仪 + 地脉熔炉 气边相邻）
            if (forgeN > 0 && builderN + astroN > 0)
            {
                Coord[] enemyStones = [.. allUnits.Where(u => u.Owner != player).Select(u => u.Coord)];
                for (int i = 0; i < units.Count; i++)
                {
                    (Coord a, SimulUnitType ta) = units[i];
                    if (ta is not (SimulUnitType.MagmaForge or SimulUnitType.Builder or SimulUnitType.Astrolabe))
                    {
                        continue;
                    }

                    foreach (Coord b in board.LibertyNeighbors(a))
                    {
                        if (b <= a || !unitTypeAt.TryGetValue(b, out SimulUnitType tb))
                        {
                            continue;
                        }

                        if (!((ta == SimulUnitType.MagmaForge && tb is SimulUnitType.Builder or SimulUnitType.Astrolabe)
                            || (tb == SimulUnitType.MagmaForge && ta is SimulUnitType.Builder or SimulUnitType.Astrolabe)))
                        {
                            continue;
                        }

                        if (!newlyLanded.Contains(a) && !newlyLanded.Contains(b))
                        {
                            continue;
                        }

                        // 收集两者可落子物理四邻并集（使用 board.EyeNeighbors 覆盖隔栅桥格与临格）
                        var adjacentCells = new SortedSet<Coord>();
                        foreach (Coord anchor in new[] { a, b })
                        {
                            foreach (Coord n in board.EyeNeighbors(anchor))
                            {
                                if (n != a && n != b && InScope(n))
                                {
                                    adjacentCells.Add(n);
                                }
                            }
                        }

                        if (adjacentCells.Count == 0)
                        {
                            continue;
                        }

                        Coord[] bridges = [.. adjacentCells.Where(c => board.Map.HasBridge(c))];
                        if (bridges.Length > 0)
                        {
                            Coord chosenBridge = bridges
                                .OrderBy(c => MinManhattanToEnemies(c, enemyStones))
                                .ThenBy(c => c)
                                .First();
                            TryEmit(player, SimulTerraformRecipe.BreachDemolishBridge, [a, b], SimulTerraformOp.RemoveBridge(chosenBridge), isEdge: false);
                            continue;
                        }

                        var cliffCandidates = new List<(Coord Cell, int MinEnemyLibs)>();
                        foreach (Coord c in adjacentCells)
                        {
                            if (board[c].Occupant is not null
                                || board.Map.TerrainData.IsUnbridgedDeepWater(c)
                                || board.Map.HeightAt(c) >= TerrainData.MaxHeight)
                            {
                                continue;
                            }

                            int? minEnemyLibs = null;
                            foreach (Coord n in board.LibertyNeighbors(c))
                            {
                                if (board[n].Occupant is { } occ && occ.Owner != player && board.GroupAt(n) is { } grp)
                                {
                                    int libs = board.LibertiesOf(grp).Length;
                                    minEnemyLibs = minEnemyLibs is null ? libs : Math.Min(minEnemyLibs.Value, libs);
                                }
                            }

                            if (minEnemyLibs is { } minLibs)
                            {
                                cliffCandidates.Add((c, minLibs));
                            }
                        }

                        if (cliffCandidates.Count > 0)
                        {
                            Coord chosenCliff = cliffCandidates
                                .OrderBy(x => x.MinEnemyLibs)
                                .ThenBy(x => x.Cell)
                                .First().Cell;
                            TryEmit(player, SimulTerraformRecipe.BreachRaiseCliff, [a, b], SimulTerraformOp.SetHeight(chosenCliff, TerrainData.MaxHeight), isEdge: false);
                        }
                    }
                }
            }

            // 5. 双熔炉直连（两枚真实地脉熔炉，d ∈ [2, 4]）
            if (forgeN >= 2)
            {
                foreach ((Coord start, Coord end, ImmutableArray<Coord> segCells) in
                    SimulFieldMap.FindLineSegments(board, units, SimulUnitType.MagmaForge, 2, DualForgeMaxDist, SimulFieldMap.LineBlocker.EnergyPenetrating))
                {
                    if (!newlyLanded.Contains(start) && !newlyLanded.Contains(end))
                    {
                        continue;
                    }

                    Coord[] inner = [.. segCells.Where(c => c != start && c != end)];
                    if (inner.Any(c => !InScope(c)))
                    {
                        continue;
                    }

                    foreach (Coord c in inner)
                    {
                        if (!board.Map.IsPlayable(c))
                        {
                            continue;
                        }

                        if (board.Map.TerrainData.IsReclaimableWilds(c))
                        {
                            TryEmit(player, SimulTerraformRecipe.DualMagmaForge, [start, end], SimulTerraformOp.SetSurface(c, TerrainData.ScorchedSurface), isEdge: false);
                        }
                        else if (board.Map.TerrainData.IsUnbridgedDeepWater(c))
                        {
                            TryEmit(player, SimulTerraformRecipe.DualMagmaForge, [start, end], SimulTerraformOp.SetSurface(c, TerrainData.EvaporatedWaterSurface), isEdge: false);
                        }
                    }

                    var segSet = segCells.ToHashSet();
                    foreach (FenceEdge edge in board.Map.TerrainData.Fences.OrderBy(f => f.A).ThenBy(f => f.B))
                    {
                        if ((segSet.Contains(edge.A) || segSet.Contains(edge.B))
                            && InScope(edge.A)
                            && InScope(edge.B))
                        {
                            TryEmit(player, SimulTerraformRecipe.DualMagmaForge, [start, end], SimulTerraformOp.RemoveFence(edge), isEdge: true);
                        }
                    }
                }
            }
        }

        return (appliedOps.ToImmutable(), outcomes.ToImmutable());
    }

    private static bool IsCoveredByEnemy(
        GameBoard board,
        List<(Coord Coord, PlayerId Owner, SimulUnitType Type)> allUnits,
        PlayerId player,
        Coord outer)
    {
        foreach ((Coord coord, PlayerId owner, SimulUnitType type) in allUnits)
        {
            if (owner == player || Math.Abs(coord.X - outer.X) > 2 || Math.Abs(coord.Y - outer.Y) > 2)
            {
                continue;
            }

            ImmutableArray<Coord> reach = type is SimulUnitType.Watchtower or SimulUnitType.Geomancer
                ? Adjacency.SimulReach(
                    board.Map,
                    coord,
                    farReach: type == SimulUnitType.Watchtower,
                    ignoreSourceSuppression: type == SimulUnitType.Geomancer,
                    penetrateForest: false)
                : board.BaseReach(coord);
            if (reach.Contains(outer))
            {
                return true;
            }
        }

        return false;
    }

    private static int MinManhattanToEnemies(Coord cell, Coord[] enemies)
    {
        if (enemies.Length == 0)
        {
            return int.MaxValue;
        }

        int best = int.MaxValue;
        foreach (Coord e in enemies)
        {
            int d = Math.Abs(cell.X - e.X) + Math.Abs(cell.Y - e.Y);
            if (d < best)
            {
                best = d;
            }
        }

        return best;
    }
}
