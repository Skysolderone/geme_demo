using System;
using Godot;
using Siege.Presentation.Hud;
using Siege.Presentation.Style;
using Siege.Presentation.Text;

namespace Siege.Godot;

/// <summary>
/// 新玩法终局清算的面板（simul-c C3-S2）：接在中央终局面板下方——本机待做的保留 / 带出 / 挑选（候选行可点选、计数、确认、Core 的拒绝原因、保留的"沿用安全槽"），
/// 或清算完成后的总结（每人一行、奖池一行、档案一行、收起）。内容全部来自 Presentation 的视图模型（<see cref="SimulEndgamePanel"/>），本类只摆放与转发点击。
/// </summary>
public sealed partial class Hud
{
    /// <summary>候选行超过这个数就放进滚动区。</summary>
    private const int SimulEndgameMaxRows = 7;

    private const float SimulEndgameRowPx = 34f;

    /// <summary>点一件候选（选上 / 取消）。</summary>
    public event Action<int>? SimulEndgameRowPressed;

    /// <summary>确认本机这一步。</summary>
    public event Action? SimulEndgameConfirmPressed;

    /// <summary>保留这一步"沿用安全槽"。</summary>
    public event Action? SimulEndgameKeepSafePressed;

    /// <summary>收起 / 再打开清算总结。</summary>
    public event Action? SimulEndgameSummaryToggled;

    /// <summary>认输后「快进到终局」（N2）。</summary>
    public event Action? SimulFastForwardPressed;

    /// <summary>截图预览（<c>--simul-endgame-preview=</c>）：中央只画这一份清算段（本机这一步或总结），不画终局段。<c>null</c> 即不预览。</summary>
    public (SimulEndgameStepView? Step, SimulEndgameSummaryView? Summary)? SimulEndgamePreview { get; set; }

    /// <summary>本次刷新画出了清算面板的本机这一步（自检与取景自证用）。</summary>
    public bool SimulEndgameStepShown { get; private set; }

    /// <summary>本次刷新画出了清算总结。</summary>
    public bool SimulEndgameSummaryShown { get; private set; }

    /// <summary>中央面板在屏幕上的矩形（取景自证）。</summary>
    public Rect2 CenterRect => _centerPanel.GetGlobalRect();

    /// <summary>中央面板此刻是否显示。</summary>
    public bool CenterOpen => _centerPanel.Visible;

    /// <summary>清算段的高度（像素，估算，用来定中央面板的大小）。</summary>
    private static float SimulEndgameHeight(SimulEndgameStepView? step, SimulEndgameSummaryView? summary)
    {
        if (step is not null)
        {
            int rows = Math.Min(step.Rows.Length, SimulEndgameMaxRows);
            return 150f + (SimulEndgameRowPx * rows) + (step.RefusalText is null ? 0f : 26f) + (step.PoolText is null ? 0f : 26f);
        }

        return summary is null ? 0f : 110f + 52f + (30f * (summary.Rows.Length + 2));   // 52：结果框按钮行（home-settings 裁决 12）
    }

    /// <summary>本机这一步：标题 → 说明 / 奖池 → 候选行 → 计数与拒绝原因 → 确认（+ 沿用安全槽）。</summary>
    private void BuildSimulEndgameStep(SimulEndgameStepView step)
    {
        SimulEndgameStepShown = true;
        _centerBody.AddChild(Ui.OrnateDivider(8f));
        Label stepTitle = Ui.Text(step.TitleText, Ui.PanelBorder, UiTheme.BodyFontPx + 1, wrap: true);
        stepTitle.AddThemeFontOverride("font", Ui.ChineseBoldFont);
        _centerBody.AddChild(stepTitle);
        _centerBody.AddChild(Ui.Text(step.HintText, Ui.MutedText, UiTheme.Small, wrap: true));
        if (step.PoolText is { } pool)
        {
            _centerBody.AddChild(Ui.Text(pool, Ui.InfoText, UiTheme.Small, wrap: true));
        }

        var rows = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        rows.AddThemeConstantOverride("separation", UiTheme.Space1);
        foreach (SimulEndgameRowView row in step.Rows)
        {
            var line = new HBoxContainer();
            line.AddThemeConstantOverride("separation", UiTheme.Space2);
            Button item = Ui.Toggle(row.NameText, row.Selected);
            item.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            int id = row.Id;
            item.Pressed += () => SimulEndgameRowPressed?.Invoke(id);
            line.AddChild(item);
            Label place = Ui.Text(row.PlaceText, Ui.MutedText, UiTheme.Small);
            place.CustomMinimumSize = new Vector2(96f, 0f);
            place.VerticalAlignment = VerticalAlignment.Center;
            line.AddChild(place);
            rows.AddChild(line);
        }

        if (step.Rows.Length > SimulEndgameMaxRows)
        {
            var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(0f, SimulEndgameRowPx * SimulEndgameMaxRows), SizeFlagsVertical = Control.SizeFlags.ExpandFill };
            scroll.AddChild(rows);
            _centerBody.AddChild(scroll);
        }
        else
        {
            _centerBody.AddChild(rows);
        }

