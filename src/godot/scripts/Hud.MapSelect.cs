using System;
using System.Collections.Generic;
using Godot;
using Siege.Core.Ai;
using Siege.Core.Board;
using Siege.Presentation.MapSelect;
using Siege.Presentation.Style;
using Siege.Presentation.Text;
using Siege.Presentation.Visibility;

namespace Siege.Godot;

/// <summary>
/// HUD 的新局面板 = 首页（board-link-mode D8 / 实现裁决 D7，规格 map-selection「开局选图界面」「首页布局」）：
/// 顶栏（标题 + 设置）→ 随玩法变的一行说明 → 滚动区（玩法卡片 → 对局：人数、AI 难度 → 地图：尺寸、种子、标识、一行摘要 → 只读档案条）→ 底部固定「开始」（home-settings 裁决 1–5）。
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
    private readonly List<Button> _tierButtons = [];
    private readonly List<Button> _modeButtons = [];
    private readonly List<(Label Name, Label Line)> _modeCardLabels = [];
    private Label _mapIntroText = null!;
    private Control? _selectRoot;
    private PanelContainer? _selectPanel;
    private PanelContainer? _mapThumbnailCard;
    private AspectRatioContainer? _mapThumbnailFrame;
    private TextureRect? _mapThumbnail;
    private MapThumbnail? _mapThumbnailOverlay;
    private Label? _mapHoverText;
    private Label _mapStartHint = null!;
    private Button _mapStart = null!;
    private LineEdit _mapSeedInput = null!;
    private Button _mapSeedApply = null!;
    private Button _mapReroll = null!;
    private Label _mapIdText = null!;
    private Label _mapInfoText = null!;
    private Label _mapNotice = null!;
    private Label _mapTierNote = null!;
    private Label _homeProfileText = null!;

    /// <summary>在种子输入框里回车，或点"采用"：带上输入框原文。</summary>
    public event Action<string>? MapSeedSubmitted;

    /// <summary>点"换一张"。</summary>
    public event Action? MapRerollPressed;

    /// <summary>点选人数（2 / 3 / 4 之一）。</summary>
    public event Action<int>? MapPlayersPicked;
    /// <summary>点选尺寸（小 / 大，big-map 裁决 11）。</summary>
    public event Action<MapTier>? MapTierPicked;

    /// <summary>选择玩法（simul-a G5）：经典 / 新玩法。</summary>
    public event Action<GameMode>? MapModePicked;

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

    /// <summary>指针悬停到大图缩略的某格（relic-sites 裁决 2）；离开缩略为 <c>null</c>。格由叠层经 <see cref="BoardGeometry.MinimapCellAt"/> 换算。</summary>
    public event Action<Coord?>? MapThumbnailHovered;

    /// <summary>在大图缩略上点了某格（relic-sites 裁决 1）。</summary>
    public event Action<Coord>? MapThumbnailClicked;

    /// <summary>"开始"按钮此刻是否可按（自检探针，relic-sites 裁决 3：大图未选格时禁用）。</summary>
    public bool MapStartEnabled => _selectRoot is not null && !_mapStart.Disabled;

    /// <summary>"开始"按钮此刻的文案（自检探针：选中格后为"插旗并开始"）。</summary>
    public string MapStartText => _selectRoot is null ? string.Empty : _mapStart.Text;

    /// <summary>"开始"按钮在屏幕上的矩形（自检探针，home-settings R1：1600×900 下完整可见）。</summary>
    public Rect2 MapStartRect => _selectRoot is null ? default : _mapStart.GetGlobalRect();

    /// <summary>首页档案条此刻的文案（自检探针，home-settings 裁决 5）。</summary>
    public string HomeProfileText => _selectRoot is null ? string.Empty : _homeProfileText.Text;

    /// <summary>某格格心在缩略叠层上的像素（自检用：反算已知合规格的像素，再经 <see cref="ClickThumbnail"/> 按点击路径送回）。</summary>
    public Vector2 ThumbnailPixelOf(Coord cell) => _mapThumbnailOverlay?.PixelOfCell(cell) ?? default;

    /// <summary>按像素点一下缩略（与鼠标左键同一条路径：叠层 → 唯一映射 → <see cref="MapThumbnailClicked"/>）。</summary>
    public void ClickThumbnail(Vector2 pixel) => _mapThumbnailOverlay?.Click(pixel);

    /// <summary>缩略压暗层纹理的像素尺寸（自检探针，relic-zones 裁决 1：大图须等于画布尺寸）。</summary>
    public Vector2I ThumbnailMaskSize => _mapThumbnailOverlay?.MaskSize ?? Vector2I.Zero;

    /// <summary>新局面板此刻是否显示。</summary>
    public bool MapSelectOpen => _selectRoot is { Visible: true };

    /// <summary>新局面板的大图整块大陆缩略此刻是否显示（自检探针，large-default 裁决 4：只在选大图时显示；面板撤掉后为 false）。</summary>
    public bool MapThumbnailVisible => _mapThumbnailFrame is { Visible: true };

    /// <summary>新局面板在屏幕上的矩形（截图自检打印用：核对面板靠左、没有盖到地图主体、底边不出视口）。</summary>
    public Rect2 MapSelectRect => _selectPanel?.GetGlobalRect() ?? default;

    /// <summary>
    /// 显示 / 刷新新局面板，并隐藏对局面板。<paramref name="mapLine"/> / <paramref name="mapDetail"/> 是当前预览地图的一行摘要与悬停全文，
    /// <paramref name="profileStrip"/> 是档案条（都由主场景经 <see cref="HomePanelText"/> 给出）。
    /// <paramref name="thumbnail"/> 是大图整块大陆的像素缩略（large-default 裁决 4，由主场景经 <see cref="Minimap.BuildTerrain"/> 给出，放大居中盖在局部 3D 预览之上）；小图传 null，缩略隐藏。
    /// <paramref name="thumbnailBoard"/> 是缩略对应的视图模型（尺寸与信物遗址清单，relic-sites 裁决 10），<paramref name="pick"/> 是面板插旗的状态（裁决 1–4：悬停 / 选中格、"开始"的可用性与文案）。
    /// </summary>
    public void ShowMapSelect(MapSelectModel model, string mapLine, string mapDetail, string profileStrip, Texture2D? thumbnail, DefaultBoardView? thumbnailBoard, FlagPickModel pick)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(pick);
        if (_selectRoot is null)
        {
            BuildMapSelect();
        }

        _root.Visible = false;
        _selectRoot!.Visible = true;
        if (_mapThumbnail!.Texture != thumbnail)
        {
            _mapThumbnail.Texture = thumbnail;
        }

        _mapThumbnailFrame!.Visible = thumbnail is not null;
        if (_mapThumbnailCard is not null)
        {
            _mapThumbnailCard.Visible = thumbnail is not null;
        }
        if (thumbnail is not null && thumbnail.GetHeight() > 0)
        {
            _mapThumbnailFrame.Ratio = (float)thumbnail.GetWidth() / thumbnail.GetHeight();
        }

        // 缩略叠层（relic-sites 裁决 1 / 2 / 10，relic-zones 裁决 1 / 2）：不可插格压暗、遗址标记（稀有只画区域）、悬停框（合规绿 / 不合规红）、选中框；合规与否只问视图模型。小图不启用（thumbnail 为 null 时整块隐藏）。
        _mapThumbnailOverlay!.Refresh(thumbnail is null ? null : thumbnailBoard, pick.Enabled, pick.Hover, pick.Hover is { } hover && pick.IsLegal(hover), pick.Picked, FlagPickModel.PlateReach, pick.LegalMask, pick.MaskWidth, pick.MaskHeight);
        _mapHoverText!.Text = pick.HoverReadout;
        _mapHoverText.Visible = thumbnail is not null && pick.Enabled;
        // "开始"（裁决 3）：大图未选格时禁用并提示"先在地图上点一格插旗"，选中后文案"插旗并开始"；小图照旧。
        _mapStart.Disabled = !pick.CanStart;
        _mapStart.Text = pick.StartText;
        _mapStartHint.Text = pick.StartHint;
        _mapStartHint.Visible = pick.StartHint.Length > 0;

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

        for (int i = 0; i < _tierButtons.Count; i++)
        {
            MapTier tier = MapSelectModel.TierOptions[i];
            bool active = tier == model.Tier;
            Button button = _tierButtons[i];
            button.Text = (active ? "● " : "○ ") + Labels.TierName(tier);
            Ui.Selected(button, active);
            button.Disabled = model.TierLocked && tier != MapTier.Small;   // 新玩法只开小图（K4）：「大」置灰并在下方注明
        }

        _mapTierNote.Visible = model.TierLocked;

        // 玩法卡片（home-settings 裁决 3）：名称 + 一行说明，选中的卡片换"选中"变体，卡片内两行字随之换色。
        for (int i = 0; i < _modeButtons.Count; i++)
        {
            GameMode mode = MapSelectModel.ModeOptions[i];
            bool active = mode == model.Mode;
            Ui.Selected(_modeButtons[i], active);
            (Label name, Label line) = _modeCardLabels[i];
            name.Text = (active ? "● " : "○ ") + Labels.GameModeName(mode);
            name.AddThemeColorOverride("font_color", Ui.ButtonTextColor(ButtonKind.Default, active));
            line.AddThemeColorOverride("font_color", Ui.ButtonTextColor(ButtonKind.Default, active) with { A = UiTheme.MutedTextAlphaPermille / 1000f });
        }

        // 顶部一行随玩法变（裁决 4），经典再按尺寸说怎么开局；长说明只在悬停地图摘要时看全文。
        _mapIntroText.Text = HomePanelText.Intro(model.Mode, model.Tier);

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
            _mapThumbnailCard = null;
            _mapThumbnailFrame = null;
            _mapThumbnail = null;
            _mapThumbnailOverlay = null;
            _mapHoverText = null;
            _difficultyButtons.Clear();
            _playerButtons.Clear();
            _tierButtons.Clear();
            _modeButtons.Clear();
            _modeCardLabels.Clear();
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

        // 右侧整块大陆海图预览卡：与左侧同套羊皮纸 × 深板岩木 9-slice 边框（内含深木顶栏+图例、高清手绘海图框、深木底部悬停读数条）。
        (PanelContainer mapCard, VBoxContainer mapCardBody) = Ui.Panel(PanelTier.Primary, UiTheme.Space4, UiTheme.Space2);
        mapCard.AnchorLeft = 0f;
        mapCard.AnchorTop = 0f;
        mapCard.AnchorRight = 1f;
        mapCard.AnchorBottom = 1f;
        mapCard.OffsetLeft = 388f;
        mapCard.OffsetTop = 14f;
        mapCard.OffsetRight = -14f;
        mapCard.OffsetBottom = -14f;
        mapCard.MouseFilter = Control.MouseFilterEnum.Ignore;
        mapCard.Visible = false;
        _selectRoot.AddChild(mapCard);
        _mapThumbnailCard = mapCard;
        mapCardBody.AddThemeConstantOverride("separation", UiTheme.Space2);

        (PanelContainer mapHeader, VBoxContainer mapHeaderBody) = Ui.Panel(PanelTier.Secondary, UiTheme.Space3, UiTheme.Space1);
        mapHeader.MouseFilter = Control.MouseFilterEnum.Ignore;
        var headerRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        headerRow.AddThemeConstantOverride("separation", UiTheme.Space3);
        Label chartTitle = Ui.Text("大陆海图 · 点击选点插旗", Ui.PanelTop, UiTheme.BodyFontPx + 2);
        chartTitle.AddThemeFontOverride("font", Ui.ChineseBoldFont);
        chartTitle.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        chartTitle.VerticalAlignment = VerticalAlignment.Center;
        headerRow.AddChild(chartTitle);

        var legend = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        legend.AddThemeConstantOverride("separation", 12);
        AddLegendItem(legend, "可插旗", Ui.PanelTop, hollow: false);
        AddLegendItem(legend, "普通遗址", Colors.White, hollow: false);
        AddLegendItem(legend, "稀有区域", Visuals.RelicForecast, hollow: true);
        headerRow.AddChild(legend);
        mapHeaderBody.AddChild(headerRow);
        mapCardBody.AddChild(mapHeader);

        // 大图整块大陆的缩略（large-default 裁决 4）：占海图卡中央画幅，按位图宽高比取最大的居中矩形。
        // 只搭一次、刷新时换纹理与显隐（自检每帧比对游离节点数，不能重建）。鼠标与像素 ↔ 格换算只在叠层 MapThumbnail（经 BoardGeometry 那一份映射）。
        _mapThumbnailFrame = new AspectRatioContainer
        {
            Name = "MapThumbnail",
            Ratio = 1f,
            StretchMode = AspectRatioContainer.StretchModeEnum.Fit,
            AlignmentHorizontal = AspectRatioContainer.AlignmentMode.Center,
            AlignmentVertical = AspectRatioContainer.AlignmentMode.Center,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false,
        };
        _mapThumbnailFrame.AddChild(new ColorRect { Color = Minimap.Backdrop, MouseFilter = Control.MouseFilterEnum.Ignore });
        _mapThumbnail = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _mapThumbnailFrame.AddChild(_mapThumbnail);
        _mapThumbnailOverlay = new MapThumbnail { Name = "MapThumbnailOverlay" };
        _mapThumbnailOverlay.CellHovered += cell => MapThumbnailHovered?.Invoke(cell);
        _mapThumbnailOverlay.CellClicked += cell => MapThumbnailClicked?.Invoke(cell);
        _mapThumbnailFrame.AddChild(_mapThumbnailOverlay);
        mapCardBody.AddChild(_mapThumbnailFrame);

        // 缩略下方一行：悬停格的坐标与合规 / 不合规原因（收进海图卡底部深板岩木带）。
        (PanelContainer hoverBar, VBoxContainer hoverBarBody) = Ui.Panel(PanelTier.Secondary, UiTheme.Space2, UiTheme.Space1);
        hoverBar.MouseFilter = Control.MouseFilterEnum.Ignore;
        _mapHoverText = Ui.Text(string.Empty, Ui.SecondaryText, UiTheme.BodyFontPx, wrap: true);
        _mapHoverText.HorizontalAlignment = HorizontalAlignment.Center;
        _mapHoverText.MouseFilter = Control.MouseFilterEnum.Ignore;
        _mapHoverText.Visible = false;
        hoverBarBody.AddChild(_mapHoverText);
        mapCardBody.AddChild(hoverBar);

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

        // 玩法（simul-a G5 / home-settings 裁决 3）：两张卡片，各带一行说明；选新玩法锁定小图（K4），「大」随之置灰。
        content.AddChild(Ui.Heading("玩法"));
        foreach (GameMode mode in MapSelectModel.ModeOptions)
        {
            Button card = Ui.Action(string.Empty);
            card.CustomMinimumSize = new Vector2(0f, UiTheme.ButtonHeightPx + 20f);
            card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            var lines = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
            lines.AddThemeConstantOverride("separation", 0);
            Label name = Ui.Text(Labels.GameModeName(mode), size: UiTheme.BodyFontPx);
            Label line = Ui.Text(HomePanelText.ModeLine(mode), size: UiTheme.BodyFontPx - 3);
            lines.AddChild(name);
            lines.AddChild(line);
            Ui.FillButton(card, lines);
            card.Pressed += () => MapModePicked?.Invoke(mode);
            _modeButtons.Add(card);
            _modeCardLabels.Add((name, line));
            content.AddChild(card);
        }

        // 对局：人数（map-expand-25 D1：2 / 3 / 4，缺省 4）与 AI 难度（expert-lookahead D10：四档，缺省标准）。
        content.AddChild(Ui.OrnateDivider(8f));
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

        // 地图：尺寸（big-map 裁决 11 / large-default 裁决 1–2：缺省大，按钮顺序跟随 TierOptions）→ 种子 → 标识 → 一行摘要（悬停看全文，裁决 4）。
        content.AddChild(Ui.OrnateDivider(8f));
        content.AddChild(Ui.Heading("地图"));
        var tierRow = new HBoxContainer();
        foreach (MapTier tier in MapSelectModel.TierOptions)
        {
            Button option = Ui.Action(Labels.TierName(tier), 118);
            option.Pressed += () => MapTierPicked?.Invoke(tier);
            _tierButtons.Add(option);
            tierRow.AddChild(option);
        }

        content.AddChild(tierRow);
        _mapTierNote = Ui.Text(HomePanelText.TierLockNote, Ui.MutedText, UiTheme.BodyFontPx - 2, wrap: true);
        _mapTierNote.Visible = false;
        content.AddChild(_mapTierNote);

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
