using System;
using System.Collections.Generic;
using Godot;
using Siege.Core.Board;
using Siege.Core.Simul;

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
    private MeshInstance3D? _simulField;
    private int _simulFieldKey;
    private MeshInstance3D? _simulBlueprint;
    private int _simulBlueprintKey;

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

    /// <summary>
    /// 渲染新玩法当前生效的动态场域层（连线光带、三角圣域结界、组合技连线与光环地块），数据只来自 Core 投影。
    /// </summary>
    public void SetSimulField(SimulFieldOverlayView field)
    {
        ArgumentNullException.ThrowIfNull(field);
        int key = FieldKey(field);
        if (_simulField is not null && GodotObject.IsInstanceValid(_simulField) && key == _simulFieldKey)
        {
            return;
        }

        FreeOverlay(ref _simulField);
        _simulFieldKey = key;
        if (field.Lines.IsEmpty && field.Sanctuaries.IsEmpty && field.Combos.IsEmpty && field.Auras.IsEmpty)
        {
            return;
        }

        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);

        foreach (SimulSanctuaryEffect san in field.Sanctuaries)
        {
            Color col = Visuals.FactionColorOf(san.Owner);
            Color fill = col with { A = 0.20f };
            Color edge = col with { A = 0.78f };
            Vector3 va = CenterOf(san.A) + new Vector3(0f, 0.015f, 0f);
            Vector3 vb = CenterOf(san.B) + new Vector3(0f, 0.015f, 0f);
            Vector3 vc = CenterOf(san.C) + new Vector3(0f, 0.015f, 0f);
            AddTriangle(tool, va, vb, vc, fill);
            AddStrip(tool, CenterOf(san.A), CenterOf(san.B), 0.017f, 0.06f, edge);
            AddStrip(tool, CenterOf(san.B), CenterOf(san.C), 0.017f, 0.06f, edge);
            AddStrip(tool, CenterOf(san.C), CenterOf(san.A), 0.017f, 0.06f, edge);
        }

        foreach (SimulAuraEffect aura in field.Auras)
        {
            Color auraCol = aura.Kind switch
            {
                SimulAuraKind.VerdantGrove => new Color(0.28f, 0.78f, 0.44f, 0.24f),
                SimulAuraKind.AstrolabeDomain => new Color(0.54f, 0.68f, 0.98f, 0.26f),
                _ => new Color(0.75f, 0.75f, 0.85f, 0.20f),
            };
            foreach (Coord cell in aura.Cells)
            {
                AddCellFrame(tool, cell, 0.016f, 0.42f, 0.31f, auraCol);
            }
        }

        foreach (SimulLineEffect line in field.Lines)
        {
            Color lineCol = LineColor(line.Kind, dashed: false);
            AddStrip(tool, CenterOf(line.Start), CenterOf(line.End), 0.018f, 0.08f, lineCol);
        }

        foreach (SimulComboEffect combo in field.Combos)
        {
            Color comboCol = Visuals.FactionColorOf(combo.Owner) with { A = 0.72f };
            AddStrip(tool, CenterOf(combo.Primary), CenterOf(combo.Secondary), 0.020f, 0.065f, comboCol);
        }

        _simulField = new MeshInstance3D
        {
            Name = "SimulFieldOverlay",
            Mesh = tool.Commit(),
            MaterialOverride = VertexUnshadedAlpha,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_simulField);
    }

    /// <summary>
    /// 渲染准备阶段暂放与悬停的虚线蓝图预览（新增连线、圣域、组合技、光环及预计永久改地），数据只来自 Core 投影。
    /// </summary>
    public void SetSimulBlueprint(SimulBlueprintDiff diff)
    {
        ArgumentNullException.ThrowIfNull(diff);
        int key = BlueprintKey(diff);
        if (_simulBlueprint is not null && GodotObject.IsInstanceValid(_simulBlueprint) && key == _simulBlueprintKey)
        {
            return;
        }

        FreeOverlay(ref _simulBlueprint);
        _simulBlueprintKey = key;
        if (diff.IsEmpty)
        {
            return;
        }

        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);

        foreach (SimulSanctuaryEffect san in diff.NewSanctuaries)
        {
            Color edge = new Color(0.98f, 0.86f, 0.35f, 0.90f);
            AddDashedStrip(tool, CenterOf(san.A), CenterOf(san.B), 0.024f, 0.055f, edge);
            AddDashedStrip(tool, CenterOf(san.B), CenterOf(san.C), 0.024f, 0.055f, edge);
            AddDashedStrip(tool, CenterOf(san.C), CenterOf(san.A), 0.024f, 0.055f, edge);
        }

        foreach (SimulLineEffect line in diff.NewLines)
        {
            AddDashedStrip(tool, CenterOf(line.Start), CenterOf(line.End), 0.025f, 0.075f, LineColor(line.Kind, dashed: true));
        }

        foreach (SimulComboEffect combo in diff.NewCombos)
        {
            AddDashedStrip(tool, CenterOf(combo.Primary), CenterOf(combo.Secondary), 0.026f, 0.06f, new Color(0.45f, 0.96f, 0.88f, 0.90f));
        }

        foreach (SimulAuraEffect aura in diff.NewAuras)
        {
            foreach (Coord cell in aura.Cells)
            {
                AddCellFrame(tool, cell, 0.023f, 0.45f, 0.35f, new Color(0.55f, 0.88f, 1.0f, 0.55f));
            }
        }

        foreach (SimulTerraformOutcome tf in diff.ExpectedTerraforms)
        {
            Color tfCol = new Color(0.32f, 0.96f, 0.72f, 0.92f);
            AddCellFrame(tool, tf.Op.Cell, 0.027f, 0.46f, 0.33f, tfCol);
            if (tf.Op.Kind is SimulTerraformKind.AddFence or SimulTerraformKind.RemoveFence)
            {
                AddStrip(tool, CenterOf(tf.Op.Edge.A), CenterOf(tf.Op.Edge.B), 0.027f, 0.07f, tfCol);
            }
        }

        _simulBlueprint = new MeshInstance3D
        {
            Name = "SimulBlueprintPreview",
            Mesh = tool.Commit(),
            MaterialOverride = VertexUnshadedAlpha,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_simulBlueprint);
    }

    private static void FreeOverlay(ref MeshInstance3D? node)
    {
        if (node is not null && GodotObject.IsInstanceValid(node))
        {
            node.QueueFree();
        }

        node = null;
    }

    private static Color LineColor(SimulLineKind kind, bool dashed) => kind switch
    {
        SimulLineKind.ShieldWall => new Color(0.35f, 0.74f, 0.98f, dashed ? 0.92f : 0.76f),
        SimulLineKind.CrossfireCorridor => new Color(0.98f, 0.46f, 0.24f, dashed ? 0.94f : 0.80f),
        SimulLineKind.BastionLine => new Color(0.95f, 0.78f, 0.30f, dashed ? 0.92f : 0.76f),
        SimulLineKind.ObeliskLeyline => new Color(0.34f, 0.88f, 0.56f, dashed ? 0.92f : 0.76f),
        SimulLineKind.SpiritForest => new Color(0.45f, 0.96f, 0.68f, dashed ? 0.94f : 0.78f),
        _ => new Color(0.85f, 0.85f, 0.95f, 0.70f),
    };

    private static void AddTriangle(SurfaceTool tool, Vector3 a, Vector3 b, Vector3 c, Color color)
    {
        foreach (Vector3 v in new[] { a, b, c })
        {
            tool.SetColor(color);
            tool.SetNormal(Vector3.Up);
            tool.AddVertex(v);
        }
    }

    private static void AddStrip(SurfaceTool tool, Vector3 from, Vector3 to, float lift, float halfWidth, Color color)
    {
        Vector3 delta = to - from;
        delta.Y = 0f;
        float len = delta.Length();
        if (len < 0.001f)
        {
            return;
        }

        Vector3 right = new Vector3(-delta.Z, 0f, delta.X).Normalized() * halfWidth;
        Vector3 p0 = new(from.X, from.Y + lift, from.Z);
        Vector3 p1 = new(to.X, to.Y + lift, to.Z);
        AddQuad(tool, p0 - right, p0 + right, p1 + right, p1 - right, color);
    }

    private static void AddDashedStrip(SurfaceTool tool, Vector3 from, Vector3 to, float lift, float halfWidth, Color color)
    {
        Vector3 delta = to - from;
        float planarLen = new Vector2(delta.X, delta.Z).Length();
        if (planarLen < 0.05f)
        {
            return;
        }

        int dashes = Math.Clamp((int)(planarLen / 0.36f), 2, 18);
        for (int i = 0; i < dashes; i += 2)
        {
            float t0 = i / (float)dashes;
            float t1 = Math.Min(1f, (i + 1) / (float)dashes);
            AddStrip(tool, from.Lerp(to, t0), from.Lerp(to, t1), lift, halfWidth, color);
        }
    }

    private void AddCellFrame(SurfaceTool tool, Coord cell, float lift, float outerRatio, float innerRatio, Color color)
    {
        Vector3 c = CenterOf(cell);
        float y = c.Y + lift;
        float outer = BoardGeometry.CellSize * outerRatio;
        float inner = BoardGeometry.CellSize * innerRatio;
        AddQuad(tool, new(c.X - outer, y, c.Z - outer), new(c.X + outer, y, c.Z - outer), new(c.X + inner, y, c.Z - inner), new(c.X - inner, y, c.Z - inner), color);
        AddQuad(tool, new(c.X + inner, y, c.Z - inner), new(c.X + outer, y, c.Z - outer), new(c.X + outer, y, c.Z + outer), new(c.X + inner, y, c.Z + inner), color);
        AddQuad(tool, new(c.X - inner, y, c.Z + inner), new(c.X + inner, y, c.Z + inner), new(c.X + outer, y, c.Z + outer), new(c.X - outer, y, c.Z + outer), color);
        AddQuad(tool, new(c.X - outer, y, c.Z - outer), new(c.X - inner, y, c.Z - inner), new(c.X - inner, y, c.Z + inner), new(c.X - outer, y, c.Z + outer), color);
    }

    private static void AddQuad(SurfaceTool tool, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
    {
        AddTriangle(tool, a, b, c, color);
        AddTriangle(tool, a, c, d, color);
    }

    private static int FieldKey(SimulFieldOverlayView field)
    {
        int key = unchecked((field.Lines.Length * 131) + (field.Sanctuaries.Length * 313) + (field.Combos.Length * 617) + field.Auras.Length);
        foreach (SimulLineEffect l in field.Lines)
        {
            key = unchecked((key * 31) + l.Start.X + (l.Start.Y * 37) + (l.End.X * 101) + (l.End.Y * 211) + (int)l.Kind);
        }

        foreach (SimulSanctuaryEffect s in field.Sanctuaries)
        {
            key = unchecked((key * 31) + s.A.X + (s.B.Y * 43) + (s.C.X * 97) + s.Owner.Value);
        }

        foreach (SimulComboEffect c in field.Combos)
        {
            key = unchecked((key * 31) + c.Primary.X + (c.Secondary.Y * 53) + (int)c.Kind);
        }

        foreach (SimulAuraEffect a in field.Auras)
        {
            key = unchecked((key * 31) + a.Cells.Length + (int)a.Kind + a.EffectCount + a.Owner.Value);
        }

        return key;
    }

    private static int BlueprintKey(SimulBlueprintDiff diff)
    {
        int key = unchecked((diff.NewLines.Length * 137) + (diff.NewSanctuaries.Length * 317) + (diff.NewCombos.Length * 619) + (diff.NewAuras.Length * 911) + diff.ExpectedTerraforms.Length);
        foreach (SimulLineEffect l in diff.NewLines)
        {
            key = unchecked((key * 31) + l.Start.X + (l.Start.Y * 37) + (l.End.X * 101) + (l.End.Y * 211) + (int)l.Kind);
        }

        foreach (SimulSanctuaryEffect s in diff.NewSanctuaries)
        {
            key = unchecked((key * 31) + s.A.X + (s.B.Y * 43) + (s.C.X * 97));
        }

        foreach (SimulComboEffect c in diff.NewCombos)
        {
            key = unchecked((key * 31) + c.Primary.X + (c.Secondary.Y * 53) + (int)c.Kind);
        }

        foreach (SimulAuraEffect a in diff.NewAuras)
        {
            key = unchecked((key * 31) + a.Cells.Length + (int)a.Kind);
        }

        foreach (SimulTerraformOutcome t in diff.ExpectedTerraforms)
        {
            key = unchecked((key * 31) + t.Op.Cell.X + (t.Op.Cell.Y * 71) + (int)t.Recipe);
        }

        return key;
    }
}
