using System.Collections.Immutable;

namespace Siege.Presentation.Style;

public enum PanelTier { Primary, Secondary, Hint, Card, WoodSlot }
public enum ButtonKind { Default, Primary, Danger }
public enum ButtonState { Normal, Hover, Pressed, Disabled, Focus }

public sealed record UiPanelStyle(Rgba Fill, Rgba Border, int BorderWidthPx, int CornerRadiusPx);
public readonly record struct UiEdge(Rgba Color, int WidthPx);
public sealed record UiButtonStyle(
    Rgba Fill, bool DrawFill, UiEdge Left, UiEdge Top, UiEdge Right, UiEdge Bottom,
    Rgba Text, int CornerRadiusPx, int PaddingXPx);

/// <summary>v2 parchment + dark slate wood colour palette with five panel tiers and semantic button states.</summary>
public static partial class UiTheme
{
    public static readonly Rgba SecondaryPanelFill = new(54, 48, 52, 240);
    public static readonly Rgba SecondaryPanelBorder = new(196, 152, 74);
    public static readonly Rgba SecondaryText = new(246, 238, 218);
    public static readonly Rgba HintFill = new(44, 38, 42, 236);
    public static readonly Rgba CardPanelFill = new(248, 241, 222, 252);
    public static readonly Rgba CardPanelBorder = new(138, 102, 58);
    public static readonly Rgba WoodSlotFill = new(76, 62, 52, 242);
    public static readonly Rgba WoodSlotBorder = new(168, 130, 72);

    public static readonly Rgba PrimaryButtonFill = new(52, 114, 136, 250);
    public static readonly Rgba PrimaryButtonHover = new(66, 134, 158, 252);
    public static readonly Rgba PrimaryButtonPressed = new(38, 88, 108, 252);
    public static readonly Rgba PrimaryButtonBorder = new(34, 74, 92);

    public static readonly Rgba DangerButtonFill = new(178, 56, 44, 250);
    public static readonly Rgba DangerButtonHover = new(198, 72, 58, 252);
    public static readonly Rgba DangerButtonPressed = new(144, 42, 34, 252);
    public static readonly Rgba DangerButtonBorder = new(122, 34, 26);

    public static readonly Rgba SelectedButtonHover = new(250, 236, 186, 252);
    public static readonly Rgba SelectedButtonPressed = new(223, 197, 122, 252);

    public static readonly Rgba ButtonBorder = PanelInset;
    public static readonly Rgba ButtonDisabledBorder = new(146, 136, 120);
    public static readonly Rgba ButtonDisabledText = new(118, 108, 96);
    /// <summary>文字描边色（与单位、地形共用的暖咖啡卡通墨色 36,26,28）。</summary>
    public static readonly Rgba TextOutline = new(36, 26, 28);

    public const int MutedTextAlphaPermille = 720;
    public const int SelectedEdgeWidthPx = 2;
    public const int ViewerMarkWidthPx = 3;
    public const int CornerRadiusPx = 6;
    public const int CardCornerRadiusPx = 8;
    /// <summary>提示条圆角，须大于 <see cref="CornerRadiusPx"/>。</summary>
    public const int HintCornerRadiusPx = 10;
    public const int ButtonPaddingXPx = 10;
    public const int ButtonPaddingYPx = Space2;
    public const int HintPaddingXPx = Space5;
    public const int HintPaddingYPx = Space2;
    public const int ShowBannerPx = 45;
    public const int HintOutlinePx = 6;
    public const int ShowBannerOutlinePx = 8;

    public const int Caption = 13;
    public const int Small = 14;
    public const int Body = BodyFontPx;
    public const int Title = 17;
    public const int Banner = 19;
    public static readonly ImmutableArray<int> FontLadder = [Caption, Small, Body, Title, Banner];

    public const int Space0 = 0;
    public const int Space1 = 2;
    public const int Space2 = 4;
    public const int Space3 = 6;
    public const int Space4 = 8;
    public const int Space5 = 12;
    public static readonly ImmutableArray<int> SpaceLadder = [Space0, Space1, Space2, Space3, Space4, Space5];

    private static readonly Rgba Transparent = new(0, 0, 0, 0);

    public static UiPanelStyle PanelStyleOf(PanelTier tier) => tier switch
    {
        PanelTier.Primary => new(PanelFill, PanelBorder, BorderWidthPx, CornerRadiusPx),
        PanelTier.Secondary => new(SecondaryPanelFill, SecondaryPanelBorder, BorderWidthPx, CornerRadiusPx),
        PanelTier.Hint => new(HintFill, Transparent, 0, HintCornerRadiusPx),
        PanelTier.Card => new(CardPanelFill, CardPanelBorder, BorderWidthPx, CardCornerRadiusPx),
        PanelTier.WoodSlot => new(WoodSlotFill, WoodSlotBorder, BorderWidthPx, CornerRadiusPx),
        _ => throw new ArgumentOutOfRangeException(nameof(tier)),
    };

    public static UiButtonStyle ButtonStyleOf(ButtonKind kind, ButtonState state, bool selected = false)
    {
        if (selected && kind != ButtonKind.Default)
            throw new ArgumentException("Only default buttons can be selected.", nameof(selected));

        (Rgba border, Rgba text, Rgba normalFill, Rgba hoverFill, Rgba pressedFill) = kind switch
        {
            ButtonKind.Default => selected
                ? (ButtonBorder, InfoText, ActiveFill, SelectedButtonHover, SelectedButtonPressed)
                : (ButtonBorder, InfoText, ButtonFill, ButtonHover, ButtonPressed),
            ButtonKind.Primary => (PrimaryButtonBorder, SecondaryText, PrimaryButtonFill, PrimaryButtonHover, PrimaryButtonPressed),
            ButtonKind.Danger => (DangerButtonBorder, SecondaryText, DangerButtonFill, DangerButtonHover, DangerButtonPressed),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

        if (state == ButtonState.Disabled)
        {
            var side = new UiEdge(ButtonDisabledBorder, BorderWidthPx);
            return Box(ButtonDisabled, true, side,
                selected ? side with { WidthPx = SelectedEdgeWidthPx } : side, ButtonDisabledText);
        }
        if (state == ButtonState.Focus)
        {
            var edge = new UiEdge(kind == ButtonKind.Primary ? SecondaryPanelBorder : Accent, BorderWidthPx);
            return Box(Transparent, false, edge, edge, text);
        }

        Rgba fill = state switch
        {
            ButtonState.Normal => normalFill,
            ButtonState.Hover => hoverFill,
            ButtonState.Pressed => pressedFill,
            _ => throw new ArgumentOutOfRangeException(nameof(state)),
        };
        var borderEdge = new UiEdge(border, BorderWidthPx);
        return Box(fill, true, borderEdge,
            selected ? new UiEdge(PanelBorder, SelectedEdgeWidthPx) : borderEdge, text);
    }

    private static UiButtonStyle Box(Rgba fill, bool drawFill, UiEdge side, UiEdge bottom, Rgba text) =>
        new(fill, drawFill, side, side, side, bottom, text, CornerRadiusPx, ButtonPaddingXPx);
}
