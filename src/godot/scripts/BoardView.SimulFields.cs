using System;
using System.Collections.Generic;
using Godot;
using Siege.Core.Board;
using Siege.Core.Simul;

namespace Siege.Godot;

/// <summary>
/// 新玩法动态地图场域层与悬停蓝图 3D 渲染（贴地光带、三角圣域结界、生机/星穹光环、虚线蓝图预览）。
/// 纯消费内核投影的 <see cref="SimulFieldOverlayView"/> 与 <see cref="SimulBlueprintDiff"/>，
/// 本文件绝不自行计算几何或规则，坐标转换只经过 <see cref="BoardView.CenterOf"/>。
/// </summary>
public sealed partial class BoardView
{
    private MeshInstance3D? _simulFieldMesh;
    private int _simulFieldKey;
    private MeshInstance3D? _simulBlueprintMesh;
    private int _simulBlueprintKey;

    /// <summary>当前盘面渲染的激活场域条目总数（调试与自检用）。</summary>
    public int ActiveFieldPrimitivesShown { get; private set; }

    /// <summary>当前盘面渲染的悬停/暂放蓝图新增条目数（调试与自检用）。</summary>
    public int BlueprintItemsShown { get; private set; }

    /// <summary>更新盘面动态场域 3D 叠层（连线、三角圣域、实时组合、光环）；数据没变时不重建网格。</summary>
    public void SetSimulField(SimulFieldOverlayView field)
    {
        ArgumentNullException.ThrowIfNull(field);
        int count = field.Lines.Length + field.Sanctuaries.Length + field.Combos.Length + field.Auras.Length;
        int key = FieldKey(field);
        if (_simulFieldMesh is not null && GodotObject.IsInstanceValid(_simulFieldMesh) && key == _simulFieldKey && ActiveFieldPrimitivesShown == count)
        {
            return;
        }

        if (_simulFieldMesh is not null && GodotObject.IsInstanceValid(_simulFieldMesh))
        {
            _simulFieldMesh.QueueFree();
        }

        _simulFieldMesh = null;
        _simulFieldKey = key;
        ActiveFieldPrimitivesShown = count;
        if (count == 0)
        {
            return;
        }

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        bool hasGeometry = false;

        foreach (SimulAuraEffect aura in field.Auras)
        {
            Color auraFill = AuraColorOf(aura.Kind, aura.Owner, alpha: aura.Kind == SimulAuraKind.AstrolabeDomain ? 0.22f : 0.20f);
            Color ringColor = AuraColorOf(aura.Kind, aura.Owner, alpha: 0.78f);
            float groundLift = aura.Kind == SimulAuraKind.AstrolabeDomain ? 0.018f : 0.017f;
            float cellHalf = BoardGeometry.CellSize * 0.44f;
            foreach (Coord cell in aura.Cells)
            {
                AddGroundQuad(st, CenterOf(cell), cellHalf, groundLift, auraFill);
                hasGeometry = true;
            }

            foreach (Coord anchor in aura.Anchors)
            {
                AddFlatRing(st, CenterOf(anchor), 0.34f, 0.42f, 0.044f, ringColor, segments: 16);
                if (aura.Kind == SimulAuraKind.AstrolabeDomain)
                {
                    AddFlatRing(st, CenterOf(anchor), 0.46f, 0.52f, 0.048f, ringColor with { A = 0.62f }, segments: 20);
                }

                hasGeometry = true;
            }
        }

        foreach (SimulSanctuaryEffect s in field.Sanctuaries)
        {
            Color fill = Visuals.FactionColorOf(s.Owner).Lerp(new Color(0.96f, 0.84f, 0.42f), 0.35f);
            float cellHalf = BoardGeometry.CellSize * 0.43f;
            foreach (Coord cell in s.Cells)
            {
                AddGroundQuad(st, CenterOf(cell), cellHalf, 0.019f, fill with { A = 0.21f });
            }

            Vector3 va = CenterOf(s.A);
            Vector3 vb = CenterOf(s.B);
            Vector3 vc = CenterOf(s.C);
            float edgeY = Math.Max(va.Y, Math.Max(vb.Y, vc.Y)) + 0.16f;
            Vector3 pa = new(va.X, edgeY, va.Z);
            Vector3 pb = new(vb.X, edgeY, vb.Z);
            Vector3 pc = new(vc.X, edgeY, vc.Z);
            Color edgeCol = fill with { A = 0.86f };
            AddRibbonSegment(st, pa, pb, 0.075f, edgeCol);
            AddRibbonSegment(st, pb, pc, 0.075f, edgeCol);
            AddRibbonSegment(st, pc, pa, 0.075f, edgeCol);
            AddFlatRing(st, va, 0.24f, 0.32f, 0.046f, edgeCol, segments: 12);
            AddFlatRing(st, vb, 0.24f, 0.32f, 0.046f, edgeCol, segments: 12);
            AddFlatRing(st, vc, 0.24f, 0.32f, 0.046f, edgeCol, segments: 12);
            hasGeometry = true;
        }

        foreach (SimulLineEffect line in field.Lines)
        {
            EmitLineEffect(st, line);
            hasGeometry = true;
        }

        foreach (SimulComboEffect combo in field.Combos)
        {
            Color col = ComboColorOf(combo.Kind, combo.Owner);
            Vector3 p0 = CenterOf(combo.Primary) + new Vector3(0f, 0.11f, 0f);
            Vector3 p1 = CenterOf(combo.Secondary) + new Vector3(0f, 0.11f, 0f);
            AddRibbonSegment(st, p0, p1, 0.065f, col with { A = 0.85f });
            AddFlatRing(st, CenterOf(combo.Primary), 0.28f, 0.35f, 0.036f, col with { A = 0.65f }, segments: 12);
            AddFlatRing(st, CenterOf(combo.Secondary), 0.28f, 0.35f, 0.036f, col with { A = 0.65f }, segments: 12);
            hasGeometry = true;
        }

        if (!hasGeometry)
        {
            return;
        }

        ArrayMesh? mesh = st.Commit();
        if (mesh is null)
        {
            return;
        }

        _simulFieldMesh = new MeshInstance3D
        {
            Name = "SimulActiveFields",
            Mesh = mesh,
            MaterialOverride = VertexUnshadedAlpha,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_simulFieldMesh);
    }

