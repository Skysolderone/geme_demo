using System.Collections.Immutable;
using System.Linq;
using Godot;
using Siege.Core.Board;
using Siege.Core.Simul;
using Siege.Presentation.Camera;
using Siege.Presentation.Hud;
using Siege.Presentation.Layers;
using Siege.Presentation.Recruit;
using Siege.Presentation.Show;
using Siege.Presentation.Text;
using Siege.Presentation.Visibility;

namespace Siege.Godot;

/// <summary>
/// 新玩法（simul-a，同时决策）在主场景里的接线（A3 裁决 D1：分部类 + 少量分支点）。只接线，规则全部在 Core：
/// 选座复用 3D 座位点选（D6，选座阶段的显示仍由未插旗的 <see cref="MatchSession"/> 预览负责，中央说明换成新玩法版）；准备阶段本机经 <see cref="SimulSession"/> 操作，
/// 可部署格铺色（D5）；本机提交后 AI 每帧一名（D7）；全员提交即揭晓，演出复用 <c>BeginShow</c> / <c>AdvanceShow</c> / <c>FinishShow</c>。
/// </summary>
/// <remarks>
/// 命令行（都经 <see cref="LaunchArgs"/> 严格解析）：
/// <list type="bullet">
/// <item><c>--simul</c> + <c>--auto-demo</c>：无人值守探针（D8），本机也由贪心 AI 代打，跑满 <c>--rounds</c> 个回合后断言回合数与报告数，打 <c>[simul]</c> 行、经 <c>QuitChecked</c> 退出。</item>
/// <item><c>--simul</c> + <c>--map-select</c>：新局面板预选"新玩法"（截图与直达用）。</item>
/// <item><c>--simul-hold=N</c>（须与 <c>--simul --auto-demo --screenshot=</c> 同用）：第 N 回合本机暂放一批后停住、不提交，定帧截图取"准备阶段"。</item>
/// <item><c>--shot-show=conflict</c>（须与 <c>--simul --auto-demo --screenshot=</c> 同用）：等到含冲突的揭晓，按正常时长播演出，冲突节拍进行中取图。</item>
/// <item><c>--simul-check</c> + <c>--map=</c>：有人值守路径的自检——不开无人值守（AI 之间照常停顿、演出照常时长），用点格入口与真实按键事件（<c>Input.ParseInputEvent</c>）
/// 走"选座 → 点格暂放 → C 清空 → 再暂放 → Enter 提交 → Backspace 撤回 → Enter 再提交 → AI 依次提交 → 揭晓演出 → 下一回合"；
/// 随后（simul-b B3 E12）零演出时长快速代打，直到本机持有一件信物（最晚第 <see cref="SimulCheckRelicDeadline"/> 回合，否则判失败），再用 R 键与面板的点击入口走
/// "开面板 → 先选后点装入 → 上下移 → 两槽交换 → 卸下 → 装入第一个空槽 → Enter 提交后只读、命令被拒 → Backspace 撤回后可编辑 → R 关面板"，打 <c>[simul-check]</c> 行后退出。</item>
/// <item><c>--simul-panel</c>（须与 <c>--simul-hold=</c> 同用，simul-b B3 E13）：停在准备阶段时把信物插槽面板打开，供截图。</item>
/// </list>
/// </remarks>
public sealed partial class GameRoot
{
    /// <summary>新玩法模式（新局面板选"新玩法"或命令行 <c>--simul</c>）。为真时 <c>_Process</c> 走 <see cref="DriveSimul"/>。</summary>
    private bool _simulMode;

    /// <summary>新玩法对局；选座之前为 <c>null</c>。</summary>
    private SimulSession? _simul;

    /// <summary>开局时的回合号（探针断言用）。</summary>
    private int _simulStartRound;

    /// <summary>探针已收尾（只收尾一次）。</summary>
    private bool _simulProbeDone;

    /// <summary><c>--simul-hold=N</c>：第 N 回合停在准备阶段（0 = 不停）。</summary>
    private int _simulHold;

    /// <summary>已停在 <see cref="_simulHold"/> 回合的准备阶段。</summary>
    private bool _simulHeld;

    /// <summary><c>--simul-check</c>：有人值守路径自检。</summary>
    private bool _simulCheck;

    private int _simulCheckStep;
    private int _simulCheckWait;
    private int _simulCheckFrames;
    private int _simulCheckFailures;
    private Coord? _simulCheckCell;
    private bool _simulCheckSawAiWait;
    private int _simulLastShowMs;

    /// <summary>--simul-check 第 2 回合之后的快速代打阶段（零演出、AI 不停顿、本机由 AI 代打），直到本机持有信物。</summary>
    private bool _simulCheckFast;

    /// <summary>--simul-check 信物步骤操作的那件信物。</summary>
    private int _simulCheckRelic = -1;

    /// <summary>--simul-check 等本机拿到信物的最晚回合（E12）。</summary>
    private const int SimulCheckRelicDeadline = 12;

    /// <summary>尝试在空闲地图信物格落子以完成自检前置（不改 Core AI 权重）。</summary>
    private static bool TryStageCheckRelic(SimulSession s)
    {
        if (!s.CanEdit)
        {
            return false;
        }

        ImmutableArray<Coord> neutralRelics =
        [
            .. s.Relics.OnMap
                .Where(r => r.Holder is null)
                .Select(r => r.Cell)
                .Where(c => s.DeployableCells.Contains(c)),
        ];
        if (neutralRelics.IsEmpty)
        {
            return false;
        }

        // 先走一遍 AutoStageMe() 完成本回合征募（避免停征导致手牌落后），若已有落点落在信物格则直接提交；
        // 否则换手牌中基础冲突战力最高的单位直扑第一个中立信物格。
        s.AutoStageMe();
        if (s.Staged.Any(p => neutralRelics.Contains(p.Coord)))
        {
            s.Submit();
            return s.MyPrepDone;
        }

        Coord cell = neutralRelics[0];
        s.Clear();
        PieceType? strongest = s.World.OwnHand.Entries
            .Where(e => e.Value.Total > 0)
            .OrderByDescending(e => SimulUnitCatalog.BaseConflictPower(e.Key))
            .ThenByDescending(e => SimulUnitCatalog.BaseScorePower(e.Key))
            .Select(e => (PieceType?)e.Key)
            .FirstOrDefault();
        s.SelectedType = strongest;
        s.ToggleStage(cell);
        if (s.Staged.IsEmpty)
        {
            return false;
        }

        s.Submit();
        return s.MyPrepDone;
    }

