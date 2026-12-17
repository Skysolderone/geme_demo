using System;
using System.Collections.Generic;
using Godot;
using Siege.Core.Board;
using Siege.Core.Simul;
using Siege.Presentation.Show;

namespace Siege.Godot;

/// <summary>
/// 新玩法微缩实体道具与卡通绘本动效系统（4 套材质家族：中世纪军械城防 / 卡通工地烟尘 / 自然草木灵境 / 秘法晶石浑天仪）：
/// 全采用 <see cref="Visuals.ToonTerrain"/> 三阶卡通着色 + <see cref="MarkerArt.InkHull"/> 暖墨描边，
/// 与 Q 版棋子和手绘浮空岛美术风格完全同源，绝不掺杂科幻全息光环。
/// </summary>
public sealed partial class BoardView
{
    private static readonly Color PropWoodDark = Color.Color8(116, 76, 48);
    private static readonly Color PropWoodWarm = Color.Color8(188, 136, 78);
    private static readonly Color PropStoneLight = Color.Color8(214, 208, 196);
    private static readonly Color PropStoneTrim = Color.Color8(148, 142, 136);
    private static readonly Color PropIron = Color.Color8(76, 82, 96);
    private static readonly Color PropBrass = Color.Color8(238, 190, 72);
    private static readonly Color PropFlameRed = Color.Color8(238, 72, 34);
    private static readonly Color PropFlameOrange = Color.Color8(255, 148, 36);
    private static readonly Color PropFlameYellow = Color.Color8(255, 228, 96);
    private static readonly Color PropSmoke = Color.Color8(234, 232, 228);
    private static readonly Color PropSmokeDark = Color.Color8(116, 110, 120);
    private static readonly Color PropDust = Color.Color8(214, 194, 162);
    private static readonly Color PropVine = Color.Color8(72, 174, 88);
    private static readonly Color PropLeaf = Color.Color8(124, 214, 96);
    private static readonly Color PropFlowerGold = Color.Color8(255, 222, 88);
    private static readonly Color PropFlowerPink = Color.Color8(255, 164, 184);
    private static readonly Color PropCrystalCyan = Color.Color8(82, 226, 246);
    private static readonly Color PropCrystalViolet = Color.Color8(184, 122, 255);
    private static readonly Color PropMagma = Color.Color8(255, 92, 28);
    private static readonly Color PropWaterFoam = Color.Color8(218, 248, 255);

    private static readonly Dictionary<(uint Argb, bool Spec, uint EmitArgb, int EmitPermille, bool Wind), ShaderMaterial> ToonPropMatCache = [];
    private static readonly Dictionary<uint, StandardMaterial3D> GhostPropMatCache = [];

    /// <summary>常驻微缩道具轻量动画驱动器（挂载为 <c>_simulFieldRoot</c>，随场域重建/销毁自动释放）。</summary>
    private sealed partial class SimulFieldAnimator : Node3D
    {
        private readonly record struct ArrowFlight(Node3D Node, Vector3 From, Vector3 To, float ArcHeight, float Duration, float Phase);
        private readonly record struct FlamePulse(Node3D Node, Vector3 BasePos, float BaseScale, float Speed, float Phase);
        private readonly record struct SmokeRise(Node3D Node, Vector3 BasePos, float RiseHeight, float BaseScale, float Duration, float Phase);
        private readonly record struct SpinBob(Node3D Node, Vector3 BasePos, Vector3 SpinDegPerSec, float BobAmp, float BobSpeed, float Phase);

        private readonly List<ArrowFlight> _arrows = [];
        private readonly List<FlamePulse> _flames = [];
        private readonly List<SmokeRise> _smokes = [];
        private readonly List<SpinBob> _spins = [];
        private float _time;

        public void AddArrow(Node3D node, Vector3 from, Vector3 to, float arcHeight, float duration, float phase) =>
            _arrows.Add(new ArrowFlight(node, from, to, arcHeight, duration, phase));

        public void AddFlame(Node3D node, Vector3 basePos, float baseScale, float speed, float phase) =>
            _flames.Add(new FlamePulse(node, basePos, baseScale, speed, phase));

        public void AddSmoke(Node3D node, Vector3 basePos, float riseHeight, float baseScale, float duration, float phase) =>
            _smokes.Add(new SmokeRise(node, basePos, riseHeight, baseScale, duration, phase));

        public void AddSpin(Node3D node, Vector3 basePos, Vector3 spinDegPerSec, float bobAmp, float bobSpeed, float phase) =>
            _spins.Add(new SpinBob(node, basePos, spinDegPerSec, bobAmp, bobSpeed, phase));

        public override void _Process(double delta)
        {
            _time += (float)delta;

            foreach (ArrowFlight a in _arrows)
            {
                if (!GodotObject.IsInstanceValid(a.Node))
                {
                    continue;
                }

                float t = ((_time + a.Phase) % a.Duration) / a.Duration;
                if (t < 0f) t += 1f;
                Vector3 pos = ParabolicArc(a.From, a.To, a.ArcHeight, t);
                Vector3 nextPos = ParabolicArc(a.From, a.To, a.ArcHeight, Math.Min(1f, t + 0.02f));
                a.Node.Position = pos;
                a.Node.Rotation = AimRotationFor(nextPos - pos);
            }

            foreach (FlamePulse f in _flames)
            {
                if (!GodotObject.IsInstanceValid(f.Node))
                {
                    continue;
                }

                float wave = MathF.Sin((_time * f.Speed) + f.Phase);
                float bob = MathF.Cos((_time * f.Speed * 1.3f) + f.Phase) * 0.018f;
                f.Node.Position = f.BasePos + new Vector3(0f, bob, 0f);
                float s = f.BaseScale * (1f + (0.16f * wave));
                f.Node.Scale = new Vector3(s, s * (1.05f + (0.18f * wave)), s);
            }

            foreach (SmokeRise sm in _smokes)
            {
                if (!GodotObject.IsInstanceValid(sm.Node))
                {
                    continue;
                }

                float t = ((_time + sm.Phase) % sm.Duration) / sm.Duration;
                if (t < 0f) t += 1f;
                float swayX = MathF.Sin((t * Mathf.Tau) + sm.Phase) * 0.06f;
                float swayZ = MathF.Cos((t * Mathf.Tau * 0.7f) + sm.Phase) * 0.05f;
                sm.Node.Position = sm.BasePos + new Vector3(swayX, t * sm.RiseHeight, swayZ);
                float sc = sm.BaseScale * (t < 0.2f ? t / 0.2f : t > 0.75f ? (1f - t) / 0.25f : 1f + (0.25f * t));
                sc = Math.Max(0.01f, sc);
                sm.Node.Scale = new Vector3(sc, sc, sc);
            }

            foreach (SpinBob sp in _spins)
            {
                if (!GodotObject.IsInstanceValid(sp.Node))
                {
                    continue;
                }

                float bob = MathF.Sin((_time * sp.BobSpeed) + sp.Phase) * sp.BobAmp;
                sp.Node.Position = sp.BasePos + new Vector3(0f, bob, 0f);
                sp.Node.RotationDegrees += sp.SpinDegPerSec * (float)delta;
            }
        }
    }

    private static Vector3 ParabolicArc(Vector3 from, Vector3 to, float arcHeight, float t)
    {
        Vector3 p = from.Lerp(to, t);
        p.Y += MathF.Sin(t * MathF.PI) * arcHeight;
        return p;
    }

    private static Vector3 AimRotationFor(Vector3 dir)
    {
        if (dir.LengthSquared() < 0.000001f)
        {
            return Vector3.Zero;
        }

        float horiz = MathF.Sqrt((dir.X * dir.X) + (dir.Z * dir.Z));
        float yaw = MathF.Atan2(dir.X, dir.Z);
        float pitch = -MathF.Atan2(dir.Y, Math.Max(0.0001f, horiz));
        return new Vector3(pitch, yaw, 0f);
    }

    private static ShaderMaterial ToonPropMat(
        Color col,
        bool specular = false,
        Color? emit = null,
        float emitEnergy = 0f,
        bool wind = false)
    {
        Color e = emit ?? Colors.Black;
        int ep = (int)MathF.Round(emitEnergy * 100f);
        var key = (col.ToArgb32(), specular, e.ToArgb32(), ep, wind);
        if (ToonPropMatCache.TryGetValue(key, out ShaderMaterial? cached))
        {
            return cached;
        }

        ShaderMaterial mat = Visuals.ToonTerrain(col, specular, emit, emitEnergy);
        mat.SetShaderParameter("u_wind", wind ? 0.010f : 0f);
        ToonPropMatCache[key] = mat;
        return mat;
    }

    private static StandardMaterial3D GhostPropMat(Color col)
    {
        uint key = col.ToArgb32();
        if (GhostPropMatCache.TryGetValue(key, out StandardMaterial3D? cached))
        {
            return cached;
        }

        var mat = new StandardMaterial3D
        {
            AlbedoColor = col with { A = 0.56f },
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            EmissionEnabled = true,
            Emission = col,
            EmissionEnergyMultiplier = 0.35f,
        };
        GhostPropMatCache[key] = mat;
        return mat;
    }

