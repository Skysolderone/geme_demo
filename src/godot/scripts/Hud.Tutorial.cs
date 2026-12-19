using System;
using System.Collections.Generic;
using Godot;
using Siege.Presentation.Style;
using Siege.Presentation.Tutorial;

namespace Siege.Godot;

/// <summary>
/// 新手引导（12-18-simul-tutorial）的 2D HUD：
/// 顶部中央偏上的羊皮纸 × 深板岩木教学指引浮卡（进度、当前步骤、一句话规则、软拦截反馈、选关/重玩/退出），
/// 以及单关完成 / 三关毕业居中弹窗。全部控件挂在 scenes 树上，随 Hud 一并释放，零泄漏。
/// </summary>
public sealed partial class Hud
{
    private PanelContainer? _tutorialCard;
    private Label? _tutorialLessonBadge;
    private Label? _tutorialLessonTitle;
    private Label? _tutorialStepHeading;
    private Label? _tutorialInstruction;
    private Label? _tutorialRuleTip;
    private Label? _tutorialFeedback;
    private readonly List<Button> _tutorialJumpButtons = [];

    private Control? _tutorialModalRoot;
    private Label? _tutorialModalBadge;
    private Label? _tutorialModalTitle;
    private Label? _tutorialModalSummary;
    private Button? _tutorialModalPrimary;
    private Button? _tutorialModalSecondary;
    private Button? _tutorialModalTertiary;
    private bool _tutorialModalIsGraduated;

    /// <summary>新手引导当前是否处于激活态（用于隐藏无关的信物带与认输按钮）。</summary>
    public bool TutorialActive { get; private set; }

    /// <summary>教学完成 / 毕业弹窗此刻是否打开。</summary>
    public bool TutorialModalOpen => _tutorialModalRoot is { Visible: true };

    /// <summary>点击「重玩本关」。</summary>
    public event Action? TutorialRetryPressed;

    /// <summary>点击快速选关按钮（0 起）。</summary>
    public event Action<int>? TutorialLessonSelected;

    /// <summary>点击「进入下一关」。</summary>
    public event Action? TutorialNextPressed;

    /// <summary>点击「退出引导 / 返回主标题」。</summary>
    public event Action? TutorialExitToTitlePressed;

    /// <summary>毕业弹窗点击「开始实战新局」。</summary>
    public event Action? TutorialStartRealMatchPressed;

    /// <summary>教学浮卡屏幕矩形（截图自证用）。</summary>
    public Rect2 TutorialCardRect => _tutorialCard?.GetGlobalRect() ?? default;

    /// <summary>刷新教学浮卡与结算弹窗。</summary>
    public void RefreshTutorial(TutorialStepView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        TutorialActive = true;
        if (_tutorialCard is null)
        {
            BuildTutorialCard();
        }

        if (_tutorialModalRoot is null)
        {
            BuildTutorialModal();
        }

        bool showCard = view.Step is not (TutorialStepKind.WatchShow or TutorialStepKind.LessonComplete or TutorialStepKind.Graduated);
        _tutorialCard!.Visible = showCard;
        _tutorialLessonBadge!.Text = $"新手引导 · 第 {view.LessonNumber}/{view.LessonCount} 关";
        _tutorialLessonTitle!.Text = view.LessonTitle;
        _tutorialStepHeading!.Text = view.StepHeading;
        _tutorialInstruction!.Text = view.Instruction;
        _tutorialRuleTip!.Text = view.RuleTip;
        _tutorialFeedback!.Text = view.Feedback;
        _tutorialFeedback.Visible = !string.IsNullOrEmpty(view.Feedback);

        for (int i = 0; i < _tutorialJumpButtons.Count; i++)
        {
            bool current = i == view.LessonNumber - 1;
            Ui.Selected(_tutorialJumpButtons[i], current);
        }

        bool showModal = view.Step is TutorialStepKind.LessonComplete or TutorialStepKind.Graduated;
        _tutorialModalRoot!.Visible = showModal;
        if (showModal)
        {
            _tutorialModalIsGraduated = view.IsGraduated;
            _tutorialModalBadge!.Text = view.IsGraduated ? "★ 结业认证 ★" : $"第 {view.LessonNumber}/{view.LessonCount} 关达成";
            _tutorialModalTitle!.Text = view.CompleteTitle;
            _tutorialModalSummary!.Text = view.CompleteSummary;
            _tutorialModalPrimary!.Text = view.IsGraduated ? "开始实战新局" : "进入下一关";
            _tutorialModalSecondary!.Text = view.IsGraduated ? "重温教学" : "重玩本关";
            _tutorialModalTertiary!.Text = view.IsGraduated ? "返回主标题" : "退出引导";
            MoveChild(_tutorialModalRoot, GetChildCount() - 1);
            RaiseAuxModalsAboveTitle();
        }
    }