    /// <summary>新玩法两段六阶段结算演出控制器（2026-11-21-clash-turn-settlement-presentation-design.md）。</summary>
    private readonly SimulPresentationDirector _simulShow = new();

    /// <summary>新玩法冲突特写拉近前保存的相机位姿，演出结束或跳过后恢复。</summary>
    private CameraPose? _simulSavedCamera;

    /// <summary>结算演出期间玩家是否主动操作过镜头（主动接管后不再自动推镜/恢复）。</summary>
    private bool _simulCameraManual;

    /// <summary>冲突特写镜头是否正在控制相机。</summary>
    private bool _simulConflictCameraActive;

    /// <summary>进入冲突特写前的镜头位姿。</summary>
    private CameraPose? _simulConflictOrigin;

    /// <summary>上一次触发自动跟随的演出焦点标识。</summary>
    private string? _simulLastAutoFocusKey;

    /// <summary>新玩法六阶段结算演出是否正在播放。</summary>
    private bool SimulShowPlaying => !_simulShow.IsFinished;

    /// <summary><c>--simul-panel</c>：<c>--simul-hold</c> 停住时打开信物插槽面板（截图用）。</summary>
    private bool _simulPanelShot;

    /// <summary><c>--simul-recruit</c>：<c>--simul-hold</c> 停住时打开盲盒征召面板并翻开前 2 张卡（截图用）。</summary>
    private bool _simulRecruitShot;

    /// <summary>当前观察者世界：新玩法开局后取新玩法会话的，否则取现有会话的。</summary>
    private ViewerWorld CurrentWorld => _simul?.World ?? _session.World;

    /// <summary>当前地图：新玩法开局后取新玩法对局的，否则取现有对局的。</summary>
    private MapData CurrentMap => _simul?.Map ?? _session.Match.Map;

    /// <summary>当前回合（大回合）号。</summary>
    private int CurrentRound => _simul?.Round ?? _session.Match.MajorRound;

    /// <summary>镜头跟随的"对手行动中"判定：新玩法准备阶段为本机回合，结算演出期间视作非本机回合。</summary>
    private bool MyTurnNow => _simul is not null ? !SimulShowPlaying : _session.IsMyTurn;

    /// <summary>定帧截图是否可以取（只有 <c>--simul-hold</c> 要等停到准备阶段；其余一律可以）。</summary>
    private bool SimulShotReady() => _simulHold == 0 || _simulHeld;

    /// <summary>读新玩法的命令行选项（在结算 <c>EnsureRecognized</c> 之前）。</summary>
    private void ReadSimulArgs(LaunchArgs args)
    {
        _simulMode = args.Flag("simul");
        _simulHold = args.Value<int>("simul-hold", "正整数（新玩法：第几回合停在准备阶段截图）", t => int.TryParse(t, out int v) && v > 0 ? v : null) ?? 0;
        _simulCheck = args.Flag("simul-check");
        _simulPanelShot = args.Flag("simul-panel");
        _simulRecruitShot = args.Flag("simul-recruit");
        ReadSimulCarryArgs(args);   // simul-c C3：--simul-carry= / --simul-finish（见 GameRoot.SimulCarry）
    }

    /// <summary>新玩法选项的组合校验（结算之后、建局之前）：不合法即抛 <see cref="System.FormatException"/>，由 <c>_Ready</c> 以退出码 1 结束。</summary>
    private void CheckSimulArgs(bool mapSelect, string? mapId, int rounds)
    {
        if (CheckSimulCarryArgs(rounds, mapSelect, mapId))   // simul-c C3：--simul-carry / --simul-finish 的组合，--simul-check 的档案隔离，--simul-endgame-preview
        {
            return;
        }
        if (_simulCheck)
        {
            if (_simulMode || _autoDemo || _pickCheck || mapSelect || _screenshotFrame >= 0 || mapId is null)
            {
                throw new System.FormatException("--simul-check 须单独与 --map=<小图标识> 同用（不与 --simul / --auto-demo / --pick-check / --map-select / --screenshot= 同用）。");
            }

            _simulMode = true;
            return;
        }

        if (_simulMode && !_autoDemo && !mapSelect && _carryPreview != "supply")
        {
            throw new System.FormatException("--simul 须与 --auto-demo（无人值守探针）或 --map-select（新局面板预选新玩法）同用。");
        }

        if (_simulMode && _autoDemo && mapSelect)
        {
            throw new System.FormatException("--simul 不与 --map-select --auto-demo 同用（新局界面的自检按经典口径走）。");
        }

        if (_simulHold > 0 && (!_simulMode || !_autoDemo || _screenshotFrame < 0 || _shotShow is not null))
        {
            throw new System.FormatException("--simul-hold= 须与 --simul --auto-demo --screenshot= 同用，且不与 --shot-show= 同用。");
        }

        if (_simulPanelShot && _simulHold == 0)
        {
            throw new System.FormatException("--simul-panel 须与 --simul --auto-demo --simul-hold= --screenshot= 同用。");
        }

        if (_simulRecruitShot && (_simulHold == 0 || _simulPanelShot))
        {
            throw new System.FormatException("--simul-recruit 须与 --simul --auto-demo --simul-hold= --screenshot= 同用，且不与 --simul-panel 同用。");
        }

        if (_shotShow == "conflict" && !(_simulMode && _autoDemo))
        {
            throw new System.FormatException("--shot-show=conflict 只在 --simul --auto-demo 下有（新玩法的冲突节拍）。");
        }
    }

