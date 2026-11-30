using System.Collections.Immutable;
using Siege.Core.Board;
using Siege.Core.PieceRelics;

namespace Siege.Core.Simul;

/// <summary>
/// AI 的终局清算选择（simul-c J3 / J5）：确定性的简单规则，<b>不消费任何随机</b>，Sim、Godot、测试共用。
/// <list type="bullet">
/// <item>败者保留：沿用当前安全槽（交"不调整"，即 <c>null</c>）。</item>
/// <item>胜者带出：按 <see cref="Ranked"/>（稀有优先 → 军旗 &gt; 号令 &gt; 战鼓 &gt; 望台 &gt; 百变 → 编号）取前 5 件。</item>
/// <item>奖池挑选：同一排序，从剩余奖池里取到额度为止。</item>
/// </list>
/// </summary>
public static class SimulEndgameAi
{
    /// <summary>AI 的偏好次序：稀有优先，再按 军旗 &gt; 号令 &gt; 战鼓 &gt; 望台 &gt; 百变（与 AI 装槽同一优先级），再按编号升序。</summary>
    public static IEnumerable<SimulEndgameRelic> Ranked(IEnumerable<SimulEndgameRelic> relics)
    {
        ArgumentNullException.ThrowIfNull(relics);
        return relics
            .OrderBy(r => RelicKinds.TierOf(r.Kind) == RelicTier.Rare ? 0 : 1)
            .ThenBy(r => SimulGreedyAi.EquipPriority(r.Kind))
            .ThenBy(r => r.Id);
    }

    /// <summary>胜者带出：终局仍持有的信物按 <see cref="Ranked"/> 取前 <see cref="SimulEndgame.MaxCarriedOut"/> 件。</summary>
    public static ImmutableArray<int> CarryOut(IEnumerable<SimulEndgameRelic> held) =>
        [.. Ranked(held).Take(SimulEndgame.MaxCarriedOut).Select(r => r.Id)];

    /// <summary>奖池挑选：剩余奖池按 <see cref="Ranked"/> 取前 <paramref name="limit"/> 件。</summary>
    public static ImmutableArray<int> Picks(IEnumerable<SimulEndgameRelic> remaining, int limit)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        return [.. Ranked(remaining).Take(limit).Select(r => r.Id)];
    }

    /// <summary>一项待做选择的 AI 答案：保留为 <c>null</c>（沿用当前安全槽），带出与挑选按上面的规则。</summary>
    public static ImmutableArray<int>? Choose(SimulEndgamePending pending)
    {
        ArgumentNullException.ThrowIfNull(pending);
        return pending.Step switch
        {
            SimulEndgameStep.Retain => null,
            SimulEndgameStep.CarryOut => CarryOut(pending.Candidates),
            SimulEndgameStep.Pick => Picks(pending.Candidates, pending.Limit),
            _ => throw new ArgumentException($"步骤 {pending.Step} 没有可做的选择。", nameof(pending)),
        };
    }

    /// <summary>
    /// 推进清算：把轮到 <paramref name="aiPlayers"/> 的选择按 AI 规则一路交完，停在轮到其他玩家（本机）的那一步，或者到完成。
    /// 返回停下时轮到的那项本机选择；清算完成时返回 <c>null</c>。
    /// </summary>
    public static SimulEndgamePending? Advance(SimulEndgameSession session, IReadOnlySet<PlayerId> aiPlayers)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(aiPlayers);
        while (session.Step != SimulEndgameStep.Done)
        {
            ImmutableArray<SimulEndgamePending> pending = session.Pending;
            SimulEndgamePending? ai = pending.FirstOrDefault(p => aiPlayers.Contains(p.Player));
            if (ai is null)
            {
                return pending[0];
            }

            ImmutableArray<int>? choice = Choose(ai);
            session.Submit(ai.Player, choice is { } ids ? ids : null);
        }

        return null;
    }
}
