using System.Collections.Immutable;
using Siege.Core.Board;
using Siege.Core.Match;
using Siege.Core.Recruit;
using Siege.Core.Scoring;
using Siege.Presentation.Text;
using Siege.Presentation.Visibility;

namespace Siege.Presentation.Hand;

/// <summary>新玩法对手区域的一行（v0.1 §6.2）：类型、准确数量与效果一句（公开手牌，不含本回合暂放计划）。</summary>
public sealed record SimulOpponentHandRowView(PieceType Type, string Name, int Count, string Text, string EffectText);

/// <summary>新玩法一名对手的公开手牌区（v0.1 §6.2）：各类型与准确数量、总计、公开结构参数。</summary>
public sealed record SimulOpponentHandAreaView(
    PlayerId Player,
    ImmutableArray<SimulOpponentHandRowView> Rows,
    int TotalCount,
    StructureView? Structure,
    PlayerStatus Status,
    string? StatusText);

/// <summary>新玩法全玩家手牌对比面板（v0.1 §6.2：手牌类型与数量全公开，隐藏本回合暂放）。</summary>
public sealed record SimulHandInfoPanelView(OwnHandAreaView Own, ImmutableArray<SimulOpponentHandAreaView> Opponents)
{
    public static SimulHandInfoPanelView Build(
        ViewerWorld world,
        IReadOnlyDictionary<PlayerId, ImmutableSortedDictionary<PieceType, int>> publicHandCounts)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(publicHandCounts);
        HandInfoPanelView basePanel = HandInfoPanelView.Build(world);
        OwnHandAreaView own = basePanel.Own with
        {
            Rows =
            [
                .. basePanel.Own.Rows.Select(r =>
                {
                    string name = SimulTexts.UnitName(r.Type);
                    string text = r.PendingGained > 0
                        ? $"{name} ×{r.Count}（其中 {r.PendingGained} 枚为本轮新征募）"
                        : $"{name} ×{r.Count}";
                    return r with
                    {
                        Name = name,
                        Text = text,
                        EffectText = SimulTexts.UnitEffect(r.Type),
                    };
                }),
            ],
        };
        ImmutableArray<SimulOpponentHandAreaView> opponents =
        [
            .. basePanel.Opponents.Select(o =>
            {
                ImmutableSortedDictionary<PieceType, int> counts = publicHandCounts.TryGetValue(o.Player, out ImmutableSortedDictionary<PieceType, int>? map)
                    ? map
                    : ImmutableSortedDictionary<PieceType, int>.Empty;
                ImmutableArray<SimulOpponentHandRowView> rows =
                [
                    .. counts.Where(kv => kv.Value > 0).Select(kv => new SimulOpponentHandRowView(
                        kv.Key,
                        SimulTexts.UnitName(kv.Key),
                        kv.Value,
                        SimulTexts.HandRow(SimulTexts.UnitName(kv.Key), kv.Value),
                        SimulTexts.UnitEffect(kv.Key))),
                ];
                return new SimulOpponentHandAreaView(
                    o.Player,
                    rows,
                    rows.Sum(r => r.Count),
                    o.Structure,
                    o.Status,
                    o.StatusText);
            }),
        ];
        return new SimulHandInfoPanelView(own, opponents);
    }
}