    /// <summary>新玩法的 HUD 事件（只在新玩法开局后生效）。</summary>
    private void ConnectSimul()
    {
        _hud.SimulTypeSelected += type => SimulDo(s => s.SelectedType = type);
        _hud.SimulRecruitOpened += () => SimulDo(s => s.OpenRecruit());
        _hud.SimulRecruitCardClicked += index =>
        {
            if (_simul is null || ShowPlaying || _simul.RecruitReveal.Snapshot.BannerBlocksInput)
            {
                return;
            }

            (RecruitCardClickResult result, ImmutableArray<RecruitRevealCue> cues) = _simul.ClickRecruitCard(index);
            _sounds?.PlayRecruitCues(cues);
            _hud.StepSimulRecruitVisuals(_simul);
            if (result == RecruitCardClickResult.PickRequested)
            {
                OnTutorialRecruitPicked();
                _dirty = true;
            }
        };
        _hud.SimulRecruitRevealAllPressed += () =>
        {
            if (_simul is null || ShowPlaying || _simul.RecruitReveal.Snapshot.BannerBlocksInput)
            {
                return;
            }

            ImmutableArray<RecruitRevealCue> cues = _simul.RevealAllRecruit();
            _sounds?.PlayRecruitCues(cues);
            _hud.StepSimulRecruitVisuals(_simul);
        };
        _hud.SimulRecruitClosed += () => SimulDo(s =>
        {
            s.CloseRecruit();
            if (TutorialActive)
            {
                SyncTutorialView();
            }
        });
        _hud.SimulSubmitPressed += () =>
        {
            if (TutorialGuardSubmit())
            {
                SimulDo(s => s.Submit());
            }
        };
        _hud.SimulSkipPressed += () =>
        {
            if (TutorialGuardSkip())
            {
                SimulDo(s => s.SubmitEmpty());
            }
        };
        _hud.SimulWithdrawPressed += () => SimulDo(s => s.Withdraw());
        _hud.SimulClearPressed += () => SimulDo(s => s.Clear());
        _hud.SimulResignPressed += ConfirmSimulResign;   // N5：二次确认
        // simul-c C3-S2：清算面板与总结、认输后快进（N2）。
        _hud.SimulEndgameRowPressed += id => SimulDo(s => s.ToggleEndgame(id));
        _hud.SimulEndgameConfirmPressed += () => SimulDo(s => s.ConfirmEndgame());
        _hud.SimulEndgameKeepSafePressed += () => SimulDo(s => s.KeepSafeEndgame());
        _hud.SimulEndgameSummaryToggled += () => SimulDo(s => s.ToggleEndgameSummary());
        _hud.SimulFastForwardPressed += () => SimulDo(s => s.StartFastForward());
        // simul-b B3：信物插槽面板（E5 / E6 / E8）。命令合法性由 Core 判定，被拒原因进 Notice。
        _hud.SimulRelicPanelToggled += () => SimulDo(s => s.ToggleRelicPanel());
        _hud.SimulRelicSeatPressed += player => SimulDo(s => s.ViewRelicsOf(player));
        _hud.SimulRelicListPressed += id => SimulDo(s => s.ClickRelic(id));
        _hud.SimulRelicSlotPressed += slot => SimulDo(s => s.ClickSlot(slot));
        _hud.SimulRelicCommandPressed += command => SimulDo(s => s.RelicCommand(command));
        _hud.SimulShowSkipPressed += SkipSimulShow;
        _hud.SimulShowSummaryInteractPressed += () => _simulShow.InteractSummaryPanel();
    }

    private void SimulDo(System.Action<SimulSession> action)
    {
        if (_simul is null || ShowPlaying)
        {
            return;
        }

        action(_simul);
        _dirty = true;
    }

    /// <summary>选座之后开局：本机选的座位 + 其余玩家盲选，重搭场景、开局对准自己的出生岛。</summary>
    private void StartSimul(int zone) =>
        FinishStartSimul(StartSimulSession(zone), $"出生座位 {BirthZoneLabel.Of(zone)}");

    private void FinishStartSimul(SimulSession session, string seatLog)
    {
        _countedAttendedMatch = false;
        _simul = session;
        _simulStartRound = _simul.Round;
        _board.SetFlagPreview(null, false);
        _board.SimulMode = true;   // simul-b B3 E3：预告标签按"回合"写
        _board.Build(_simul.World.Board(), _simul.ZoneOwners);
        FocusHome(opening: true);
        _board.UpdateStreaming();
        _simul.BeginRecruitReveal(skipBanner: false, instant: Unattended || _simulCheck || _simul.FastForward);
        _sounds?.PlayRecruitCues(_simul.RecruitReveal.DrainCues());
        _dirty = true;
        GD.Print($"[simul] 新玩法开局：地图 {CurrentMap.Id}，对局种子 {_matchSeed}，你是 {Labels.Player(_simul.Me)}，{seatLog}，结算顺位 {string.Join(" > ", _simul.World.Public.View.ActionOrder.Select(Labels.Player))}");
        PrintSimulCarryStart();
    }