    /// <summary>更新悬停与暂放产生的多子蓝图 3D 虚线预览叠层。</summary>
    public void SetSimulBlueprint(SimulBlueprintDiff diff)
    {
        ArgumentNullException.ThrowIfNull(diff);
        int count = diff.NewLines.Length + diff.NewSanctuaries.Length + diff.NewCombos.Length + diff.NewAuras.Length + diff.ExpectedTerraforms.Length;
        int key = BlueprintKey(diff);
        if (_simulBlueprintMesh is not null && GodotObject.IsInstanceValid(_simulBlueprintMesh) && key == _simulBlueprintKey && BlueprintItemsShown == count)
        {
            return;
        }

        if (_simulBlueprintMesh is not null && GodotObject.IsInstanceValid(_simulBlueprintMesh))
        {
            _simulBlueprintMesh.QueueFree();
        }

        _simulBlueprintMesh = null;
        _simulBlueprintKey = key;
        BlueprintItemsShown = count;
        if (count == 0)
        {
            return;
        }

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        bool hasGeometry = false;

        foreach (SimulLineEffect line in diff.NewLines)
        {
            Color col = LineColorOf(line.Kind, line.Owner).Lerp(Colors.White, 0.30f) with { A = 0.92f };
            Vector3 p0 = CenterOf(line.Start) + new Vector3(0f, 0.19f, 0f);
            Vector3 p1 = CenterOf(line.End) + new Vector3(0f, 0.19f, 0f);
            AddDashedRibbon(st, p0, p1, 0.085f, col, dashLen: 0.32f, gapLen: 0.22f);
            AddCellOutline(st, CenterOf(line.Start), BoardGeometry.CellSize * 0.46f, 0.055f, col);
            AddCellOutline(st, CenterOf(line.End), BoardGeometry.CellSize * 0.46f, 0.055f, col);
            hasGeometry = true;
        }

        foreach (SimulSanctuaryEffect s in diff.NewSanctuaries)
        {
            Color col = new Color(1f, 0.88f, 0.38f, 0.92f);
            Vector3 va = CenterOf(s.A);
            Vector3 vb = CenterOf(s.B);
            Vector3 vc = CenterOf(s.C);
            float y = Math.Max(va.Y, Math.Max(vb.Y, vc.Y)) + 0.22f;
            Vector3 pa = new(va.X, y, va.Z);
            Vector3 pb = new(vb.X, y, vb.Z);
            Vector3 pc = new(vc.X, y, vc.Z);
            AddDashedRibbon(st, pa, pb, 0.08f, col, 0.32f, 0.22f);
            AddDashedRibbon(st, pb, pc, 0.08f, col, 0.32f, 0.22f);
            AddDashedRibbon(st, pc, pa, 0.08f, col, 0.32f, 0.22f);
            hasGeometry = true;
        }

        foreach (SimulComboEffect combo in diff.NewCombos)
        {
            Color col = ComboColorOf(combo.Kind, combo.Owner).Lerp(Colors.White, 0.35f) with { A = 0.94f };
            Vector3 p0 = CenterOf(combo.Primary) + new Vector3(0f, 0.16f, 0f);
            Vector3 p1 = CenterOf(combo.Secondary) + new Vector3(0f, 0.16f, 0f);
            AddDashedRibbon(st, p0, p1, 0.075f, col, 0.22f, 0.16f);
            hasGeometry = true;
        }

        foreach (SimulAuraEffect aura in diff.NewAuras)
        {
            Color col = AuraColorOf(aura.Kind, aura.Owner, alpha: 0.72f);
            foreach (Coord cell in aura.Cells)
            {
                AddCellOutline(st, CenterOf(cell), BoardGeometry.CellSize * 0.42f, 0.045f, col);
            }

            hasGeometry = true;
        }

        Color tfCol = new(1f, 0.78f, 0.26f, 0.95f);
        foreach (SimulTerraformOutcome tf in diff.ExpectedTerraforms)
        {
            if (tf.Op.Kind is SimulTerraformKind.AddFence or SimulTerraformKind.RemoveFence)
            {
                Vector3 pa = CenterOf(tf.Op.Edge.A);
                Vector3 pb = CenterOf(tf.Op.Edge.B);
                Vector3 mid = (pa + pb) * 0.5f;
                Vector3 dir = pb - pa;
                Vector3 perp = new Vector3(-dir.Z, 0f, dir.X).Normalized() * (BoardGeometry.CellSize * 0.44f);
                Vector3 e0 = mid - perp + new Vector3(0f, 0.09f, 0f);
                Vector3 e1 = mid + perp + new Vector3(0f, 0.09f, 0f);
                AddDashedRibbon(st, e0, e1, 0.09f, tfCol, 0.20f, 0.14f);
            }
            else
            {
                AddCellOutline(st, CenterOf(tf.Op.Cell), BoardGeometry.CellSize * 0.46f, 0.060f, tfCol);
                AddFlatRing(st, CenterOf(tf.Op.Cell), 0.22f, 0.32f, 0.062f, tfCol, segments: 12);
            }

            hasGeometry = true;
        }

        if (!hasGeometry)
        {
            return;
        }

        ArrayMesh? mesh = st.Commit();
        if (mesh is null)
        {
            return;
        }

        _simulBlueprintMesh = new MeshInstance3D
        {
            Name = "SimulBlueprintPreview",
            Mesh = mesh,
            MaterialOverride = VertexUnshadedAlpha,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_simulBlueprintMesh);
    }

