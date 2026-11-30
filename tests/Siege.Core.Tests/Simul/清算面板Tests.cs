using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Core.Simul;
using Siege.Presentation.Hud;
using Siege.Presentation.Text;

namespace Siege.Core.Tests.Simul;

/// <summary>
/// Requirement：清算面板（simul-c C3-S2；N2、N3、N5）。表现层的清算面板视图模型、选件状态、清算总结与截图预览的示例清算，以及认输确认与快进的文案。
/// 示例清算取自 <see cref="SimulEndgameSamples"/>（本机 P0）。
/// </summary>
public sealed class 清算面板Tests
{
    private static readonly PlayerId Me = SimulEndgameSamples.Me;

    [Fact]
    public void 保留面板初始为预选并列出位置()
    {
        SimulEndgamePending pending = SimulEndgameSamples.RetainPending();
        SimulEndgameStepView view = Build(pending, refusal: null);

        Assert.Equal("信物丢弃：选至多 2 件保留，其余进入公共奖池", view.TitleText);
        Assert.Equal("不调整即保留当前安全槽里的件：#3 战鼓（带入·保）、#5 号令", view.HintText);
        Assert.Equal(["#3 战鼓（带入·保）", "#5 号令", "#6 望台", "#9 百变"], view.Rows.Select(r => r.NameText));
        Assert.Equal(["安全槽 1", "安全槽 2", "槽 3", "列表"], view.Rows.Select(r => r.PlaceText));
        Assert.Equal([true, true, false, false], view.Rows.Select(r => r.Selected));
        Assert.Equal(("已选 2 / 2", "确认保留", true, true), (view.CountText, view.ConfirmText, view.CanConfirm, view.ShowKeepSafe));
        Assert.Null(view.RefusalText);
        Assert.Null(view.PoolText);
    }

    [Fact]
    public void 点选与取消按先后保存()
    {
        var picker = new SimulEndgamePicker();
        SimulEndgamePending pending = SimulEndgameSamples.RetainPending();
        Assert.False(picker.IsFor(pending));
        picker.Reset(pending);
        Assert.True(picker.IsFor(pending));
        Assert.Equal([3, 5], picker.Selected);

        Assert.True(picker.Toggle(9));
        Assert.Equal([3, 5, 9], picker.Selected);
        Assert.True(picker.Toggle(3));
        Assert.Equal([5, 9], picker.Selected);
        Assert.False(picker.Toggle(42));   // 不在候选里
        Assert.Equal([5, 9], picker.Selected);

        picker.Clear();
        Assert.Empty(picker.Selected);
        Assert.False(picker.IsFor(pending));
    }

    [Fact]
    public void 超额时确认禁用并写出原因()
    {
        // 允许多选；能否交由 Core 判，面板据此禁用确认并写出原因。
        SimulEndgamePending pending = SimulEndgameSamples.RetainPending();
        var picker = new SimulEndgamePicker();
        picker.Reset(pending);
        picker.Toggle(9);
        string? refusal = SimulEndgame.RetainRefusal(SimulEndgameSamples.LoserInput().Seat(Me), picker.Selected);
        Assert.NotNull(refusal);

        SimulEndgameStepView view = SimulEndgamePanel.Step(pending, picker, refusal);
        Assert.Equal("已选 3 / 2", view.CountText);
        Assert.False(view.CanConfirm);
        Assert.Equal($"不能这样选：{refusal}。", view.RefusalText);

        picker.Toggle(9);
        Assert.Null(SimulEndgame.RetainRefusal(SimulEndgameSamples.LoserInput().Seat(Me), picker.Selected));
    }

    [Fact]
    public void 带出面板预选满额()
    {
        // 持有 6 件、额度 5：按 稀有优先 → 军旗 > 号令 > 战鼓 > 望台 > 百变 → 编号 预选，百变 #6 落选。
        SimulEndgameStepView view = Build(SimulEndgameSamples.CarryOutPending(), refusal: null, rank: 2);
        Assert.Equal("胜者带出：选至多 5 件带回档案，没选的件消失（不进奖池）", view.TitleText);
        Assert.Equal([3, 4, 5, 7, 8], view.Rows.Where(r => r.Selected).Select(r => r.Id).Order());
        Assert.False(view.ShowKeepSafe);
        Assert.Equal(("已选 5 / 5", "确认带出"), (view.CountText, view.ConfirmText));
        Assert.Equal("临时槽 1", SimulTexts.EndgamePlace(SimulRelicRules.FixedSlots));
    }

