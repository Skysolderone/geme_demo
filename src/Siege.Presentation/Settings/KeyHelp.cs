using System.Collections.Immutable;
using Siege.Presentation.Layers;

namespace Siege.Presentation.Settings;

/// <summary>按键一览的一行：键、作用，以及它对应的图形版输入动作名（<c>InputBindings</c> 注册的动作；鼠标滚轮、F12 等直接处理的键没有动作名）。</summary>
public sealed record KeyHelpRow(string Keys, string Effect, ImmutableArray<string> Actions);

/// <summary>
/// 设置页「关于」里的按键一览（home-settings 裁决 8）：与图形版 <c>InputBindings</c> 注册的键鼠动作一一对应——每个键鼠动作恰好出现在一行里
/// （源码扫描测试核对条数与不重复，Godot 侧自检再按运行时 InputMap 核对一遍）。手柄绑定不列。
/// </summary>
public static class KeyHelp
{
    /// <summary>信息层键位的键鼠动作名（与 <c>InputBindings.Install</c> 拼出的 <c>siege_layer_&lt;层&gt;_kbm</c> 同一写法）。</summary>
    public static string LayerAction(TacticalLayer layer) => $"siege_layer_{layer}_kbm";

    /// <summary>全部行（展示顺序）。</summary>
    public static ImmutableArray<KeyHelpRow> Rows { get; } =
    [
        new("1 / 2 / 3 / 4", "信息层：盘面 / 势力 / 信物 / 顺序", [LayerAction(TacticalLayer.Board), LayerAction(TacticalLayer.Power), LayerAction(TacticalLayer.Relics), LayerAction(TacticalLayer.Order)]),
        new("T", "信息层在「按住显示」与「点击切换」之间切换", ["siege_layer_mode"]),
        new("Tab", "盘面层换一种读法", ["siege_board_reading"]),
        new("H", "全员手牌信息面板", ["siege_hand_panel"]),
        new("V", "征募面板收起 / 展开", ["siege_recruit_collapse"]),
        new("R", "新玩法：信物插槽面板", ["siege_relic_panel"]),
        new("E", "轮换匠人的改造目标", ["siege_cycle_edit"]),
        new("Enter", "确认本批部署", ["siege_confirm"]),
        new("P", "Pass", ["siege_pass"]),
        new("鼠标右键", "撤回暂放", ["siege_unstage"]),
        new("Esc", "返回 / 关闭当前层与面板", ["siege_back"]),
        new("W A S D / 方向键", "平移镜头（指针贴到窗口边缘同样平移）", ["siege_camera_left", "siege_camera_right", "siege_camera_up", "siege_camera_down"]),
        new("空格", "镜头回到自己的出生地；演出中按住提速", ["siege_camera_home"]),
        new("M", "全局预览开 / 关", ["siege_camera_overview"]),
        new("F", "跟随对手镜头开 / 关", ["siege_camera_follow"]),
        new("鼠标左键", "选格、部署；按住拖动镜头；演出中按住提速", []),
        new("滚轮", "缩放镜头", []),
        new("F12", "截图（存到用户数据目录）", []),
    ];

    /// <summary>每行一句"键　作用"。</summary>
    public static ImmutableArray<string> Lines { get; } = [.. Rows.Select(r => $"{r.Keys}　{r.Effect}")];
}
