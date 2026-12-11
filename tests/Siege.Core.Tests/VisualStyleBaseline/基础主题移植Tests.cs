using Siege.Presentation.Style;

namespace Siege.Core.Tests.VisualStyleBaseline;

public class 基础主题移植Tests
{
    [Fact]
    public void 五级面板保持双材质配色和对比()
    {
        UiPanelStyle primary = UiTheme.PanelStyleOf(PanelTier.Primary);
        UiPanelStyle secondary = UiTheme.PanelStyleOf(PanelTier.Secondary);
        UiPanelStyle hint = UiTheme.PanelStyleOf(PanelTier.Hint);
        UiPanelStyle card = UiTheme.PanelStyleOf(PanelTier.Card);
        UiPanelStyle woodSlot = UiTheme.PanelStyleOf(PanelTier.WoodSlot);

        Assert.Equal(new Rgba(242, 232, 208, 245), primary.Fill);
        Assert.Equal(UiTheme.PanelBorder, primary.Border);
        Assert.True(Math.Abs(primary.Fill.Luma - secondary.Fill.Luma) >= 140);
        Assert.True(Math.Abs(primary.Border.Luma - secondary.Border.Luma) >= 40);
        Assert.Equal(0, hint.BorderWidthPx);
        Assert.Equal(0, hint.Border.A);
        Assert.True(hint.CornerRadiusPx > primary.CornerRadiusPx);
        Assert.True(card.Fill.Luma >= primary.Fill.Luma);
        Assert.True(woodSlot.Fill.Luma <= 90);
    }

    [Fact]
    public void 按钮语义状态和选中边可辨()
    {
        UiButtonStyle defaultNormal = UiTheme.ButtonStyleOf(ButtonKind.Default, ButtonState.Normal);
        UiButtonStyle primaryNormal = UiTheme.ButtonStyleOf(ButtonKind.Primary, ButtonState.Normal);
        UiButtonStyle dangerNormal = UiTheme.ButtonStyleOf(ButtonKind.Danger, ButtonState.Normal);
        Assert.NotEqual(defaultNormal.Fill, primaryNormal.Fill);
        Assert.NotEqual(defaultNormal.Fill, dangerNormal.Fill);
        Assert.NotEqual(primaryNormal.Fill, dangerNormal.Fill);

        foreach (ButtonKind kind in Enum.GetValues<ButtonKind>())
        {
            UiButtonStyle normal = UiTheme.ButtonStyleOf(kind, ButtonState.Normal);
            UiButtonStyle hover = UiTheme.ButtonStyleOf(kind, ButtonState.Hover);
            UiButtonStyle pressed = UiTheme.ButtonStyleOf(kind, ButtonState.Pressed);
            UiButtonStyle disabled = UiTheme.ButtonStyleOf(kind, ButtonState.Disabled);
            UiButtonStyle focus = UiTheme.ButtonStyleOf(kind, ButtonState.Focus);
            Assert.NotEqual(normal.Fill, hover.Fill);
            Assert.NotEqual(normal.Fill, pressed.Fill);
            Assert.True(Math.Abs(normal.Fill.Luma - normal.Text.Luma) >= 120, $"{kind} 按钮常态对比度不足");
            Assert.Equal(UiTheme.ButtonDisabled, disabled.Fill);
            Assert.False(focus.DrawFill);
            Assert.Equal(0, focus.Fill.A);
        }

        UiButtonStyle selected = UiTheme.ButtonStyleOf(ButtonKind.Default, ButtonState.Normal, selected: true);
        Assert.Equal(UiTheme.SelectedEdgeWidthPx, selected.Bottom.WidthPx);
        Assert.Equal(UiTheme.BorderWidthPx, selected.Top.WidthPx);
        Assert.Equal(UiTheme.PanelBorder, selected.Bottom.Color);
    }

    [Fact]
    public void 字号和间距遵循阶梯()
    {
        Assert.Equal([13, 14, 15, 17, 19], UiTheme.FontLadder);
        Assert.Equal([0, 2, 4, 6, 8, 12], UiTheme.SpaceLadder);
        Assert.True(UiTheme.ButtonHeightPx < UiTheme.MobileStyleButtonHeightPx);
    }
}
