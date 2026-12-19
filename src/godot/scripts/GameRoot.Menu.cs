using System.Linq;
using Godot;
using Siege.Core.Board;
using Siege.Core.Match;
using Siege.Core.Scoring;
using Siege.Presentation.MapSelect;

namespace Siege.Godot;

/// <summary>
/// 对局内菜单与回到首页 / 再来一局（home-settings 裁决 11 / 12）：右上角「菜单」→ 继续 / 设置（复用设置页）/ 回到首页 / 退出游戏；
/// 结果框（经典结果框、新玩法清算总结之后）的「回到首页」「再来一局」。离开对局一律经 <c>ConfirmLeave</c>（与关窗同一个守卫与文案）。
/// </summary>
/// <remarks>
/// <para>回到首页 = 记下去处（静态 <see cref="PendingHome"/>，表现层的 <see cref="HomeReturn"/>）后 <c>ReloadCurrentScene</c>：新场景的 <c>_Ready</c> 读到后无视 <c>--map=</c> 进首页并预选；
/// 小图再来一局直接开局。场景重载后实例字段全部重建，只有这个静态值跨过去，读后即清空。对局中途回首页按中途退出处理：在途记录留在档案里，下次带入面板按中途退出结算（与关窗一致）。</para>
/// <para><c>--auto-demo --home-check</c>：跑满 2 个回合后经菜单（打开 → 设置 → 关设置 → 继续 → 再打开 → 回到首页）重载，重载后核对首页打开、选择保持再退出。
/// <c>--shot-menu</c> / <c>--shot-result</c>（与 <c>--auto-demo --screenshot=</c> 同用）：截图前打开菜单 / 在中央画一份示例结果框。</para>
/// <para>变异验证（第二期实跑）：<c>_Ready</c> 里"有去处即强制进首页"的分支失效 → 重载后落回对局，自检打印"重载后没有进首页"并以 1 退出（不会反复重载）。</para>
/// </remarks>
public sealed partial class GameRoot
{
    /// <summary>自检里经菜单回到首页之前要跑满的回合数。</summary>
    private const int HomeCheckRounds = 2;

    /// <summary>重载场景之后要去的首页（回到首页 / 再来一局时写入，新场景读后清空）。</summary>
    private static HomeReturn? PendingHome { get; set; }

    /// <summary>
    /// <c>--home-check</c> 已经从对局里离开（重载之前置位，新场景读后清空）：新场景据此只做核对——重载后没进首页 / 没直接开局（去处丢了）就以 1 退出，
    /// 不会把离开那几步再走一遍而反复重载。去处本身（<see cref="PendingHome"/>）正是被测对象，不能拿它当"已离开"的标记。
    /// </summary>
    private static bool HomeCheckLeft { get; set; }

    private bool _homeCheckLeft;

    /// <summary>本场景是回到首页 / 再来一局重载过来的：去处（<c>_Ready</c> 里从 <see cref="PendingHome"/> 取走）。</summary>
    private HomeReturn? _homeArrived;

    private bool _homeCheck;

    /// <summary><c>--home-replay</c>（与 <c>--home-check</c> 同用）：最后一步改走结果框的「再来一局」，小图重载后直接开局、核对开局而不是首页。</summary>
    private bool _homeReplay;
    private bool _shotMenu;
    private bool _shotResult;
    private int _homeCheckStep;

    /// <summary>读 <c>--home-check</c> / <c>--shot-menu</c> / <c>--shot-result</c>（在 <c>EnsureRecognized</c> 之前调用），并取走重载前记下的去处。</summary>
    private void ReadMenuArgs(LaunchArgs args)
    {
        _homeCheck = args.Flag("home-check");
        _homeReplay = args.Flag("home-replay");
        _shotMenu = args.Flag("shot-menu");
        _shotResult = args.Flag("shot-result");
        _homeArrived = PendingHome;
        PendingHome = null;
        _homeCheckLeft = HomeCheckLeft;
        HomeCheckLeft = false;
        if (_homeArrived is { } home)
        {
            string seatText = home.SeatZone is { } seat ? $" · {BirthZoneLabel.Number(seat)} 号出生点" : string.Empty;
            GD.Print($"[home] 场景重载：进首页，预选 {home.Choice.Mode} · {home.Choice.Players} 人 · {home.Choice.Difficulty}{seatText}，"
                + $"{(home.FreshSeed ? "换新种子" : $"沿用种子 {home.MapSeed}")}{(home.DirectStart ? "，直接开局" : string.Empty)}（命令行 --map= 不生效）");
        }
    }