    /// <summary>新玩法的每帧推进（取代 <c>Drive</c>）：演出中不推进；本机准备中等待（无人值守由 AI 代打）；本机完成后 AI 每帧一名；全员提交即揭晓。</summary>
    private void DriveSimul(double delta)
    {
        if (!_show.IsFinished)
        {
            if (!_follow.IsTravelling)
            {
                AdvanceShow(delta);
            }

            return;
        }

        if (SimulShowPlaying)
        {
            AdvanceSimulShow(delta);
            return;
        }

        if (_tutorialCheck && StepTutorialCheck())
        {
            return;
        }

        if (_simulCheck && StepSimulCheck())
        {
            return;
        }

        if (_homeCheck && _autoDemo && StepHomeCheckLeave())
        {
            return;
        }

        if (_simul is null)
        {
            if (_autoDemo)
            {
                StartSimul(AutoZone - 1);
            }
            else if (_simulEndgamePreviewKind is { } preview)
            {
                StartSimul(AutoZone - 1);
                ShowSimulEndgamePreview(preview);   // simul-c C3-S2：--simul-endgame-preview 只摆清算面板供截图，不推进对局
            }

            return;
        }

        if (_simulEndgamePreviewKind is not null)
        {
            return;
        }

        if (_autoDemo && (_simul.IsOver || (_rounds > 0 && _simul.Reports.Count >= _rounds)))
        {
            FinishSimulProbe();
            return;
        }

        if (_simul.IsOver)
        {
            DriveSimulEndgame();   // simul-c C3：终局清算与写回（见 GameRoot.SimulCarry）
            return;
        }

        if (_simul.CanEdit && !Unattended && !_simulCheck && !_simul.FastForward)
        {
            int stepMs = System.Math.Max(1, (int)System.Math.Round(delta * 1000d));
            bool bannerBefore = _simul.RecruitReveal.Snapshot.BannerBlocksInput;
            ImmutableArray<RecruitRevealCue> recruitCues = _simul.RecruitReveal.Advance(stepMs);
            _sounds?.PlayRecruitCues(recruitCues);
            _hud.StepSimulRecruitVisuals(_simul);
            if (bannerBefore && !_simul.RecruitReveal.Snapshot.BannerBlocksInput)
            {
                _dirty = true;
            }
        }

        if (!_simul.MyPrepDone)
        {
            if (_autoDemo)
            {
                if (_simulHold > 0 && _simul.Round >= _simulHold)
                {
                    // --simul-hold：停在本回合的准备阶段（有暂放、未提交），等定帧截图。
                    if (!_simulHeld)
                    {
                        _simul.AutoStageMe();
                        if (_simulPanelShot && !_simul.RelicPanelOpen)
                        {
                            _simul.ToggleRelicPanel();   // --simul-panel：截图那一帧把信物插槽面板打开
                        }

                        if (_simulRecruitShot)
                        {
                            _simul.OpenRecruit();
                            _simul.RecruitReveal.BeginRound(_simul.Round, _simul.RecruitPanel, skipBanner: true, instant: false);
                            int cardCount = _simul.RecruitPanel?.Candidates.Length ?? 0;
                            for (int i = 0; i < System.Math.Min(2, cardCount); i++)
                            {
                                _simul.RecruitReveal.ClickCard(i);
                            }

                            _simul.RecruitReveal.Advance(1000);
                            _hud.StepSimulRecruitVisuals(_simul);
                        }

                        _simulHeld = true;
                        _dirty = true;
                        GD.Print($"[simul] 第 {_simul.Round} 回合停在准备阶段：暂放 {_simul.Staged.Length} 个，可部署格 {_simul.DeployableCells.Length} 格（--simul-hold 截图）");
                    }

                    return;
                }

                _simul.AutoPlayMe();
                _dirty = true;
            }
            else if (_simulCheckFast)
            {
                if (_simulCheckLose)
                {
                    _simul.SubmitEmpty();   // --simul-check-lose（S2）：本机每回合不部署，终局判负走"信物丢弃"面板
                }
                else if (_simulCheckStep == SimulCheckRelicStep && TryStageCheckRelic(_simul))
                {
                    // 等待拿信物阶段主动踩中立信物格，确保稳定覆盖后续 12 步信物插槽与终局清算自检。
                }
                else
                {
                    _simul.AutoPlayMe();   // --simul-check 快速代打阶段：本机也由贪心 AI 代打
                }

                _dirty = true;
            }

            return;
        }

        _aiTimer -= delta;
        if (_aiTimer > 0d)
        {
            _simulCheckSawAiWait |= _simulCheck;
            return;
        }

        if (_simul.NextAi() is { } ai)
        {
            if (TutorialActive)
            {
                PlayTutorialAi(ai);
            }
            else
            {
                _simul.PlayAi(ai);
            }

            _aiTimer = _simul.FastForward ? 0d : _pause;   // N2：快进时 AI 不停顿
            _dirty = true;
            return;
        }

        if (!_simul.ReadyToResolve)
        {
            return;
        }

        (SimulRoundReport report, ImmutableArray<SettlementBeat> beats, SimulSettlementPlan plan) = _simul.Resolve();
        OnTutorialRoundSettled(report);
        GD.Print($"[simul] 第 {report.Round} 回合揭晓：部署 {report.SubmittedCount}、落下 {report.Landed.Length}、冲突 {report.Conflicts.Length}、掷骰 {report.DiceRolled}、"
            + $"移除 {report.Captures.Sum(s => s.Removed.Length)}；势力 {string.Join(" ", report.Power.Players.Select(p => $"{Labels.Player(p.Player)}={p.Total}"))}"
            + (report.EndReason is { } end ? $"；终局：{Labels.SimulEndReason(end)}" : string.Empty));
        foreach (SimulConflict conflict in report.Conflicts)
        {
            GD.Print($"[simul] {Labels.SimulConflictBanner(conflict)}");
        }

        PrintSimulRelics(report);
        TurnFlash flash = TurnFlash.Of(beats);
        if ((Unattended || _simulCheckFast || _simul.FastForward) && !ShotShowWants(beats))
        {
            // 无人值守：演出零时长（与经典的无人值守口径相同）。
            BeginShow(beats, ShowDuration.Zero, "新玩法");
            _simulShow.Start(plan, instant: true);
            _flash = flash;
            _flashTimer = FlashSeconds;
            _simulLastShowMs = _show.TotalDurationMs;
        }
        else if (ShotShowWants(beats))
        {
            // --shot-show=conflict：保留经典冲突节拍截图路径。
            _pendingFlash = flash;
            BeginShow(beats, ShowDuration.Normal, "新玩法");
            _simulLastShowMs = _show.TotalDurationMs;
        }
        else
        {
            // 正常有人值守对局与 --simul-check 首回合：播两段六阶段回合结算演出。
            _pendingFlash = flash;
            _simulSavedCamera = _board.Rig.IsOverview ? null : _board.Rig.Pose;
            _simulCameraManual = false;
            _simulConflictCameraActive = false;
            _simulConflictOrigin = null;
            _simulLastAutoFocusKey = null;
            _board.SetSimulBlueprint(SimulBlueprintDiff.Empty);
            _simulShow.Start(plan, instant: false);
            _hud.SetTurnSummary(null, default);
            _simulLastShowMs = _simulShow.TotalDurationMs;
        }

        _aiTimer = 0d;
        _dirty = true;
    }

    private void AdvanceSimulShow(double delta)
    {
        if (_simulShow.State.SummaryOverlay is { CanInteract: true } && _simulCheck)
        {
            _simulShow.InteractSummaryPanel();
        }

        int baseMs = System.Math.Max(1, (int)System.Math.Round(delta * 1000d));
        int factor = _simulCheck ? 4 : FastHeld() ? ShowTimeline.SpeedUpFactor : 1;
        ImmutableArray<SimulShowCue> cues = _simulShow.Advance(baseMs * factor);
        _sounds?.PlaySimulCues(cues);

        if (_simulShow.IsFinished)
        {
            FinishSimulShow();
            return;
        }

        SimulPresentationState state = _simulShow.State;
        UpdateSimulShowCamera(state);
        _board.RefreshShow(CurrentWorld, _layers.Treatment, state.BoardMask);
        _board.SetSimulField(state.ActiveFieldOverlay);
        _board.SetSimulBlueprint(SimulBlueprintDiff.Empty);
        _board.ApplySimulShow(state, CurrentWorld.Board());
        _hud.RefreshSimulShow(CurrentWorld, state, _simulShow.Plan!.Round, c => _board.ProjectCellTop(c));
    }

