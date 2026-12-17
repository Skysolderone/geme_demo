using System;
using System.Collections.Generic;
using Godot;
using Siege.Core.Board;
using Siege.Core.Simul;
using Siege.Presentation.Show;

namespace Siege.Godot;

/// <summary>
/// 新玩法演出合批原语与秘法电弧/精灵粒子着色器（供 <c>BoardView.SimulShow</c> 战斗与 <c>BoardView.SimulProps</c> 秘法系/花草系共鸣触发使用）。
/// </summary>
public sealed partial class BoardView
{
    private static ShaderMaterial? _simulFieldAlphaMaterial;
    private static ShaderMaterial? _simulFieldAdditiveMaterial;
    private static ShaderMaterial? _simulBeamMaterial;
    private static ShaderMaterial? _simulSpriteAddMaterial;
    private static ShaderMaterial? _simulSpriteAlphaMaterial;

    private static ShaderMaterial SimulFieldAlphaMaterial =>
        _simulFieldAlphaMaterial ??= CreateSimulVfxMaterial(additive: false);

    private static ShaderMaterial SimulFieldAdditiveMaterial =>
        _simulFieldAdditiveMaterial ??= CreateSimulVfxMaterial(additive: true);

    private static ShaderMaterial SimulElementalBeamMaterial =>
        _simulBeamMaterial ??= CreateSimulElementalBeamMaterial();

    private static ShaderMaterial SimulSpriteAddMaterial =>
        _simulSpriteAddMaterial ??= CreateSimulSpriteMaterial(additive: true);

    private static ShaderMaterial SimulSpriteAlphaMaterial =>
        _simulSpriteAlphaMaterial ??= CreateSimulSpriteMaterial(additive: false);

    private static ShaderMaterial CreateSimulVfxMaterial(bool additive)
    {
        string blend = additive ? "blend_add" : "blend_mix";
        string hdrBoost = additive ? "1.45" : "1.05";
        var shader = new Shader
        {
            Code = $$"""
                shader_type spatial;
                render_mode unshaded, {{blend}}, depth_draw_never, cull_disabled, shadows_disabled;
                varying float v_mode;
                varying float v_seed;

                void vertex() {
                    v_mode = UV2.x;
                    v_seed = UV2.y;
                    if (UV2.x >= 2.5 && UV2.x < 3.5) {
                        float cycle = fract(TIME * 0.45 + UV2.y * 0.17);
                        VERTEX.y += sin(TIME * 2.6 + UV2.y) * 0.055 + cycle * 0.22;
                    }
                }

                void fragment() {
                    float alpha = COLOR.a;
                    vec3 rgb = COLOR.rgb;
                    if (v_mode < 0.5) {
                        float band = 0.5 + 0.5 * sin(UV.x * 5.0 - TIME * 4.5 + v_seed);
                        float edge = smoothstep(0.0, 0.22, UV.y) * smoothstep(1.0, 0.78, UV.y);
                        float pulse = 0.65 + 0.45 * band * band;
                        rgb = mix(rgb, vec3(1.0), 0.28 * band * band * band);
                        alpha *= pulse * (0.45 + 0.55 * edge);
                    } else if (v_mode < 1.5) {
                        float scan = 0.5 + 0.5 * sin(UV.y * 10.0 - TIME * 3.2 + UV.x * 3.0 + v_seed);
                        float chev = 0.5 + 0.5 * sin((UV.x * 4.0 + abs(UV.y - 0.5) * 4.0) - TIME * 2.5);
                        float rim = smoothstep(0.72, 1.0, UV.y);
                        rgb = mix(rgb, vec3(1.0), 0.35 * rim + 0.12 * chev);
                        alpha *= 0.60 + 0.24 * scan + 0.34 * rim;
                    } else if (v_mode < 2.5) {
                        float breathe = 0.80 + 0.20 * sin(TIME * 2.4 + v_seed);
                        float edge = max(abs(UV.x - 0.5), abs(UV.y - 0.5)) * 2.0;
                        float rim = smoothstep(0.65, 1.0, edge);
                        rgb = mix(rgb, vec3(1.0), 0.18 * rim);
                        alpha *= breathe * (0.76 + 0.30 * rim);
                    } else if (v_mode < 3.5) {
                        float cycle = fract(TIME * 0.45 + v_seed * 0.17);
                        float env = smoothstep(0.0, 0.2, cycle) * smoothstep(1.0, 0.75, cycle);
                        alpha *= 0.35 + 0.65 * env;
                    } else {
                        float harmonic = 0.74 + 0.26 * sin(TIME * 7.5 + UV.x * 6.28318 + v_seed);
                        rgb = mix(rgb, vec3(1.0), 0.25 * harmonic);
                        alpha *= harmonic;
                    }
                    ALBEDO = rgb * {{hdrBoost}};
                    ALPHA = clamp(alpha, 0.0, 1.0);
                }
                """,
        };
        var material = new ShaderMaterial { Shader = shader };
        material.SetMeta(Visuals.TransparentMeta, true);
        return material;
    }

