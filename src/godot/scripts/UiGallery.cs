using System;
using System.IO;
using Godot;
using Siege.Core.Board;
using Siege.Presentation.Recruit;
using Siege.Presentation.Style;
using Siege.Presentation.Text;

namespace Siege.Godot;

/// <summary>
/// HUD 样式总览页（v2 设计系统自证）：<c>--ui-gallery=&lt;PNG 路径&gt;</c> 时不建局，
/// 展示双材质五级面板、9-Slice 纹理、四档按钮、输入/下拉/滑条/进度条/滚动条/Tooltip、
/// 征召卡品质色板、四方纹章与浅底墨色对比、以及十兵种 3D 烘焙立绘与手绘矢量矩阵，截图后退出。
/// </summary>
public sealed partial class UiGallery : CanvasLayer
{
    private static readonly ButtonState[] States = [ButtonState.Normal, ButtonState.Hover, ButtonState.Pressed, ButtonState.Disabled, ButtonState.Focus];
    private static readonly ButtonKind[] Kinds = [ButtonKind.Default, ButtonKind.Primary, ButtonKind.Danger];

    private const int SampleWidth = 84;
    private readonly string _path;
    private Theme _theme = null!;
    private int _frame;
    private bool _pending;

    public UiGallery(string path)
    {
        _path = path;
    }