    private static MeshInstance3D AddInkedBox(
        Node3D parent,
        Vector3 size,
        Material mat,
        Vector3 pos,
        Vector3 rotDeg = default,
        bool outline = true)
    {
        var body = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size },
            MaterialOverride = mat,
            Position = pos,
            RotationDegrees = rotDeg,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        parent.AddChild(body);
        if (outline)
        {
            parent.AddChild(MarkerArt.HullOf(new BoxMesh { Size = size + (Vector3.One * (2f * MarkerArt.Hull)) }, pos, rotDeg));
        }

        return body;
    }

    private static MeshInstance3D AddInkedCylinder(
        Node3D parent,
        float topR,
        float botR,
        float height,
        Material mat,
        Vector3 pos,
        Vector3 rotDeg = default,
        int segments = 8,
        bool outline = true)
    {
        var body = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = topR, BottomRadius = botR, Height = height, RadialSegments = segments },
            MaterialOverride = mat,
            Position = pos,
            RotationDegrees = rotDeg,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        parent.AddChild(body);
        if (outline)
        {
            parent.AddChild(MarkerArt.HullOf(new CylinderMesh
            {
                TopRadius = topR + MarkerArt.Hull,
                BottomRadius = botR + MarkerArt.Hull,
                Height = height + (2f * MarkerArt.Hull),
                RadialSegments = segments,
            }, pos, rotDeg));
        }

        return body;
    }

    private static MeshInstance3D AddInkedSphere(
        Node3D parent,
        float radius,
        Material mat,
        Vector3 pos,
        Vector3 scale = default,
        bool outline = true)
    {
        Vector3 s = scale == default ? Vector3.One : scale;
        var body = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = radius, Height = radius * 2f, RadialSegments = 8, Rings = 5 },
            MaterialOverride = mat,
            Position = pos,
            Scale = s,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        parent.AddChild(body);
        if (outline)
        {
            float hr = radius + MarkerArt.Hull;
            MeshInstance3D hull = MarkerArt.HullOf(new SphereMesh { Radius = hr, Height = hr * 2f, RadialSegments = 8, Rings = 5 }, pos);
            hull.Scale = s;
            parent.AddChild(hull);
        }

        return body;
    }

    private static MeshInstance3D AddInkedTorus(
        Node3D parent,
        float innerR,
        float outerR,
        Material mat,
        Vector3 pos,
        Vector3 rotDeg = default,
        bool outline = true)
    {
        var body = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = innerR, OuterRadius = outerR, Rings = 18, RingSegments = 8 },
            MaterialOverride = mat,
            Position = pos,
            RotationDegrees = rotDeg,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        parent.AddChild(body);
        if (outline)
        {
            parent.AddChild(MarkerArt.HullOf(new TorusMesh
            {
                InnerRadius = Math.Max(0.02f, innerR - MarkerArt.Hull),
                OuterRadius = outerR + MarkerArt.Hull,
                Rings = 18,
                RingSegments = 8,
            }, pos, rotDeg));
        }

        return body;
    }

    private static void AddCartoonPuffCluster(
        Node3D parent,
        Vector3 origin,
        int count,
        float spread,
        float riseY,
        float radius,
        Material mat,
        float progress,
        float seed,
        bool outline = true)
    {
        float lifeScale = progress < 0.25f ? progress / 0.25f : Math.Max(0f, 1f - ((progress - 0.25f) / 0.75f));
        if (lifeScale <= 0.02f)
        {
            return;
        }

        for (int i = 0; i < count; i++)
        {
            float a = seed + (Mathf.Tau * i / count);
            float r = spread * (0.25f + (0.75f * progress));
            float y = 0.08f + (riseY * progress) + ((i % 2) * 0.06f);
            Vector3 p = origin + new Vector3(MathF.Cos(a) * r, y, MathF.Sin(a) * r);
            float rad = radius * lifeScale * (0.80f + (0.35f * ((i + 1) % 2)));
            AddInkedSphere(parent, rad, mat, p, outline: outline);
        }
    }

    private static Node3D BuildMiniArrow(Color factionColor, bool flaming, bool ghost = false)
    {
        var root = new Node3D();
        Material shaftMat = ghost ? GhostPropMat(factionColor) : ToonPropMat(PropWoodWarm);
        Material headMat = ghost ? GhostPropMat(factionColor) : flaming
            ? ToonPropMat(PropFlameOrange, emit: PropFlameYellow, emitEnergy: 0.9f)
            : ToonPropMat(PropIron, specular: true);
        Material fletchMat = ghost ? GhostPropMat(factionColor) : ToonPropMat(factionColor);

        // 箭杆沿 +Z，箭头在 +Z 前端
        AddInkedBox(root, new Vector3(0.028f, 0.028f, 0.30f), shaftMat, new Vector3(0f, 0f, 0f), outline: !ghost);
        AddInkedCylinder(root, 0.004f, 0.045f, 0.095f, headMat, new Vector3(0f, 0f, 0.175f), new Vector3(90f, 0f, 0f), segments: 4, outline: !ghost);
        AddInkedBox(root, new Vector3(0.095f, 0.014f, 0.07f), fletchMat, new Vector3(0f, 0f, -0.12f), new Vector3(0f, 0f, 45f), outline: !ghost);
        AddInkedBox(root, new Vector3(0.095f, 0.014f, 0.07f), fletchMat, new Vector3(0f, 0f, -0.12f), new Vector3(0f, 0f, -45f), outline: !ghost);
        if (flaming && !ghost)
        {
            AddInkedSphere(root, 0.042f, ToonPropMat(PropFlameYellow, emit: PropFlameOrange, emitEnergy: 1.1f), new Vector3(0f, 0f, 0.17f), outline: false);
        }

        return root;
    }

    private static Node3D BuildMiniShield(Color factionColor, bool ghost = false)
    {
        var root = new Node3D();
        Material woodMat = ghost ? GhostPropMat(factionColor) : ToonPropMat(PropWoodDark);
        Material faceMat = ghost ? GhostPropMat(factionColor) : ToonPropMat(factionColor, specular: true);
        Material brassMat = ghost ? GhostPropMat(factionColor) : ToonPropMat(PropBrass, specular: true);

        // 实木背板 + 阵营盾面 + 黄铜盾脐 + 交叉木拒马
        AddInkedBox(root, new Vector3(0.28f, 0.32f, 0.045f), woodMat, new Vector3(0f, 0.17f, 0f), new Vector3(-12f, 0f, 0f), outline: !ghost);
        AddInkedBox(root, new Vector3(0.22f, 0.25f, 0.030f), faceMat, new Vector3(0f, 0.17f, 0.025f), new Vector3(-12f, 0f, 0f), outline: false);
        AddInkedCylinder(root, 0.032f, 0.048f, 0.035f, brassMat, new Vector3(0f, 0.18f, 0.048f), new Vector3(78f, 0f, 0f), segments: 6, outline: false);
        AddInkedBox(root, new Vector3(0.032f, 0.26f, 0.032f), woodMat, new Vector3(-0.10f, 0.12f, -0.05f), new Vector3(24f, 0f, 18f), outline: !ghost);
        AddInkedBox(root, new Vector3(0.032f, 0.26f, 0.032f), woodMat, new Vector3(0.10f, 0.12f, -0.05f), new Vector3(24f, 0f, -18f), outline: !ghost);
        return root;
    }

    private static (Vector3 Forward, Vector3 Side, float YawDeg) CorridorBasis(Vector3 start, Vector3 end)
    {
        Vector3 delta = end - start;
        Vector2 planar = new(delta.X, delta.Z);
        if (planar.LengthSquared() < 0.0001f)
        {
            return (Vector3.Forward, Vector3.Right, 0f);
        }

        planar = planar.Normalized();
        Vector3 fwd = new(planar.X, 0f, planar.Y);
        Vector3 side = new(-planar.Y, 0f, planar.X);
        float yawDeg = Mathf.RadToDeg(MathF.Atan2(fwd.X, fwd.Z));
        return (fwd, side, yawDeg);
    }

    // ---------- 家族 1–4 常驻实体微缩道具搭建 ----------

    private void BuildPersistentTabletopProps(SimulFieldAnimator anim, RichVfxBatch arcaneBatch, SimulFieldOverlayView field)
    {
        foreach (SimulLineEffect line in field.Lines)
        {
            switch (line.Kind)
            {
                case SimulLineKind.ShieldWall:
                    BuildShieldWallProps(anim, line);
                    break;
                case SimulLineKind.CrossfireCorridor:
                    BuildCrossfireCorridorProps(anim, line);
                    break;
                case SimulLineKind.BastionLine:
                    BuildBastionLineProps(anim, line);
                    break;
                case SimulLineKind.ObeliskLeyline:
                    BuildObeliskLeylineProps(anim, arcaneBatch, line);
                    break;
                case SimulLineKind.SpiritForest:
                    BuildSpiritForestProps(anim, arcaneBatch, line);
                    break;
            }
        }

        foreach (SimulSanctuaryEffect s in field.Sanctuaries)
        {
            BuildSanctuaryProps(anim, arcaneBatch, s);
        }

        foreach (SimulComboEffect combo in field.Combos)
        {
            switch (combo.Kind)
            {
                case SimulComboKind.BeaconBastion:
                    BuildBeaconBastionProps(anim, combo);
                    break;
                case SimulComboKind.Ironwall:
                    BuildIronwallProps(anim, combo);
                    break;
                case SimulComboKind.ForestAmbush:
                    BuildForestAmbushProps(anim, arcaneBatch, combo);
                    break;
                case SimulComboKind.SpiritForest:
                    BuildSpiritComboProps(anim, arcaneBatch, combo);
                    break;
            }
        }

        foreach (SimulAuraEffect aura in field.Auras)
        {
            if (aura.Kind == SimulAuraKind.VerdantGrove)
            {
                BuildVerdantGroveProps(anim, arcaneBatch, aura);
            }
            else
            {
                BuildAstrolabeDomainProps(anim, arcaneBatch, aura);
            }
        }
    }

    private void BuildShieldWallProps(SimulFieldAnimator anim, SimulLineEffect line)
    {
        Color faction = Visuals.FactionColorOf(line.Owner);
        Vector3 startPos = CenterOf(line.Start);
        Vector3 endPos = CenterOf(line.End);
        (Vector3 fwd, Vector3 side, float yawDeg) = CorridorBasis(startPos, endPos);

        // 沿线贴地铺设粗木横梁与黄铜铆钉，将两盾卫连成一线
        float dist = startPos.DistanceTo(endPos);
        Vector3 mid = ((startPos + endPos) * 0.5f) + new Vector3(0f, 0.03f, 0f);
        AddInkedBox(anim, new Vector3(0.08f, 0.045f, Math.Max(0.2f, dist - 0.35f)), ToonPropMat(PropWoodDark), mid, new Vector3(0f, yawDeg, 0f));

        foreach (Coord inner in line.InnerCells)
        {
            Vector3 c = CenterOf(inner);
            foreach (float dirSign in new[] { -1f, 1f })
            {
                Node3D shield = BuildMiniShield(faction);
                shield.Position = c + (side * (dirSign * 0.14f)) + (fwd * (dirSign * 0.06f));
                shield.RotationDegrees = new Vector3(0f, yawDeg + (dirSign > 0f ? 90f : -90f), 0f);
                anim.AddChild(shield);
            }
        }
    }

    private void BuildBastionLineProps(SimulFieldAnimator anim, SimulLineEffect line)
    {
        Color faction = Visuals.FactionColorOf(line.Owner);
        Vector3 startPos = CenterOf(line.Start);
        Vector3 endPos = CenterOf(line.End);
        (_, Vector3 side, float yawDeg) = CorridorBasis(startPos, endPos);
        Material stoneMat = ToonPropMat(PropStoneLight);
        Material trimMat = ToonPropMat(PropStoneTrim);
        Material flagMat = ToonPropMat(faction);

        foreach (Coord inner in line.InnerCells)
        {
            Vector3 c = CenterOf(inner);
            AddInkedBox(anim, new Vector3(0.76f, 0.036f, 0.76f), trimMat, c + new Vector3(0f, 0.018f, 0f), outline: false);

            foreach (float sideSign in new[] { -1f, 1f })
            {
                Vector3 wallPos = c + (side * (sideSign * 0.38f));
                AddInkedBox(anim, new Vector3(0.11f, 0.16f, 0.86f), stoneMat, wallPos + new Vector3(0f, 0.08f, 0f), new Vector3(0f, yawDeg, 0f));
                // 城垛齿与阵营小三角旗
                for (int m = -1; m <= 1; m += 2)
                {
                    Vector3 merlonPos = wallPos + (CorridorBasis(startPos, endPos).Forward * (m * 0.22f)) + new Vector3(0f, 0.20f, 0f);
                    AddInkedBox(anim, new Vector3(0.12f, 0.08f, 0.16f), stoneMat, merlonPos, new Vector3(0f, yawDeg, 0f));
                }

                AddInkedCylinder(anim, 0.014f, 0.014f, 0.18f, ToonPropMat(PropWoodDark), wallPos + new Vector3(0f, 0.23f, 0f), segments: 5, outline: false);
                AddInkedBox(anim, new Vector3(0.015f, 0.065f, 0.11f), flagMat, wallPos + new Vector3(0f, 0.29f, 0f) + (CorridorBasis(startPos, endPos).Forward * 0.055f), new Vector3(0f, yawDeg, 0f), outline: false);
            }
        }
    }

    private void BuildIronwallProps(SimulFieldAnimator anim, SimulComboEffect combo)
    {
        Vector3 p0 = CenterOf(combo.Primary);
        Vector3 p1 = CenterOf(combo.Secondary);
        Material ironMat = ToonPropMat(PropIron, specular: true);
        Material brassMat = ToonPropMat(PropBrass, specular: true);

        // 盾卫与要塞之间的自然垂坠铁链（5 节）
        for (int i = 1; i <= 5; i++)
        {
            float t = i / 6f;
            Vector3 linkPos = p0.Lerp(p1, t) + new Vector3(0f, 0.28f - (MathF.Sin(t * MathF.PI) * 0.11f), 0f);
            AddInkedSphere(anim, 0.042f, ironMat, linkPos);
        }

        // 受保护格四角打入锻铁护桩 + 黄铜铆钉帽
        foreach (Coord cell in combo.Cells)
        {
            Vector3 cc = CenterOf(cell);
            foreach ((float ox, float oz) in new[] { (-0.37f, -0.37f), (0.37f, -0.37f), (0.37f, 0.37f), (-0.37f, 0.37f) })
            {
                Vector3 corner = cc + new Vector3(ox, 0f, oz);
                AddInkedCylinder(anim, 0.055f, 0.068f, 0.16f, ironMat, corner + new Vector3(0f, 0.08f, 0f), segments: 6);
                AddInkedSphere(anim, 0.040f, brassMat, corner + new Vector3(0f, 0.165f, 0f), outline: false);
            }

            // 低矮锻铁护角边条
            AddInkedBox(anim, new Vector3(0.74f, 0.028f, 0.042f), ironMat, cc + new Vector3(0f, 0.024f, -0.37f), outline: false);
            AddInkedBox(anim, new Vector3(0.74f, 0.028f, 0.042f), ironMat, cc + new Vector3(0f, 0.024f, 0.37f), outline: false);
            AddInkedBox(anim, new Vector3(0.042f, 0.028f, 0.74f), ironMat, cc + new Vector3(-0.37f, 0.024f, 0f), outline: false);
            AddInkedBox(anim, new Vector3(0.042f, 0.028f, 0.74f), ironMat, cc + new Vector3(0.37f, 0.024f, 0f), outline: false);
        }
    }

    private void BuildCrossfireCorridorProps(SimulFieldAnimator anim, SimulLineEffect line)
    {
        Color faction = Visuals.FactionColorOf(line.Owner);
        Vector3 startPos = CenterOf(line.Start);
        Vector3 endPos = CenterOf(line.End);
        float seed = PhaseSeed(line.Start, 4);

        // 两哨塔之间往返飞掠 2 支带火尾的实体 Q 版箭矢
        Node3D arrowA = BuildMiniArrow(faction, flaming: true);
        anim.AddChild(arrowA);
        anim.AddArrow(arrowA, startPos + new Vector3(0f, 0.38f, 0f), endPos + new Vector3(0f, 0.38f, 0f), 0.38f, 1.35f, seed);

        Node3D arrowB = BuildMiniArrow(faction, flaming: true);
        anim.AddChild(arrowB);
        anim.AddArrow(arrowB, endPos + new Vector3(0f, 0.38f, 0f), startPos + new Vector3(0f, 0.38f, 0f), 0.38f, 1.35f, seed + 0.68f);

        Material scorchMat = ToonPropMat(Color.Color8(66, 56, 54));
        Material flagMat = ToonPropMat(PropFlameRed);
        foreach (Coord inner in line.InnerCells)
        {
            Vector3 c = CenterOf(inner);
            float iSeed = PhaseSeed(inner, 7);
            // 焦痕圆盘 + 斜插箭矢 + 红旗警戒桩
            AddInkedCylinder(anim, 0.22f, 0.24f, 0.018f, scorchMat, c + new Vector3(0f, 0.012f, 0f), segments: 8, outline: false);
            for (int k = 0; k < 2; k++)
            {
                Node3D stuck = BuildMiniArrow(faction, flaming: false);
                stuck.Position = c + new Vector3((k == 0 ? -0.14f : 0.14f), 0.10f, (k == 0 ? 0.10f : -0.12f));
                stuck.RotationDegrees = new Vector3(56f + (k * 8f), (iSeed * 57f) + (k * 120f), 0f);
                anim.AddChild(stuck);
            }

            Vector3 flagPos = c + new Vector3(0.32f, 0f, -0.32f);
            AddInkedCylinder(anim, 0.016f, 0.018f, 0.22f, ToonPropMat(PropWoodDark), flagPos + new Vector3(0f, 0.11f, 0f), segments: 5);
            AddInkedBox(anim, new Vector3(0.11f, 0.065f, 0.016f), flagMat, flagPos + new Vector3(0.055f, 0.19f, 0f), outline: false);
        }
    }

    private void BuildBeaconBastionProps(SimulFieldAnimator anim, SimulComboEffect combo)
    {
        Vector3 bastionPos = CenterOf(combo.Primary);
        Vector3 towerPos = CenterOf(combo.Secondary);
        float seed = PhaseSeed(combo.Primary, 13);
        Material ironMat = ToonPropMat(PropIron, specular: true);
        Material flameRedMat = ToonPropMat(PropFlameRed, emit: PropFlameRed, emitEnergy: 0.7f);
        Material flameOrangeMat = ToonPropMat(PropFlameOrange, emit: PropFlameOrange, emitEnergy: 0.9f);
        Material flameYellowMat = ToonPropMat(PropFlameYellow, emit: PropFlameYellow, emitEnergy: 1.1f);
        Material smokeMat = ToonPropMat(PropSmoke);

        // 要塞顶部的黑铁狼烟火盆
        Vector3 bowlPos = bastionPos + new Vector3(0f, 0.48f, 0f);
        AddInkedCylinder(anim, 0.16f, 0.10f, 0.10f, ironMat, bowlPos, segments: 8);
        AddInkedTorus(anim, 0.13f, 0.16f, ironMat, bowlPos + new Vector3(0f, 0.045f, 0f));

        // 盆中跳动的 3 个卡通火球 + 3 个升腾狼烟球
        MeshInstance3D f1 = AddInkedSphere(anim, 0.085f, flameRedMat, bowlPos + new Vector3(-0.03f, 0.11f, 0.02f), outline: false);
        MeshInstance3D f2 = AddInkedSphere(anim, 0.075f, flameOrangeMat, bowlPos + new Vector3(0.03f, 0.14f, -0.02f), outline: false);
        MeshInstance3D f3 = AddInkedSphere(anim, 0.055f, flameYellowMat, bowlPos + new Vector3(0f, 0.17f, 0f), outline: false);
        anim.AddFlame(f1, f1.Position, 1.0f, 6.2f, seed);
        anim.AddFlame(f2, f2.Position, 1.0f, 7.5f, seed + 1.4f);
        anim.AddFlame(f3, f3.Position, 1.0f, 8.8f, seed + 2.6f);

        for (int i = 0; i < 3; i++)
        {
            MeshInstance3D sm = AddInkedSphere(anim, 0.068f, smokeMat, bowlPos + new Vector3(0f, 0.24f, 0f));
            anim.AddSmoke(sm, bowlPos + new Vector3(0f, 0.22f, 0f), 0.45f, 1.0f, 1.9f, seed + (i * 0.63f));
        }

        // 哨塔向火盆拉起的一道暖金信号绳索
        Vector3 ropeMid = (towerPos + bastionPos) * 0.5f + new Vector3(0f, 0.36f, 0f);
        AddInkedSphere(anim, 0.032f, ToonPropMat(PropBrass), ropeMid, outline: false);

        // 四邻警戒格角上插起实体燃烧小火把桩
        foreach (Coord cell in combo.Cells)
        {
            if (cell == combo.Primary || cell == combo.Secondary)
            {
                continue;
            }

            Vector3 c = CenterOf(cell) + new Vector3(0.30f, 0f, -0.30f);
            float cSeed = PhaseSeed(cell, 15);
            AddInkedCylinder(anim, 0.026f, 0.032f, 0.24f, ToonPropMat(PropWoodDark), c + new Vector3(0f, 0.12f, 0f), segments: 6);
            MeshInstance3D tf = AddInkedSphere(anim, 0.052f, flameOrangeMat, c + new Vector3(0f, 0.26f, 0f), outline: false);
            anim.AddFlame(tf, tf.Position, 1.0f, 7.8f, cSeed);
        }
    }

    private void BuildVerdantGroveProps(SimulFieldAnimator anim, RichVfxBatch arcaneBatch, SimulAuraEffect aura)
    {
        Material vineMat = ToonPropMat(PropVine, wind: true);
        Material leafMat = ToonPropMat(PropLeaf, wind: true);
        Material flowerGold = ToonPropMat(PropFlowerGold, wind: true);
        Material flowerPink = ToonPropMat(PropFlowerPink, wind: true);

        foreach (Coord cell in aura.Cells)
        {
            Vector3 c = CenterOf(cell);
            float seed = PhaseSeed(cell, 31);
            // 只在格缘角落长出微缩植物，完全不遮挡格心棋子
            (float ox, float oz)[] corners = [(-0.34f, -0.34f), (0.34f, 0.34f)];
            for (int i = 0; i < corners.Length; i++)
            {
                (float ox, float oz) = corners[i];
                Vector3 pos = c + new Vector3(ox, 0.03f, oz);
                AddInkedSphere(anim, 0.068f, (i == 0 ? vineMat : leafMat), pos, new Vector3(1.2f, 0.7f, 1.2f));
                Material blossom = ((cell.X + cell.Y + i) & 1) == 0 ? flowerGold : flowerPink;
                AddInkedSphere(anim, 0.036f, blossom, pos + new Vector3(0.03f, 0.05f, -0.02f), outline: false);
            }

            if (((cell.X + cell.Y) & 1) == 0)
            {
                AddBillboardSprite(arcaneBatch.SpriteAdd, ref arcaneBatch.HasSpriteAdd, c + new Vector3(0.10f, 0.16f, -0.10f), 0.075f, shapeId: 0f, 0f, PropFlowerGold with { A = 0.72f }, motionMode: 1f, seed);
            }
        }
    }

    private void BuildForestAmbushProps(SimulFieldAnimator anim, RichVfxBatch arcaneBatch, SimulComboEffect combo)
    {
        Vector3 towerPos = CenterOf(combo.Primary);
        Vector3 geoPos = CenterOf(combo.Secondary);
        float seed = PhaseSeed(combo.Primary, 35);
        Material vineMat = ToonPropMat(PropVine, wind: true);
        Material leafMat = ToonPropMat(PropLeaf, wind: true);

        // 哨塔周围一圈实体伪装树叶冠 + 四向绿羽侦察箭标
        for (int i = 0; i < 6; i++)
        {
            float a = Mathf.Tau * i / 6f;
            Vector3 p = towerPos + new Vector3(MathF.Cos(a) * 0.28f, 0.07f, MathF.Sin(a) * 0.28f);
            AddInkedSphere(anim, 0.072f, (i % 2 == 0 ? vineMat : leafMat), p, new Vector3(1.1f, 0.75f, 1.1f));
        }

        foreach (Vector3 dir in new[] { Vector3.Right, Vector3.Left, Vector3.Forward, Vector3.Back })
        {
            Node3D arrow = BuildMiniArrow(PropLeaf, flaming: false);
            arrow.Position = towerPos + (dir * 0.36f) + new Vector3(0f, 0.10f, 0f);
            arrow.Rotation = AimRotationFor(dir);
            anim.AddChild(arrow);
        }

        // 织地师与哨塔之间的藤蔓连结叶球
        for (int i = 1; i <= 3; i++)
        {
            float t = i / 4f;
            AddInkedSphere(anim, 0.045f, vineMat, towerPos.Lerp(geoPos, t) + new Vector3(0f, 0.06f, 0f));
        }

        AddBillboardSprite(arcaneBatch.SpriteAlpha, ref arcaneBatch.HasSpriteAlpha, towerPos.Lerp(geoPos, 0.5f) + new Vector3(0f, 0.22f, 0f), 0.09f, shapeId: 2f, seed, PropLeaf with { A = 0.85f }, motionMode: 1f, seed);
    }

    private void BuildSpiritForestProps(SimulFieldAnimator anim, RichVfxBatch arcaneBatch, SimulLineEffect line)
    {
        Material vineMat = ToonPropMat(PropVine, wind: true);
        Material budMat = ToonPropMat(PropLeaf, emit: PropLeaf, emitEnergy: 0.45f, wind: true);
        Vector3 startPos = CenterOf(line.Start);
        Vector3 endPos = CenterOf(line.End);
        (_, Vector3 side, float yawDeg) = CorridorBasis(startPos, endPos);

        AddInkedBox(anim, new Vector3(0.055f, 0.032f, Math.Max(0.2f, startPos.DistanceTo(endPos) - 0.3f)), vineMat, ((startPos + endPos) * 0.5f) + new Vector3(0f, 0.025f, 0f), new Vector3(0f, yawDeg, 0f));

        foreach (Coord c in line.InnerCells)
        {
            Vector3 cc = CenterOf(c);
            float seed = PhaseSeed(c, 41);
            foreach (float s in new[] { -1f, 1f })
            {
                Vector3 corner = cc + (side * (s * 0.34f));
                AddInkedSphere(anim, 0.075f, vineMat, corner + new Vector3(0f, 0.05f, 0f), new Vector3(1.1f, 0.8f, 1.1f));
                AddInkedCylinder(anim, 0.008f, 0.042f, 0.14f, budMat, corner + new Vector3(0f, 0.12f, 0f), segments: 5);
            }

            AddBillboardSprite(arcaneBatch.SpriteAlpha, ref arcaneBatch.HasSpriteAlpha, cc + new Vector3(0f, 0.18f, 0f), 0.09f, shapeId: 2f, seed, PropLeaf with { A = 0.82f }, motionMode: 1f, seed);
        }
    }

    private void BuildSpiritComboProps(SimulFieldAnimator anim, RichVfxBatch arcaneBatch, SimulComboEffect combo)
    {
        Vector3 p0 = CenterOf(combo.Primary);
        Vector3 p1 = CenterOf(combo.Secondary);
        float seed = PhaseSeed(combo.Primary, 45);
        Material vineMat = ToonPropMat(PropVine, wind: true);
        for (int i = 1; i <= 3; i++)
        {
            AddInkedSphere(anim, 0.042f, vineMat, p0.Lerp(p1, i / 4f) + new Vector3(0f, 0.14f + (MathF.Sin(i / 4f * MathF.PI) * 0.16f), 0f));
        }

        AddBillboardSprite(arcaneBatch.SpriteAlpha, ref arcaneBatch.HasSpriteAlpha, p0 + new Vector3(0f, 0.25f, 0f), 0.085f, shapeId: 2f, seed, PropLeaf with { A = 0.85f }, motionMode: 1f, seed);
    }

    private void BuildObeliskLeylineProps(SimulFieldAnimator anim, RichVfxBatch arcaneBatch, SimulLineEffect line)
    {
        Vector3 p0 = CenterOf(line.Start) + new Vector3(0f, 0.30f, 0f);
        Vector3 p1 = CenterOf(line.End) + new Vector3(0f, 0.30f, 0f);
        float seed = PhaseSeed(line.Start, 51);
        Material crystalMat = ToonPropMat(PropCrystalCyan, specular: true, emit: PropCrystalCyan, emitEnergy: 0.75f);

        // 细锐青白闪电弧串连一排实体浮空青蓝晶石块
        AddCrossedBeam(arcaneBatch.Beam, ref arcaneBatch.HasBeam, p0, p1, 0.48f, 0.045f, 10, PropCrystalCyan with { A = 0.90f }, mode: 0f, seed);
        for (int i = 1; i <= 4; i++)
        {
            float t = i / 5f;
            Vector3 pos = ParabolicArc(p0, p1, 0.48f, t);
            var crystalPivot = new Node3D { Position = pos };
            AddInkedBox(crystalPivot, new Vector3(0.085f, 0.14f, 0.085f), crystalMat, Vector3.Zero, new Vector3(25f, i * 35f, 20f));
            anim.AddChild(crystalPivot);
            anim.AddSpin(crystalPivot, pos, new Vector3(0f, 42f + (i * 8f), 0f), 0.035f, 2.4f, seed + (i * 0.7f));
        }
    }

    private void BuildSanctuaryProps(SimulFieldAnimator anim, RichVfxBatch arcaneBatch, SimulSanctuaryEffect s)
    {
        Vector3 va = CenterOf(s.A);
        Vector3 vb = CenterOf(s.B);
        Vector3 vc = CenterOf(s.C);
        float seed = PhaseSeed(s.A, 61);
        Material brassMat = ToonPropMat(PropBrass, specular: true, emit: PropBrass, emitEnergy: 0.35f);
        Material crystalMat = ToonPropMat(PropFlameYellow, specular: true, emit: PropBrass, emitEnergy: 0.55f);

        // 三顶点悬浮旋转黄金棱晶冠
        foreach (Vector3 corner in new[] { va, vb, vc })
        {
            Vector3 crownPos = corner + new Vector3(0f, 0.64f, 0f);
            var crown = new Node3D { Position = crownPos };
            AddInkedBox(crown, new Vector3(0.10f, 0.16f, 0.10f), crystalMat, Vector3.Zero, new Vector3(20f, 45f, 20f));
            anim.AddChild(crown);
            anim.AddSpin(crown, crownPos, new Vector3(0f, 52f, 0f), 0.04f, 2.2f, seed);
        }

        // 三边细金丝与中点浮空界标石
        float edgeY = Math.Max(va.Y, Math.Max(vb.Y, vc.Y)) + 0.16f;
        Vector3 pa = new(va.X, edgeY, va.Z);
        Vector3 pb = new(vb.X, edgeY, vb.Z);
        Vector3 pc = new(vc.X, edgeY, vc.Z);
        AddCrossedBeam(arcaneBatch.Beam, ref arcaneBatch.HasBeam, pa, pb, 0.04f, 0.028f, 4, PropBrass with { A = 0.75f }, mode: 2f, seed);
        AddCrossedBeam(arcaneBatch.Beam, ref arcaneBatch.HasBeam, pb, pc, 0.04f, 0.028f, 4, PropBrass with { A = 0.75f }, mode: 2f, seed);
        AddCrossedBeam(arcaneBatch.Beam, ref arcaneBatch.HasBeam, pc, pa, 0.04f, 0.028f, 4, PropBrass with { A = 0.75f }, mode: 2f, seed);

        foreach (Vector3 edgeMid in new[] { (pa + pb) * 0.5f, (pb + pc) * 0.5f, (pc + pa) * 0.5f })
        {
            var marker = new Node3D { Position = edgeMid + new Vector3(0f, 0.08f, 0f) };
            AddInkedCylinder(marker, 0.045f, 0.015f, 0.13f, brassMat, Vector3.Zero, segments: 6);
            anim.AddChild(marker);
            anim.AddSpin(marker, marker.Position, new Vector3(0f, 36f, 0f), 0.025f, 2.6f, seed);
        }

        // 三角中心镶嵌 3D 黄铜太阳浮雕徽印
        Vector3 centroid = (va + vb + vc) / 3f;
        AddInkedCylinder(anim, 0.24f, 0.27f, 0.026f, brassMat, centroid + new Vector3(0f, 0.018f, 0f), segments: 12);
        AddInkedBox(anim, new Vector3(0.42f, 0.032f, 0.06f), crystalMat, centroid + new Vector3(0f, 0.024f, 0f), new Vector3(0f, 45f, 0f), outline: false);
        AddInkedBox(anim, new Vector3(0.42f, 0.032f, 0.06f), crystalMat, centroid + new Vector3(0f, 0.024f, 0f), new Vector3(0f, -45f, 0f), outline: false);
    }

    private void BuildAstrolabeDomainProps(SimulFieldAnimator anim, RichVfxBatch arcaneBatch, SimulAuraEffect aura)
    {
        if (aura.Anchors.IsEmpty || aura.Cells.IsEmpty)
        {
            return;
        }

        Vector3 anchor = CenterOf(aura.Anchors[0]);
        float seed = PhaseSeed(aura.Anchors[0], 71);
        Material brassMat = ToonPropMat(PropBrass, specular: true, emit: PropBrass, emitEnergy: 0.28f);
        Material violetCrystal = ToonPropMat(PropCrystalViolet, specular: true, emit: PropCrystalViolet, emitEnergy: 0.72f);

        // 双层真实 3D 厚度鎏金黄铜浑天仪环
        var ring1 = new Node3D { Position = anchor + new Vector3(0f, 0.56f, 0f), RotationDegrees = new Vector3(26f, 0f, -18f) };
        AddInkedTorus(ring1, 0.34f, 0.385f, brassMat, Vector3.Zero);
        anim.AddChild(ring1);
        anim.AddSpin(ring1, ring1.Position, new Vector3(0f, 34f, 12f), 0.02f, 1.8f, seed);

        var ring2 = new Node3D { Position = anchor + new Vector3(0f, 0.56f, 0f), RotationDegrees = new Vector3(-28f, 30f, 22f) };
        AddInkedTorus(ring2, 0.42f, 0.46f, brassMat, Vector3.Zero);
        anim.AddChild(ring2);
        anim.AddSpin(ring2, ring2.Position, new Vector3(14f, -28f, 0f), 0.02f, 1.8f, seed + 1.2f);

        // 领域四角立起 4 座袖珍鎏金星象角柱
        int minX = int.MaxValue, maxX = int.MinValue, minY = int.MaxValue, maxY = int.MinValue;
        foreach (Coord c in aura.Cells)
        {
            if (c.X < minX) minX = c.X;
            if (c.X > maxX) maxX = c.X;
            if (c.Y < minY) minY = c.Y;
            if (c.Y > maxY) maxY = c.Y;
        }

        Coord[] corners = [new(minX, minY), new(maxX, minY), new(maxX, maxY), new(minX, maxY)];
        foreach (Coord corner in corners)
        {
            if (!aura.Cells.Contains(corner))
            {
                continue;
            }

            Vector3 cp = CenterOf(corner) + new Vector3(corner.X == minX ? -0.34f : 0.34f, 0f, corner.Y == minY ? -0.34f : 0.34f);
            AddInkedCylinder(anim, 0.042f, 0.060f, 0.24f, brassMat, cp + new Vector3(0f, 0.12f, 0f), segments: 6);
            AddInkedSphere(anim, 0.048f, violetCrystal, cp + new Vector3(0f, 0.27f, 0f));
        }

        foreach (Coord cell in aura.Cells)
        {
            if (((cell.X + cell.Y) & 1) == 0 && ((cell.X * 5 + cell.Y) & 3) == 0)
            {
                AddBillboardSprite(arcaneBatch.SpriteAdd, ref arcaneBatch.HasSpriteAdd, CenterOf(cell) + new Vector3(0f, 0.22f, 0f), 0.075f, shapeId: 1f, 0f, PropBrass with { A = 0.72f }, motionMode: 1f, PhaseSeed(cell, 73));
            }
        }
    }

    // ---------- Phase 2.5 实体触发动画 ----------

    private void BuildResonanceTriggerProps(Node3D root, SimulResonancePlan res, float p, ref int shakePermille)
    {
        float impactT = Math.Clamp((p - 0.18f) / 0.52f, 0f, 1f);
        float puffT = Math.Clamp((p - 0.22f) / 0.72f, 0f, 1f);
        float fade = p < 0.75f ? 1f : Math.Max(0f, 1f - ((p - 0.75f) / 0.25f));
        var fxBatch = new RichVfxBatch();

        // 1. 永久协同改地（7 种实体工地/爆破）
        var forgedLinks = new HashSet<(Coord A, Coord B)>();
        foreach (SimulTerraformOutcome tf in res.AppliedTerraforms)
        {
            Vector3 target = TerraformTargetWorld(tf.Op);
            float seed = PhaseSeed(tf.Op.Cell, (int)tf.Recipe + 10);
            switch (tf.Recipe)
            {
                case SimulTerraformRecipe.DualBuilderBridge:
                {
                    float drop = Math.Clamp(p / 0.48f, 0f, 1f);
                    float y = ((1f - (drop * drop)) * 0.72f) + 0.04f;
                    Material woodMat = ToonPropMat(PropWoodWarm);
                    for (int k = -1; k <= 1; k++)
                    {
                        AddInkedBox(root, new Vector3(0.56f, 0.055f, 0.16f), woodMat, target + new Vector3(0f, y, k * 0.22f));
                    }

                    if (puffT > 0.01f)
                    {
                        AddCartoonPuffCluster(root, target, 6, 0.52f, 0.26f, 0.10f, ToonPropMat(PropWaterFoam), puffT, seed);
                    }
                    break;
                }

                case SimulTerraformRecipe.DualBuilderRoad:
                {
                    if (puffT > 0.01f)
                    {
                        AddCartoonPuffCluster(root, target, 6, 0.46f, 0.24f, 0.105f, ToonPropMat(PropDust), puffT, seed);
                        AddCartoonPuffCluster(root, target, 4, 0.42f, 0.32f, 0.06f, ToonPropMat(PropLeaf), puffT, seed + 1f);
                    }
                    break;
                }

                case SimulTerraformRecipe.TripleBuilderRaise:
                {
                    float rise = MathF.Sin(Math.Clamp(p / 0.68f, 0f, 1f) * MathF.PI * 0.5f);
                    AddInkedCylinder(root, 0.26f, 0.38f, 0.55f * rise, ToonPropMat(PropStoneTrim), target + new Vector3(0f, 0.27f * rise, 0f), segments: 6);
                    if (puffT > 0.01f)
                    {
                        AddCartoonPuffCluster(root, target, 7, 0.55f, 0.34f, 0.115f, ToonPropMat(PropDust), puffT, seed);
                    }

                    if (p is >= 0.18f and <= 0.62f) shakePermille = Math.Max(shakePermille, 680);
                    break;
                }

                case SimulTerraformRecipe.StoneworkFence:
                {
                    Vector3 tangent = EdgeTangent(tf.Op.Edge);
                    float yaw = Mathf.RadToDeg(MathF.Atan2(tangent.X, tangent.Z));
                    float slam = Math.Clamp(p / 0.52f, 0f, 1f);
                    float yOff = (1f - slam) * 0.45f;
                    Material stoneMat = ToonPropMat(PropStoneLight);
                    AddInkedBox(root, new Vector3(0.11f, 0.26f, 0.86f), stoneMat, target + new Vector3(0f, 0.13f + yOff, 0f), new Vector3(0f, yaw, 0f));
                    if (puffT > 0.01f)
                    {
                        AddCartoonPuffCluster(root, target, 5, 0.42f, 0.28f, 0.09f, ToonPropMat(PropDust), puffT, seed);
                    }

                    if (p is >= 0.20f and <= 0.55f) shakePermille = Math.Max(shakePermille, 520);
                    break;
                }

                case SimulTerraformRecipe.BreachDemolishBridge:
                {
                    if (p < 0.30f && tf.Anchors.Length > 0)
                    {
                        float bt = p / 0.30f;
                        Vector3 bombPos = ParabolicArc(CenterOf(tf.Anchors[0]) + new Vector3(0f, 0.3f, 0f), target + new Vector3(0f, 0.1f, 0f), 0.65f, bt);
                        AddInkedSphere(root, 0.11f, ToonPropMat(PropFlameOrange, emit: PropFlameRed, emitEnergy: 0.9f), bombPos);
                    }
                    else if (puffT > 0.01f)
                    {
                        AddCartoonPuffCluster(root, target, 6, 0.58f, 0.55f, 0.125f, ToonPropMat(PropWaterFoam), puffT, seed);
                        AddCartoonPuffCluster(root, target, 5, 0.52f, 0.40f, 0.11f, ToonPropMat(PropFlameOrange, emit: PropFlameRed, emitEnergy: 0.8f), puffT, seed + 0.8f);
                        for (int k = 0; k < 4; k++)
                        {
                            float a = seed + (k * 1.57f);
                            Vector3 woodPos = target + new Vector3(MathF.Cos(a) * puffT * 0.55f, 0.16f + (MathF.Sin(puffT * MathF.PI) * 0.55f), MathF.Sin(a) * puffT * 0.55f);
                            AddInkedBox(root, new Vector3(0.16f, 0.045f, 0.08f), ToonPropMat(PropWoodDark), woodPos, new Vector3(puffT * 180f, a * 57f, puffT * 120f));
                        }
                    }

                    if (p is >= 0.24f and <= 0.68f) shakePermille = Math.Max(shakePermille, 760);
                    break;
                }

                case SimulTerraformRecipe.BreachRaiseCliff:
                {
                    float rise = Math.Clamp(p / 0.55f, 0f, 1f);
                    AddInkedCylinder(root, 0.10f, 0.36f, 0.82f * rise, ToonPropMat(PropStoneTrim), target + new Vector3(0f, 0.41f * rise, 0f), segments: 5);
                    if (puffT > 0.01f)
                    {
                        AddCartoonPuffCluster(root, target, 6, 0.55f, 0.48f, 0.12f, ToonPropMat(PropSmokeDark), puffT, seed);
                        AddCartoonPuffCluster(root, target, 4, 0.42f, 0.56f, 0.09f, ToonPropMat(PropFlameOrange, emit: PropFlameRed, emitEnergy: 0.8f), puffT, seed + 1.2f);
                    }

                    if (p is >= 0.20f and <= 0.66f) shakePermille = Math.Max(shakePermille, 800);
                    break;
                }

                case SimulTerraformRecipe.DualMagmaForge:
                {
                    if (tf.Anchors.Length >= 2)
                    {
                        Coord a0 = tf.Anchors[0];
                        Coord a1 = tf.Anchors[1];
                        (Coord k0, Coord k1) = a0 <= a1 ? (a0, a1) : (a1, a0);
                        if (forgedLinks.Add((k0, k1)))
                        {
                            AddCrossedBeam(fxBatch.Beam, ref fxBatch.HasBeam, CenterOf(k0) + new Vector3(0f, 0.26f, 0f), CenterOf(k1) + new Vector3(0f, 0.26f, 0f), 0.42f, 0.09f, 8, PropMagma with { A = fade * 0.95f }, mode: 0f, seed);
                        }
                    }

                    if (puffT > 0.01f)
                    {
                        if (tf.Op.Surface == TerrainData.EvaporatedWaterSurface)
                        {
                            AddCartoonPuffCluster(root, target, 6, 0.40f, 0.58f, 0.13f, ToonPropMat(PropSmoke), puffT, seed);
                        }
                        else
                        {
                            AddCartoonPuffCluster(root, target, 5, 0.46f, 0.42f, 0.11f, ToonPropMat(PropFlameOrange, emit: PropFlameRed, emitEnergy: 0.8f), puffT, seed);
                            AddCartoonPuffCluster(root, target, 4, 0.48f, 0.50f, 0.10f, ToonPropMat(PropSmokeDark), puffT, seed + 1f);
                        }
                    }

                    if (p is >= 0.20f and <= 0.62f) shakePermille = Math.Max(shakePermille, 740);
                    break;
                }
            }
        }

        // 2. 连线触发动画
        foreach (SimulLineEffect line in res.NewLines)
        {
            Color faction = Visuals.FactionColorOf(line.Owner);
            Vector3 startPos = CenterOf(line.Start);
            Vector3 endPos = CenterOf(line.End);
            float seed = PhaseSeed(line.Start, (int)line.Kind);

            switch (line.Kind)
            {
                case SimulLineKind.ShieldWall:
                {
                    (Vector3 fwd, Vector3 side, float yawDeg) = CorridorBasis(startPos, endPos);
                    float pop = Math.Clamp(p / 0.45f, 0f, 1f);
                    float yOff = (1f - pop) * -0.32f;
                    foreach (Coord inner in line.InnerCells)
                    {
                        Vector3 c = CenterOf(inner);
                        foreach (float s in new[] { -1f, 1f })
                        {
                            Node3D sh = BuildMiniShield(faction);
                            sh.Position = c + (side * (s * 0.14f)) + (fwd * (s * 0.06f)) + new Vector3(0f, yOff, 0f);
                            sh.RotationDegrees = new Vector3(0f, yawDeg + (s > 0f ? 90f : -90f), 0f);
                            root.AddChild(sh);
                        }

                        if (puffT > 0.01f)
                        {
                            AddCartoonPuffCluster(root, c, 4, 0.36f, 0.20f, 0.085f, ToonPropMat(PropDust), puffT, seed);
                        }
                    }
                    break;
                }

                case SimulLineKind.CrossfireCorridor:
                {
                    for (int k = 0; k < 5; k++)
                    {
                        float t = Math.Clamp((p - (k * 0.08f)) / 0.55f, 0f, 1f);
                        if (t is <= 0.01f or >= 0.99f) continue;
                        bool rev = (k & 1) == 1;
                        Vector3 from = (rev ? endPos : startPos) + new Vector3(0f, 0.36f, 0f);
                        Vector3 to = (rev ? startPos : endPos) + new Vector3(0f, 0.36f, 0f);
                        Vector3 cur = ParabolicArc(from, to, 0.45f, t);
                        Vector3 next = ParabolicArc(from, to, 0.45f, Math.Min(1f, t + 0.03f));
                        Node3D arr = BuildMiniArrow(faction, flaming: true);
                        arr.Position = cur;
                        arr.Rotation = AimRotationFor(next - cur);
                        root.AddChild(arr);
                    }

                    if (puffT > 0.01f)
                    {
                        foreach (Coord inner in line.InnerCells)
                        {
                            AddCartoonPuffCluster(root, CenterOf(inner), 3, 0.30f, 0.24f, 0.08f, ToonPropMat(PropFlameOrange, emit: PropFlameRed, emitEnergy: 0.7f), puffT, PhaseSeed(inner, 8));
                        }
                    }
                    break;
                }

                case SimulLineKind.BastionLine:
                {
                    (_, Vector3 side, float yawDeg) = CorridorBasis(startPos, endPos);
                    float rise = Math.Clamp(p / 0.50f, 0f, 1f);
                    foreach (Coord inner in line.InnerCells)
                    {
                        Vector3 c = CenterOf(inner);
                        foreach (float s in new[] { -1f, 1f })
                        {
                            AddInkedBox(root, new Vector3(0.11f, 0.22f * rise, 0.86f), ToonPropMat(PropStoneLight), c + (side * (s * 0.38f)) + new Vector3(0f, 0.11f * rise, 0f), new Vector3(0f, yawDeg, 0f));
                        }

                        if (puffT > 0.01f)
                        {
                            AddCartoonPuffCluster(root, c, 5, 0.44f, 0.24f, 0.09f, ToonPropMat(PropDust), puffT, PhaseSeed(inner, 9));
                        }
                    }

                    if (p is >= 0.20f and <= 0.58f) shakePermille = Math.Max(shakePermille, 560);
                    break;
                }

                case SimulLineKind.ObeliskLeyline:
                {
                    Vector3 p0 = startPos + new Vector3(0f, 0.30f, 0f);
                    Vector3 p1 = endPos + new Vector3(0f, 0.30f, 0f);
                    AddCrossedBeam(fxBatch.Beam, ref fxBatch.HasBeam, p0, p1, 0.52f, 0.065f, 10, PropCrystalCyan with { A = fade * 0.95f }, mode: 0f, seed);
                    Material crystalMat = ToonPropMat(PropCrystalCyan, specular: true, emit: PropCrystalCyan, emitEnergy: 0.85f);
                    for (int i = 1; i <= 4; i++)
                    {
                        float t = i / 5f;
                        Vector3 targetPos = ParabolicArc(p0, p1, 0.52f, t);
                        Vector3 groundPos = new(targetPos.X, 0.08f, targetPos.Z);
                        AddInkedBox(root, new Vector3(0.10f, 0.16f, 0.10f), crystalMat, groundPos.Lerp(targetPos, Math.Clamp(p / 0.6f, 0f, 1f)), new Vector3(25f, p * 180f, 20f));
                    }
                    break;
                }

                case SimulLineKind.SpiritForest:
                {
                    foreach (Coord c in line.InnerCells)
                    {
                        float pop = Math.Clamp(p / 0.55f, 0f, 1f);
                        AddInkedSphere(root, 0.09f * pop, ToonPropMat(PropLeaf, emit: PropLeaf, emitEnergy: 0.4f), CenterOf(c) + new Vector3(0f, 0.12f, 0f));
                    }
                    break;
                }
            }
        }

        // 3. 三碑三角圣域触发
        foreach (SimulSanctuaryEffect s in res.NewSanctuaries)
        {
            Vector3 va = CenterOf(s.A);
            Vector3 vb = CenterOf(s.B);
            Vector3 vc = CenterOf(s.C);
            float seed = PhaseSeed(s.A, 61);
            Material crystalMat = ToonPropMat(PropFlameYellow, specular: true, emit: PropBrass, emitEnergy: 0.7f);
            float lift = Math.Clamp(p / 0.55f, 0f, 1f);
            foreach (Vector3 corner in new[] { va, vb, vc })
            {
                AddInkedBox(root, new Vector3(0.11f, 0.18f, 0.11f), crystalMat, corner + new Vector3(0f, 0.25f + (lift * 0.40f), 0f), new Vector3(20f, p * 220f, 20f));
            }

            Vector3 centroid = (va + vb + vc) / 3f;
            AddInkedCylinder(root, 0.28f * lift, 0.30f * lift, 0.03f, ToonPropMat(PropBrass, specular: true, emit: PropBrass, emitEnergy: 0.5f), centroid + new Vector3(0f, 0.02f, 0f), segments: 12);
            AddCrossedBeam(fxBatch.Beam, ref fxBatch.HasBeam, va + new Vector3(0f, 0.3f, 0f), vb + new Vector3(0f, 0.3f, 0f), 0.06f, 0.045f, 5, PropBrass with { A = fade }, mode: 2f, seed);
            AddCrossedBeam(fxBatch.Beam, ref fxBatch.HasBeam, vb + new Vector3(0f, 0.3f, 0f), vc + new Vector3(0f, 0.3f, 0f), 0.06f, 0.045f, 5, PropBrass with { A = fade }, mode: 2f, seed);
            AddCrossedBeam(fxBatch.Beam, ref fxBatch.HasBeam, vc + new Vector3(0f, 0.3f, 0f), va + new Vector3(0f, 0.3f, 0f), 0.06f, 0.045f, 5, PropBrass with { A = fade }, mode: 2f, seed);
        }

        // 4. 跨兵种组合触发动画
        foreach (SimulComboEffect combo in res.NewCombos)
        {
            Vector3 p0 = CenterOf(combo.Primary);
            Vector3 p1 = CenterOf(combo.Secondary);
            float seed = PhaseSeed(combo.Primary, (int)combo.Kind + 20);

            switch (combo.Kind)
            {
                case SimulComboKind.BeaconBastion:
                {
                    if (p < 0.34f)
                    {
                        float bt = p / 0.34f;
                        Vector3 pos = ParabolicArc(p1 + new Vector3(0f, 0.35f, 0f), p0 + new Vector3(0f, 0.52f, 0f), 0.50f, bt);
                        Vector3 next = ParabolicArc(p1 + new Vector3(0f, 0.35f, 0f), p0 + new Vector3(0f, 0.52f, 0f), 0.50f, Math.Min(1f, bt + 0.03f));
                        Node3D arr = BuildMiniArrow(PropFlameOrange, flaming: true);
                        arr.Position = pos;
                        arr.Rotation = AimRotationFor(next - pos);
                        root.AddChild(arr);
                    }
                    else if (puffT > 0.01f)
                    {
                        Vector3 top = p0 + new Vector3(0f, 0.52f, 0f);
                        AddCartoonPuffCluster(root, top, 5, 0.36f, 0.44f, 0.11f, ToonPropMat(PropFlameOrange, emit: PropFlameRed, emitEnergy: 0.9f), puffT, seed);
                        AddCartoonPuffCluster(root, top, 4, 0.32f, 0.65f, 0.10f, ToonPropMat(PropSmoke), puffT, seed + 0.9f);
                    }
                    break;
                }

                case SimulComboKind.Ironwall:
                {
                    float drop = Math.Clamp(p / 0.45f, 0f, 1f);
                    float yOff = (1f - (drop * drop)) * 0.55f;
                    Material ironMat = ToonPropMat(PropIron, specular: true);
                    foreach (Coord cell in combo.Cells)
                    {
                        Vector3 cc = CenterOf(cell);
                        foreach ((float ox, float oz) in new[] { (-0.37f, -0.37f), (0.37f, -0.37f), (0.37f, 0.37f), (-0.37f, 0.37f) })
                        {
                            AddInkedCylinder(root, 0.055f, 0.068f, 0.16f, ironMat, cc + new Vector3(ox, 0.08f + yOff, oz), segments: 6);
                        }

                        if (puffT > 0.01f)
                        {
                            AddCartoonPuffCluster(root, cc, 4, 0.38f, 0.20f, 0.08f, ToonPropMat(PropDust), puffT, PhaseSeed(cell, 24));
                        }
                    }
                    break;
                }

                case SimulComboKind.ForestAmbush:
                {
                    float flyT = Math.Clamp((p - 0.16f) / 0.65f, 0f, 1f);
                    if (flyT > 0.01f)
                    {
                        foreach (Vector3 dir in new[] { Vector3.Right, Vector3.Left, Vector3.Forward, Vector3.Back })
                        {
                            Node3D arr = BuildMiniArrow(PropLeaf, flaming: false);
                            arr.Position = p0 + new Vector3(0f, 0.32f, 0f) + (dir * (0.25f + (flyT * 1.45f)));
                            arr.Rotation = AimRotationFor(dir);
                            root.AddChild(arr);
                        }
                    }
                    break;
                }
            }
        }

        // 5. 实时光环触发动画
        foreach (SimulAuraEffect aura in res.NewAuras)
        {
            if (aura.Kind == SimulAuraKind.VerdantGrove)
            {
                float pop = MathF.Sin(Math.Clamp(impactT * 1.2f, 0f, 1f) * MathF.PI * 0.65f);
                foreach (Coord cell in aura.Cells)
                {
                    Vector3 pos = CenterOf(cell) + new Vector3(0.32f, 0.05f, -0.32f);
                    AddInkedSphere(root, 0.085f * Math.Max(0.1f, pop), ToonPropMat(PropFlowerGold), pos);
                }
            }
            else if (aura.Anchors.Length > 0)
            {
                Vector3 anchor = CenterOf(aura.Anchors[0]);
                Material brassMat = ToonPropMat(PropBrass, specular: true, emit: PropBrass, emitEnergy: 0.45f);
                float spin = p * 220f;
                AddInkedTorus(root, 0.36f, 0.41f, brassMat, anchor + new Vector3(0f, 0.56f, 0f), new Vector3(26f, spin, -18f));
                AddInkedTorus(root, 0.44f, 0.49f, brassMat, anchor + new Vector3(0f, 0.56f, 0f), new Vector3(-28f, -spin, 22f));
            }
        }

        fxBatch.CommitInto(root, "ResonanceArc");
    }

    // ---------- 蓝图悬停实体虚影预览 ----------

    private void BuildBlueprintGhostProps(Node3D parent, SimulBlueprintDiff diff)
    {
        foreach (SimulLineEffect line in diff.NewLines)
        {
            Color col = LineColorOf(line.Kind, line.Owner);
            Material gMat = GhostPropMat(col);
            Vector3 startPos = CenterOf(line.Start);
            Vector3 endPos = CenterOf(line.End);
            (Vector3 fwd, Vector3 side, float yawDeg) = CorridorBasis(startPos, endPos);

            switch (line.Kind)
            {
                case SimulLineKind.ShieldWall:
                    foreach (Coord inner in line.InnerCells)
                    {
                        Node3D sh = BuildMiniShield(col, ghost: true);
                        sh.Position = CenterOf(inner) + (fwd * 0.04f);
                        sh.RotationDegrees = new Vector3(0f, yawDeg + 90f, 0f);
                        parent.AddChild(sh);
                    }
                    break;

                case SimulLineKind.BastionLine:
                    foreach (Coord inner in line.InnerCells)
                    {
                        Vector3 c = CenterOf(inner);
                        foreach (float s in new[] { -1f, 1f })
                        {
                            AddInkedBox(parent, new Vector3(0.11f, 0.16f, 0.84f), gMat, c + (side * (s * 0.38f)) + new Vector3(0f, 0.08f, 0f), new Vector3(0f, yawDeg, 0f), outline: false);
                        }
                    }
                    break;

                case SimulLineKind.CrossfireCorridor:
                    foreach (Coord inner in line.InnerCells)
                    {
                        Node3D arr = BuildMiniArrow(col, flaming: false, ghost: true);
                        arr.Position = CenterOf(inner) + new Vector3(0f, 0.18f, 0f);
                        arr.RotationDegrees = new Vector3(45f, yawDeg, 0f);
                        parent.AddChild(arr);
                    }
                    break;

                case SimulLineKind.ObeliskLeyline:
                    for (int i = 1; i <= 3; i++)
                    {
                        Vector3 p = ParabolicArc(startPos + new Vector3(0f, 0.3f, 0f), endPos + new Vector3(0f, 0.3f, 0f), 0.44f, i / 4f);
                        AddInkedBox(parent, new Vector3(0.08f, 0.14f, 0.08f), gMat, p, new Vector3(25f, 45f, 20f), outline: false);
                    }
                    break;

                case SimulLineKind.SpiritForest:
                    foreach (Coord inner in line.InnerCells)
                    {
                        AddInkedSphere(parent, 0.075f, gMat, CenterOf(inner) + new Vector3(0.32f, 0.06f, -0.32f), outline: false);
                    }
                    break;
            }
        }

        foreach (SimulComboEffect combo in diff.NewCombos)
        {
            Color col = ComboColorOf(combo.Kind, combo.Owner);
            Material gMat = GhostPropMat(col);
            if (combo.Kind == SimulComboKind.BeaconBastion)
            {
                AddInkedCylinder(parent, 0.16f, 0.10f, 0.10f, gMat, CenterOf(combo.Primary) + new Vector3(0f, 0.48f, 0f), segments: 8, outline: false);
                foreach (Coord cell in combo.Cells)
                {
                    if (cell != combo.Primary && cell != combo.Secondary)
                    {
                        AddInkedCylinder(parent, 0.03f, 0.035f, 0.22f, gMat, CenterOf(cell) + new Vector3(0.30f, 0.11f, -0.30f), segments: 6, outline: false);
                    }
                }
            }
            else if (combo.Kind == SimulComboKind.Ironwall)
            {
                foreach (Coord cell in combo.Cells)
                {
                    Vector3 cc = CenterOf(cell);
                    foreach ((float ox, float oz) in new[] { (-0.37f, -0.37f), (0.37f, -0.37f), (0.37f, 0.37f), (-0.37f, 0.37f) })
                    {
                        AddInkedCylinder(parent, 0.05f, 0.06f, 0.16f, gMat, cc + new Vector3(ox, 0.08f, oz), segments: 6, outline: false);
                    }
                }
            }
            else if (combo.Kind == SimulComboKind.ForestAmbush)
            {
                foreach (Vector3 dir in new[] { Vector3.Right, Vector3.Left, Vector3.Forward, Vector3.Back })
                {
                    Node3D arr = BuildMiniArrow(col, flaming: false, ghost: true);
                    arr.Position = CenterOf(combo.Primary) + (dir * 0.36f) + new Vector3(0f, 0.10f, 0f);
                    arr.Rotation = AimRotationFor(dir);
                    parent.AddChild(arr);
                }
            }
        }

        foreach (SimulTerraformOutcome tf in diff.ExpectedTerraforms)
        {
            Color tfCol = TerraformBlueprintColorOf(tf.Recipe);
            Material gMat = GhostPropMat(tfCol);
            Vector3 target = TerraformTargetWorld(tf.Op);
            if (tf.Op.Kind is SimulTerraformKind.AddFence or SimulTerraformKind.RemoveFence)
            {
                Vector3 tangent = EdgeTangent(tf.Op.Edge);
                float yaw = Mathf.RadToDeg(MathF.Atan2(tangent.X, tangent.Z));
                AddInkedBox(parent, new Vector3(0.11f, 0.24f, 0.84f), gMat, target + new Vector3(0f, 0.12f, 0f), new Vector3(0f, yaw, 0f), outline: false);
            }
            else if (tf.Recipe == SimulTerraformRecipe.DualBuilderBridge)
            {
                AddInkedBox(parent, new Vector3(0.62f, 0.05f, 0.62f), gMat, target + new Vector3(0f, 0.04f, 0f), outline: false);
            }
            else if (tf.Recipe is SimulTerraformRecipe.TripleBuilderRaise or SimulTerraformRecipe.BreachRaiseCliff)
            {
                AddInkedCylinder(parent, 0.14f, 0.32f, 0.45f, gMat, target + new Vector3(0f, 0.22f, 0f), segments: 6, outline: false);
            }
            else
            {
                AddInkedTorus(parent, 0.26f, 0.34f, gMat, target + new Vector3(0f, 0.04f, 0f), outline: false);
            }
        }
    }

    // ---------- Phase 3 实体碎块崩解演出 ----------

    private void BuildCollapseDebrisProps(Node3D root, SimulFieldCollapsePlan collapsed, float p)
    {
        float life = Math.Max(0f, 1f - p);
        if (life <= 0.02f)
        {
            return;
        }

        void Scatter(Coord c, Color baseCol, int salt)
        {
            Vector3 origin = CenterOf(c);
            float seed = PhaseSeed(c, salt);
            Material shardMat = ToonPropMat(baseCol);
            AddCartoonPuffCluster(root, origin, 4, 0.42f, 0.32f, 0.085f, ToonPropMat(PropSmoke), p, seed);
            for (int k = 0; k < 4; k++)
            {
                float a = seed + (k * 1.57f);
                Vector3 pos = origin + new Vector3(MathF.Cos(a) * p * 0.45f, 0.14f + (MathF.Sin(p * MathF.PI) * 0.42f), MathF.Sin(a) * p * 0.45f);
                AddInkedBox(root, new Vector3(0.09f * life, 0.09f * life, 0.09f * life), shardMat, pos, new Vector3(p * 160f, a * 57f, p * 120f));
            }
        }

        foreach (SimulLineEffect line in collapsed.CollapsedLines)
        {
            Color col = LineColorOf(line.Kind, line.Owner);
            foreach (Coord c in line.Cells)
            {
                Scatter(c, col, 11);
            }
        }

        foreach (SimulSanctuaryEffect s in collapsed.CollapsedSanctuaries)
        {
            Scatter(s.A, PropBrass, 21);
            Scatter(s.B, PropBrass, 22);
            Scatter(s.C, PropBrass, 23);
        }

        foreach (SimulComboEffect combo in collapsed.CollapsedCombos)
        {
            Color col = ComboColorOf(combo.Kind, combo.Owner);
            Scatter(combo.Primary, col, 31);
            Scatter(combo.Secondary, col, 32);
        }

        foreach (SimulAuraEffect aura in collapsed.CollapsedAuras)
        {
            Color col = aura.Kind == SimulAuraKind.VerdantGrove ? PropLeaf : PropBrass;
            foreach (Coord anchor in aura.Anchors)
            {
                Scatter(anchor, col, 41);
            }
        }
    }
}
