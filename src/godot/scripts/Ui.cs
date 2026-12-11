using System;
using System.Collections.Generic;
using Godot;
using Siege.Core.Board;
using Siege.Presentation.Style;

namespace Siege.Godot;

/// <summary>
/// HUD 的控件工厂：v2 暖色手绘羊皮纸与深板岩木双材质设计系统、9-Slice 纹理边框与高对比信息色。
/// 全部尺寸与颜色取自 <see cref="UiTheme"/>，这里不另立一套数值，只把 <see cref="UiTheme"/> 取值与
/// <c>res://art/ui/*.png</c> 九宫格贴图组装成 Godot <see cref="Theme"/> 与控件。
/// </summary>
public static class Ui
{
    private static readonly Dictionary<string, Texture2D?> UiTextureCache = new(StringComparer.Ordinal);

    /// <summary>棋盘标签与 HUD 共用的中文字体。</summary>
    public static readonly SystemFont ChineseFont = new()
    {
        FontNames = ["Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Noto Sans CJK SC", "Sans-Serif"],
    };

    /// <summary>
    /// 标题字重：同一组中文字体的粗体（字重 700），只给 HUD 的标题行与标题级以上字号（≥ <see cref="UiTheme.Title"/>）用。
    /// 与棋盘 3D 标注共用的 <see cref="ChineseFont"/> 不动。
    /// </summary>
    public static readonly SystemFont ChineseBoldFont = new()
    {
        FontNames = ["Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Noto Sans CJK SC", "Sans-Serif"],
        FontWeight = 700,
    };

    /// <summary>界面描边墨色：与单位、地形共用的暖咖啡卡通墨色（取自 <see cref="UiTheme.TextOutline"/>）。</summary>
    public static Color Ink => Visuals.ToColor(UiTheme.TextOutline);

    public static Color Accent => Visuals.ToColor(UiTheme.Accent);

    // ---------- 主题类型名 ----------

    /// <summary>默认按钮的主题类型（引擎的 <c>Button</c>）。</summary>
    public const string ButtonType = "Button";

    /// <summary>主操作按钮的主题变体。</summary>
    public const string PrimaryButtonVariation = "SiegePrimaryButton";

    /// <summary>危险操作按钮的主题变体。</summary>
    public const string DangerButtonVariation = "SiegeDangerButton";

    /// <summary>选中的可切换按钮的主题变体。</summary>
    public const string SelectedButtonVariation = "SiegeSelectedButton";

    /// <summary>盲盒卡背面板的主题变体。</summary>
    public const string CardBackVariation = "SiegeCardBack";

    /// <summary>安全信物木槽的主题变体。</summary>
    public const string WoodSlotSafeVariation = "SiegeWoodSlotSafe";

    /// <summary>临时信物木槽的主题变体。</summary>
    public const string WoodSlotTempVariation = "SiegeWoodSlotTemp";

    /// <summary>提示条文字（带提示条样式盒与描边的 <c>Label</c>）的主题变体。</summary>
    public const string HintLabelVariation = "SiegeHintLabel";

    /// <summary>演出横幅文字（带描边的 <c>Label</c>）的主题变体。</summary>
    public const string ShowBannerVariation = "SiegeShowBanner";

    /// <summary>字号在主题里的项名。</summary>
    public const string FontSizeItem = "font_size";

    private const string PanelType = "PanelContainer";
    private const string PanelVariationPrefix = "SiegePanel";

    /// <summary>主面板底色（暖奶油羊皮纸）。</summary>
    public static Color PanelFill => Visuals.ToColor(UiTheme.PanelFill);

    /// <summary>主面板边框与小标题点缀色（暖胡桃木/古铜）。</summary>
    public static Color PanelBorder => Visuals.ToColor(UiTheme.PanelBorder);

    /// <summary>亮黄铜点缀色（用于深板岩木标题与高亮框线）。</summary>
    public static Color PanelTop => Visuals.ToColor(UiTheme.PanelTop);

    /// <summary>次面板底色（深板岩木）。</summary>
    public static Color SecondaryFill => Visuals.ToColor(UiTheme.SecondaryPanelFill);

    /// <summary>次面板边框（黄铜）。</summary>
    public static Color SecondaryBorder => Visuals.ToColor(UiTheme.SecondaryPanelBorder);

    /// <summary>正文色（羊皮纸深咖墨）。</summary>
    public static Color InfoText => Visuals.ToColor(UiTheme.InfoText);

    /// <summary>深底面板/CTA 按钮上的浅奶油文字色。</summary>
    public static Color SecondaryText => Visuals.ToColor(UiTheme.SecondaryText);

