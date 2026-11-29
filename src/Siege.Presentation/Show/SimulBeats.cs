using System.Collections.Immutable;
using Siege.Core.Match;
using Siege.Core.Simul;
using Siege.Presentation.Text;

namespace Siege.Presentation.Show;

/// <summary>
/// 新玩法一回合的演出节拍（simul-a D3 / J5）：先是冲突节拍（每格一条横幅 + 格上飘字，次序同 Core 报告里的冲突次序），
/// 再接现有的节拍生成（<see cref="SettlementBeats.Generate(MatchPublicView, MatchPublicView, Core.Batch.CaptureRecord?, bool)"/>：按结算前后两份公开快照的盘面之差得出落子、提子、势力与横幅）。
/// 纯函数：不读时钟、不消费随机、不调用任何规则计算入口；战力与骰点原样转录。
/// </summary>
public static class SimulBeats
{
    /// <summary>
    /// 由回合开始与结算后的两份投影快照（<c>SimulFlow.PublishFor</c> 的 <c>View</c>）与本回合报告生成节拍序列。没有冲突时与现有节拍生成的结果完全相同。
    /// </summary>
    public static ImmutableArray<SettlementBeat> Generate(MatchPublicView before, MatchPublicView after, SimulRoundReport report)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        ArgumentNullException.ThrowIfNull(report);
        ImmutableArray<SettlementBeat> settlement = WithSimulRelics(SettlementBeats.Generate(before, after, record: null), report);
        if (report.Conflicts.IsEmpty)
        {
            return settlement;
        }

        var conflicts = new ConflictBeat(
        [
            .. report.Conflicts.Select(c => new ConflictCallout(c.Cell, Labels.SimulConflictBanner(c), Labels.SimulConflictCallout(c))),
        ]);
        return [conflicts, .. settlement];
    }

    /// <summary>
    /// B3 E11：新玩法的信物节拍按本回合报告的取得 / 失去 / 退回列表记录生成（<see cref="SimulTexts.RelicChange"/>），替换现有节拍生成按两份盘面之差得出的"拾取"节拍；
    /// 位置与现有信物节拍相同（落子、提子之后，军势揭示与势力之前）。本回合没有信物变化时不出信物节拍；经典模式不经这里。
    /// </summary>
    internal static ImmutableArray<SettlementBeat> WithSimulRelics(ImmutableArray<SettlementBeat> settlement, SimulRoundReport report)
    {
        List<SettlementBeat> beats = [.. settlement.Where(b => b is not RelicRevealBeat)];

        // 带入件（simul-c）没有来源格，退回列表不在地图上演出。
        ImmutableArray<RevealedRelic> revealed =
        [
            .. report.RelicChanges.Where(c => c.Cell is not null).Select(c => new RevealedRelic(c.Cell!.Value, SimulTexts.RelicChange(c))),
        ];
        if (revealed.IsEmpty)
        {
            return [.. beats];
        }

        int at = beats.FindLastIndex(b => b is PlacementBeat or CaptureBeat) + 1;
        beats.Insert(at, new RelicRevealBeat(revealed));
        return [.. beats];
    }
}