    private static ShaderMaterial CreateSimulElementalBeamMaterial()
    {
        var shader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled;
                varying float v_mode;
                varying float v_seed;

                void vertex() {
                    v_mode = UV2.x;
                    v_seed = UV2.y;
                }

                void fragment() {
                    vec3 baseCol = COLOR.rgb;
                    float baseA = COLOR.a;
                    vec3 outRgb = baseCol;
                    float outA = baseA;

                    if (v_mode < 0.5) {
                        float tq = floor(TIME * 14.0);
                        float jag = (sin(UV.x * 13.0 + tq * 3.7 + v_seed) * 0.52
                                   + sin(UV.x * 27.0 - tq * 5.3 + v_seed * 2.1) * 0.30
                                   + sin(UV.x * 46.0 + tq * 8.1) * 0.18) * 0.24;
                        float dist = abs(UV.y - 0.5 - jag);
                        float core = smoothstep(0.09, 0.015, dist);
                        float halo = smoothstep(0.46, 0.04, dist);
                        outRgb = mix(baseCol * 1.35, vec3(0.95, 0.99, 1.0) * 2.25, core);
                        outA = clamp(halo * 0.65 + core * 0.95, 0.0, 1.0) * baseA;
                    } else {
                        float d = abs(UV.y - 0.5) * 2.0;
                        float core = exp(-d * d * 5.2);
                        float pulse = pow(0.5 + 0.5 * sin(UV.x * 4.5 - TIME * 4.8 + v_seed), 5.0);
                        outRgb = mix(baseCol * 1.25, vec3(1.0, 0.94, 0.82) * 1.65, core * (0.22 + 0.55 * pulse));
                        outA = clamp(core * (0.50 + 0.72 * pulse), 0.0, 1.0) * baseA;
                    }

                    ALBEDO = outRgb;
                    ALPHA = clamp(outA, 0.0, 1.0);
                }
                """,
        };
        var material = new ShaderMaterial { Shader = shader };
        material.SetMeta(Visuals.TransparentMeta, true);
        return material;
    }

    private static ShaderMaterial CreateSimulSpriteMaterial(bool additive)
    {
        string blend = additive ? "blend_add" : "blend_mix";
        string hdrMul = additive ? "1.45" : "1.05";
        var shader = new Shader
        {
            Code = $$"""
                shader_type spatial;
                render_mode unshaded, {{blend}}, depth_draw_never, cull_disabled, shadows_disabled;
                varying float v_shape;
                varying float v_seed;
                varying float v_life_alpha;

                void vertex() {
                    v_shape = NORMAL.y;
                    v_seed = UV2.y;
                    float motion = UV2.x;
                    vec3 center = VERTEX;

                    if (motion >= 0.5 && motion < 1.5) {
                        float cyc = fract(TIME * 0.34 + UV2.y * 0.23);
                        center.y += cyc * 0.36;
                        center.x += sin(TIME * 2.1 + UV2.y * 1.7) * 0.07;
                        center.z += cos(TIME * 1.8 + UV2.y * 2.3) * 0.07;
                        v_life_alpha = smoothstep(0.0, 0.18, cyc) * smoothstep(1.0, 0.68, cyc);
                    } else {
                        v_life_alpha = 1.0;
                    }

                    mat4 inv_m = inverse(MODEL_MATRIX);
                    vec3 cam_r = normalize((inv_m * vec4(INV_VIEW_MATRIX[0].xyz, 0.0)).xyz);
                    vec3 cam_u = normalize((inv_m * vec4(INV_VIEW_MATRIX[1].xyz, 0.0)).xyz);
                    float ang = NORMAL.z + (motion >= 0.5 ? sin(TIME * 1.8 + UV2.y) * 0.35 : 0.0);
                    vec2 c = (UV - 0.5) * 2.0;
                    float cs = cos(ang);
                    float sn = sin(ang);
                    vec2 rc = vec2(c.x * cs - c.y * sn, c.x * sn + c.y * cs);
                    VERTEX = center + (cam_r * rc.x + cam_u * rc.y) * NORMAL.x;
                }

                void fragment() {
                    vec2 p = (UV - 0.5) * 2.0;
                    float r = length(p);
                    vec3 baseCol = COLOR.rgb;
                    float baseA = COLOR.a * v_life_alpha;
                    float shapeA = 0.0;
                    float coreGlow = 0.0;

                    if (v_shape < 0.5) {
                        shapeA = exp(-r * r * 3.8) * smoothstep(1.0, 0.75, r);
                        coreGlow = exp(-r * r * 12.0);
                    } else if (v_shape < 1.5) {
                        float star = exp(-abs(p.x) * 8.0 - abs(p.y) * 1.7) + exp(-abs(p.y) * 8.0 - abs(p.x) * 1.7);
                        float orb = exp(-r * r * 7.5) * 0.85;
                        shapeA = clamp(star + orb, 0.0, 1.0) * smoothstep(1.0, 0.65, r);
                        coreGlow = exp(-r * r * 14.0);
                    } else {
                        float arch = (1.0 - p.y * p.y) * 0.52;
                        float leaf = smoothstep(0.08, -0.02, abs(p.x) * 1.35 - arch) * smoothstep(0.92, 0.72, abs(p.y));
                        float vein = smoothstep(0.09, 0.0, abs(p.x)) * leaf * 0.5;
                        shapeA = leaf;
                        coreGlow = vein;
                    }

                    vec3 rgb = mix(baseCol * {{hdrMul}}, vec3(1.0, 0.98, 0.92) * ({{hdrMul}} + 0.45), coreGlow);
                    ALBEDO = rgb;
                    ALPHA = clamp(shapeA * baseA, 0.0, 1.0);
                }
                """,
        };
        var material = new ShaderMaterial { Shader = shader };
        material.SetMeta(Visuals.TransparentMeta, true);
        return material;
    }

    // ---------- 基础合批（供 BoardView.SimulShow 战斗/围杀演出复用，勿删改签名） ----------

    private sealed class VfxBatch
    {
        public readonly SurfaceTool Alpha = new();
        public readonly SurfaceTool Additive = new();
        public bool HasAlpha;
        public bool HasAdditive;

        public VfxBatch()
        {
            Alpha.Begin(Mesh.PrimitiveType.Triangles);
            Additive.Begin(Mesh.PrimitiveType.Triangles);
        }

        public void CommitInto(Node3D parent, string alphaName, string addName)
        {
            if (HasAlpha)
            {
                ArrayMesh? alphaMesh = Alpha.Commit();
                if (alphaMesh is not null)
                {
                    parent.AddChild(new MeshInstance3D
                    {
                        Name = alphaName,
                        Mesh = alphaMesh,
                        MaterialOverride = SimulFieldAlphaMaterial,
                        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    });
                }
            }

            if (HasAdditive)
            {
                ArrayMesh? addMesh = Additive.Commit();
                if (addMesh is not null)
                {
                    parent.AddChild(new MeshInstance3D
                    {
                        Name = addName,
                        Mesh = addMesh,
                        MaterialOverride = SimulFieldAdditiveMaterial,
                        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    });
                }
            }
        }
    }

    // ---------- 秘法电弧与漂浮萤火/花瓣/星尘轻量合批 ----------

    private sealed class RichVfxBatch
    {
        public readonly SurfaceTool Beam = new();
        public readonly SurfaceTool SpriteAdd = new();
        public readonly SurfaceTool SpriteAlpha = new();
        public bool HasBeam;
        public bool HasSpriteAdd;
        public bool HasSpriteAlpha;

        public RichVfxBatch()
        {
            Beam.Begin(Mesh.PrimitiveType.Triangles);
            SpriteAdd.Begin(Mesh.PrimitiveType.Triangles);
            SpriteAlpha.Begin(Mesh.PrimitiveType.Triangles);
        }

        public bool HasAny => HasBeam || HasSpriteAdd || HasSpriteAlpha;

        public void CommitInto(Node3D parent, string prefix)
        {
            CommitOne(parent, $"{prefix}Beam", Beam, HasBeam, SimulElementalBeamMaterial);
            CommitOne(parent, $"{prefix}SpriteAdd", SpriteAdd, HasSpriteAdd, SimulSpriteAddMaterial);
            CommitOne(parent, $"{prefix}SpriteAlpha", SpriteAlpha, HasSpriteAlpha, SimulSpriteAlphaMaterial);
        }

        private static void CommitOne(Node3D parent, string name, SurfaceTool st, bool hasGeo, Material material)
        {
            if (!hasGeo)
            {
                return;
            }

            ArrayMesh? mesh = st.Commit();
            if (mesh is not null)
            {
                parent.AddChild(new MeshInstance3D
                {
                    Name = name,
                    Mesh = mesh,
                    MaterialOverride = material,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                });
            }
        }
    }

    private static float PhaseSeed(Coord c, int salt = 0) =>
        ((c.X * 1.37f) + (c.Y * 2.19f) + (salt * 0.73f)) % 6.283f;

    private static void EmitFxVertex(SurfaceTool st, Vector3 pos, Vector3 normal, Color color, Vector2 uv, Vector2 uv2)
    {
        st.SetColor(color);
        st.SetUV(uv);
        st.SetUV2(uv2);
        st.SetNormal(normal);
        st.AddVertex(pos);
    }

    private static void AddFxTri(
        SurfaceTool st,
        ref bool hasGeo,
        Vector3 a,
        Vector3 b,
        Vector3 c,
        Vector3 normal,
        Color color,
        Vector2 uvA,
        Vector2 uvB,
        Vector2 uvC,
        float mode,
        float phase)
    {
        var uv2 = new Vector2(mode, phase);
        EmitFxVertex(st, a, normal, color, uvA, uv2);
        EmitFxVertex(st, b, normal, color, uvB, uv2);
        EmitFxVertex(st, c, normal, color, uvC, uv2);
        hasGeo = true;
    }

    private static void AddFxQuad(
        SurfaceTool st,
        ref bool hasGeo,
        Vector3 a,
        Vector3 b,
        Vector3 c,
        Vector3 d,
        Vector3 normal,
        Color color,
        Vector2 uvA,
        Vector2 uvB,
        Vector2 uvC,
        Vector2 uvD,
        float mode,
        float phase)
    {
        AddFxTri(st, ref hasGeo, a, b, c, normal, color, uvA, uvB, uvC, mode, phase);
        AddFxTri(st, ref hasGeo, a, c, d, normal, color, uvA, uvC, uvD, mode, phase);
    }

    private static void AddFxRibbon(
        SurfaceTool st,
        ref bool hasGeo,
        Vector3 from,
        Vector3 to,
        float halfWidth,
        Color color,
        float mode,
        float phase,
        float uStart = 0f,
        float uEnd = 1f)
    {
        Vector3 delta = to - from;
        Vector2 planar = new(delta.X, delta.Z);
        if (planar.LengthSquared() < 0.00001f)
        {
            return;
        }

        Vector2 side2 = new Vector2(-planar.Y, planar.X).Normalized() * halfWidth;
        Vector3 side = new(side2.X, 0f, side2.Y);
        AddFxQuad(
            st,
            ref hasGeo,
            from - side,
            to - side,
            to + side,
            from + side,
            Vector3.Up,
            color,
            new Vector2(uStart, 0f),
            new Vector2(uEnd, 0f),
            new Vector2(uEnd, 1f),
            new Vector2(uStart, 1f),
            mode,
            phase);
    }

    private static void AddFxFlatRing(
        SurfaceTool st,
        ref bool hasGeo,
        Vector3 center,
        float inner,
        float outer,
        float lift,
        Color color,
        int segments,
        float mode,
        float phase,
        float startAngle = 0f)
    {
        float y = center.Y + lift;
        for (int i = 0; i < segments; i++)
        {
            float u0 = (float)i / segments;
            float u1 = (float)(i + 1) / segments;
            float a0 = startAngle + (Mathf.Tau * u0);
            float a1 = startAngle + (Mathf.Tau * u1);
            Vector3 i0 = new(center.X + (MathF.Cos(a0) * inner), y, center.Z + (MathF.Sin(a0) * inner));
            Vector3 o0 = new(center.X + (MathF.Cos(a0) * outer), y, center.Z + (MathF.Sin(a0) * outer));
            Vector3 o1 = new(center.X + (MathF.Cos(a1) * outer), y, center.Z + (MathF.Sin(a1) * outer));
            Vector3 i1 = new(center.X + (MathF.Cos(a1) * inner), y, center.Z + (MathF.Sin(a1) * inner));
            AddFxQuad(
                st,
                ref hasGeo,
                i0,
                o0,
                o1,
                i1,
                Vector3.Up,
                color,
                new Vector2(u0 * 2f, 0f),
                new Vector2(u0 * 2f, 1f),
                new Vector2(u1 * 2f, 1f),
                new Vector2(u1 * 2f, 0f),
                mode,
                phase);
        }
    }

    private static void AddFxOctaDiamond(
        SurfaceTool st,
        ref bool hasGeo,
        Vector3 center,
        float radiusX,
        float radiusY,
        Color color,
        float mode,
        float phase)
    {
        Vector3 top = center + new Vector3(0f, radiusY, 0f);
        Vector3 bot = center - new Vector3(0f, radiusY, 0f);
        Vector3 px = center + new Vector3(radiusX, 0f, 0f);
        Vector3 nx = center - new Vector3(radiusX, 0f, 0f);
        Vector3 pz = center + new Vector3(0f, 0f, radiusX);
        Vector3 nz = center - new Vector3(0f, 0f, radiusX);
        Vector2 u0 = new(0.5f, 1f);
        Vector2 u1 = new(0f, 0.5f);
        Vector2 u2 = new(1f, 0.5f);
        Vector2 ub = new(0.5f, 0f);

        AddFxTri(st, ref hasGeo, top, px, pz, Vector3.Up, color, u0, u1, u2, mode, phase);
        AddFxTri(st, ref hasGeo, top, pz, nx, Vector3.Up, color, u0, u1, u2, mode, phase);
        AddFxTri(st, ref hasGeo, top, nx, nz, Vector3.Up, color, u0, u1, u2, mode, phase);
        AddFxTri(st, ref hasGeo, top, nz, px, Vector3.Up, color, u0, u1, u2, mode, phase);
        AddFxTri(st, ref hasGeo, bot, pz, px, Vector3.Down, color, ub, u2, u1, mode, phase);
        AddFxTri(st, ref hasGeo, bot, nx, pz, Vector3.Down, color, ub, u2, u1, mode, phase);
        AddFxTri(st, ref hasGeo, bot, nz, nx, Vector3.Down, color, ub, u2, u1, mode, phase);
        AddFxTri(st, ref hasGeo, bot, px, nz, Vector3.Down, color, ub, u2, u1, mode, phase);
    }

    private static void AddFxArcBeam(
        SurfaceTool st,
        ref bool hasGeo,
        Vector3 p0,
        Vector3 p1,
        float arcHeight,
        float halfWidth,
        int steps,
        Color color,
        float mode,
        float phase)
    {
        float baseMaxY = Math.Max(p0.Y, p1.Y);
        Vector3 prev = p0;
        for (int i = 1; i <= steps; i++)
        {
            float t0 = (float)(i - 1) / steps;
            float t1 = (float)i / steps;
            Vector3 cur = p0.Lerp(p1, t1);
            cur.Y = Mathf.Lerp(p0.Y, p1.Y, t1) + ((baseMaxY - Math.Max(p0.Y, p1.Y) + arcHeight) * MathF.Sin(t1 * MathF.PI));
            AddFxRibbon(st, ref hasGeo, prev, cur, halfWidth, color, mode, phase, t0 * 2f, t1 * 2f);
            prev = cur;
        }
    }

    private static void AddFxBurstSparks(
        SurfaceTool st,
        ref bool hasGeo,
        Vector3 origin,
        int count,
        float radius,
        float riseY,
        float size,
        Color color,
        float progress,
        float seed)
    {
        if (color.A <= 0.01f || progress <= 0.01f)
        {
            return;
        }

        for (int i = 0; i < count; i++)
        {
            float angle = seed + (Mathf.Tau * i / count);
            float dist = radius * (0.35f + (0.65f * progress));
            float arcY = MathF.Sin(progress * MathF.PI) * riseY;
            Vector3 pos = origin + new Vector3(MathF.Cos(angle) * dist, 0.14f + arcY, MathF.Sin(angle) * dist);
            float s = size * (1f - (progress * 0.45f));
            AddFxOctaDiamond(st, ref hasGeo, pos, s, s * 1.45f, color, mode: 4f, phase: seed + i);
        }
    }

    private static void AddCrossedBeam(
        SurfaceTool st,
        ref bool hasGeo,
        Vector3 p0,
        Vector3 p1,
        float arcHeight,
        float halfWidth,
        int steps,
        Color color,
        float mode,
        float seed)
    {
        if (color.A <= 0.01f)
        {
            return;
        }

        float baseMaxY = Math.Max(p0.Y, p1.Y);
        Vector3 prev = p0;
        Vector3 vHalf = new(0f, halfWidth, 0f);
        for (int i = 1; i <= steps; i++)
        {
            float t0 = (float)(i - 1) / steps;
            float t1 = (float)i / steps;
            Vector3 cur = p0.Lerp(p1, t1);
            cur.Y = Mathf.Lerp(p0.Y, p1.Y, t1) + ((baseMaxY - Math.Max(p0.Y, p1.Y) + arcHeight) * MathF.Sin(t1 * MathF.PI));

            Vector3 delta = cur - prev;
            Vector2 planar = new(delta.X, delta.Z);
            if (planar.LengthSquared() >= 0.00001f)
            {
                Vector2 side2 = new Vector2(-planar.Y, planar.X).Normalized() * halfWidth;
                Vector3 hHalf = new(side2.X, 0f, side2.Y);
                float u0 = t0 * 2f;
                float u1 = t1 * 2f;
                AddFxQuad(st, ref hasGeo, prev - hHalf, cur - hHalf, cur + hHalf, prev + hHalf, Vector3.Up, color, new Vector2(u0, 0f), new Vector2(u1, 0f), new Vector2(u1, 1f), new Vector2(u0, 1f), mode, seed);
                AddFxQuad(st, ref hasGeo, prev - vHalf, cur - vHalf, cur + vHalf, prev + vHalf, Vector3.Right, color, new Vector2(u0, 0f), new Vector2(u1, 0f), new Vector2(u1, 1f), new Vector2(u0, 1f), mode, seed);
            }

            prev = cur;
        }
    }

    private static void AddBillboardSprite(
        SurfaceTool st,
        ref bool hasGeo,
        Vector3 worldCenter,
        float halfSize,
        float shapeId,
        float angle,
        Color color,
        float motionMode,
        float seed)
    {
        if (color.A <= 0.01f || halfSize <= 0.002f)
        {
            return;
        }

        var packed = new Vector3(halfSize, shapeId, angle);
        AddFxQuad(
            st,
            ref hasGeo,
            worldCenter,
            worldCenter,
            worldCenter,
            worldCenter,
            packed,
            color,
            new Vector2(0f, 0f),
            new Vector2(1f, 0f),
            new Vector2(1f, 1f),
            new Vector2(0f, 1f),
            motionMode,
            seed);
    }

    private Vector3 EdgeMidpoint(FenceEdge edge) => (CenterOf(edge.A) + CenterOf(edge.B)) * 0.5f;

    private Vector3 EdgeTangent(FenceEdge edge)
    {
        Vector3 pa = CenterOf(edge.A);
        Vector3 pb = CenterOf(edge.B);
        Vector3 dir = pb - pa;
        Vector2 planar = new(-dir.Z, dir.X);
        if (planar.LengthSquared() < 0.0001f)
        {
            return Vector3.Right;
        }

        planar = planar.Normalized();
        return new Vector3(planar.X, 0f, planar.Y);
    }

    private Vector3 TerraformTargetWorld(SimulTerraformOp op) =>
        op.Kind is SimulTerraformKind.AddFence or SimulTerraformKind.RemoveFence
            ? EdgeMidpoint(op.Edge)
            : CenterOf(op.Cell);

    // ---------- 棋子本体触发联动（轻弹 + 边缘高光闪一下） ----------

    private void ApplyResonancePieceReactions(SimulResonancePlan res, float p)
    {
        var reactors = new Dictionary<Coord, Color>();
        void Mark(Coord c, Color col) => reactors.TryAdd(c, col);

        foreach (SimulTerraformOutcome tf in res.AppliedTerraforms)
        {
            Color tfCol = TerraformBlueprintColorOf(tf.Recipe);
            foreach (Coord a in tf.Anchors)
            {
                Mark(a, tfCol);
            }
        }

        foreach (SimulLineEffect line in res.NewLines)
        {
            Color col = LineColorOf(line.Kind, line.Owner);
            Mark(line.Start, col);
            Mark(line.End, col);
        }

        foreach (SimulSanctuaryEffect s in res.NewSanctuaries)
        {
            Color col = Visuals.FactionColorOf(s.Owner).Lerp(new Color(1f, 0.90f, 0.42f), 0.55f);
            Mark(s.A, col);
            Mark(s.B, col);
            Mark(s.C, col);
        }

        foreach (SimulComboEffect combo in res.NewCombos)
        {
            Color col = ComboColorOf(combo.Kind, combo.Owner);
            Mark(combo.Primary, col);
            Mark(combo.Secondary, col);
        }

        foreach (SimulAuraEffect aura in res.NewAuras)
        {
            Color col = AuraColorOf(aura.Kind, aura.Owner, 1f);
            foreach (Coord a in aura.Anchors)
            {
                Mark(a, col);
            }
        }

        float hop = p is >= 0.14f and <= 0.58f
            ? MathF.Sin(((p - 0.14f) / 0.44f) * MathF.PI)
            : 0f;
        float flashMix = p < 0.08f || p > 0.84f
            ? 0f
            : p <= 0.34f
                ? ((p - 0.08f) / 0.26f) * 0.56f
                : (1f - ((p - 0.34f) / 0.50f)) * 0.56f;

        foreach ((Coord coord, Color accent) in reactors)
        {
            if (!_boardPieces.TryGetValue(coord, out PieceNode? pn) || !GodotObject.IsInstanceValid(pn.Node))
            {
                continue;
            }

            _posedBoardPieces.Add(coord);
            pn.Node.Position = CenterOf(coord) + new Vector3(0f, hop * 0.18f, 0f);
            pn.Node.Scale = new Vector3(1f - (hop * 0.04f), 1f + (hop * 0.11f), 1f - (hop * 0.04f));
            PieceModels.ApplyVisualState(pn.Node, 1f, accent.Lerp(Colors.White, 0.35f), flashMix);
        }
    }

    // ---------- Phase 2.5 触发入口与 Phase 3 崩解入口 ----------

    private void EmitResonanceTriggerFx(SimulResonancePlan res, int permille, ref int shakePermille)
    {
        float p = Math.Clamp(permille / 1000f, 0f, 1f);
        ApplyResonancePieceReactions(res, p);
        BuildResonanceTriggerProps(_simulShowRoot!, res, p, ref shakePermille);
    }

    private void EmitCollapseVfx(SimulFieldCollapsePlan collapsed, int permille)
    {
        float p = Math.Clamp(permille / 1000f, 0f, 1f);
        BuildCollapseDebrisProps(_simulShowRoot!, collapsed, p);
    }
}
