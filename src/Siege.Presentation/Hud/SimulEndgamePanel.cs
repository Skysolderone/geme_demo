using System.Collections.Immutable;
using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Core.Simul;
using Siege.Presentation.Text;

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

/// <summary>清算面板里的一行候选：编号、名字（带入件带标记）、位置（安全槽 / 槽 / 临时槽 / 列表，挑选时写来自谁）、是否已选。</summary>
public sealed record SimulEndgameRowView(int Id, string NameText, string PlaceText, bool Selected);

/// <summary>
/// 清算面板里本机这一步的全部内容（simul-c C3-S2）：标题、说明、候选行、计数、确认按钮文案与能否点、Core 给的拒绝原因、保留这一步的"沿用安全槽"、奖池说明。
/// 只读视图模型：文字都已排好，引擎层只摆放与转发点击。
/// </summary>
public sealed record SimulEndgameStepView(
    SimulEndgameStep Step,
    string TitleText,
    string HintText,
    ImmutableArray<SimulEndgameRowView> Rows,
    string CountText,
    string ConfirmText,
    bool CanConfirm,
    string? RefusalText,
    bool ShowKeepSafe,
    string? PoolText);

/// <summary>清算总结（simul-c C3-S2）：标题、每人一行（本机在前）、奖池一行、档案一行。</summary>
public sealed record SimulEndgameSummaryView(string TitleText, ImmutableArray<string> Rows, string PoolLine, string ProfileLine);

/// <summary>
/// 本机这一步的选件状态（simul-c C3-S2）：按点选先后保存（挑选时它就是意愿顺序）。初始为预选（N3）；点一下选中、再点取消；
/// 允许选超过额度——是否能交由 Core 判（<see cref="SimulEndgameSession.Refusal"/>），面板据此禁用确认并写出原因。
/// </summary>
public sealed class SimulEndgamePicker
{
    private readonly List<int> _selected = [];
    private ImmutableHashSet<int> _candidates = [];

    /// <summary>当前对应的选择项（谁、哪一步）；未初始化为 <c>null</c>。</summary>
    public (PlayerId Player, SimulEndgameStep Step)? Key { get; private set; }

    /// <summary>已选的编号（按点选先后）。</summary>
    public ImmutableArray<int> Selected => [.. _selected];

    /// <summary>是否已按 <paramref name="pending"/> 初始化（同一人同一步）。</summary>
    public bool IsFor(SimulEndgamePending pending)
    {
        ArgumentNullException.ThrowIfNull(pending);
        return Key == (pending.Player, pending.Step);
    }

    /// <summary>按一项待做的选择初始化：候选来自 Core，已选 = 预选（<see cref="SimulEndgamePanel.Preselect"/>）。</summary>
    public void Reset(SimulEndgamePending pending)
    {
        ArgumentNullException.ThrowIfNull(pending);
        Key = (pending.Player, pending.Step);
        _candidates = [.. pending.Candidates.Select(c => c.Id)];
        _selected.Clear();
        _selected.AddRange(SimulEndgamePanel.Preselect(pending));
    }

    /// <summary>点一件候选：没选就选上（排到最后），已选就取消。不在候选里的编号不理会，返回 <c>false</c>。</summary>
    public bool Toggle(int id)
    {
        if (!_candidates.Contains(id))
        {
            return false;
        }

        if (!_selected.Remove(id))
        {
            _selected.Add(id);
        }

        return true;
    }

    /// <summary>清空（交上之后）。</summary>
    public void Clear()
    {
        Key = null;
        _candidates = [];
        _selected.Clear();
    }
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

    /// <summary>
    /// 本机这一步的面板（S2）。<paramref name="refusal"/> 是 Core 对当前已选的判定（<see cref="SimulEndgameSession.Refusal"/>，能交为 <c>null</c>）；
    /// <paramref name="winnerRank"/> 是本机的胜者名次（挑选这一步用）；<paramref name="pool"/> 是固定后的整个奖池（挑选这一步写出已被名次更前者选走的件）。
    /// </summary>
    public static SimulEndgameStepView Step(
        SimulEndgamePending pending, SimulEndgamePicker picker, string? refusal, int? winnerRank = null, ImmutableArray<SimulEndgameRelic>? pool = null)
    {
        ArgumentNullException.ThrowIfNull(pending);
        ArgumentNullException.ThrowIfNull(picker);
        ImmutableArray<int> selected = picker.Selected;
        ImmutableArray<SimulEndgameRowView> rows =
        [
            .. pending.Candidates.Select(c => new SimulEndgameRowView(
                c.Id,
                SimulTexts.EndgameRelicName(c),
                pending.Step == SimulEndgameStep.Pick ? SimulTexts.EndgameFrom(c.Holder) : SimulTexts.EndgamePlace(c.Slot),
                selected.Contains(c.Id))),
        ];
        Dictionary<int, SimulEndgameRelic> byId = pending.Candidates.ToDictionary(c => c.Id);
        string? poolText = null;
        if (pending.Step == SimulEndgameStep.Pick && pool is { } all)
        {
            HashSet<int> remaining = [.. pending.Candidates.Select(c => c.Id)];
            poolText = SimulTexts.EndgamePickedBefore(all.Length, [.. all.Where(r => !remaining.Contains(r.Id))]);
        }

        return new SimulEndgameStepView(
            pending.Step,
            SimulTexts.EndgameStepTitle(pending.Step, pending.Limit, winnerRank),
            SimulTexts.EndgameStepHint(pending.Step, [.. pending.Default.Where(byId.ContainsKey).Select(id => byId[id])]),
            rows,
            SimulTexts.EndgameCount(selected.Length, pending.Limit),
            SimulTexts.EndgameConfirm(pending.Step),
            refusal is null,
            refusal is null ? null : SimulTexts.EndgameRefusal(refusal),
            pending.Step == SimulEndgameStep.Retain,
            poolText);
    }

    /// <summary>清算总结（S2）：本机一行在前，其余按清算报告的顺序（终局名次）；奖池一行；档案一行（写回结果与结算后的库存）。</summary>
    public static SimulEndgameSummaryView Summary(SimulEndgameReport report, PlayerId me, SimulProfileWrite write, RelicProfile? after)
    {
        ArgumentNullException.ThrowIfNull(report);
        ImmutableArray<string> rows =
        [
            SimulTexts.EndgameRow(report.Of(me), me),
            .. report.Players.Where(p => p.Player != me).Select(p => SimulTexts.EndgameRow(p, me)),
        ];
        return new SimulEndgameSummaryView(
            SimulTexts.EndgameDoneTitle,
            rows,
            SimulTexts.EndgamePoolLine(report),
            SimulTexts.EndgameProfileLine(write, report.Of(me).Gains, after));
    }
}
