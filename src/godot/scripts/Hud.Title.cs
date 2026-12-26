using System;
using Godot;
using Siege.Presentation.Style;

namespace Siege.Godot;

/// <summary>
/// 独立全屏主标题落地页：左侧为羊皮纸 × 深板岩木品牌标题匾、主菜单导航卡片与档案摘要条；
/// 右侧大面积留给实时漫游的手绘卡通 3D 大陆地形背景（左侧渐变暖暗角衬托文字对比）。
/// </summary>
public sealed partial class Hud
{
    private Control? _titleRoot;
    private PanelContainer? _titlePanel;
    private Label _titleVersionBadge = null!;
    private Label _titleProfileLabel = null!;
    private Label _titleChoiceLabel = null!;
    private Label _titleCornerVersion = null!;
    private bool? _titleTutorialPrompt;

    /// <summary>主标题点击「开始新局」，进入选图面板。</summary>
    public event Action? TitleNewGamePressed;

    /// <summary>主标题点击「新手引导」，进入 3 关互动教学。</summary>
    public event Action? TitleTutorialPressed;

    /// <summary>主标题点击「玩法说明与图鉴」。</summary>
    public event Action? TitleCodexPressed;

    /// <summary>主标题点击「游戏设置」。</summary>
    public event Action? TitleSettingsPressed;

    /// <summary>主标题点击「退出游戏」。</summary>
    public event Action? TitleQuitPressed;

    /// <summary>主标题页此刻是否显示。</summary>
    public bool TitleOpen => _titleRoot is { Visible: true };

    /// <summary>主标题左侧主菜单区域在屏幕上的矩形。</summary>
    public Rect2 TitleRect => _titlePanel?.GetGlobalRect() ?? default;

    /// <summary>打开并刷新独立主标题落地页（隐藏对局面板与选图面板）。</summary>
    public void ShowTitle(string version, string profileStrip, string lastChoiceSummary, bool tutorialPrompt = false)
    {
        if (_titleRoot is not null && _titleTutorialPrompt != tutorialPrompt)
        {
            RemoveChild(_titleRoot);
            _titleRoot.QueueFree();
            _titleRoot = null;
        }

        if (_titleRoot is null)
        {
            BuildTitle(tutorialPrompt);
        }

        _root.Visible = false;
        if (_selectRoot is not null)
        {
            _selectRoot.Visible = false;
        }

        MoveChild(_titleRoot!, GetChildCount() - 1);
        RaiseAuxModalsAboveTitle();
        _titleRoot!.Visible = true;
        _titleVersionBadge.Text = $"v{version}";
        _titleProfileLabel.Text = profileStrip;
        _titleChoiceLabel.Text = $"上次偏好：{lastChoiceSummary}";
        _titleCornerVersion.Text = $"围杀 Siege · v{version} · 手绘绘本卡通版";
    }

    /// <summary>关闭主标题落地页（只隐藏，节点留着下次再用）。</summary>
    public void HideTitle()
    {
        if (_titleRoot is not null)
        {
            _titleRoot.Visible = false;
        }
    }

    private void RaiseAuxModalsAboveTitle()
    {
        if (_codexRoot is { Visible: true })
        {
            MoveChild(_codexRoot, GetChildCount() - 1);
        }

        if (_settingsRoot is { Visible: true })
        {
            MoveChild(_settingsRoot, GetChildCount() - 1);
        }
    }

    private void BuildTitle(bool tutorialPrompt)
    {
        _titleTutorialPrompt = tutorialPrompt;
        _titleRoot = new Control
        {
            Name = "TitleScreen",
            MouseFilter = Control.MouseFilterEnum.Stop,
            Theme = Ui.BuildTheme(),
            Visible = false,
        };
        _titleRoot.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_titleRoot);

        // 左侧暖深咖大气渐变蒙版，右侧完全透明以展示明快 3D 卡通大陆。
        var gradient = new Gradient();
        gradient.SetColor(0, new Color(0.10f, 0.08f, 0.07f, 0.80f));
        gradient.SetColor(1, new Color(0.10f, 0.08f, 0.07f, 0.0f));
        gradient.AddPoint(0.38f, new Color(0.10f, 0.08f, 0.07f, 0.38f));
        var backdropTex = new GradientTexture2D
        {
            Gradient = gradient,
            Width = 512,
            Height = 16,
            FillFrom = new Vector2(0f, 0.5f),
            FillTo = new Vector2(1f, 0.5f),
        };
        var scrim = new TextureRect
        {
            Texture = backdropTex,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        scrim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _titleRoot.AddChild(scrim);

        // 左侧垂直居中的指挥列。
        var column = new VBoxContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Alignment = BoxContainer.AlignmentMode.Center,
        };
        column.AddThemeConstantOverride("separation", UiTheme.Space3);
        Ui.Anchor(column, 0f, 0.5f, 52f, -340f, 452f, 340f);
        _titleRoot.AddChild(column);

        // 1. 品牌标题匾额（深板岩木 × 亮黄铜徽记）。
        (PanelContainer plaque, VBoxContainer plaqueBody) = Ui.Panel(PanelTier.Secondary, UiTheme.Space5, UiTheme.Space2);
        _titlePanel = plaque;
        column.AddChild(plaque);

