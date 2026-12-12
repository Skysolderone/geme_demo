using System.Collections.Generic;
using Godot;
using Siege.Core.Board;

namespace Siege.Godot;

/// <summary>
/// 新玩法（simul-a）的盘面附加层（A3 裁决 D5）：本机可部署格的半透明铺色。数据只来自 Core（<c>SimulPrep.DeployableCells</c>，经 <see cref="SimulSession.DeployableCells"/>），
/// 本层不判任何合法性；只在本机准备中、未提交时由 GameRoot 给出非空集合，其余时候清空。经典模式从不调用，场景里没有这一层。
/// </summary>
public sealed partial class BoardView
{
    private MeshInstance3D? _deployable;
    private int _deployableKey;
    private MeshInstance3D? _lockedTerritory;
    private int _lockedTerritoryKey;
    private MeshInstance3D? _urgentThreats;
    private int _urgentThreatsKey;

    private static readonly StandardMaterial3D VertexUnshadedAlpha = new()
    {
        VertexColorUseAsAlbedo = true,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
    };

    /// <summary>
    /// 新玩法标记（simul-b B3 E3）：为真时地图上的信物预告标签按"回合"写（<see cref="Siege.Presentation.Text.SimulTexts.RelicForecastTag"/>）。
    /// 只由新玩法开局时打开；经典模式从不设置，标签与画面不变。
    /// </summary>
    public bool SimulMode { get; set; }

    /// <summary>可部署格铺色的格数（截图与自检日志用）。</summary>
    public int DeployableShown { get; private set; }

    /// <summary>换上一组可部署格（空集合即清空）。集合没变不重建网格。</summary>
    public void SetDeployable(IReadOnlyCollection<Coord> cells)
    {
        int key = Key(cells);
        if (_deployable is not null && GodotObject.IsInstanceValid(_deployable) && key == _deployableKey && DeployableShown == cells.Count)
        {
            return;
        }

        if (_deployable is not null && GodotObject.IsInstanceValid(_deployable))
        {
            _deployable.QueueFree();
        }

        _deployable = null;
        _deployableKey = key;
        DeployableShown = cells.Count;
        if (cells.Count == 0)
        {
            return;
        }

        _deployable = new MeshInstance3D
        {
            Name = "SimulDeployable",
            Mesh = DeployableMesh(cells),
            MaterialOverride = DeployableInk,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_deployable);
    }

    private static readonly StandardMaterial3D DeployableInk = Visuals.Flat(Visuals.DeployableFill);

    private static int Key(IReadOnlyCollection<Coord> cells)
    {
        int key = cells.Count;
        foreach (Coord c in cells)
        {
            key = unchecked((key * 31) + (c.X * 1009) + c.Y);
        }

        return key;
    }

    /// <summary>每格一块略小于格的平面（边长 0.82 格），贴在格面之上一点；位置只经 <see cref="CenterOf"/> 推出。</summary>
    private ArrayMesh DeployableMesh(IReadOnlyCollection<Coord> cells)
    {
        const float lift = 0.012f;
        float half = BoardGeometry.CellSize * 0.41f;
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        foreach (Coord c in cells)
        {
            Vector3 center = CenterOf(c);
            float y = center.Y + lift;
            Vector3 a = new(center.X - half, y, center.Z - half);
            Vector3 b = new(center.X + half, y, center.Z - half);
            Vector3 d = new(center.X + half, y, center.Z + half);
            Vector3 e = new(center.X - half, y, center.Z + half);
            foreach (Vector3 v in new[] { a, b, d, a, d, e })
            {
                tool.SetNormal(Vector3.Up);
                tool.AddVertex(v);
            }
        }

        return tool.Commit();
    }