    /// <summary>警示色（赤陶红）。</summary>
    public static Color DangerText => Visuals.ToColor(UiTheme.DangerText);

    /// <summary>次要文字色：正文色乘以 <see cref="UiTheme.MutedTextAlphaPermille"/> 的透明度（只做千分比到 0–1 的换算）。</summary>
    public static Color MutedText => Visuals.ToColor(UiTheme.InfoText) with { A = UiTheme.MutedTextAlphaPermille / 1000f };

    /// <summary>深底次面板上的次要文字色，同取 <see cref="UiTheme.MutedTextAlphaPermille"/>。</summary>
    public static Color SecondaryMutedText => Visuals.ToColor(UiTheme.SecondaryText) with { A = UiTheme.MutedTextAlphaPermille / 1000f };

    /// <summary>浅羊皮纸底上的高对比阵营墨色。</summary>
    public static Color FactionInk(PlayerId player) => Visuals.ToColor(UiTheme.FactionInkOnPaper(player));

    /// <summary>按文件名加载并缓存 <c>res://art/ui/</c> 下的 9-slice 贴图；未导入时退回 <c>Image.LoadFromFile</c>。</summary>
    internal static Texture2D? LoadUiTexture(string fileName)
    {
        if (UiTextureCache.TryGetValue(fileName, out Texture2D? cached))
        {
            return cached;
        }

        string resPath = $"res://art/ui/{fileName}";
        Texture2D? loaded = ResourceLoader.Exists(resPath) ? ResourceLoader.Load<Texture2D>(resPath) : null;
        if (loaded is null)
        {
            string absPath = ProjectSettings.GlobalizePath(resPath);
            if (global::System.IO.File.Exists(absPath))
            {
                var image = new Image();
                if (image.Load(absPath) == Error.Ok)
                {
                    loaded = ImageTexture.CreateFromImage(image);
                }
            }
        }

        UiTextureCache[fileName] = loaded;
        return loaded;
    }

