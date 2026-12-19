using System.Collections.Generic;
using Godot;
using Siege.Core.Board;

namespace Siege.Godot;

/// <summary>
/// 新手引导 3D 目标格高亮层：在指定目标格顶部绘制双层暖金色脉冲圆环，随帧柔和呼吸。
/// 格心 3D 位置一律经 <see cref="CenterOf"/> 获取（唯一坐标映射在 <c>BoardGeometry</c>）。
/// </summary>
public sealed partial class BoardView
{
    private MeshInstance3D? _tutorialRings;
    private StandardMaterial3D? _tutorialRingMaterial;
    private int _tutorialRingsKey;
    private float _tutorialPulseTime;

    /// <summary>当前 3D 高亮的目标格数量（自检用）。</summary>
    public int TutorialTargetsShown { get; private set; }

    /// <summary>更新教学目标格集合（空集合即清除）。</summary>
    public void SetTutorialTargets(IReadOnlyCollection<Coord> cells)
    {
        int key = Key(cells);
        if (_tutorialRings is not null
            && GodotObject.IsInstanceValid(_tutorialRings)
            && key == _tutorialRingsKey
            && TutorialTargetsShown == cells.Count)
        {
            return;
        }

        ClearTutorialTargets();
        _tutorialRingsKey = key;
        TutorialTargetsShown = cells.Count;
        if (cells.Count == 0)
        {
            return;
        }

        _tutorialRingMaterial = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            AlbedoColor = new Color(1.0f, 0.84f, 0.28f, 0.92f),
        };

        const float lift = 0.032f;
        const int segments = 24;
        float innerA = BoardGeometry.CellSize * 0.28f;
        float outerA = BoardGeometry.CellSize * 0.40f;
        float innerB = BoardGeometry.CellSize * 0.45f;
        float outerB = BoardGeometry.CellSize * 0.50f;

        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        foreach (Coord cell in cells)
        {
            Vector3 center = CenterOf(cell);
            float y = center.Y + lift;
            AddRing(tool, center, y, innerA, outerA, segments);
            AddRing(tool, center, y + 0.004f, innerB, outerB, segments);
        }

        _tutorialRings = new MeshInstance3D
        {
            Name = "TutorialTargetRings",
            Mesh = tool.Commit(),
            MaterialOverride = _tutorialRingMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_tutorialRings);
        _tutorialPulseTime = 0f;
    }

    /// <summary>推进暖金色目标环呼吸脉冲动画。</summary>
    public void StepTutorialPulse(float delta)
    {
        if (_tutorialRingMaterial is null || _tutorialRings is null || !GodotObject.IsInstanceValid(_tutorialRings))
        {
            return;
        }

        _tutorialPulseTime += delta;
        float wave = 0.5f + (0.5f * Mathf.Sin(_tutorialPulseTime * 4.2f));
        _tutorialRingMaterial.AlbedoColor = new Color(1.0f, 0.82f + (wave * 0.14f), 0.24f + (wave * 0.18f), 0.58f + (wave * 0.36f));
    }

    /// <summary>清除教学目标高亮节点与材质。</summary>
    public void ClearTutorialTargets()
    {
        if (_tutorialRings is not null && GodotObject.IsInstanceValid(_tutorialRings))
        {
            _tutorialRings.QueueFree();
        }

        _tutorialRings = null;
        _tutorialRingMaterial = null;
        _tutorialRingsKey = 0;
        TutorialTargetsShown = 0;
    }

    private static void AddRing(SurfaceTool tool, Vector3 center, float y, float inner, float outer, int segments)
    {
        for (int i = 0; i < segments; i++)
        {
            float a0 = Mathf.Tau * i / segments;
            float a1 = Mathf.Tau * (i + 1) / segments;
            Vector3 i0 = new(center.X + (Mathf.Cos(a0) * inner), y, center.Z + (Mathf.Sin(a0) * inner));
            Vector3 o0 = new(center.X + (Mathf.Cos(a0) * outer), y, center.Z + (Mathf.Sin(a0) * outer));
            Vector3 o1 = new(center.X + (Mathf.Cos(a1) * outer), y, center.Z + (Mathf.Sin(a1) * outer));
            Vector3 i1 = new(center.X + (Mathf.Cos(a1) * inner), y, center.Z + (Mathf.Sin(a1) * inner));
            foreach (Vector3 v in new[] { i0, o0, o1, i0, o1, i1 })
            {
                tool.SetNormal(Vector3.Up);
                tool.AddVertex(v);
            }
        }
    }
}
