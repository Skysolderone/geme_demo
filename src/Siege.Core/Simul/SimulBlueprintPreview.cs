using System.Collections.Immutable;
using Siege.Core.Batch;
using Siege.Core.Board;

namespace Siege.Core.Simul;

/// <summary>当前盘面或蓝图预览中的动态场域投影载荷，供表现层只读绘制。</summary>
public sealed record SimulFieldOverlayView(
    ImmutableArray<SimulLineEffect> Lines,
    ImmutableArray<SimulSanctuaryEffect> Sanctuaries,
    ImmutableArray<SimulComboEffect> Combos,
    ImmutableArray<SimulAuraEffect> Auras)
{
    public static SimulFieldOverlayView Empty { get; } = new([], [], [], []);

    public static SimulFieldOverlayView From(SimulFieldMap field)
    {
        ArgumentNullException.ThrowIfNull(field);
        return new SimulFieldOverlayView(field.Lines, field.Sanctuaries, field.Combos, field.Auras);
    }
}

/// <summary>暂放与悬停蓝图差异：相比当前 <c>S0</c> 场域新增的多子地图效果及预计自动永久改地。</summary>
public sealed record SimulBlueprintDiff(
    ImmutableArray<SimulLineEffect> NewLines,
    ImmutableArray<SimulSanctuaryEffect> NewSanctuaries,
    ImmutableArray<SimulComboEffect> NewCombos,
    ImmutableArray<SimulAuraEffect> NewAuras,
    ImmutableArray<SimulTerraformOutcome> ExpectedTerraforms)
{
    public static SimulBlueprintDiff Empty { get; } = new([], [], [], [], []);

    public bool IsEmpty =>
        NewLines.IsEmpty && NewSanctuaries.IsEmpty && NewCombos.IsEmpty && NewAuras.IsEmpty && ExpectedTerraforms.IsEmpty;
}

/// <summary>
/// 新玩法暂放/悬停蓝图纯计算器：在 <c>S0</c> 副本上推演本人合法暂放（与可选悬停格），
/// 返回即将触发的几何连线、组合技、光环与永久改地，零副作用，严格隔离于表现层。
/// </summary>
public static class SimulBlueprintPreview
{
    public static SimulBlueprintDiff Compute(
        GameBoard s0,
        SimulFieldMap s0Field,
        PlayerId player,
        int birthZone,
        int round,
        IReadOnlyList<Placement> staged,
        Placement? hover = null)
    {
        ArgumentNullException.ThrowIfNull(s0);
        ArgumentNullException.ThrowIfNull(s0Field);
        ArgumentNullException.ThrowIfNull(staged);

        var candidates = new List<Placement>(staged.Count + (hover is null ? 0 : 1));
        foreach (Placement p in staged)
        {
            if (IsPlaceableOnBoard(s0, p))
            {
                candidates.Add(p);
            }
        }

        if (hover is { } h && IsPlaceableOnBoard(s0, h) && candidates.All(p => p.Coord != h.Coord))
        {
            candidates.Add(h);
        }

        if (candidates.Count == 0)
        {
            return SimulBlueprintDiff.Empty;
        }

        GameBoard clone = s0.Clone();
        var landed = ImmutableArray.CreateBuilder<SimulLanded>(candidates.Count);
        foreach (Placement p in candidates)
        {
            clone.Place(p.Coord, player, p.Type);
            landed.Add(new SimulLanded(player, p));
        }

        (ImmutableArray<SimulTerraformOp> ops, ImmutableArray<SimulTerraformOutcome> terraforms) =
            SimulTerraformResolver.Resolve(clone, [player], landed.ToImmutable(), _ => birthZone, round);
        clone.ApplySimulTerraforms(ops);

        SimulFieldMap projected = SimulFieldMap.Compute(clone);

        var baseLines = s0Field.Lines.ToHashSet();
        var baseSanctuaries = s0Field.Sanctuaries.ToHashSet();
        var baseCombos = s0Field.Combos.ToHashSet();
        var baseAuras = s0Field.Auras.ToHashSet();

        return new SimulBlueprintDiff(
            [.. projected.Lines.Where(l => l.Owner == player && !baseLines.Contains(l))],
            [.. projected.Sanctuaries.Where(s => s.Owner == player && !baseSanctuaries.Contains(s))],
            [.. projected.Combos.Where(c => c.Owner == player && !baseCombos.Contains(c))],
            [.. projected.Auras.Where(a => a.Owner == player && !baseAuras.Contains(a))],
            [.. terraforms.Where(t => t.Applied)]);
    }

    private static bool IsPlaceableOnBoard(GameBoard board, Placement p) =>
        board.Contains(p.Coord)
        && board.Map.IsPlayable(p.Coord)
        && board[p.Coord].Occupant is null
        && SimulUnitCodec.IsValidCarrier(p.Type);
}