    /// <summary>按钮某一状态在主题里的样式盒名。</summary>
    public static string StyleboxNameOf(ButtonState state) => state switch
    {
        ButtonState.Normal => "normal",
        ButtonState.Hover => "hover",
        ButtonState.Pressed => "pressed",
        ButtonState.Disabled => "disabled",
        ButtonState.Focus => "focus",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "未知按钮状态。"),
    };

    /// <summary>按钮某一状态在主题里的字色名。</summary>
    public static string FontColorNameOf(ButtonState state) => state switch
    {
        ButtonState.Normal => "font_color",
        ButtonState.Hover => "font_hover_color",
        ButtonState.Pressed => "font_pressed_color",
        ButtonState.Disabled => "font_disabled_color",
        ButtonState.Focus => "font_focus_color",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "未知按钮状态。"),
    };

    /// <summary>某种语义的按钮在主题里的类型名。</summary>
    public static string ButtonTypeOf(ButtonKind kind) => kind switch
    {
        ButtonKind.Default => ButtonType,
        ButtonKind.Primary => PrimaryButtonVariation,
        ButtonKind.Danger => DangerButtonVariation,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "未知按钮语义。"),
    };

    /// <summary>某一级面板、某一档内边距在主题里的变体名。</summary>
    public static string PanelVariationOf(PanelTier tier, int padding)
    {
        RequireSpace(padding, nameof(padding));
        return $"{PanelVariationPrefix}{tier}{padding}";
    }

    /// <summary>
    /// 界面主题：系统中文字体 + 9-slice 手绘贴图样式体系（羊皮纸 / 深板岩木 / 提示缎带 / 卡牌 / 木雕信物槽 / 4 语义按钮 /
    /// 输入框 / 下拉列表与弹出菜单 / 滑条 / 进度条 / 滚动条 / 分隔线 / Tooltip）。
    /// </summary>
    public static Theme BuildTheme()
    {
        var theme = new Theme { DefaultFont = ChineseFont, DefaultFontSize = UiTheme.Body };

        WriteButton(theme, ButtonType, ButtonKind.Default, selected: false, prefix: "default");
        theme.SetTypeVariation(PrimaryButtonVariation, ButtonType);
        WriteButton(theme, PrimaryButtonVariation, ButtonKind.Primary, selected: false, prefix: "primary");
        theme.SetTypeVariation(DangerButtonVariation, ButtonType);
        WriteButton(theme, DangerButtonVariation, ButtonKind.Danger, selected: false, prefix: "danger");
        theme.SetTypeVariation(SelectedButtonVariation, ButtonType);
        WriteButton(theme, SelectedButtonVariation, ButtonKind.Default, selected: true, prefix: "selected");
        theme.SetFontSize(FontSizeItem, ButtonType, UiTheme.Small);
        theme.SetFontSize(FontSizeItem, "OptionButton", UiTheme.Body);

        theme.SetStylebox("panel", PanelType, PanelTextureOrFlat(PanelTier.Primary, UiTheme.Space4));
        foreach (PanelTier tier in Enum.GetValues<PanelTier>())
        {
            foreach (int padding in UiTheme.SpaceLadder)
            {
                string variation = PanelVariationOf(tier, padding);
                theme.SetTypeVariation(variation, PanelType);
                theme.SetStylebox("panel", variation, PanelTextureOrFlat(tier, padding));
            }
        }

        theme.SetTypeVariation(CardBackVariation, PanelType);
        theme.SetStylebox("panel", CardBackVariation,
            TextureBox("card_back_wood.png", 18, 18, 18, 18, UiTheme.Space4 + 6, UiTheme.Space4 + 6) ?? PanelBox(PanelTier.Secondary, UiTheme.Space4));
        theme.SetTypeVariation(WoodSlotSafeVariation, PanelType);
        theme.SetStylebox("panel", WoodSlotSafeVariation,
            TextureBox("slot_wood_safe.png", 12, 12, 12, 12, UiTheme.Space2 + 5, UiTheme.Space2 + 7) ?? PanelBox(PanelTier.WoodSlot, UiTheme.Space2));
        theme.SetTypeVariation(WoodSlotTempVariation, PanelType);
        theme.SetStylebox("panel", WoodSlotTempVariation,
            TextureBox("slot_wood_temp.png", 12, 12, 12, 12, UiTheme.Space2 + 5, UiTheme.Space2 + 5) ?? PanelBox(PanelTier.WoodSlot, UiTheme.Space2));

        // Default Label ink is warm espresso on parchment
        theme.SetColor("font_color", "Label", InfoText);

        theme.SetTypeVariation(HintLabelVariation, "Label");
        theme.SetStylebox("normal", HintLabelVariation, HintLabelStyleBox());
        theme.SetColor("font_color", HintLabelVariation, SecondaryText);
        theme.SetColor("font_outline_color", HintLabelVariation, Ink);
        theme.SetConstant("outline_size", HintLabelVariation, UiTheme.HintOutlinePx);

        theme.SetTypeVariation(ShowBannerVariation, "Label");
        theme.SetColor("font_color", ShowBannerVariation, SecondaryText);
        theme.SetColor("font_outline_color", ShowBannerVariation, Ink);
        theme.SetConstant("outline_size", ShowBannerVariation, UiTheme.ShowBannerOutlinePx);

        // LineEdit (recessed cream paper inset)
        theme.SetStylebox("normal", "LineEdit",
            TextureBox("input_parchment.png", 10, 8, 10, 8, UiTheme.Space3, UiTheme.Space1)
            ?? ButtonBox(UiTheme.ButtonStyleOf(ButtonKind.Default, ButtonState.Normal)));
        theme.SetStylebox("focus", "LineEdit",
            TextureBox("btn_focus.png", 12, 10, 12, 10, UiTheme.Space3, UiTheme.Space1)
            ?? ButtonBox(UiTheme.ButtonStyleOf(ButtonKind.Default, ButtonState.Focus)));
        theme.SetStylebox("read_only", "LineEdit",
            TextureBox("input_readonly.png", 10, 8, 10, 8, UiTheme.Space3, UiTheme.Space1)
            ?? ButtonBox(UiTheme.ButtonStyleOf(ButtonKind.Default, ButtonState.Disabled)));
        theme.SetColor("font_color", "LineEdit", InfoText);
        theme.SetColor("font_uneditable_color", "LineEdit", Visuals.ToColor(UiTheme.ButtonDisabledText));
        theme.SetColor("font_placeholder_color", "LineEdit", MutedText);
        theme.SetColor("caret_color", "LineEdit", Accent);
        theme.SetColor("selection_color", "LineEdit", Accent with { A = 0.30f });
        theme.SetFontSize(FontSizeItem, "LineEdit", UiTheme.Body);

        // OptionButton + PopupMenu (parchment dropdown)
        theme.SetStylebox("panel", "PopupMenu",
            TextureBox("panel_parchment.png", 14, 14, 14, 14, UiTheme.Space3 + 4, UiTheme.Space3 + 4)
            ?? PanelBox(PanelTier.Primary, UiTheme.Space3));
        var menuHover = new StyleBoxFlat
        {
            BgColor = Visuals.ToColor(UiTheme.ActiveFill),
            BorderColor = PanelBorder,
        };
        menuHover.SetBorderWidthAll(1);
        menuHover.SetCornerRadiusAll(4);
        SetMargins(menuHover, UiTheme.Space3, UiTheme.Space1);
        theme.SetStylebox("hover", "PopupMenu", menuHover);
        theme.SetStylebox("separator", "PopupMenu", new StyleBoxLine { Color = PanelBorder with { A = 0.55f }, Thickness = 1 });
        theme.SetColor("font_color", "PopupMenu", InfoText);
        theme.SetColor("font_hover_color", "PopupMenu", InfoText);
        theme.SetColor("font_disabled_color", "PopupMenu", Visuals.ToColor(UiTheme.ButtonDisabledText));
        theme.SetColor("font_accelerator_color", "PopupMenu", MutedText);
        theme.SetFontSize(FontSizeItem, "PopupMenu", UiTheme.Body);

        // HSlider
        StyleBox sliderTrack = TextureBox("slider_track.png", 8, 4, 8, 4, 2, 4)
            ?? new StyleBoxFlat { BgColor = SecondaryFill, ContentMarginTop = 4, ContentMarginBottom = 4 };
        StyleBox sliderFill = TextureBox("slider_fill.png", 8, 4, 8, 4, 2, 4)
            ?? new StyleBoxFlat { BgColor = Accent, ContentMarginTop = 4, ContentMarginBottom = 4 };
        theme.SetStylebox("slider", "HSlider", sliderTrack);
        theme.SetStylebox("grabber_area", "HSlider", sliderFill);
        theme.SetStylebox("grabber_area_highlight", "HSlider", sliderFill);
        if (LoadUiTexture("slider_grabber.png") is { } grabberTex)
        {
            theme.SetIcon("grabber", "HSlider", grabberTex);
            theme.SetIcon("grabber_disabled", "HSlider", grabberTex);
        }
        if (LoadUiTexture("slider_grabber_hl.png") is { } grabberHlTex)
        {
            theme.SetIcon("grabber_highlight", "HSlider", grabberHlTex);
        }

        // ProgressBar
        theme.SetStylebox("background", "ProgressBar",
            TextureBox("progress_bg.png", 8, 6, 8, 6, 4, 2)
            ?? PanelBox(PanelTier.Secondary, UiTheme.Space1));
        theme.SetStylebox("fill", "ProgressBar",
            TextureBox("progress_fill.png", 8, 6, 8, 6, 2, 2)
            ?? new StyleBoxFlat { BgColor = Accent });
        theme.SetColor("font_color", "ProgressBar", SecondaryText);
        theme.SetColor("font_outline_color", "ProgressBar", Ink);
        theme.SetConstant("outline_size", "ProgressBar", 3);
        theme.SetFontSize(FontSizeItem, "ProgressBar", UiTheme.Caption);

        // VScrollBar & HScrollBar
        StyleBox scrollTrack = TextureBox("scroll_track.png", 4, 6, 4, 6, 2, 2)
            ?? new StyleBoxFlat { BgColor = PanelBorder with { A = 0.25f } };
        StyleBox scrollGrabber = TextureBox("scroll_grabber.png", 4, 8, 4, 8, 2, 2)
            ?? new StyleBoxFlat { BgColor = PanelBorder };
        StyleBox scrollGrabberHl = TextureBox("scroll_grabber_hl.png", 4, 8, 4, 8, 2, 2)
            ?? new StyleBoxFlat { BgColor = PanelTop };
        foreach (string barType in new[] { "VScrollBar", "HScrollBar" })
        {
            theme.SetStylebox("scroll", barType, scrollTrack);
            theme.SetStylebox("grabber", barType, scrollGrabber);
            theme.SetStylebox("grabber_highlight", barType, scrollGrabberHl);
            theme.SetStylebox("grabber_pressed", barType, scrollGrabberHl);
        }

        // HSeparator
        theme.SetStylebox("separator", "HSeparator", new StyleBoxLine { Color = PanelBorder with { A = 0.60f }, Thickness = UiTheme.BorderWidthPx });
        theme.SetConstant("separation", "HSeparator", UiTheme.Space2);

        // TooltipPanel & TooltipLabel (warm cream slip)
        theme.SetStylebox("panel", "TooltipPanel",
            TextureBox("tooltip_parchment.png", 10, 8, 10, 8, 8, 5)
            ?? PanelBox(PanelTier.Primary, UiTheme.Space3));
        theme.SetColor("font_color", "TooltipLabel", InfoText);
        theme.SetColor("font_shadow_color", "TooltipLabel", Colors.Transparent);
        theme.SetFontSize(FontSizeItem, "TooltipLabel", UiTheme.Caption);
        return theme;
    }

    private static void WriteButton(Theme theme, string type, ButtonKind kind, bool selected, string prefix)
    {
        foreach (ButtonState state in Enum.GetValues<ButtonState>())
        {
            UiButtonStyle style = UiTheme.ButtonStyleOf(kind, state, selected);
            theme.SetStylebox(StyleboxNameOf(state), type, ButtonTextureOrBox(style, prefix, state));
            theme.SetColor(FontColorNameOf(state), type, Visuals.ToColor(style.Text));
        }

        UiButtonStyle pressed = UiTheme.ButtonStyleOf(kind, ButtonState.Pressed, selected);
        theme.SetStylebox("hover_pressed", type, ButtonTextureOrBox(pressed, prefix, ButtonState.Pressed));
        theme.SetColor("font_hover_pressed_color", type, Visuals.ToColor(pressed.Text));
    }

    private static StyleBox ButtonTextureOrBox(UiButtonStyle style, string prefix, ButtonState state)
    {
        string file = state == ButtonState.Focus
            ? "btn_focus.png"
            : $"btn_{prefix}_{StyleboxNameOf(state)}.png";
        StyleBox? texBox = TextureBox(file, 12, 10, 12, 10, style.PaddingXPx, UiTheme.ButtonPaddingYPx + 2);
        return texBox ?? ButtonBox(style);
    }

    private static StyleBox PanelTextureOrFlat(PanelTier tier, int padding)
    {
        StyleBox? box = tier switch
        {
            PanelTier.Primary => TextureBox("panel_parchment.png", 14, 14, 14, 14, padding + 6, padding + 5),
            PanelTier.Secondary => TextureBox("panel_slate_wood.png", 14, 14, 14, 14, padding + 6, padding + 5),
            PanelTier.Hint => TextureBox("panel_hint_ribbon.png", 18, 10, 18, 10, padding + 6, padding + 4),
            PanelTier.Card => TextureBox("card_parchment.png", 16, 16, 16, 16, padding + 6, padding + 6),
            PanelTier.WoodSlot => TextureBox("slot_wood_normal.png", 12, 12, 12, 12, padding + 5, padding + 5),
            _ => throw new ArgumentOutOfRangeException(nameof(tier)),
        };
        return box ?? PanelBox(tier, padding);
    }

    private static StyleBox? TextureBox(
        string fileName,
        float texLeft,
        float texTop,
        float texRight,
        float texBottom,
        int contentX,
        int contentY)
    {
        Texture2D? tex = LoadUiTexture(fileName);
        if (tex is null)
        {
            return null;
        }

        var box = new StyleBoxTexture
        {
            Texture = tex,
            TextureMarginLeft = texLeft,
            TextureMarginTop = texTop,
            TextureMarginRight = texRight,
            TextureMarginBottom = texBottom,
            AxisStretchHorizontal = StyleBoxTexture.AxisStretchMode.Stretch,
            AxisStretchVertical = StyleBoxTexture.AxisStretchMode.Stretch,
        };
        SetMargins(box, contentX, contentY);
        return box;
    }

    private static StyleBox ButtonBox(UiButtonStyle style)
    {
        if (style.Left.Color != style.Top.Color || style.Right.Color != style.Top.Color)
        {
            throw new ArgumentException("按钮样式只支持左、上、右三边同色。", nameof(style));
        }

        return style.Bottom.Color == style.Top.Color ? FlatButtonBox(style) : new EdgeStripBox(style);
    }

    /// <summary>四边同色的按钮样式盒（无贴图时的纯色后备）。</summary>
    internal static StyleBoxFlat FlatButtonBox(UiButtonStyle style)
    {
        var box = new StyleBoxFlat
        {
            BgColor = Visuals.ToColor(style.Fill),
            DrawCenter = style.DrawFill,
            BorderColor = Visuals.ToColor(style.Top.Color),
            BorderWidthLeft = style.Left.WidthPx,
            BorderWidthTop = style.Top.WidthPx,
            BorderWidthRight = style.Right.WidthPx,
            BorderWidthBottom = style.Bottom.WidthPx,
        };
        box.SetCornerRadiusAll(style.CornerRadiusPx);
        SetMargins(box, style.PaddingXPx, UiTheme.ButtonPaddingYPx);
        return box;
    }

    /// <summary>某一级面板、某一档内边距的后备纯色样式盒。</summary>
    private static StyleBoxFlat PanelBox(PanelTier tier, int padding)
    {
        UiPanelStyle style = UiTheme.PanelStyleOf(tier);
        var box = new StyleBoxFlat
        {
            BgColor = Visuals.ToColor(style.Fill),
            BorderColor = Visuals.ToColor(style.Border),
        };
        box.SetBorderWidthAll(style.BorderWidthPx);
        box.SetCornerRadiusAll(style.CornerRadiusPx);
        SetMargins(box, padding, padding);
        return box;
    }

    /// <summary>提示条文字的样式盒：优先使用深板岩木缎带 9-slice。</summary>
    private static StyleBox HintLabelStyleBox()
    {
        if (TextureBox("panel_hint_ribbon.png", 18, 10, 18, 10, UiTheme.HintPaddingXPx + 6, UiTheme.HintPaddingYPx + 3) is { } texBox)
        {
            return texBox;
        }

        UiPanelStyle style = UiTheme.PanelStyleOf(PanelTier.Hint);
        var box = new StyleBoxFlat
        {
            BgColor = Visuals.ToColor(style.Fill),
            BorderColor = Visuals.ToColor(style.Border),
        };
        box.SetBorderWidthAll(style.BorderWidthPx);
        box.SetCornerRadiusAll(style.CornerRadiusPx);
        SetMargins(box, UiTheme.HintPaddingXPx, UiTheme.HintPaddingYPx);
        return box;
    }

    private static void SetMargins(StyleBox box, int x, int y)
    {
        box.ContentMarginLeft = x;
        box.ContentMarginRight = x;
        box.ContentMarginTop = y;
        box.ContentMarginBottom = y;
    }

    private static void RequireSpace(int value, string name)
    {
        if (!UiTheme.SpaceLadder.Contains(value))
        {
            throw new ArgumentOutOfRangeException(name, value, "间距与内边距只取间距阶梯里的值（UiTheme.Space0–Space5）。");
        }
    }

    /// <summary>按等级、内边距与行距创建一个主题面板容器。</summary>
    public static (PanelContainer Panel, VBoxContainer Body) Panel(PanelTier tier, int padding, int separation)
    {
        RequireSpace(separation, nameof(separation));
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop, ThemeTypeVariation = PanelVariationOf(tier, padding) };
        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", separation);
        panel.AddChild(body);
        return (panel, body);
    }

    /// <summary>盲盒卡背木框面板容器。</summary>
    public static (PanelContainer Panel, VBoxContainer Body) CardBackPanel(int separation = UiTheme.Space2)
    {
        RequireSpace(separation, nameof(separation));
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop, ThemeTypeVariation = CardBackVariation };
        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", separation);
        panel.AddChild(body);
        return (panel, body);
    }

    /// <summary>木雕信物槽面板容器（常规 / 安全锁 / 临时）。</summary>
    public static (PanelContainer Panel, VBoxContainer Body) WoodSlotPanel(bool safe = false, bool temporary = false, int separation = UiTheme.Space1)
    {
        RequireSpace(separation, nameof(separation));
        string variation = safe
            ? WoodSlotSafeVariation
            : (temporary ? WoodSlotTempVariation : PanelVariationOf(PanelTier.WoodSlot, UiTheme.Space2));
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop, ThemeTypeVariation = variation };
        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", separation);
        panel.AddChild(body);
        return (panel, body);
    }

    /// <summary>一行文字（默认浅羊皮纸深咖墨色）。</summary>
    public static Label Text(string text, Color? color = null, int? size = null, bool wrap = false)
    {
        var label = new Label { Text = text, MouseFilter = Control.MouseFilterEnum.Ignore };
        label.AddThemeColorOverride("font_color", color ?? InfoText);
        label.AddThemeFontSizeOverride("font_size", size ?? UiTheme.Body);
        if ((size ?? UiTheme.Body) >= UiTheme.Title)
        {
            label.AddThemeFontOverride("font", ChineseBoldFont);
        }
        if (wrap)
        {
            label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        }

        return label;
    }

    /// <summary>深底面板（<see cref="PanelTier.Secondary"/> / 提示带）上的高对比暖白文字。</summary>
    public static Label TextOnDark(string text, int? size = null, bool muted = false, bool wrap = false) =>
        Text(text, muted ? SecondaryMutedText : SecondaryText, size, wrap);

    /// <summary>浅羊皮纸主面板的小标题行（胡桃棕 + 粗体）。</summary>
    public static Label Heading(string text)
    {
        Label label = Text(text, PanelBorder, UiTheme.Caption);
        label.AddThemeFontOverride("font", ChineseBoldFont);
        return label;
    }

    /// <summary>深板岩木次面板的小标题行（亮黄铜金 + 粗体）。</summary>
    public static Label HeadingOnDark(string text)
    {
        Label label = Text(text, PanelTop, UiTheme.Caption);
        label.AddThemeFontOverride("font", ChineseBoldFont);
        return label;
    }

    /// <summary>压在棋盘上的一行提示（深木缎带底、描边，横幅字号）。</summary>
    public static Label HintBanner(string text, Color color)
    {
        Label label = Text(text, color, UiTheme.Banner);
        label.ThemeTypeVariation = HintLabelVariation;
        return label;
    }

    /// <summary>结算演出的中央横幅（描边、演出字号 <see cref="UiTheme.ShowBannerPx"/>，没有底）。</summary>
    public static Label ShowBanner(string text, Color color)
    {
        Label label = Text(text, color, UiTheme.ShowBannerPx);
        label.ThemeTypeVariation = ShowBannerVariation;
        return label;
    }

    /// <summary>标准按钮。</summary>
    public static Button Action(string text, ButtonKind kind = ButtonKind.Default, int minWidth = 0) =>
        new() { Text = text, CustomMinimumSize = new Vector2(minWidth, UiTheme.ButtonHeightPx), ThemeTypeVariation = ButtonTypeOf(kind) };

    /// <summary>兼容以宽度为第二参数的按钮调用。</summary>
    public static Button Action(string text, int minWidth) => Action(text, ButtonKind.Default, minWidth);

    public static void Primary(Button button) => button.ThemeTypeVariation = PrimaryButtonVariation;
    public static void Danger(Button button) => button.ThemeTypeVariation = DangerButtonVariation;
    public static void Selected(Button button, bool active) => Select(button, active);

    /// <summary>
    /// 统一旧边距签名入口：淘汰旧版深海蓝 <see cref="InkRimBox"/> 样式，统一收归羊皮纸 9-slice 主题（支持任意正内边距）。
    /// </summary>
    public static (PanelContainer Panel, VBoxContainer Body) Panel(int margin = 8, int separation = 2)
    {
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        panel.AddThemeStyleboxOverride("panel",
            TextureBox("panel_parchment.png", 14, 14, 14, 14, margin + 6, margin + 5)
            ?? PanelStyle(margin));
        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", separation);
        panel.AddChild(body);
        return (panel, body);
    }

    /// <summary>后备暖羊皮纸样式盒。</summary>
    public static StyleBoxFlat PanelStyle(int margin = 8)
    {
        StyleBoxFlat box = PanelBox(PanelTier.Primary, UiTheme.Space4);
        box.ContentMarginLeft = margin + 4;
        box.ContentMarginRight = margin + 4;
        box.ContentMarginTop = margin + 3;
        box.ContentMarginBottom = margin + 2;
        box.BorderWidthLeft = UiTheme.BorderWidthPx + 1;
        box.BorderWidthTop = 2;
        box.SetCornerRadiusAll(UiTheme.CornerRadiusPx);
        box.ShadowColor = new Color(0.08f, 0.05f, 0.03f, 0.35f);
        box.ShadowSize = 6;
        box.ShadowOffset = new Vector2(0f, 3f);
        return box;
    }

    public static void Field(LineEdit field)
    {
        field.AddThemeColorOverride("caret_color", Accent);
        field.AddThemeColorOverride("font_placeholder_color", MutedText);
    }

    public static void Field(OptionButton field) => field.AddThemeFontSizeOverride("font_size", UiTheme.Body);

    /// <summary>可切换状态的按钮。</summary>
    public static Button Toggle(string text, bool active, int minWidth = 0)
    {
        Button button = Action(text, ButtonKind.Default, minWidth);
        Select(button, active);
        return button;
    }

    /// <summary>改一个（默认语义的）可切换按钮的选中状态。</summary>
    public static void Select(Button button, bool selected)
    {
        ArgumentNullException.ThrowIfNull(button);
        button.ThemeTypeVariation = selected ? SelectedButtonVariation : ButtonType;
    }

    /// <summary>按钮里的子控件要用的字色。</summary>
    public static Color ButtonTextColor(ButtonKind kind, bool selected) =>
        Visuals.ToColor(UiTheme.ButtonStyleOf(kind, ButtonState.Normal, selected).Text);

    /// <summary>把一组子控件铺进按钮。</summary>
    public static void FillButton(Button button, Control content)
    {
        ArgumentNullException.ThrowIfNull(button);
        ArgumentNullException.ThrowIfNull(content);
        button.Text = string.Empty;
        content.MouseFilter = Control.MouseFilterEnum.Ignore;
        content.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        content.OffsetLeft = UiTheme.ButtonPaddingXPx;
        content.OffsetRight = -UiTheme.ButtonPaddingXPx;
        content.OffsetTop = 0f;
        content.OffsetBottom = 0f;
        button.AddChild(content);
    }

    /// <summary>一块实色条。</summary>
    public static ColorRect Bar(Color color, float width, float height) => new()
    {
        Color = color,
        CustomMinimumSize = new Vector2(width, height),
        MouseFilter = Control.MouseFilterEnum.Ignore,
        SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
    };

    /// <summary>与 <see cref="Bar"/> 同尺寸的空占位。</summary>
    public static Control Spacer(float width, float height) => new()
    {
        CustomMinimumSize = new Vector2(width, height),
        MouseFilter = Control.MouseFilterEnum.Ignore,
        SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
    };

    /// <summary>横向分隔（优先使用细黄铜菱花手绘分割线）。</summary>
    public static Control OrnateDivider(float height = 10f)
    {
        if (LoadUiTexture("divider_ornate.png") is { } tex)
        {
            return new TextureRect
            {
                Texture = tex,
                CustomMinimumSize = new Vector2(0f, height),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
        }

        return new HSeparator();
    }

    /// <summary>横向分隔。</summary>
    public static HSeparator Separator() => new();

    /// <summary>用锚点 + 偏移固定某个控件。</summary>
    public static void Anchor(Control control, float anchorX, float anchorY, float left, float top, float right, float bottom)
    {
        control.AnchorLeft = anchorX;
        control.AnchorRight = anchorX;
        control.AnchorTop = anchorY;
        control.AnchorBottom = anchorY;
        control.OffsetLeft = left;
        control.OffsetTop = top;
        control.OffsetRight = right;
        control.OffsetBottom = bottom;
    }

    /// <summary>清空容器。</summary>
    public static void Clear(Node container)
    {
        foreach (Node child in container.GetChildren())
        {
            container.RemoveChild(child);
            child.QueueFree();
        }
    }
}