    /// <summary>组合校验（结算之后、建局之前）：不合法即抛 <see cref="System.FormatException"/>，由 <c>_Ready</c> 以退出码 1 结束。</summary>
    private void CheckMenuArgs(bool mapSelect, int rounds)
    {
        if (_homeCheck && (!_autoDemo || mapSelect || _pickCheck || _simulMode || _screenshotFrame >= 0 || (rounds > 0 && rounds <= HomeCheckRounds)))
        {
            throw new System.FormatException($"--home-check 须与 --auto-demo 同用（不与 --map-select / --pick-check / --simul / --screenshot= 同用），且 --rounds= 为 0 或大于 {HomeCheckRounds}。");
        }

        if (_homeReplay && !_homeCheck)
        {
            throw new System.FormatException("--home-replay 须与 --auto-demo --home-check 同用。");
        }

        if ((_shotMenu || _shotResult) && (!_autoDemo || _screenshotFrame < 0 || mapSelect || _homeCheck || _shotRecruitCollapsed || (_shotMenu && _shotResult)))
        {
            throw new System.FormatException("--shot-menu / --shot-result 须与 --auto-demo 和 --screenshot= 同用，两者不同给，且不与 --map-select / --home-check / --shot-recruit-collapsed 同用。");
        }

        if (_shotResult && _simulMode)
        {
            throw new System.FormatException("--shot-result 是经典结果框；新玩法的清算总结用 --simul-endgame-preview=summary 截。");
        }
    }

    private void ConnectMenu()
    {
        _hud.MenuPressed += OpenMenu;
        _hud.MenuContinuePressed += CloseMenu;
        _hud.MenuTutorialPressed += OnMenuTutorial;
        _hud.MenuSettingsPressed += OpenSettings;   // 复用第一期的设置页：盖在菜单之上，关掉回到菜单
        _hud.MenuHomePressed += OnMenuHome;
        _hud.MenuQuitPressed += OnMenuQuit;
        _hud.ResultHomePressed += () => ConfirmLeave("确认回到首页", () => GoHome(replay: false));
        _hud.ResultReplayPressed += OnResultReplay;
    }

    private void OnResultReplay() => ConfirmLeave("确认再来一局", () => GoHome(replay: true));

    // 菜单的按钮入口（具名：自检与按钮走同一入口）。

    private void OpenMenu()
    {
        if (Selecting || Supplying)
        {
            return;
        }

        _hud.ShowMenu();
        _dirty = true;
    }

    private void CloseMenu()
    {
        _hud.HideMenu();
        _dirty = true;
    }

    private void OnMenuHome()
    {
        _hud.HideMenu();   // 先撤菜单再弹确认：确认框不能压在菜单的压暗层底下
        ConfirmLeave("确认回到首页", () => GoHome(replay: false));
    }

    private void OnMenuTutorial()
    {
        _hud.HideMenu();
        if (TutorialActive)
        {
            StartTutorialLesson(0);
            return;
        }

        ConfirmLeave("确认进入新手引导", EnterTutorialViaReload);
    }

    private void OnMenuQuit()
    {
        _hud.HideMenu();
        ConfirmLeave("确认退出", () => GetTree().Quit());
    }

    /// <summary>离开的这一局的选择与地图种子：地图标识 + 玩法 + 难度；不是链接图（不应发生）即缺省选择、新种子。</summary>
    private (NewGameChoice Choice, ulong MapSeed) CurrentChoice()
    {
        try
        {
            return HomeReturn.FromMatch(CurrentMap.Id, GameMode.Simul, _difficulty);
        }
        catch (System.FormatException)
        {
            return (NewGameChoice.Default with { Difficulty = _difficulty }, NewMapSeed());
        }
    }

    /// <summary>离开那一局本机所在的出生座位编号（0 起）；未锁定时为 <c>null</c>。</summary>
    private int? CurrentSeatZone()
    {
        System.Collections.Generic.IReadOnlyDictionary<int, PlayerId> owners = _simul is not null ? _simul.ZoneOwners : _session.ZoneOwners;
        PlayerId me = _simul is not null ? _simul.Me : _session.Me;
        foreach ((int zone, PlayerId owner) in owners)
        {
            if (owner == me)
            {
                return zone;
            }
        }

        return null;
    }