    private void EmitLineEffect(SurfaceTool st, SimulLineEffect line)
    {
        Color col = LineColorOf(line.Kind, line.Owner);
        if (line.Kind == SimulLineKind.ObeliskLeyline)
        {
            Vector3 p0 = CenterOf(line.Start) + new Vector3(0f, 0.22f, 0f);
            Vector3 p1 = CenterOf(line.End) + new Vector3(0f, 0.22f, 0f);
            float maxY = Math.Max(p0.Y, p1.Y) + 0.42f;
            const int arcSteps = 8;
            Vector3 prev = p0;
            for (int i = 1; i <= arcSteps; i++)
            {
                float t = (float)i / arcSteps;
                Vector3 cur = p0.Lerp(p1, t);
                cur.Y = Mathf.Lerp(p0.Y, p1.Y, t) + ((maxY - Math.Max(p0.Y, p1.Y)) * MathF.Sin(t * MathF.PI));
                AddRibbonSegment(st, prev, cur, 0.085f, col with { A = 0.88f });
                prev = cur;
            }

            return;
        }

        float lift = line.Kind switch
        {
            SimulLineKind.CrossfireCorridor => 0.14f,
            SimulLineKind.SpiritForest => 0.050f,
            SimulLineKind.BastionLine => 0.044f,
            _ => 0.040f,
        };
        float width = line.Kind == SimulLineKind.BastionLine ? 0.11f : 0.085f;
        Vector3 prevCenter = CenterOf(line.Cells[0]) + new Vector3(0f, lift, 0f);
        for (int i = 1; i < line.Cells.Length; i++)
        {
            Vector3 nextCenter = CenterOf(line.Cells[i]) + new Vector3(0f, lift, 0f);
            AddRibbonSegment(st, prevCenter, nextCenter, width, col with { A = 0.86f });
            prevCenter = nextCenter;
        }
    }

