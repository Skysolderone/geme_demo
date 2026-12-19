using System;
using Godot;
using Siege.Core.Board;
using Siege.Core.Match;
using Siege.Presentation.Style;

namespace Siege.Godot;

/// <summary>
/// 对局内菜单与结果框按钮（home-settings 裁决 11 / 12）：对局面板右上角「菜单」按钮 → 居中覆盖面板（继续 / 设置 / 回到首页 / 退出游戏）；
/// 经典结果框与新玩法清算总结底部的「回到首页」「再来一局」。
/// </summary>
/// <remarks>
/// 本类只摆放与转发点击：离开对局要不要二次确认、回到哪里、种子换不换，都在主场景（<c>GameRoot.Menu</c>）与表现层的 <c>HomeReturn</c>。
/// 「菜单」按钮挂在对局面板根节点下，随对局面板一起在首页 / 带入面板阶段隐藏；覆盖面板第一次打开时才搭，之后只改显隐。不加按键（Esc 保持原含义）。
/// </remarks>
public sealed partial class Hud
{
    private Button _menuButton = null!;
    private Control? _menuRoot;
    private PanelContainer? _menuPanel;

    /// <summary>点对局面板右上角的「菜单」。</summary>
    public event Action? MenuPressed;

    /// <summary>菜单里点「继续」。</summary>
    public event Action? MenuContinuePressed;

    /// <summary>菜单里点「玩法图鉴」。</summary>
    public event Action? MenuCodexPressed;

    /// <summary>菜单里点「新手引导」。</summary>
    public event Action? MenuTutorialPressed;

    /// <summary>菜单里点「设置」。</summary>
    public event Action? MenuSettingsPressed;

    /// <summary>菜单里点「回到首页」。</summary>
    public event Action? MenuHomePressed;

    /// <summary>菜单里点「退出游戏」。</summary>
    public event Action? MenuQuitPressed;

    /// <summary>结果框里点「回到首页」。</summary>
    public event Action? ResultHomePressed;

    /// <summary>结果框里点「再来一局」。</summary>
    public event Action? ResultReplayPressed;

    /// <summary>菜单覆盖面板此刻是否显示（自检探针）。</summary>
    public bool MenuOpen => _menuRoot is { Visible: true };

    /// <summary>「菜单」按钮此刻是否可见（随对局面板）。</summary>
    public bool MenuButtonVisible => _menuButton.IsVisibleInTree();

    /// <summary>「菜单」按钮在屏幕上的矩形（截图取景自证：不压势力排名面板）。</summary>
    public Rect2 MenuButtonRect => _menuButton.GetGlobalRect();

    /// <summary>菜单面板在屏幕上的矩形（截图取景自证）。</summary>
    public Rect2 MenuRect => _menuPanel?.GetGlobalRect() ?? default;

    /// <summary>
    /// 对局面板右上角的「菜单」按钮：势力排名面板（右缘 −14、左缘 −300）的左侧，顶边与它对齐；横向落在顶部行动顺序条（画布中心 ±290）与排名面板之间的空白里。
    /// </summary>
    private void BuildMenuButton()
    {
        _menuButton = Ui.Action("菜单", 80);
        _menuButton.TooltipText = "继续 / 设置 / 回到首页 / 退出游戏";
        Ui.Anchor(_menuButton, 1f, 0f, -396f, 14f, -312f, 48f);
        _menuButton.Pressed += () => MenuPressed?.Invoke();
        _root.AddChild(_menuButton);
    }

    /// <summary>打开菜单（盖在对局面板之上；设置页从菜单打开时再盖在菜单之上）。</summary>
    public void ShowMenu()
    {
        if (_menuRoot is null)
        {
            BuildMenu();
        }

        MoveChild(_menuRoot!, GetChildCount() - 1);
        _menuRoot!.Visible = true;
    }

    /// <summary>关闭菜单（只隐藏，节点留着下次再用）。</summary>
    public void HideMenu()
    {
        if (_menuRoot is not null)
        {
            _menuRoot.Visible = false;
        }
    }