    /// <summary>隐藏教学浮卡与弹窗并恢复常规 HUD 状态。</summary>
    public void HideTutorial()
    {
        TutorialActive = false;
        if (_tutorialCard is not null && GodotObject.IsInstanceValid(_tutorialCard))
        {
            _tutorialCard.Visible = false;
        }

        if (_tutorialModalRoot is not null && GodotObject.IsInstanceValid(_tutorialModalRoot))
        {
            _tutorialModalRoot.Visible = false;
        }
    }

    private void BuildTutorialCard()
    {
        (PanelContainer card, VBoxContainer body) = Ui.Panel(PanelTier.Primary, UiTheme.Space3, UiTheme.Space2);
        card.Name = "TutorialGuideCard";
        card.MouseFilter = Control.MouseFilterEnum.Stop;
        card.ZIndex = 60;
        Ui.Anchor(card, 0.5f, 0f, -264f, 52f, 264f, 52f);
        card.GrowVertical = Control.GrowDirection.End;
        body.AddThemeConstantOverride("separation", UiTheme.Space1);

        (PanelContainer header, VBoxContainer headerBody) = Ui.Panel(PanelTier.Secondary, UiTheme.Space3, UiTheme.Space1);
        var headRow = new HBoxContainer();
        headRow.AddThemeConstantOverride("separation", UiTheme.Space2);

        _tutorialLessonBadge = Ui.Text(string.Empty, Ui.PanelTop, UiTheme.Caption);
        _tutorialLessonBadge.AddThemeFontOverride("font", Ui.ChineseBoldFont);
        headRow.AddChild(_tutorialLessonBadge);

        _tutorialLessonTitle = Ui.Text(string.Empty, Ui.SecondaryText, UiTheme.Small);
        _tutorialLessonTitle.AddThemeFontOverride("font", Ui.ChineseBoldFont);
        _tutorialLessonTitle.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        headRow.AddChild(_tutorialLessonTitle);

        _tutorialJumpButtons.Clear();
        for (int i = 0; i < TutorialCatalog.Count; i++)
        {
            int idx = i;
            Button pill = Ui.Toggle($"{i + 1}", false, 30);
            pill.CustomMinimumSize = new Vector2(30f, 24f);
            pill.TooltipText = $"切换至第 {i + 1} 关：{TutorialCatalog.At(i).Title}";
            pill.Pressed += () => TutorialLessonSelected?.Invoke(idx);
            _tutorialJumpButtons.Add(pill);
            headRow.AddChild(pill);
        }

        headerBody.AddChild(headRow);
        body.AddChild(header);

        _tutorialStepHeading = Ui.Text(string.Empty, Ui.InfoText, UiTheme.Body);
        _tutorialStepHeading.AddThemeFontOverride("font", Ui.ChineseBoldFont);
        body.AddChild(_tutorialStepHeading);

        _tutorialInstruction = Ui.Text(string.Empty, Ui.InfoText, UiTheme.Small, wrap: true);
        body.AddChild(_tutorialInstruction);

        _tutorialRuleTip = Ui.Text(string.Empty, Ui.MutedText, UiTheme.Caption, wrap: true);
        body.AddChild(_tutorialRuleTip);

        _tutorialFeedback = Ui.Text(string.Empty, Ui.DangerText, UiTheme.Small, wrap: true);
        _tutorialFeedback.AddThemeFontOverride("font", Ui.ChineseBoldFont);
        _tutorialFeedback.Visible = false;
        body.AddChild(_tutorialFeedback);

        var footer = new HBoxContainer();
        footer.AddThemeConstantOverride("separation", UiTheme.Space2);
        var spacer = new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        footer.AddChild(spacer);

        Button retry = Ui.Action("重玩本关", 90);
        retry.CustomMinimumSize = new Vector2(88f, 28f);
        retry.Pressed += () => TutorialRetryPressed?.Invoke();
        footer.AddChild(retry);

        Button exit = Ui.Action("退出引导", 90);
        exit.CustomMinimumSize = new Vector2(88f, 28f);
        exit.Pressed += () => TutorialExitToTitlePressed?.Invoke();
        footer.AddChild(exit);

        body.AddChild(footer);

        _root.AddChild(card);
        _tutorialCard = card;
    }