    private static Color LineColorOf(SimulLineKind kind, PlayerId owner)
    {
        Color faction = Visuals.FactionColorOf(owner);
        return kind switch
        {
            SimulLineKind.ShieldWall => faction.Lerp(new Color(0.92f, 0.72f, 0.26f), 0.48f),
            SimulLineKind.CrossfireCorridor => faction.Lerp(new Color(1.0f, 0.36f, 0.24f), 0.55f),
            SimulLineKind.BastionLine => faction.Lerp(new Color(0.84f, 0.86f, 0.92f), 0.45f),
            SimulLineKind.ObeliskLeyline => faction.Lerp(new Color(0.32f, 0.92f, 0.96f), 0.60f),
            SimulLineKind.SpiritForest => faction.Lerp(new Color(0.32f, 0.88f, 0.56f), 0.58f),
            _ => faction,
        };
    }

    private static Color ComboColorOf(SimulComboKind kind, PlayerId owner)
    {
        Color faction = Visuals.FactionColorOf(owner);
        return kind switch
        {
            SimulComboKind.BeaconBastion => faction.Lerp(new Color(1.0f, 0.52f, 0.24f), 0.50f),
            SimulComboKind.Ironwall => faction.Lerp(new Color(0.92f, 0.86f, 0.62f), 0.50f),
            SimulComboKind.ForestAmbush => faction.Lerp(new Color(0.42f, 0.90f, 0.52f), 0.50f),
            SimulComboKind.SpiritForest => faction.Lerp(new Color(0.34f, 0.92f, 0.72f), 0.55f),
            _ => faction,
        };
    }

    private static Color AuraColorOf(SimulAuraKind kind, PlayerId owner, float alpha)
    {
        Color tint = kind == SimulAuraKind.AstrolabeDomain
            ? new Color(0.68f, 0.54f, 0.98f)
            : new Color(0.34f, 0.84f, 0.48f);
        return Visuals.FactionColorOf(owner).Lerp(tint, 0.60f) with { A = alpha };
    }

    private static void AddGroundQuad(SurfaceTool st, Vector3 center, float half, float lift, Color color)
    {
        float y = center.Y + lift;
        Vector3 a = new(center.X - half, y, center.Z - half);
        Vector3 b = new(center.X + half, y, center.Z - half);
        Vector3 d = new(center.X + half, y, center.Z + half);
        Vector3 e = new(center.X - half, y, center.Z + half);
        AddQuad(st, a, b, d, e, color);
    }

    private static void AddCellOutline(SurfaceTool st, Vector3 center, float half, float lift, Color color)
    {
        float t = 0.055f;
        float y = center.Y + lift;
        Vector3 nw = new(center.X - half, y, center.Z - half);
        Vector3 ne = new(center.X + half, y, center.Z - half);
        Vector3 se = new(center.X + half, y, center.Z + half);
        Vector3 sw = new(center.X - half, y, center.Z + half);
        AddRibbonSegment(st, nw, ne, t, color);
        AddRibbonSegment(st, ne, se, t, color);
        AddRibbonSegment(st, se, sw, t, color);
        AddRibbonSegment(st, sw, nw, t, color);
    }

    private static void AddDashedRibbon(SurfaceTool st, Vector3 from, Vector3 to, float width, Color color, float dashLen, float gapLen)
    {
        float total = from.DistanceTo(to);
        if (total <= 0.001f)
        {
            return;
        }

        float step = dashLen + gapLen;
        for (float d = 0f; d < total; d += step)
        {
            float t0 = d / total;
            float t1 = Math.Min(total, d + dashLen) / total;
            AddRibbonSegment(st, from.Lerp(to, t0), from.Lerp(to, t1), width, color);
        }
    }

