using System;
using Godot;
using Siege.Presentation.Settings;
using Siege.Presentation.Style;

namespace Siege.Godot;

/// <summary>
/// 设置页（home-settings 裁决 7 / 8）：居中覆盖面板，盖在新局面板 / 对局面板之上；声音（音效开关、音量）、画面（窗口 / 全屏）、档案（带入带出开关、档案位置只读）、
/// 关于（版本、按键一览、命令行用法）与「关闭」。
/// </summary>
/// <remarks>
/// 本类<b>不持有设置、不判断命令行优先</b>：每次刷新只按 <see cref="SettingsView"/> 摆放，操作只经事件转发给主场景（<c>GameRoot.Settings</c>）。
/// 控件第一次打开时才搭（自检在新局界面逐帧比对游离节点数），之后只改属性与显隐；音量滑条按值无信号回写，拖动中不会被刷新打断。
/// </remarks>
public sealed partial class Hud
{
    private Control? _settingsRoot;
    private PanelContainer? _settingsPanel;
    private Button _soundOn = null!;
    private Button _soundOff = null!;
    private Label _soundNote = null!;
    private HSlider _volumeSlider = null!;
    private Label _volumeText = null!;
    private Button _windowed = null!;
    private Button _fullscreen = null!;
    private Button _pixelOff = null!;
    private Button _pixelLight = null!;
    private Button _pixelStrong = null!;
    private Button _carryOn = null!;
    private Button _carryOff = null!;
    private Label _carryNote = null!;
    private Label _profileLocation = null!;
    private Label _storageNote = null!;
    private Label _versionText = null!;
    private VBoxContainer _aboutKeys = null!;
    private VBoxContainer _aboutCommands = null!;

    /// <summary>点音效"开" / "关"。</summary>
    public event Action<bool>? SettingsSoundPicked;

    /// <summary>拖动 / 点击音量滑条（0–100）。</summary>
    public event Action<int>? SettingsVolumeChanged;

    /// <summary>点"窗口"（false）/ "全屏"（true）。</summary>
    public event Action<bool>? SettingsFullscreenPicked;

    /// <summary>点像素化三档：关 / 轻 / 强。</summary>
    public event Action<PixelationMode>? SettingsPixelationPicked;

