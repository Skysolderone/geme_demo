using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Core.Scoring;
using Siege.Core.Simul;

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

    /// <summary>准备阶段的按键提示。</summary>
    public const string KeysHint = "点格暂放 · 右键撤回一枚 · E 换改造目标 · Enter 提交 · P 本回合不部署 · C 清空暂放 · Backspace 撤回提交";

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

    /// <summary>手牌为空时的一行。</summary>
    public const string HandEmpty = "手牌为空：打开征召补充单位";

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

    /// <summary>操作提示（E6）。</summary>
    public const string RelicHint = "先点列表里的信物、再点插槽装入（满槽替换，原件回列表）；点两个插槽交换；↑ ↓ 调整顺序";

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
}