/// <summary>
/// 底边与其余三边不同色的样式盒（纯色后备时保留）。
/// </summary>
public sealed partial class EdgeStripBox : StyleBox
{
    private readonly StyleBoxFlat _body;
    private readonly StyleBoxFlat _strip;
    private readonly int _stripPx;

    public EdgeStripBox(UiButtonStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        _body = Ui.FlatButtonBox(style with { Bottom = new UiEdge(style.Top.Color, 0) });
        _strip = new StyleBoxFlat { BgColor = Visuals.ToColor(style.Bottom.Color) };
        _strip.CornerRadiusBottomLeft = style.CornerRadiusPx;
        _strip.CornerRadiusBottomRight = style.CornerRadiusPx;
        _stripPx = style.Bottom.WidthPx;
        ContentMarginLeft = _body.ContentMarginLeft;
        ContentMarginRight = _body.ContentMarginRight;
        ContentMarginTop = _body.ContentMarginTop;
        ContentMarginBottom = _body.ContentMarginBottom;
    }

    /// <inheritdoc/>
    public override void _Draw(Rid toCanvasItem, Rect2 rect)
    {
        _body.Draw(toCanvasItem, rect);
        _strip.Draw(toCanvasItem, new Rect2(rect.Position.X, rect.End.Y - _stripPx, rect.Size.X, _stripPx));
    }
}

