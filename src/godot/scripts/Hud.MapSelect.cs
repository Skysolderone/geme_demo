using System;
using System.Collections.Generic;
using Godot;
using Siege.Core.Ai;
using Siege.Presentation.MapSelect;
using Siege.Presentation.Style;
using Siege.Presentation.Text;

namespace Siege.Godot;

/// <summary>
/// HUD 的新局面板 = 首页（board-link-mode D8 / 实现裁决 D7，规格 map-selection「开局选图界面」「首页布局」）：
/// 顶栏（标题 + 设置）→ 随玩法变的一行说明 → 滚动区（对局：人数、AI 难度 → 地图：种子、标识、一行摘要 → 只读档案条）→ 底部固定「开始」（home-settings 裁决 1–5）。
/// </summary>
/// <remarks>
/// 本类<b>不持有任何新局状态、不自带地图清单</b>：每一项文案与可用性都取自 <see cref="MapSelectModel"/> / <see cref="HomePanelText"/>，操作只经事件转发给主场景。
/// 控件只搭一次、刷新时改属性（整块重搭会让输入框丢焦点与光标）。新局期间对局面板整体隐藏。
/// 面板上下都锚定（上 14、下 −14），高度随视口；内容放不下时只有中间的滚动区滚动，「开始」始终可见。
/// </remarks>
public sealed partial class Hud
{
    private readonly List<Button> _difficultyButtons = [];
    private readonly List<Button> _playerButtons = [];
    private Label _mapIntroText = null!;
    private Control? _selectRoot;
    private PanelContainer? _selectPanel;
    private Label _mapStartHint = null!;
    private Button _mapStart = null!;
    private LineEdit _mapSeedInput = null!;
    private Button _mapSeedApply = null!;
    private Button _mapReroll = null!;
    private Label _mapIdText = null!;
    private Label _mapInfoText = null!;
    private Label _mapNotice = null!;
    private Label _homeProfileText = null!;

    /// <summary>在种子输入框里回车，或点"采用"：带上输入框原文。</summary>
    public event Action<string>? MapSeedSubmitted;

    /// <summary>点"换一张"。</summary>
    public event Action? MapRerollPressed;

    /// <summary>点选人数（2 / 3 / 4 之一）。</summary>
    public event Action<int>? MapPlayersPicked;

    /// <summary>点选 AI 难度（四档之一）。</summary>
    public event Action<AiDifficulty>? MapDifficultyPicked;

    /// <summary>点"开始"。</summary>
    public event Action? MapStartPressed;

    /// <summary>点首页顶栏的"设置"（home-settings 裁决 7）。</summary>
    public event Action? SettingsPressed;

    /// <summary>点选图页顶栏的"图鉴"。</summary>
    public event Action? CodexPressed;

    /// <summary>点选图页顶栏的"主标题"，返回独立开始页。</summary>
    public event Action? MapSelectBackToTitlePressed;

    /// <summary>直接显隐选图面板树（供主标题与选图页之间切换）。</summary>
    public void SetMapSelectVisible(bool visible)
    {
        if (_selectRoot is not null)
        {
            _selectRoot.Visible = visible;
        }
    }

    /// <summary>"开始"按钮此刻是否可按。</summary>
    public bool MapStartEnabled => _selectRoot is not null && !_mapStart.Disabled;

    /// <summary>"开始"按钮此刻的文案。</summary>
    public string MapStartText => _selectRoot is null ? string.Empty : _mapStart.Text;

    /// <summary>"开始"按钮在屏幕上的矩形（自检探针，home-settings R1：1600×900 下完整可见）。</summary>
    public Rect2 MapStartRect => _selectRoot is null ? default : _mapStart.GetGlobalRect();

    /// <summary>首页档案条此刻的文案（自检探针，home-settings 裁决 5）。</summary>
    public string HomeProfileText => _selectRoot is null ? string.Empty : _homeProfileText.Text;

    /// <summary>新局面板此刻是否显示。</summary>
    public bool MapSelectOpen => _selectRoot is { Visible: true };

    /// <summary>新局面板在屏幕上的矩形（截图自检打印用：核对面板靠左、没有盖到地图主体、底边不出视口）。</summary>
    public Rect2 MapSelectRect => _selectPanel?.GetGlobalRect() ?? default;

    /// <summary>
    /// 显示 / 刷新新局面板，并隐藏对局面板。<paramref name="mapLine"/> / <paramref name="mapDetail"/> 是当前预览地图的一行摘要与悬停全文，
    /// <paramref name="profileStrip"/> 是档案条（都由主场景经 <see cref="HomePanelText"/> 给出）。
    /// </summary>
    public void ShowMapSelect(MapSelectModel model, string mapLine, string mapDetail, string profileStrip)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (_selectRoot is null)
        {
            BuildMapSelect();
        }

