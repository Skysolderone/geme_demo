using Siege.Core.Board;
using Siege.Presentation.Style;

namespace Siege.Core.Tests.VisualStyleBaseline;

/// <summary>规格：visual-style-baseline —— Requirement: UI 风格约束</summary>
public class UI风格约束Tests
{
    [Fact]
    public void 信息密度()
    {
        // v2 双材质策略界面：暖羊皮纸主面板 + 深板岩木次面板 + 暖木/黄铜边 + 高对比深墨/暖白字，PC 策略游戏信息密度，无手游式大按钮。
        // 变异验证 M-UI1（2026-12-11 实测）：UiTheme.PanelFill 的 alpha 改为 255（不透明）或提高 InfoText 亮度使对比 < 160 → 本测试红 1。
        Assert.InRange(UiTheme.PanelFill.A, (byte)220, (byte)252);
        Assert.True(UiTheme.PanelFill.Luma >= 190, $"主面板羊皮纸亮度 {UiTheme.PanelFill.Luma}");
        Assert.True(UiTheme.PanelBorder.R > UiTheme.PanelBorder.G && UiTheme.PanelBorder.G > UiTheme.PanelBorder.B, UiTheme.PanelBorder.Hex);
        Assert.InRange(UiTheme.BorderWidthPx, 1, 2);

        // 浅底主面板：深墨文字与警示红须达到明确亮度差
        Assert.True(UiTheme.PanelFill.Luma - UiTheme.InfoText.Luma >= 160, $"羊皮纸正文对比 {UiTheme.PanelFill.Luma - UiTheme.InfoText.Luma}");
        Assert.True(UiTheme.PanelFill.Luma - UiTheme.DangerText.Luma >= 80, $"羊皮纸警示对比 {UiTheme.PanelFill.Luma - UiTheme.DangerText.Luma}");

        // 深底次面板：深板岩木搭配浅奶油文字
        Assert.InRange(UiTheme.SecondaryPanelFill.A, (byte)200, (byte)250);
        Assert.True(UiTheme.SecondaryPanelFill.Luma <= 70, $"次面板深木亮度 {UiTheme.SecondaryPanelFill.Luma}");
        Assert.True(UiTheme.SecondaryText.Luma - UiTheme.SecondaryPanelFill.Luma >= 160, $"深木正文对比 {UiTheme.SecondaryText.Luma - UiTheme.SecondaryPanelFill.Luma}");

        // 四方阵营浅底墨色同样保持高可读对比（解决金方在浅底偏淡的问题）
        for (int p = 0; p < 4; p++)
        {
            Rgba ink = UiTheme.FactionInkOnPaper(new PlayerId(p));
            Assert.True(UiTheme.PanelFill.Luma - ink.Luma >= 120, $"P{p} 浅底墨色对比 {UiTheme.PanelFill.Luma - ink.Luma}");
        }

        Assert.True(UiTheme.ButtonHeightPx < UiTheme.MobileStyleButtonHeightPx);
        Assert.InRange(UiTheme.BodyFontPx, 12, 16);
    }
}
