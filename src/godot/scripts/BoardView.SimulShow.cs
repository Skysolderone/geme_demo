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
    private Node3D? _simulActorsRoot;
    private readonly Dictionary<string, ShowActor> _simulActors = [];
    private readonly HashSet<Coord> _posedBoardPieces = [];

    private sealed record ShowActor(Node3D Pivot, Node3D Body, Occupant Occupant, bool WaterRing);

    /// <summary>把世界坐标投影到屏幕像素（在相机背后返回 <c>null</c>）。</summary>
    public Vector2? ProjectWorld(Vector3 worldPos) =>
        Camera.IsPositionBehind(worldPos) ? null : Camera.UnprojectPosition(worldPos);

    /// <summary>把某格顶部锚点投影到屏幕像素，供结算演出浮动标签定位。</summary>
    public Vector2? ProjectCellTop(Coord coord, float yLift = 0.9f) =>
        ProjectWorld(CenterOf(coord) + new Vector3(0f, yLift, 0f));

    /// <summary>场景整图重搭（<see cref="Build"/> 已销毁全部子节点）时重置演出池引用。</summary>
    internal void ResetSimulActorStateOnBuild()
    {
        _simulActorsRoot = null;
        _simulActors.Clear();
        _posedBoardPieces.Clear();
    }

    /// <summary>每帧绘制两段六阶段回合结算演出的 3D 临时物件（光柱、预兆双剑、聚光遮罩、支援连线、池化冲突与围杀演员、打击特效）。</summary>
    public void ApplySimulShow(SimulPresentationState state, DefaultBoardView board)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(board);

        EnsureSimulShowRoot();
        ClearChildren(_simulShowRoot!);
        ResetPosedBoardPieces();

        if (state.Phase == SimulPhaseKind.None)
        {
            PruneUnusedActors([]);
            SetShake(null);
            return;
        }

        HashSet<string> usedActorKeys = [];
        var combatVfx = new VfxBatch();
        int shakePermille = 0;

        // 1. 撞车预兆格：交叉双剑菱形环（碰撞发生时脉冲缩放）
        Dictionary<Coord, int> omenRecoil = [];
        foreach (SimulContestedStandbyItem standby in state.ContestedStandbys)
        {
            if (standby.RecoilPermille > 0)
            {
                omenRecoil[standby.Coord] = Math.Max(omenRecoil.GetValueOrDefault(standby.Coord), standby.RecoilPermille);
            }
        }

        foreach (SimulActiveWaveItem item in state.ActiveWaveItems)
        {
            if (item.CollisionPermille > 0)
            {
                omenRecoil[item.Coord] = Math.Max(omenRecoil.GetValueOrDefault(item.Coord), item.CollisionPermille);
            }
        }

        foreach (Coord omenCoord in state.ActiveOmenCoords)
        {
            AddOmenBeacon(omenCoord, omenRecoil.GetValueOrDefault(omenCoord));
        }

        // 2. Phase 1：顺位落子分化（单位轻跃 / 建筑重坠）与争抢格驻留对峙 + 撞车火花
        ApplyPhase1Animations(state, combatVfx, usedActorKeys, ref shakePermille);

        // 3. Phase 2：冲突战非参战区压暗、支援脉冲光球、以及单位/建筑分化对决演员
        if (state.ActiveConflict is { } conf)
        {
            AddConflictDimAndFocus(board, conf);
            AddConflictSupportArcs(conf, combatVfx);
            AddConflictActors(board, conf, combatVfx, usedActorKeys, ref shakePermille);
        }

        // 4. Phase 2.5：永久改地冲击波与多子场域共鸣亮起
        if (state.ActiveResonance is { } res)
        {
            AddResonanceFx(res, state.ResonancePermille, ref shakePermille);
        }

        // 5. Phase 3：围杀施压前冲脉冲 + 受害者 80 ms 错开倒下/坍塌淡出 + 场域节点崩解碎裂
        if (state.ActiveCapture is { } cap)
        {
            ApplyCaptureAnimations(board, cap, combatVfx, usedActorKeys, ref shakePermille);

            if (state.CollapsingFields is { IsEmpty: false } collapsed)
            {
                AddCollapseFx(collapsed, state.CollapsePermille);
            }
        }

        // 6. Phase 4：活形锁定与信物变化环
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

        combatVfx.CommitInto(_simulShowRoot!, "CombatFxAlpha", "CombatFxAdd");
        PruneUnusedActors(usedActorKeys);
        SetShake(shakePermille > 0 ? shakePermille : null);
    }

    /// <summary>清空并销毁所有回合结算演出的 3D 临时节点、池化演员与镜头震动，并归位受动画偏移的盘面棋子。</summary>
    public void ClearSimulShow()
    {
        ResetPosedBoardPieces();

        if (_simulShowRoot is not null && GodotObject.IsInstanceValid(_simulShowRoot))
        {
            _simulShowRoot.QueueFree();
        }

        if (_simulActorsRoot is not null && GodotObject.IsInstanceValid(_simulActorsRoot))
        {
            _simulActorsRoot.QueueFree();
        }

        _simulShowRoot = null;
        _simulActorsRoot = null;
        _simulActors.Clear();
        SetShake(null);
    }

    private void EnsureSimulShowRoot()
    {
        if (_simulShowRoot is null || !GodotObject.IsInstanceValid(_simulShowRoot))
        {
            _simulShowRoot = new Node3D { Name = "SimulShowRoot" };
            AddChild(_simulShowRoot);
        }

        if (_simulActorsRoot is null || !GodotObject.IsInstanceValid(_simulActorsRoot))
        {
            _simulActorsRoot = new Node3D { Name = "SimulShowActors" };
            AddChild(_simulActorsRoot);
        }
    }

    private void ResetPosedBoardPieces()
    {
        if (_posedBoardPieces.Count == 0)
        {
            return;
        }

        foreach (Coord coord in _posedBoardPieces)
        {
            if (_boardPieces.TryGetValue(coord, out PieceNode? pn) && GodotObject.IsInstanceValid(pn.Node))
            {
                pn.Node.Position = CenterOf(coord);
                pn.Node.Rotation = Vector3.Zero;
                pn.Node.Scale = Vector3.One;
                PieceModels.ApplyVisualState(pn.Node, 1f, Colors.White, 0f);
            }
        }

        _posedBoardPieces.Clear();
    }

    private ShowActor AcquireActor(string key, Occupant occupant, bool waterRing, HashSet<string> usedKeys)
    {
        usedKeys.Add(key);
        if (_simulActors.TryGetValue(key, out ShowActor? existing)
            && GodotObject.IsInstanceValid(existing.Pivot)
            && GodotObject.IsInstanceValid(existing.Body)
            && existing.Occupant == occupant
            && existing.WaterRing == waterRing)
        {
            existing.Pivot.Rotation = Vector3.Zero;
            existing.Pivot.Scale = Vector3.One;
            existing.Body.Position = Vector3.Zero;
            existing.Body.Rotation = Vector3.Zero;
            existing.Body.Scale = Vector3.One;
            return existing;
        }

        if (existing is not null && GodotObject.IsInstanceValid(existing.Pivot))
        {
            existing.Pivot.GetParent()?.RemoveChild(existing.Pivot);
            existing.Pivot.QueueFree();
        }

        var pivot = new Node3D { Name = $"Actor_{key.Replace(':', '_')}" };
        Node3D body = BuildPiece(occupant, 100);
        if (waterRing)
        {
            body.AddChild(WaterRingOf());
        }

        pivot.AddChild(body);
        _simulActorsRoot!.AddChild(pivot);
        var created = new ShowActor(pivot, body, occupant, waterRing);
        _simulActors[key] = created;
        return created;
    }

    private void PruneUnusedActors(HashSet<string> usedKeys)
    {
        if (_simulActors.Count == 0)
        {
            return;
        }

        foreach (string key in _simulActors.Keys.Where(k => !usedKeys.Contains(k)).ToList())
        {
            ShowActor actor = _simulActors[key];
            if (GodotObject.IsInstanceValid(actor.Pivot))
            {
                actor.Pivot.GetParent()?.RemoveChild(actor.Pivot);
                actor.Pivot.QueueFree();
            }

            _simulActors.Remove(key);
        }
    }

    private static float YawToward(Vector3 planarDir)
    {
        Vector2 p = new(planarDir.X, planarDir.Z);
        return p.LengthSquared() > 0.0001f ? MathF.Atan2(p.X, p.Y) : 0f;
    }

    private static float LerpAngleShort(float from, float to, float t)
    {
        float diff = Mathf.Wrap(to - from, -Mathf.Pi, Mathf.Pi);
        return from + (diff * t);
    }

    private void ApplyPhase1Animations(
        SimulPresentationState state,
        VfxBatch combatVfx,
        HashSet<string> usedActorKeys,
        ref int shakePermille)
    {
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
                string key = item.IsContested
                    ? $"contested:{item.Coord.X}:{item.Coord.Y}:{item.ArrivalIndex}"
                    : $"wave:{item.Coord.X}:{item.Coord.Y}";
                ShowActor actor = AcquireActor(key, new Occupant(item.Owner, item.Type), waterRing: false, usedActorKeys);

                float sc = 0.55f + (0.45f * t);
                Vector3 bodyScale = new(sc, sc, sc);
                float lift;
                float pitch = 0f;

                if (item.IsBuilding)
                {
                    lift = (1f - (t * t)) * 1.22f;
                    if (t >= 0.7f)
                    {
                        float landU = (t - 0.7f) / 0.3f;
                        float sq = MathF.Sin(landU * MathF.PI);
                        bodyScale = new Vector3(sc * (1f + (0.11f * sq)), sc * (1f - (0.15f * sq)), sc * (1f + (0.11f * sq)));
                        Color dust = color.Lerp(Colors.White, 0.4f) with { A = (1f - landU) * 0.65f };
                        AddFxFlatRing(combatVfx.Additive, ref combatVfx.HasAdditive, target, 0.24f + (landU * 0.22f), 0.32f + (landU * 0.28f), 0.04f, dust, 14, 4f, PhaseSeed(item.Coord, 1));
                        shakePermille = Math.Max(shakePermille, (int)((1f - landU) * 750f));
                    }
                }
                else
                {
                    lift = MathF.Sin(t * MathF.PI) * 0.48f;
                    pitch = Mathf.DegToRad(14f * (1f - t));
                    if (t >= 0.78f)
                    {
                        float landU = (t - 0.78f) / 0.22f;
                        float sq = MathF.Sin(landU * MathF.PI);
                        bodyScale = new Vector3(sc * (1f + (0.08f * sq)), sc * (1f - (0.10f * sq)), sc * (1f + (0.08f * sq)));
                    }
                }

                actor.Pivot.Position = target;
                actor.Body.Position = new Vector3(0f, lift, 0f);
                actor.Body.Rotation = new Vector3(pitch, 0f, 0f);
                actor.Body.Scale = bodyScale;
                PieceModels.ApplyVisualState(actor.Body, 1f, color.Lerp(Colors.White, 0.5f), t > 0.75f ? (1f - ((t - 0.75f) / 0.25f)) * 0.32f : 0f);
            }

            if (item.CollisionPermille > 0)
            {
                float cp = Math.Clamp(item.CollisionPermille / 1000f, 0f, 1f);
                float seed = PhaseSeed(item.Coord, item.ArrivalIndex + 3);
                Color sparkCol = new(1f, 0.78f, 0.28f, (1f - cp) * 0.95f);
                AddFxBurstSparks(combatVfx.Additive, ref combatVfx.HasAdditive, target, 6, 0.48f, 0.38f, 0.065f, sparkCol, cp, seed);
                AddFxFlatRing(combatVfx.Additive, ref combatVfx.HasAdditive, target, 0.16f + (cp * 0.30f), 0.24f + (cp * 0.34f), 0.06f, sparkCol, 14, 4f, seed);
                shakePermille = Math.Max(shakePermille, (int)((1f - cp) * 480f));
            }
        }

        foreach (SimulContestedStandbyItem standby in state.ContestedStandbys)
        {
            string key = $"contested:{standby.Coord.X}:{standby.Coord.Y}:{standby.SlotIndex}";
            ShowActor actor = AcquireActor(key, new Occupant(standby.Owner, standby.Type), waterRing: false, usedActorKeys);

            int total = Math.Max(2, standby.TotalContenders);
            float angle = ((float)standby.SlotIndex / total) * Mathf.Tau - (Mathf.Pi * 0.5f);
            Vector3 dir = new(MathF.Cos(angle), 0f, MathF.Sin(angle));
            float recoilT = Math.Clamp(standby.RecoilPermille / 1000f, 0f, 1f);
            float recoilPulse = recoilT > 0f ? MathF.Sin(recoilT * MathF.PI) : 0f;
            float radius = 0.26f + (0.10f * recoilPulse);

            Vector3 pos = CenterOf(standby.Coord) + (dir * radius);
            actor.Pivot.Position = pos + new Vector3(0f, 0.04f, 0f);
            actor.Pivot.Rotation = new Vector3(0f, YawToward(-dir), 0f);

            if (standby.IsBuilding)
            {
                float jitterX = recoilT > 0f ? MathF.Sin(recoilT * MathF.Tau * 3f) * 0.032f * (1f - recoilT) : 0f;
                actor.Body.Position = new Vector3(jitterX, 0f, 0f);
                actor.Body.Rotation = new Vector3(Mathf.DegToRad(-7f * recoilPulse), 0f, 0f);
            }
            else
            {
                actor.Body.Position = new Vector3(0f, 0.06f * recoilPulse, 0f);
                actor.Body.Rotation = new Vector3(Mathf.DegToRad(-18f * recoilPulse), 0f, 0f);
            }

            actor.Body.Scale = new Vector3(0.88f, 0.88f, 0.88f);
            float flashMix = recoilT > 0f ? (1f - recoilT) * 0.55f : 0f;
            PieceModels.ApplyVisualState(actor.Body, 1f, new Color(1f, 0.82f, 0.35f), flashMix);
        }
    }

    private void AddOmenBeacon(Coord coord, int recoilPermille)
    {
        float recoilT = Math.Clamp(recoilPermille / 1000f, 0f, 1f);
        float pulse = recoilT > 0f ? MathF.Sin(recoilT * MathF.PI) : 0f;
        float sc = 1f + (0.28f * pulse);

        Vector3 pos = CenterOf(coord) + new Vector3(0f, 0.48f + (0.08f * pulse), 0f);
        var amber = new Color(0.98f, 0.74f, 0.22f, 0.92f).Lerp(Colors.White, 0.35f * pulse);
        var mat = new StandardMaterial3D
        {
            AlbedoColor = amber,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        };
        var blade = new BoxMesh { Size = new Vector3(0.54f * sc, 0.055f * sc, 0.075f * sc) };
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
        AddRingMarker(coord, 0.43f + (0.08f * pulse), amber with { A = 0.65f }, yLift: 0.045f);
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

    private void AddConflictSupportArcs(SimulActiveConflictState conf, VfxBatch combatVfx)
    {
        if (conf.ActiveSupportCells.IsDefaultOrEmpty && conf.ActiveSupportPulses.IsDefaultOrEmpty)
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

        foreach (SimulSupportPulse pulse in conf.ActiveSupportPulses)
        {
            float s = Math.Clamp(pulse.ProgressPermille / 1000f, 0f, 1f);
            float swell = MathF.Sin(s * MathF.PI);
            Color factionGlow = Visuals.FactionColorOf(pulse.Owner).Lerp(arcColor, 0.5f);
            Vector3 srcGround = CenterOf(pulse.SourceCell);
            Vector3 from = srcGround + new Vector3(0f, 0.25f, 0f);
            Vector3 orbPos = from.Lerp(target, s) + new Vector3(0f, MathF.Sin(s * MathF.PI) * 0.58f, 0f);

            AddFxArcBeam(combatVfx.Additive, ref combatVfx.HasAdditive, from, target, 0.55f, 0.045f, 6, factionGlow with { A = swell * 0.60f }, mode: 0f, PhaseSeed(pulse.SourceCell, 9));
            AddFxOctaDiamond(combatVfx.Additive, ref combatVfx.HasAdditive, orbPos, 0.095f, 0.135f, factionGlow.Lerp(Colors.White, 0.45f) with { A = 0.96f }, mode: 4f, PhaseSeed(pulse.SourceCell, 11));

            if (_boardPieces.TryGetValue(pulse.SourceCell, out PieceNode? pn) && GodotObject.IsInstanceValid(pn.Node))
            {
                _posedBoardPieces.Add(pulse.SourceCell);
                Vector3 toTarget = target - from;
                toTarget.Y = 0f;
                if (toTarget.LengthSquared() > 0.0001f)
                {
                    toTarget = toTarget.Normalized();
                }

                bool isBld = SimulSettlementPlan.IsBuildingPiece(pn.Occupant.Type);
                float hop = isBld ? 0.03f * swell : 0.14f * swell;
                pn.Node.Position = srcGround + (toTarget * (0.10f * swell)) + new Vector3(0f, hop, 0f);
                pn.Node.Rotation = isBld ? Vector3.Zero : new Vector3(0f, YawToward(toTarget), 0f);
                pn.Node.Scale = isBld
                    ? new Vector3(1f + (0.06f * swell), 1f + (0.08f * swell), 1f + (0.06f * swell))
                    : Vector3.One * (1f + (0.06f * swell));
                PieceModels.ApplyVisualState(pn.Node, 1f, factionGlow, 0.42f * swell);
            }
        }
    }

    private void AddConflictActors(
        DefaultBoardView board,
        SimulActiveConflictState conf,
        VfxBatch combatVfx,
        HashSet<string> usedActorKeys,
        ref int shakePermille)
    {
        int count = conf.Entrants.Length;
        if (count == 0 || conf.SubStage == SimulConflictSubStage.ZoomOut)
        {
            return;
        }

        Vector3 center = CenterOf(conf.Coord);
        float subT = Math.Clamp(conf.SubStageProgressPermille / 1000f, 0f, 1f);
        float diceT = Math.Clamp(conf.DiceProgressPermille / 1000f, 0f, 1f);
        float clashT = Math.Clamp(conf.ClashProgressPermille / 1000f, 0f, 1f);
        float claimT = Math.Clamp(conf.ClaimProgressPermille / 1000f, 0f, 1f);

        // 碰撞瞬间的中心爆点特效（全交锋者共用一份）
        if (conf.SubStage == SimulConflictSubStage.Clash && clashT >= 0.45f && clashT <= 0.78f)
        {
            float impT = (clashT - 0.45f) / 0.33f;
            float fade = 1f - impT;
            Vector3 burstPos = center + new Vector3(0f, 0.24f, 0f);
            Color winCol = Visuals.FactionColorOf(conf.Winner).Lerp(Colors.White, 0.55f);
            AddFxOctaDiamond(combatVfx.Additive, ref combatVfx.HasAdditive, burstPos, 0.22f * (1f - (0.5f * impT)), 0.26f * (1f - (0.5f * impT)), Colors.White with { A = fade * 0.95f }, mode: 4f, PhaseSeed(conf.Coord, 1));
            AddFxFlatRing(combatVfx.Additive, ref combatVfx.HasAdditive, center, 0.14f + (impT * 0.46f), 0.24f + (impT * 0.54f), 0.08f, winCol with { A = fade * 0.92f }, 18, 4f, PhaseSeed(conf.Coord, 2));
            AddFxBurstSparks(combatVfx.Additive, ref combatVfx.HasAdditive, center, 8, 0.62f, 0.46f, 0.075f, winCol with { A = fade * 0.95f }, impT, PhaseSeed(conf.Coord, 3));
            shakePermille = Math.Max(shakePermille, (int)(Math.Max(0.25f, fade) * 850f));
        }

        for (int i = 0; i < count; i++)
        {
            SimulActiveConflictEntrant entrant = conf.Entrants[i];
            if (conf.SubStage == SimulConflictSubStage.Claim && (!entrant.IsWinner || claimT >= 0.99f))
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

            string actorKey = $"conflict:{conf.Coord.X}:{conf.Coord.Y}:{entrant.Player.Value}";
            ShowActor actor = AcquireActor(actorKey, new Occupant(entrant.Player, entrant.Type), waterRing: false, usedActorKeys);

            float faceYaw = YawToward(-dir);
            float yaw = faceYaw;
            Vector3 offset = dir * radius;
            float lift = 0.04f;
            float pitch = 0f;
            float roll = 0f;
            float jitterX = 0f;
            Vector3 bodyScale = Vector3.One * 0.88f;
            float alpha = 1f;
            Color flashColor = Visuals.FactionColorOf(entrant.Player).Lerp(Colors.White, 0.4f);
            float flashMix = 0f;

            switch (conf.SubStage)
            {
                case SimulConflictSubStage.ZoomIn:
                {
                    float ease = 1f - ((1f - subT) * (1f - subT));
                    offset = dir * (radius * (0.76f + (0.24f * ease)));
                    if (entrant.IsBuilding)
                    {
                        lift = 0.04f + ((1f - ease) * 0.24f);
                        if (subT >= 0.72f)
                        {
                            float sq = MathF.Sin(((subT - 0.72f) / 0.28f) * MathF.PI);
                            bodyScale = new Vector3(0.88f * (1f + (0.09f * sq)), 0.88f * (1f - (0.12f * sq)), 0.88f * (1f + (0.09f * sq)));
                        }
                    }
                    else
                    {
                        lift = 0.04f + (MathF.Sin(subT * MathF.PI) * 0.16f);
                        pitch = Mathf.DegToRad(10f * (1f - subT));
                    }
                    break;
                }

                case SimulConflictSubStage.Base:
                {
                    float pulse = MathF.Sin(subT * MathF.PI);
                    if (entrant.IsBuilding)
                    {
                        bodyScale = new Vector3(0.88f * (1f + (0.06f * pulse)), 0.88f * (1f + (0.08f * pulse)), 0.88f * (1f + (0.06f * pulse)));
                    }
                    else
                    {
                        lift = 0.04f + (0.09f * pulse);
                        pitch = Mathf.DegToRad(7f * pulse);
                    }

                    flashMix = 0.22f * pulse;
                    break;
                }

                case SimulConflictSubStage.Steps:
                {
                    if (entrant.ActiveStepLabel is not null)
                    {
                        float st = Math.Clamp(entrant.StepProgressPermille / 1000f, 0f, 1f);
                        float pulse = MathF.Sin(st * MathF.PI);
                        if (entrant.StepIsMultiplier)
                        {
                            flashColor = new Color(1f, 0.88f, 0.34f);
                            flashMix = 0.72f * pulse;
                            if (entrant.IsBuilding)
                            {
                                lift = 0.04f + (0.16f * pulse);
                                jitterX = MathF.Sin(st * MathF.Tau * 4f) * 0.022f * pulse;
                                bodyScale = Vector3.One * (0.88f * (1f + (0.14f * pulse)));
                            }
                            else
                            {
                                lift = 0.04f + (0.28f * pulse);
                                pitch = Mathf.DegToRad(12f * pulse);
                                bodyScale = Vector3.One * (0.88f * (1f + (0.16f * pulse)));
                            }

                            AddFxFlatRing(combatVfx.Additive, ref combatVfx.HasAdditive, center + offset, 0.22f + (st * 0.24f), 0.30f + (st * 0.28f), 0.07f, flashColor with { A = pulse * 0.88f }, 14, 4f, PhaseSeed(conf.Coord, i + 10));
                            AddFxBurstSparks(combatVfx.Additive, ref combatVfx.HasAdditive, center + offset, 5, 0.34f, 0.32f, 0.055f, flashColor with { A = pulse * 0.90f }, st, PhaseSeed(conf.Coord, i + 20));
                            shakePermille = Math.Max(shakePermille, (int)(pulse * 420f));
                        }
                        else
                        {
                            flashMix = 0.40f * pulse;
                            if (entrant.IsBuilding)
                            {
                                bodyScale = new Vector3(0.88f * (1f + (0.04f * pulse)), 0.88f * (1f + (0.14f * pulse)), 0.88f * (1f + (0.04f * pulse)));
                            }
                            else
                            {
                                lift = 0.04f + (0.17f * pulse);
                                pitch = Mathf.DegToRad(10f * pulse);
                                bodyScale = Vector3.One * (0.88f * (1f + (0.09f * pulse)));
                            }
                        }
                    }
                    break;
                }

                case SimulConflictSubStage.Dice:
                {
                    if (entrant.IsEliminatedBeforeDice)
                    {
                        offset = dir * (radius * 1.16f);
                        bodyScale = Vector3.One * 0.80f;
                        alpha = 0.68f;
                    }
                    else if (entrant.ActiveDieValue.HasValue)
                    {
                        if (diceT < 0.65f)
                        {
                            float rollPhase = diceT / 0.65f;
                            if (entrant.IsBuilding)
                            {
                                jitterX = MathF.Sin(rollPhase * MathF.Tau * 5f + i) * 0.028f;
                            }
                            else
                            {
                                lift = 0.04f + (MathF.Abs(MathF.Sin(rollPhase * MathF.Tau * 3f + i)) * 0.11f);
                                roll = MathF.Sin(rollPhase * MathF.Tau * 4f + i) * Mathf.DegToRad(8f);
                            }
                        }
                        else
                        {
                            float winU = (diceT - 0.65f) / 0.35f;
                            float pop = MathF.Sin(winU * MathF.PI);
                            if (entrant.IsDiceLeader)
                            {
                                lift = 0.04f + (0.10f * pop);
                                bodyScale = Vector3.One * (0.88f * (1f + (0.10f * pop)));
                                flashColor = new Color(1f, 0.88f, 0.36f);
                                flashMix = 0.50f * pop;
                            }
                            else
                            {
                                bodyScale = Vector3.One * (0.88f * (1f - (0.06f * winU)));
                            }
                        }
                    }
                    break;
                }

                case SimulConflictSubStage.Clash:
                {
                    if (clashT < 0.30f)
                    {
                        // 蓄力前摇
                        float u = clashT / 0.30f;
                        if (entrant.IsBuilding)
                        {
                            offset = dir * (radius * (1f + (0.05f * u)));
                            lift = 0.04f + (0.22f * u);
                            pitch = Mathf.DegToRad(-8f * u);
                            bodyScale = new Vector3(0.88f * (1f + (0.08f * u)), 0.88f * (1f + (0.06f * u)), 0.88f * (1f + (0.08f * u)));
                        }
                        else
                        {
                            offset = dir * (radius * (1f + (0.20f * u)));
                            pitch = Mathf.DegToRad(-20f * u);
                            bodyScale = new Vector3(0.88f * (1f + (0.09f * u)), 0.88f * (1f - (0.16f * u)), 0.88f * (1f + (0.09f * u)));
                        }

                        flashMix = 0.32f * u;
                    }
                    else if (clashT < 0.48f)
                    {
                        // 扑击 / 沉砸撞向格心
                        float u = (clashT - 0.30f) / 0.18f;
                        float ease = u * u;
                        if (entrant.IsBuilding)
                        {
                            offset = dir * (radius * (1.05f - (0.87f * ease)));
                            lift = 0.04f + (0.22f * (1f - ease));
                            pitch = Mathf.DegToRad(-8f + (22f * ease));
                        }
                        else
                        {
                            offset = dir * (radius * (1.20f - (1.04f * ease)));
                            lift = 0.04f + (MathF.Sin(u * MathF.PI) * 0.25f);
                            pitch = Mathf.DegToRad(-20f + (46f * ease));
                        }

                        flashColor = Colors.White;
                        flashMix = 0.45f * u;
                    }
                    else
                    {
                        // 碰撞后胜负分流
                        float r = (clashT - 0.48f) / 0.52f;
                        float impactFlash = Math.Max(0f, 1f - (r / 0.32f)) * 0.82f;
                        flashColor = Colors.White;
                        flashMix = impactFlash;

                        if (entrant.IsWinner)
                        {
                            yaw = LerpAngleShort(faceYaw, 0f, Math.Clamp((r - 0.25f) / 0.75f, 0f, 1f));
                            if (entrant.IsBuilding)
                            {
                                offset = dir * (radius * 0.18f * (1f - r));
                                float sq = MathF.Sin(Math.Min(1f, r / 0.5f) * MathF.PI);
                                bodyScale = new Vector3(0.88f + (0.12f * r) + (0.08f * sq), 0.88f + (0.12f * r) - (0.10f * sq), 0.88f + (0.12f * r) + (0.08f * sq));
                            }
                            else
                            {
                                offset = dir * (radius * 0.16f * (1f - r));
                                lift = 0.04f + (MathF.Sin(r * MathF.PI) * 0.14f);
                                float sc = 0.88f + (0.12f * r) + (0.08f * MathF.Sin(r * MathF.PI));
                                bodyScale = Vector3.One * sc;
                            }
                        }
                        else
                        {
                            alpha = Math.Clamp(1f - (r * r), 0f, 1f);
                            if (entrant.IsBuilding)
                            {
                                float push = 0.18f + (0.52f * r);
                                offset = dir * (radius * push);
                                jitterX = MathF.Sin(r * 24f) * 0.045f * (1f - r);
                                lift = 0.04f - (0.22f * r * r);
                                pitch = Mathf.DegToRad(-46f * r * r);
                                bodyScale = new Vector3(0.88f, 0.88f * (1f - (0.34f * r)), 0.88f);
                                Color crumble = new(0.78f, 0.72f, 0.66f, alpha * 0.88f);
                                AddFxBurstSparks(combatVfx.Alpha, ref combatVfx.HasAlpha, center + offset, 6, 0.44f, 0.34f, 0.065f, crumble, r, PhaseSeed(conf.Coord, i + 30));
                            }
                            else
                            {
                                float push = 0.16f + (1.20f * (1f - ((1f - r) * (1f - r))));
                                offset = dir * (radius * push);
                                lift = 0.04f + (0.34f * 4f * r * (1f - r));
                                pitch = Mathf.DegToRad(-125f * r);
                                roll = Mathf.DegToRad(((i & 1) == 0 ? 1f : -1f) * 38f * r);
                                bodyScale = Vector3.One * (0.88f * (1f - (0.32f * r)));
                            }
                        }
                    }
                    break;
                }

                case SimulConflictSubStage.Claim:
                {
                    offset = Vector3.Zero;
                    yaw = 0f;
                    if (claimT < 0.50f)
                    {
                        float settle = claimT / 0.50f;
                        float bounce = MathF.Sin(settle * MathF.PI) * (1f - settle);
                        if (entrant.IsBuilding)
                        {
                            bodyScale = new Vector3(1f + (0.08f * bounce), 1f - (0.10f * bounce), 1f + (0.08f * bounce));
                        }
                        else
                        {
                            lift = 0.04f * (1f - settle) + (0.09f * bounce);
                            bodyScale = Vector3.One * (1f + (0.08f * bounce));
                        }

                        Color claimCol = Visuals.FactionColorOf(entrant.Player) with { A = (1f - settle) * 0.75f };
                        AddFxFlatRing(combatVfx.Additive, ref combatVfx.HasAdditive, center, 0.25f + (settle * 0.30f), 0.33f + (settle * 0.34f), 0.05f, claimCol, 16, 4f, PhaseSeed(conf.Coord, 40));
                    }
                    else
                    {
                        lift = 0f;
                        bodyScale = Vector3.One;
                    }
                    break;
                }
            }

            actor.Pivot.Position = center + offset;
            actor.Pivot.Rotation = new Vector3(0f, yaw, 0f);
            actor.Body.Position = new Vector3(jitterX, lift, 0f);
            actor.Body.Rotation = new Vector3(pitch, 0f, roll);
            actor.Body.Scale = bodyScale;
            PieceModels.ApplyVisualState(actor.Body, alpha, flashColor, flashMix);
        }
    }

    private void ApplyCaptureAnimations(
        DefaultBoardView board,
        SimulActiveCaptureState cap,
        VfxBatch combatVfx,
        HashSet<string> usedActorKeys,
        ref int shakePermille)
    {
        float p = Math.Clamp(cap.ProgressPermille / 1000f, 0f, 1f);
        Color capColor = cap.SelfCapture
            ? new Color(0.95f, 0.58f, 0.22f, (1f - p) * 0.85f)
            : new Color(0.95f, 0.24f, 0.22f, (1f - p) * 0.85f);
        foreach (Coord cell in cap.Cells)
        {
            AddRingMarker(cell, 0.34f + (p * 0.22f), capColor, yLift: 0.06f);
        }

        // 1. 周边施压单位前冲脉冲（仅敌方围杀）
        if (!cap.SelfCapture && !cap.Assailants.IsDefaultOrEmpty)
        {
            foreach (SimulActiveCaptureAssailant assailant in cap.Assailants)
            {
                if (!_boardPieces.TryGetValue(assailant.Coord, out PieceNode? pn) || !GodotObject.IsInstanceValid(pn.Node))
                {
                    continue;
                }

                _posedBoardPieces.Add(assailant.Coord);
                float st = Math.Clamp(assailant.StrikePermille / 1000f, 0f, 1f);
                float pulse = st < 0.38f ? (st / 0.38f) : (1f - ((st - 0.38f) / 0.62f));
                pulse = Math.Clamp(pulse, 0f, 1f);

                Vector3 origin = CenterOf(assailant.Coord);
                Vector3 toVictim = CenterOf(assailant.TargetCell) - origin;
                toVictim.Y = 0f;
                if (toVictim.LengthSquared() > 0.0001f)
                {
                    toVictim = toVictim.Normalized();
                }

                Color strikeGlow = Visuals.FactionColorOf(assailant.Owner).Lerp(Colors.White, 0.35f);
                if (assailant.IsBuilding)
                {
                    pn.Node.Position = origin + (toVictim * (0.11f * pulse));
                    pn.Node.Scale = new Vector3(1f + (0.07f * pulse), 1f + (0.11f * pulse), 1f + (0.07f * pulse));
                    PieceModels.ApplyVisualState(pn.Node, 1f, strikeGlow, 0.45f * pulse);
                }
                else
                {
                    pn.Node.Position = origin + (toVictim * (0.17f * pulse)) + new Vector3(0f, 0.11f * pulse, 0f);
                    pn.Node.Rotation = new Vector3(0f, YawToward(toVictim), 0f);
                    PieceModels.ApplyVisualState(pn.Node, 1f, strikeGlow, 0.38f * pulse);
                }

                if (st is > 0.10f and < 0.72f)
                {
                    AddFxRibbon(
                        combatVfx.Additive,
                        ref combatVfx.HasAdditive,
                        origin + new Vector3(0f, 0.22f, 0f),
                        CenterOf(assailant.TargetCell) + new Vector3(0f, 0.18f, 0f),
                        0.045f,
                        strikeGlow with { A = pulse * 0.72f },
                        mode: 0f,
                        PhaseSeed(assailant.Coord, 7));
                }
            }
        }

        // 2. 受害者 80 ms 错开受击震颤与坍塌淡出
        if (!cap.Victims.IsDefaultOrEmpty)
        {
            foreach (SimulActiveCaptureVictim victim in cap.Victims)
            {
                float vt = Math.Clamp(victim.ProgressPermille / 1000f, 0f, 1f);
                if (vt >= 0.995f)
                {
                    continue;
                }

                bool waterRing = board.CellOrNull(victim.Coord) is { Surface: Surface.DeepWater, HasBridge: false };
                ShowActor actor = AcquireActor($"capture:{victim.Coord.X}:{victim.Coord.Y}", new Occupant(victim.Owner, victim.Type), waterRing, usedActorKeys);

                Vector3 basePos = CenterOf(victim.Coord);
                Vector3 pushWorld = new(victim.PushDirX, 0f, -victim.PushDirY);
                if (pushWorld.LengthSquared() > 0.0001f)
                {
                    pushWorld = pushWorld.Normalized();
                }

                float yaw = pushWorld.LengthSquared() > 0.0001f ? YawToward(pushWorld) : 0f;
                Color flashCol = cap.SelfCapture
                    ? new Color(1f, 0.68f, 0.24f)
                    : new Color(1f, 0.36f, 0.30f).Lerp(Colors.White, 0.55f);

                if (vt <= 0.001f)
                {
                    actor.Pivot.Position = basePos;
                    PieceModels.ApplyVisualState(actor.Body, 1f, Colors.White, 0f);
                    continue;
                }

                if (vt <= 0.25f)
                {
                    float h = vt / 0.25f;
                    float jitter = MathF.Sin(h * MathF.PI * 6f) * 0.048f * (1f - (h * 0.3f));
                    actor.Pivot.Position = basePos;
                    actor.Pivot.Rotation = new Vector3(0f, yaw, 0f);
                    actor.Body.Position = new Vector3(jitter, 0f, 0f);
                    PieceModels.ApplyVisualState(actor.Body, 1f, flashCol, (1f - (h * 0.35f)) * 0.78f);
                    shakePermille = Math.Max(shakePermille, victim.IsBuilding ? 660 : 480);
                    continue;
                }

                float u = (vt - 0.25f) / 0.75f;
                float alpha = Math.Clamp(1f - (u * u), 0f, 1f);
                float flashMix = Math.Max(0f, 1f - (u / 0.35f)) * 0.45f;

                if (cap.SelfCapture)
                {
                    if (victim.IsBuilding)
                    {
                        actor.Pivot.Position = basePos;
                        actor.Body.Position = new Vector3(MathF.Sin(u * 22f) * 0.03f * (1f - u), -0.24f * u * u, 0f);
                        actor.Body.Rotation = new Vector3(Mathf.DegToRad(16f * u), 0f, 0f);
                        actor.Body.Scale = new Vector3(1f - (0.18f * u), 1f - (0.68f * u), 1f - (0.18f * u));
                        AddFxBurstSparks(combatVfx.Alpha, ref combatVfx.HasAlpha, basePos, 4, 0.38f, 0.26f, 0.06f, new Color(0.95f, 0.58f, 0.22f, alpha * 0.88f), u, PhaseSeed(victim.Coord, 17));
                    }
                    else
                    {
                        actor.Pivot.Position = basePos;
                        actor.Pivot.Rotation = new Vector3(0f, u * 0.9f, 0f);
                        actor.Body.Position = new Vector3(0f, -0.10f * u, 0f);
                        actor.Body.Scale = Vector3.One * (1f - (0.60f * u));
                    }
                }
                else if (victim.IsBuilding)
                {
                    float jitter = MathF.Sin(u * 24f) * 0.038f * (1f - u);
                    float sq = MathF.Sin(u * MathF.PI);
                    actor.Pivot.Position = basePos;
                    actor.Pivot.Rotation = new Vector3(0f, yaw, 0f);
                    actor.Body.Position = new Vector3(jitter, -0.26f * u * u, 0f);
                    actor.Body.Rotation = new Vector3(Mathf.DegToRad(40f * u * u), 0f, 0f);
                    actor.Body.Scale = new Vector3(1f + (0.06f * sq), 1f - (0.58f * u), 1f + (0.06f * sq));
                    AddFxBurstSparks(combatVfx.Alpha, ref combatVfx.HasAlpha, basePos, 4, 0.44f, 0.34f, 0.07f, new Color(0.76f, 0.70f, 0.65f, alpha * 0.90f), u, PhaseSeed(victim.Coord, 23));
                    AddFxBurstSparks(combatVfx.Additive, ref combatVfx.HasAdditive, basePos, 4, 0.40f, 0.30f, 0.055f, Visuals.FactionColorOf(victim.Owner) with { A = alpha * 0.85f }, u, PhaseSeed(victim.Coord, 29));
                }
                else
                {
                    float pushDist = 0.34f * (1f - ((1f - u) * (1f - u)));
                    actor.Pivot.Position = basePos + (pushWorld * pushDist);
                    actor.Pivot.Rotation = new Vector3(0f, yaw, 0f);
                    actor.Body.Position = new Vector3(0f, MathF.Sin(u * MathF.PI) * 0.15f, 0f);
                    actor.Body.Rotation = new Vector3(Mathf.DegToRad(72f * u), 0f, 0f);
                    actor.Body.Scale = Vector3.One * (1f - (0.48f * u));
                    AddFxBurstSparks(combatVfx.Additive, ref combatVfx.HasAdditive, basePos, 4, 0.36f, 0.28f, 0.05f, capColor with { A = alpha * 0.88f }, u, PhaseSeed(victim.Coord, 31));
                }

                PieceModels.ApplyVisualState(actor.Body, alpha, flashCol, flashMix);
            }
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

    private void AddResonanceFx(SimulResonancePlan res, int permille, ref int shakePermille) =>
        EmitResonanceTriggerFx(res, permille, ref shakePermille);

    private void AddCollapseFx(SimulFieldCollapsePlan collapsed, int permille) =>
        EmitCollapseVfx(collapsed, permille);

    private static void ClearChildren(Node parent)
    {
        foreach (Node child in parent.GetChildren())
        {
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }
}
