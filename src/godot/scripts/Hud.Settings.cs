using System;
using System.Collections.Generic;
using Godot;
using Siege.Presentation.Settings;
using Siege.Presentation.Style;

namespace Siege.Godot;

/// <summary>
/// 设置页（home-settings 裁决 7 / 8 + 5 标签升级版）：居中覆盖面板，盖在主标题 / 新局面板 / 对局面板之上；
/// 五个标签页：画面（显示模式、窗口分辨率、VSync）、声音（音效开关、音量、试听）、镜头操控（速度、边缘推屏、按键一览）、
/// 档案（带入带出开关、位置与打开目录、上次偏好）、关于（版本、命令行用法），以及恢复默认与关闭。
/// </summary>
/// <remarks>
/// 本类<b>不持有设置、不判断命令行优先</b>：每次刷新只按 <see cref="SettingsView"/> 摆放，操作只经事件转发给主场景（<c>GameRoot.Settings</c>）。
/// 控件第一次打开时才搭（自检在新局界面逐帧比对游离节点数），之后只改属性与显隐；音量滑条按值无信号回写，拖动中不会被刷新打断。
/// </remarks>
public sealed partial class Hud
{
    private static readonly string[] SettingsTabTitles = ["画面", "声音", "镜头操控", "档案", "关于"];

    private Control? _settingsRoot;
    private PanelContainer? _settingsPanel;
    private readonly List<Button> _settingsTabButtons = [];
    private readonly List<VBoxContainer> _settingsTabPages = [];
    private int _settingsTab;

    // 画面
    private Button _windowed = null!;
    private Button _fullscreen = null!;
    private readonly List<(int Width, int Height, Button Button)> _windowSizeButtons = [];
    private Label _windowSizeNote = null!;
    private Button _vsyncOn = null!;
    private Button _vsyncOff = null!;

    // 声音
    private Button _soundOn = null!;
    private Button _soundOff = null!;
    private Label _soundNote = null!;
    private HSlider _volumeSlider = null!;
    private Label _volumeText = null!;
    private Button _soundTestButton = null!;

    // 镜头与按键
    private readonly List<(int Percent, Button Button)> _cameraSpeedButtons = [];
    private Button _edgePanOn = null!;
    private Button _edgePanOff = null!;
    private GridContainer _aboutKeysGrid = null!;

    // 档案
    private Button _carryOn = null!;
    private Button _carryOff = null!;
    private Label _carryNote = null!;
    private Label _profileLocation = null!;
    private Button _openProfileDirButton = null!;
    private Label _lastChoiceText = null!;

    // 关于与底栏
    private Label _versionText = null!;
    private VBoxContainer _aboutCommands = null!;
    private Label _storageNote = null!;

    /// <summary>点音效"开" / "关"。</summary>
    public event Action<bool>? SettingsSoundPicked;

    /// <summary>拖动 / 点击音量滑条（0–100）。</summary>
    public event Action<int>? SettingsVolumeChanged;

    /// <summary>点"试听提示音"。</summary>
    public event Action? SettingsSoundTestPressed;

    /// <summary>点"窗口"（false）/ "全屏"（true）。</summary>
    public event Action<bool>? SettingsFullscreenPicked;

    /// <summary>点选窗口分辨率预设（宽, 高）。</summary>
    public event Action<int, int>? SettingsWindowSizePicked;

    /// <summary>点垂直同步"开启" / "关闭"。</summary>
    public event Action<bool>? SettingsVsyncPicked;

    /// <summary>点选镜头速度档位（百分比）。</summary>
    public event Action<int>? SettingsCameraSpeedPicked;

    /// <summary>点边缘推屏"开启" / "关闭"。</summary>
    public event Action<bool>? SettingsEdgePanPicked;

    /// <summary>点带入带出"开" / "关"。</summary>
    public event Action<bool>? SettingsCarryPicked;

    /// <summary>点"打开目录"。</summary>
    public event Action? SettingsOpenProfileDirPressed;

