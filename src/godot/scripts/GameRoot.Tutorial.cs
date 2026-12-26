using System.Collections.Immutable;
using System.Linq;
using Godot;
using Siege.Core.Board;
using Siege.Core.Board.Maps;
using Siege.Core.Simul;
using Siege.Presentation.Camera;
using Siege.Presentation.MapSelect;
using Siege.Presentation.Tutorial;

namespace Siege.Godot;

/// <summary>
/// 新手引导（12-18-simul-tutorial）主场景接线：
/// 从主标题页或对局内菜单手动进入 3 关独立预设教学沙盘；共用真实 <see cref="SimulSession"/> 与三阶段战斗演出，
/// 全程不接局外档案（<c>profile.json</c>）、不写 <c>settings.cfg</c>。
/// 支持 <c>--tutorial-check</c>（无头自动跑通 3 关）与 <c>--shot-tutorial=1|2|3</c>（配合 <c>--screenshot=</c> 取图）。
/// </summary>
public sealed partial class GameRoot
{
    private static bool PendingTutorial { get; set; }

    private readonly TutorialController _tutorial = new();
    private bool _tutorialMode;
    private bool _tutorialCheck;
    private int _shotTutorialLesson;
    private bool _tutorialSettledThisLesson;
    private int _tutorialLastConflicts;
    private int _tutorialLastCaptures;
    private int _tutorialCheckStep;
    private int _tutorialCheckFrames;
    private int _tutorialCheckFailures;

    private bool TutorialActive => _tutorialMode && _tutorial.IsActive;

    private void ReadTutorialArgs(LaunchArgs args)
    {
        _tutorialCheck = args.Flag("tutorial-check");
        _shotTutorialLesson = args.Value<int>(
            "shot-tutorial",
            "教学关卡编号（1–3，须与 --screenshot= 同用）",
            t => int.TryParse(t, out int v) && v is >= 1 and <= 3 ? v : null) ?? 0;
    }

    private void CheckTutorialArgs(bool mapSelect)
    {
        if (_shotTutorialLesson > 0 && (_screenshotFrame < 0 || mapSelect || _tutorialCheck))
        {
            throw new System.FormatException("--shot-tutorial= 须与 --screenshot= 同用，且不与 --map-select / --tutorial-check 同用。");
        }

        if (_tutorialCheck && (mapSelect || _pickCheck || _homeCheck))
        {
            throw new System.FormatException("--tutorial-check 不与 --map-select / --pick-check / --home-check 同用。");
        }
    }

    private void ConnectTutorial()
    {
        _hud.TutorialRetryPressed += () =>
        {
            if (TutorialActive)
            {
                StartTutorialLesson(_tutorial.LessonIndex);
            }
        };
        _hud.TutorialLessonSelected += idx =>
        {
            if (idx >= 0 && idx < TutorialCatalog.Count)
            {
                StartTutorialLesson(idx);
            }
        };
        _hud.TutorialNextPressed += () =>
        {
            if (_tutorial.CurrentLesson is { } cur && cur.Index + 1 < TutorialCatalog.Count)
            {
                StartTutorialLesson(cur.Index + 1);
            }
        };
        _hud.TutorialExitToTitlePressed += ExitTutorialToTitle;
        _hud.TutorialStartRealMatchPressed += StartRealMatchFromTutorial;
    }

    private void StartTutorialFromTitle()
    {
        _titleOpen = false;
        _hud.HideTitle();
        StartTutorialLesson(0);
    }

    private void EnterTutorialViaReload()
    {
        PendingTutorial = true;
        PendingHome = null;
        GetTree().AutoAcceptQuit = true;
        SetProcess(false);
        SetProcessInput(false);
        SetProcessUnhandledInput(false);
        Callable.From(ReloadForHome).CallDeferred();
    }