    /// <summary>
    /// 修复 D9（v0.1 §4.4）：把已锁定活形内部格按所有者阵营色铺色在盘面上，消除“离单位较远的内部格显示成中立”的不一致。
    /// 数据只来自 Core 投影（<c>SimulViewerPayload.LockedTerritory</c>）。
    /// </summary>
    public void SetLockedTerritory(IReadOnlyDictionary<Coord, PlayerId> locked)
    {
        int key = locked.Count;
        foreach (KeyValuePair<Coord, PlayerId> kv in locked)
        {
            key = unchecked((key * 31) + (kv.Key.X * 1009) + (kv.Key.Y * 17) + kv.Value.Value);
        }

        if (_lockedTerritory is not null && GodotObject.IsInstanceValid(_lockedTerritory) && key == _lockedTerritoryKey)
        {
            return;
        }

        if (_lockedTerritory is not null && GodotObject.IsInstanceValid(_lockedTerritory))
        {
            _lockedTerritory.QueueFree();
        }

        _lockedTerritory = null;
        _lockedTerritoryKey = key;
        if (locked.Count == 0)
        {
            return;
        }

        const float lift = 0.014f;
        float half = BoardGeometry.CellSize * 0.44f;
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        foreach ((Coord c, PlayerId owner) in locked)
        {
            Vector3 center = CenterOf(c);
            float y = center.Y + lift;
            Color fill = Visuals.FactionColorOf(owner);
            fill.A = 0.34f;
            Vector3 a = new(center.X - half, y, center.Z - half);
            Vector3 b = new(center.X + half, y, center.Z - half);
            Vector3 d = new(center.X + half, y, center.Z + half);
            Vector3 e = new(center.X - half, y, center.Z + half);
            foreach (Vector3 v in new[] { a, b, d, a, d, e })
            {
                tool.SetColor(fill);
                tool.SetNormal(Vector3.Up);
                tool.AddVertex(v);
            }
        }

        _lockedTerritory = new MeshInstance3D
        {
            Name = "SimulLockedTerritory",
            Mesh = tool.Commit(),
            MaterialOverride = VertexUnshadedAlpha,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_lockedTerritory);
    }

    /// <summary>
    /// 常驻“只剩一条退路”威胁警告（v0.1 §4.2）：为当前只有 1 口气且未成活的濒危整体单位脚下渲染暖红警告环。
    /// 数据只来自 Core 投影（<c>SimulViewerPayload.UrgentThreatCells</c>）。
    /// </summary>
    public void SetUrgentThreats(IReadOnlyList<(Coord Cell, PlayerId Owner)> threats)
    {
        int key = threats.Count;
        foreach ((Coord cell, PlayerId owner) in threats)
        {
            key = unchecked((key * 31) + (cell.X * 1009) + (cell.Y * 17) + owner.Value);
        }

        if (_urgentThreats is not null && GodotObject.IsInstanceValid(_urgentThreats) && key == _urgentThreatsKey)
        {
            return;
        }

        if (_urgentThreats is not null && GodotObject.IsInstanceValid(_urgentThreats))
        {
            _urgentThreats.QueueFree();
        }

        _urgentThreats = null;
        _urgentThreatsKey = key;
        if (threats.Count == 0)
        {
            return;
        }

        const float lift = 0.022f;
        const int segments = 20;
        float inner = BoardGeometry.CellSize * 0.34f;
        float outer = BoardGeometry.CellSize * 0.44f;
        Color ringColor = Visuals.Urgent;
        ringColor.A = 0.90f;

        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        foreach ((Coord cell, PlayerId _) in threats)
        {
            Vector3 center = CenterOf(cell);
            float y = center.Y + lift;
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
                    tool.SetColor(ringColor);
                    tool.SetNormal(Vector3.Up);
                    tool.AddVertex(v);
                }
            }
        }

        _urgentThreats = new MeshInstance3D
        {
            Name = "SimulUrgentThreats",
            Mesh = tool.Commit(),
            MaterialOverride = VertexUnshadedAlpha,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_urgentThreats);
    }
}
