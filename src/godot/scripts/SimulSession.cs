using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Siege.Core.Batch;
using Siege.Core.Board;
using Siege.Core.Determinism;
using Siege.Core.PieceRelics;
using Siege.Core.Recruit;
using Siege.Core.Scoring;
using Siege.Core.Simul;
using Siege.Presentation.Hud;
using Siege.Presentation.Recruit;
using Siege.Presentation.Show;
using Siege.Presentation.Text;
using Siege.Presentation.Visibility;

namespace Siege.Godot;

/// <summary>
/// 新玩法（simul-a，同时决策）的对局驱动：<b>单线程</b>，与 <see cref="MatchSession"/> 并列、互不分支。持有 <see cref="SimulFlow"/>、本机玩家与种子；
/// 本机的整理手牌、征召、暂放、提交、撤回、认输一律经 <see cref="SimulPrep"/> 句柄，AI 每次一名（<see cref="SimulGreedyAi"/>），
/// 揭晓前后各取一次本机投影生成演出节拍（<see cref="SimulBeats"/>）。本类只接线，不含任何规则计算——界面要显示的一切都从 <see cref="World"/> / <see cref="Payload"/> 取。
/// </summary>
public sealed class SimulSession
{
    private readonly SimulFlow _flow;

    private SimulSession(SimulFlow flow, PlayerId me, ulong seed)
    {
        _flow = flow;
        Me = me;
        RelicViewOf = me;
        Seed = seed;
        Payload = flow.PublishFor(me);
        World = Build(Payload);
    }

    /// <summary>
    /// 开局（A3 裁决 D6）：本机是玩家 1（P0），在 3D 场景里点中的出生座位 <paramref name="zone"/> 即本机的选择，其余玩家经 flag-pick 盲选（座位互斥），锁定后进入第 1 回合。
    /// 人数 = 地图人数；只开小图（规则层建局时校验）。
    /// </summary>
    /// <param name="carry">本机的带入清单（simul-c C3：带入带出开启时来自带入面板，可为空清单）；AI 经 <see cref="RelicCarryAi.ForHumanMatch"/> 带同等件数（M2）。<c>null</c> 即带入带出关闭。</param>
    /// <param name="drawAll">只给无人值守探针（<c>--simul-carry=K</c>）：全员（本机也算 AI）按 <see cref="RelicCarryAi.Draw"/> 各带入 K 件，不读写档案；与 <paramref name="carry"/> 互斥。</param>
    /// <param name="roundCap">回合上限（<c>--simul-finish</c> 与带档案的 <c>--simul-check</c> 用）；<c>null</c> 即缺省。</param>
    /// <remarks>三个参数都不给时对局配置与引入带入之前相同（逐步相同）。</remarks>
    public static SimulSession Start(
        MapData map,
        ulong seed,
        int zone,
        RelicLoadout? carry = null,
        int drawAll = 0,
        int? roundCap = null,
        ImmutableArray<int?>? carrySlots = null)
    {
        ArgumentNullException.ThrowIfNull(map);
        if (carry is not null && drawAll > 0)
        {
            throw new ArgumentException("本机带入与全员按 AI 抽取带入不能同时给出。", nameof(drawAll));
        }

        PlayerId[] players = [.. Enumerable.Range(0, map.MaxPlayers).Select(i => new PlayerId(i))];
        PlayerId me = players[0];
        var gameSeed = new GameSeed(seed);
        SimulOptions? options = null;
        if (carry is not null || drawAll > 0 || roundCap is not null)
        {
            ImmutableSortedDictionary<PlayerId, RelicLoadout> carryIn = carry is not null
                ? RelicCarryAi.ForHumanMatch(gameSeed, players, me, carry)
                : RelicCarryAi.Draw(gameSeed, players, drawAll);
            ImmutableSortedDictionary<PlayerId, ImmutableArray<int?>> explicitSlots =
                SimulCarrySlotPicker.BuildExplicitSlots(me, carry, carrySlots);
            options = new SimulOptions
            {
                CarryIn = carryIn,
                CarrySlots = explicitSlots,
                RoundCap = roundCap,
            };
        }

        SimulFlow flow = SimulFlow.Create(map, gameSeed, players, options);
        flow.PlantPrototype((me, zone));
        return new SimulSession(flow, me, seed);
    }

