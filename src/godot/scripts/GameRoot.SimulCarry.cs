using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Godot;
using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Core.Simul;
using Siege.Presentation.Hud;
using Siege.Presentation.Text;

namespace Siege.Godot;

/// <summary>
/// 新玩法的局外带入、终局清算与档案写回在主场景里的接线（simul-c C3-S1）。只接线：入槽、清算、写回一律由 Core 给出（<see cref="SimulCarry"/>、<see cref="SimulEndgameAi"/>），
/// 档案一律经 <see cref="RelicProfileStore"/>。
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>带入面板复用经典的（<see cref="BeginSupply"/>，规则说明换成新玩法版），放在新局面板「开始」之后、选座之前（N1）；面板「开始」只记下清单，点座位开局时才建局并
/// <see cref="RelicProfileStore.Begin"/>（清单为空也登记），选座期间关窗不扣库存。</item>
/// <item>终局后：除本机外的选择按 AI 规则交（<see cref="SimulEndgameAi.Advance"/>）；本机的选择在清算面板上做（初始为预选 N3，见 <see cref="Hud"/> 的清算段），没有可选的件即代交。
/// 清算完成即写回（<see cref="SimulCarry.WriteBack"/>），之后关窗不再提示。</item>
/// <item>关窗：从 Begin 到写回之前一律提示（中途退出只归还带入时勾了保险的件，M6），确认后直接退出，在途记录留到下次带入面板按中途退出结算。</item>
/// <item>无人值守探针：<c>--simul-carry=K</c> 全员按 AI 抽取带入（不读写档案）；<c>--simul-finish</c> 回合上限取 <c>--rounds</c>，终局后全员按 AI 规则走完清算并核对件数守恒。</item>
/// <item><c>--simul-check</c> 只在显式给 <c>--profile=</c> 时读写档案（路径不能是缺省档案）：带入面板 → 开局登记 → 入槽 → 关窗提示 → 快速代打到回合上限 → 清算写回；
/// 档案里已有中途退出的在途记录时（第 3 次自检），只核对"上一局中途退出：保险件已归还"即退出。</item>
/// </list>
/// </remarks>
public sealed partial class GameRoot
{
    /// <summary>新局面板选择的真实 simul 回合上限；未套用预设时为空。</summary>
    private int? _selectedSimulRoundCap;
    /// <summary>新玩法带入面板「开始」时记下的本机清单（可为空清单）；带入带出关闭为 <c>null</c>。</summary>
    private RelicLoadout? _simulCarry;

    /// <summary>新玩法带入面板「开始」时记下的本机 5 槽显式槽位下标（v0.1 §11.1）。</summary>
    private ImmutableArray<int?>? _simulCarrySlots;

    /// <summary><c>--simul-carry=K</c>：探针里全员按 AI 抽取带入的件数（0 = 不带入）。</summary>
    private int _simulCarryAll;

    /// <summary><c>--simul-finish</c>：探针的回合上限取 <c>--rounds</c>，终局后走完清算。</summary>
    private bool _simulFinish;

    /// <summary>探针开局时全员带入件的入槽核对结果（<c>--simul-carry</c>）。</summary>
    private bool _simulCarrySlotsOk = true;

    /// <summary><c>--simul-check</c> 显式给了 <c>--profile=</c>：走带入与写回步骤。</summary>
    private bool _simulCheckProfile;

    private int _simulCheckSupplyStep;
    private int _simulCheckCarryStep;
    private RelicKind[] _simulCheckPicks = [];

    /// <summary>
    /// <c>--simul-check-lose</c>（须与 <c>--simul-check --profile=</c> 同用，S2）：带入 3 件（第 1 件勾保险），快速代打阶段本机每回合不部署，
    /// 终局多半判负，走"信物丢弃"面板（持有 3 件 &gt; 至多保留 2 件，覆盖确认禁用与拒绝原因）。不复制中途退出副本。
    /// </summary>
    private bool _simulCheckLose;

    /// <summary>
    /// <c>--simul-check-resign</c>（须与 <c>--simul-check</c> 同用，不与 <c>--simul-check-lose</c> 同用，S2）：信物步骤之后走"认输 → 二次确认（N5）→ 快进到终局（N2）"，
    /// 核对确认文案、快进零演出，终局后本机没有清算面板、总结写"认输"。
    /// </summary>
    private bool _simulCheckResign;

    private int _simulCheckResignPhase;

    /// <summary>带档案自检的带入面板步骤数。</summary>
    private const int SimulCheckSupplyDone = 3;

    /// <summary>带档案自检的开局核对步骤数。</summary>
    private const int SimulCheckCarryDone = 3;

    /// <summary>带档案自检的终局步骤号（与信物步骤 100 起不重）。</summary>
    private const int SimulCheckEndStep = 200;

    /// <summary><c>--simul-check</c> 的回合上限：信物步骤的最晚回合 + 4（新玩法标题栏不显示上限，AI 不读它）。</summary>
    private const int SimulCheckCarryRoundCap = SimulCheckRelicDeadline + 4;

    /// <summary>自检档案的中途退出副本文件名（第 2 次自检开局后复制，供第 3 次核对）。</summary>
    private const string SimulCheckInflightCopy = "profile-inflight.json";