    private static void AddRibbonSegment(SurfaceTool st, Vector3 from, Vector3 to, float halfWidth, Color color)
    {
        Vector3 delta = to - from;
        Vector2 planar = new(delta.X, delta.Z);
        if (planar.LengthSquared() < 0.00001f)
        {
            return;
        }

        Vector2 side2 = new Vector2(-planar.Y, planar.X).Normalized() * halfWidth;
        Vector3 side = new(side2.X, 0f, side2.Y);
        AddQuad(st, from - side, to - side, to + side, from + side, color);
    }

    private static void AddFlatRing(SurfaceTool st, Vector3 center, float inner, float outer, float lift, Color color, int segments)
    {
        float y = center.Y + lift;
        for (int i = 0; i < segments; i++)
        {
            float a0 = Mathf.Tau * i / segments;
            float a1 = Mathf.Tau * (i + 1) / segments;
            Vector3 i0 = new(center.X + (Mathf.Cos(a0) * inner), y, center.Z + (Mathf.Sin(a0) * inner));
            Vector3 o0 = new(center.X + (Mathf.Cos(a0) * outer), y, center.Z + (Mathf.Sin(a0) * outer));
            Vector3 o1 = new(center.X + (Mathf.Cos(a1) * outer), y, center.Z + (Mathf.Sin(a1) * outer));
            Vector3 i1 = new(center.X + (Mathf.Cos(a1) * inner), y, center.Z + (Mathf.Sin(a1) * inner));
            AddQuad(st, i0, o0, o1, i1, color);
        }
    }

    private static void AddQuad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
    {
        foreach (Vector3 v in new[] { a, b, c, a, c, d })
        {
            st.SetColor(color);
            st.SetNormal(Vector3.Up);
            st.AddVertex(v);
        }
    }

    private static int FieldKey(SimulFieldOverlayView field)
    {
        int key = 17;
        foreach (SimulLineEffect l in field.Lines)
        {
            key = unchecked((key * 31) + ((int)l.Kind * 7) + (l.Owner.Value * 13) + (l.Start.X * 101) + (l.Start.Y * 313) + (l.End.X * 509) + (l.End.Y * 907));
        }

        foreach (SimulSanctuaryEffect s in field.Sanctuaries)
        {
            key = unchecked((key * 31) + (s.Owner.Value * 17) + (s.A.X * 37) + (s.A.Y * 73) + (s.B.X * 139) + (s.C.Y * 271));
        }

        foreach (SimulComboEffect c in field.Combos)
        {
            key = unchecked((key * 31) + ((int)c.Kind * 19) + (c.Primary.X * 43) + (c.Primary.Y * 89) + (c.Secondary.X * 167));
        }

        foreach (SimulAuraEffect a in field.Auras)
        {
            key = unchecked((key * 31) + ((int)a.Kind * 23) + (a.Owner.Value * 29) + a.Cells.Length + a.Anchors.Length);
        }

        return key;
    }

    private static int BlueprintKey(SimulBlueprintDiff diff)
    {
        int key = 23;
        foreach (SimulLineEffect l in diff.NewLines)
        {
            key = unchecked((key * 31) + ((int)l.Kind * 11) + (l.Start.X * 101) + (l.End.Y * 307));
        }

        foreach (SimulSanctuaryEffect s in diff.NewSanctuaries)
        {
            key = unchecked((key * 31) + (s.A.X * 41) + (s.B.Y * 97) + (s.C.X * 173));
        }

        foreach (SimulComboEffect c in diff.NewCombos)
        {
            key = unchecked((key * 31) + ((int)c.Kind * 13) + (c.Primary.X * 61) + (c.Secondary.Y * 131));
        }

        foreach (SimulAuraEffect a in diff.NewAuras)
        {
            key = unchecked((key * 31) + ((int)a.Kind * 17) + a.Cells.Length);
        }

        foreach (SimulTerraformOutcome tf in diff.ExpectedTerraforms)
        {
            key = unchecked((key * 31) + ((int)tf.Recipe * 19) + (tf.Op.Cell.X * 53) + (tf.Op.Edge.A.X * 193) + (tf.Op.Edge.B.Y * 257));
        }

        return key;
    }
}
