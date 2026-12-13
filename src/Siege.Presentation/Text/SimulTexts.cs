using System.Collections.Immutable;
using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Core.Scoring;
using Siege.Core.Simul;
using Siege.Presentation.Hud;

namespace Siege.Presentation.Text;

/// <summary>
/// 新玩法（simul-a，同时决策）图形版的界面文案：按钮、按键提示、座位状态、提示语。只做"值 → 文字"的映射，不做规则判断；
/// 文案用"单位 / 整体 / 岛 / 部署"，不写"棋盘 / 棋子"。冲突、终局原因等与规则记录相关的文案在 <see cref="Labels"/>。
/// </summary>
public static class SimulTexts
{
    /// <summary>提交按钮。</summary>
    public const string Submit = "提交 [Enter]";

    /// <summary>本回合不部署（提交 0 个单位）。</summary>
    public const string Skip = "本回合不部署 [P]";

    /// <summary>撤回提交。</summary>
    public const string Withdraw = "撤回提交 [Backspace]";

    /// <summary>清空暂放。</summary>
    public const string Clear = "清空暂放 [C]";

    /// <summary>认输。</summary>
    public const string Resign = "认输";

    /// <summary>打开征召面板。</summary>
    public const string OpenRecruit = "征召";

    /// <summary>收起征召面板。</summary>
    public const string CloseRecruit = "完成征召";

    /// <summary>征召面板标题。</summary>
    public const string RecruitTitle = "征召（候选在回合开始时已定）";

    /// <summary>回合开始征召横幅标题（2026-11-21-clash-recruit-reveal-design.md）。</summary>
    public static string RecruitBannerTitle(int round) => $"第 {round:00} 回合 · 征召开始";

    /// <summary>回合开始征召横幅副标题。</summary>
    public const string RecruitBannerSubtitle = "盲盒已就位，翻牌择优入编";

    /// <summary>盲盒卡背提示。</summary>
    public const string RecruitCardBackHint = "点击翻开";

    /// <summary>一键翻开按钮。</summary>
    public const string RecruitRevealAll = "一键翻开";

    /// <summary>一键翻开进行中。</summary>
    public const string RecruitRevealAllRunning = "翻牌中…";

    // ---------- 两段六阶段回合结算演出（2026-11-21-clash-turn-settlement-presentation-design.md） ----------

    /// <summary>居中极简结算面板标题。</summary>
    public static string RoundSummaryTitle(int round) => $"第 {round:00} 回合 · 结算";

    /// <summary>结算演出期间顶部回合横幅标题。</summary>
    public static string ShowTurnTitle(int round) => $"{Labels.SimulRoundTitle(round)} · 结算演出";

    /// <summary>结算演出期间获得信物地图飘字。</summary>
    public static string ShowRelicGained(PlayerId player) => $"{Labels.Player(player)} 获得信物";

    /// <summary>结算演出期间失去信物地图飘字。</summary>
    public static string ShowRelicLost(PlayerId player) => $"{Labels.Player(player)} 失去信物";

    /// <summary>结算演出一键跳过按钮。</summary>
    public const string ShowSkip = "跳过";

    /// <summary>结算演出期间顶部操作提示。</summary>
    public const string ShowControlsHint = "左键拖动 / WASD / 滚轮 / [M] 全局预览 · [F] 镜头跟随 · 按住空格 4 倍速";

    /// <summary>结算演出期间左上角回合横幅副标题。</summary>
    public const string ShowTurnSubtitle = "正在播放回合结算演出 · 左键拖动 / WASD / 滚轮 / [M] 全局预览 · 按住空格 4 倍速 · 右下角可跳过";

    /// <summary>极简结算面板底部操作提示。</summary>
    public const string ShowSummaryHint = "点击面板或按空格继续";

    /// <summary>围杀或孤立自绝地图飘字。</summary>
    public static string ShowCaptureCallout(bool selfCapture) => selfCapture ? "自绝" : "围杀";

    /// <summary>围杀导致连线/圣域/光环节点崩解时的地图飘字。</summary>
    public const string FieldCollapseCallout = "场域崩解";

    // ---------- 新玩法 8 专属单位、多子场域、自动改地与悬停蓝图（禁止出现"棋盘/棋子/大回合"） ----------

    /// <summary>新玩法单位名称（经载体解码；非新玩法载体回退默认名）。</summary>
    public static string UnitName(SimulUnitType unit) => SimulUnitCatalog.DisplayName(unit);

    /// <summary>新玩法单位名称。</summary>
    public static string UnitName(PieceType carrier) =>
        SimulUnitCodec.TryFromCarrier(carrier, out SimulUnitType unit) ? UnitName(unit) : Labels.Piece(carrier);

    /// <summary>新玩法单位定位类别标签（单位 / 建筑）。</summary>
    public static string UnitKindTag(SimulUnitType unit) =>
        SimulUnitCatalog.CategoryOf(unit) == SimulUnitCategory.Building ? "建筑" : "单位";

