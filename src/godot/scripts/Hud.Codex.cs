using System;
using System.Collections.Generic;
using Godot;
using Siege.Presentation.Recruit;
using Siege.Presentation.Style;
using Siege.Presentation.Text;

namespace Siege.Godot;

/// <summary>
/// 玩法说明与图鉴覆盖面板：主标题页、选图页顶栏与对局内菜单均可打开。
/// 包含五页：核心规则 / 经典单位 / 新玩法图鉴 / 信物图鉴 / 地形与高度（统一绘本卡通色块）。
/// </summary>
public sealed partial class Hud
{
    private static readonly string[] CodexTabTitles = ["核心规则", "经典单位", "新玩法图鉴", "信物图鉴", "地形与高度"];

    private Control? _codexRoot;
    private PanelContainer? _codexPanel;
    private readonly List<Button> _codexTabButtons = [];
    private readonly List<VBoxContainer> _codexTabPages = [];
    private int _codexTab;

    /// <summary>点图鉴「关闭」。</summary>
    public event Action? CodexClosePressed;

    /// <summary>图鉴页此刻是否显示。</summary>
    public bool CodexOpen => _codexRoot is { Visible: true };

    /// <summary>图鉴面板在屏幕上的矩形。</summary>
    public Rect2 CodexRect => _codexPanel?.GetGlobalRect() ?? default;

    /// <summary>打开图鉴页并切换到指定标签页（默认第 0 页「核心规则」）。</summary>
    public void ShowCodex(int initialTab = 0)
    {
        if (_codexRoot is null)
        {
            BuildCodex();
        }

        MoveChild(_codexRoot!, GetChildCount() - 1);
        _codexRoot!.Visible = true;
        SelectCodexTab(initialTab);
    }

    /// <summary>关闭图鉴页。</summary>
    public void HideCodex()
    {
        if (_codexRoot is not null)
        {
            _codexRoot.Visible = false;
        }
    }

    private void SelectCodexTab(int index)
    {
        _codexTab = Math.Clamp(index, 0, CodexTabTitles.Length - 1);
        for (int i = 0; i < _codexTabButtons.Count; i++)
        {
            Ui.Selected(_codexTabButtons[i], i == _codexTab);
        }

        for (int i = 0; i < _codexTabPages.Count; i++)
        {
            _codexTabPages[i].Visible = i == _codexTab;
        }
    }

    private void BuildCodex()
    {
        _codexRoot = new Control
        {
            Name = "Codex",
            MouseFilter = Control.MouseFilterEnum.Stop,
            Theme = Ui.BuildTheme(),
            Visible = false,
        };
        _codexRoot.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_codexRoot);

        var dim = new ColorRect { Color = new Color(0.10f, 0.08f, 0.07f, 0.58f), MouseFilter = Control.MouseFilterEnum.Ignore };
        dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _codexRoot.AddChild(dim);

        (PanelContainer panel, VBoxContainer body) = Ui.Panel(PanelTier.Primary, UiTheme.Space5, UiTheme.Space2);
        panel.AnchorLeft = 0.5f;
        panel.AnchorRight = 0.5f;
        panel.AnchorTop = 0f;
        panel.AnchorBottom = 1f;
        panel.OffsetLeft = -430f;
        panel.OffsetRight = 430f;
        panel.OffsetTop = 28f;
        panel.OffsetBottom = -28f;
        _codexRoot.AddChild(panel);
        _codexPanel = panel;

        // 顶栏（深板岩木）。
        (PanelContainer titleBar, VBoxContainer titleBody) = Ui.Panel(PanelTier.Secondary, UiTheme.Space3, UiTheme.Space1);
        Label title = Ui.Text("玩法说明与图鉴", Ui.PanelTop, UiTheme.Title);
        title.AddThemeFontOverride("font", Ui.ChineseBoldFont);
        titleBody.AddChild(title);
        titleBody.AddChild(Ui.Text("核心规则 · 经典十单位 · 新玩法八单位与多子联动 · 五种信物 · 地表高程", Ui.SecondaryMutedText, UiTheme.Caption));
        body.AddChild(titleBar);