    private void BuildTutorialModal()
    {
        var root = new Control
        {
            Name = "TutorialCompleteModal",
            MouseFilter = Control.MouseFilterEnum.Stop,
            Theme = Ui.BuildTheme(),
            Visible = false,
            ZIndex = 95,
        };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);

        var dim = new ColorRect { Color = new Color(0.10f, 0.08f, 0.07f, 0.56f), MouseFilter = Control.MouseFilterEnum.Ignore };
        dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(dim);

        (PanelContainer panel, VBoxContainer body) = Ui.Panel(PanelTier.Primary, UiTheme.Space5, UiTheme.Space3);
        Ui.Anchor(panel, 0.5f, 0.5f, -252f, -150f, 252f, -150f);
        panel.GrowVertical = Control.GrowDirection.End;
        root.AddChild(panel);

        (PanelContainer plaque, VBoxContainer plaqueBody) = Ui.Panel(PanelTier.Secondary, UiTheme.Space3, UiTheme.Space1);
        _tutorialModalBadge = Ui.Text(string.Empty, Ui.PanelTop, UiTheme.Small);
        _tutorialModalBadge.AddThemeFontOverride("font", Ui.ChineseBoldFont);
        _tutorialModalBadge.HorizontalAlignment = HorizontalAlignment.Center;
        plaqueBody.AddChild(_tutorialModalBadge);
        body.AddChild(plaque);

        _tutorialModalTitle = Ui.Text(string.Empty, Ui.InfoText, UiTheme.Title + 2, wrap: true);
        _tutorialModalTitle.AddThemeFontOverride("font", Ui.ChineseBoldFont);
        _tutorialModalTitle.HorizontalAlignment = HorizontalAlignment.Center;
        body.AddChild(_tutorialModalTitle);

        _tutorialModalSummary = Ui.Text(string.Empty, Ui.InfoText, UiTheme.Body, wrap: true);
        _tutorialModalSummary.HorizontalAlignment = HorizontalAlignment.Center;
        body.AddChild(_tutorialModalSummary);

        body.AddChild(Ui.OrnateDivider(8f));

        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", UiTheme.Space2);

        _tutorialModalTertiary = Ui.Action("退出引导", 120);
        _tutorialModalTertiary.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _tutorialModalTertiary.Pressed += () => TutorialExitToTitlePressed?.Invoke();
        buttons.AddChild(_tutorialModalTertiary);

        _tutorialModalSecondary = Ui.Action("重玩本关", 120);
        _tutorialModalSecondary.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _tutorialModalSecondary.Pressed += () =>
        {
            if (_tutorialModalIsGraduated)
            {
                TutorialLessonSelected?.Invoke(0);
            }
            else
            {
                TutorialRetryPressed?.Invoke();
            }
        };
        buttons.AddChild(_tutorialModalSecondary);

        _tutorialModalPrimary = Ui.Action("进入下一关", 140);
        Ui.Primary(_tutorialModalPrimary);
        _tutorialModalPrimary.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _tutorialModalPrimary.Pressed += () =>
        {
            if (_tutorialModalIsGraduated)
            {
                TutorialStartRealMatchPressed?.Invoke();
            }
            else
            {
                TutorialNextPressed?.Invoke();
            }
        };
        buttons.AddChild(_tutorialModalPrimary);

        body.AddChild(buttons);

        AddChild(root);
        _tutorialModalRoot = root;
    }
}