    /// <summary><c>--simul-endgame-preview=retain|carryout|pick|summary</c>：清算面板截图预览（S2）。</summary>
    private SimulEndgamePreviewKind? _simulEndgamePreviewKind;

    private void ReadSimulCarryArgs(LaunchArgs args)
    {
        string? preview = args.Text("simul-endgame-preview", "retain / carryout / pick / summary");
        _simulEndgamePreviewKind = preview is null ? null
            : SimulEndgameSamples.Parse(preview) ?? throw new System.FormatException($"--simul-endgame-preview={preview} 无效：应为 retain、carryout、pick 或 summary。");
        _simulCarryAll = args.Value<int>("simul-carry", $"0–{RelicKinds.MaxCarried} 的整数（探针：全员按 AI 抽取带入的件数）",
            t => int.TryParse(t, out int v) && v >= 0 && v <= RelicKinds.MaxCarried ? v : null) ?? 0;
        _simulFinish = args.Flag("simul-finish");
        _simulCheckLose = args.Flag("simul-check-lose");
        _simulCheckResign = args.Flag("simul-check-resign");
    }

    /// <summary>
    /// 新玩法带入相关选项的组合校验、<c>--simul-check</c> 的档案隔离（不读写缺省档案），以及 <c>--simul-endgame-preview</c>（须单独与 <c>--map=</c> 和 <c>--screenshot=</c> 同用）。
    /// 返回 <c>true</c> 表示已按清算预览定好新玩法模式，调用方不再做其余组合校验。
    /// </summary>
    private bool CheckSimulCarryArgs(int rounds, bool mapSelect, string? mapId)
    {
        if (_simulEndgamePreviewKind is not null)
        {
            if (_simulMode || _autoDemo || _simulCheck || _pickCheck || mapSelect || mapId is null || _screenshotFrame < 0 || _carryPreview is not null)
            {
                throw new System.FormatException("--simul-endgame-preview= 须单独与 --map=<小图标识> 和 --screenshot= 同用（不与 --simul / --auto-demo / --simul-check / --pick-check / --map-select / --carry-preview= 同用）。");
            }

            _simulMode = true;
            return true;
        }

        if ((_simulCarryAll > 0 || _simulFinish) && !(_simulMode && _autoDemo))
        {
            throw new System.FormatException("--simul-carry= / --simul-finish 须与 --simul --auto-demo 同用（探针不读写档案）。");
        }

        if (_simulFinish && rounds == 0)
        {
            throw new System.FormatException("--simul-finish 须同时给出 --rounds=N（跑完这些回合即按回合上限终局）。");
        }

        if (_simulCheckLose && !(_simulCheck && _carryProfileGiven))
        {
            throw new System.FormatException("--simul-check-lose 须与 --simul-check --profile=<临时路径> 同用。");
        }

        if (_simulCheckResign && (!_simulCheck || _simulCheckLose))
        {
            throw new System.FormatException("--simul-check-resign 须与 --simul-check 同用，且不与 --simul-check-lose 同用。");
        }

        if (!_simulCheck)
        {
            return false;
        }

        if (!_carryProfileGiven)
        {
            _carryStore = null;   // 没有显式给 --profile=：关闭带入带出，绝不碰缺省档案
            return false;
        }

        if (_carryStore is { } store && SamePath(store.FilePath, RelicProfileStore.DefaultPath()))
        {
            throw new System.FormatException($"--simul-check 不能读写缺省档案 {RelicProfileStore.DefaultPath()}：请给一个临时路径。");
        }

        _simulCheckProfile = _carryStore is not null;
        return false;
    }