        _centerBody.AddChild(Ui.Text(step.CountText, step.CanConfirm ? Ui.InfoText : Ui.DangerText, UiTheme.Small));
        if (step.RefusalText is { } refusal)
        {
            _centerBody.AddChild(Ui.Text(refusal, Ui.DangerText, UiTheme.Small, wrap: true));
        }

        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", UiTheme.Space2);
        Button confirm = Ui.Action(step.ConfirmText, 132);
        Ui.Primary(confirm);
        confirm.Disabled = !step.CanConfirm;
        confirm.Pressed += () => SimulEndgameConfirmPressed?.Invoke();
        buttons.AddChild(confirm);
        if (step.ShowKeepSafe)
        {
            Button keep = Ui.Action(SimulTexts.EndgameKeepSafe, 120);
            keep.Pressed += () => SimulEndgameKeepSafePressed?.Invoke();
            buttons.AddChild(keep);
        }

        _centerBody.AddChild(buttons);
    }

    /// <summary>清算总结：标题 → 每人一行 → 奖池一行 → 档案一行 → 收起。</summary>
    private void BuildSimulEndgameSummary(SimulEndgameSummaryView summary, bool dismissible)
    {
        SimulEndgameSummaryShown = true;
        _centerBody.AddChild(Ui.OrnateDivider(8f));
        Label sumTitle = Ui.Text(summary.TitleText, Ui.PanelBorder, UiTheme.BodyFontPx + 1);
        sumTitle.AddThemeFontOverride("font", Ui.ChineseBoldFont);
        _centerBody.AddChild(sumTitle);
        for (int i = 0; i < summary.Rows.Length; i++)
        {
            _centerBody.AddChild(Ui.Text(summary.Rows[i], i == 0 ? Ui.PanelBorder : Ui.InfoText, UiTheme.Small, wrap: true));
        }

        _centerBody.AddChild(Ui.Text(summary.PoolLine, Ui.InfoText, UiTheme.Small, wrap: true));
        _centerBody.AddChild(Ui.Text(summary.ProfileLine, Ui.Accent, UiTheme.Small, wrap: true));
        if (dismissible)
        {
            Button close = Ui.Action(SimulTexts.EndgameDismiss);
            close.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            close.Pressed += () => SimulEndgameSummaryToggled?.Invoke();
            _centerBody.AddChild(close);
        }

        AddResultButtons(_centerBody);   // home-settings 裁决 12：清算总结之后「回到首页」「再来一局」
    }

    /// <summary>截图预览：只画清算段，顶上一行说明。</summary>
    private void BuildSimulEndgamePreview(SimulEndgameStepView? step, SimulEndgameSummaryView? summary)
    {
        CenterBox(0.5f, SimulEndgameWidthPx, 60f + SimulEndgameHeight(step, summary));
        _centerBody.AddChild(Ui.Heading(SimulTexts.ResultTitle));
        _centerBody.AddChild(Ui.Text(SimulTexts.EndgamePreviewHeader, Ui.MutedText, UiTheme.Small, wrap: true));
        if (step is not null)
        {
            BuildSimulEndgameStep(step);
        }
        else if (summary is not null)
        {
            BuildSimulEndgameSummary(summary, dismissible: false);
        }
    }

    /// <summary>终局面板加清算段时的宽度（比只有终局段时的 620 宽一些，放得下"名字 + 位置"两列与总结长句）。</summary>
    private const float SimulEndgameWidthPx = 680f;
}
