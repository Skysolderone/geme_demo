using System;
using System.Collections.Generic;
using Godot;
using Siege.Core.Ai;
using Siege.Core.Board;
using Siege.Core.Board.Maps;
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
    private readonly List<(string ThemeId, Button Button, Label NameLabel)> _themeCards = [];
    private readonly List<(CampaignScale Scale, Button Button)> _scaleButtons = [];
    private PanelContainer? _scaleDiagram2x2;
    private PanelContainer? _scaleDiagram4x4;
    private Label? _scaleDesc2x2;
    private Label? _scaleDesc4x4;
    private readonly List<Button> _difficultyButtons = [];
    private readonly List<Button> _playerButtons = [];
    private readonly List<Button> _seatQuickButtons = [];
    private Label _mapIntroText = null!;
    private Control? _selectRoot;
    private PanelContainer? _selectPanel;
    private PanelContainer? _mapPreviewCard;
    private AspectRatioContainer? _mapPreviewFrame;
    private TextureRect? _mapPreviewTexture;
    private SeatMapOverlay? _seatOverlay;
    private Label? _mapHoverText;
    private Label _mapStartHint = null!;
    private Button _mapStart = null!;
    private LineEdit _mapSeedInput = null!;
    private Button _mapSeedApply = null!;
    private Button _mapReroll = null!;
    private Label _mapIdText = null!;
    private Label _mapInfoText = null!;
    private Label _mapNotice = null!;
    private Label _homeProfileText = null!;

    /// <summary>点选精选战场地图主题。</summary>
    public event Action<string>? MapThemePicked;

    /// <summary>点选战役规模（2×2 / 4×4）。</summary>
    public event Action<CampaignScale>? MapScalePicked;

    /// <summary>在种子输入框里回车，或点"采用"：带上输入框原文。</summary>
    public event Action<string>? MapSeedSubmitted;

    /// <summary>点"换一张"。</summary>
    public event Action? MapRerollPressed;

    /// <summary>点选人数（2 / 3 / 4 之一）。</summary>
    public event Action<int>? MapPlayersPicked;

    /// <summary>点选 AI 难度（四档之一）。</summary>
    public event Action<AiDifficulty>? MapDifficultyPicked;
    public event Action? MapQuickGamePresetPicked;

    /// <summary>指针悬停到右侧海图的某格；离开海图为 <c>null</c>。</summary>
    public event Action<Coord?>? MapPreviewHovered;

    /// <summary>在右侧海图上点了某格。</summary>
    public event Action<Coord>? MapPreviewClicked;

    /// <summary>点选海图顶栏快捷出生座位按钮（0 起）。</summary>
    public event Action<int>? MapSeatPicked;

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

    /// <summary>新局面板右侧海图预览此刻是否显示。</summary>
    public bool MapPreviewVisible => _mapPreviewFrame is { Visible: true };

    /// <summary>某格格心在右侧海图叠层上的像素（自检探针用）。</summary>
    public Vector2 SeatPreviewPixelOf(Coord cell) => _seatOverlay?.PixelOfCell(cell) ?? default;

    /// <summary>按像素点击一下右侧海图叠层（与鼠标左键同一条路径）。</summary>
    public void ClickSeatPreview(Vector2 pixel) => _seatOverlay?.Click(pixel);

    /// <summary>新局面板在屏幕上的矩形（截图自检打印用：核对面板靠左、没有盖到地图主体、底边不出视口）。</summary>
    public Rect2 MapSelectRect => _selectPanel?.GetGlobalRect() ?? default;

    /// <summary>
    /// 显示 / 刷新新局面板，并隐藏对局面板。<paramref name="mapLine"/> / <paramref name="mapDetail"/> 是当前预览地图的一行摘要与悬停全文，
    /// <paramref name="profileStrip"/> 是档案条（都由主场景经 <see cref="HomePanelText"/> 给出）；
    /// <paramref name="previewTex"/> 与 <paramref name="seatPick"/> 驱动右侧手绘浮空岛海图与出生座位点选。
    /// </summary>
    public void ShowMapSelect(
        MapSelectModel model,
        string mapLine,
        string mapDetail,
        string profileStrip,
        Texture2D? previewTex,
        SeatPickModel seatPick)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(seatPick);
        if (_selectRoot is null)
        {
            BuildMapSelect();
        }

        _root.Visible = false;
        _selectRoot!.Visible = true;
        if (_mapPreviewTexture!.Texture != previewTex)
        {
            _mapPreviewTexture.Texture = previewTex;
        }

        bool hasPreview = previewTex is not null && seatPick.Enabled;
        _mapPreviewFrame!.Visible = hasPreview;
        if (_mapPreviewCard is not null)
        {
            _mapPreviewCard.Visible = hasPreview;
        }

        if (hasPreview && previewTex!.GetHeight() > 0)
        {
            _mapPreviewFrame.Ratio = (float)previewTex.GetWidth() / previewTex.GetHeight();
        }

        RefreshSeatControls(seatPick, hasPreview);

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

        for (int i = 0; i < _themeCards.Count; i++)
        {
            (string themeId, Button button, Label nameLabel) = _themeCards[i];
            MapThemeInfo theme = MapCatalog.ListFeaturedThemes()[i];
            bool active = string.Equals(themeId, model.ThemeId, StringComparison.Ordinal);
            nameLabel.Text = (active ? "● " : "○ ") + theme.DisplayName;
            Ui.Selected(button, active);
        }

        for (int i = 0; i < _scaleButtons.Count; i++)
        {
            (CampaignScale scale, Button button) = _scaleButtons[i];
            bool active = scale == model.Scale;
            string caption = scale == CampaignScale.Compact2x2 ? "2×2 紧凑战役" : "4×4 大型战役";
            button.Text = (active ? "● " : "○ ") + caption;
            Ui.Selected(button, active);
        }

        ApplyDiagramHighlight(_scaleDiagram2x2, model.Scale == CampaignScale.Compact2x2);
        ApplyDiagramHighlight(_scaleDiagram4x4, model.Scale == CampaignScale.Large4x4);
        if (_scaleDesc2x2 is not null)
        {
            _scaleDesc2x2.AddThemeColorOverride("font_color", model.Scale == CampaignScale.Compact2x2 ? Ui.InfoText : Ui.MutedText);
        }

        if (_scaleDesc4x4 is not null)
        {
            _scaleDesc4x4.AddThemeColorOverride("font_color", model.Scale == CampaignScale.Large4x4 ? Ui.InfoText : Ui.MutedText);
        }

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

    /// <summary>悬停海图换格时仅刷新海图叠层与底部读数条，不重建 3D 场景。</summary>
    public void RefreshSeatHover(SeatPickModel seatPick)
    {
        ArgumentNullException.ThrowIfNull(seatPick);
        if (_selectRoot is not { Visible: true } || _seatOverlay is null || _mapHoverText is null)
        {
            return;
        }

        bool hasPreview = _mapPreviewTexture?.Texture is not null && seatPick.Enabled;
        _seatOverlay.Refresh(hasPreview ? seatPick : null);
        _mapHoverText.Text = seatPick.HoverReadout;
        _mapHoverText.Visible = hasPreview;
    }

    /// <summary>点选海图出生座位或快捷按钮时仅刷新座位相关控件，不重建 3D 场景。</summary>
    public void RefreshSeatSelection(SeatPickModel seatPick)
    {
        ArgumentNullException.ThrowIfNull(seatPick);
        if (_selectRoot is not { Visible: true })
        {
            return;
        }

        bool hasPreview = _mapPreviewTexture?.Texture is not null && seatPick.Enabled;
        RefreshSeatControls(seatPick, hasPreview);
    }

    private void RefreshSeatControls(SeatPickModel seatPick, bool hasPreview)
    {
        _seatOverlay!.Refresh(hasPreview ? seatPick : null);
        for (int i = 0; i < _seatQuickButtons.Count; i++)
        {
            Button button = _seatQuickButtons[i];
            if (i < seatPick.Seats.Length)
            {
                SeatOption seat = seatPick.Seats[i];
                bool active = seat.Zone == seatPick.PickedZone;
                button.Visible = true;
                button.Text = (active ? "● " : "○ ") + $"{BirthZoneLabel.Number(seat.Zone)} 号";
                Ui.Selected(button, active);
            }
            else
            {
                button.Visible = false;
            }
        }

        _mapHoverText!.Text = seatPick.HoverReadout;
        _mapHoverText.Visible = hasPreview;
        _mapStart.Disabled = false;
        _mapStart.Text = seatPick.StartText;
        _mapStartHint.Text = seatPick.Notice;
        _mapStartHint.Visible = seatPick.Notice.Length > 0;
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
            _mapPreviewCard = null;
            _mapPreviewFrame = null;
            _mapPreviewTexture = null;
            _seatOverlay = null;
            _mapHoverText = null;
            _themeCards.Clear();
            _scaleButtons.Clear();
            _scaleDiagram2x2 = null;
            _scaleDiagram4x4 = null;
            _scaleDesc2x2 = null;
            _scaleDesc4x4 = null;
            _difficultyButtons.Clear();
            _playerButtons.Clear();
            _seatQuickButtons.Clear();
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

        // 右侧手绘浮空岛海图预览卡：与左侧同套羊皮纸 × 深板岩木 9-slice 边框（内含深木顶栏+快捷选座+图例、高清手绘海图框、深木底部读数条）。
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
        _mapPreviewCard = mapCard;
        mapCardBody.AddThemeConstantOverride("separation", UiTheme.Space2);

        (PanelContainer mapHeader, VBoxContainer mapHeaderBody) = Ui.Panel(PanelTier.Secondary, UiTheme.Space3, UiTheme.Space1);
        mapHeader.MouseFilter = Control.MouseFilterEnum.Ignore;
        var headerRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        headerRow.AddThemeConstantOverride("separation", UiTheme.Space2);
        Label chartTitle = Ui.Text("浮空岛海图 · 分区与出生点选择", Ui.PanelTop, UiTheme.BodyFontPx + 2);
        chartTitle.AddThemeFontOverride("font", Ui.ChineseBoldFont);
        chartTitle.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        chartTitle.VerticalAlignment = VerticalAlignment.Center;
        headerRow.AddChild(chartTitle);

        var quickRow = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        quickRow.AddThemeConstantOverride("separation", 4);
        for (int i = 0; i < 4; i++)
        {
            int zone = i;
            Button seatBtn = Ui.Action($"{zone + 1} 号", 58);
            seatBtn.Pressed += () => MapSeatPicked?.Invoke(zone);
            _seatQuickButtons.Add(seatBtn);
            quickRow.AddChild(seatBtn);
        }

        headerRow.AddChild(quickRow);

        var legend = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        legend.AddThemeConstantOverride("separation", 10);
        AddLegendItem(legend, "已选出生点", Ui.PanelTop, hollow: false);
        AddLegendItem(legend, "可选出生点", Visuals.BirthHint, hollow: true);
        AddLegendItem(legend, "中立平台", Visuals.PublicBoardFrame, hollow: true);
        headerRow.AddChild(legend);
        mapHeaderBody.AddChild(headerRow);
        mapCardBody.AddChild(mapHeader);

        // 中央高清手绘浮空岛海图框：按位图宽高比自适应居中。
        _mapPreviewFrame = new AspectRatioContainer
        {
            Name = "SeatMapPreview",
            Ratio = 1f,
            StretchMode = AspectRatioContainer.StretchModeEnum.Fit,
            AlignmentHorizontal = AspectRatioContainer.AlignmentMode.Center,
            AlignmentVertical = AspectRatioContainer.AlignmentMode.Center,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false,
        };
        _mapPreviewFrame.AddChild(new ColorRect { Color = Minimap.Backdrop, MouseFilter = Control.MouseFilterEnum.Ignore });
        _mapPreviewTexture = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _mapPreviewFrame.AddChild(_mapPreviewTexture);
        _seatOverlay = new SeatMapOverlay { Name = "SeatMapOverlay" };
        _seatOverlay.CellHovered += cell => MapPreviewHovered?.Invoke(cell);
        _seatOverlay.CellClicked += cell => MapPreviewClicked?.Invoke(cell);
        _mapPreviewFrame.AddChild(_seatOverlay);
        mapCardBody.AddChild(_mapPreviewFrame);

        // 海图底部读数条：悬停出生座位 / 已选出生点说明。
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

        // ① 战场地图：4 张精选地貌卡（2 列网格；每卡含主题配色条 + 中文名 + 特性短句 + 争夺点）。
        content.AddChild(Ui.Heading("战场地图"));
        var themeGrid = new GridContainer
        {
            Columns = 2,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        themeGrid.AddThemeConstantOverride("h_separation", 6);
        themeGrid.AddThemeConstantOverride("v_separation", 6);
        foreach (MapThemeInfo theme in MapCatalog.ListFeaturedThemes())
        {
            TerrainPalette palette = TerrainPalette.ForTheme(theme.ThemeId);
            Button card = Ui.Action(string.Empty);
            card.CustomMinimumSize = new Vector2(0f, 84f);
            card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            card.TooltipText = $"{theme.DisplayName}\n{theme.Trait}\n争夺点：{theme.ContestPoint}";

            var cardBody = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            cardBody.AddThemeConstantOverride("separation", 2);

            var swatchRow = new HBoxContainer
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                CustomMinimumSize = new Vector2(0f, 5f),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            swatchRow.AddThemeConstantOverride("separation", 0);
            swatchRow.AddChild(ThemeSwatch(palette.GrassPatchA));
            swatchRow.AddChild(ThemeSwatch(palette.DeepWater));
            swatchRow.AddChild(ThemeSwatch(palette.IslandCliff));
            cardBody.AddChild(swatchRow);

            Label nameLabel = Ui.Text("○ " + theme.DisplayName, Ui.InfoText, UiTheme.BodyFontPx - 1);
            nameLabel.AddThemeFontOverride("font", Ui.ChineseBoldFont);
            cardBody.AddChild(nameLabel);

            Label traitLabel = Ui.Text(theme.Trait, Ui.MutedText, UiTheme.BodyFontPx - 4);
            traitLabel.AutowrapMode = TextServer.AutowrapMode.Arbitrary;
            cardBody.AddChild(traitLabel);

            Label contestLabel = Ui.Text($"争夺点：{theme.ContestPoint}", Ui.PanelBorder, UiTheme.BodyFontPx - 4);
            contestLabel.AutowrapMode = TextServer.AutowrapMode.Arbitrary;
            cardBody.AddChild(contestLabel);

            Ui.FillButton(card, cardBody);
            cardBody.OffsetLeft = 6f;
            cardBody.OffsetRight = -6f;
            cardBody.OffsetTop = 6f;
            cardBody.OffsetBottom = -6f;
            string themeId = theme.ThemeId;
            card.Pressed += () => MapThemePicked?.Invoke(themeId);
            _themeCards.Add((themeId, card, nameLabel));
            themeGrid.AddChild(card);
        }

        content.AddChild(themeGrid);

        // ② 战役规模：2×2 / 4×4 切换按钮 + 4 分区 vs 16 分区示意图 + 两行规格说明。
        content.AddChild(Ui.OrnateDivider(6f));
        content.AddChild(Ui.Heading("战役规模"));
        var scaleRow = new HBoxContainer();
        scaleRow.AddThemeConstantOverride("separation", 6);
        foreach (CampaignScale scale in MapSelectModel.ScaleOptions)
        {
            string caption = scale == CampaignScale.Compact2x2 ? "2×2 紧凑战役" : "4×4 大型战役";
            Button option = Ui.Action(caption);
            option.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            CampaignScale captured = scale;
            option.Pressed += () => MapScalePicked?.Invoke(captured);
            _scaleButtons.Add((scale, option));
            scaleRow.AddChild(option);
        }

        content.AddChild(scaleRow);

        var diagramRow = new HBoxContainer();
        diagramRow.AddThemeConstantOverride("separation", 6);
        _scaleDiagram2x2 = BuildScaleDiagram(CampaignScale.Compact2x2);
        _scaleDiagram4x4 = BuildScaleDiagram(CampaignScale.Large4x4);
        diagramRow.AddChild(_scaleDiagram2x2);
        diagramRow.AddChild(_scaleDiagram4x4);
        content.AddChild(diagramRow);

        _scaleDesc2x2 = Ui.Text("2×2 紧凑战役：4 大分区 · 2–4 人 · 标准局（快速局 15 回合）", Ui.InfoText, UiTheme.BodyFontPx - 4, wrap: true);
        _scaleDesc4x4 = Ui.Text("4×4 大型战役：16 分区 A1–D4 · 2–4 人长局 · 30 回合上限", Ui.MutedText, UiTheme.BodyFontPx - 4, wrap: true);
        content.AddChild(_scaleDesc2x2);
        content.AddChild(_scaleDesc4x4);

        // ③ 原有对局：人数（map-expand-25 D1：2 / 3 / 4，缺省 4）与 AI 难度（expert-lookahead D10：四档，缺省标准）。
        content.AddChild(Ui.OrnateDivider(6f));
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

        Button quickGame = Ui.Action("快速局 · 15 回合", 160);
        quickGame.TooltipText = "套用 2×2 紧凑战役（2 人），并在第 15 回合结束对局；保留当前主题与难度。";
        quickGame.Pressed += () => MapQuickGamePresetPicked?.Invoke();
        content.AddChild(quickGame);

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

    private static ColorRect ThemeSwatch(Color color) => new()
    {
        Color = color,
        CustomMinimumSize = new Vector2(0f, 5f),
        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        MouseFilter = Control.MouseFilterEnum.Ignore,
    };

    private static PanelContainer BuildScaleDiagram(CampaignScale scale)
    {
        int cols = CampaignScales.SectorCols(scale);
        int rows = CampaignScales.SectorRows(scale);
        bool large = scale == CampaignScale.Large4x4;

        var box = new PanelContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        ApplyDiagramHighlight(box, active: !large);

        var grid = new GridContainer
        {
            Columns = cols,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        grid.AddThemeConstantOverride("h_separation", large ? 2 : 3);
        grid.AddThemeConstantOverride("v_separation", large ? 2 : 3);

        for (int rowFromBottom = rows - 1; rowFromBottom >= 0; rowFromBottom--)
        {
            for (int col = 0; col < cols; col++)
            {
                bool central = large && col is 1 or 2 && rowFromBottom is 1 or 2;
                var cell = new PanelContainer
                {
                    CustomMinimumSize = new Vector2(0f, large ? 15f : 31f),
                    SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                };
                cell.AddThemeStyleboxOverride("panel", new StyleBoxFlat
                {
                    BgColor = central ? new Color(Ui.PanelTop, 0.28f) : new Color(0.14f, 0.17f, 0.22f, 0.85f),
                    BorderColor = central ? Ui.PanelTop : new Color(Ui.PanelTop, 0.40f),
                    BorderWidthLeft = 1,
                    BorderWidthTop = 1,
                    BorderWidthRight = 1,
                    BorderWidthBottom = 1,
                    CornerRadiusTopLeft = 2,
                    CornerRadiusTopRight = 2,
                    CornerRadiusBottomRight = 2,
                    CornerRadiusBottomLeft = 2,
                });
                Label label = Ui.Text(CampaignScales.SectorLabel(scale, col, rowFromBottom), central ? Ui.PanelTop : Ui.SecondaryText, large ? 9 : 12);
                label.AddThemeFontOverride("font", Ui.ChineseBoldFont);
                label.HorizontalAlignment = HorizontalAlignment.Center;
                label.VerticalAlignment = VerticalAlignment.Center;
                cell.AddChild(label);
                grid.AddChild(cell);
            }
        }

        box.AddChild(grid);
        return box;
    }

    private static void ApplyDiagramHighlight(PanelContainer? diagram, bool active)
    {
        if (diagram is null)
        {
            return;
        }

        var style = new StyleBoxFlat
        {
            BgColor = active ? new Color(0.12f, 0.15f, 0.20f, 0.92f) : new Color(0.14f, 0.16f, 0.20f, 0.52f),
            BorderColor = active ? Ui.PanelTop : new Color(Ui.PanelBorder, 0.45f),
            ContentMarginLeft = 4,
            ContentMarginRight = 4,
            ContentMarginTop = 4,
            ContentMarginBottom = 4,
        };
        style.SetBorderWidthAll(active ? 2 : 1);
        style.SetCornerRadiusAll(4);
        diagram.AddThemeStyleboxOverride("panel", style);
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
