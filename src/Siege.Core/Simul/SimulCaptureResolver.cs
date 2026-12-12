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

        return board[c].IsPlayableEmpty
            && !board.Map.TerrainData.IsUnbridgedDeepWater(c)
            && field.IsInVerdantGrove(owner, c);
    }

    /// <summary>按新玩法有效气边收集全盘整体（含双碑跨地形合串）。</summary>
    public static ImmutableArray<Group> EffectiveGroups(GameBoard board, SimulFieldMap field)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(field);

        var visited = new HashSet<Coord>();
        var groups = ImmutableArray.CreateBuilder<Group>();
        foreach (Coord start in board.OccupiedCoords())
        {
            if (visited.Contains(start) || board[start].Occupant is not { } occ)
            {
                continue;
            }

            var queue = new Queue<Coord>();
            var stones = new SortedSet<Coord>();
            visited.Add(start);
            queue.Enqueue(start);
            stones.Add(start);

            while (queue.Count > 0)
            {
                Coord cur = queue.Dequeue();
                foreach (Coord n in EffectiveLibertyNeighbors(board, field, occ.Owner, cur))
                {
                    if (!visited.Contains(n) && board[n].Occupant is { } other && other.Owner == occ.Owner)
                    {
                        visited.Add(n);
                        queue.Enqueue(n);
                        stones.Add(n);
                    }
                }
            }

            groups.Add(new Group(occ.Owner, [.. stones]));
        }

        return groups.ToImmutable();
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
        ArgumentNullException.ThrowIfNull(board);

        SimulFieldMap field = SimulFieldMap.Compute(board);
        var steps = ImmutableArray.CreateBuilder<SimulCaptureStep>();

        foreach (PlayerId capturer in order)
        {
            ImmutableArray<CapturedStone> removed = FindCapturedNonOwner(board, field, capturer);
            if (!removed.IsEmpty)
            {
                board.RemoveStones(removed.Select(s => s.Coord));
                field = SimulFieldMap.Compute(board);
            }

            steps.Add(new SimulCaptureStep(capturer, removed));
        }

        var isolatedAll = new SortedDictionary<Coord, CapturedStone>();
        while (true)
        {
            ImmutableArray<CapturedStone> roundRemoved = FindAllCaptured(board, field);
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
        }

        steps.Add(new SimulCaptureStep(null, [.. isolatedAll.Values]));
        return (steps.ToImmutable(), field);
    }

    private static ImmutableArray<CapturedStone> FindCapturedNonOwner(GameBoard board, SimulFieldMap field, PlayerId capturer)
    {
        var removed = new SortedDictionary<Coord, CapturedStone>();
        foreach (Group group in EffectiveGroups(board, field))
        {
            if (group.Owner == capturer || !EffectiveLiberties(board, field, group).IsEmpty)
            {
                continue;
            }

            foreach (Coord c in group.Stones)
            {
                Occupant occ = board[c].Occupant ?? throw new SiegeRuleException($"整体与盘面不一致：{c.ToNotation()} 已为空。");
                removed[c] = new CapturedStone(c, occ.Owner, occ.Type);
            }
        }

        return [.. removed.Values];
    }

    private static ImmutableArray<CapturedStone> FindAllCaptured(GameBoard board, SimulFieldMap field)
    {
        var removed = new SortedDictionary<Coord, CapturedStone>();
        foreach (Group group in EffectiveGroups(board, field))
        {
            if (!EffectiveLiberties(board, field, group).IsEmpty)
            {
                continue;
            }

            foreach (Coord c in group.Stones)
            {
                Occupant occ = board[c].Occupant ?? throw new SiegeRuleException($"整体与盘面不一致：{c.ToNotation()} 已为空。");
                removed[c] = new CapturedStone(c, occ.Owner, occ.Type);
            }
        }

        return [.. removed.Values];
    }
}