        _root.Visible = false;
        _selectRoot!.Visible = true;
        _mapStart.Disabled = false;
        _mapStart.Text = "开始";
        _mapStartHint.Text = string.Empty;
        _mapStartHint.Visible = false;

        if (_mapSeedInput.Text != model.SeedText)
        {
            _mapSeedInput.Text = model.SeedText;
            _mapSeedInput.CaretColumn = model.SeedText.Length;
        }

        _mapIdText.Text = HomePanelText.IdLine(model.CurrentId);
        _mapInfoText.Text = mapLine;
        _mapInfoText.TooltipText = mapDetail;
        _mapNotice.Text = model.Notice;
        _mapNotice.Visible = model.Notice.Length > 0;
        _homeProfileText.Text = profileStrip;

        for (int i = 0; i < _playerButtons.Count; i++)
        {
            int players = MapSelectModel.PlayerOptions[i];
            bool active = players == model.Players;
            Button button = _playerButtons[i];
            button.Text = (active ? "● " : "○ ") + $"{players} 人";
            Ui.Selected(button, active);
        }

        _mapIntroText.Text = HomePanelText.Intro(model.Mode);

        for (int i = 0; i < _difficultyButtons.Count; i++)
        {
            bool active = MapSelectModel.DifficultyOptions[i] == model.Difficulty;
            Button button = _difficultyButtons[i];
            button.Text = (active ? "● " : "○ ") + Labels.Difficulty(MapSelectModel.DifficultyOptions[i]);
            Ui.Selected(button, active);
        }
    }

    /// <summary>确认开局之后：撤掉新局面板，恢复对局面板。</summary>
    public void HideMapSelect()
    {
        if (_selectRoot is not null)
        {
            // 本方法会从"开始"按钮自己的 Pressed 回调里走到：不在回调中途把它的祖先摘下树，只隐藏、帧末释放。
            _selectRoot.Visible = false;
            _selectRoot.QueueFree();
            _selectRoot = null;
            _selectPanel = null;
            _difficultyButtons.Clear();
            _playerButtons.Clear();
        }

        _root.Visible = true;
    }

    private void BuildMapSelect()
    {
        _selectRoot = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, Theme = Ui.BuildTheme() };
        _selectRoot.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_selectRoot);
        if (_codexRoot is not null)
        {
            MoveChild(_codexRoot, GetChildCount() - 1);   // 图鉴页先于选图搭好时（--shot-codex）仍盖在选图之上
        }

        if (_settingsRoot is not null)
        {
            MoveChild(_settingsRoot, GetChildCount() - 1);   // 设置页先于首页搭好时（--settings、从带入面板返回）仍盖在首页之上
        }

        // 面板靠左、上下锚定（home-settings R1：1600×900 下底边 = 886，「开始」不出视口）：羊皮纸主面板配深板岩木顶栏。
        (PanelContainer panel, VBoxContainer body) = Ui.Panel(PanelTier.Primary, UiTheme.Space5, UiTheme.Space2);
        panel.AnchorLeft = 0f;
        panel.AnchorRight = 0f;
        panel.AnchorTop = 0f;
        panel.AnchorBottom = 1f;
        panel.OffsetLeft = 14f;
        panel.OffsetRight = 374f;
        panel.OffsetTop = 14f;
        panel.OffsetBottom = -14f;
        _selectRoot.AddChild(panel);
        _selectPanel = panel;

        // 顶栏（深板岩木头带）：标题 + 图鉴 + 设置 + 返回主标题（裁决 2 / 7）。
        (PanelContainer headerBox, VBoxContainer headerBody) = Ui.Panel(PanelTier.Secondary, UiTheme.Space3, UiTheme.Space1);
        var top = new HBoxContainer();
        top.AddThemeConstantOverride("separation", 4);
        Label title = Ui.Text(HomePanelText.Title, Ui.PanelTop, UiTheme.BodyFontPx + 4);
        title.AddThemeFontOverride("font", Ui.ChineseBoldFont);
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        title.VerticalAlignment = VerticalAlignment.Center;
        top.AddChild(title);
        Button codex = Ui.Action("图鉴", 54);
        codex.TooltipText = "玩法说明与单位 / 信物 / 地形图鉴";
        codex.Pressed += () => CodexPressed?.Invoke();
        top.AddChild(codex);
        Button settings = Ui.Action("设置", 54);
        settings.Pressed += () => SettingsPressed?.Invoke();
        top.AddChild(settings);
        Button toTitle = Ui.Action("主标题", 64);
        toTitle.TooltipText = "返回主标题页";
        toTitle.Pressed += () => MapSelectBackToTitlePressed?.Invoke();
        top.AddChild(toTitle);
        headerBody.AddChild(top);
        _mapIntroText = Ui.Text(string.Empty, Ui.SecondaryMutedText, UiTheme.BodyFontPx - 2, wrap: true);
        headerBody.AddChild(_mapIntroText);
        body.AddChild(headerBox);

        // 中间滚动区：放不下时只有这里滚动（横向不滚，换行文字按面板宽度折行）。
        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        body.AddChild(scroll);
        var content = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        content.AddThemeConstantOverride("separation", 6);
        scroll.AddChild(content);

        // 对局：人数（map-expand-25 D1：2 / 3 / 4，缺省 4）与 AI 难度（expert-lookahead D10：四档，缺省标准）。
        content.AddChild(Ui.Heading("对局 · 人数与 AI 难度"));
        var playersRow = new HBoxContainer();
        foreach (int players in MapSelectModel.PlayerOptions)
        {
            Button option = Ui.Action($"{players} 人", 78);
            option.Pressed += () => MapPlayersPicked?.Invoke(players);
            _playerButtons.Add(option);
            playersRow.AddChild(option);
        }

        content.AddChild(playersRow);
        var difficultyRow = new HBoxContainer();
        foreach (AiDifficulty difficulty in MapSelectModel.DifficultyOptions)
        {
            Button option = Ui.Action(Labels.Difficulty(difficulty), 78);
            option.Pressed += () => MapDifficultyPicked?.Invoke(difficulty);
            _difficultyButtons.Add(option);
            difficultyRow.AddChild(option);
        }

        content.AddChild(difficultyRow);

        // 地图：种子 → 标识 → 一行摘要（悬停看全文）。
        content.AddChild(Ui.OrnateDivider(8f));
        content.AddChild(Ui.Heading("地图"));

        var seedRow = new HBoxContainer();
        _mapSeedInput = new LineEdit
        {
            MaxLength = 24,
            PlaceholderText = "地图种子（非负整数）",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0f, UiTheme.ButtonHeightPx),
            TooltipText = "输入种子后回车（或点「采用」）；「换一张」随机取一个新种子。",
        };
        _mapSeedInput.AddThemeFontSizeOverride("font_size", UiTheme.BodyFontPx);
        Ui.Field(_mapSeedInput);
        _mapSeedInput.TextSubmitted += text => MapSeedSubmitted?.Invoke(text);
        seedRow.AddChild(_mapSeedInput);
        _mapSeedApply = Ui.Action("采用", 56);
        _mapSeedApply.Pressed += () => MapSeedSubmitted?.Invoke(_mapSeedInput.Text);
        seedRow.AddChild(_mapSeedApply);
        _mapReroll = Ui.Action("换一张", 84);
        _mapReroll.Pressed += () => MapRerollPressed?.Invoke();
        seedRow.AddChild(_mapReroll);
        content.AddChild(seedRow);

        _mapIdText = Ui.Text(string.Empty, Ui.InfoText, UiTheme.BodyFontPx, wrap: true);
        content.AddChild(_mapIdText);
        _mapNotice = Ui.Text(string.Empty, Ui.DangerText, UiTheme.BodyFontPx - 1, wrap: true);
        content.AddChild(_mapNotice);
        _mapInfoText = Ui.Text(string.Empty, Ui.MutedText, UiTheme.BodyFontPx - 2, wrap: true);
        _mapInfoText.MouseFilter = Control.MouseFilterEnum.Pass;   // Ui.Text 缺省不接鼠标；悬停看全文要接
        content.AddChild(_mapInfoText);

        // 档案条（裁决 5）：只读，文案由主场景经 HomePanelText 投影（只读预览，不新建、不迁移、不备份）。
        content.AddChild(Ui.OrnateDivider(8f));
        content.AddChild(Ui.Heading("档案"));
        _homeProfileText = Ui.Text(string.Empty, Ui.InfoText, UiTheme.BodyFontPx - 1, wrap: true);
        content.AddChild(_homeProfileText);

        // 底部固定：提示 + 开始。
        body.AddChild(Ui.OrnateDivider(8f));
        _mapStartHint = Ui.Text(string.Empty, Ui.DangerText, UiTheme.BodyFontPx - 1, wrap: true);
        _mapStartHint.Visible = false;
        body.AddChild(_mapStartHint);
        _mapStart = Ui.Action("开始");
        Ui.Primary(_mapStart);
        _mapStart.Pressed += () => MapStartPressed?.Invoke();
        body.AddChild(_mapStart);
    }

    private static void AddLegendItem(HBoxContainer parent, string text, Color color, bool hollow)
    {
        var item = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        item.AddThemeConstantOverride("separation", 5);
        var chip = new PanelContainer
        {
            CustomMinimumSize = new Vector2(12f, 12f),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        chip.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = hollow ? new Color(color, 0.22f) : color,
            BorderColor = hollow ? color : Ui.Ink,
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomRight = 2,
            CornerRadiusBottomLeft = 2,
        });
        item.AddChild(chip);
        Label caption = Ui.Text(text, Ui.SecondaryMutedText, UiTheme.BodyFontPx - 2);
        caption.VerticalAlignment = VerticalAlignment.Center;
        item.AddChild(caption);
        parent.AddChild(item);
    }
}