    /// <summary>
    /// 回到首页（<paramref name="replay"/> 为假）/ 再来一局：记下去处、关窗不再提示（离开即中途退出，在途记录留给下次结算），停掉本场景的推进与输入，重载场景。
    /// 重载推迟到本帧末尾（<c>ReloadCurrentScene</c> 会立即把本场景摘出场景树，本帧余下的处理再取场景树就是空的）；重载失败（不应发生）时清掉去处、恢复推进，留在对局里。
    /// </summary>
    private void GoHome(bool replay)
    {
        (NewGameChoice choice, ulong seed) = CurrentChoice();
        int? seatZone = CurrentSeatZone();
        HomeReturn target = replay ? HomeReturn.Replay(choice, seed, seatZone) : HomeReturn.Home(choice, seed, seatZone);
        PendingHome = target;
        GetTree().AutoAcceptQuit = true;
        SetProcess(false);
        SetProcessInput(false);
        SetProcessUnhandledInput(false);
        GD.Print($"[home] {(replay ? "再来一局" : "回到首页")}：离开 {CurrentMap.Id}（第 {CurrentRound} 回合），本帧末重载场景");
        Callable.From(ReloadForHome).CallDeferred();
    }

    private void ReloadForHome()
    {
        Error error = GetTree().ReloadCurrentScene();
        if (error == Error.Ok)
        {
            return;
        }

        PendingHome = null;
        SetProcess(true);
        SetProcessInput(true);
        SetProcessUnhandledInput(true);
        GD.PrintErr($"[home] 重载场景失败（{error}），留在对局里。");
        if (Unattended)
        {
            QuitChecked(1);
        }
    }