        // 标签栏。
        var tabBar = new HBoxContainer();
        tabBar.AddThemeConstantOverride("separation", 6);
        for (int i = 0; i < CodexTabTitles.Length; i++)
        {
            int idx = i;
            Button tab = Ui.Action(CodexTabTitles[i]);
            tab.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            tab.Pressed += () => SelectCodexTab(idx);
            _codexTabButtons.Add(tab);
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
        var host = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        host.AddThemeConstantOverride("separation", UiTheme.Space2);
        scroll.AddChild(host);

        BuildCodexRulesTab(host);
        BuildCodexUnitsTab(host);
        BuildCodexSimulTab(host);
        BuildCodexRelicsTab(host);
        BuildCodexTerrainTab(host);

        // 底栏。
        body.AddChild(Ui.OrnateDivider(6f));
        var footer = new HBoxContainer();
        footer.AddThemeConstantOverride("separation", UiTheme.Space2);
        Label tip = Ui.Text("提示：对局中按数字键 1–4 可随时查看盘面、势力、信物与顺序四层叠加信息。", Ui.MutedText, UiTheme.Caption, wrap: true);
        tip.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        tip.VerticalAlignment = VerticalAlignment.Center;
        footer.AddChild(tip);
        Button close = Ui.Action("关闭", 128);
        Ui.Primary(close);
        close.Pressed += () => CodexClosePressed?.Invoke();
        footer.AddChild(close);
        body.AddChild(footer);
    }