    /// <summary>点"恢复默认"。</summary>
    public event Action? SettingsResetPressed;

    /// <summary>点"关闭"。</summary>
    public event Action? SettingsClosePressed;

    /// <summary>设置页此刻是否显示（自检探针）。</summary>
    public bool SettingsOpen => _settingsRoot is { Visible: true };

    /// <summary>设置页面板在屏幕上的矩形（截图取景自证）。</summary>
    public Rect2 SettingsRect => _settingsPanel?.GetGlobalRect() ?? default;

    /// <summary>打开 / 刷新设置页（盖在最上层）。</summary>
    public void ShowSettings(SettingsView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (_settingsRoot is null)
        {
            BuildSettings();
        }

        MoveChild(_settingsRoot!, GetChildCount() - 1);   // 新局面板可能在设置页之后重搭：每次打开都移到最上层
        _settingsRoot!.Visible = true;
        SelectSettingsTab(_settingsTab);

        // 画面
        Ui.Selected(_windowed, !view.Fullscreen);
        Ui.Selected(_fullscreen, view.Fullscreen);
        foreach ((int w, int h, Button btn) in _windowSizeButtons)
        {
            bool active = !view.Fullscreen && view.WindowWidth == w && view.WindowHeight == h;
            Ui.Selected(btn, active);
            btn.Disabled = view.Fullscreen;
        }

        _windowSizeNote.Text = view.Fullscreen
            ? "当前为全屏模式，切回窗口模式后可应用预设分辨率。"
            : (view.WindowWidth > 0 ? $"当前窗口尺寸：{view.WindowWidth}×{view.WindowHeight}" : "当前使用默认启动窗口尺寸（点击可切换并居中窗口）");
        Ui.Selected(_vsyncOn, view.Vsync);
        Ui.Selected(_vsyncOff, !view.Vsync);

        // 声音
        Ui.Selected(_soundOn, view.SoundOn);
        Ui.Selected(_soundOff, !view.SoundOn);
        _soundOn.Disabled = view.SoundLocked;
        _soundOff.Disabled = view.SoundLocked;
        _soundNote.Text = view.SoundNote;
        _soundNote.Visible = view.SoundNote.Length > 0;
        _volumeSlider.SetValueNoSignal(view.VolumePercent);
        _volumeSlider.Editable = !view.SoundLocked;
        _volumeText.Text = $"{view.VolumePercent}%";
        _soundTestButton.Disabled = view.SoundLocked || !view.SoundOn || view.VolumePercent <= 0;

        // 镜头操控
        foreach ((int percent, Button btn) in _cameraSpeedButtons)
        {
            Ui.Selected(btn, view.CameraSpeedPercent == percent);
        }

        Ui.Selected(_edgePanOn, view.EdgePan);
        Ui.Selected(_edgePanOff, !view.EdgePan);

        // 档案
        Ui.Selected(_carryOn, view.CarryOn);
        Ui.Selected(_carryOff, !view.CarryOn);
        _carryOn.Disabled = view.CarryLocked;
        _carryOff.Disabled = view.CarryLocked;
        _carryNote.Text = view.CarryNote;
        _profileLocation.Text = "档案位置：" + view.ProfileLocation;
        _openProfileDirButton.Disabled = string.IsNullOrEmpty(view.ProfileDirectory);
        _lastChoiceText.Text = "上次开局记录：" + view.LastChoiceSummary;

        // 关于
        _storageNote.Text = view.StorageNote;
        _versionText.Text = view.Version;
        if (_aboutKeysGrid.GetChildCount() == 0)
        {
            var rows = view.KeyRows.IsDefaultOrEmpty ? KeyHelp.Rows : view.KeyRows;
            foreach (KeyHelpRow row in rows)
            {
                AddKeyHelpCard(_aboutKeysGrid, row);
            }
        }

        if (_aboutCommands.GetChildCount() == 0)
        {
            foreach (string line in view.CommandLines)
            {
                _aboutCommands.AddChild(Ui.Text(line, Ui.InfoText, UiTheme.BodyFontPx - 2, wrap: true));
            }
        }
    }

