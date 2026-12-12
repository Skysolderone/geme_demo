using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Siege.Core.Board;
using Siege.Core.Simul;
using Siege.Presentation.Show;
using Siege.Presentation.Visibility;

namespace Siege.Godot;

public sealed partial class BoardView
{
    private Node3D? _simulShowRoot;

    /// <summary>把世界坐标投影到屏幕像素（在相机背后返回 <c>null</c>）。</summary>
    public Vector2? ProjectWorld(Vector3 worldPos) =>
        Camera.IsPositionBehind(worldPos) ? null : Camera.UnprojectPosition(worldPos);

    /// <summary>把某格顶部锚点投影到屏幕像素，供结算演出浮动标签定位。</summary>
    public Vector2? ProjectCellTop(Coord coord, float yLift = 0.9f) =>
        ProjectWorld(CenterOf(coord) + new Vector3(0f, yLift, 0f));

    /// <summary>每帧绘制两段六阶段回合结算演出的 3D 临时物件（光柱、预兆双剑、聚光遮罩、支援连线、独立冲突体、围杀环、领地与信物高亮）。</summary>
    public void ApplySimulShow(SimulPresentationState state, DefaultBoardView board)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(board);

        EnsureSimulShowRoot();
        ClearChildren(_simulShowRoot!);

        if (state.Phase == SimulPhaseKind.None)
        {
            SetShake(null);
            return;
        }

        int shakePermille = 0;

        // 1. 撞车预兆格：交叉双剑菱形环
        foreach (Coord omenCoord in state.ActiveOmenCoords)
        {
            AddOmenBeacon(omenCoord);
        }

        // 2. Phase 1：顺位落子光柱 + 单位轻跃 / 要塞重坠与微震
        foreach (SimulActiveWaveItem item in state.ActiveWaveItems)
        {
            float t = Math.Clamp(item.ProgressPermille / 1000f, 0f, 1f);
            Vector3 target = CenterOf(item.Coord);
            Color color = Visuals.FactionColorOf(item.Owner);

            var pillarMesh = new CylinderMesh
            {
                TopRadius = item.IsBuilding ? 0.36f : 0.24f,
                BottomRadius = item.IsBuilding ? 0.42f : 0.28f,
                Height = 1.8f,
                RadialSegments = 12,
            };
            var pillarMat = new StandardMaterial3D
            {
                AlbedoColor = color with { A = (1f - (t * 0.7f)) * 0.42f },
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            };
            _simulShowRoot!.AddChild(new MeshInstance3D
            {
                Mesh = pillarMesh,
                MaterialOverride = pillarMat,
                Position = target + new Vector3(0f, 0.9f, 0f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });

            if (!item.IsContested || t < 0.7f)
            {
                Node3D ghostPiece = BuildPiece(new Occupant(item.Owner, item.Type), 100);
                float lift = item.IsBuilding
                    ? (1f - (t * t)) * 1.15f
                    : MathF.Sin(t * MathF.PI) * 0.45f;
                ghostPiece.Position = target + new Vector3(0f, lift, 0f);
                float sc = 0.55f + (0.45f * t);
                ghostPiece.Scale = new Vector3(sc, sc, sc);
                _simulShowRoot.AddChild(ghostPiece);
            }

            if (item.IsBuilding && t >= 0.7f)
            {
                shakePermille = Math.Max(shakePermille, (int)((1f - ((t - 0.7f) / 0.3f)) * 750f));
            }
        }

        // 3. Phase 2：冲突战非参战区压暗、支援连线与独立 2–4 个冲突演员
        if (state.ActiveConflict is { } conf)
        {
            AddConflictDimAndFocus(board, conf);
            AddConflictSupportArcs(conf);
            AddConflictActors(conf, ref shakePermille);
        }

        // 3.5. Phase 2.5：场域共鸣与永久改地脉冲环
        if (state.ActiveResonance is { } res)
        {
            float p = Math.Clamp(state.ResonancePermille / 1000f, 0f, 1f);
            float pulseAlpha = MathF.Sin(p * MathF.PI) * 0.88f;
            foreach (SimulTerraformOutcome tf in res.Terraforms)
            {
                Color tint = Visuals.FactionColorOf(tf.Player) with { A = pulseAlpha };
                AddRingMarker(tf.Op.Cell, 0.36f + (p * 0.24f), tint, yLift: 0.085f);
                foreach (Coord anchor in tf.Anchors)
                {
                    AddRingMarker(anchor, 0.28f + (p * 0.14f), tint with { A = pulseAlpha * 0.65f }, yLift: 0.06f);
                }
            }

            if (p >= 0.45f)
            {
                shakePermille = Math.Max(shakePermille, (int)((1f - p) * 420f));
            }
        }

        // 4. Phase 3：围杀/自绝脉冲环
        if (state.ActiveCapture is { } cap)
        {
            float p = Math.Clamp(cap.ProgressPermille / 1000f, 0f, 1f);
            Color capColor = cap.SelfCapture ? new Color(0.95f, 0.58f, 0.22f, (1f - p) * 0.85f) : new Color(0.95f, 0.24f, 0.22f, (1f - p) * 0.85f);
            foreach (Coord cell in cap.Cells)
            {
                AddRingMarker(cell, 0.34f + (p * 0.22f), capColor, yLift: 0.06f);
            }
        }

        // 5. Phase 4：活形锁定与信物变化光柱
        if (state.ActiveTerritoryRelic is { } tr)
        {
            float p = Math.Clamp(state.TerritoryRelicPermille / 1000f, 0f, 1f);
            float alpha = MathF.Sin(p * MathF.PI) * 0.72f;
            foreach ((Coord c, PlayerId owner) in tr.LockedAdded)
            {
                AddRingMarker(c, 0.40f, Visuals.FactionColorOf(owner) with { A = alpha }, yLift: 0.05f);
            }

            foreach (var gain in tr.Picked)
            {
                if (gain.Cell is { } cell)
                {
                    AddRingMarker(cell, 0.44f, new Color(0.98f, 0.82f, 0.32f, alpha), yLift: 0.08f);
                }
            }

            foreach (var lost in tr.Dropped)
            {
                if (lost.Cell is { } cell)
                {
                    AddRingMarker(cell, 0.44f, new Color(0.90f, 0.30f, 0.28f, alpha), yLift: 0.08f);
                }
            }
        }

        SetShake(shakePermille > 0 ? shakePermille : null);
    }