    private void BuildMenu()
    {
        // 整屏一层：暖暗褐半透明压暗并接住鼠标（菜单开着时点不到下面的对局面板与地图），面板居中。
        _menuRoot = new Control { Name = "Menu", MouseFilter = Control.MouseFilterEnum.Stop, Theme = Ui.BuildTheme(), Visible = false };
        _menuRoot.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_menuRoot);
        var dim = new ColorRect { Color = new Color(0.10f, 0.08f, 0.07f, 0.52f), MouseFilter = Control.MouseFilterEnum.Ignore };
        dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _menuRoot.AddChild(dim);

        (PanelContainer panel, VBoxContainer body) = Ui.Panel(PanelTier.Primary, UiTheme.Space5, UiTheme.Space3);
        Ui.Anchor(panel, 0.5f, 0.5f, -156f, -194f, 156f, -194f);
        panel.GrowVertical = Control.GrowDirection.End;
        _menuRoot.AddChild(panel);
        _menuPanel = panel;

        (PanelContainer titleBar, VBoxContainer titleBody) = Ui.Panel(PanelTier.Secondary, UiTheme.Space3, UiTheme.Space0);
        Label title = Ui.Text("菜单", Ui.PanelTop, UiTheme.Title);
        title.AddThemeFontOverride("font", Ui.ChineseBoldFont);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        titleBody.AddChild(title);
        body.AddChild(titleBar);
        body.AddChild(Ui.Text("对局不会暂停。", Ui.MutedText, UiTheme.BodyFontPx - 2));
        Button resume = MenuItem(body, "继续", () => MenuContinuePressed?.Invoke());
        Ui.Primary(resume);
        MenuItem(body, "玩法图鉴", () => MenuCodexPressed?.Invoke());
        MenuItem(body, "新手引导", () => MenuTutorialPressed?.Invoke());
        MenuItem(body, "设置", () => MenuSettingsPressed?.Invoke());
        MenuItem(body, "回到首页", () => MenuHomePressed?.Invoke());
        Button quit = MenuItem(body, "退出游戏", () => MenuQuitPressed?.Invoke());
        Ui.Danger(quit);
    }

    private static Button MenuItem(VBoxContainer body, string text, Action pressed)
    {
        Button button = Ui.Action(text);
        button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        button.Pressed += pressed;
        body.AddChild(button);
        return button;
    }

    /// <summary>结果框底部一行：「回到首页」与「再来一局」（经典结果框、新玩法清算总结共用）。</summary>
    private void AddResultButtons(VBoxContainer body)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", UiTheme.Space2);
        Button home = Ui.Action("回到首页");
        home.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        home.Pressed += () => ResultHomePressed?.Invoke();
        row.AddChild(home);
        Button replay = Ui.Action("再来一局");
        Ui.Primary(replay);
        replay.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        replay.Pressed += () => ResultReplayPressed?.Invoke();
        row.AddChild(replay);
        body.AddChild(Ui.OrnateDivider(8f));
        body.AddChild(row);
    }

    /// <summary>
    /// <c>--shot-result</c> 截图：把一份示例结果画进中央结果框（与终局时同一个构建方法，带按钮行），只做展示；下一次对局面板刷新即被覆盖（截图流程已冻结刷新）。
    /// </summary>
    public void ShowResultPreview(MatchResult result, PlayerId me)
    {
        ArgumentNullException.ThrowIfNull(result);
        Ui.Clear(_centerBody);
        CenterBox(0.5f, ResultWidthPx, ResultHeightOf(result));
        BuildResult(result, me);
        _centerPanel.Visible = true;
    }

    /// <summary>经典结果框的宽度。</summary>
    private const float ResultWidthPx = 700f;

    /// <summary>经典结果框的高度：原 220（标题、结局、名次行）加按钮行。</summary>
    private static float ResultHeightOf(MatchResult result) => 220f + 52f + (Math.Max(0, result.Standings.Length - 4) * 26f);
}