    private void ExitTutorialToTitle()
    {
        MarkTutorialSeen(); // 离开教学视为主动跳过。
        PendingTutorial = false;
        PendingHome = null;
        GetTree().AutoAcceptQuit = true;
        SetProcess(false);
        SetProcessInput(false);
        SetProcessUnhandledInput(false);
        Callable.From(ReloadForHome).CallDeferred();
    }

    private void StartRealMatchFromTutorial()
    {
        PendingTutorial = false;
        PendingHome = HomeReturn.Home(NewGameChoice.Default, NewMapSeed());
        GetTree().AutoAcceptQuit = true;
        SetProcess(false);
        SetProcessInput(false);
        SetProcessUnhandledInput(false);
        Callable.From(ReloadForHome).CallDeferred();
    }

    private void StartTutorialLesson(int index)
    {
        TutorialLessonSpec lesson = _tutorial.BeginLesson(index);
        _tutorialMode = true;
        _tutorialSettledThisLesson = false;
        _tutorialLastConflicts = 0;
        _tutorialLastCaptures = 0;

        _titleOpen = false;
        _select = null;
        _hud.HideTitle();
        _hud.HideMapSelect();
        _hud.HideMenu();
        _hud.HideSettings();
        _hud.HideCodex();

        _simulMode = true;
        _simulShow.Skip();
        _board.ClearSimulShow();
        _hud.ClearSimulShow();
        _board.ClearTutorialTargets();
        _show = Siege.Presentation.Show.ShowTimeline.Finished;
        _flash = TurnFlash.None;
        _pendingFlash = TurnFlash.None;
        _hover = null;
        _aiTimer = 0d;

        MapData map = MapCatalog.Resolve(lesson.Setup.MapId);
        _simul = SimulSession.StartTutorial(map, lesson.Setup);
        _simulStartRound = _simul.Round;

        _board.SetFlagPreview(null, false);
        _board.SimulMode = true;
        _board.Build(_simul.World.Board(), _simul.ZoneOwners);
        FocusTutorialCell(lesson.FocusCoord);
        _board.UpdateStreaming();

        if (lesson.AutoOpenRecruit)
        {
            if (_tutorialCheck || _shotTutorialLesson > 0)
            {
                _simul.OpenRecruit();
                _simul.RecruitReveal.BeginRound(_simul.Round, _simul.RecruitPanel, skipBanner: true, instant: false);
                if (_shotTutorialLesson == 1)
                {
                    _simul.RecruitReveal.ClickCard(0);
                    _simul.RecruitReveal.ClickCard(1);
                    _simul.RecruitReveal.Advance(900);
                    _hud.StepSimulRecruitVisuals(_simul);
                }
            }
            else
            {
                _simul.BeginRecruitReveal(skipBanner: false, instant: false);
                _sounds?.PlayRecruitCues(_simul.RecruitReveal.DrainCues());
            }
        }

        SyncTutorialView();
        _dirty = true;
        GD.Print($"[tutorial] 启动第 {lesson.Index + 1}/{TutorialCatalog.Count} 关「{lesson.Title}」（地图 {map.Id}，第 {_simul.Round} 回合）");
    }

    private void FocusTutorialCell(Coord cell)
    {
        SyncAspect();
        (float cx, float cz) = _board.PlaneCenterOf(cell);
        float distance = Mathf.Clamp(11.5f, _board.Rig.Nearest, _board.Rig.Farthest);
        // 顶部挂着教学指引浮卡，将镜头注视点稍微向北（-Z）偏移，使目标格完整居中于浮卡下方视野。
        _board.Rig.Set(new CameraPose(cx, cz - 1.8f, distance));
        ApplyCamera("教学聚焦");
    }