    /// <summary>关闭设置页（只隐藏，节点留着下次再用）。</summary>
    public void HideSettings()
    {
        if (_settingsRoot is not null)
        {
            _settingsRoot.Visible = false;
        }
    }

    private void SelectSettingsTab(int index)
    {
        _settingsTab = Math.Clamp(index, 0, SettingsTabTitles.Length - 1);
        for (int i = 0; i < _settingsTabButtons.Count; i++)
        {
            Ui.Selected(_settingsTabButtons[i], i == _settingsTab);
        }

        for (int i = 0; i < _settingsTabPages.Count; i++)
        {
            _settingsTabPages[i].Visible = i == _settingsTab;
        }
    }

    private void BuildSettings()
    {
        // 整屏一层：暖暗褐半透明压暗并接住鼠标（设置页开着时点不到下面的首页 / 对局面板），面板居中。
        _settingsRoot = new Control { Name = "Settings", MouseFilter = Control.MouseFilterEnum.Stop, Theme = Ui.BuildTheme(), Visible = false };
        _settingsRoot.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_settingsRoot);
        var dim = new ColorRect { Color = new Color(0.10f, 0.08f, 0.07f, 0.58f), MouseFilter = Control.MouseFilterEnum.Ignore };
        dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _settingsRoot.AddChild(dim);

        (PanelContainer panel, VBoxContainer body) = Ui.Panel(PanelTier.Primary, UiTheme.Space5, UiTheme.Space2);
        panel.AnchorLeft = 0.5f;
        panel.AnchorRight = 0.5f;
        panel.AnchorTop = 0f;
        panel.AnchorBottom = 1f;
        panel.OffsetLeft = -380f;
        panel.OffsetRight = 380f;
        panel.OffsetTop = 32f;
        panel.OffsetBottom = -32f;
        _settingsRoot.AddChild(panel);
        _settingsPanel = panel;

        // 顶栏（深板岩木）：标题 + 副标题 + 恢复默认。
        (PanelContainer titleBar, VBoxContainer titleBody) = Ui.Panel(PanelTier.Secondary, UiTheme.Space3, UiTheme.Space1);
        var titleRow = new HBoxContainer();
        titleRow.AddThemeConstantOverride("separation", UiTheme.Space2);
        var titleLeft = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        titleLeft.AddThemeConstantOverride("separation", 1);
        Label setTitle = Ui.Text("游戏设置", Ui.PanelTop, UiTheme.Title);
        setTitle.AddThemeFontOverride("font", Ui.ChineseBoldFont);
        titleLeft.AddChild(setTitle);
        titleLeft.AddChild(Ui.Text("所有偏好即时生效，自动保存在本地配置文件中", Ui.SecondaryMutedText, UiTheme.Caption));
        titleRow.AddChild(titleLeft);
        Button resetBtn = Ui.Action("恢复默认", 96);
        resetBtn.TooltipText = "重置画面、声音、操控与带入带出开关为出厂默认";
        resetBtn.Pressed += () => SettingsResetPressed?.Invoke();
        titleRow.AddChild(resetBtn);
        titleBody.AddChild(titleRow);
        body.AddChild(titleBar);

        // 五标签导航栏。
        var tabBar = new HBoxContainer();
        tabBar.AddThemeConstantOverride("separation", 6);
        for (int i = 0; i < SettingsTabTitles.Length; i++)
        {
            int tabIndex = i;
            Button tab = Ui.Action(SettingsTabTitles[i]);
            tab.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            tab.Pressed += () => SelectSettingsTab(tabIndex);
            _settingsTabButtons.Add(tab);
            tabBar.AddChild(tab);
        }

        body.AddChild(tabBar);
        body.AddChild(Ui.OrnateDivider(6f));

        // 滚动内容区。
        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        body.AddChild(scroll);
        var contentHost = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        contentHost.AddThemeConstantOverride("separation", UiTheme.Space2);
        scroll.AddChild(contentHost);