    /// <summary>清空并销毁所有回合结算演出的 3D 临时节点与镜头震动。</summary>
    public void ClearSimulShow()
    {
        if (_simulShowRoot is not null && GodotObject.IsInstanceValid(_simulShowRoot))
        {
            _simulShowRoot.QueueFree();
        }

        _simulShowRoot = null;
        SetShake(null);
    }

    private void EnsureSimulShowRoot()
    {
        if (_simulShowRoot is null || !GodotObject.IsInstanceValid(_simulShowRoot))
        {
            _simulShowRoot = new Node3D { Name = "SimulShowRoot" };
            AddChild(_simulShowRoot);
        }
    }

    private void AddOmenBeacon(Coord coord)
    {
        Vector3 pos = CenterOf(coord) + new Vector3(0f, 0.48f, 0f);
        var amber = new Color(0.98f, 0.74f, 0.22f, 0.92f);
        var mat = new StandardMaterial3D
        {
            AlbedoColor = amber,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        };
        var blade = new BoxMesh { Size = new Vector3(0.54f, 0.055f, 0.075f) };
        _simulShowRoot!.AddChild(new MeshInstance3D
        {
            Mesh = blade,
            MaterialOverride = mat,
            Position = pos,
            RotationDegrees = new Vector3(0f, 45f, 28f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        _simulShowRoot.AddChild(new MeshInstance3D
        {
            Mesh = blade,
            MaterialOverride = mat,
            Position = pos,
            RotationDegrees = new Vector3(0f, -45f, 28f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        AddRingMarker(coord, 0.43f, amber with { A = 0.65f }, yLift: 0.045f);
    }

    private void AddConflictDimAndFocus(DefaultBoardView board, SimulActiveConflictState conf)
    {
        float dimAlpha = Math.Clamp(conf.DimPermille / 1000f, 0f, 1f) * 0.46f;
        if (dimAlpha <= 0.01f)
        {
            return;
        }

        // 只使用独立材质画在非参战棋格上方，绝不修改共享地形/模型材质。
        HashSet<Coord> lit = [conf.Coord, .. conf.ActiveSupportCells];
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        float half = BoardGeometry.CellSize * 0.48f;
        foreach (BoardCellView cell in board.Cells)
        {
            if (lit.Contains(cell.Coord))
            {
                continue;
            }

            Vector3 c = CenterOf(cell.Coord);
            float y = c.Y + 0.028f;
            Vector3 a = new(c.X - half, y, c.Z - half);
            Vector3 b = new(c.X + half, y, c.Z - half);
            Vector3 d = new(c.X + half, y, c.Z + half);
            Vector3 e = new(c.X - half, y, c.Z + half);
            foreach (Vector3 v in new[] { a, b, d, a, d, e })
            {
                st.SetNormal(Vector3.Up);
                st.AddVertex(v);
            }
        }

        ArrayMesh? mesh = st.Commit();
        if (mesh is not null)
        {
            var dimMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.05f, 0.06f, 0.11f, dimAlpha),
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            };
            _simulShowRoot!.AddChild(new MeshInstance3D
            {
                Mesh = mesh,
                MaterialOverride = dimMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }

        AddRingMarker(conf.Coord, 0.46f, new Color(1f, 0.84f, 0.34f, 0.92f), yLift: 0.05f);
    }

    private void AddConflictSupportArcs(SimulActiveConflictState conf)
    {
        if (conf.ActiveSupportCells.IsDefaultOrEmpty)
        {
            return;
        }

        Vector3 target = CenterOf(conf.Coord) + new Vector3(0f, 0.25f, 0f);
        Color arcColor = new Color(0.45f, 0.88f, 1f, 0.88f);
        var sphere = new SphereMesh { Radius = 0.055f, Height = 0.11f, RadialSegments = 8, Rings = 4 };
        var mat = new StandardMaterial3D
        {
            AlbedoColor = arcColor,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        };

        foreach (Coord src in conf.ActiveSupportCells)
        {
            AddRingMarker(src, 0.40f, arcColor, yLift: 0.05f);
            Vector3 from = CenterOf(src) + new Vector3(0f, 0.25f, 0f);
            for (int i = 1; i <= 5; i++)
            {
                float s = i / 6f;
                Vector3 p = from.Lerp(target, s) + new Vector3(0f, MathF.Sin(s * MathF.PI) * 0.55f, 0f);
                _simulShowRoot!.AddChild(new MeshInstance3D
                {
                    Mesh = sphere,
                    MaterialOverride = mat,
                    Position = p,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                });
            }
        }
    }

    private void AddConflictActors(SimulActiveConflictState conf, ref int shakePermille)
    {
        int count = conf.Entrants.Length;
        if (count == 0 || conf.SubStage == SimulConflictSubStage.ZoomOut)
        {
            return;
        }

        Vector3 center = CenterOf(conf.Coord);
        float clashT = Math.Clamp(conf.ClashProgressPermille / 1000f, 0f, 1f);
        float claimT = Math.Clamp(conf.ClaimProgressPermille / 1000f, 0f, 1f);

        for (int i = 0; i < count; i++)
        {
            SimulActiveConflictEntrant entrant = conf.Entrants[i];
            // 已进入 Claim 且败者已被击退清除，胜者已由正式盘面（或在 Claim 末尾）承接
            if (conf.SubStage == SimulConflictSubStage.Claim && !entrant.IsWinner)
            {
                continue;
            }

            float angle = ((float)i / count) * Mathf.Tau - (Mathf.Pi * 0.5f);
            Vector3 dir = new(MathF.Cos(angle), 0f, MathF.Sin(angle));
            float radius = count switch
            {
                2 => 0.34f,
                3 => 0.36f,
                _ => 0.38f,
            };

            Vector3 offset = dir * radius;
            float fade = 0f;
            if (conf.SubStage == SimulConflictSubStage.Clash)
            {
                if (clashT < 0.45f)
                {
                    float lunge = clashT / 0.45f;
                    offset = dir * (radius * (1f - (0.7f * lunge)));
                }
                else
                {
                    float recoil = (clashT - 0.45f) / 0.55f;
                    if (entrant.IsWinner)
                    {
                        offset = dir * (radius * 0.3f * (1f - recoil));
                    }
                    else
                    {
                        offset = dir * (radius * (0.3f + (0.95f * recoil)));
                        fade = recoil;
                    }
                }

                if (clashT is >= 0.4f and <= 0.65f)
                {
                    shakePermille = Math.Max(shakePermille, 820);
                }
            }
            else if (conf.SubStage == SimulConflictSubStage.Claim)
            {
                offset = Vector3.Zero;
                if (claimT >= 0.99f)
                {
                    continue;
                }
            }

            Node3D actor = BuildPiece(new Occupant(entrant.Player, entrant.Type), 100);
            actor.Position = center + offset + new Vector3(0f, 0.04f, 0f);
            float actorScale = entrant.IsWinner && conf.SubStage == SimulConflictSubStage.Claim ? 1.0f : 0.88f;
            actor.Scale = new Vector3(actorScale, actorScale, actorScale);
            if (fade > 0f)
            {
                SetTransparency(actor, fade);
            }

            _simulShowRoot!.AddChild(actor);
        }
    }

    private void AddRingMarker(Coord coord, float radius, Color color, float yLift)
    {
        Vector3 pos = CenterOf(coord) + new Vector3(0f, yLift, 0f);
        var ring = new TorusMesh
        {
            InnerRadius = Math.Max(0.05f, radius - 0.055f),
            OuterRadius = radius,
            Rings = 18,
            RingSegments = 8,
        };
        var mat = new StandardMaterial3D
        {
            AlbedoColor = color,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        };
        _simulShowRoot!.AddChild(new MeshInstance3D
        {
            Mesh = ring,
            MaterialOverride = mat,
            Position = pos,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    private static void ClearChildren(Node parent)
    {
        foreach (Node child in parent.GetChildren())
        {
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }
}