    /// <summary>新玩法单位图鉴简短标签。</summary>
    public static string UnitRoleTag(SimulUnitType unit) => unit switch
    {
        SimulUnitType.Shieldbearer => "盾墙前排",
        SimulUnitType.Builder => "协同改地",
        SimulUnitType.Watchtower => "远距火廊",
        SimulUnitType.Geomancer => "生机林域",
        SimulUnitType.Bastion => "石城核心",
        SimulUnitType.Obelisk => "气脉圣域",
        SimulUnitType.MagmaForge => "封援熔毁",
        SimulUnitType.Astrolabe => "万能星穹",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "未知新玩法单位。"),
    };

    /// <summary>新玩法单位基础战力与基础军势标签。</summary>
    public static string UnitStatsTag(SimulUnitType unit) =>
        $"战力 {SimulUnitCatalog.BaseConflictPower(unit)} · 军势 {SimulUnitCatalog.BaseScorePower(unit)}";

    /// <summary>新玩法 8 种专属单位的卡牌与图鉴效果文案（只陈述规则，禁止出现旧词）。</summary>
    public static string UnitEffect(SimulUnitType unit) => unit switch
    {
        SimulUnitType.Shieldbearer => "冲突战力 2 / 军势 1；同列行 2–3 格成「盾墙」单向切断敌气；邻筑工立石栅；邻要塞成「铁壁阵线」。",
        SimulUnitType.Builder => "冲突战力 1 / 军势 1；双筑工 2–4 格自动架桥或开土路；三筑工成角抬高地；邻盾卫立栅；邻熔炉拆桥隆崖。",
        SimulUnitType.Watchtower => "冲突战力 2 / 军势 1；直线远距覆盖 2 格且冲突四邻 +1 支援；双哨塔 2–4 格成「交叉火廊」；邻要塞成「烽火要塞」。",
        SimulUnitType.Geomancer => "冲突战力 1 / 军势 1；无视沼泽岩石阻挡照常覆盖；2 枚近距/同整体展开「生机林域」；邻方尖碑化气脉为「灵脉林阵」。",
        SimulUnitType.Bastion => "冲突战力 4 / 军势 4；双要塞 2–4 格成「石城防线」独占空格并免疫高地/远距压制；邻哨塔或盾卫触发重防组合。",
        SimulUnitType.Obelisk => "冲突战力 1 / 军势 1；双碑 2–5 格连「双碑气脉」跨地形合整体共享气；三碑围出「三角圣域」独占空格且整体 ×1.5。",
        SimulUnitType.MagmaForge => "冲突战力 3 / 军势 2；阻断气边相邻敌方冲突支援；双熔炉 2–4 格焦化林沼、蒸发深水并碎栅；邻筑工触发「破壁工坊」。",
        SimulUnitType.Astrolabe => "冲突战力 2 / 军势 2；万能节点可顶替 1 枚非史诗单位成线/三角/组合；附近集齐 3 类友军展开 5×5「星穹领域」。",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "未知新玩法单位。"),
    };

    /// <summary>新玩法载体单位效果文案。</summary>
    public static string UnitEffect(PieceType carrier) =>
        SimulUnitCodec.TryFromCarrier(carrier, out SimulUnitType unit) ? UnitEffect(unit) : Labels.PieceEffect(carrier);

    /// <summary>几何连线效果中文名。</summary>
    public static string LineName(SimulLineKind kind) => kind switch
    {
        SimulLineKind.ShieldWall => "盾墙",
        SimulLineKind.CrossfireCorridor => "交叉火廊",
        SimulLineKind.BastionLine => "石城防线",
        SimulLineKind.ObeliskLeyline => "双碑气脉",
        SimulLineKind.SpiritForest => "灵脉林阵",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "未知连线类型。"),
    };

    /// <summary>跨兵种组合技效果中文名。</summary>
    public static string ComboName(SimulComboKind kind) => kind switch
    {
        SimulComboKind.BeaconBastion => "烽火要塞",
        SimulComboKind.Ironwall => "铁壁阵线",
        SimulComboKind.ForestAmbush => "穿林伏击",
        SimulComboKind.SpiritForest => "灵脉林阵",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "未知组合类型。"),
    };

    /// <summary>实时光环效果中文名。</summary>
    public static string AuraName(SimulAuraKind kind) => kind switch
    {
        SimulAuraKind.VerdantGrove => "生机林域",
        SimulAuraKind.AstrolabeDomain => "星穹领域",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "未知光环类型。"),
    };

    /// <summary>自动永久协同改地配方中文名。</summary>
    public static string TerraformRecipeName(SimulTerraformRecipe recipe) => recipe switch
    {
        SimulTerraformRecipe.DualBuilderBridge => "双筑工架桥",
        SimulTerraformRecipe.DualBuilderRoad => "双筑工开土路",
        SimulTerraformRecipe.TripleBuilderRaise => "三筑工抬高地",
        SimulTerraformRecipe.StoneworkFence => "磐石工程立栅",
        SimulTerraformRecipe.BreachDemolishBridge => "破壁工坊拆桥",
        SimulTerraformRecipe.BreachRaiseCliff => "破壁工坊隆崖",
        SimulTerraformRecipe.DualMagmaForge => "双熔炉焦土碎栅",
        _ => throw new ArgumentOutOfRangeException(nameof(recipe), recipe, "未知协同改地配方。"),
    };

    /// <summary>一条自动协同改地的简洁摘要（供蓝图预览与结算浮标）。</summary>
    public static string TerraformSummary(SimulTerraformOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        string target = outcome.Op.Kind switch
        {
            SimulTerraformKind.AddFence or SimulTerraformKind.RemoveFence => Labels.Edge(outcome.Op.Edge),
            _ => outcome.Op.Cell.ToNotation(),
        };
        return $"{TerraformRecipeName(outcome.Recipe)} · {target}";
    }

    /// <summary>把内核算出的蓝图差异格式化为右侧预演面板的条目列表（纯文案拼接，不做规则判断）。</summary>
    public static ImmutableArray<string> BlueprintSummaryLines(SimulBlueprintDiff diff)
    {
        ArgumentNullException.ThrowIfNull(diff);
        if (diff.IsEmpty)
        {
            return [];
        }

        var lines = ImmutableArray.CreateBuilder<string>();
        foreach (SimulLineEffect line in diff.NewLines)
        {
            lines.Add($"连线 · {LineName(line.Kind)} {line.Start.ToNotation()}–{line.End.ToNotation()}");
        }

        foreach (SimulSanctuaryEffect s in diff.NewSanctuaries)
        {
            lines.Add($"圣域 · {s.A.ToNotation()}–{s.B.ToNotation()}–{s.C.ToNotation()}（{s.Cells.Length} 格）");
        }

        foreach (SimulComboEffect c in diff.NewCombos)
        {
            lines.Add($"组合 · {ComboName(c.Kind)} {c.Primary.ToNotation()}+{c.Secondary.ToNotation()}");
        }

        foreach (SimulAuraEffect a in diff.NewAuras)
        {
            lines.Add($"光环 · {AuraName(a.Kind)}（{a.Cells.Length} 格）");
        }

        foreach (SimulTerraformOutcome tf in diff.ExpectedTerraforms)
        {
            lines.Add($"改地 · {TerraformSummary(tf)}");
        }

        return lines.ToImmutable();
    }

    /// <summary>当前结算阶段名称。</summary>
    public static string ShowPhaseLabel(Presentation.Show.SimulPhaseKind phase) => phase switch
    {
        Presentation.Show.SimulPhaseKind.Order => "行动顺位",
        Presentation.Show.SimulPhaseKind.Placement => "揭晓部署",
        Presentation.Show.SimulPhaseKind.Conflict => "同格冲突",
        Presentation.Show.SimulPhaseKind.Resonance => "场域共鸣与改地",
        Presentation.Show.SimulPhaseKind.Capture => "围杀结算",
        Presentation.Show.SimulPhaseKind.TerritoryRelic => "领地与信物",
        Presentation.Show.SimulPhaseKind.Summary => "回合总结",
        Presentation.Show.SimulPhaseKind.RankingSync => "排行更新",
        _ => string.Empty,
    };

    /// <summary>结算演出顶部主标题：回合号与当前阶段。</summary>
    public static string ShowRoundHeader(int round, Presentation.Show.SimulPhaseKind phase)
    {
        string phaseLabel = ShowPhaseLabel(phase);
        return phaseLabel.Length > 0 ? $"第 {round} 回合结算 · {phaseLabel}" : $"第 {round} 回合结算";
    }

    /// <summary>结算演出顶部实时事件说明（纯文案拼接，不做规则判断）。</summary>
    public static string ShowPhaseDetail(Presentation.Show.SimulPresentationState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        switch (state.Phase)
        {
            case Presentation.Show.SimulPhaseKind.Order:
                return state.ActiveOrderStep is { } os
                    ? $"{Labels.Player(os.Player)} 顺位调整：第 {os.FromRank} 位 → 第 {os.ToRank} 位"
                    : "正在核对行动顺位";

            case Presentation.Show.SimulPhaseKind.Placement:
            {
                if (state.ActiveWave is not { Items.IsEmpty: false } wave)
                {
                    return "准备下一席位部署…";
                }

                string summary = string.Join("、", wave.Items.Take(3).Select(i => $"{UnitName(i.Type)}({i.Coord.ToNotation()})"));
                if (wave.Items.Length > 3)
                {
                    summary += " 等";
                }

                return $"{Labels.Player(wave.Player)} 部署 {wave.Items.Length} 个单位：{summary}";
            }

            case Presentation.Show.SimulPhaseKind.Conflict:
            {
                if (state.ActiveConflict is not { } conf)
                {
                    return string.Empty;
                }

                string stageText = conf.SubStage switch
                {
                    Presentation.Show.SimulConflictSubStage.ZoomIn => "镜头聚焦",
                    Presentation.Show.SimulConflictSubStage.Base or Presentation.Show.SimulConflictSubStage.Steps => "战力比拼",
                    Presentation.Show.SimulConflictSubStage.Dice => "平局掷骰",
                    Presentation.Show.SimulConflictSubStage.Clash => "正面对决",
                    Presentation.Show.SimulConflictSubStage.Claim => $"{Labels.Player(conf.Winner)} 占领该格",
                    Presentation.Show.SimulConflictSubStage.ZoomOut => "冲突结束",
                    _ => string.Empty,
                };
                string entrantsPart = !conf.Entrants.IsEmpty
                    ? " · " + string.Join(" vs ", conf.Entrants.Select(e => $"{Labels.Player(e.Player)} {e.DisplayedPower}"))
                    : string.Empty;
                return $"{conf.Coord.ToNotation()} 冲突 · {stageText}{entrantsPart}";
            }

            case Presentation.Show.SimulPhaseKind.Resonance:
            {
                if (state.ActiveResonance is not { } res)
                {
                    return string.Empty;
                }

                var names = new List<string>();
                foreach (SimulTerraformOutcome tf in res.AppliedTerraforms)
                {
                    names.Add(TerraformRecipeName(tf.Recipe));
                }

                foreach (SimulLineEffect line in res.NewLines)
                {
                    names.Add(LineName(line.Kind));
                }

                foreach (SimulSanctuaryEffect _ in res.NewSanctuaries)
                {
                    names.Add("三角圣域");
                }

                foreach (SimulComboEffect combo in res.NewCombos)
                {
                    names.Add(ComboName(combo.Kind));
                }

                foreach (SimulAuraEffect aura in res.NewAuras)
                {
                    names.Add(AuraName(aura.Kind));
                }

                if (names.Count == 0)
                {
                    return string.Empty;
                }

                string joined = string.Join("、", names.Take(4));
                return names.Count > 4 ? joined + " 等" : joined;
            }

            case Presentation.Show.SimulPhaseKind.Capture:
            {
                if (state.ActiveCapture is not { } cap)
                {
                    return string.Empty;
                }

                return cap.SelfCapture
                    ? $"孤立自绝：移除 {cap.Cells.Length} 个单位"
                    : cap.By is { } by
                        ? $"{Labels.Player(by)} 围杀：移除 {cap.Cells.Length} 个单位"
                        : $"围杀结算：移除 {cap.Cells.Length} 个单位";
            }

            case Presentation.Show.SimulPhaseKind.TerritoryRelic:
            {
                if (state.ActiveTerritoryRelic is not { } tr)
                {
                    return string.Empty;
                }

                var parts = new List<string>(3);
                if (tr.LockedAdded.Length > 0)
                {
                    parts.Add($"活形锁定 {tr.LockedAdded.Length} 格");
                }

                if (tr.Picked.Length > 0)
                {
                    parts.Add($"获得信物 {tr.Picked.Length} 件");
                }

                if (tr.Dropped.Length > 0)
                {
                    parts.Add($"失去信物 {tr.Dropped.Length} 件");
                }

                return string.Join(" · ", parts);
            }

            case Presentation.Show.SimulPhaseKind.Summary:
                return "正在汇总本回合领地、势力与排名变化";

            case Presentation.Show.SimulPhaseKind.RankingSync:
                return "正在同步更新右侧势力排名";

            default:
                return string.Empty;
        }
    }

    /// <summary>极简结算面板名次变化标签。</summary>
    public static string ShowRankDelta(int? oldRank, int? newRank)
    {
        if (oldRank is not int oldR || newRank is not int newR)
        {
            return newRank is int r ? $"#{r}" : "已认输";
        }

        int diff = oldR - newR;
        return diff > 0 ? $"#{newR} ▲{diff}"
            : diff < 0 ? $"#{newR} ▼{-diff}"
            : $"#{newR}";
    }

    /// <summary>准备阶段的按键提示。</summary>
    public const string KeysHint = "点格暂放 · 悬停预览多子蓝图 · 右键撤回一枚 · Enter 提交 · P 本回合不部署 · C 清空暂放 · Backspace 撤回提交";

    /// <summary>本人已提交、等待其他玩家时的提示。</summary>
    public const string WaitingOthers = "已提交，等待其他玩家";

    /// <summary>本人已认输时的提示。</summary>
    public const string Resigned = "你已认输：单位留在场上，不再部署";

    /// <summary>终局面板标题。</summary>
    public const string ResultTitle = "对局结束";

    /// <summary>选座阶段的提示（D6：复用 3D 座位点选）。</summary>
    public const string PickSeat = "点一个带编号的出生座位开始新玩法（选中即锁定）";

    /// <summary>选座阶段中央说明的标题。</summary>
    public const string PickSeatTitle = "新玩法：选出生座位";

    /// <summary>选座阶段中央说明的补充（其余玩家怎么选、锁定后怎样）。</summary>
    public const string PickSeatDetail = "其余玩家盲选空座位，互不相撞；锁定后整座浮空岛展开，第 1 回合开始，全员同时准备。";

    /// <summary>地图一屏看不全时的镜头操作提示。</summary>
    public const string CameraHint = "地图一屏看不全：按住左键拖动，或贴边 / 方向键 / WASD 推屏；滚轮缩放，空格回家。";

    /// <summary>新玩法手牌信息面板的标题与底部说明（v0.1 §6.2：手牌类型与数量全公开，仅隐藏本回合暂放计划）。</summary>
    public const string HandInfoTitle = "全玩家手牌信息面板（再点一次「手牌」或按 H / Esc 关闭）";

    /// <summary>新玩法手牌信息面板底部说明。</summary>
    public const string HandInfoNote = "新玩法全员手牌类型与数量对所有玩家公开；本回合选择哪些地块与如何投入的计划在全员提交后统一揭晓。";

    /// <summary>座位行手牌总数摘要：<c>手牌 5</c>。</summary>
    public static string HandCountSummary(int total) => $"手牌 {total}";

    /// <summary>手牌为空时的一行。</summary>
    public const string HandEmpty = "手牌为空：打开征召补充单位";

    /// <summary>点格暂放时手牌已全部暂放（每类都没剩）。</summary>
    public const string HandAllStaged = "手牌已全部暂放：点已暂放的格可撤回，或打开征召补充单位";

    /// <summary>动作区原因列表超出显示条数时，其余合并成的一行。</summary>
    public static string MoreIssues(int more) => $"……还有 {more} 条原因";

    /// <summary>座位提交状态区的标题。</summary>
    public const string SeatsTitle = "本回合提交状态";

    /// <summary>手牌面板头部一行：类型槽占用与本回合征召所得（0 部署也保留，G2）。</summary>
    public static string HandHeader(int occupied, int? slots, int gained) =>
        $"类型槽 {occupied} / {(slots is int s ? s.ToString(System.Globalization.CultureInfo.InvariantCulture) : "—")}　本回合征召 {gained} 个";

    /// <summary>一名玩家的提交状态（座位区第二列）。</summary>
    public static string SeatState(PlayerStatus status, bool submitted) =>
        status == PlayerStatus.Active ? Labels.SimulSubmitted(submitted) : "已认输";

    /// <summary>终局面板的胜利名额行（Q07：2 / 3 / 4 人局取 1 / 1 / 2 名）。</summary>
    public static string WinnerSlots(int slots, IEnumerable<PlayerId> winners) =>
        $"胜利名额 {slots} 名：{string.Join("、", winners.Select(Labels.Player))}";

    /// <summary>终局面板的一行名次（含终局势力）。</summary>
    public static string PlacingRow(int place, PlayerId player, bool winner, System.Numerics.BigInteger power) =>
        $"{PlacingRow(place, player, winner)}　势力 {power}";

    /// <summary>手牌里某类的一行：名称与数量。</summary>
    public static string HandRow(string name, int count) => $"{name} ×{count}";

    /// <summary>一名玩家本回合的状态行（对手只显示提交状态，Q09）。</summary>
    public static string SeatLine(PlayerId player, PlayerStatus status, bool submitted) =>
        status == PlayerStatus.Active ? $"{Labels.Player(player)}：{Labels.SimulSubmitted(submitted)}" : $"{Labels.Player(player)}：已认输";

    /// <summary>某回合结算后的提示：冲突数、落下与移除的单位数。</summary>
    public static string RoundResolved(int round, int conflicts, int landed, int removed) =>
        $"第 {round} 回合揭晓：冲突 {conflicts} 处，落下 {landed} 个单位，移除 {removed} 个单位";

    /// <summary>终局面板的一行名次。</summary>
    public static string PlacingRow(int place, PlayerId player, bool winner) => $"第 {place} 名　{Labels.Player(player)}{(winner ? "（胜者）" : string.Empty)}";

    /// <summary>终局面板的原因行。</summary>
    public static string ResultReason(Core.Simul.SimulEndReason reason, int round) => $"第 {round} 回合终局：{Labels.SimulEndReason(reason)}";
    // ---------- 信物（simul-b B3）----------

    /// <summary>行动面板里开关信物插槽面板的按钮（E5 / E14）。</summary>
    public const string RelicPanelToggle = "信物 [R]";

    /// <summary>本人信物面板的标题。</summary>
    public const string RelicPanelTitle = "我的信物";

    /// <summary>已锁定时的标签（本人已提交或已揭晓；Q01）。</summary>
    public const string RelicLocked = "已锁定：提交后不能换装，撤回提交可改";

    /// <summary>操作提示（E6；支持点选与拖拽调整顺序）。</summary>
    public const string RelicHint = "支持拖拽或点选：把列表里的信物装入插槽（满槽替换，原件回列表）；两个插槽之间可拖动或点选交换；↑ ↓ 调整顺位与触发顺序";

    /// <summary>持有列表的小标题。</summary>
    public const string RelicListTitle = "持有列表（不生效）";

    /// <summary>持有列表为空。</summary>
    public const string RelicListEmpty = "列表为空";

    /// <summary>一件都没有时的说明。</summary>
    public const string RelicNone = "还没有信物：单位占住地图上的信物所在格即取得；失去那一格就失去信物。";

    /// <summary>插槽为空。</summary>
    public const string SlotEmpty = "（空）";

    /// <summary>装入按钮（装进第一个空槽）。</summary>
    public const string RelicEquip = "装入";

    /// <summary>卸下按钮。</summary>
    public const string RelicUnequip = "卸下";

    /// <summary>上移按钮。</summary>
    public const string SlotUp = "↑";

    /// <summary>下移按钮。</summary>
    public const string SlotDown = "↓";

    /// <summary>别人的信物面板标题（只读，v0.1 §6.2 公开）。</summary>
    public static string RelicPanelTitleOf(PlayerId player) => $"{Labels.Player(player)} 的信物（只读）";

    /// <summary>插槽名：安全槽 1、2，槽 3–5，临时槽 1 起（E6 / E15：安全槽用文字标签）。</summary>
    public static string SlotName(SimulSlotView slot)
    {
        ArgumentNullException.ThrowIfNull(slot);
        return slot.IsSafe ? $"安全槽 {slot.Index + 1}"
            : slot.IsTemporary ? $"临时槽 {slot.Index - SimulRelicRules.FixedSlots + 1}"
            : $"槽 {slot.Index + 1}";
    }

    /// <summary>一件信物的名字：<c>#3 战鼓</c>。</summary>
    public static string RelicName(int id, RelicKind kind) => $"#{id} {Labels.Relic(kind)}";

    /// <summary>一件持有信物的状态标签（E6 / E7）。</summary>
    public static string RelicStatus(SimulHeldRelic relic)
    {
        ArgumentNullException.ThrowIfNull(relic);
        return relic.Slot is null ? "未装槽"
            : relic.NotAppliedThisRound ? "本回合不起作用"
            : relic.Effective ? "生效"
            : relic.EffectiveNextRound ? "下回合生效"
            : "未生效";
    }

    /// <summary>座位行里的信物摘要（E8）：<c>信物 3（装 2）</c>；一件都没有为 <c>信物 0</c>。</summary>
    public static string LoadoutSummary(SimulLoadoutView loadout)
    {
        ArgumentNullException.ThrowIfNull(loadout);
        int equipped = loadout.Held.Count(h => h.Slot is not null);
        return loadout.HeldCount == 0 ? "信物 0" : $"信物 {loadout.HeldCount}（装 {equipped}）";
    }

    /// <summary>一条信物归属变化（E11 节拍文字）：<c>金方(P0) 取得 #3 战鼓</c> / <c>失去</c> / <c>退回列表</c>。</summary>
    public static string RelicChange(SimulRelicChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        string verb = change.Change switch
        {
            SimulRelicChangeKind.Acquired => "取得",
            SimulRelicChangeKind.Lost => "失去",
            _ => "退回列表",
        };
        return $"{Labels.Player(change.Player)} {verb} {RelicName(change.RelicId, change.Kind)}";
    }

    /// <summary>地图上的预告标签（E3）：<c>战鼓·第4回合</c>（新玩法按"回合"计）。</summary>
    public static string RelicForecastTag(RelicKind kind, int landingRound) => $"{Labels.Relic(kind)}·第{landingRound}回合";

    /// <summary>信物层面板的一行（E4）：有主 <c>#3 战鼓，在 金方(P0) 的单位上</c>；中立 <c>#3 战鼓，中立</c>。</summary>
    public static string RelicLayerRow(SimulMapRelic relic)
    {
        ArgumentNullException.ThrowIfNull(relic);
        return relic.Holder is { } holder
            ? $"{RelicName(relic.Id, relic.Kind)}，在 {Labels.Player(holder)} 的单位上"
            : $"{RelicName(relic.Id, relic.Kind)}，中立";
    }

    /// <summary>信物层面板的预告行（E4）：<c>预告：第 4 回合开始时刷新 战鼓</c>。</summary>
    public static string RelicForecastRow(RelicKind kind, int landingRound) => $"预告：第 {landingRound} 回合开始时刷新 {Labels.Relic(kind)}";

    /// <summary>顺位形成过程的一行摘要（E9）：<c>军旗调序：基础 金方(P0) › 银方(P1) → 最终 银方(P1) › 金方(P0)</c>；没有调整为 <c>null</c>。</summary>
    public static string? FormationLine(SimulOrderFormation? formation)
    {
        if (formation is null || formation.Steps.IsEmpty)
        {
            return null;
        }

        return $"军旗调序：基础 {Order(formation.Base)} → 最终 {Order(formation.Final)}";
    }

    /// <summary>顺位形成过程的逐步文字（E9）：<c>银方(P1) 军旗 #3（槽 1）前移 → 银方(P1) › 金方(P0)</c> / <c>已在第 1 位</c>。</summary>
    public static string FormationStep(SimulOrderStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        return $"{Labels.Player(step.Player)} {RelicName(step.RelicId, RelicKind.Banner)}（槽 {step.Slot + 1}）"
            + (step.Moved ? $"前移 → {Order(step.After)}" : "已在第 1 位，顺位不变");
    }

    private static string Order(IEnumerable<PlayerId> order) => string.Join(" › ", order.Select(Labels.Player));

    // ---------- 局外带入、清算总结与关窗提示（simul-c C3） ----------

    /// <summary>新玩法带入面板的规则说明（v0.1 §11.1 / §12：支持按 5 槽位顺序排好开局生效，终局生效装槽军旗加奖池额度）。</summary>
    public const string SupplyRules =
        "每局至多带入 5 件，其中至多 2 件勾为保险，可按 5 个槽位顺序排好开局生效（槽位顺序决定冲突加/乘触发先后）。"
        + "开局时保险件放进安全槽 1、2，其余依次放进槽 3–5，第 1 回合起生效，不会因失地被移除。"
        + "终局时，胜者从持有的信物里带出至多 5 件，并按名次挑选公共奖池（基础第一名 3 件、第二名 2 件，终局生效装槽的军旗另加额度）；"
        + "败者保留至多 2 件，其余进入公共奖池；认输者按认输时的安全槽保留；中途退出只归还带入时勾了保险的件。"
        + "新玩法不发补给点，普通信物可用经典模式攒下的补给点兑换。";

    /// <summary>
    /// 新玩法一种信物的效果（唯一文案源，带入面板等处共用）：效果是插槽式的，数值取 <see cref="SimulRelicRules"/> 的未校准初值。
    /// 经典模式的说明在 <see cref="CarryTexts.Effect"/>，两者口径不同。
    /// </summary>
    public static string RelicEffect(RelicKind kind) => kind switch
    {
        RelicKind.WarDrum => $"装在插槽里生效：冲突时本人每个投入的单位战力 +{SimulRelicRules.UncalibratedWarDrumPower}（按槽位顺序触发）",
        RelicKind.Command => $"装在插槽里生效：每回合部署上限 +{SimulRelicRules.UncalibratedCommandDeploy}",
        RelicKind.Watchtower => $"装在插槽里生效：征召展示 +{SimulRelicRules.UncalibratedWatchtowerReveal}、可选 +{SimulRelicRules.UncalibratedWatchtowerPick}（回合开始时读）",
        RelicKind.Chameleon => $"装在插槽里生效：临时槽 +{SimulRelicRules.UncalibratedChameleonSlots}",
        RelicKind.Banner => $"装在插槽里生效：本人结算顺位前移 1 位（回合开始时读），冲突战力 ×{SimulRelicRules.UncalibratedBannerConflictMul}（按槽位顺序），终局奖池额度 +{SimulRelicRules.UncalibratedBannerPickQuota}，稀有",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "未知信物种类。"),
    };

    /// <summary>清算总结的标题。</summary>
    public const string EndgameDoneTitle = "信物清算完成";

    /// <summary>持有信物的名字，带入件加标记：<c>#3 战鼓（带入·保）</c> / <c>#4 望台（带入）</c> / <c>#9 号令</c>。</summary>
    public static string HeldRelicName(SimulHeldRelic relic)
    {
        ArgumentNullException.ThrowIfNull(relic);
        return RelicName(relic.Id, relic.Kind) + CarriedTag(relic.Carried, relic.Insured);
    }

    /// <summary>清算里一件信物的名字（同 <see cref="HeldRelicName"/> 的写法）。</summary>
    public static string EndgameRelicName(SimulEndgameRelic relic)
    {
        ArgumentNullException.ThrowIfNull(relic);
        return RelicName(relic.Id, relic.Kind) + CarriedTag(relic.Carried, relic.Insured);
    }

    /// <summary>
    /// 清算总结里一名玩家的一行（本机写"你"）：胜者 <c>你：胜者第 2 名 · 带出 … · 挑选 … · 没带出而消失 —</c>；
    /// 败者 <c>赤方(P2)：败者 · 保留 … · 入池 …</c>；认输者 <c>…：认输 · 按认输时的安全槽保留 … · 入池 …</c>。
    /// </summary>
    public static string EndgameRow(SimulEndgamePlayer player, PlayerId me)
    {
        ArgumentNullException.ThrowIfNull(player);
        string name = player.Player == me ? "你" : Labels.Player(player.Player);
        return player.Role switch
        {
            SimulEndgameRole.Winner =>
                $"{name}：胜者第 {player.WinnerRank} 名 · 带出 {Relics(player.CarriedOut)} · 挑选 {Relics(player.Picked)} · 没带出而消失 {Relics(player.Dropped)}",
            SimulEndgameRole.Loser => $"{name}：败者 · 保留 {Relics(player.Retained)} · 入池 {Relics(player.Pooled)}",
            _ => $"{name}：认输 · 按认输时的安全槽保留 {Relics(player.Retained)} · 入池 {Relics(player.Pooled)}",
        };
    }

    /// <summary>公共奖池一行：<c>公共奖池 6 件：…；被挑走 5 件，剩下消失：#12 号令</c>。</summary>
    public static string EndgamePoolLine(SimulEndgameReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        int picked = report.Players.Sum(p => p.Picked.Length);
        return report.Pool.IsEmpty
            ? "公共奖池 0 件"
            : $"公共奖池 {report.Pool.Length} 件：{Relics(report.Pool)}；被挑走 {picked} 件，剩下消失：{Relics(report.Vanished)}";
    }

    /// <summary>
    /// 清算总结里"档案"一行：已写入时写入库的件数与种类、结算后的库存（<paramref name="after"/>）；其余三种写明为什么没写。
    /// </summary>
    public static string EndgameProfileLine(SimulProfileWrite write, IEnumerable<SimulEndgameRelic> gains, RelicProfile? after)
    {
        ArgumentNullException.ThrowIfNull(gains);
        switch (write)
        {
            case SimulProfileWrite.Written:
                ArgumentNullException.ThrowIfNull(after);
                SimulEndgameRelic[] items = [.. gains];
                string what = items.Length == 0
                    ? "没有入库的信物"
                    : $"库存 +{items.Length}（{string.Join("、", items.GroupBy(r => r.Kind).OrderBy(g => g.Key).Select(g => g.Count() > 1 ? $"{Labels.Relic(g.Key)} ×{g.Count()}" : Labels.Relic(g.Key)))}）";
                return $"写入档案：{what} → 结算后：{CarryTexts.Stock(after)}";
            case SimulProfileWrite.CarryOff:
                return "本局未开启带入带出，不写档案";
            case SimulProfileWrite.ReadOnly:
                return "档案来自更新的版本，本局不写回";
            case SimulProfileWrite.NoInFlight:
                return "档案没有本局的在途记录（可能已按中途退出结算），未写入";
            default:
                throw new ArgumentOutOfRangeException(nameof(write), write, "未知的写回结果。");
        }
    }

    /// <summary>
    /// 关窗提示（中途退出按 M6：只归还带入时勾了保险的件）。<paramref name="insured"/> 是本机带入时勾了保险的件。
    /// </summary>
    public static string QuitWarning(SimulQuitStage stage, IReadOnlyCollection<RelicKind> insured)
    {
        ArgumentNullException.ThrowIfNull(insured);
        string prefix = stage switch
        {
            SimulQuitStage.InMatch => "现在退出按中途退出处理：",
            SimulQuitStage.Resigned => "你已认输，要等对局结束才按认输时的安全槽结算；现在退出按中途退出处理，",
            _ => "信物清算还没完成；现在退出按中途退出处理，",
        };
        string tail = insured.Count == 0
            ? "带入件和局内取得的信物都不计（本局没有勾保险的带入件）。确认退出？"
            : $"只归还带入时勾了保险的 {insured.Count} 件（{string.Join("、", insured.Select(Labels.Relic))}），其余带入件和局内取得的信物都不计。确认退出？";
        return prefix + tail;
    }

    // ---------- 清算面板、认输确认与快进（simul-c C3-S2） ----------

    /// <summary>保留这一步"不调整"的按钮。</summary>
    public const string EndgameKeepSafe = "沿用安全槽";

    /// <summary>收起清算总结。</summary>
    public const string EndgameDismiss = "收起";

    /// <summary>行动面板里重新打开清算总结的开关。</summary>
    public const string EndgameSummaryToggle = "清算总结";

    /// <summary>认输二次确认（N5）。</summary>
    public const string ResignConfirm = "确认认输？按此刻安全槽里的件保留（终局时仍持有的为准），对局由 AI 继续。";

    /// <summary>认输确认框的确认按钮。</summary>
    public const string ResignConfirmYes = "确认认输";

    /// <summary>认输后「快进到终局」（N2）。</summary>
    public const string FastForward = "快进到终局";

    /// <summary>快进开始后的提示。</summary>
    public const string FastForwarding = "快进中：零演出、AI 不停顿，跑完进入信物清算";

    /// <summary>清算面板截图预览（<c>--simul-endgame-preview</c>）顶上的一行。</summary>
    public const string EndgamePreviewHeader = "预览：4 人局示例清算，不读写任何档案";

    /// <summary>候选所在位置：安全槽 1、2，槽 3–5，临时槽 n，列表。</summary>
    public static string EndgamePlace(int? slot) => slot switch
    {
        null => "列表",
        int s when SimulRelicRules.IsSafeSlot(s) => $"安全槽 {s + 1}",
        int s when s < SimulRelicRules.FixedSlots => $"槽 {s + 1}",
        int s => $"临时槽 {s - SimulRelicRules.FixedSlots + 1}",
    };

    /// <summary>奖池里一件的来源（挑选这一步）。</summary>
    public static string EndgameFrom(PlayerId holder) => $"来自 {Labels.Player(holder)}";

    /// <summary>本机这一步的标题。</summary>
    public static string EndgameStepTitle(SimulEndgameStep step, int limit, int? winnerRank) => step switch
    {
        SimulEndgameStep.Retain => $"信物丢弃：选至多 {limit} 件保留，其余进入公共奖池",
        SimulEndgameStep.CarryOut => $"胜者带出：选至多 {limit} 件带回档案，没选的件消失（不进奖池）",
        SimulEndgameStep.Pick => winnerRank is { } rank ? $"公共奖池挑选：第 {rank} 名可选 {limit} 件" : $"公共奖池挑选：可选 {limit} 件",
        _ => throw new ArgumentOutOfRangeException(nameof(step), step, "这一步没有可做的选择。"),
    };

    /// <summary>本机这一步的说明。保留写出"不调整即保留"的安全槽件；带出与挑选写预选规则。</summary>
    public static string EndgameStepHint(SimulEndgameStep step, IReadOnlyCollection<SimulEndgameRelic> defaults)
    {
        ArgumentNullException.ThrowIfNull(defaults);
        return step switch
        {
            SimulEndgameStep.Retain => defaults.Count == 0
                ? "当前安全槽是空的：不调整即一件不保留"
                : $"不调整即保留当前安全槽里的件：{string.Join("、", defaults.Select(EndgameRelicName))}",
            SimulEndgameStep.CarryOut => "已按 稀有优先 → 军旗 > 号令 > 战鼓 > 望台 > 百变 预选，点一件选上、再点取消",
            _ => "已按 稀有优先 → 军旗 > 号令 > 战鼓 > 望台 > 百变 预选；点选的先后即挑选顺序",
        };
    }

    /// <summary>挑选这一步的奖池说明：奖池件数与名次更前的胜者已选走的件。</summary>
    public static string EndgamePickedBefore(int poolCount, IReadOnlyCollection<SimulEndgameRelic> taken)
    {
        ArgumentNullException.ThrowIfNull(taken);
        return taken.Count == 0
            ? $"奖池共 {poolCount} 件"
            : $"奖池共 {poolCount} 件，名次更前的胜者已选走：{string.Join("、", taken.Select(EndgameRelicName))}";
    }

    /// <summary>已选计数：<c>已选 2 / 2</c>。</summary>
    public static string EndgameCount(int selected, int limit) => $"已选 {selected} / {limit}";

    /// <summary>确认按钮。</summary>
    public static string EndgameConfirm(SimulEndgameStep step) => step switch
    {
        SimulEndgameStep.Retain => "确认保留",
        SimulEndgameStep.CarryOut => "确认带出",
        _ => "确认挑选",
    };

    /// <summary>Core 拒绝当前选择时的一行。</summary>
    public static string EndgameRefusal(string refusal) => $"不能这样选：{refusal}。";

    private static string CarriedTag(bool carried, bool insured) => !carried ? string.Empty : insured ? "（带入·保）" : "（带入）";

    private static string Relics(IEnumerable<SimulEndgameRelic> relics)
    {
        string text = string.Join("、", relics.Select(EndgameRelicName));
        return text.Length == 0 ? "—" : text;
    }
}