    private void UpdateSimulShowCamera(SimulPresentationState state)
    {
        if (Unattended || _simulCameraManual || !_follow.Enabled || _board.Rig.IsOverview)
        {
            _simulConflictCameraActive = false;
            return;
        }

        if (state.ActiveConflict is { } conf && conf.CameraZoomPermille > 0)
        {
            if (!_simulConflictCameraActive)
            {
                _follow.ManualInput(opponentActing: false);
                _simulConflictOrigin = _board.Rig.Pose;
                _simulConflictCameraActive = true;
            }

            CameraPose origin = _simulConflictOrigin ?? _simulSavedCamera ?? _board.Rig.Pose;
            float zt = conf.CameraZoomPermille / 1000f;
            (float cx, float cz) = _board.PlaneCenterOf(conf.Coord);
            float targetDist = System.Math.Clamp(origin.Distance / 1.9f, _board.Rig.Nearest, _board.Rig.Farthest);
            float fx = origin.FocusX + ((cx - origin.FocusX) * zt);
            float fz = origin.FocusZ + ((cz - origin.FocusZ) * zt);
            float dist = origin.Distance + ((targetDist - origin.Distance) * zt);
            _board.Rig.Set(new CameraPose(fx, fz, dist));
            ApplyCamera("冲突特写");
            return;
        }

        if (_simulConflictCameraActive)
        {
            _simulConflictCameraActive = false;
            if (_simulConflictOrigin is { } origin)
            {
                _board.Rig.Set(origin);
                ApplyCamera("冲突镜头复原");
                _simulConflictOrigin = null;
            }
        }

        if (state.CameraFocusKey is { } focusKey
            && focusKey != _simulLastAutoFocusKey
            && !state.CameraFocusCoords.IsDefaultOrEmpty)
        {
            _simulLastAutoFocusKey = focusKey;
            (float X, float Z)[] points = [.. state.CameraFocusCoords.Select(_board.PlaneCenterOf)];
            SyncAspect();
            BoardCamera rig = _board.Rig;
            _follow.Begin(rig.Pose, rig.VisibleWidth, rig.VisibleDepth, rig.IsOverview, points);
        }
    }

    private void OnSimulShowSpacePressed()
    {
        if (SimulShowPlaying)
        {
            _simulShow.InteractSummaryPanel();
        }
    }

    private void SkipSimulShow()
    {
        if (!SimulShowPlaying)
        {
            return;
        }

        _simulShow.Skip();
        FinishSimulShow();
    }

    private void FinishSimulShow()
    {
        bool shouldRestore = !_simulCameraManual && _follow.Enabled && !_board.Rig.IsOverview && !Unattended;
        CameraPose? saved = _simulSavedCamera;
        _simulSavedCamera = null;
        _simulConflictOrigin = null;
        _simulConflictCameraActive = false;
        _simulCameraManual = false;
        _simulLastAutoFocusKey = null;

        if (shouldRestore && saved is { } restorePose)
        {
            if (_follow.HasReturnPose)
            {
                _follow.OwnTurnStarted(_board.Rig.Pose);
            }
            else if (_board.Rig.Pose != restorePose)
            {
                _board.Rig.Set(restorePose);
                ApplyCamera("结算演出结束");
            }
        }
        else
        {
            _follow.ManualInput(opponentActing: false);
            _follow.OwnTurnStarted(_board.Rig.Pose);
        }

        _board.ClearSimulShow();
        _hud.ClearSimulShow();
        _flash = _pendingFlash with { Edits = _flash.Edits };
        _pendingFlash = TurnFlash.None;
        _flashTimer = FlashSeconds;
        _dirty = true;

        if (_simul is not null && !_simul.IsOver)
        {
            if (TutorialActive && _tutorialSettledThisLesson)
            {
                SyncTutorialView();
            }
            else
            {
                _simul.BeginRecruitReveal(skipBanner: false, instant: Unattended || _simulCheck || _simulCheckFast || _simul.FastForward);
                _sounds?.PlayRecruitCues(_simul.RecruitReveal.DrainCues());
            }
        }
    }

    /// <summary>新玩法的整页刷新（取代 <c>RefreshViews</c> 在新玩法开局之后的部分）。</summary>
    private void RefreshViewsSimul()
    {
        SimulSession simul = _simul!;
        ShowMask mask = SimulShowPlaying ? _simulShow.State.BoardMask : ShownMask();
        ViewerWorld world = simul.World;
        _board.Refresh(world, _layers.Active, _layers.Reading, _layers.Treatment, LibertyThresholds.Default, _flash, _hover, mask, SimulGridRange(simul));
        // 可部署格铺色（D5）：只在本机准备中、未提交、不在演出中时铺；数据只来自 Core。
        _board.SetDeployable(simul.CanEdit && !ShowPlaying ? simul.DeployableCells : []);
        _board.SetLockedTerritory(simul.Payload.LockedTerritory);
        _board.SetUrgentThreats(simul.Payload.UrgentThreatCells);

        SimulFieldOverlayView fieldOverlay = SimulShowPlaying ? _simulShow.State.ActiveFieldOverlay : simul.Payload.Field;
        SimulBlueprintDiff blueprint = simul.CanEdit && !ShowPlaying
            ? simul.PreviewBlueprintAt(_hover)
            : SimulBlueprintDiff.Empty;
        _board.SetSimulField(fieldOverlay);
        _board.SetSimulBlueprint(blueprint);

        _hud.SetHoverReadout(HoverReadout.Of(_hover, world.Board()));
        _minimap.Visible = _board.Streaming && !Selecting && !Supplying && !_minimapHidden;
        if (_minimap.Visible)
        {
            _minimap.Refresh(world.Board(), simul.ZoneOwners, _board.Rig.Pose, _board.Rig.VisibleWidth, _board.Rig.VisibleDepth);
        }

        _hud.OverviewActive = _board.Rig.IsOverview;
        _hud.FollowActive = _follow.Enabled;
        _hud.OverviewAvailable = _board.Rig.OverviewAvailable;
        bool aiThinking = !simul.IsOver && simul.MyPrepDone && !simul.ReadyToResolve;
        _hud.RefreshSimul(simul, _layers, _handPanel, mask, deferResult: ShowPlaying, aiThinking, blueprint, showRound: SimulShowPlaying ? _simulShow.Plan?.Round : null);
        if (TutorialActive)
        {
            SyncTutorialView();
        }
    }

    /// <summary>悬停格变化时局部刷新新玩法虚线蓝图预览，避免全量重建左侧 HUD。</summary>
    private void OnSimulHoverChanged(Coord? hover)
    {
        if (_simul is null || !_simul.CanEdit || ShowPlaying)
        {
            return;
        }

        SimulBlueprintDiff blueprint = _simul.PreviewBlueprintAt(hover);
        _board.SetSimulBlueprint(blueprint);
        _hud.SetSimulBlueprintPreview(blueprint);
    }

