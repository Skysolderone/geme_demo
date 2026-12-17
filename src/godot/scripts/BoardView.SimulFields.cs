using System;
using Godot;
using Siege.Core.Board;
using Siege.Core.Simul;

namespace Siege.Godot;

/// <summary>
/// 新玩法动态地图场域层与悬停蓝图 3D 渲染（微缩实体道具 + 卡通绘本动效）：
/// 军械城防系（盾牌/城墙/铁桩/箭矢/火盆）、自然草木系（花草/藤叶）、秘法晶石浑天仪系（浮空晶石/星象环），
/// 悬停蓝图同步呈现虚线引导与对应半透明实体道具虚影。纯消费内核投影，绝不自行计算几何或规则。
/// </summary>
public sealed partial class BoardView
{
    private Node3D? _simulFieldRoot;
    private int _simulFieldKey;
    private Node3D? _simulBlueprintRoot;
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
        if (_simulFieldRoot is not null && GodotObject.IsInstanceValid(_simulFieldRoot) && key == _simulFieldKey && ActiveFieldPrimitivesShown == count)
        {
            return;
        }

        if (_simulFieldRoot is not null && GodotObject.IsInstanceValid(_simulFieldRoot))
        {
            _simulFieldRoot.QueueFree();
        }

        _simulFieldRoot = null;
        _simulFieldKey = key;
        ActiveFieldPrimitivesShown = count;
        if (count == 0)
        {
            return;
        }

        var anim = new SimulFieldAnimator { Name = "SimulActiveFields" };
        var arcaneBatch = new RichVfxBatch();
        BuildPersistentTabletopProps(anim, arcaneBatch, field);
        if (arcaneBatch.HasAny)
        {
            arcaneBatch.CommitInto(anim, "FieldArcane");
        }

        if (anim.GetChildCount() == 0)
        {
            anim.QueueFree();
            return;
        }