    private void SyncTutorialView()
    {
        if (!TutorialActive || _simul is null)
        {
            return;
        }

        ImmutableArray<Coord> staged = [.. _simul.Staged.Select(p => p.Coord)];
        _tutorial.Sync(new TutorialProgressInput(
            Round: _simul.Round,
            RecruitPanelOpen: _simul.RecruitOpen,
            RecruitPickedCount: _simul.RecruitPickedCount,
            StagedCoords: staged,
            MySubmitted: _simul.MyPrepDone,
            ShowPlaying: SimulShowPlaying,
            SettledTargetRound: _tutorialSettledThisLesson,
            LastRoundConflicts: _tutorialLastConflicts,
            LastRoundCapturedStones: _tutorialLastCaptures));

        TutorialStepView view = _tutorial.BuildView(staged);
        if (view.IsGraduated)
        {
            MarkTutorialSeen();
        }

        _hud.RefreshTutorial(view);
        _board.SetTutorialTargets(view.HighlightCells);
    }

    private bool TutorialGuardBoardClick(Coord coord)
    {
        if (!TutorialActive || _simul is null)
        {
            return true;
        }

        ImmutableArray<Coord> staged = [.. _simul.Staged.Select(p => p.Coord)];
        if (_tutorial.AllowBoardClick(coord, staged))
        {
            return true;
        }

        SyncTutorialView();
        return false;
    }

    private bool TutorialGuardSubmit()
    {
        if (!TutorialActive || _simul is null)
        {
            return true;
        }

        ImmutableArray<Coord> staged = [.. _simul.Staged.Select(p => p.Coord)];
        if (_tutorial.AllowSubmit(staged))
        {
            return true;
        }

        SyncTutorialView();
        return false;
    }

    private bool TutorialGuardSkip()
    {
        if (!TutorialActive)
        {
            return true;
        }

        _tutorial.AllowSkipDeploy();
        SyncTutorialView();
        return false;
    }

    private void OnTutorialRecruitPicked()
    {
        if (!TutorialActive || _simul is null)
        {
            return;
        }

        if (_simul.RecruitPickedCount >= TutorialCatalog.DefaultFreeRecruitPicks && _simul.RecruitOpen)
        {
            _simul.CloseRecruit();
        }

        SyncTutorialView();
    }

    private void OnTutorialRoundSettled(SimulRoundReport report)
    {
        if (!TutorialActive)
        {
            return;
        }

        _tutorialSettledThisLesson = true;
        _tutorialLastConflicts = report.Conflicts.Length;
        _tutorialLastCaptures = report.Captures.Sum(c => c.Removed.Length);
    }

    private void PlayTutorialAi(PlayerId ai)
    {
        if (_simul is null || _tutorial.CurrentLesson is not { } lesson)
        {
            return;
        }

        _simul.PlayScriptedAi(ai, lesson.ScriptedRivalPlacements);
    }

    private void TutorialCheckLine(bool ok, string what)
    {
        if (!ok)
        {
            _tutorialCheckFailures++;
        }

        GD.Print($"[tutorial-check] {(ok ? "通过" : "失败")}：{what}");
    }