/// <summary>
/// 外侧描墨线的样式盒（向后兼容保留类型）。
/// </summary>
public sealed partial class InkRimBox : StyleBox
{
    /// <summary>墨线宽（像素）。</summary>
    public const int RimPx = 2;

    private readonly StyleBoxFlat _inner;
    private readonly StyleBoxFlat _rim;

    public InkRimBox(StyleBoxFlat inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
        _rim = new StyleBoxFlat { DrawCenter = false, BorderColor = Ui.Ink };
        _rim.SetBorderWidthAll(RimPx);
        _rim.SetExpandMarginAll(RimPx);
        _rim.CornerRadiusTopLeft = inner.CornerRadiusTopLeft + RimPx;
        _rim.CornerRadiusTopRight = inner.CornerRadiusTopRight + RimPx;
        _rim.CornerRadiusBottomLeft = inner.CornerRadiusBottomLeft + RimPx;
        _rim.CornerRadiusBottomRight = inner.CornerRadiusBottomRight + RimPx;
        ContentMarginLeft = inner.ContentMarginLeft;
        ContentMarginRight = inner.ContentMarginRight;
        ContentMarginTop = inner.ContentMarginTop;
        ContentMarginBottom = inner.ContentMarginBottom;
    }

    /// <inheritdoc/>
    public override void _Draw(Rid toCanvasItem, Rect2 rect)
    {
        _inner.Draw(toCanvasItem, rect);
        _rim.Draw(toCanvasItem, rect);
    }
}