    /// <summary>
    /// <c>--home-check</c> 重载之前（对局里，每帧一步）：跑满 <see cref="HomeCheckRounds"/> 个回合后，经与按钮同一组入口打开菜单 → 从菜单开设置 → 关设置 → 继续 → 再打开 → 回到首页。
    /// 返回 <c>true</c> 表示这一帧由自检接管（不推进对局）。任一步不符即以 1 退出。
    /// </summary>
    private bool StepHomeCheckLeave()
    {
        if (_homeCheckLeft)
        {
            if (_homeArrived is { DirectStart: true })
            {
                StepHomeCheckReplayed();   // 小图再来一局重载过来、已直接开局：核对后退出
            }
            else
            {
                // 已经离开过、重载后却又在对局里（去处丢了，或该停首页的没停）：失败，不再走一遍离开。
                GD.PrintErr($"[home-check] 自检失败：重载后没有进首页，也不是小图再来一局的直接开局（去处 {(_homeArrived is null ? "丢失" : "要求停在首页")}），停在对局 {CurrentMap.Id}。");
                SetProcess(false);
                QuitChecked(1);
            }

            return true;
        }

        if (_session.Match.MajorRound <= HomeCheckRounds || _session.AwaitingZone)
        {
            return false;
        }

        int step = _homeCheckStep++;
        string what;
        bool ok;
        switch (step)
        {
            case 0:
                OpenMenu();
                RefreshViews();
                Rect2 button = _hud.MenuButtonRect;
                bool clear = !button.Intersects(_hud.RankPanelRect);
                what = $"点「菜单」：菜单{(_hud.MenuOpen ? "已开" : "没开")}，按钮 ({button.Position.X:0}, {button.Position.Y:0}) {button.Size.X:0}×{button.Size.Y:0}{(clear ? "，不压势力排名" : "，压住了势力排名")}";
                ok = _hud.MenuOpen && _hud.MenuButtonVisible && clear;
                break;
            case 1:
                OpenSettings();   // 与菜单「设置」同一入口
                what = "菜单里点「设置」：设置页盖在菜单之上";
                ok = _hud.SettingsOpen && _hud.MenuOpen && _settingsStore is null;
                break;
            case 2:
                CloseSettings();
                what = "关闭设置页：回到菜单";
                ok = !_hud.SettingsOpen && _hud.MenuOpen;
                break;
            case 3:
                CloseMenu();   // 与「继续」同一入口
                what = "点「继续」：菜单关闭";
                ok = !_hud.MenuOpen;
                break;
            case 4 when _homeReplay:
                (NewGameChoice again, ulong previous) = CurrentChoice();
                int? replaySeat = CurrentSeatZone();
                bool calm = LeaveWarning() is null && _audit.AllOk && !_flagCheckFailed && (_engineErrors?.Count ?? 0) == 0;
                OnResultReplay();   // 与结果框「再来一局」同一入口（对局未终局也可走：守卫只看带入）
                HomeReturn? replay = PendingHome;
                HomeCheckLeft = replay is not null;
                what = $"点「再来一局」（没有带入、不弹确认）：去处 {replay?.Choice.Mode} · {replay?.Choice.Players} 人"
                    + $"{(replay?.SeatZone is { } rs ? $" · {BirthZoneLabel.Number(rs)} 号出生点" : string.Empty)}，{(replay?.DirectStart == true ? "直接开局" : "回首页")}";
                ok = calm && !_hud.ConfirmOpen && replay is not null && replay == HomeReturn.Replay(again, previous, replaySeat)
                    && replay.DirectStart && replay.SeatZone == replaySeat;
                break;
            default:
                OpenMenu();
                (NewGameChoice choice, ulong seed) = CurrentChoice();
                int? homeSeat = CurrentSeatZone();
                bool quiet = LeaveWarning() is null && _audit.AllOk && !_flagCheckFailed && (_engineErrors?.Count ?? 0) == 0;   // 重载后计数器重建：重载前的引擎错误在这里算进去
                OnMenuHome();   // 与「回到首页」同一入口
                HomeReturn? pending = PendingHome;
                HomeCheckLeft = pending is not null;
                what = $"点「回到首页」（第 {_session.Match.MajorRound} 回合，没有带入、不弹确认）：去处 {pending?.Choice.Mode} · {pending?.Choice.Players} 人 · 种子 {pending?.MapSeed}";
                ok = quiet && !_hud.MenuOpen && !_hud.ConfirmOpen && pending == HomeReturn.Home(choice, seed, homeSeat) && GetTree().AutoAcceptQuit;
                break;
        }

        GD.Print($"[home-check] 第 {step} 步「{what}」：{(ok ? "通过" : "失败")}");
        if (!ok)
        {
            GD.PrintErr($"[home-check] 自检失败于「{what}」。");
            PendingHome = null;
            HomeCheckLeft = false;
            SetProcess(false);
            QuitChecked(1);
        }

        return true;
    }

    /// <summary>
    /// <c>--home-check</c> 重载之后（首页的第一帧）：核对首页已打开（无视了命令行 <c>--map=</c>）、玩法 / 人数 / 尺寸 / 难度 / 种子与离开时相同、对局面板与菜单不在、
    /// 没有设置存取、关窗不提示、重装的按键没有重复事件，然后退出（0 = 通过）。
    /// </summary>
    private void StepHomeCheckArrived()
    {
        HomeReturn home = _homeArrived!;
        RefreshViews();
        MapSelectModel model = _select!;
        int confirmEvents = InputMap.ActionGetEvents(InputBindings.ConfirmAction).Count;
        int? expectedSeat = home.SeatZone is { } s && _seatPick.HasSeat(s) ? s : _seatPick.DefaultZone;
        bool ok = _homeCheckLeft && !home.DirectStart && Selecting && _hud.MapSelectOpen && !_hud.MenuOpen && !_hud.MenuButtonVisible
            && model.Mode == home.Choice.Mode && model.Players == home.Choice.Players
            && model.Difficulty == home.Choice.Difficulty && (home.FreshSeed ? model.MapSeed != home.MapSeed : model.MapSeed == home.MapSeed) && _session.Match.Map.Id == model.CurrentId
            && _seatPick.PickedZone == expectedSeat
            && _settingsStore is null && GetTree().AutoAcceptQuit && confirmEvents == 2;
        GD.Print($"[home-check] 重载后：首页{(_hud.MapSelectOpen ? "已打开" : "没打开")}，{model.CurrentId}（{model.Mode}，{model.Difficulty}，{(home.FreshSeed ? $"上一局种子 {home.MapSeed}，已换新" : "种子沿用")}，预选 {(_seatPick.PickedZone is { } pz ? BirthZoneLabel.Number(pz).ToString() : "无")} 号位），"
            + $"菜单按钮{(_hud.MenuButtonVisible ? "残留" : "已随对局面板隐藏")}，确认键事件 {confirmEvents} 个：{(ok ? "通过" : "失败")}");
        SetProcess(false);
        QuitChecked(ok ? 0 : 1);
    }