    [Fact]
    public void 挑选面板写出奖池与来源()
    {
        // 奖池 6 件（P2 入池 4 件、认输的 P3 入池 2 件）；第一名先按 AI 规则挑走号令 #12、#17 与战鼓 #15。
        Assert.Equal([12, 13, 15, 16, 17, 18], SimulEndgameSamples.Pool().Select(r => r.Id));
        Assert.Equal([12, 17, 15], SimulEndgameSamples.FirstPicks());
        SimulEndgameStepView view = Build(SimulEndgameSamples.PickPending(), refusal: null, rank: 2, pool: SimulEndgameSamples.Pool());

        Assert.Equal("公共奖池挑选：第 2 名可选 2 件", view.TitleText);
        Assert.Equal("奖池共 6 件，名次更前的胜者已选走：#12 号令、#15 战鼓、#17 号令", view.PoolText);
        Assert.Equal([13, 16, 18], view.Rows.Select(r => r.Id));
        Assert.Equal([$"来自 {Labels.Player(new PlayerId(2))}", $"来自 {Labels.Player(new PlayerId(2))}", $"来自 {Labels.Player(new PlayerId(3))}"], view.Rows.Select(r => r.PlaceText));
        Assert.Equal([13, 16], view.Rows.Where(r => r.Selected).Select(r => r.Id));
        Assert.Equal("确认挑选", view.ConfirmText);
    }

    [Fact]
    public void 总结本机一行在前()
    {
        SimulEndgameReport report = SimulEndgameSamples.Report();
        Assert.Empty(SimulEndgamePanel.Audit(report));
        SimulEndgameSummaryView summary = SimulEndgamePanel.Summary(report, Me, SimulProfileWrite.Written, SimulEndgameSamples.ProfileAfter());

        Assert.Equal(SimulTexts.EndgameDoneTitle, summary.TitleText);
        Assert.Equal(4, summary.Rows.Length);
        Assert.StartsWith("你：胜者第 2 名 · 带出 ", summary.Rows[0], StringComparison.Ordinal);
        Assert.Contains("没带出而消失 #6 百变", summary.Rows[0], StringComparison.Ordinal);
        Assert.StartsWith($"{Labels.Player(new PlayerId(1))}：胜者第 1 名", summary.Rows[1], StringComparison.Ordinal);
        Assert.Equal(SimulTexts.EndgamePoolLine(report), summary.PoolLine);
        Assert.StartsWith("写入档案：库存 +7（", summary.ProfileLine, StringComparison.Ordinal);
        Assert.Equal("本局未开启带入带出，不写档案", SimulEndgamePanel.Summary(report, Me, SimulProfileWrite.CarryOff, null).ProfileLine);
    }

    [Fact]
    public void 预览参数解析()
    {
        Assert.Equal(SimulEndgamePreviewKind.Retain, SimulEndgameSamples.Parse("retain"));
        Assert.Equal(SimulEndgamePreviewKind.CarryOut, SimulEndgameSamples.Parse("carryout"));
        Assert.Equal(SimulEndgamePreviewKind.Pick, SimulEndgameSamples.Parse("pick"));
        Assert.Equal(SimulEndgamePreviewKind.Summary, SimulEndgameSamples.Parse("summary"));
        Assert.Null(SimulEndgameSamples.Parse("Retain"));
        Assert.Null(SimulEndgameSamples.Parse(null));
    }

    [Fact]
    public void 认输确认与快进文案()
    {
        // N5：确认框写明按此刻安全槽保留（终局时仍持有的为准）、对局由 AI 继续；N2：认输后快进到终局。
        Assert.Contains("按此刻安全槽里的件保留（终局时仍持有的为准），对局由 AI 继续", SimulTexts.ResignConfirm, StringComparison.Ordinal);
        Assert.Equal("快进到终局", SimulTexts.FastForward);
        Assert.Contains("零演出", SimulTexts.FastForwarding, StringComparison.Ordinal);
    }

    [Fact]
    public void 清算面板文案不含禁用词()
    {
        SimulEndgameStepView[] views =
        [
            Build(SimulEndgameSamples.RetainPending(), "示例原因"),
            Build(SimulEndgameSamples.CarryOutPending(), null, 2),
            Build(SimulEndgameSamples.PickPending(), null, 2, SimulEndgameSamples.Pool()),
        ];
        string[] texts =
        [
            .. views.SelectMany(v => new[] { v.TitleText, v.HintText, v.CountText, v.ConfirmText, v.RefusalText ?? "—", v.PoolText ?? "—" }),
            .. views.SelectMany(v => v.Rows.SelectMany(r => new[] { r.NameText, r.PlaceText })),
            SimulTexts.EndgameKeepSafe, SimulTexts.EndgameDismiss, SimulTexts.EndgameSummaryToggle, SimulTexts.ResignConfirm,
            SimulTexts.ResignConfirmYes, SimulTexts.FastForward, SimulTexts.FastForwarding, SimulTexts.EndgamePreviewHeader,
        ];
        Assert.All(texts, t => Assert.False(string.IsNullOrWhiteSpace(t)));
        Assert.All(texts, t => Assert.DoesNotContain("棋盘", t, StringComparison.Ordinal));
        Assert.All(texts, t => Assert.DoesNotContain("棋子", t, StringComparison.Ordinal));
        Assert.All(texts, t => Assert.DoesNotContain("大回合", t, StringComparison.Ordinal));
    }

    private static SimulEndgameStepView Build(SimulEndgamePending pending, string? refusal, int? rank = null, System.Collections.Immutable.ImmutableArray<SimulEndgameRelic>? pool = null)
    {
        var picker = new SimulEndgamePicker();
        picker.Reset(pending);
        return SimulEndgamePanel.Step(pending, picker, refusal, rank, pool);
    }
}
