using System.Collections.Immutable;
using Siege.Core.Batch;
using Siege.Core.Board;

namespace Siege.Core.Simul;

/// <summary>
/// 新玩法动态围杀与链式崩解结算器（simul-unit-redesign）：
/// 气边综合「物理气边 − 敌方盾墙阻断边 + 己方双碑气脉」，空浅滩在己方生机林域内恢复为有效气；
/// 每当任一顺位（或孤立自绝步）实际移除至少 1 枚单位，立刻全量重算 <see cref="SimulFieldMap"/>。
/// </summary>
public static class SimulCaptureResolver
{
    /// <summary>计算格 <paramref name="c"/> 对 <paramref name="owner"/> 的新玩法有效气边邻居（物理气边 − 敌盾墙 + 双碑气脉）。</summary>
    public static ImmutableArray<Coord> EffectiveLibertyNeighbors(GameBoard board, SimulFieldMap field, PlayerId owner, Coord c)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(field);

        if (!field.TouchesEnemyShieldWall(owner, c) && !field.HasObeliskLinkAt(owner, c))
        {
            return board.LibertyNeighbors(c);
        }

        var set = new SortedSet<Coord>();
        foreach (Coord n in board.LibertyNeighbors(c))
        {
            if (!field.IsShieldWallBlockedFor(owner, c, n))
            {
                set.Add(n);
            }
        }

        foreach (Coord linked in field.ObeliskLinksOf(owner, c))
        {
            set.Add(linked);
        }