    /// <summary>无头自检 <c>--tutorial-check</c>：自动依次跑通 3 关教学全流程并校验确定性结果。</summary>
    private bool StepTutorialCheck()
    {
        const int Budget = 10_000;
        if (++_tutorialCheckFrames > Budget)
        {
            TutorialCheckLine(false, $"{Budget} 帧内未完成教学自检");
            FinishTutorialCheck();
            return true;
        }

        if (_simul is null || !TutorialActive)
        {
            StartTutorialLesson(0);
            return true;
        }

        SimulSession s = _simul;
        switch (_tutorialCheckStep)
        {
            case 0:
                TutorialCheckLine(_tutorial.LessonIndex == 0 && _tutorial.Step == TutorialStepKind.RecruitPick, "第 1 关启动处于盲盒征召步骤");
                _simul.RevealAllRecruit();
                // 队列逐张触发翻牌，Advance 每次按队列开翻一张，循环推进直至全部翻正
                for (int i = 0; i < 6; i++)
                {
                    _simul.RecruitReveal.Advance(1000);
                }

                _simul.ClickRecruitCard(1); // 哨塔（占满第 3 个类型槽）
                OnTutorialRecruitPicked();
                _simul.ClickRecruitCard(0); // 盾卫（已持有）
                OnTutorialRecruitPicked();
                _simul.ClickRecruitCard(2); // 筑工（已持有）
                OnTutorialRecruitPicked();
                TutorialCheckLine(!s.RecruitOpen && _tutorial.Step == TutorialStepKind.StageTargets, $"选满 3 张盲盒后自动收起并进入部署步骤（已选 {s.RecruitPickedCount}）");
                _tutorialCheckStep++;
                return true;

            case 1:
                OnBoardClickedSimul(Coord.Parse("F9"));
                TutorialCheckLine(s.Staged.IsEmpty && _tutorial.Feedback.Length > 0, $"点非目标格 F9 被软拦截（{_tutorial.Feedback}）");
                OnBoardClickedSimul(Coord.Parse("E9"));
                OnBoardClickedSimul(Coord.Parse("G9"));
                SyncTutorialView();
                TutorialCheckLine(s.Staged.Length == 2 && _tutorial.Step == TutorialStepKind.SubmitRound, "暂放 E9 与 G9 后进入提交步骤");
                if (TutorialGuardSubmit())
                {
                    s.Submit();
                }
                _tutorialCheckStep++;
                return true;

            case 2:
                if (!_tutorialSettledThisLesson || SimulShowPlaying)
                {
                    return false;
                }

                SyncTutorialView();
                TutorialCheckLine(_tutorial.Step == TutorialStepKind.LessonComplete && s.Reports[0].Landed.Length == 3, "第 1 关完成并进入过关弹窗");
                StartTutorialLesson(1);
                _tutorialCheckStep++;
                return true;

            case 3:
                TutorialCheckLine(_tutorial.LessonIndex == 1 && s.Round == 4, "第 2 关启动处于第 4 回合全图解禁");
                OnBoardClickedSimul(Coord.Parse("O6"));
                SyncTutorialView();
                if (TutorialGuardSubmit())
                {
                    s.Submit();
                }
                _tutorialCheckStep++;
                return true;

            case 4:
                if (!_tutorialSettledThisLesson || SimulShowPlaying)
                {
                    return false;
                }

                SimulRoundReport r2 = s.Reports[0];
                TutorialCheckLine(
                    r2.Conflicts.Length == 1 && r2.DiceRolled == 0 && r2.Conflicts[0].Winner == s.Me,
                    $"第 2 关确定性冲突胜出（冲突 {r2.Conflicts.Length}、掷骰 {r2.DiceRolled}、胜者 {r2.Conflicts[0].Winner}）");
                StartTutorialLesson(2);
                _tutorialCheckStep++;
                return true;

            case 5:
                TutorialCheckLine(_tutorial.LessonIndex == 2 && s.Round == 4, "第 3 关启动处于第 4 回合合围局");
                OnBoardClickedSimul(Coord.Parse("O4"));
                OnBoardClickedSimul(Coord.Parse("O7"));
                SyncTutorialView();
                if (TutorialGuardSubmit())
                {
                    s.Submit();
                }
                _tutorialCheckStep++;
                return true;

            default:
                if (!_tutorialSettledThisLesson || SimulShowPlaying)
                {
                    return false;
                }

                SyncTutorialView();
                int removed = s.Reports[0].Captures.Sum(c => c.Removed.Length);
                TutorialCheckLine(
                    removed == 2 && _tutorial.Step == TutorialStepKind.Graduated && _hud.TutorialModalOpen,
                    $"第 3 关确定性围杀提子 {removed} 枚并进入结业弹窗");
                FinishTutorialCheck();
                return true;
        }
    }

    private void FinishTutorialCheck()
    {
        bool ok = _tutorialCheckFailures == 0;
        GD.Print($"[tutorial-check] 总结：{(ok ? "全部通过" : $"失败 {_tutorialCheckFailures} 项")}（共 {_tutorialCheckFrames} 帧）");
        SetProcess(false);
        QuitChecked(ok ? 0 : 1);
    }
}