        var crestRow = new HBoxContainer();
        crestRow.AddThemeConstantOverride("separation", UiTheme.Space3);
        var crest = new EmblemIcon { CustomMinimumSize = new Vector2(54f, 54f), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        crest.Set(BannerEmblem.Sun, Ui.PanelTop);
        crestRow.AddChild(crest);

        var titleTextBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        titleTextBox.AddThemeConstantOverride("separation", 1);
        var nameLine = new HBoxContainer();
        nameLine.AddThemeConstantOverride("separation", 10);
        Label mainTitle = Ui.Text("围 杀", Ui.PanelTop, 36);
        mainTitle.AddThemeFontOverride("font", Ui.ChineseBoldFont);
        nameLine.AddChild(mainTitle);
        Label engSub = Ui.Text("SIEGE", Ui.SecondaryMutedText, UiTheme.Title);
        engSub.SizeFlagsVertical = Control.SizeFlags.ShrinkEnd;
        nameLine.AddChild(engSub);
        titleTextBox.AddChild(nameLine);
        titleTextBox.AddChild(Ui.Text("手绘卡通 · 领地博弈策略战", Ui.SecondaryText, UiTheme.Small));
        crestRow.AddChild(titleTextBox);

        _titleVersionBadge = Ui.Text(string.Empty, Ui.PanelTop, UiTheme.Caption);
        _titleVersionBadge.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
        crestRow.AddChild(_titleVersionBadge);
        plaqueBody.AddChild(crestRow);

        // 2. 主菜单操作卡片（暖羊皮纸框）。
        (PanelContainer menuCard, VBoxContainer menuBody) = Ui.Panel(PanelTier.Primary, UiTheme.Space5, UiTheme.Space2);
        column.AddChild(menuCard);

        Button startBtn = TitleEntry(
            menuBody,
            "开始新局",
            "自由选图插旗 · 全员同时部署",
            primary: !tutorialPrompt,
            heightPx: 62f);
        startBtn.Pressed += () => TitleNewGamePressed?.Invoke();

        Button tutorialBtn = TitleEntry(
            menuBody,
            "新手引导",
            tutorialPrompt ? "第一次玩？先完成 3 关教学" : "3 关互动教学 · 征召 / 冲突 / 围杀",
            primary: tutorialPrompt,
            heightPx: tutorialPrompt ? 62f : 54f);
        tutorialBtn.Pressed += () => TitleTutorialPressed?.Invoke();

        Button codexBtn = TitleEntry(
            menuBody,
            "玩法说明与图鉴",
            "核心规则 · 十种单位 · 五种信物 · 地形修正",
            primary: false,
            heightPx: 56f);
        codexBtn.Pressed += () => TitleCodexPressed?.Invoke();

        Button settingsBtn = TitleEntry(
            menuBody,
            "游戏设置",
            "画面显示 · 音效音量 · 镜头操控 · 档案",
            primary: false,
            heightPx: 56f);
        settingsBtn.Pressed += () => TitleSettingsPressed?.Invoke();

        menuBody.AddChild(Ui.OrnateDivider(6f));
        Button quitBtn = Ui.Action("退出游戏");
        Ui.Danger(quitBtn);
        quitBtn.CustomMinimumSize = new Vector2(0f, 40f);
        quitBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        quitBtn.Pressed += () => TitleQuitPressed?.Invoke();
        menuBody.AddChild(quitBtn);

        // 3. 底部档案与上次偏好条。
        (PanelContainer statusBar, VBoxContainer statusBody) = Ui.Panel(PanelTier.Secondary, UiTheme.Space3, UiTheme.Space1);
        column.AddChild(statusBar);
        _titleProfileLabel = Ui.Text(string.Empty, Ui.SecondaryText, UiTheme.Small, wrap: true);
        statusBody.AddChild(_titleProfileLabel);
        _titleChoiceLabel = Ui.Text(string.Empty, Ui.SecondaryMutedText, UiTheme.Caption, wrap: true);
        statusBody.AddChild(_titleChoiceLabel);

        // 右下角版本信息缎带。
        (PanelContainer cornerPanel, VBoxContainer cornerBody) = Ui.Panel(PanelTier.Secondary, UiTheme.Space3, UiTheme.Space0);
        cornerPanel.MouseFilter = Control.MouseFilterEnum.Ignore;
        cornerPanel.AnchorLeft = 1f;
        cornerPanel.AnchorRight = 1f;
        cornerPanel.AnchorTop = 1f;
        cornerPanel.AnchorBottom = 1f;
        cornerPanel.OffsetLeft = -336f;
        cornerPanel.OffsetRight = -20f;
        cornerPanel.OffsetTop = -48f;
        cornerPanel.OffsetBottom = -16f;
        _titleRoot.AddChild(cornerPanel);
        _titleCornerVersion = Ui.Text(string.Empty, Ui.SecondaryMutedText, UiTheme.Caption);
        _titleCornerVersion.HorizontalAlignment = HorizontalAlignment.Center;
        cornerBody.AddChild(_titleCornerVersion);
    }

    private static Button TitleEntry(VBoxContainer parent, string heading, string caption, bool primary, float heightPx)
    {
        Button button = Ui.Action(string.Empty);
        if (primary)
        {
            Ui.Primary(button);
        }

        button.CustomMinimumSize = new Vector2(0f, heightPx);
        button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;

        var lines = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        lines.AddThemeConstantOverride("separation", 1);
        ButtonKind kind = primary ? ButtonKind.Primary : ButtonKind.Default;
        Label main = Ui.Text(heading, Ui.ButtonTextColor(kind, selected: false), UiTheme.Title);
        main.AddThemeFontOverride("font", Ui.ChineseBoldFont);
        Label sub = Ui.Text(caption, Ui.ButtonTextColor(kind, selected: false) with { A = 0.84f }, UiTheme.Caption);
        lines.AddChild(main);
        lines.AddChild(sub);
        Ui.FillButton(button, lines);
        parent.AddChild(button);
        return button;
    }
}