    /// <inheritdoc/>
    public override void _Ready()
    {
        _theme = Ui.BuildTheme();
        var root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, Theme = _theme };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);

        // 柔和绘本桌面底色，烘托羊皮纸与深板岩木双材质对比
        var desk = new ColorRect { Color = new Color(0.58f, 0.67f, 0.72f, 1f), MouseFilter = Control.MouseFilterEnum.Ignore };
        desk.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(desk);

        var outerVBox = new VBoxContainer();
        outerVBox.AddThemeConstantOverride("separation", UiTheme.Space3);
        Ui.Anchor(outerVBox, 0f, 0f, 18f, 14f, 1582f, 886f);
        root.AddChild(outerVBox);

        // 顶部深板岩木标题条
        (PanelContainer header, VBoxContainer headerBody) = Ui.Panel(PanelTier.Secondary, UiTheme.Space3, UiTheme.Space1);
        var titleRow = new HBoxContainer();
        titleRow.AddThemeConstantOverride("separation", UiTheme.Space5);
        Label title = Ui.TextOnDark("《围杀 Siege》v2 手绘羊皮纸 × 深板岩木 UI 设计系统总览（--ui-gallery）", UiTheme.Banner);
        title.AddThemeColorOverride("font_color", Ui.PanelTop);
        titleRow.AddChild(title);
        titleRow.AddChild(Ui.TextOnDark("9-Slice 手绘纹理 · 5 级面板 · 全控件主题 · 3D 棋子烘焙立绘与双层墨线图标", UiTheme.Caption, muted: true));
        headerBody.AddChild(titleRow);
        outerVBox.AddChild(header);

        // 双栏主展示区（适配 1600×900 无溢出）
        var columns = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        columns.AddThemeConstantOverride("separation", UiTheme.Space4);
        outerVBox.AddChild(columns);

        (PanelContainer leftPanel, VBoxContainer leftBody) = Ui.Panel(PanelTier.Primary, UiTheme.Space4, UiTheme.Space3);
        leftPanel.CustomMinimumSize = new Vector2(856f, 0f);
        leftPanel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        leftBody.AddChild(Section("一、五级面板与木雕信物槽（双材质对比）"));
        leftBody.AddChild(Panels());
        leftBody.AddChild(Ui.OrnateDivider(8f));
        leftBody.AddChild(Section("二、按钮矩阵：三种语义 × 五种状态 + 真按钮对照"));
        leftBody.AddChild(ButtonGrid());
        leftBody.AddChild(Ui.OrnateDivider(8f));
        leftBody.AddChild(Section("三、基础控件：切换 · 输入 · 下拉 · 滑条 · 进度条 · 滚动条 · 悬浮卡"));
        leftBody.AddChild(ControlsShowcase());
        columns.AddChild(leftPanel);

        (PanelContainer rightPanel, VBoxContainer rightBody) = Ui.Panel(PanelTier.Primary, UiTheme.Space4, UiTheme.Space3);
        rightPanel.CustomMinimumSize = new Vector2(680f, 0f);
        rightPanel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        rightBody.AddChild(Section("四、盲盒卡牌四档品质徽章（暖纸火漆色板）"));
        rightBody.AddChild(CardQualitiesRow());
        rightBody.AddChild(Ui.OrnateDivider(8f));
        rightBody.AddChild(Section("五、四方黄铜纹章 & 浅底高对比阵营墨色"));
        rightBody.AddChild(FactionStrip());
        rightBody.AddChild(Ui.OrnateDivider(8f));
        rightBody.AddChild(Section("六、十兵种 3D 烘焙立绘 + 手绘双层墨线图标矩阵"));
        rightBody.AddChild(PieceMatrix());
        rightBody.AddChild(Ui.OrnateDivider(8f));
        rightBody.AddChild(Section("七、字号阶梯与次要墨色"));
        rightBody.AddChild(FontLadder());
        columns.AddChild(rightPanel);

        GD.Print($"[ui-gallery] 面板 {Enum.GetValues<PanelTier>().Length} 级，按钮样例 {Kinds.Length * States.Length} 个，十兵种立绘与图标全部就绪，字号 {UiTheme.FontLadder.Length} 级");
    }

    private static Label Section(string title)
    {
        Label l = Ui.Text(title, Ui.PanelBorder, UiTheme.Title);
        l.AddThemeFontOverride("font", Ui.ChineseBoldFont);
        return l;
    }

    private static VBoxContainer Panels()
    {
        var wrap = new VBoxContainer();
        wrap.AddThemeConstantOverride("separation", UiTheme.Space2);

        var row1 = new HBoxContainer();
        row1.AddThemeConstantOverride("separation", UiTheme.Space3);

        (PanelContainer p1, VBoxContainer b1) = Ui.Panel(PanelTier.Primary, UiTheme.Space3, UiTheme.Space1);
        p1.CustomMinimumSize = new Vector2(180f, 0f);
        b1.AddChild(Ui.Heading("Primary 羊皮纸"));
        b1.AddChild(Ui.Text("深咖墨正文可读", null, UiTheme.Caption));
        row1.AddChild(p1);

        (PanelContainer p2, VBoxContainer b2) = Ui.Panel(PanelTier.Secondary, UiTheme.Space3, UiTheme.Space1);
        p2.CustomMinimumSize = new Vector2(188f, 0f);
        b2.AddChild(Ui.HeadingOnDark("Secondary 深板岩木"));
        b2.AddChild(Ui.TextOnDark("黄铜框 × 浅奶油字", UiTheme.Caption));
        row1.AddChild(p2);

        (PanelContainer p3, VBoxContainer b3) = Ui.Panel(PanelTier.Card, UiTheme.Space3, UiTheme.Space1);
        p3.CustomMinimumSize = new Vector2(120f, 0f);
        b3.AddChild(Ui.Heading("Card 牌面"));
        b3.AddChild(Ui.Text("浅纸黑字", null, UiTheme.Caption));
        row1.AddChild(p3);

        (PanelContainer p4, VBoxContainer b4) = Ui.CardBackPanel(UiTheme.Space1);
        p4.CustomMinimumSize = new Vector2(114f, 0f);
        var cardBackRow = new HBoxContainer();
        cardBackRow.AddThemeConstantOverride("separation", UiTheme.Space2);
        if (Ui.LoadUiTexture("card_wax_seal.png") is { } sealTex)
        {
            cardBackRow.AddChild(new TextureRect
            {
                Texture = sealTex,
                CustomMinimumSize = new Vector2(28f, 28f),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            });
        }
        var cardBackText = new VBoxContainer();
        cardBackText.AddThemeConstantOverride("separation", 0);
        cardBackText.AddChild(Ui.HeadingOnDark("盲盒卡背"));
        cardBackText.AddChild(Ui.TextOnDark("火漆木雕", UiTheme.Caption));
        cardBackRow.AddChild(cardBackText);
        b4.AddChild(cardBackRow);
        row1.AddChild(p4);

        foreach ((string label, bool safe, bool temp) in new[] { ("常规槽", false, false), ("安全锁", true, false), ("临时槽", false, true) })
        {
            (PanelContainer slot, VBoxContainer sb) = Ui.WoodSlotPanel(safe, temp, UiTheme.Space0);
            slot.CustomMinimumSize = new Vector2(68f, 54f);
            sb.Alignment = BoxContainer.AlignmentMode.Center;
            sb.AddChild(Ui.TextOnDark(label, UiTheme.Caption));
            row1.AddChild(slot);
        }

        wrap.AddChild(row1);

        var row2 = new HBoxContainer();
        row2.AddThemeConstantOverride("separation", UiTheme.Space3);
        (PanelContainer hPanel, VBoxContainer hBody) = Ui.Panel(PanelTier.Hint, UiTheme.Space3, UiTheme.Space0);
        hBody.AddChild(Ui.TextOnDark("Hint 提示条 · 深木柔边压在地图草地上仍高对比可读", UiTheme.Caption));
        row2.AddChild(hPanel);
        Label banner = Ui.HintBanner("铁方落 3 子，提 2 子", Ui.SecondaryText);
        banner.AddThemeFontSizeOverride("font_size", UiTheme.Title);
        row2.AddChild(banner);
        wrap.AddChild(row2);
        return wrap;
    }

    private GridContainer ButtonGrid()
    {
        var grid = new GridContainer { Columns = 1 + States.Length + 2 };
        grid.AddThemeConstantOverride("h_separation", UiTheme.Space2);
        grid.AddThemeConstantOverride("v_separation", UiTheme.Space2);

        grid.AddChild(Ui.Text(string.Empty));
        foreach (ButtonState state in States)
        {
            grid.AddChild(Ui.Text(StateName(state), Ui.MutedText, UiTheme.Caption));
        }

        grid.AddChild(Ui.Text("真按钮·常态", Ui.MutedText, UiTheme.Caption));
        grid.AddChild(Ui.Text("真按钮·禁用", Ui.MutedText, UiTheme.Caption));

        foreach (ButtonKind kind in Kinds)
        {
            grid.AddChild(Ui.Text(KindName(kind), Ui.InfoText, UiTheme.Caption));
            string type = Ui.ButtonTypeOf(kind);
            foreach (ButtonState state in States)
            {
                grid.AddChild(Sample(type, state, KindName(kind)));
            }

            grid.AddChild(Ui.Action(KindName(kind), kind, SampleWidth));
            Button disabled = Ui.Action(KindName(kind), kind, SampleWidth);
            disabled.Disabled = true;
            grid.AddChild(disabled);
        }

        return grid;
    }

    private Control Sample(string type, ButtonState state, string text)
    {
        StyleBox[] boxes = state == ButtonState.Focus
            ? [_theme.GetStylebox(Ui.StyleboxNameOf(ButtonState.Normal), type), _theme.GetStylebox(Ui.StyleboxNameOf(ButtonState.Focus), type)]
            : [_theme.GetStylebox(Ui.StyleboxNameOf(state), type)];
        var sample = new StyleSample(boxes)
        {
            CustomMinimumSize = new Vector2(SampleWidth, UiTheme.ButtonHeightPx),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        Label label = Ui.Text(text, _theme.GetColor(Ui.FontColorNameOf(state), type), _theme.GetFontSize(Ui.FontSizeItem, Ui.ButtonType));
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.VerticalAlignment = VerticalAlignment.Center;
        label.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        sample.AddChild(label);
        return sample;
    }

    private VBoxContainer ControlsShowcase()
    {
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", UiTheme.Space3);

        var row1 = new HBoxContainer();
        row1.AddThemeConstantOverride("separation", UiTheme.Space3);
        row1.AddChild(Ui.Toggle("● 已选中", true, 98));
        row1.AddChild(Ui.Toggle("○ 未选中", false, 98));
        var edit = new LineEdit { Text = "12345", CustomMinimumSize = new Vector2(105f, UiTheme.ButtonHeightPx) };
        Ui.Field(edit);
        row1.AddChild(edit);
        row1.AddChild(new LineEdit { Text = "只读域", Editable = false, CustomMinimumSize = new Vector2(96f, UiTheme.ButtonHeightPx) });
        var options = new OptionButton { CustomMinimumSize = new Vector2(110f, UiTheme.ButtonHeightPx) };
        Ui.Field(options);
        options.AddItem("普通子");
        options.AddItem("堡垒子");
        row1.AddChild(options);
        col.AddChild(row1);

        var row2 = new HBoxContainer();
        row2.AddThemeConstantOverride("separation", UiTheme.Space4);

        var sliderBox = new VBoxContainer { CustomMinimumSize = new Vector2(168f, 0f) };
        sliderBox.AddThemeConstantOverride("separation", UiTheme.Space1);
        sliderBox.AddChild(Ui.Text("音量 HSlider（65%）", Ui.MutedText, UiTheme.Caption));
        var slider = new HSlider { MinValue = 0, MaxValue = 100, Value = 65, CustomMinimumSize = new Vector2(158f, 22f) };
        sliderBox.AddChild(slider);
        row2.AddChild(sliderBox);

        var progBox = new VBoxContainer { CustomMinimumSize = new Vector2(168f, 0f) };
        progBox.AddThemeConstantOverride("separation", UiTheme.Space1);
        progBox.AddChild(Ui.Text("进度条 ProgressBar", Ui.MutedText, UiTheme.Caption));
        var progress = new ProgressBar { MinValue = 0, MaxValue = 100, Value = 72, CustomMinimumSize = new Vector2(158f, 22f) };
        progBox.AddChild(progress);
        row2.AddChild(progBox);

        // 滚动条展示（固定高度 ScrollContainer 强制显示 VScrollBar）
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(168f, 68f) };
        scroll.VerticalScrollMode = ScrollContainer.ScrollMode.ShowAlways;
        var scrollContent = new VBoxContainer();
        for (int i = 1; i <= 6; i++)
        {
            scrollContent.AddChild(Ui.Text($"战报条 #{i}：占领 C4", Ui.InfoText, UiTheme.Caption));
        }
        scroll.AddChild(scrollContent);
        row2.AddChild(scroll);

        // TooltipPanel 样式盒示例
        var tipPanel = new PanelContainer { ThemeTypeVariation = "TooltipPanel", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        tipPanel.AddThemeStyleboxOverride("panel", _theme.GetStylebox("panel", "TooltipPanel"));
        Label tipLabel = Ui.Text("Tooltip：悬停提示条样式", _theme.GetColor("font_color", "TooltipLabel"), _theme.GetFontSize(Ui.FontSizeItem, "TooltipLabel"));
        tipPanel.AddChild(tipLabel);
        row2.AddChild(tipPanel);

        col.AddChild(row2);
        return col;
    }

    private static HBoxContainer CardQualitiesRow()
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", UiTheme.Space3);
        foreach (CardQualityTier tier in Enum.GetValues<CardQualityTier>())
        {
            CardQualityStyle q = CardQualityStyles.For(tier);
            (PanelContainer card, VBoxContainer body) = Ui.Panel(PanelTier.Card, UiTheme.Space2, UiTheme.Space1);
            card.CustomMinimumSize = new Vector2(148f, 0f);
            var rim = Ui.Bar(Color.FromHtml(q.BorderHex), 0f, 4f);
            body.AddChild(rim);

            var top = new HBoxContainer();
            top.AddThemeConstantOverride("separation", UiTheme.Space2);
            var badge = new PanelContainer();
            var badgeBox = new StyleBoxFlat { BgColor = Color.FromHtml(q.BadgeBgHex) };
            badgeBox.SetCornerRadiusAll(4);
            badgeBox.ContentMarginLeft = 6;
            badgeBox.ContentMarginRight = 6;
            badgeBox.ContentMarginTop = 2;
            badgeBox.ContentMarginBottom = 2;
            badge.AddThemeStyleboxOverride("panel", badgeBox);
            badge.AddChild(Ui.Text(q.Name, Color.FromHtml(q.BadgeFgHex), UiTheme.Caption));
            top.AddChild(badge);
            top.AddChild(Ui.Text($"峰值 {q.ScalePeakPermille / 10}%", Ui.MutedText, UiTheme.Caption));
            body.AddChild(top);
            row.AddChild(card);
        }

        return row;
    }

    private static HBoxContainer FactionStrip()
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", UiTheme.Space4);
        for (int p = 0; p < 4; p++)
        {
            var pid = new PlayerId(p);
            FactionStyle style = FactionTable.For(pid);
            var cell = new HBoxContainer();
            cell.AddThemeConstantOverride("separation", UiTheme.Space2);
            var emblem = new EmblemIcon { CustomMinimumSize = new Vector2(34f, 34f), MouseFilter = Control.MouseFilterEnum.Ignore };
            emblem.Set(style.Emblem, Visuals.ToColor(style.Primary));
            cell.AddChild(emblem);
            var textCol = new VBoxContainer();
            textCol.AddThemeConstantOverride("separation", 0);
            Label name = Ui.Text(style.Name, Ui.FactionInk(pid), UiTheme.Body);
            name.AddThemeFontOverride("font", Ui.ChineseBoldFont);
            textCol.AddChild(name);
            textCol.AddChild(Ui.Text("军势 +12", Ui.FactionInk(pid), UiTheme.Caption));
            cell.AddChild(textCol);
            row.AddChild(cell);
        }

        return row;
    }

    private static GridContainer PieceMatrix()
    {
        var grid = new GridContainer { Columns = 5 };
        grid.AddThemeConstantOverride("h_separation", UiTheme.Space3);
        grid.AddThemeConstantOverride("v_separation", UiTheme.Space2);

        foreach (PieceType type in Enum.GetValues<PieceType>())
        {
            var cell = new VBoxContainer { CustomMinimumSize = new Vector2(118f, 0f) };
            cell.AddThemeConstantOverride("separation", 2);
            var top = new HBoxContainer();
            top.AddThemeConstantOverride("separation", UiTheme.Space2);
            top.AddChild(PieceIcon.Portrait(type, 46f, framed: true));
            var labelCol = new VBoxContainer();
            labelCol.AddThemeConstantOverride("separation", 2);
            labelCol.AddChild(PieceIcon.CreateVector(type, Ui.InfoText, 20f));
            labelCol.AddChild(Ui.Text(Labels.Piece(type), Ui.InfoText, UiTheme.Caption));
            top.AddChild(labelCol);
            cell.AddChild(top);
            grid.AddChild(cell);
        }

        return grid;
    }

    private static VBoxContainer FontLadder()
    {
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", UiTheme.Space1);
        (string Name, int Size)[] ladder =
        [
            ("注释 Caption", UiTheme.Caption),
            ("按钮 Small", UiTheme.Small),
            ("正文 Body", UiTheme.Body),
            ("标题 Title", UiTheme.Title),
            ("横幅 Banner", UiTheme.Banner),
        ];
        foreach ((string name, int size) in ladder)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", UiTheme.Space4);
            row.AddChild(Ui.Text($"{size} px · {name} · 第 3 轮 1,024", Ui.InfoText, size));
            if (size == UiTheme.Caption)
            {
                row.AddChild(Ui.Text("（MutedText 720‰ 次要说明）", Ui.MutedText, size));
            }
            column.AddChild(row);
        }

        return column;
    }

    private static string StateName(ButtonState state) => state switch
    {
        ButtonState.Normal => "常态",
        ButtonState.Hover => "悬停",
        ButtonState.Pressed => "按下",
        ButtonState.Disabled => "禁用",
        ButtonState.Focus => "焦点",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "未知按钮状态。"),
    };

    private static string KindName(ButtonKind kind) => kind switch
    {
        ButtonKind.Default => "默认",
        ButtonKind.Primary => "主操作",
        ButtonKind.Danger => "危险",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "未知按钮语义。"),
    };

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        if (_pending || ++_frame < 6)
        {
            return;
        }

        _pending = true;
        if (DisplayServer.GetName() == "headless")
        {
            GD.PrintErr("[ui-gallery] 无头模式没有可截取的画面：不要加 --headless。");
            GetTree().Quit(1);
            return;
        }

        CaptureWhenDrawn();
    }

    private async void CaptureWhenDrawn()
    {
        try
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            Image image = GetViewport().GetTexture().GetImage();
            Error error = image.SavePng(_path);
            bool written = File.Exists(_path) && new FileInfo(_path).Length > 0;
            GD.Print($"[ui-gallery] 截图 {_path}：{error}，文件{(written ? "已生成" : "未生成")}（{image.GetWidth()}×{image.GetHeight()}，第 {_frame} 帧）");
            GetTree().Quit(error == Error.Ok && written ? 0 : 1);
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[ui-gallery] 截图失败：{ex}");
            GetTree().Quit(1);
        }
    }

    /// <summary>按次序画一组样式盒的控件（样例用；样式盒本身取自主题）。</summary>
    private sealed partial class StyleSample : Control
    {
        private readonly StyleBox[] _boxes;

        public StyleSample(StyleBox[] boxes)
        {
            _boxes = boxes;
        }

        /// <inheritdoc/>
        public override void _Draw()
        {
            foreach (StyleBox box in _boxes)
            {
                DrawStyleBox(box, new Rect2(Vector2.Zero, Size));
            }
        }
    }
}