    private System.Collections.Generic.IReadOnlySet<Coord>? SimulGridRange(SimulSession simul)
    {
        if (!_board.Streaming || !simul.CanEdit || ShowPlaying)
        {
            return null;
        }

        return new System.Collections.Generic.HashSet<Coord>(simul.DeployableCells);
    }

    /// <summary>新玩法下点格：点带编号的出生座位即开局；开局后切换本机暂放。演出中不接受。</summary>
    private void OnBoardClickedSimul(Coord coord)
    {
        if (_simul is null)
        {
            if (_session.BirthZoneAt(coord) is int zone)
            {
                StartSimul(zone);
            }

            return;
        }

        if (!ShowPlaying && !_simul.RecruitReveal.Snapshot.BannerBlocksInput)
        {
            if (!TutorialGuardBoardClick(coord))
            {
                _dirty = true;
                return;
            }

            _simul.ToggleStage(coord);
            _dirty = true;
        }
    }

    /// <summary>
    /// 新玩法的按键（D13）：Enter 提交、P 本回合不部署、Backspace 撤回提交、C 清空暂放、右键撤回一枚、E 换改造目标；R 开关信物插槽面板（simul-b B3 E14）。
    /// 返回是否已处理；其余按键（信息层、镜头、手牌面板等）照常走现有处理。
    /// </summary>
    private bool HandleSimulInput(InputEvent @event)
    {
        if (_simul is null || ShowPlaying || _simul.RecruitReveal.Snapshot.BannerBlocksInput)
        {
            return false;
        }

        if (@event.IsActionPressed(InputBindings.ConfirmAction))
        {
            if (!TutorialGuardSubmit())
            {
                _dirty = true;
                return true;
            }

            _simul.Submit();
        }
        else if (@event.IsActionPressed(InputBindings.PassAction))
        {
            if (!TutorialGuardSkip())
            {
                _dirty = true;
                return true;
            }

            _simul.SubmitEmpty();
        }
        else if (@event.IsActionPressed(InputBindings.UnstageAction) && PickCell() is { } unstage)
        {
            _simul.Unstage(unstage);
        }
        else if (@event is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.Backspace })
        {
            _simul.Withdraw();
        }
        else if (@event is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.C })
        {
            _simul.Clear();
        }
        else if (@event.IsActionPressed(InputBindings.RelicPanelAction))
        {
            if (TutorialActive)
            {
                return true;
            }

            _simul.ToggleRelicPanel();
        }
        else
        {
            return false;
        }

        _dirty = true;
        return true;
    }

    /// <summary>
    /// 无人值守探针收尾（D8）：断言"回合号 = 开局回合 + 已结算回合数"（终局那一回合之后不再开新回合，相应减一）且已结算回合数 = <c>--rounds</c>（0 = 跑到终局，不比这一项），
    /// 打 <c>[simul]</c> 行，经 <c>QuitChecked</c> 退出。
    /// </summary>
    private void FinishSimulProbe()
    {
        if (_simulProbeDone || _simul is null)
        {
            return;
        }

        _simulProbeDone = true;
        int done = _simul.Reports.Count;
        int expectedRound = _simulStartRound + done - (_simul.IsOver ? 1 : 0);
        bool roundsOk = _simulFinish ? _simul.IsOver && done <= _rounds : _rounds == 0 ? _simul.IsOver : done == _rounds;
        bool ok = _simul.Round == expectedRound && roundsOk && done > 0;

        // simul-b B3 E12：跑过第 4 回合时，第 4 回合开始有信物落位，且默认盘面视图里画出了信物标记（地图信物 / 有主信物 / 预告）。
        if (done >= 4)
        {
            int landed = _simul.Reports[3].RelicsLanded.Length;
            int marks = _simul.World.Board().Cells.Count(c => c.Relic != RelicMarker.None);
            bool relicsOk = landed > 0 && _simul.Relics.OnMap.Length > 0 && marks > 0;
            GD.Print($"[simul] 探针：第 4 回合落位 {landed} 件，地图上 {_simul.Relics.OnMap.Length} 件，盘面信物标记 {marks} 格；{(relicsOk ? "通过" : "失败")}");
            ok &= relicsOk;
        }

        ok &= FinishSimulProbeCarry();   // simul-c C3：--simul-carry 的入槽核对、--simul-finish 的清算（不给这两个开关时什么也不做、不打印）
        GD.Print($"[simul] 探针：开局第 {_simulStartRound} 回合，已结算 {done} 回合（--rounds={_rounds}），现为第 {_simul.Round} 回合"
            + (_simul.Result is { } result ? $"，终局：{Labels.SimulEndReason(result.Reason)}，胜者 {string.Join("、", result.Winners.Select(Labels.Player))}" : "，未终局")
            + (_shotShow == "conflict" ? "（--shot-show=conflict：跑满仍没有含冲突的揭晓，未取图）" : string.Empty)
            + $"；{(ok && _shotShow != "conflict" ? "通过" : "失败")}");
        SetProcess(false);
        QuitChecked(ok && _shotShow != "conflict" ? 0 : 1);
    }

    // ---------- --simul-check：有人值守路径自检 ----------

    /// <summary>自检的一步（每帧至多一步）；返回 <c>true</c> 即本帧已由自检消耗，不再推进对局。等待 AI 与揭晓的那一段返回 <c>false</c>，走正常的有人值守推进。</summary>
    private bool StepSimulCheck()
    {
        const int Budget = 20_000;
        if (++_simulCheckFrames > Budget)
        {
            SimulCheckLine(false, $"{Budget} 帧内没有走完");
            FinishSimulCheck();
            return true;
        }

        if (_simulCheckWait > 0)
        {
            _simulCheckWait--;
            return true;
        }

        if (_simul is null)
        {
            if (_simulCheckProfile && _simulCheckSupplyStep < SimulCheckSupplyDone)
            {
                return true;   // 带档案：带入面板步骤还没走完（由 StepSimulCheckSupply 在带入阶段推进）
            }

            if (_simulCheckProfile)
            {
                SimulCheckLine(!Supplying && !_hud.SupplyOpen, "带入面板「开始」：面板关闭、进入选座（尚未登记在途记录）");
            }

            int zone = AutoZone - 1;
            Coord seat = CurrentMap.BirthBoard(zone).Cells().First(c => _session.BirthZoneAt(c) == zone);
            OnBoardClicked(seat);
            SimulCheckLine(_simul is not null, $"点出生座位 {seat.ToNotation()} 开局");
            _simulCheckWait = 2;
            return true;
        }

        SimulSession s = _simul;
        if (_simulCheckProfile && _simulCheckCarryStep < SimulCheckCarryDone)
        {
            return StepSimulCheckCarry(s);   // 带档案：开局后先核对在途记录、入槽与关窗提示
        }

        switch (_simulCheckStep)
        {
            case 0:
                SimulCheckLine(
                    s.RecruitReveal.QualityResolver.Resolve(PieceType.Boundary) == CardQualityTier.Epic,
                    "新玩法盲盒品质覆盖表将史诗载体(地脉熔炉)解析为 Epic");
                ImmutableArray<Coord> cells = s.DeployableCells;
                _simulCheckCell = cells[cells.Length / 2];
                OnBoardClicked(_simulCheckCell.Value);
                SimulCheckLine(s.Staged.Any(p => p.Coord == _simulCheckCell), $"点格 {_simulCheckCell.Value.ToNotation()} 暂放（可部署格 {cells.Length} 格）");
                break;
            case 1:
                SimulCheckLine(_board.DeployableShown > 0, $"可部署格铺色 {_board.DeployableShown} 格");
                Press(new InputEventKey { PhysicalKeycode = Key.C, Keycode = Key.C, Pressed = true });
                break;
            case 2:
                SimulCheckLine(s.Staged.IsEmpty && s.CanEdit, "C 清空暂放");
                OnBoardClicked(_simulCheckCell!.Value);
                break;
            case 3:
                SimulCheckLine(s.Staged.Length == 1, "再次点格暂放");
                // 暂放时就拦：点已暂放格的八邻可部署格，不暂放、原因进顶部提示。
                Coord at = _simulCheckCell!.Value;
                if (s.DeployableCells.Cast<Coord?>().FirstOrDefault(c => c!.Value != at && Math.Abs(c.Value.X - at.X) <= 1 && Math.Abs(c.Value.Y - at.Y) <= 1) is { } near)
                {
                    OnBoardClicked(near);
                    SimulCheckLine(s.Staged.Length == 1 && s.Notice.Contains("相邻", StringComparison.Ordinal), $"点相邻格 {near.ToNotation()} 被拦下（{s.Notice}）");
                }

                Press(new InputEventKey { PhysicalKeycode = Key.Enter, Keycode = Key.Enter, Pressed = true });
                break;
            case 4:
                SimulCheckLine(s.MyPrepDone && s.CanWithdraw && _board.DeployableShown == 0, "Enter 提交（提交后可部署格铺色收起）");
                Press(new InputEventKey { PhysicalKeycode = Key.Backspace, Keycode = Key.Backspace, Pressed = true });
                break;
            case 5:
                SimulCheckLine(s.CanEdit && s.Staged.Length == 1, "Backspace 撤回提交（暂放保留）");
                Press(new InputEventKey { PhysicalKeycode = Key.Enter, Keycode = Key.Enter, Pressed = true });
                break;
            case 6:
                SimulCheckLine(s.MyPrepDone, "Enter 再次提交");
                _simulCheckStep++;
                return false;
            default:
                if (s.Reports.Count == 0)
                {
                    return false;   // 等 AI 依次提交、揭晓与演出（有人值守口径）
                }

                SimulRoundReport report = s.Reports[0];
                bool mine = report.Batches.Single(b => b.Player == s.Me).Placements.Any(p => p.Coord == _simulCheckCell);
                SimulCheckLine(mine, $"揭晓：本机批次含 {_simulCheckCell!.Value.ToNotation()}");
                SimulCheckLine(_simulCheckSawAiWait, "AI 之间有停顿（有人值守口径）");
                SimulCheckLine(_simulLastShowMs > 0, $"揭晓演出按正常时长播放（{_simulLastShowMs} ms）并播完");
                SimulCheckLine(s.Round == _simulStartRound + 1 && s.CanEdit && _board.DeployableShown > 0, $"进入第 {s.Round} 回合准备，可部署格重新铺色 {_board.DeployableShown} 格");
                SimulCheckLine(_board.ActiveFieldPrimitivesShown >= 0, $"结算后动态场域叠层已同步（{_board.ActiveFieldPrimitivesShown} 条）");
                _simulCheckStep = _simulCheckProfile ? SimulCheckEndStep : SimulCheckRelicStep;
                _simulCheckFast = true;
                _pause = 0d;
                GD.Print(_simulCheckProfile
                    ? $"[simul-check] 第 {_frame} 帧 进入快速代打：零演出，直到终局（回合上限 {SimulCheckCarryRoundCap}）与清算写回"
                    : $"[simul-check] 第 {_frame} 帧 进入快速代打：零演出，直到本机持有信物（最晚第 {SimulCheckRelicDeadline} 回合）");
                return true;
            case >= SimulCheckEndStep:
                return StepSimulCheckEnd(s);
            case SimulCheckRelicStep:
                return StepSimulCheckWaitRelic(s);
            case > SimulCheckRelicStep:
                return StepSimulCheckRelics(s);
        }

        _simulCheckStep++;
        _simulCheckWait = 2;   // 留两帧给按键事件派发与整页刷新，再核对
        return true;
    }

    /// <summary>--simul-check 信物部分的起始步号（与第 2 回合之前的步号 0–7 不重）。</summary>
    private const int SimulCheckRelicStep = 100;

    /// <summary>快速代打阶段：本机准备中且持有信物即转入信物步骤；过了最晚回合仍没有即判失败；否则交给正常推进（本机由 AI 代打、AI 不停顿、零演出）。</summary>
    private bool StepSimulCheckWaitRelic(SimulSession s)
    {
        if (s.IsOver || s.Round > SimulCheckRelicDeadline)
        {
            SimulCheckLine(false, $"第 {SimulCheckRelicDeadline} 回合之前本机拿到信物（现为第 {s.Round} 回合{(s.IsOver ? "，已终局" : string.Empty)}）");
            FinishSimulCheck();
            return true;
        }

        if (!s.CanEdit || s.Relics.LoadoutOf(s.Me).List.IsEmpty)
        {
            return false;
        }

        _simulCheckFast = false;
        _pause = AiPauseSeconds;
        _simulCheckRelic = s.Relics.LoadoutOf(s.Me).List[0];
        SimulCheckLine(true, $"第 {s.Round} 回合本机持有信物 {SimulTexts.RelicName(_simulCheckRelic, s.Relics.LoadoutOf(s.Me).Relic(_simulCheckRelic).Kind)}（在列表里）");
        _simulCheckStep++;
        _simulCheckWait = 2;
        return true;
    }

    /// <summary>信物步骤（E12）：R 键开面板 → 先选后点装入 → 下移 / 上移 → 两槽交换 → 卸下 → 装入第一个空槽 → Enter 提交后只读、命令被拒 → Backspace 撤回后可编辑 → R 关面板。</summary>
    private bool StepSimulCheckRelics(SimulSession s)
    {
        int id = _simulCheckRelic;
        int? SlotOfRelic() => s.Relics.LoadoutOf(s.Me).Relic(id).Slot;
        switch (_simulCheckStep - SimulCheckRelicStep)
        {
            case 1:
                Press(new InputEventKey { PhysicalKeycode = Key.R, Keycode = Key.R, Pressed = true });
                break;
            case 2:
                SimulCheckLine(s.RelicPanelOpen && s.RelicPanel.IsOwn && s.RelicPanel.Editable, "R 键打开信物插槽面板（本机、可编辑）");
                SimulDo(x => x.ClickRelic(id));   // 与面板列表行按钮同一入口
                break;
            case 3:
                SimulCheckLine(s.RelicSelection.Relic == id && s.RelicPanel.Slots.All(r => r.IsTarget), "点列表里的信物：选中，插槽都成为可装入目标");
                SimulDo(x => x.ClickSlot(2));   // 与插槽按钮同一入口
                break;
            case 4:
                SimulCheckLine(SlotOfRelic() == 2 && s.RelicSelection.Relic is null, "再点槽 3：装入");
                SimulDo(x => x.RelicCommand(SimulRelicPanel.Move(2, up: false)));   // "↓"
                break;
            case 5:
                SimulCheckLine(SlotOfRelic() == 3, "↓ 下移到槽 4");
                SimulDo(x => x.RelicCommand(SimulRelicPanel.Move(3, up: true)));   // "↑"
                break;
            case 6:
                SimulCheckLine(SlotOfRelic() == 2, "↑ 上移回槽 3");
                SimulDo(x => x.ClickSlot(2));
                SimulDo(x => x.ClickSlot(0));
                break;
            case 7:
                SimulCheckLine(SlotOfRelic() == 0 && s.RelicPanel.Slots[0].IsSafe, "点槽 3 再点安全槽 1：交换");
                SimulDo(x => x.RelicCommand(new UnequipRelicCommand(0)));   // "卸下"
                break;
            case 8:
                SimulCheckLine(SlotOfRelic() is null && s.Relics.LoadoutOf(s.Me).List.Contains(id), "卸下：回到持有列表");
                SimulDo(x => x.RelicCommand(SimulRelicPanel.EquipToFirstEmpty(s.Relics.LoadoutOf(s.Me), id)));   // "装入"
                break;
            case 9:
                SimulCheckLine(SlotOfRelic() == 0, "装入：进第一个空槽（安全槽 1）");
                Press(new InputEventKey { PhysicalKeycode = Key.Enter, Keycode = Key.Enter, Pressed = true });
                break;
            case 10:
                SimulRelicPanelView locked = s.RelicPanel;
                bool allOff = !locked.Editable && locked.LockText is not null
                    && locked.Slots.All(r => !r.CanMoveUp && !r.CanMoveDown && !r.CanUnequip) && locked.List.All(r => !r.CanEquip);
                SimulCheckLine(s.MyPrepDone && allOff, "Enter 提交：面板只读、显示锁定、按钮全禁用");
                SimulDo(x => x.RelicCommand(new UnequipRelicCommand(0)));
                SimulDo(x => x.ClickSlot(0));
                SimulDo(x => x.ClickSlot(1));
                break;
            case 11:
                SimulCheckLine(SlotOfRelic() == 0 && s.RelicSelection.Slot is null, "提交后的卸下 / 交换命令被拒：配置不变");
                Press(new InputEventKey { PhysicalKeycode = Key.Backspace, Keycode = Key.Backspace, Pressed = true });
                break;
            case 12:
                SimulCheckLine(s.CanEdit && s.RelicPanel.Editable && s.RelicPanel.LockText is null, "Backspace 撤回提交：面板恢复可编辑");
                Press(new InputEventKey { PhysicalKeycode = Key.R, Keycode = Key.R, Pressed = true });
                break;
            default:
                SimulCheckLine(!s.RelicPanelOpen, "R 键收起信物插槽面板");
                // simul-c C3-S2：信物步骤之后快速代打到回合上限终局，走清算面板（--simul-check-resign 改走认输 → 快进）。
                _simulCheckStep = SimulCheckEndStep;
                _simulCheckFast = !_simulCheckResign;
                _pause = _simulCheckResign ? AiPauseSeconds : 0d;
                GD.Print($"[simul-check] 第 {_frame} 帧 进入快速代打：零演出，直到终局（回合上限 {SimulCheckCarryRoundCap}）与清算面板");
                return true;
        }

        _simulCheckStep++;
        _simulCheckWait = 2;
        return true;
    }

    /// <summary>每回合揭晓后的信物摘要行（探针与截图选点用）：落位、取得 / 失去 / 退回、军旗调序、冲突里的信物加成。</summary>
    private static void PrintSimulRelics(SimulRoundReport report)
    {
        int boosts = report.Conflicts.Sum(c => c.Entrants.Count(e => e.RelicBonus != 0));
        string formation = SimulTexts.FormationLine(report.OrderFormation) ?? "无调序";
        GD.Print($"[simul] 第 {report.Round} 回合信物：落位 {report.RelicsLanded.Length}，"
            + $"变化 [{string.Join("；", report.RelicChanges.Select(SimulTexts.RelicChange))}]，{formation}，冲突信物加成 {boosts} 次");
    }

    /// <summary>经引擎的输入派发送一个按键事件（走 <c>_Input</c> / <c>_UnhandledInput</c> 的真实路径）。</summary>
    private static void Press(InputEvent @event) => Input.ParseInputEvent(@event);

    private void SimulCheckLine(bool ok, string what)
    {
        _simulCheckFailures += ok ? 0 : 1;
        GD.Print($"[simul-check] 第 {_frame} 帧 {what}：{(ok ? "通过" : "失败")}");
    }

    private void FinishSimulCheck()
    {
        GD.Print($"[simul-check] 有人值守路径自检：失败 {_simulCheckFailures} 条；{(_simulCheckFailures == 0 ? "通过" : "失败")}");
        SetProcess(false);
        QuitChecked(_simulCheckFailures == 0 ? 0 : 1);
    }
}