        return [.. set];
    }

    /// <summary>格 <paramref name="c"/> 此刻能否作为 <paramref name="owner"/> 的有效气（含生机林域内己方浅滩恢复气）。</summary>
    public static bool EffectiveGivesLiberty(GameBoard board, SimulFieldMap field, PlayerId owner, Coord c)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(field);
        if (board.GivesLiberty(c))
        {
            return true;
        }

        return field.HasAnyVerdantGroves
            && board.IsPlayableEmptyFast(c)
            && board.IsShallowsCell(c)
            && field.IsInVerdantGrove(owner, c);
    }

    /// <summary>按新玩法有效气边收集全盘整体（含双碑跨地形合串）。</summary>
    public static ImmutableArray<Group> EffectiveGroups(GameBoard board, SimulFieldMap field)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(field);

        if (!field.HasAnyObeliskLinks && !AnyOccupiedTouchesEnemyShieldWall(board, field))
        {
            return board.AllGroups();
        }

        int width = board.Width;
        var visited = new bool[width * board.Height];
        var groups = ImmutableArray.CreateBuilder<Group>();
        var queue = new Queue<Coord>();
        foreach (Coord start in board.OccupiedCoords())
        {
            int si = (start.Y * width) + start.X;
            if (visited[si] || board.OccupantAt(start) is not { } occ)
            {
                continue;
            }

            var stones = new List<Coord>();
            visited[si] = true;
            queue.Enqueue(start);
            stones.Add(start);

            while (queue.Count > 0)
            {
                Coord cur = queue.Dequeue();
                foreach (Coord n in EffectiveLibertyNeighbors(board, field, occ.Owner, cur))
                {
                    int ni = (n.Y * width) + n.X;
                    if (!visited[ni] && board.OccupantAt(n) is { } other && other.Owner == occ.Owner)
                    {
                        visited[ni] = true;
                        queue.Enqueue(n);
                        stones.Add(n);
                    }
                }
            }

            stones.Sort();
            groups.Add(new Group(occ.Owner, [.. stones]));
        }

        return groups.ToImmutable();
    }

    private static bool AnyOccupiedTouchesEnemyShieldWall(GameBoard board, SimulFieldMap field)
    {
        if (!field.HasAnyShieldWalls)
        {
            return false;
        }

        foreach (Coord c in board.OccupiedCoords())
        {
            if (board.OccupantAt(c) is { } occ && field.TouchesEnemyShieldWall(occ.Owner, c))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>计算整体 <paramref name="group"/> 在动态场域 <paramref name="field"/> 下的全部有效气。</summary>
    public static ImmutableArray<Coord> EffectiveLiberties(GameBoard board, SimulFieldMap field, Group group)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(group);

        var libs = new SortedSet<Coord>();
        foreach (Coord stone in group.Stones)
        {
            foreach (Coord n in EffectiveLibertyNeighbors(board, field, group.Owner, stone))
            {
                if (EffectiveGivesLiberty(board, field, group.Owner, n))
                {
                    libs.Add(n);
                }
            }
        }

        return [.. libs];
    }

    /// <summary>按顺位逐人提走无气非本人整体并实时重算场域，再循环执行孤立自绝直至盘面稳定。</summary>
    public static (ImmutableArray<SimulCaptureStep> Steps, SimulFieldMap FinalField) Resolve(
        GameBoard board,
        ImmutableArray<PlayerId> order)
    {
        (ImmutableArray<SimulCaptureStep> steps, _, SimulFieldMap finalField, _) = ResolveDetailed(board, order);
        return (steps, finalField);
    }

    /// <summary>同 <see cref="Resolve"/>，并一并返回围杀前初始场域与终算场域供演出规划差分。</summary>
    internal static (ImmutableArray<SimulCaptureStep> Steps, SimulFieldMap InitialField, SimulFieldMap FinalField) ResolveWithInitialField(
        GameBoard board,
        ImmutableArray<PlayerId> order)
    {
        (ImmutableArray<SimulCaptureStep> steps, SimulFieldMap initialField, SimulFieldMap finalField, _) = ResolveDetailed(board, order);
        return (steps, initialField, finalField);
    }

    /// <summary>同 <see cref="Resolve"/>，并一并返回最终整体数组以供推演复用。</summary>
    internal static (ImmutableArray<SimulCaptureStep> Steps, SimulFieldMap FinalField, ImmutableArray<Group> FinalGroups) ResolveWithGroups(
        GameBoard board,
        ImmutableArray<PlayerId> order)
    {
        (ImmutableArray<SimulCaptureStep> steps, _, SimulFieldMap finalField, ImmutableArray<Group> finalGroups) = ResolveDetailed(board, order);
        return (steps, finalField, finalGroups);
    }

    private static (ImmutableArray<SimulCaptureStep> Steps, SimulFieldMap InitialField, SimulFieldMap FinalField, ImmutableArray<Group> FinalGroups) ResolveDetailed(
        GameBoard board,
        ImmutableArray<PlayerId> order)
    {
        ArgumentNullException.ThrowIfNull(board);

        SimulFieldMap field = SimulFieldMap.Compute(board);
        SimulFieldMap initialField = field;
        ImmutableArray<Group> currentGroups = EffectiveGroups(board, field);
        var steps = ImmutableArray.CreateBuilder<SimulCaptureStep>();

        foreach (PlayerId capturer in order)
        {
            ImmutableArray<CapturedStone> removed = FindCapturedNonOwner(board, field, currentGroups, capturer);
            ImmutableArray<SimulCaptureAssailant> assailants = [];
            if (!removed.IsEmpty)
            {
                assailants = CollectAssailants(board, field, capturer, removed);
                board.RemoveStones(removed.Select(s => s.Coord));
                field = SimulFieldMap.Compute(board);
                currentGroups = EffectiveGroups(board, field);
            }

            steps.Add(new SimulCaptureStep(capturer, removed) { Assailants = assailants });
        }

        var isolatedAll = new SortedDictionary<Coord, CapturedStone>();
        while (true)
        {
            ImmutableArray<CapturedStone> roundRemoved = FindAllCaptured(board, field, currentGroups);
            if (roundRemoved.IsEmpty)
            {
                break;
            }

            board.RemoveStones(roundRemoved.Select(s => s.Coord));
            foreach (CapturedStone s in roundRemoved)
            {
                isolatedAll[s.Coord] = s;
            }

            field = SimulFieldMap.Compute(board);
            currentGroups = EffectiveGroups(board, field);
        }

        steps.Add(new SimulCaptureStep(null, [.. isolatedAll.Values]));
        return (steps.ToImmutable(), initialField, field, currentGroups);
    }

    private static bool HasAnyEffectiveLiberty(GameBoard board, SimulFieldMap field, Group group)
    {
        foreach (Coord stone in group.Stones)
        {
            foreach (Coord n in EffectiveLibertyNeighbors(board, field, group.Owner, stone))
            {
                if (EffectiveGivesLiberty(board, field, group.Owner, n))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static ImmutableArray<CapturedStone> FindCapturedNonOwner(GameBoard board, SimulFieldMap field, ImmutableArray<Group> groups, PlayerId capturer)
    {
        var removed = new SortedDictionary<Coord, CapturedStone>();
        foreach (Group group in groups)
        {
            if (group.Owner == capturer || HasAnyEffectiveLiberty(board, field, group))
            {
                continue;
            }

            foreach (Coord c in group.Stones)
            {
                Occupant occ = board.OccupantAt(c) ?? throw new SiegeRuleException($"整体与盘面不一致：{c.ToNotation()} 已为空。");
                removed[c] = new CapturedStone(c, occ.Owner, occ.Type);
            }
        }

        return [.. removed.Values];
    }

    private static ImmutableArray<CapturedStone> FindAllCaptured(GameBoard board, SimulFieldMap field, ImmutableArray<Group> groups)
    {
        var removed = new SortedDictionary<Coord, CapturedStone>();
        foreach (Group group in groups)
        {
            if (HasAnyEffectiveLiberty(board, field, group))
            {
                continue;
            }

            foreach (Coord c in group.Stones)
            {
                Occupant occ = board.OccupantAt(c) ?? throw new SiegeRuleException($"整体与盘面不一致：{c.ToNotation()} 已为空。");
                removed[c] = new CapturedStone(c, occ.Owner, occ.Type);
            }
        }

        return [.. removed.Values];
    }

    private static ImmutableArray<SimulCaptureAssailant> CollectAssailants(
        GameBoard board,
        SimulFieldMap field,
        PlayerId capturer,
        ImmutableArray<CapturedStone> removed)
    {
        HashSet<Coord> removedSet = [.. removed.Select(s => s.Coord)];
        var best = new SortedDictionary<Coord, (PlayerId Owner, PieceType Type, Coord TargetCell, bool IsCapturer, int Dist)>();

        void Consider(Coord cand, PlayerId victimOwner, Coord victimCoord)
        {
            if (removedSet.Contains(cand) || board.OccupantAt(cand) is not { } occ || occ.Owner == victimOwner)
            {
                return;
            }

            bool isCap = occ.Owner == capturer;
            int dist = Math.Abs(cand.X - victimCoord.X) + Math.Abs(cand.Y - victimCoord.Y);
            if (!best.TryGetValue(cand, out var prev)
                || (isCap && !prev.IsCapturer)
                || (isCap == prev.IsCapturer && (dist < prev.Dist || (dist == prev.Dist && victimCoord.CompareTo(prev.TargetCell) < 0))))
            {
                best[cand] = (occ.Owner, occ.Type, victimCoord, isCap, dist);
            }
        }

        foreach (CapturedStone victim in removed)
        {
            foreach (Coord n in board.LibertyNeighbors(victim.Coord))
            {
                Consider(n, victim.Owner, victim.Coord);
            }

            foreach (Coord n in EffectiveLibertyNeighbors(board, field, victim.Owner, victim.Coord))
            {
                Consider(n, victim.Owner, victim.Coord);
            }

            if (field.TouchesEnemyShieldWall(victim.Owner, victim.Coord))
            {
                foreach (SimulLineEffect line in field.Lines)
                {
                    if (line.Kind == SimulLineKind.ShieldWall
                        && line.Owner != victim.Owner
                        && line.Cells.Any(c => Math.Abs(c.X - victim.Coord.X) + Math.Abs(c.Y - victim.Coord.Y) <= 1))
                    {
                        Consider(line.Start, victim.Owner, victim.Coord);
                        Consider(line.End, victim.Owner, victim.Coord);
                    }
                }
            }
        }

        return [.. best.Select(kv => new SimulCaptureAssailant(kv.Key, kv.Value.Owner, kv.Value.Type, kv.Value.TargetCell))];
    }
}