        _simulFieldRoot = anim;
        AddChild(_simulFieldRoot);
    }

    /// <summary>更新悬停与暂放产生的多子蓝图 3D 虚线与实体道具虚影预览叠层。</summary>
    public void SetSimulBlueprint(SimulBlueprintDiff diff)
    {
        ArgumentNullException.ThrowIfNull(diff);
        int count = diff.NewLines.Length + diff.NewSanctuaries.Length + diff.NewCombos.Length + diff.NewAuras.Length + diff.ExpectedTerraforms.Length;
        int key = BlueprintKey(diff);
        if (_simulBlueprintRoot is not null && GodotObject.IsInstanceValid(_simulBlueprintRoot) && key == _simulBlueprintKey && BlueprintItemsShown == count)
        {
            return;
        }

        if (_simulBlueprintRoot is not null && GodotObject.IsInstanceValid(_simulBlueprintRoot))
        {
            _simulBlueprintRoot.QueueFree();
        }

        _simulBlueprintRoot = null;
        _simulBlueprintKey = key;
        BlueprintItemsShown = count;
        if (count == 0)
        {
            return;
        }

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        bool hasDash = false;

        foreach (SimulLineEffect line in diff.NewLines)
        {
            Color col = LineColorOf(line.Kind, line.Owner).Lerp(Colors.White, 0.30f) with { A = 0.88f };
            AddDashedRibbon(st, CenterOf(line.Start) + new Vector3(0f, 0.16f, 0f), CenterOf(line.End) + new Vector3(0f, 0.16f, 0f), 0.055f, col, 0.28f, 0.20f);
            hasDash = true;
        }

        foreach (SimulSanctuaryEffect s in diff.NewSanctuaries)
        {
            Color col = new(1f, 0.88f, 0.38f, 0.90f);
            Vector3 va = CenterOf(s.A);
            Vector3 vb = CenterOf(s.B);
            Vector3 vc = CenterOf(s.C);
            float y = Math.Max(va.Y, Math.Max(vb.Y, vc.Y)) + 0.18f;
            Vector3 pa = new(va.X, y, va.Z);
            Vector3 pb = new(vb.X, y, vb.Z);
            Vector3 pc = new(vc.X, y, vc.Z);
            AddDashedRibbon(st, pa, pb, 0.06f, col, 0.28f, 0.20f);
            AddDashedRibbon(st, pb, pc, 0.06f, col, 0.28f, 0.20f);
            AddDashedRibbon(st, pc, pa, 0.06f, col, 0.28f, 0.20f);
            hasDash = true;
        }

        foreach (SimulComboEffect combo in diff.NewCombos)
        {
            Color col = ComboColorOf(combo.Kind, combo.Owner).Lerp(Colors.White, 0.35f) with { A = 0.90f };
            AddDashedRibbon(st, CenterOf(combo.Primary) + new Vector3(0f, 0.16f, 0f), CenterOf(combo.Secondary) + new Vector3(0f, 0.16f, 0f), 0.052f, col, 0.20f, 0.15f);
            hasDash = true;
        }

        foreach (SimulAuraEffect aura in diff.NewAuras)
        {
            Color col = AuraColorOf(aura.Kind, aura.Owner, alpha: 0.72f);
            foreach (Coord cell in aura.Cells)
            {
                AddCellOutline(st, CenterOf(cell), BoardGeometry.CellSize * 0.42f, 0.036f, col);
                hasDash = true;
            }
        }

        foreach (SimulTerraformOutcome tf in diff.ExpectedTerraforms)
        {
            Color tfCol = TerraformBlueprintColorOf(tf.Recipe);
            Vector3 target = TerraformTargetWorld(tf.Op);
            foreach (Coord anchor in tf.Anchors)
            {
                AddDashedRibbon(
                    st,
                    CenterOf(anchor) + new Vector3(0f, 0.14f, 0f),
                    target + new Vector3(0f, 0.14f, 0f),
                    0.045f,
                    tfCol with { A = 0.65f },
                    0.18f,
                    0.14f);
                hasDash = true;
            }
        }

        var root = new Node3D { Name = "SimulBlueprintPreview" };
        if (hasDash)
        {
            ArrayMesh? dashMesh = st.Commit();
            if (dashMesh is not null)
            {
                root.AddChild(new MeshInstance3D
                {
                    Name = "BlueprintDashes",
                    Mesh = dashMesh,
                    MaterialOverride = VertexUnshadedAlpha,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                });
            }
        }

        BuildBlueprintGhostProps(root, diff);

        if (root.GetChildCount() == 0)
        {
            root.QueueFree();
            return;
        }

        _simulBlueprintRoot = root;
        AddChild(_simulBlueprintRoot);
    }

    // ---------- 配色与辅助 ----------

    private static Color LineColorOf(SimulLineKind kind, PlayerId owner)
    {
        Color faction = Visuals.FactionColorOf(owner);
        return kind switch
        {
            SimulLineKind.ShieldWall => faction.Lerp(new Color(0.96f, 0.72f, 0.20f), 0.50f),
            SimulLineKind.CrossfireCorridor => faction.Lerp(new Color(1.0f, 0.28f, 0.16f), 0.62f),
            SimulLineKind.BastionLine => faction.Lerp(new Color(0.84f, 0.88f, 0.96f), 0.50f),
            SimulLineKind.ObeliskLeyline => faction.Lerp(new Color(0.22f, 0.90f, 0.98f), 0.65f),
            SimulLineKind.SpiritForest => faction.Lerp(new Color(0.24f, 0.90f, 0.52f), 0.65f),
            _ => faction,
        };
    }

    private static Color ComboColorOf(SimulComboKind kind, PlayerId owner)
    {
        Color faction = Visuals.FactionColorOf(owner);
        return kind switch
        {
            SimulComboKind.BeaconBastion => faction.Lerp(new Color(1.0f, 0.46f, 0.16f), 0.62f),
            SimulComboKind.Ironwall => faction.Lerp(new Color(0.94f, 0.82f, 0.46f), 0.55f),
            SimulComboKind.ForestAmbush => faction.Lerp(new Color(0.32f, 0.92f, 0.46f), 0.60f),
            SimulComboKind.SpiritForest => faction.Lerp(new Color(0.24f, 0.92f, 0.68f), 0.62f),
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

    private static Color TerraformBlueprintColorOf(SimulTerraformRecipe recipe) => recipe switch
    {
        SimulTerraformRecipe.DualBuilderBridge => new(0.45f, 0.92f, 0.98f, 0.95f),
        SimulTerraformRecipe.DualBuilderRoad => new(0.98f, 0.78f, 0.30f, 0.95f),
        SimulTerraformRecipe.TripleBuilderRaise => new(0.96f, 0.70f, 0.22f, 0.95f),
        SimulTerraformRecipe.StoneworkFence => new(0.90f, 0.90f, 0.72f, 0.95f),
        SimulTerraformRecipe.BreachDemolishBridge or SimulTerraformRecipe.BreachRaiseCliff => new(1.0f, 0.44f, 0.20f, 0.95f),
        SimulTerraformRecipe.DualMagmaForge => new(1.0f, 0.34f, 0.16f, 0.95f),
        _ => new(1f, 0.78f, 0.26f, 0.95f),
    };

    private static void AddCellOutline(SurfaceTool st, Vector3 center, float half, float lift, Color color)
    {
        float t = 0.045f;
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
            key = unchecked((key * 31) + (s.Owner.Value * 17) + (s.A.X * 37) + (s.A.Y * 73) + (s.B.X * 139) + (s.B.Y * 197) + (s.C.X * 241) + (s.C.Y * 271));
        }

        foreach (SimulComboEffect c in field.Combos)
        {
            key = unchecked((key * 31) + ((int)c.Kind * 19) + (c.Owner.Value * 23) + (c.Primary.X * 43) + (c.Primary.Y * 89) + (c.Secondary.X * 167) + (c.Secondary.Y * 233));
        }

        foreach (SimulAuraEffect a in field.Auras)
        {
            key = unchecked((key * 31) + ((int)a.Kind * 23) + (a.Owner.Value * 29) + a.Cells.Length + a.Anchors.Length);
            foreach (Coord anchor in a.Anchors)
            {
                key = unchecked((key * 31) + (anchor.X * 353) + (anchor.Y * 617));
            }
        }

        return key;
    }

    private static int BlueprintKey(SimulBlueprintDiff diff)
    {
        int key = 23;
        foreach (SimulLineEffect l in diff.NewLines)
        {
            key = unchecked((key * 31) + ((int)l.Kind * 11) + (l.Start.X * 101) + (l.Start.Y * 151) + (l.End.X * 211) + (l.End.Y * 307));
        }

        foreach (SimulSanctuaryEffect s in diff.NewSanctuaries)
        {
            key = unchecked((key * 31) + (s.A.X * 41) + (s.A.Y * 67) + (s.B.X * 83) + (s.B.Y * 97) + (s.C.X * 173) + (s.C.Y * 199));
        }

        foreach (SimulComboEffect c in diff.NewCombos)
        {
            key = unchecked((key * 31) + ((int)c.Kind * 13) + (c.Primary.X * 61) + (c.Primary.Y * 79) + (c.Secondary.X * 103) + (c.Secondary.Y * 131));
        }

        foreach (SimulAuraEffect a in diff.NewAuras)
        {
            key = unchecked((key * 31) + ((int)a.Kind * 17) + a.Cells.Length);
            foreach (Coord anchor in a.Anchors)
            {
                key = unchecked((key * 31) + (anchor.X * 277) + (anchor.Y * 389));
            }
        }

        foreach (SimulTerraformOutcome tf in diff.ExpectedTerraforms)
        {
            key = unchecked((key * 31) + ((int)tf.Recipe * 19) + (tf.Op.Cell.X * 53) + (tf.Op.Cell.Y * 71) + (tf.Op.Edge.A.X * 193) + (tf.Op.Edge.B.Y * 257));
            foreach (Coord anchor in tf.Anchors)
            {
                key = unchecked((key * 31) + (anchor.X * 127) + (anchor.Y * 263));
            }
        }

        return key;
    }
}