    private VBoxContainer NewCodexPage(VBoxContainer host)
    {
        var page = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Visible = false };
        page.AddThemeConstantOverride("separation", UiTheme.Space2);
        host.AddChild(page);
        _codexTabPages.Add(page);
        return page;
    }

    private void BuildCodexRulesTab(VBoxContainer host)
    {
        VBoxContainer page = NewCodexPage(host);
        var grid = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 10);
        grid.AddThemeConstantOverride("v_separation", 10);
        page.AddChild(grid);

        foreach (CodexSection section in CodexCatalog.CoreRules)
        {
            (PanelContainer card, VBoxContainer body) = Ui.Panel(PanelTier.Card, UiTheme.Space3, UiTheme.Space1);
            card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;

            var top = new HBoxContainer();
            top.AddThemeConstantOverride("separation", 8);
            Label title = Ui.Text(section.Title, Ui.PanelBorder, UiTheme.BodyFontPx + 1);
            title.AddThemeFontOverride("font", Ui.ChineseBoldFont);
            title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            top.AddChild(title);

            (PanelContainer badge, VBoxContainer badgeBody) = Ui.Panel(PanelTier.Secondary, UiTheme.Space1, UiTheme.Space0);
            badgeBody.AddChild(Ui.Text(section.Badge, Ui.PanelTop, UiTheme.Caption));
            top.AddChild(badge);
            body.AddChild(top);

            body.AddChild(Ui.Text(section.Summary, Ui.InfoText, UiTheme.Small, wrap: true));
            body.AddChild(Ui.OrnateDivider(4f));
            foreach (string bullet in section.Bullets)
            {
                body.AddChild(Ui.Text("• " + bullet, Ui.MutedText, UiTheme.Caption, wrap: true));
            }

            grid.AddChild(card);
        }
    }

    private void BuildCodexUnitsTab(VBoxContainer host)
    {
        VBoxContainer page = NewCodexPage(host);
        var grid = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 10);
        grid.AddThemeConstantOverride("v_separation", 8);
        page.AddChild(grid);

        foreach (CodexUnitEntry unit in CodexCatalog.Units)
        {
            (PanelContainer card, VBoxContainer cardBody) = Ui.Panel(PanelTier.Card, UiTheme.Space3, UiTheme.Space0);
            card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 10);
            row.AddChild(PieceIcon.Portrait(unit.Type, 60f, framed: true));

            var info = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
            info.AddThemeConstantOverride("separation", 3);
            var titleRow = new HBoxContainer();
            titleRow.AddThemeConstantOverride("separation", 8);
            Label name = Ui.Text(unit.Name, Ui.InfoText, UiTheme.BodyFontPx + 1);
            name.AddThemeFontOverride("font", Ui.ChineseBoldFont);
            name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            titleRow.AddChild(name);

            (PanelContainer tag, VBoxContainer tagBody) = Ui.Panel(PanelTier.Secondary, UiTheme.Space1, UiTheme.Space0);
            tagBody.AddChild(Ui.Text(unit.RoleTag, Ui.SecondaryText, UiTheme.Caption));
            titleRow.AddChild(tag);
            info.AddChild(titleRow);

            info.AddChild(Ui.Text(unit.Effect, Ui.MutedText, UiTheme.Caption, wrap: true));
            row.AddChild(info);
            cardBody.AddChild(row);
            grid.AddChild(card);
        }
    }

    private void BuildCodexSimulTab(VBoxContainer host)
    {
        VBoxContainer page = NewCodexPage(host);
        Label unitsHead = Ui.Heading("新玩法专属 8 单位与建筑（四档品质）");
        page.AddChild(unitsHead);

        var unitGrid = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        unitGrid.AddThemeConstantOverride("h_separation", 10);
        unitGrid.AddThemeConstantOverride("v_separation", 8);
        page.AddChild(unitGrid);

        foreach (CodexSimulUnitEntry unit in CodexCatalog.SimulUnits)
        {
            CardQualityStyle q = CardQualityStyles.For(unit.Quality);
            (PanelContainer card, VBoxContainer cardBody) = Ui.Panel(PanelTier.Card, UiTheme.Space3, UiTheme.Space0);
            card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 10);
            row.AddChild(PieceIcon.Portrait(unit.CarrierType, 60f, framed: true));

            var info = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
            info.AddThemeConstantOverride("separation", 3);
            var titleRow = new HBoxContainer();
            titleRow.AddThemeConstantOverride("separation", 6);
            Label name = Ui.Text(unit.Name, Ui.InfoText, UiTheme.BodyFontPx + 1);
            name.AddThemeFontOverride("font", Ui.ChineseBoldFont);
            name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            titleRow.AddChild(name);

            var qBadge = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            var qStyle = new StyleBoxFlat
            {
                BgColor = Color.FromHtml(q.BadgeBgHex),
                ContentMarginLeft = 6,
                ContentMarginRight = 6,
                ContentMarginTop = 1,
                ContentMarginBottom = 1,
            };
            qStyle.SetCornerRadiusAll(4);
            qBadge.AddThemeStyleboxOverride("panel", qStyle);
            qBadge.AddChild(Ui.Text(q.Name, Color.FromHtml(q.BadgeFgHex), UiTheme.Caption));
            titleRow.AddChild(qBadge);

            (PanelContainer tag, VBoxContainer tagBody) = Ui.Panel(PanelTier.Secondary, UiTheme.Space1, UiTheme.Space0);
            tagBody.AddChild(Ui.Text($"{unit.KindTag} · {unit.RoleTag}", Ui.SecondaryText, UiTheme.Caption));
            titleRow.AddChild(tag);
            info.AddChild(titleRow);

            info.AddChild(Ui.Text(unit.StatsTag, Ui.Accent, UiTheme.Caption));
            info.AddChild(Ui.Text(unit.Effect, Ui.MutedText, UiTheme.Caption, wrap: true));
            row.AddChild(info);
            cardBody.AddChild(row);
            unitGrid.AddChild(card);
        }

        page.AddChild(Ui.OrnateDivider(6f));
        page.AddChild(Ui.Heading("四大类多子地图效果与自动永久改地"));
        var synGrid = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        synGrid.AddThemeConstantOverride("h_separation", 10);
        synGrid.AddThemeConstantOverride("v_separation", 8);
        page.AddChild(synGrid);

        foreach (CodexSimulSynergyEntry entry in CodexCatalog.SimulSynergies)
        {
            (PanelContainer card, VBoxContainer body) = Ui.Panel(PanelTier.Card, UiTheme.Space3, UiTheme.Space1);
            card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            var top = new HBoxContainer();
            top.AddThemeConstantOverride("separation", 6);
            Label name = Ui.Text(entry.Name, Ui.InfoText, UiTheme.BodyFontPx);
            name.AddThemeFontOverride("font", Ui.ChineseBoldFont);
            name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            top.AddChild(name);

            (PanelContainer catPill, VBoxContainer catBody) = Ui.Panel(PanelTier.Secondary, UiTheme.Space1, UiTheme.Space0);
            catBody.AddChild(Ui.Text(entry.Category, Ui.PanelTop, UiTheme.Caption));
            top.AddChild(catPill);
            body.AddChild(top);
            body.AddChild(Ui.Text($"触发：{entry.Trigger}", Ui.InfoText, UiTheme.Caption, wrap: true));
            body.AddChild(Ui.Text(entry.Effect, Ui.MutedText, UiTheme.Caption, wrap: true));
            synGrid.AddChild(card);
        }
    }

    private void BuildCodexRelicsTab(VBoxContainer host)
    {
        VBoxContainer page = NewCodexPage(host);
        var grid = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 10);
        grid.AddThemeConstantOverride("v_separation", 8);
        page.AddChild(grid);

        foreach (CodexRelicEntry relic in CodexCatalog.Relics)
        {
            (PanelContainer card, VBoxContainer body) = Ui.Panel(PanelTier.Card, UiTheme.Space3, UiTheme.Space1);
            card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            var top = new HBoxContainer();
            top.AddThemeConstantOverride("separation", 8);
            Label name = Ui.Text(relic.Name, Ui.InfoText, UiTheme.BodyFontPx + 1);
            name.AddThemeFontOverride("font", Ui.ChineseBoldFont);
            name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            top.AddChild(name);

            (PanelContainer tierPill, VBoxContainer tierBody) = Ui.Panel(PanelTier.Secondary, UiTheme.Space1, UiTheme.Space0);
            tierBody.AddChild(Ui.Text(relic.IsRare ? "稀有信物" : "普通信物", relic.IsRare ? Ui.PanelTop : Ui.SecondaryText, UiTheme.Caption));
            top.AddChild(tierPill);
            body.AddChild(top);
            body.AddChild(Ui.Text(relic.Effect, Ui.MutedText, UiTheme.Small, wrap: true));
            grid.AddChild(card);
        }

        (PanelContainer noteCard, VBoxContainer noteBody) = Ui.Panel(PanelTier.Secondary, UiTheme.Space3, UiTheme.Space1);
        Label noteTitle = Ui.Text("遗址探索与带出提示", Ui.PanelTop, UiTheme.BodyFontPx);
        noteTitle.AddThemeFontOverride("font", Ui.ChineseBoldFont);
        noteBody.AddChild(noteTitle);
        noteBody.AddChild(Ui.Text("• 海图上仅标出普通遗址圆点与稀有遗址大体区域，进图占住信物格即可挂装激活。", Ui.SecondaryText, UiTheme.Caption, wrap: true));
        noteBody.AddChild(Ui.Text("• 开局前可用补给点从档案库兑换并带入信物；投保后的信物即使失利也可带回档案。", Ui.SecondaryText, UiTheme.Caption, wrap: true));
        page.AddChild(noteCard);
    }

    private void BuildCodexTerrainTab(VBoxContainer host)
    {
        VBoxContainer page = NewCodexPage(host);
        var grid = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 10);
        grid.AddThemeConstantOverride("v_separation", 8);
        page.AddChild(grid);

        foreach (CodexSurfaceEntry entry in CodexCatalog.Surfaces)
        {
            (PanelContainer card, VBoxContainer body) = Ui.Panel(PanelTier.Card, UiTheme.Space3, UiTheme.Space1);
            card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            var top = new HBoxContainer();
            top.AddThemeConstantOverride("separation", 8);

            var swatch = new PanelContainer
            {
                CustomMinimumSize = new Vector2(22f, 22f),
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            swatch.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = BoardView.CartographyColorOf(entry.Surface),
                BorderColor = Ui.Ink,
                BorderWidthLeft = 2,
                BorderWidthTop = 2,
                BorderWidthRight = 2,
                BorderWidthBottom = 2,
                CornerRadiusTopLeft = 4,
                CornerRadiusTopRight = 4,
                CornerRadiusBottomRight = 4,
                CornerRadiusBottomLeft = 4,
            });
            top.AddChild(swatch);

            Label name = Ui.Text(entry.Name, Ui.InfoText, UiTheme.BodyFontPx);
            name.AddThemeFontOverride("font", Ui.ChineseBoldFont);
            name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            name.VerticalAlignment = VerticalAlignment.Center;
            top.AddChild(name);

            (PanelContainer modPill, VBoxContainer modBody) = Ui.Panel(PanelTier.Secondary, UiTheme.Space1, UiTheme.Space0);
            modBody.AddChild(Ui.Text(entry.Modifier, Ui.PanelTop, UiTheme.Caption));
            top.AddChild(modPill);
            body.AddChild(top);
            body.AddChild(Ui.Text(entry.Rule, Ui.MutedText, UiTheme.Caption, wrap: true));
            grid.AddChild(card);
        }

        page.AddChild(Ui.OrnateDivider(4f));
        var heightRow = new HBoxContainer();
        heightRow.AddThemeConstantOverride("separation", 10);
        foreach (CodexHeightEntry height in CodexCatalog.Heights)
        {
            (PanelContainer hCard, VBoxContainer hBody) = Ui.Panel(PanelTier.Card, UiTheme.Space3, UiTheme.Space0);
            hCard.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            Label hLabel = Ui.Text(height.Summary, Ui.InfoText, UiTheme.Small);
            hLabel.AddThemeFontOverride("font", Ui.ChineseBoldFont);
            hLabel.HorizontalAlignment = HorizontalAlignment.Center;
            hBody.AddChild(hLabel);
            heightRow.AddChild(hCard);
        }

        page.AddChild(heightRow);
    }
}
