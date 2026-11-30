using System.Collections.Immutable;
using Siege.Core.Simul;

namespace Siege.Presentation.Hud;

/// <summary>本机档案写回的结果（清算总结里"档案"一行，simul-c C3）。</summary>
public enum SimulProfileWrite
{
    /// <summary>已写入档案（<see cref="Core.PieceRelics.RelicProfileStore.Settle"/> 返回真）。</summary>
    Written,

    /// <summary>本局没有开启带入带出（<c>--no-carry</c>、自动化模式、没有档案存取），不写档案。</summary>
    CarryOff,

    /// <summary>档案来自更新的版本：只读，本局不写回。</summary>
    ReadOnly,

    /// <summary>档案里没有本局的在途记录（同一局只结算一次 / 已按中途退出结算），未写入。</summary>
    NoInFlight,
}

/// <summary>关窗提示所处的阶段（simul-c C3，三种文案）。</summary>
public enum SimulQuitStage
{
    /// <summary>对局进行中、本机仍在参赛。</summary>
    InMatch,

    /// <summary>本机已认输、对局未结束。</summary>
    Resigned,

    /// <summary>对局已结束、信物清算还没完成。</summary>
    Settling,
}

/// <summary>
/// 新玩法终局清算在表现层的纯函数（simul-c C3）：本机一项选择的预选（N3）、能否直接代交、清算报告的件数守恒自检、关窗提示的阶段。
/// 不做规则计算——候选、额度、缺省都来自 Core 的 <see cref="SimulEndgamePending"/>，排序沿用 <see cref="SimulEndgameAi.Ranked"/>。
/// </summary>
public static class SimulEndgamePanel
{
    /// <summary>
    /// 一项本机选择的预选（N3）：保留 = 当前安全槽里的件（Core 给的缺省）；带出 = 按 AI 排序取满额（持有不超过 5 件即全选）；挑选 = 按 AI 排序取满额。
    /// 直接确认预选不会让信物白白消失。
    /// </summary>
    public static ImmutableArray<int> Preselect(SimulEndgamePending pending)
    {
        ArgumentNullException.ThrowIfNull(pending);
        return pending.Step switch
        {
            SimulEndgameStep.Retain => pending.Default,
            SimulEndgameStep.CarryOut => [.. SimulEndgameAi.CarryOut(pending.Candidates).Take(pending.Limit)],
            SimulEndgameStep.Pick => SimulEndgameAi.Picks(pending.Candidates, pending.Limit),
            _ => throw new ArgumentException($"步骤 {pending.Step} 没有可做的选择。", nameof(pending)),
        };
    }

    /// <summary>没有可选的信物（候选为空或额度为 0）：不弹面板，直接代交（保留交"不调整"，带出与挑选交空）。</summary>
    public static bool AutoSkip(SimulEndgamePending pending)
    {
        ArgumentNullException.ThrowIfNull(pending);
        return pending.Candidates.IsEmpty || pending.Limit == 0;
    }

    /// <summary>
    /// 清算报告的件数守恒自检（探针与有人值守自检用）：每人"持有 = 保留 + 入池 + 带出 + 未带出消失"且互不重复；
    /// 奖池 = 全部入池件；挑选件都在奖池里且不重复；被挑走 + 剩下消失 = 奖池件数。返回发现的问题（空即通过）。
    /// </summary>
    public static ImmutableArray<string> Audit(SimulEndgameReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        List<string> problems = [];
        foreach (SimulEndgamePlayer p in report.Players)
        {
            int[] parts = [.. p.Retained.Concat(p.Pooled).Concat(p.CarriedOut).Concat(p.Dropped).Select(r => r.Id)];
            if (parts.Length != parts.Distinct().Count() || !parts.Order().SequenceEqual(p.Held.Select(r => r.Id).Order()))
            {
                problems.Add($"{p.Player} 持有 {p.Held.Length} 件，保留 {p.Retained.Length} + 入池 {p.Pooled.Length} + 带出 {p.CarriedOut.Length} + 未带出消失 {p.Dropped.Length} 不守恒");
            }
        }

        int[] pool = [.. report.Pool.Select(r => r.Id).Order()];
        if (!pool.SequenceEqual(report.Players.SelectMany(p => p.Pooled).Select(r => r.Id).Order()))
        {
            problems.Add("奖池与各败者的入池件不一致");
        }

        int[] picked = [.. report.Players.SelectMany(p => p.Picked).Select(r => r.Id)];
        if (picked.Length != picked.Distinct().Count() || picked.Any(id => !pool.Contains(id)))
        {
            problems.Add("挑选件有重复或不在奖池里");
        }

        if (picked.Length + report.Vanished.Length != pool.Length || report.Vanished.Any(v => picked.Contains(v.Id) || !pool.Contains(v.Id)))
        {
            problems.Add($"被挑走 {picked.Length} + 剩下消失 {report.Vanished.Length} ≠ 奖池 {pool.Length}");
        }

        return [.. problems];
    }

    /// <summary>关窗提示的阶段：对局已结束（清算未完成）&gt; 本机已认输 &gt; 对局中。</summary>
    public static SimulQuitStage QuitStage(bool over, bool active) =>
        over ? SimulQuitStage.Settling : !active ? SimulQuitStage.Resigned : SimulQuitStage.InMatch;
}