        BuildDisplayTab(contentHost);
        BuildAudioTab(contentHost);
        BuildCameraTab(contentHost);
        BuildProfileTab(contentHost);
        BuildAboutTab(contentHost);

        // 底部固定：保存位置 + 关闭。
        body.AddChild(Ui.OrnateDivider(6f));
        var footer = new HBoxContainer();
        footer.AddThemeConstantOverride("separation", UiTheme.Space2);
        _storageNote = Ui.Text(string.Empty, Ui.MutedText, UiTheme.BodyFontPx - 3, wrap: true);
        _storageNote.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _storageNote.VerticalAlignment = VerticalAlignment.Center;
        footer.AddChild(_storageNote);
        Button close = Ui.Action("关闭", 128);
        Ui.Primary(close);
        close.Pressed += () => SettingsClosePressed?.Invoke();
        footer.AddChild(close);
        body.AddChild(footer);
    }

    private void BuildDisplayTab(VBoxContainer host)
    {
        VBoxContainer page = NewTabPage(host);
        (PanelContainer card, VBoxContainer cardBody) = SectionCard(page, "显示与分辨率", "切换全屏 / 窗口模式，或调整窗口大小");
        (_windowed, _fullscreen) = PairRow(cardBody, "显示模式", "窗口", "全屏", windowed => SettingsFullscreenPicked?.Invoke(!windowed));

        var sizeRow = new HBoxContainer();
        sizeRow.AddThemeConstantOverride("separation", 8);
        Label sizeCaption = Ui.Text("窗口分辨率", Ui.InfoText);
        sizeCaption.CustomMinimumSize = new Vector2(104f, 0f);
        sizeCaption.VerticalAlignment = VerticalAlignment.Center;
        sizeRow.AddChild(sizeCaption);
        foreach ((int w, int h, string label) in GameSettings.WindowPresets)
        {
            Button preset = Ui.Action(label, 112);
            preset.Pressed += () => SettingsWindowSizePicked?.Invoke(w, h);
            _windowSizeButtons.Add((w, h, preset));
            sizeRow.AddChild(preset);
        }

        cardBody.AddChild(sizeRow);
        _windowSizeNote = Ui.Text(string.Empty, Ui.MutedText, UiTheme.Caption, wrap: true);
        cardBody.AddChild(_windowSizeNote);

        (_, VBoxContainer perfBody) = SectionCard(page, "画面流畅度", "推荐保持开启垂直同步，避免镜头平移产生撕裂");
        (_vsyncOn, _vsyncOff) = PairRow(perfBody, "垂直同步", "开启", "关闭", on => SettingsVsyncPicked?.Invoke(on));

        (_, VBoxContainer styleBody) = SectionCard(page, "绘本美术风格", "全场景统一暖色手绘羊皮纸界面、3D 卡通角色与水彩海图预览");
        styleBody.AddChild(Ui.Text("当前采用卡通描边着色与连续水彩地图生成，无需额外切换像素开关。", Ui.MutedText, UiTheme.BodyFontPx - 2, wrap: true));
        _ = card;
    }

    private void BuildAudioTab(VBoxContainer host)
    {
        VBoxContainer page = NewTabPage(host);
        (_, VBoxContainer soundBody) = SectionCard(page, "音效与音量", "调节回合结算、盲盒翻牌与点击提示音的实时输出");
        (_soundOn, _soundOff) = PairRow(soundBody, "音效总开关", "开", "关", on => SettingsSoundPicked?.Invoke(on));
        _soundNote = Ui.Text(string.Empty, Ui.MutedText, UiTheme.BodyFontPx - 2, wrap: true);
        soundBody.AddChild(_soundNote);

        var volumeRow = new HBoxContainer();
        volumeRow.AddThemeConstantOverride("separation", 8);
        Label volumeCaption = Ui.Text("主音量", Ui.InfoText);
        volumeCaption.CustomMinimumSize = new Vector2(104f, 0f);
        volumeCaption.VerticalAlignment = VerticalAlignment.Center;
        volumeRow.AddChild(volumeCaption);
        _volumeSlider = new HSlider
        {
            MinValue = 0,
            MaxValue = GameSettings.MaxVolume,
            Step = 1,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            CustomMinimumSize = new Vector2(0f, 24f),
        };
        _volumeSlider.ValueChanged += value => SettingsVolumeChanged?.Invoke((int)System.Math.Round(value));
        volumeRow.AddChild(_volumeSlider);
        _volumeText = Ui.Text(string.Empty, Ui.InfoText);
        _volumeText.CustomMinimumSize = new Vector2(52f, 0f);
        _volumeText.VerticalAlignment = VerticalAlignment.Center;
        volumeRow.AddChild(_volumeText);
        _soundTestButton = Ui.Action("试听", 76);
        _soundTestButton.Pressed += () => SettingsSoundTestPressed?.Invoke();
        volumeRow.AddChild(_soundTestButton);
        soundBody.AddChild(volumeRow);
    }

    private void BuildCameraTab(VBoxContainer host)
    {
        VBoxContainer page = NewTabPage(host);
        (_, VBoxContainer camBody) = SectionCard(page, "镜头移动与边缘推屏", "作用于键盘平移与鼠标贴近视口边缘时的推屏速度");

        var speedRow = new HBoxContainer();
        speedRow.AddThemeConstantOverride("separation", 8);
        Label speedCaption = Ui.Text("平移速度", Ui.InfoText);
        speedCaption.CustomMinimumSize = new Vector2(104f, 0f);
        speedCaption.VerticalAlignment = VerticalAlignment.Center;
        speedRow.AddChild(speedCaption);
        foreach ((int percent, string label) in GameSettings.CameraSpeedPresets)
        {
            Button btn = Ui.Action($"{label} ({percent}%)", 118);
            btn.Pressed += () => SettingsCameraSpeedPicked?.Invoke(percent);
            _cameraSpeedButtons.Add((percent, btn));
            speedRow.AddChild(btn);
        }

        camBody.AddChild(speedRow);
        (_edgePanOn, _edgePanOff) = PairRow(camBody, "边缘推屏", "开启", "关闭", on => SettingsEdgePanPicked?.Invoke(on));

        (_, VBoxContainer keysBody) = SectionCard(page, "按键一览", "对局中可用的全部键鼠快捷操作");
        _aboutKeysGrid = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _aboutKeysGrid.AddThemeConstantOverride("h_separation", 8);
        _aboutKeysGrid.AddThemeConstantOverride("v_separation", 6);
        keysBody.AddChild(_aboutKeysGrid);
    }

    private void BuildProfileTab(VBoxContainer host)
    {
        VBoxContainer page = NewTabPage(host);
        (_, VBoxContainer profileBody) = SectionCard(page, "带入带出与个人档案", "控制开局前的信物携带流程并查看本机存档目录");
        (_carryOn, _carryOff) = PairRow(profileBody, "带入带出", "开", "关", on => SettingsCarryPicked?.Invoke(on));
        _carryNote = Ui.Text(string.Empty, Ui.MutedText, UiTheme.BodyFontPx - 2, wrap: true);
        profileBody.AddChild(_carryNote);

        var locRow = new HBoxContainer();
        locRow.AddThemeConstantOverride("separation", 8);
        _profileLocation = Ui.Text(string.Empty, Ui.MutedText, UiTheme.BodyFontPx - 2, wrap: true);
        _profileLocation.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _profileLocation.VerticalAlignment = VerticalAlignment.Center;
        locRow.AddChild(_profileLocation);
        _openProfileDirButton = Ui.Action("打开目录", 96);
        _openProfileDirButton.Pressed += () => SettingsOpenProfileDirPressed?.Invoke();
        locRow.AddChild(_openProfileDirButton);
        profileBody.AddChild(locRow);

        (_, VBoxContainer memoryBody) = SectionCard(page, "记忆偏好", "每次点击「开始」时自动记住的玩法、人数与难度");
        _lastChoiceText = Ui.Text(string.Empty, Ui.InfoText, UiTheme.BodyFontPx - 1, wrap: true);
        memoryBody.AddChild(_lastChoiceText);
    }

    private void BuildAboutTab(VBoxContainer host)
    {
        VBoxContainer page = NewTabPage(host);
        (_, VBoxContainer verBody) = SectionCard(page, "版本信息", "当前客户端构建与规范基线");
        _versionText = Ui.Text(string.Empty, Ui.InfoText, UiTheme.BodyFontPx);
        verBody.AddChild(_versionText);
        verBody.AddChild(Ui.Text("手绘绘本卡通美术风格 · 自然阶梯大陆地貌 · 手绘水彩海图预览", Ui.MutedText, UiTheme.BodyFontPx - 2, wrap: true));

        (_, VBoxContainer cmdBody) = SectionCard(page, "命令行启动参数", "供脚本、自动化检验与快速直达使用的可选参数");
        _aboutCommands = new VBoxContainer();
        _aboutCommands.AddThemeConstantOverride("separation", 4);
        cmdBody.AddChild(_aboutCommands);
    }

    private VBoxContainer NewTabPage(VBoxContainer host)
    {
        var page = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Visible = false };
        page.AddThemeConstantOverride("separation", UiTheme.Space2);
        host.AddChild(page);
        _settingsTabPages.Add(page);
        return page;
    }

    private static (PanelContainer Panel, VBoxContainer Body) SectionCard(VBoxContainer parent, string heading, string subtitle)
    {
        (PanelContainer card, VBoxContainer body) = Ui.Panel(PanelTier.Card, UiTheme.Space4, UiTheme.Space1);
        Label title = Ui.Text(heading, Ui.PanelBorder, UiTheme.BodyFontPx + 1);
        title.AddThemeFontOverride("font", Ui.ChineseBoldFont);
        body.AddChild(title);
        body.AddChild(Ui.Text(subtitle, Ui.MutedText, UiTheme.Caption, wrap: true));
        body.AddChild(Ui.OrnateDivider(4f));
        parent.AddChild(card);
        return (card, body);
    }

    private static void AddKeyHelpCard(GridContainer grid, KeyHelpRow row)
    {
        (PanelContainer card, VBoxContainer body) = Ui.Panel(PanelTier.Card, UiTheme.Space2, UiTheme.Space0);
        card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var h = new HBoxContainer();
        h.AddThemeConstantOverride("separation", 8);

        (PanelContainer keyPill, VBoxContainer keyPillBody) = Ui.Panel(PanelTier.Secondary, UiTheme.Space2, UiTheme.Space0);
        keyPill.CustomMinimumSize = new Vector2(114f, 0f);
        keyPill.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        Label k = Ui.Text(row.Keys, Ui.PanelTop, UiTheme.Caption);
        k.HorizontalAlignment = HorizontalAlignment.Center;
        keyPillBody.AddChild(k);
        h.AddChild(keyPill);

        Label eff = Ui.Text(row.Effect, Ui.InfoText, UiTheme.Caption, wrap: true);
        eff.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        eff.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        h.AddChild(eff);

        body.AddChild(h);
        grid.AddChild(card);
    }

    /// <summary>一行"说明 + 两个互斥按钮"：点左边的回调 <c>true</c>，点右边的回调 <c>false</c>。</summary>
    private static (Button First, Button Second) PairRow(VBoxContainer parent, string caption, string first, string second, Action<bool> picked)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        Label label = Ui.Text(caption, Ui.InfoText);
        label.CustomMinimumSize = new Vector2(104f, 0f);
        label.VerticalAlignment = VerticalAlignment.Center;
        row.AddChild(label);
        Button a = Ui.Action(first, 96);
        a.Pressed += () => picked(true);
        row.AddChild(a);
        Button b = Ui.Action(second, 96);
        b.Pressed += () => picked(false);
        row.AddChild(b);
        parent.AddChild(row);
        return (a, b);
    }
}