    /// <summary>教学沙盘开局（12-18-simul-tutorial）：共用真实规则内核、不接档案存取。</summary>
    public static SimulSession StartTutorial(MapData map, SimulTutorialSetup setup)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(setup);
        SimulFlow flow = SimulFlow.CreateTutorial(map, setup);
        return new SimulSession(flow, setup.Seats[0].Player, setup.Seed);
    }

    /// <summary>本回合征召已选取的候选枚数（教学状态机只读）。</summary>
    public int RecruitPickedCount => RecruitPanel?.PicksMade ?? 0;

    /// <summary>本机玩家。</summary>
    public PlayerId Me { get; }

    /// <summary>对局种子。</summary>
    public ulong Seed { get; }

    /// <summary>本机观察者世界（渲染、信息层、预演都从这里取）。只在状态变化后重建。</summary>
    public ViewerWorld World { get; private set; }

    /// <summary>与 <see cref="World"/> 同一时刻的本机投影（含本人校验结果与座位归属）。</summary>
    public SimulViewerPayload Payload { get; private set; }

    /// <summary>当前地图（地形可被改造）。</summary>
    public MapData Map => _flow.Map;

    /// <summary>出生座位 → 玩家。</summary>
    public IReadOnlyDictionary<int, PlayerId> ZoneOwners => Payload.ZoneOwners;

    /// <summary>当前回合号。</summary>
    public int Round => _flow.Round;

    /// <summary>已结算回合的报告。</summary>
    public IReadOnlyList<SimulRoundReport> Reports => _flow.Reports;

    /// <summary>终局结果；未终局为 <c>null</c>。</summary>
    public SimulResult? Result => _flow.Result;

    public bool IsOver => _flow.Phase == SimulPhase.Ended;

    /// <summary>本机仍是参赛中。</summary>
    public bool IsActive => _flow.StatusOf(Me) == PlayerStatus.Active;

    /// <summary>本机本回合已无事可做：已提交、已认输或已终局。</summary>
    public bool MyPrepDone => IsOver || !IsActive || _flow.IsSubmitted(Me);

    /// <summary>本机还能改手牌与暂放（准备中、未提交）。</summary>
    public bool CanEdit => !MyPrepDone;

    /// <summary>本机是否已提交（可撤回）。</summary>
    public bool CanWithdraw => !IsOver && IsActive && _flow.IsSubmitted(Me);

    /// <summary>点格暂放时用的类型；为 <c>null</c> 时取手牌里的第一类。</summary>
    public PieceType? SelectedType { get; set; }

    /// <summary>状态提示（被拒原因、AI 提交、揭晓摘要）。</summary>
    public string Notice { get; set; } = string.Empty;

    /// <summary>征召面板是否展开（界面状态）。</summary>
    public bool RecruitOpen { get; private set; }

    /// <summary>盲盒征召与回合开始横幅控制器（2026-11-21-clash-recruit-reveal-design.md；接入新玩法 8 单位品质覆盖）。</summary>
    public RecruitRevealController RecruitReveal { get; } = new(CardQualityResolver.ForSimul());

    /// <summary>本机的征召面板；没打开过（或不在准备中）为 <c>null</c>。</summary>
    public RecruitPanelView? RecruitPanel => CanEdit && Prep.HandPhase == TurnPhase.Recruit ? Prep.Panel() : null;

    /// <summary>本机此刻的校验结果（准备中才有）。</summary>
    public SimulBatchCheck? Check => Payload.OwnCheck;

    /// <summary>本机此刻的暂放。</summary>
    public ImmutableArray<Placement> Staged => CanEdit ? Prep.Placements : [];

    /// <summary>每名玩家本回合的公开状态：参赛状态与是否已提交（对手只公开这两项，Q09）。按玩家编号。</summary>
    public ImmutableArray<(PlayerId Player, PlayerStatus Status, bool Submitted)> Seats =>
        [.. _flow.Players.Select(p => (p, _flow.StatusOf(p), _flow.IsSubmitted(p)))];

    /// <summary>全员公开手牌数量（v0.1 §6.2，不含未揭晓的暂放）。</summary>
    public ImmutableSortedDictionary<PlayerId, ImmutableSortedDictionary<PieceType, int>> PublicHandCounts => Payload.PublicHandCounts;

    /// <summary>某玩家公开手牌总枚数。</summary>
    public int PublicHandTotalOf(PlayerId player) =>
        Payload.PublicHandCounts.TryGetValue(player, out ImmutableSortedDictionary<PieceType, int>? counts) ? counts.Values.Sum() : 0;

    /// <summary>本机此刻的可部署格（单枚口径，S3 的高亮层读它）；不在准备中为空。</summary>
    public ImmutableArray<Coord> DeployableCells => CanEdit ? Prep.DeployableCells() : [];

    private SimulPrep Prep => _flow.PrepFor(Me);

    // ---------- 信物（simul-b B3 E5 / E6 / E8） ----------

    /// <summary>信物的公开视图（地图信物、全员配置、预告、顺位形成过程）。只读，与 <see cref="Payload"/> 同一时刻。</summary>
    public SimulRelicsView Relics => Payload.Relics;

    /// <summary>信物插槽面板是否展开（界面状态，R 键 / "信物 [R]" 按钮）。</summary>
    public bool RelicPanelOpen { get; private set; }

    /// <summary>面板当前显示谁的配置（E8：点座位切到他的只读视图）；缺省本机。</summary>
    public PlayerId RelicViewOf { get; private set; }

    /// <summary>面板的选择状态（先选信物、再点槽）。</summary>
    public SimulRelicSelection RelicSelection { get; } = new();

    /// <summary>面板视图模型（本机可编辑 = 准备中、未提交）。</summary>
    public SimulRelicPanelView RelicPanel => SimulRelicPanel.Build(Relics, RelicViewOf, Me, CanEdit, RelicSelection);

    /// <summary>开 / 关信物面板；收起时清空选择并切回本机视图。</summary>
    public void ToggleRelicPanel()
    {
        RelicPanelOpen = !RelicPanelOpen;
        RelicSelection.Clear();
        if (!RelicPanelOpen)
        {
            RelicViewOf = Me;
        }

        Rebuild();
    }

    /// <summary>E8：查看某名玩家的信物配置（展开面板；别人的只读）。再点同一名已在看的玩家即收起。</summary>
    public void ViewRelicsOf(PlayerId player)
    {
        if (RelicPanelOpen && RelicViewOf == player)
        {
            ToggleRelicPanel();
            return;
        }

        RelicViewOf = player;
        RelicPanelOpen = true;
        RelicSelection.Clear();
        Rebuild();
    }

    /// <summary>点列表里的一件信物（选中 / 取消）。只对本机可编辑的面板有效。</summary>
    public void ClickRelic(int relicId)
    {
        if (CanEdit && RelicViewOf == Me)
        {
            RelicSelection.ClickList(relicId);
        }

        Rebuild();
    }

    /// <summary>点一个插槽：按选择状态翻译成命令并执行（不合法的原因进 <see cref="Notice"/>）。</summary>
    public void ClickSlot(int slot) => Guard(() =>
    {
        if (!CanEdit || RelicViewOf != Me)
        {
            return;
        }

        bool occupied = Relics.LoadoutOf(Me).Slots.FirstOrDefault(s => s.Index == slot)?.RelicId is not null;
        if (RelicSelection.ClickSlot(slot, occupied) is { } command)
        {
            SimulRelicPanel.Execute(command, Prep);
        }
    });

    /// <summary>执行一条面板命令（装入 / 卸下 / 上下移）；执行前清空选择，不合法的原因进 <see cref="Notice"/>。</summary>
    public void RelicCommand(SimulRelicCommand? command) => Guard(() =>
    {
        RelicSelection.Clear();
        if (command is not null && CanEdit && RelicViewOf == Me)
        {
            SimulRelicPanel.Execute(command, Prep);
        }
    });

    // ---------- 本机操作（全部经 SimulPrep 句柄；被拒原因进 Notice） ----------

    /// <summary>点格：该格已有本机暂放即撤回，否则按所选类型暂放。</summary>
    public void ToggleStage(Coord coord) => Guard(() =>
    {
        if (!CanEdit)
        {
            return;
        }

        SimulPrep prep = Prep;
        if (prep.Placements.Any(p => p.Coord == coord))
        {
            prep.Unstage(coord);
            Notice = string.Empty;
            return;
        }

        // 只用还没暂放完的类型：所选类型还有剩就用它，否则取第一类有剩的；全部暂放完即拦下。
        PieceType? type = SelectedType is { } chosen && prep.Unstaged(chosen) > 0 ? chosen
            : prep.Hand().Types.Where(t => prep.Unstaged(t) > 0).Cast<PieceType?>().FirstOrDefault();
        if (type is not { } t)
        {
            Notice = prep.Hand().TotalCount == 0 ? SimulTexts.HandEmpty : SimulTexts.HandAllStaged;
            return;
        }

        // 暂放时就拦（Core 唯一判定）：超上限、手牌不够、该格不可部署、与已暂放落点同岛相邻，原因进顶部提示，不暂放。
        if (prep.StageRejection(coord, t) is { } issue)
        {
            Notice = issue.Message;
            return;
        }

        prep.Stage(coord, t);
        Notice = string.Empty;
    });

    /// <summary>撤回该格的暂放（没有暂放即无动作）。</summary>
    public void Unstage(Coord coord) => Guard(() =>
    {
        if (CanEdit && Prep.Placements.Any(p => p.Coord == coord))
        {
            Prep.Unstage(coord);
        }
    });

    /// <summary>新玩法取消单子匠人手动改地；永久改地均在落盘后由多子协同全自动确定性执行。</summary>
    public void CycleEdit(Coord? preferred)
    {
        _ = preferred;
    }

    /// <summary>当前将用于点格暂放（或悬停蓝图推演）的载体类型；全部手牌均已暂放或不可编辑时返回 <c>null</c>。</summary>
    public PieceType? ActiveStageType()
    {
        if (!CanEdit)
        {
            return null;
        }

        SimulPrep prep = Prep;
        return SelectedType is { } chosen && prep.Unstaged(chosen) > 0
            ? chosen
            : prep.Hand().Types.Where(t => prep.Unstaged(t) > 0).Cast<PieceType?>().FirstOrDefault();
    }

    /// <summary>
    /// 按当前已暂放单位与可选悬停格，向内核请求纯推演蓝图差异（仅当悬停格能合法暂放时叠加该悬停落子）。
    /// 本方法不作任何规则运算，校验与蓝图推演均由内核唯一完成。
    /// </summary>
    public SimulBlueprintDiff PreviewBlueprintAt(Coord? hover)
    {
        if (!CanEdit)
        {
            return SimulBlueprintDiff.Empty;
        }

        SimulPrep prep = Prep;
        Placement? hoverPlacement = null;
        if (hover is { } cell
            && !prep.Placements.Any(p => p.Coord == cell)
            && ActiveStageType() is { } type
            && prep.StageRejection(cell, type) is null)
        {
            hoverPlacement = new Placement(cell, type);
        }

        return prep.PreviewBlueprint(hoverPlacement);
    }

    /// <summary>清空暂放。</summary>
    public void Clear() => Guard(() =>
    {
        if (CanEdit)
        {
            Prep.Clear();
        }
    });

    /// <summary>进入新一轮征召的横幅与盲盒呈现；没人值守 / 快进时立刻全部翻正且不播横幅。</summary>
    public void BeginRecruitReveal(bool skipBanner = false, bool instant = false)
    {
        if (IsOver || !CanEdit)
        {
            RecruitReveal.Reset();
            return;
        }

        if (!instant && Prep.HandPhase != TurnPhase.Recruit)
        {
            Prep.EnterRecruit();
            Rebuild();
        }

        RecruitReveal.BeginRound(Round, RecruitPanel, skipBanner, instant);
        if (!instant && RecruitReveal.Snapshot.AutoOpened)
        {
            RecruitOpen = true;
        }
    }

    /// <summary>打开征召面板（候选是回合开始时预抽好的那一组）；保留已翻开卡牌的状态。</summary>
    public void OpenRecruit() => Guard(() =>
    {
        if (!CanEdit)
        {
            return;
        }

        if (Prep.HandPhase != TurnPhase.Recruit)
        {
            Prep.EnterRecruit();
        }

        Rebuild();
        if (RecruitReveal.Snapshot.Round != Round)
        {
            RecruitReveal.BeginRound(Round, RecruitPanel, skipBanner: true, instant: false);
        }
        else
        {
            RecruitReveal.SyncOffers(RecruitPanel);
        }

        RecruitOpen = true;
    });

    /// <summary>选取一个征召候选，同时同步盲盒控制器以保留其余卡面翻开态。</summary>
    public void Pick(int index) => Guard(() =>
    {
        if (CanEdit)
        {
            Prep.Pick(index);
            Rebuild();
            RecruitReveal.SyncOffers(RecruitPanel);
        }
    });

    /// <summary>点击盲盒卡：背面只翻开，已翻正且可选才拾取。</summary>
    public (RecruitCardClickResult Result, ImmutableArray<RecruitRevealCue> Cues) ClickRecruitCard(int index)
    {
        RecruitCardClickResult result = RecruitReveal.ClickCard(index);
        if (result == RecruitCardClickResult.PickRequested)
        {
            Pick(index);
        }

        return (result, RecruitReveal.DrainCues());
    }

    /// <summary>一键翻开全部剩余卡背。</summary>
    public ImmutableArray<RecruitRevealCue> RevealAllRecruit()
    {
        RecruitReveal.RevealAll();
        return RecruitReveal.DrainCues();
    }

    /// <summary>收起征召面板。</summary>
    public void CloseRecruit()
    {
        RecruitOpen = false;
        Rebuild();
    }

    /// <summary>提交当前暂放：校验不通过时保持可编辑，第一条原因进 <see cref="Notice"/>。</summary>
    public void Submit() => Guard(() =>
    {
        if (!CanEdit)
        {
            return;
        }

        SimulBatchCheck check = Prep.Submit();
        RecruitOpen = false;
        RecruitReveal.Reset();
        RelicSelection.Clear();
        Notice = check.IsValid ? SimulTexts.WaitingOthers : check.FirstReason ?? string.Empty;
    });

    /// <summary>本回合不部署：清空暂放并提交 0 个单位（不撤销本回合征召）。</summary>
    public void SubmitEmpty() => Guard(() =>
    {
        if (!CanEdit)
        {
            return;
        }

        Prep.Clear();
        Prep.Submit();
        RecruitOpen = false;
        RecruitReveal.Reset();
        RelicSelection.Clear();
        Notice = SimulTexts.WaitingOthers;
    });

    /// <summary>撤回提交（揭晓之前）。</summary>
    public void Withdraw() => Guard(() =>
    {
        if (CanWithdraw)
        {
            Prep.Withdraw();
            Notice = string.Empty;
        }
    });

    /// <summary>认输（Q11）：本回合的暂放作废、不扣牌，单位留在场上。</summary>
    public void Resign() => Guard(() =>
    {
        if (!IsOver && IsActive)
        {
            _flow.Resign(Me);
            Notice = SimulTexts.Resigned;
        }
    });

    // ---------- 局外带入与终局清算（simul-c C3）：只接线，清算一律由 Core 给出，档案一律经 RelicProfileStore ----------

    /// <summary>本局的档案存取；带入带出关闭（含 <c>--no-carry</c>、自动化模式、档案版本更新）时为 <c>null</c>。</summary>
    public RelicProfileStore? CarryStore { get; private set; }

    /// <summary>在途记录的对局标识（只用于"同一局只结算一次"）。</summary>
    public string MatchId { get; private set; } = string.Empty;

    /// <summary>本机的带入清单（不带入为空清单）。</summary>
    public RelicLoadout MyCarry => _flow.Options.CarryIn.GetValueOrDefault(Me) ?? RelicLoadout.Empty;

    /// <summary>全员的带入清单（开局入槽核对用）。</summary>
    public ImmutableSortedDictionary<PlayerId, RelicLoadout> CarryIn => _flow.Options.CarryIn;

    /// <summary>某玩家的信物配置（开局入槽核对用）。</summary>
    public SimulLoadoutView LoadoutOf(PlayerId player) => _flow.LoadoutOf(player);

    /// <summary>
    /// 开局登记（N1：点座位开局时调，清单为空也调——不带入也可能在终局带出地图信物、挑选奖池）：经 <see cref="RelicProfileStore.Begin"/> 扣库存、写在途记录。
    /// </summary>
    public void BeginCarry(RelicProfileStore store, string matchId)
    {
        ArgumentNullException.ThrowIfNull(store);
        store.Begin(matchId, MyCarry);
        CarryStore = store;
        MatchId = matchId;
    }

    /// <summary>此刻轮到本机的清算选择（<see cref="AdvanceEndgame"/> 停下时的那一项）；没有为 <c>null</c>。</summary>
    public SimulEndgamePending? EndgamePending { get; private set; }

    /// <summary>清算已完成且已处理写回（只处理一次）。</summary>
    public bool EndgameDone { get; private set; }

    /// <summary>本机档案的写回结果（清算完成后有值）。</summary>
    public SimulProfileWrite? ProfileWrite { get; private set; }

    /// <summary>清算报告（完成后有值）。</summary>
    public SimulEndgameReport? EndgameReport => _flow.Endgame?.Report;

    /// <summary>
    /// 推进清算：除本机外的选择按 AI 规则一路交完（<see cref="SimulEndgameAi.Advance"/>），停在轮到本机的那一项（记入 <see cref="EndgamePending"/> 并返回）；
    /// 清算完成时返回 <c>null</c>。<paramref name="meToo"/>：无人值守探针里本机也按 AI 规则交。进入清算时调一次，本机每次提交后再调一次。
    /// </summary>
    public SimulEndgamePending? AdvanceEndgame(bool meToo = false)
    {
        SimulEndgameSession endgame = _flow.Endgame ?? throw new InvalidOperationException("对局还没结束，没有清算阶段。");
        HashSet<PlayerId> ais = [.. _flow.Players.Where(p => meToo || p != Me)];
        EndgamePending = SimulEndgameAi.Advance(endgame, ais);
        Rebuild();
        return EndgamePending;
    }

    /// <summary>交上本机这一步的选择（<c>null</c> 只对保留有意义：沿用当前安全槽）。被拒时原因进 <see cref="Notice"/>，状态不变。</summary>
    public void SubmitEndgame(IEnumerable<int>? ids) => Guard(() =>
    {
        SimulEndgameSession endgame = _flow.Endgame ?? throw new InvalidOperationException("对局还没结束，没有清算阶段。");
        endgame.Submit(Me, ids);
        EndgamePending = null;
        EndgamePicker.Clear();
        Notice = string.Empty;
    });

    // ---------- 清算面板（simul-c C3-S2） ----------

    /// <summary>本机这一步的选件状态（初始为预选，N3）。</summary>
    public SimulEndgamePicker EndgamePicker { get; } = new();

    /// <summary>轮到本机时按这一项初始化选件（同一项只初始化一次）。</summary>
    public void PrepareEndgamePicker(SimulEndgamePending pending)
    {
        if (!EndgamePicker.IsFor(pending))
        {
            EndgamePicker.Reset(pending);
        }
    }

    /// <summary>Core 对本机当前已选的判定（能交为 <c>null</c>）；没有待做的选择为 <c>null</c>。</summary>
    public string? EndgameRefusal => EndgamePending is null || _flow.Endgame is not { } endgame ? null : endgame.Refusal(Me, EndgamePicker.Selected);

    /// <summary>本机的胜者名次（1 起）；不是胜者为 <c>null</c>。</summary>
    public int? WinnerRank => _flow.Endgame is { } endgame && endgame.Input.Winners.IndexOf(Me) is int i && i >= 0 ? i + 1 : null;

    /// <summary>清算面板（本机有待做的选择时）；否则 <c>null</c>。</summary>
    public SimulEndgameStepView? EndgameStep => EndgamePending is { } pending && EndgamePicker.IsFor(pending)
        ? SimulEndgamePanel.Step(pending, EndgamePicker, EndgameRefusal, WinnerRank, _flow.Endgame?.Pool)
        : null;

    /// <summary>清算总结（清算完成并处理写回之后）；否则 <c>null</c>。</summary>
    public SimulEndgameSummaryView? EndgameSummary => EndgameDone && EndgameReport is { } report
        ? SimulEndgamePanel.Summary(report, Me, ProfileWrite!.Value, CarryStore?.Current)
        : null;

    /// <summary>清算总结被收起（行动面板的"清算总结"开关可再打开）。</summary>
    public bool EndgameDismissed { get; private set; }

    /// <summary>点一件候选：选上 / 取消。</summary>
    public void ToggleEndgame(int relicId)
    {
        if (EndgamePending is not null)
        {
            EndgamePicker.Toggle(relicId);
            Notice = string.Empty;
        }
    }

    /// <summary>确认本机这一步（交当前已选）。被 Core 拒绝时原因进 <see cref="Notice"/>、状态不变。</summary>
    public void ConfirmEndgame()
    {
        if (EndgamePending is not null)
        {
            SubmitEndgame(EndgamePicker.Selected);
        }
    }

    /// <summary>保留这一步"沿用安全槽"（交"不调整"）。</summary>
    public void KeepSafeEndgame()
    {
        if (EndgamePending is { Step: SimulEndgameStep.Retain })
        {
            SubmitEndgame(null);
        }
    }

    /// <summary>收起 / 再打开清算总结。</summary>
    public void ToggleEndgameSummary() => EndgameDismissed = !EndgameDismissed;

    /// <summary>认输后「快进到终局」（N2）：零演出、AI 不停顿，跑完进入清算。只在本机已认输、对局未结束时有效。</summary>
    public bool FastForward { get; private set; }

    /// <summary>开始快进（N2）。</summary>
    public void StartFastForward()
    {
        if (!IsActive && !IsOver)
        {
            FastForward = true;
            Notice = SimulTexts.FastForwarding;
        }
    }

    /// <summary>
    /// 清算完成后处理一次写回（J3 第 6 步）：有档案存取时经 <see cref="SimulCarry.WriteBack"/> 写本机的入库件（同一局只结算一次）；返回写回结果。
    /// <paramref name="readOnly"/>：档案来自更新的版本（本局没有 Begin）。
    /// </summary>
    public SimulProfileWrite CompleteEndgame(bool readOnly)
    {
        SimulEndgameReport report = EndgameReport ?? throw new InvalidOperationException("清算还没完成。");
        if (EndgameDone)
        {
            return ProfileWrite!.Value;
        }

        ProfileWrite = CarryStore is null
            ? (readOnly ? SimulProfileWrite.ReadOnly : SimulProfileWrite.CarryOff)
            : SimulCarry.WriteBack(CarryStore, MatchId, report, Me) ? SimulProfileWrite.Written : SimulProfileWrite.NoInFlight;
        EndgameDone = true;
        Rebuild();
        return ProfileWrite.Value;
    }

    // ---------- 推进（GameRoot 每帧至多调一次） ----------

    /// <summary>无人值守：本机也由贪心 AI 代打一回合（只读公开视图与本人句柄）。</summary>
    public void AutoPlayMe()
    {
        if (CanEdit)
        {
            SimulGreedyAi.Play(_flow.PublicView(), Prep);
            Rebuild();
        }
    }

    /// <summary>
    /// 截图专用（<c>--simul-hold</c>）：本机由贪心 AI 暂放一批再撤回提交，停在"有暂放、可编辑"的准备状态，供定帧截图。
    /// 暂放内容与 <see cref="AutoPlayMe"/> 相同，只是不提交。
    /// </summary>
    public void AutoStageMe()
    {
        if (CanEdit)
        {
            SimulGreedyAi.Play(_flow.PublicView(), Prep);
            Prep.Withdraw();
            Notice = string.Empty;
            Rebuild();
        }
    }

    /// <summary>下一名还没提交的 AI（按结算顺位）；都提交了为 <c>null</c>。</summary>
    public PlayerId? NextAi() =>
        IsOver ? null : _flow.Order.Where(p => p != Me && !_flow.IsSubmitted(p)).Cast<PlayerId?>().FirstOrDefault();

    /// <summary>让一名 AI 做完本回合的征召、暂放并提交。</summary>
    public void PlayAi(PlayerId ai)
    {
        SimulGreedyAi.Play(_flow.PublicView(), _flow.PrepFor(ai));
        Notice = $"{Labels.Player(ai)} {Labels.SimulSubmitted(true)}";
        Rebuild();
    }

    /// <summary>教学剧本专用：让指定 AI 按固定脚本批次暂放并提交。</summary>
    public void PlayScriptedAi(PlayerId ai, ImmutableArray<Placement> placements)
    {
        SimulPrep prep = _flow.PrepFor(ai);
        prep.Clear();
        if (!placements.IsDefault)
        {
            foreach (Placement p in placements)
            {
                prep.Stage(p);
            }
        }

        SimulBatchCheck check = prep.Submit();
        if (!check.IsValid)
        {
            throw new InvalidOperationException($"教学剧本 AI {ai} 提交不合法：{check.FirstReason}");
        }

        Notice = $"{Labels.Player(ai)} {Labels.SimulSubmitted(true)}";
        Rebuild();
    }

    /// <summary>全员都已提交、可以揭晓。</summary>
    public bool ReadyToResolve => !IsOver && _flow.AllSubmitted;

    /// <summary>揭晓并结算本回合：结算前后各取一次本机投影，同时生成经典兼容节拍与两段六阶段演出计划。</summary>
    public (SimulRoundReport Report, ImmutableArray<SettlementBeat> Beats, SimulSettlementPlan Plan) Resolve()
    {
        Siege.Core.Match.MatchPublicView before = _flow.PublishFor(Me).View;
        SimulRoundReport report = _flow.ResolveRound();
        Siege.Core.Match.MatchPublicView after = _flow.PublishFor(Me).View;
        RecruitOpen = false;
        RecruitReveal.Reset();
        RelicSelection.Clear();
        Notice = SimulTexts.RoundResolved(report.Round, report.Conflicts.Length, report.Landed.Length, report.Captures.Sum(s => s.Removed.Length));
        Rebuild();
        return (report, SimulBeats.Generate(before, after, report), SimulSettlementPlan.Build(before, report, after));
    }

    /// <summary>重建本机观察者世界（投影与世界一次取齐）。</summary>
    public void Rebuild()
    {
        Payload = _flow.PublishFor(Me);
        World = Build(Payload);
    }

    private static ViewerWorld Build(SimulViewerPayload p) => ViewerWorld.Build(p.Viewer, p.View, p.Supplement, p.OwnHand, p.OwnPreview);

    private void Guard(Action action)
    {
        try
        {
            action();
        }
        catch (SiegeRuleException ex)
        {
            Notice = ex.Message;
        }

        Rebuild();
    }
}