    /// <summary>点带入带出"开" / "关"。</summary>
    public event Action<bool>? SettingsCarryPicked;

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
        Ui.Selected(_soundOn, view.SoundOn);
        Ui.Selected(_soundOff, !view.SoundOn);
        _soundOn.Disabled = view.SoundLocked;
        _soundOff.Disabled = view.SoundLocked;
        _soundNote.Text = view.SoundNote;
        _soundNote.Visible = view.SoundNote.Length > 0;
        _volumeSlider.SetValueNoSignal(view.VolumePercent);
        _volumeSlider.Editable = !view.SoundLocked;
        _volumeText.Text = $"{view.VolumePercent}%";
        Ui.Selected(_windowed, !view.Fullscreen);
        Ui.Selected(_fullscreen, view.Fullscreen);
        Ui.Selected(_pixelOff, view.Pixelation == PixelationMode.Off);
        Ui.Selected(_pixelLight, view.Pixelation == PixelationMode.Light);
        Ui.Selected(_pixelStrong, view.Pixelation == PixelationMode.Strong);
        Ui.Selected(_carryOn, view.CarryOn);
        Ui.Selected(_carryOff, !view.CarryOn);
        _carryOn.Disabled = view.CarryLocked;
        _carryOff.Disabled = view.CarryLocked;
        _carryNote.Text = view.CarryNote;
        _profileLocation.Text = "档案位置：" + view.ProfileLocation;
        _storageNote.Text = view.StorageNote;
        _versionText.Text = view.Version;
        if (_aboutKeys.GetChildCount() == 0)
        {
            foreach (string line in view.Keys)
            {
                _aboutKeys.AddChild(Ui.Text(line, Ui.InfoText, UiTheme.BodyFontPx - 2, wrap: true));
            }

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

    private void BuildSettings()
    {
        // 整屏一层：暖暗褐半透明压暗并接住鼠标（设置页开着时点不到下面的首页 / 对局面板），面板居中。
        _settingsRoot = new Control { Name = "Settings", MouseFilter = Control.MouseFilterEnum.Stop, Theme = Ui.BuildTheme(), Visible = false };
        _settingsRoot.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_settingsRoot);
        var dim = new ColorRect { Color = new Color(0.10f, 0.08f, 0.07f, 0.52f), MouseFilter = Control.MouseFilterEnum.Ignore };
        dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _settingsRoot.AddChild(dim);

        (PanelContainer panel, VBoxContainer body) = Ui.Panel(PanelTier.Primary, UiTheme.Space5, UiTheme.Space3);
        panel.AnchorLeft = 0.5f;
        panel.AnchorRight = 0.5f;
        panel.AnchorTop = 0f;
        panel.AnchorBottom = 1f;
        panel.OffsetLeft = -310f;
        panel.OffsetRight = 310f;
        panel.OffsetTop = 36f;
        panel.OffsetBottom = -36f;
        _settingsRoot.AddChild(panel);
        _settingsPanel = panel;

        (PanelContainer titleBar, VBoxContainer titleBody) = Ui.Panel(PanelTier.Secondary, UiTheme.Space3, UiTheme.Space0);
        Label setTitle = Ui.Text("设置", Ui.PanelTop, UiTheme.Title);
        setTitle.AddThemeFontOverride("font", Ui.ChineseBoldFont);
        setTitle.HorizontalAlignment = HorizontalAlignment.Center;
        titleBody.AddChild(setTitle);
        body.AddChild(titleBar);
        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        body.AddChild(scroll);
        var content = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        content.AddThemeConstantOverride("separation", 6);
        scroll.AddChild(content);

        // 声音：音效开关 + 音量（即时生效）。
        content.AddChild(Ui.Heading("声音"));
        (_soundOn, _soundOff) = PairRow(content, "音效", "开", "关", on => SettingsSoundPicked?.Invoke(on));
        _soundNote = Ui.Text(string.Empty, Ui.MutedText, UiTheme.BodyFontPx - 2, wrap: true);
        content.AddChild(_soundNote);
        var volumeRow = new HBoxContainer();
        volumeRow.AddThemeConstantOverride("separation", 8);
        Label volumeCaption = Ui.Text("音量", Ui.InfoText);
        volumeCaption.CustomMinimumSize = new Vector2(96f, 0f);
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
        volumeRow.AddChild(_volumeText);
        content.AddChild(volumeRow);

        // 画面：窗口 / 全屏（即时生效）。
        content.AddChild(Ui.OrnateDivider(8f));
        content.AddChild(Ui.Heading("画面"));
        (_windowed, _fullscreen) = PairRow(content, "显示", "窗口", "全屏", windowed => SettingsFullscreenPicked?.Invoke(!windowed));
        (_pixelOff, _pixelLight, _pixelStrong) = TrioRow(content, "像素化", "关", "轻", "强", idx => SettingsPixelationPicked?.Invoke((PixelationMode)idx));

        // 档案：带入带出开关（下一次点「开始」起生效）+ 档案位置只读。
        content.AddChild(Ui.OrnateDivider(8f));
        content.AddChild(Ui.Heading("档案"));
        (_carryOn, _carryOff) = PairRow(content, "带入带出", "开", "关", on => SettingsCarryPicked?.Invoke(on));
        _carryNote = Ui.Text(string.Empty, Ui.MutedText, UiTheme.BodyFontPx - 2, wrap: true);
        content.AddChild(_carryNote);
        _profileLocation = Ui.Text(string.Empty, Ui.MutedText, UiTheme.BodyFontPx - 2, wrap: true);
        content.AddChild(_profileLocation);

        // 关于：版本、按键一览、命令行用法（原首页两条命令行提示移到这里）。
        content.AddChild(Ui.OrnateDivider(8f));
        content.AddChild(Ui.Heading("关于"));
        _versionText = Ui.Text(string.Empty, Ui.InfoText);
        content.AddChild(_versionText);
        content.AddChild(Ui.Text("按键一览", Ui.PanelBorder, UiTheme.BodyFontPx - 1));
        _aboutKeys = new VBoxContainer();
        _aboutKeys.AddThemeConstantOverride("separation", 1);
        content.AddChild(_aboutKeys);
        content.AddChild(Ui.Text("命令行用法", Ui.PanelBorder, UiTheme.BodyFontPx - 1));
        _aboutCommands = new VBoxContainer();
        _aboutCommands.AddThemeConstantOverride("separation", 1);
        content.AddChild(_aboutCommands);

        // 底部固定：保存位置 + 关闭。
        body.AddChild(Ui.OrnateDivider(8f));
        _storageNote = Ui.Text(string.Empty, Ui.MutedText, UiTheme.BodyFontPx - 3, wrap: true);
        body.AddChild(_storageNote);
        Button close = Ui.Action("关闭");
        Ui.Primary(close);
        close.Pressed += () => SettingsClosePressed?.Invoke();
        body.AddChild(close);
    }

    /// <summary>一行"说明 + 两个互斥按钮"：点左边的回调 <c>true</c>，点右边的回调 <c>false</c>。</summary>
    private static (Button First, Button Second) PairRow(VBoxContainer parent, string caption, string first, string second, Action<bool> picked)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        Label label = Ui.Text(caption, Ui.InfoText);
        label.CustomMinimumSize = new Vector2(96f, 0f);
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

    /// <summary>一行"说明 + 三个互斥按钮"：回调索引 0 / 1 / 2。</summary>
    private static (Button First, Button Second, Button Third) TrioRow(VBoxContainer parent, string caption, string first, string second, string third, Action<int> picked)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        Label label = Ui.Text(caption, Ui.InfoText);
        label.CustomMinimumSize = new Vector2(96f, 0f);
        label.VerticalAlignment = VerticalAlignment.Center;
        row.AddChild(label);
        Button a = Ui.Action(first, 62);
        a.Pressed += () => picked(0);
        row.AddChild(a);
        Button b = Ui.Action(second, 62);
        b.Pressed += () => picked(1);
        row.AddChild(b);
        Button c = Ui.Action(third, 62);
        c.Pressed += () => picked(2);
        row.AddChild(c);
        parent.AddChild(row);
        return (a, b, c);
    }
}