    private static bool SamePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), System.StringComparison.OrdinalIgnoreCase);

    /// <summary>新玩法带入面板「开始」（N1）：校验后只记下清单、进入选座；版本不符时本局关闭带入带出。不建局、不写档案。</summary>
    private void FinishSimulSupply(RelicLoadout mine)
    {
        if (_supplyCarryOff)
        {
            _simulCarry = null;
            _simulCarrySlots = null;
        }
        else
        {
            if (mine.RefusalAgainst(_carryStore!.Current) is { } refusal)
            {
                RefreshSupplyData($"不能这样带入：{refusal}。");
                return;
            }

            _simulCarry = mine;
            _simulCarrySlots = _supplySimul && mine.Count > 0 && _simulSlots.Count == mine.Count ? _simulSlots.ExplicitSlots : null;
        }

        _supplyMap = null;
        _supplyData = null;
        _hud.HideSupply();
        if (!ApplyPendingSeat())
        {
            _board.Build(_session.World.Board(), _session.ZoneOwners);
        }

        _dirty = true;
        GD.Print(_simulCarry is null
            ? "[carry] 新玩法：本局关闭带入带出。"
            : $"[carry] 新玩法{CarryTexts.Loadout(_simulCarry)}，开局时登记（档案 {_carryStore!.FilePath}）");
    }

    /// <summary>点座位开局：按带入面板的清单（或探针的全员抽取）建局；带入带出开启时立即登记在途记录，关窗开始提示。</summary>
    private SimulSession StartSimulSession(int zone) =>
        StartSimulCore((carry, drawAll, cap, slots) => SimulSession.Start(CurrentMap, _matchSeed, zone, carry, drawAll, cap, slots));

    private SimulSession StartSimulCore(System.Func<RelicLoadout?, int, int?, ImmutableArray<int?>?, SimulSession> factory)
    {
        bool carryOn = _carryStore is not null && _simulCarry is not null;
        int? cap = _simulFinish ? _rounds : _simulCheck ? SimulCheckCarryRoundCap : _selectedSimulRoundCap;   // --simul-check 两种跑法都在回合上限终局后走清算面板
        SimulSession session = factory(carryOn ? _simulCarry : null, _simulCarryAll, cap, carryOn ? _simulCarrySlots : null);
        if (carryOn)
        {
            // 对局标识只用于在途记录的"同一局只结算一次"：种子 + 计时器读数（不参与任何对局随机），加 simul- 前缀以便在档案里区分。
            session.BeginCarry(_carryStore!, $"simul-{_matchSeed:X16}-{Stopwatch.GetTimestamp():X}");
            GetTree().AutoAcceptQuit = false;
        }

        if (_simulCarryAll > 0)
        {
            _simulCarrySlotsOk = CarrySlotsMatch(session);
        }

        return session;
    }

    /// <summary>开局后的带入摘要行（只在带入带出开启或探针带入时打印，其余情形不多打一行）。</summary>
    private void PrintSimulCarryStart()
    {
        SimulSession s = _simul!;
        if (s.CarryStore is { } store)
        {
            GD.Print($"[simul] 开局{CarryTexts.Loadout(s.MyCarry)}；{CarryTexts.Stock(store.Current)}（对局标识 {s.MatchId}）");
        }

        if (_simulCarryAll > 0)
        {
            GD.Print($"[simul] 探针：全员带入 {_simulCarryAll} 件，开局入槽（保险件在安全槽、其余依次在槽 3 起）{(_simulCarrySlotsOk ? "通过" : "失败")}；"
                + string.Join(" ", s.CarryIn.Select(c => $"{Labels.Player(c.Key)}[{c.Value}]")));
        }
    }

    /// <summary>全员的带入件是否按 <see cref="SimulCarry.TargetSlots"/> 入槽（G1）：种类、带入与保险标记都对上，放不下的进列表。</summary>
    private static bool CarrySlotsMatch(SimulSession s)
    {
        foreach ((PlayerId player, RelicLoadout loadout) in s.CarryIn)
        {
            SimulLoadoutView view = s.LoadoutOf(player);
            ImmutableArray<int?> target = SimulCarry.TargetSlots(loadout);
            List<SimulHeldRelic> inList = [.. view.List.Select(view.Relic)];
            for (int i = 0; i < loadout.Count; i++)
            {
                CarriedRelic item = loadout.Items[i];
                SimulHeldRelic? held = target[i] is { } slot
                    ? view.Slots[slot].RelicId is { } id ? view.Relic(id) : null
                    : inList.FirstOrDefault(h => h.Kind == item.Kind && h.Carried && h.Insured == item.Insured);
                if (held is null || held.Kind != item.Kind || !held.Carried || held.Insured != item.Insured)
                {
                    return false;
                }

                inList.Remove(held);
            }
        }

        return true;
    }

    /// <summary>
    /// 终局后的每帧（有人值守）：清算未完成且本机没有待做的选择时推进一次；轮到本机就按预选（N3）初始化清算面板、等本机确认（没有可选的件即代交）；完成后写回一次并显示总结。
    /// </summary>
    private void DriveSimulEndgame()
    {
        SimulSession s = _simul!;
        if (s.EndgameDone)
        {
            return;
        }

        if (s.EndgameReport is null)
        {
            if (s.EndgamePending is not null)
            {
                return;   // 等本机在清算面板上确认（S2）；确认之后 EndgamePending 清空，下一帧再推进
            }

            if (s.AdvanceEndgame() is { } mine)
            {
                if (SimulEndgamePanel.AutoSkip(mine))
                {
                    // 没有可选的件：不弹面板，直接代交（保留沿用安全槽，带出与挑选交空）。
                    s.SubmitEndgame(mine.Step == SimulEndgameStep.Retain ? null : ImmutableArray<int>.Empty);
                    GD.Print($"[simul] 清算：本机{EndgameStepName(mine.Step)}没有可选的信物，直接代交");
                }
                else
                {
                    s.PrepareEndgamePicker(mine);   // 清算面板以预选（N3）为初始状态
                    GD.Print($"[simul] 清算：轮到本机{EndgameStepName(mine.Step)}（候选 {mine.Candidates.Length} 件、至多 {mine.Limit} 件），预选 [{string.Join(", ", s.EndgamePicker.Selected.Select(id => $"#{id}"))}]");
                }

                _dirty = true;
                return;
            }
        }

        if (s.EndgameReport is not null)
        {
            FinishSimulEndgame(s);
        }
    }

    /// <summary>清算完成（报告一出来就处理）：先写回一次（有档案存取时），关窗不再提示，打印每人一行、奖池与档案行；总结面板随后显示（S2）。</summary>
    private void FinishSimulEndgame(SimulSession s)
    {
        if (_attended && !TutorialActive && _settingsStore is not null && !_countedAttendedMatch)
        {
            _countedAttendedMatch = true;
            RecordAttendedMatch();
        }
        SimulProfileWrite write = s.CompleteEndgame(readOnly: _supplyCarryOff);
        if (s.CarryStore is not null)
        {
            GetTree().AutoAcceptQuit = true;
        }

        SimulEndgameReport report = s.EndgameReport!;
        foreach (SimulEndgamePlayer p in report.Players)
        {
            GD.Print($"[simul] 清算 {SimulTexts.EndgameRow(p, s.Me)}");
        }

        GD.Print($"[simul] 清算 {SimulTexts.EndgamePoolLine(report)}");
        GD.Print($"[simul] 清算 {SimulTexts.EndgameProfileLine(write, report.Of(s.Me).Gains, s.CarryStore?.Current)}");
        s.Notice = SimulTexts.EndgameDoneTitle;
        _dirty = true;
    }

    private static string EndgameStepName(SimulEndgameStep step) => step switch
    {
        SimulEndgameStep.Retain => "保留",
        SimulEndgameStep.CarryOut => "带出",
        _ => "挑选",
    };

    /// <summary>离开对局（已 Begin、未写回）的提示：按阶段给三种文案；已写回为 <c>null</c>（不提示）。确认后在途记录留到下次带入面板按中途退出结算（见 <c>ConfirmLeave</c>）。</summary>
    private string? SimulLeaveWarning()
    {
        SimulSession s = _simul!;
        if (s.EndgameDone)
        {
            return null;
        }

        RelicKind[] insured = [.. s.MyCarry.Items.Where(i => i.Insured).Select(i => i.Kind)];
        return SimulTexts.QuitWarning(SimulEndgamePanel.QuitStage(s.IsOver, s.IsActive), insured);
    }

    /// <summary>
    /// 探针收尾的带入与清算部分：<c>--simul-carry</c> 的开局入槽核对；<c>--simul-finish</c> 时全员（本机也按 AI 规则）走完清算，核对件数守恒并打印清算行。
    /// 两个开关都不给时什么也不做、不打印（现有探针输出逐字节不变）。
    /// </summary>
    private bool FinishSimulProbeCarry()
    {
        bool ok = _simulCarrySlotsOk;
        if (!_simulFinish)
        {
            return ok;
        }

        SimulSession s = _simul!;
        if (!s.IsOver)
        {
            GD.Print($"[simul] 探针：--simul-finish 应在第 {_rounds} 回合按回合上限终局，实际未终局；失败");
            return false;
        }

        bool done = s.AdvanceEndgame(meToo: true) is null;
        s.CompleteEndgame(readOnly: false);
        SimulEndgameReport report = s.EndgameReport!;
        foreach (SimulEndgamePlayer p in report.Players)
        {
            GD.Print($"[simul] 清算 {SimulTexts.EndgameRow(p, s.Me)}");
        }

        GD.Print($"[simul] 清算 {SimulTexts.EndgamePoolLine(report)}");
        ImmutableArray<string> problems = SimulEndgamePanel.Audit(report);
        bool good = done && problems.IsEmpty && s.ProfileWrite == SimulProfileWrite.CarryOff;
        GD.Print($"[simul] 探针：终局原因 {Labels.SimulEndReason(s.Result!.Reason)}，清算{(done ? "完成" : "未完成")}，"
            + $"持有 {report.Players.Sum(p => p.Held.Length)} = 保留 {report.Players.Sum(p => p.Retained.Length)} + 入池 {report.Pool.Length} + 带出 {report.Players.Sum(p => p.CarriedOut.Length)} + 未带出消失 {report.Players.Sum(p => p.Dropped.Length)}，"
            + $"挑选 {report.Players.Sum(p => p.Picked.Length)} + 奖池剩余消失 {report.Vanished.Length} = 奖池 {report.Pool.Length}"
            + (problems.IsEmpty ? string.Empty : $"；问题：{string.Join("；", problems)}") + $"；{(good ? "通过" : "失败")}");
        return ok && good;
    }

    // ---------- --simul-check 带档案的步骤 ----------

    /// <summary>
    /// 带入面板阶段的自检步骤（这一阶段 <c>_Process</c> 不经过 <see cref="DriveSimul"/>）：新建档案 → 加两件（第 1 件勾保险）→「开始」。
    /// 档案里有中途退出的在途记录（第 3 次自检，档案为第 2 次复制的副本）时，只核对"上一局中途退出：保险件已归还"与库存即退出。
    /// </summary>
    private void StepSimulCheckSupply()
    {
        if (!_simulCheckProfile || _simulCheckSupplyStep >= SimulCheckSupplyDone || _supplyData is not { } data)
        {
            return;
        }

        if (++_simulCheckFrames > 2_000)
        {
            SimulCheckLine(false, "带入面板步骤 2000 帧内没有走完");
            FinishSimulCheck();
            return;
        }

        if (_simulCheckWait > 0)
        {
            _simulCheckWait--;
            return;
        }

        RelicProfile current = _carryStore!.Current;
        _simulCheckPicks = [.. RelicKinds.Order.Where(k => RelicProfile.New.StockOf(k) > 0).Take(_simulCheckLose ? 3 : 2)];
        switch (_simulCheckSupplyStep)
        {
            case 0:
                if (data.Notices.Any(n => n.StartsWith("上一局中途退出", System.StringComparison.Ordinal)))
                {
                    // 第 3 次：副本是第 2 次开局后的档案（扣了两件、在途记录里第 1 件勾保险）→ 中途退出只归还保险件。
                    string notice = data.Notices.First(n => n.StartsWith("上一局中途退出", System.StringComparison.Ordinal));
                    bool stockOk = RelicKinds.Order.All(k => current.StockOf(k) == RelicProfile.New.StockOf(k) - (k == _simulCheckPicks[1] ? 1 : 0));
                    SimulCheckLine(notice.Contains($"保险件 {CarryTexts.Relic(_simulCheckPicks[0])} 已归还", System.StringComparison.Ordinal) && stockOk && current.InFlight is null,
                        $"中途退出的在途记录：{notice}；{CarryTexts.Stock(current)}");
                    FinishSimulCheck();
                    return;
                }

                bool fresh = data.Notices.Any(n => n.StartsWith("已新建档案", System.StringComparison.Ordinal))
                    && current.InFlight is null && RelicKinds.Order.All(k => current.StockOf(k) == RelicProfile.New.StockOf(k));
                SimulCheckLine(fresh && data.Rules == SimulTexts.SupplyRules && _hud.SupplyOpen,
                    $"带入面板（新玩法说明）：新建自检档案 {_carryStore.FilePath}；{CarryTexts.Stock(current)}");
                foreach (RelicKind kind in _simulCheckPicks)
                {
                    OnSupplyAdd(kind);
                }

                break;
            case 1:
                SimulCheckLine(_picker.Count == _simulCheckPicks.Length, $"带入 1 件 ×{_simulCheckPicks.Length}：{CarryTexts.Loadout(_picker.Loadout)}");
                OnSupplyInsure(0);
                break;
            default:
                SimulCheckLine(_picker.InsuredCount == 1 && _picker.Items[0].Insured, $"勾保险：{CarryTexts.Loadout(_picker.Loadout)}");
                FinishSupply(_picker.Loadout);   // 与面板「开始」同一入口
                break;
        }

        _simulCheckSupplyStep++;
        _simulCheckWait = 2;
    }

    /// <summary>开局后的核对：档案扣了两件并写了在途记录（标识一致）、入槽符合 G1 且标"带入"、关窗提示与取消。</summary>
    private bool StepSimulCheckCarry(SimulSession s)
    {
        switch (_simulCheckCarryStep)
        {
            case 0:
                RelicProfile disk = ReadCheckProfile();
                bool stockOk = RelicKinds.Order.All(k => disk.StockOf(k) == RelicProfile.New.StockOf(k) - _simulCheckPicks.Count(p => p == k));
                bool flightOk = disk.InFlight is { } flight && flight.MatchId == s.MatchId && flight.Carried.SequenceEqual(s.MyCarry.Items);
                SimulCheckLine(stockOk && flightOk, $"点座位开局：档案扣 {_simulCheckPicks.Length} 件、写在途记录（{s.MatchId}）；{CarryTexts.Stock(disk)}");
                SimulRelicPanelView panel = SimulRelicPanel.Build(s.Relics, s.Me, s.Me, editable: true);
                bool slotsOk = CarrySlotsMatch(s)
                    && panel.Slots[0].Relic is { } safe && safe.Kind == _simulCheckPicks[0] && safe.NameText.EndsWith("（带入·保）", System.StringComparison.Ordinal)
                    && panel.Slots[2].Relic is { } risk && risk.Kind == _simulCheckPicks[1] && risk.NameText.EndsWith("（带入）", System.StringComparison.Ordinal);
                SimulCheckLine(slotsOk, $"入槽（G1）：安全槽 1 = {panel.Slots[0].Relic?.NameText}，槽 3 = {panel.Slots[2].Relic?.NameText}；AI 各带 {s.MyCarry.Count} 件");
                if (!_simulCheckLose && !Path.GetFileName(_carryStore!.FilePath).Equals(SimulCheckInflightCopy, System.StringComparison.OrdinalIgnoreCase))
                {
                    string copy = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(_carryStore.FilePath))!, SimulCheckInflightCopy);
                    File.Copy(_carryStore.FilePath, copy, overwrite: true);
                    GD.Print($"[simul-check] 第 {_frame} 帧 已复制开局后的档案到 {copy}（第 3 次自检用：中途退出只归还保险件）");
                }

                Notification((int)NotificationWMCloseRequest);   // 关窗请求：走 _Notification 的真实入口
                break;
            case 1:
                string text = _hud.ConfirmText;
                SimulCheckLine(_hud.ConfirmOpen && text.StartsWith("现在退出按中途退出处理", System.StringComparison.Ordinal)
                    && text.Contains($"保险的 1 件（{CarryTexts.Relic(_simulCheckPicks[0])}）", System.StringComparison.Ordinal), $"关窗提示：{text}");
                _hud.HideConfirm();   // 与"取消"同效
                break;
            default:
                SimulCheckLine(!_hud.ConfirmOpen && !GetTree().AutoAcceptQuit, "取消：继续对局，关窗仍会提示");
                break;
        }

        _simulCheckCarryStep++;
        _simulCheckWait = 2;
        return true;
    }

    // ---------- --simul-check 的清算面板与总结（S2，两种跑法都走） ----------

    private (PlayerId Player, SimulEndgameStep Step)? _simulCheckPanelKey;
    private int _simulCheckPanelPhase;
    private int _simulCheckSummaryPhase;
    private readonly Dictionary<SimulEndgameStep, ImmutableArray<int>> _simulCheckChosen = [];

    /// <summary>
    /// 快速代打到回合上限终局之后：本机有待做的选择就走清算面板（按身份分支：败者保留 / 胜者带出、挑选），清算完成后核对总结、收起与再打开；
    /// 带档案时再核对写回。等 AI 与推进的帧返回 <c>false</c>，交给正常推进。
    /// </summary>
    private bool StepSimulCheckEnd(SimulSession s)
    {
        if (_simulCheckResign && _simulCheckResignPhase < 3)
        {
            StepSimulCheckResign(s);
            _simulCheckWait = 2;
            return true;
        }

        if (!s.IsOver || (!s.EndgameDone && s.EndgamePending is null))
        {
            if (s.Round > SimulCheckCarryRoundCap + 1)
            {
                SimulCheckLine(false, $"第 {SimulCheckCarryRoundCap} 回合按回合上限终局并进入清算（现为第 {s.Round} 回合）");
                FinishSimulCheck();
                return true;
            }

            return false;   // 交给正常推进：零演出快速代打；终局后 DriveSimulEndgame 推进清算（本机交完之后的那一帧同样在这里放行）
        }

        if (_simulCheckWait > 0)
        {
            _simulCheckWait--;
            return true;
        }

        if (s.EndgamePending is { } pending)
        {
            StepSimulCheckPanel(s, pending);
        }
        else
        {
            StepSimulCheckSummary(s);
        }

        _simulCheckWait = 2;
        return true;
    }

    /// <summary>
    /// 清算面板的一项（与面板按钮同一入口）：① 面板显示、初始为预选、确认可用与 Core 判定一致；② 候选比上限多时全选 → 确认禁用、写出拒绝原因、硬交被拒且状态不变，
    /// 再从末尾取消到上限；③ 改一下选择（取消最后一件，或选上第一件）→ 确认。记下所交，清算完成后与报告核对。
    /// </summary>
    private void StepSimulCheckPanel(SimulSession s, SimulEndgamePending pending)
    {
        if (_simulCheckPanelKey != (pending.Player, pending.Step))
        {
            _simulCheckPanelKey = (pending.Player, pending.Step);
            _simulCheckPanelPhase = 0;
            return;   // 新的一项：先留两帧让面板刷出来
        }

        string step = EndgameStepName(pending.Step);
        int coreMax = pending.Step switch
        {
            SimulEndgameStep.Retain => SimulEndgame.MaxRetained,
            SimulEndgameStep.CarryOut => SimulEndgame.MaxCarriedOut,
            _ => pending.Limit,
        };
        SimulEndgameStepView? view = s.EndgameStep;
        switch (_simulCheckPanelPhase)
        {
            case 0:
                string role = s.WinnerRank is { } rank ? $"胜者第 {rank} 名" : "败者";
                GD.Print($"[simul-check] 第 {_frame} 帧 本机清算身份：{role}；轮到{step}（候选 {pending.Candidates.Length} 件、至多 {pending.Limit} 件）");
                SimulCheckLine(view is not null && _hud.SimulEndgameStepShown && view.Rows.Length == pending.Candidates.Length
                    && s.EndgamePicker.Selected.SequenceEqual(SimulEndgamePanel.Preselect(pending)) && view.CanConfirm == (s.EndgameRefusal is null),
                    $"{step}面板接在终局面板下方，初始为预选 [{Ids(s.EndgamePicker.Selected)}]（{view?.CountText}），确认{(view?.CanConfirm == true ? "可用" : "禁用")}");
                if (pending.Candidates.Length > coreMax)
                {
                    foreach (SimulEndgameRelic c in pending.Candidates.Where(c => !s.EndgamePicker.Selected.Contains(c.Id)))
                    {
                        SimulDo(x => x.ToggleEndgame(c.Id));   // 与候选行按钮同一入口
                    }

                    _simulCheckPanelPhase = 1;
                }
                else
                {
                    GD.Print($"[simul-check] 第 {_frame} 帧 候选 {pending.Candidates.Length} 件不超过上限 {coreMax}，跳过超额步骤");
                    _simulCheckPanelPhase = 2;
                }

                return;
            case 1:
                SimulCheckLine(view is { CanConfirm: false, RefusalText: not null } && _hud.SimulEndgameStepShown,
                    $"全选 {s.EndgamePicker.Selected.Length} 件：确认禁用，{view?.RefusalText}");
                SimulDo(x => x.ConfirmEndgame());   // 硬交（按钮已禁用，这里直接走同一入口）
                SimulCheckLine(s.EndgamePending == pending && s.Notice.Length > 0, $"硬交被 Core 拒绝、状态不变：{s.Notice}");
                while (s.EndgamePicker.Selected.Length > coreMax)
                {
                    int last = s.EndgamePicker.Selected[^1];
                    SimulDo(x => x.ToggleEndgame(last));
                }

                _simulCheckPanelPhase = 2;
                return;
            default:
                ImmutableArray<int> selected = s.EndgamePicker.Selected;
                if (!selected.IsEmpty)
                {
                    SimulDo(x => x.ToggleEndgame(selected[^1]));   // 取消最后一件
                }
                else
                {
                    SimulDo(x => x.ToggleEndgame(pending.Candidates[0].Id));   // 选上第一件
                }

                ImmutableArray<int> chosen = s.EndgamePicker.Selected;
                SimulCheckLine(s.EndgameRefusal is null && s.EndgameStep is { CanConfirm: true }, $"点选后 [{Ids(chosen)}]：确认可用");
                _simulCheckChosen[pending.Step] = chosen;
                SimulDo(x => x.ConfirmEndgame());   // 与「确认」按钮同一入口
                SimulCheckLine(s.EndgamePending is null, $"确认{step}");
                return;
        }
    }

    /// <summary>
    /// 清算完成之后：报告里本机的保留 / 带出 / 挑选就是面板上交的；件数守恒；总结显示（每人一行、奖池、档案）；收起与再打开；带档案时核对写回。
    /// </summary>
    private void StepSimulCheckSummary(SimulSession s)
    {
        SimulEndgameReport report = s.EndgameReport!;
        SimulEndgamePlayer me = report.Of(s.Me);
        switch (_simulCheckSummaryPhase++)
        {
            case 0:
                bool chosenOk = _simulCheckChosen.All(c => c.Key switch
                {
                    SimulEndgameStep.Retain => me.Retained.Select(r => r.Id).Order().SequenceEqual(c.Value.Order()),
                    SimulEndgameStep.CarryOut => me.CarriedOut.Select(r => r.Id).Order().SequenceEqual(c.Value.Order()),
                    _ => me.Picked.Select(r => r.Id).Order().SequenceEqual(c.Value.Order()),
                });
                SimulCheckLine(chosenOk && (!_simulCheckResign || (me.Role == SimulEndgameRole.Resigned && _simulCheckChosen.Count == 0)), _simulCheckChosen.Count == 0
                    ? (me.Role == SimulEndgameRole.Resigned ? "本机已认输：没有清算面板，按认输时的安全槽保留" : "本机没有要在面板上做的选择（没有可选的信物，已代交）")
                    : $"报告里本机的{string.Join("、", _simulCheckChosen.Keys.Select(EndgameStepName))}就是面板上交的");
                if (_simulCheckResign)
                {
                    SimulCheckLine(s.FastForward && _simulLastShowMs == 0 && s.EndgameSummary?.Rows[0].StartsWith("你：认输", System.StringComparison.Ordinal) == true,
                        $"快进到终局：最后一次揭晓演出 {_simulLastShowMs} ms（零演出），总结本机一行为认输");
                }

                ImmutableArray<string> problems = SimulEndgamePanel.Audit(report);
                SimulCheckLine(problems.IsEmpty, $"终局（{Labels.SimulEndReason(s.Result!.Reason)}，第 {s.Result.Round} 回合）清算完成：{SimulTexts.EndgameRow(me, s.Me)}；件数守恒{(problems.IsEmpty ? string.Empty : $"：{string.Join("；", problems)}")}");
                SimulEndgameSummaryView? summary = s.EndgameSummary;
                SimulCheckLine(_hud.SimulEndgameSummaryShown && summary is not null && summary.Rows.Length == report.Players.Length,
                    $"清算总结：{summary?.Rows.Length} 行；{summary?.PoolLine}；{summary?.ProfileLine}");
                SimulDo(x => x.ToggleEndgameSummary());   // 「收起」
                return;
            case 1:
                SimulCheckLine(!_hud.SimulEndgameSummaryShown && s.EndgameDismissed, "收起清算总结");
                SimulDo(x => x.ToggleEndgameSummary());   // 行动面板「清算总结」
                return;
            default:
                SimulCheckLine(_hud.SimulEndgameSummaryShown && !s.EndgameDismissed, "再打开清算总结");
                if (_simulCheckProfile)
                {
                    RelicProfile disk = ReadCheckProfile();
                    bool stockOk = RelicKinds.Order.All(k =>
                        disk.StockOf(k) == RelicProfile.New.StockOf(k) - _simulCheckPicks.Count(p => p == k) + me.Gains.Count(g => g.Kind == k));
                    SimulCheckLine(s.ProfileWrite == SimulProfileWrite.Written && disk.InFlight is null && stockOk,
                        $"写回档案：{SimulTexts.EndgameProfileLine(s.ProfileWrite!.Value, me.Gains, disk)}");
                    SimulCheckLine(!SimulCarry.WriteBack(s.CarryStore!, s.MatchId, report, s.Me), "同一局再写回一次：被忽略");
                    SimulCheckLine(GetTree().AutoAcceptQuit, "写回之后关窗不再提示");
                }
                else
                {
                    SimulCheckLine(s.ProfileWrite == SimulProfileWrite.CarryOff, "带入带出关闭：清算照走、不写档案");
                }

                FinishSimulCheck();
                return;
        }
    }

    /// <summary>认输与快进（N5 / N2）：认输按钮 → 确认框文案 → 确认 → 行动面板「快进到终局」→ 快进开启。之后交给终局步骤（本机不再部署、AI 不停顿、零演出）。</summary>
    private void StepSimulCheckResign(SimulSession s)
    {
        switch (_simulCheckResignPhase++)
        {
            case 0:
                ConfirmSimulResign();   // 与「认输」按钮同一入口
                return;
            case 1:
                SimulCheckLine(_hud.ConfirmOpen && _hud.ConfirmText == SimulTexts.ResignConfirm && s.IsActive, $"认输先二次确认：{_hud.ConfirmText}");
                _hud.HideConfirm();
                SimulDo(x => x.Resign());   // 确认框「确认认输」执行的同一动作
                return;
            default:
                SimulCheckLine(!s.IsActive && !s.IsOver, "确认认输：本机不再部署，对局由 AI 继续");
                SimulDo(x => x.StartFastForward());   // 与行动面板「快进到终局」同一入口
                SimulCheckLine(s.FastForward && s.Notice == SimulTexts.FastForwarding, $"快进到终局：{s.Notice}");
                return;
        }
    }

    private static string Ids(IEnumerable<int> ids) => string.Join(", ", ids.Select(id => $"#{id}"));

    // ---------- 认输确认（N5）与清算预览（S2） ----------

    /// <summary>认输先二次确认（N5），确认后经 <see cref="SimulSession.Resign"/>。</summary>
    private void ConfirmSimulResign()
    {
        if (_simul is null || ShowPlaying || !_simul.IsActive || _simul.IsOver)
        {
            return;
        }

        _hud.ShowConfirm(SimulTexts.ResignConfirm, SimulTexts.ResignConfirmYes, () => SimulDo(s => s.Resign()));
    }

    /// <summary><c>--simul-endgame-preview</c>：把示例清算的一种画面挂到中央面板（只做展示、不推进对局、不碰档案）。</summary>
    private void ShowSimulEndgamePreview(SimulEndgamePreviewKind kind)
    {
        static SimulEndgameStepView Step(SimulEndgamePending pending, int? rank, ImmutableArray<SimulEndgameRelic>? pool)
        {
            var picker = new SimulEndgamePicker();
            picker.Reset(pending);
            return SimulEndgamePanel.Step(pending, picker, refusal: null, rank, pool);
        }

        _hud.SimulEndgamePreview = kind switch
        {
            SimulEndgamePreviewKind.Retain => (Step(SimulEndgameSamples.RetainPending(), null, null), null),
            SimulEndgamePreviewKind.CarryOut => (Step(SimulEndgameSamples.CarryOutPending(), 2, null), null),
            SimulEndgamePreviewKind.Pick => (Step(SimulEndgameSamples.PickPending(), 2, SimulEndgameSamples.Pool()), null),
            _ => (null, SimulEndgamePanel.Summary(SimulEndgameSamples.Report(), SimulEndgameSamples.Me, SimulProfileWrite.Written, SimulEndgameSamples.ProfileAfter())),
        };
        _dirty = true;
        GD.Print($"[simul-c] 清算预览：{kind}（示例清算，不读写任何档案）");
    }

    /// <summary>新玩法截图的取景自证一行（S2）：中央面板开关与矩形、清算段画了什么、本机信物面板开关。</summary>
    private string SimulShotLine()
    {
        Rect2 center = _hud.CenterRect;
        string preview = _simulEndgamePreviewKind is { } kind ? $"清算预览 {kind}" : "清算预览 无";
        return $"[simul-c] {preview}；中央面板 {(_hud.CenterOpen ? $"开 ({center.Position.X:0}, {center.Position.Y:0}) {center.Size.X:0}×{center.Size.Y:0}" : "关")}，"
            + $"清算段 {(_hud.SimulEndgameStepShown ? "本机这一步" : _hud.SimulEndgameSummaryShown ? "总结" : "无")}，信物面板 {(_simul?.RelicPanelOpen == true ? "开" : "关")}";
    }

    /// <summary>
    /// 另建一个档案存取读同一路径（文件已存在且有效时 <see cref="RelicProfileStore.Load"/> 不写盘），核对磁盘上的内容。
    /// 时钟只用于损坏备份的文件名，这里不会用到；图形版唯一的系统墙钟留在 <see cref="ReadCarryArgs"/>（源码扫描守门要求恰好一处）。
    /// </summary>
    private RelicProfile ReadCheckProfile()
    {
        var reader = new RelicProfileStore(_carryStore!.FilePath, static () => System.DateTimeOffset.UnixEpoch);
        reader.Load();
        return reader.Current;
    }
}
