using Siege.Core.Board;

namespace Siege.Core.Board;

/// <summary>
/// 新玩法（simul-unit-redesign）多子协同永久地形改造的原子写操作种类。
/// </summary>
public enum SimulTerraformKind
{
    /// <summary>将未架桥深水格永久架桥。</summary>
    SetBridge,

    /// <summary>炸毁已架桥深水格上的桥，还原为未架桥深水。</summary>
    RemoveBridge,

    /// <summary>永久变更格地表（如开垦为土路、焦化为岩台、蒸发为浅滩）。</summary>
    SetSurface,

    /// <summary>永久抬高地形高度（默认 +1，夹限至 <see cref="TerrainData.MaxHeight"/>）。</summary>
    RaiseHeight,

    /// <summary>永久设定地形高度（0..MaxHeight）。</summary>
    SetHeight,

    /// <summary>在两格之间永久筑起栅栏。</summary>
    AddFence,

    /// <summary>永久震碎/拆除两格之间已有栅栏。</summary>
    RemoveFence,
}

/// <summary>
/// 新玩法多子协同永久改地的一条原子操作（仅在 <see cref="TerrainWriter.ApplySimulTerraforms"/> 内生效）。
/// </summary>
public readonly record struct SimulTerraformOp(
    SimulTerraformKind Kind,
    Coord Cell,
    Surface Surface = Surface.Grass,
    int Height = 0,
    FenceEdge Edge = default)
{
    public static SimulTerraformOp SetBridge(Coord cell) => new(SimulTerraformKind.SetBridge, cell);

    public static SimulTerraformOp RemoveBridge(Coord cell) => new(SimulTerraformKind.RemoveBridge, cell);

    public static SimulTerraformOp SetSurface(Coord cell, Surface surface) => new(SimulTerraformKind.SetSurface, cell, Surface: surface);

    public static SimulTerraformOp RaiseHeight(Coord cell, int delta = 1) => new(SimulTerraformKind.RaiseHeight, cell, Height: delta);

    public static SimulTerraformOp SetHeight(Coord cell, int height) => new(SimulTerraformKind.SetHeight, cell, Height: height);

    public static SimulTerraformOp AddFence(FenceEdge edge) => new(SimulTerraformKind.AddFence, edge.A, Edge: edge);

    public static SimulTerraformOp RemoveFence(FenceEdge edge) => new(SimulTerraformKind.RemoveFence, edge.A, Edge: edge);

    public override string ToString() => Kind switch
    {
        SimulTerraformKind.SetBridge => $"架桥:{Cell.ToNotation()}",
        SimulTerraformKind.RemoveBridge => $"炸桥:{Cell.ToNotation()}",
        SimulTerraformKind.SetSurface => $"改地:{Cell.ToNotation()}→{Surface.DisplayName()}",
        SimulTerraformKind.RaiseHeight => $"抬高:{Cell.ToNotation()}+{Height}",
        SimulTerraformKind.SetHeight => $"定高:{Cell.ToNotation()}={Height}",
        SimulTerraformKind.AddFence => $"立栅:{Edge}",
        SimulTerraformKind.RemoveFence => $"碎栅:{Edge}",
        _ => throw new ArgumentOutOfRangeException(nameof(Kind), Kind, "未知新玩法改地类型。"),
    };
}