    /// <summary>
    /// <c>--home-check --home-replay</c> 重载之后（小图再来一局已在 <c>_Ready</c> 里直接开局，这是对局的第一帧）：核对没有停在首页、玩法 / 人数 / 尺寸 / 难度 / 出生座位与离开时相同、
    /// 地图种子换了新的、对局面板与「菜单」按钮在，然后退出（0 = 通过）。大图的再来一局停在首页，由 <see cref="StepHomeCheckArrived"/> 核对（种子换新）。
    /// </summary>
    private void StepHomeCheckReplayed()
    {
        HomeReturn home = _homeArrived!;
        RefreshViews();
        (ulong seed, int players, _) = Siege.Core.Board.Maps.LinkMapId.Parse(CurrentMap.Id);
        int expectedSeat = home.SeatZone is { } s && s >= 0 && s < CurrentMap.BirthZones.Length ? s : 0;
        bool seatOk = _simul is not null
            && _simul.ZoneOwners.TryGetValue(expectedSeat, out PlayerId owner)
            && owner == _simul.Me;
        bool ok = _homeCheckLeft && home.DirectStart && !Selecting && _hud.MenuButtonVisible && !_hud.MapSelectOpen
            && (_simulMode ? GameMode.Simul : GameMode.Classic) == home.Choice.Mode && players == home.Choice.Players
            && _difficulty == home.Choice.Difficulty && seed != home.MapSeed && _homeChoice is { IsConfirmed: true }
            && seatOk && GetTree().AutoAcceptQuit;
        GD.Print($"[home-check] 再来一局重载后：直接开局 {CurrentMap.Id}（上一局种子 {home.MapSeed}，预期 {BirthZoneLabel.Number(expectedSeat)} 号位，{(seatOk ? "本机在位" : "座位不符")}），{(Selecting ? "停在首页" : "未停在首页")}，"
            + $"菜单按钮{(_hud.MenuButtonVisible ? "在" : "不在")}：{(ok ? "通过" : "失败")}");
        SetProcess(false);
        QuitChecked(ok ? 0 : 1);
    }

    /// <summary>截图前（对局面板刷新之后）：<c>--shot-menu</c> 打开菜单；<c>--shot-result</c> 在中央画一份示例结果框（本局玩家、示例势力，带按钮行）。都打一行取景自证。</summary>
    private void ShowMenuShots()
    {
        if (_shotMenu)
        {
            OpenMenu();
            Rect2 menu = _hud.MenuRect;
            Rect2 button = _hud.MenuButtonRect;
            Rect2 rank = _hud.RankPanelRect;
            GD.Print($"[home] 截图：菜单 {(_hud.MenuOpen ? $"开 ({menu.Position.X:0}, {menu.Position.Y:0}) {menu.Size.X:0}×{menu.Size.Y:0}" : "关")}，"
                + $"「菜单」按钮 ({button.Position.X:0}, {button.Position.Y:0}) {button.Size.X:0}×{button.Size.Y:0}，势力排名左缘 {rank.Position.X:0}");
        }

        if (_shotResult)
        {
            PlayerId[] players = [.. _session.Match.Players];
            // 示例名次按座次手排（势力递减、名次 1..n），不经名次比较链——Godot 层不调用规则计算入口。
            Standing[] standings = [.. players.Select((p, i) => new Standing(i + 1, p, StandingGroup.Finisher,
                new StandingInput(p, PlayerStatus.Active, 1000 * (players.Length - i), i == 0 ? 2 : 0, 30 - (5 * i), 40 - (6 * i), null)))];
            var sample = new MatchResult(EndReason.LastBattlefieldSettled, _session.Match.MajorRound, [.. standings]);
            _hud.ShowResultPreview(sample, _session.Me);
            Rect2 center = _hud.CenterRect;
            GD.Print($"[home] 截图：示例结果框（{players.Length} 人，只做展示）({center.Position.X:0}, {center.Position.Y:0}) {center.Size.X:0}×{center.Size.Y:0}");
        }
    }
}
