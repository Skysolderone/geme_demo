"""卡通棋子 v2：在 Blender 里生成十种雕塑感手绘卡通战棋棋子（5 名 Q 版角色 + 5 座微缩建筑）并导出 GLB。

运行（无界面，全部十种）：
  "C:/Program Files/Blender Foundation/Blender 5.3/blender.exe" -b --factory-startup --python tools/blender/chibi_pieces.py -- src/godot/parts/pieces_chibi
只生成其中几种：在输出目录后面追加键名，如 `... -- src/godot/parts/pieces_chibi basic chain`。
生成后必须在 Godot 里重新导入：Godot --headless --path src/godot --import

约定（与 PieceModels.MergeScene 一致）：
- 物体名 = "<材质槽>_<部件名>"，槽只能是 Stone / Shade / Metal / Enamel / Cloth / Crystal / Ink / Line；
  运行时按槽合并并重新上色（定制三阶手绘卡通着色器），GLB 内不导出材质。
- 导出前为所有本体零件烘焙平滑顶点色 AO（Color 属性），随 GLB COLOR_0 进入着色器。
- Line_Hull 由脚本按各零件位置焊接的平滑法线外推 OUTLINE 得到，消除直角棱线开裂。
- 空物体 Anchor_Emblem 标出徽记摆放处：局部 +Z = 正面法线，局部 +Y = 图案上方，缩放 = 徽记边长。
- 脚下阵营色细圆环（外半径 0.36、环宽 0.05、高 0.02）由 PieceModels 追加（96 三角形），计入本体预算 MAX_BODY=1200。
"""
import math
import os
import re
import sys

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector
from mathutils.kdtree import KDTree

G = 0.0
SLOTS = {"Stone", "Shade", "Metal", "Enamel", "Cloth", "Crystal", "Ink", "Line"}
MAX_BODY = 1200
RUNTIME_RING_TRIS = 96
MAX_TOTAL = 2400
MAX_SLOTS = 7
MAX_HALF_WIDTH = 0.42
OUTLINE = 0.024
ANCHOR = "Anchor_Emblem"


def clear():
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete()
    for block in (bpy.data.meshes, bpy.data.materials):
        for item in list(block):
            block.remove(item)


def finish(name, smooth=True, bevel=0.0):
    slot = name.split("_", 1)[0]
    assert slot in SLOTS and slot != "Line", name
    assert name not in bpy.data.objects, f"重名零件 {name}"
    obj = bpy.context.active_object
    obj.name = name
    obj.data.name = name
    if bevel > 0:
        mod = obj.modifiers.new("Bevel", "BEVEL")
        mod.width = bevel
        mod.segments = 1
    if smooth:
        obj.data.shade_smooth()
    else:
        obj.data.shade_flat()
    return obj


# ---------- 基础图元 ----------

def sphere(name, loc, radius, scale=(1, 1, 1), seg=10, rings=5, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=seg, ring_count=rings, radius=radius, location=loc, rotation=rot)
    bpy.context.active_object.scale = scale
    return finish(name)


def cyl(name, loc, radius, depth, rot=(0, 0, 0), verts=12, smooth=True, bevel=0.0, caps=True):
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=radius, depth=depth, location=loc, rotation=rot,
                                        end_fill_type="NGON" if caps else "NOTHING")
    return finish(name, smooth, bevel)


def cone(name, loc, r1, r2, depth, rot=(0, 0, 0), verts=12, smooth=True, bevel=0.0, caps=True):
    bpy.ops.mesh.primitive_cone_add(vertices=verts, radius1=r1, radius2=r2, depth=depth, location=loc, rotation=rot,
                                    end_fill_type="NGON" if caps else "NOTHING")
    return finish(name, smooth, bevel)


def box(name, loc, size, rot=(0, 0, 0), bevel=0.0, smooth=False):
    bpy.ops.mesh.primitive_cube_add(size=1, location=loc, rotation=rot)
    bpy.context.active_object.scale = size
    return finish(name, smooth=smooth, bevel=bevel)


def frame_rotation(axis_z, axis_y):
    z = Vector(axis_z).normalized()
    y = Vector(axis_y)
    y = (y - z * y.dot(z)).normalized()
    x = y.cross(z)
    return Matrix((x, y, z)).transposed().to_euler()


def torus(name, loc, major, minor, rot=(0, 0, 0), major_seg=12, minor_seg=4, scale=(1, 1, 1)):
    bpy.ops.mesh.primitive_torus_add(major_radius=major, minor_radius=minor, major_segments=major_seg,
                                     minor_segments=minor_seg, location=loc, rotation=rot)
    bpy.context.active_object.scale = scale
    return finish(name)


def rod(name, p0, p1, radius, verts=6, caps=True, smooth=True):
    d = Vector(p1) - Vector(p0)
    mid = (Vector(p0) + Vector(p1)) / 2
    tilt = math.acos(max(-1.0, min(1.0, d.z / d.length)))
    heading = math.atan2(d.y, d.x)
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=radius, depth=d.length, location=mid,
                                        rotation=(0, tilt, heading),
                                        end_fill_type="NGON" if caps else "NOTHING")
    return finish(name, smooth)


def aligned_box(name, loc, size, axis, bevel=0.0):
    ax = Vector(axis).normalized()
    bpy.ops.mesh.primitive_cube_add(size=1, location=loc, rotation=(0, math.acos(ax.z), math.atan2(ax.y, ax.x)))
    bpy.context.active_object.scale = size
    return finish(name, smooth=False, bevel=bevel)


def shell(name, loc, radius, cut_z, seg=14, rings=7, scale=(1, 1, 1)):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=seg, ring_count=rings, radius=radius, location=loc)
    obj = bpy.context.active_object
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z < cut_z], context="VERTS")
    bm.to_mesh(obj.data)
    bm.free()
    obj.scale = scale
    return finish(name)


def prism(name, profile, thickness, loc, rot=(0, 0, 0), bevel=0.0):
    mesh = bpy.data.meshes.new(name)
    bm = bmesh.new()
    front = [bm.verts.new((x, -thickness / 2, z)) for x, z in profile]
    back = [bm.verts.new((x, thickness / 2, z)) for x, z in profile]
    bm.faces.new(front)
    bm.faces.new(list(reversed(back)))
    n = len(profile)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((front[j], front[i], back[i], back[j]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new("tmp", mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = loc
    obj.rotation_euler = rot
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    return finish(name, smooth=False, bevel=bevel)


def curved_banner(name, width, height, thickness, loc, rot=(0, 0, 0), cols=6, wave=0.028):
    """微弯曲的燕尾战旗网格：中间区域保留平坦倾角贴徽记，尾部呈自然飘动波浪。"""
    mesh = bpy.data.meshes.new(name)
    bm = bmesh.new()
    xs = [width * i / cols for i in range(cols + 1)]
    front_top, front_bot, back_top, back_bot = [], [], [], []
    for i, x in enumerate(xs):
        u = i / cols
        # 前半段平坦留给徽记，后半段柔和 S 形飘动
        dy = math.sin(max(0.0, u - 0.35) * math.pi * 1.55) * wave
        sag = -0.025 * (u * u)
        front_top.append(bm.verts.new((x, -thickness / 2 + dy, sag)))
        front_bot.append(bm.verts.new((x, -thickness / 2 + dy, -height + sag)))
        back_top.append(bm.verts.new((x, thickness / 2 + dy, sag)))
        back_bot.append(bm.verts.new((x, thickness / 2 + dy, -height + sag)))
    # 尾部燕尾凹口顶点
    notch_y = math.sin(0.65 * math.pi * 1.55) * wave
    notch_f = bm.verts.new((width * 0.84, -thickness / 2 + notch_y, -height * 0.50 - 0.02))
    notch_b = bm.verts.new((width * 0.84, thickness / 2 + notch_y, -height * 0.50 - 0.02))
    tip_t_f = bm.verts.new((width + 0.08, -thickness / 2 - wave * 0.4, -0.01))
    tip_t_b = bm.verts.new((width + 0.08, thickness / 2 - wave * 0.4, -0.01))
    tip_b_f = bm.verts.new((width + 0.08, -thickness / 2 - wave * 0.4, -height - 0.02))
    tip_b_b = bm.verts.new((width + 0.08, thickness / 2 - wave * 0.4, -height - 0.02))

    for i in range(cols):
        bm.faces.new((front_top[i], front_bot[i], front_bot[i + 1], front_top[i + 1]))
        bm.faces.new((back_top[i + 1], back_bot[i + 1], back_bot[i], back_top[i]))
        bm.faces.new((front_top[i], front_top[i + 1], back_top[i + 1], back_top[i]))
        bm.faces.new((front_bot[i + 1], front_bot[i], back_bot[i], back_bot[i + 1]))

    # 燕尾两叉
    bm.faces.new((front_top[-1], notch_f, tip_t_f))
    bm.faces.new((back_top[-1], tip_t_b, notch_b))
    bm.faces.new((front_top[-1], tip_t_f, tip_t_b, back_top[-1]))
    bm.faces.new((tip_t_f, notch_f, notch_b, tip_t_b))
    bm.faces.new((front_bot[-1], tip_b_f, notch_f))
    bm.faces.new((back_bot[-1], notch_b, tip_b_b))
    bm.faces.new((front_bot[-1], back_bot[-1], tip_b_b, tip_b_f))
    bm.faces.new((notch_f, tip_b_f, tip_b_b, notch_b))
    # 左侧封口
    bm.faces.new((front_top[0], back_top[0], back_bot[0], front_bot[0]))

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new("tmp", mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = loc
    obj.rotation_euler = rot
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    return finish(name, smooth=False)


def arch_profile(half_w, rect_h, arch_h, steps=8):
    pts = [(-half_w, 0.0), (half_w, 0.0), (half_w, rect_h)]
    for i in range(1, steps):
        t = math.pi * i / steps
        pts.append((half_w * math.cos(t), rect_h + arch_h * math.sin(t)))
    pts.append((-half_w, rect_h))
    return pts


def local_point(rot, p, origin):
    return Vector(origin) + Euler(rot).to_matrix() @ Vector(p)


def emblem_anchor(loc, normal, up, size, lift=0.006):
    assert ANCHOR not in bpy.data.objects, "每颗棋子只有一个徽记锚点"
    obj = bpy.data.objects.new(ANCHOR, None)
    bpy.context.collection.objects.link(obj)
    n = Vector(normal).normalized()
    obj.location = Vector(loc) + n * lift
    obj.rotation_euler = frame_rotation(n, up)
    obj.scale = (size, size, size)
    return obj


def prism_anchor(loc, rot, thickness, center, size):
    m = Euler(rot).to_matrix()
    p = local_point(rot, (center[0], -thickness / 2, center[1]), loc)
    emblem_anchor(p, m @ Vector((0, -1, 0)), m @ Vector((0, 0, 1)), size)


# ---------- 共用 Q 版骑士：雕花大圆盔（眉檐 + T 面甲）、叠层护肩、阵营战袍、圆润重靴 ----------

HEAD_R = 0.165
HEAD_Z = G + 0.405
HEAD_TOP = HEAD_Z + HEAD_R
SHOULDER = (0.125, 0.0, G + 0.258)


def visor_bar(name, elevation_deg, size, depth=0.068, rise=0.022):
    e = math.radians(elevation_deg)
    n = Vector((0, -math.cos(e), math.sin(e)))
    up = Vector((0, math.sin(e), math.cos(e)))
    center = Vector((0, 0, HEAD_Z)) + n * (HEAD_R + rise - depth / 2)
    bpy.ops.mesh.primitive_cube_add(size=1, location=center, rotation=frame_rotation(n, up))
    bpy.context.active_object.scale = (size[0], size[1], depth)
    return finish(name, smooth=False)


def knight(plume=True, tabard="Enamel", crest_ridge=False):
    for side, tag in ((-1, "L"), (1, "R")):
        sphere(f"Shade_Boot{tag}", (side * 0.068, -0.022, G + 0.036), 0.056, scale=(1, 1.32, 0.78), seg=6, rings=4)
    # 战袍 + 腰带 + 腰扣
    cone(f"{tabard}_Tabard", (0, 0, G + 0.155), 0.152, 0.098, 0.22, verts=12)
    cyl("Cloth_Belt", (0, 0, G + 0.122), 0.142, 0.034, verts=12, caps=False)
    box("Metal_Buckle", (0, -0.142, G + 0.122), (0.048, 0.022, 0.042))
    # 颈护与叠层护肩
    cyl("Metal_Gorget", (0, 0, G + 0.245), 0.105, 0.045, verts=10, caps=False)
    for side, tag in ((-1, "L"), (1, "R")):
        sphere(f"Metal_Pauldron{tag}", (side * SHOULDER[0], 0, SHOULDER[2]), 0.068, scale=(1.05, 1.0, 0.82), seg=6, rings=4)
    # 大圆盔 + 额檐 + T 面甲
    sphere("Metal_Helmet", (0, 0, HEAD_Z), HEAD_R, seg=12, rings=7)
    cyl("Metal_BrowTrim", (0, -0.015, HEAD_Z + 0.055), HEAD_R * 0.96, 0.022, rot=(math.radians(14), 0, 0), verts=12, caps=False)
    visor_bar("Shade_VisorH", 26, (0.152, 0.034))
    visor_bar("Shade_VisorV", 6, (0.036, 0.105))
    if crest_ridge:
        box("Metal_HelmCrest", (0, 0.01, HEAD_TOP + 0.008), (0.038, 0.20, 0.042))
    if plume:
        cyl("Metal_PlumeBase", (0, -0.01, HEAD_TOP - 0.002), 0.032, 0.032, verts=8)
        sphere("Enamel_Plume", (0, 0.025, HEAD_TOP + 0.045), 0.074, scale=(0.56, 1.48, 0.92), seg=8, rings=5)
        sphere("Enamel_PlumeTail", (0, 0.155, HEAD_TOP - 0.025), 0.056, scale=(0.52, 1.12, 1.16), seg=6, rings=4)


def arm(side, hand_loc):
    tag = "L" if side < 0 else "R"
    rod(f"Metal_Arm{tag}", (side * SHOULDER[0], 0, SHOULDER[2] - 0.01), hand_loc, 0.03, caps=False)
    sphere(f"Metal_Hand{tag}", hand_loc, 0.04, seg=6, rings=4)


# ---------- 1. 普通子（Rounded）：剑士——羽缨闭盔、铆钉圆盾、钻石切面短剑 ----------

def build_basic():
    knight()
    loc = (-0.19, -0.17, G + 0.175)
    rot = (math.radians(34), 0, math.radians(-15))
    cyl("Enamel_Shield", loc, 0.148, 0.03, rot=rot, verts=14, smooth=False)
    torus("Metal_ShieldRim", loc, 0.148, 0.017, rot=rot, major_seg=14, minor_seg=4)
    m = Euler(rot).to_matrix()
    n = m @ Vector((0, 0, 1))
    emblem_anchor(Vector(loc) + n * 0.015, n, m @ Vector((0, 1, 0)), 0.21)
    arm(-1, (-0.15, -0.10, G + 0.18))
    # 阔剑：菱形剑刃 + 护手 + 剑柄球
    hand = Vector((0.17, -0.08, G + 0.175))
    arm(1, tuple(hand))
    axis = Vector((0.22, -0.12, 1.0)).normalized()
    aligned_box("Metal_Blade", hand + axis * 0.165, (0.048, 0.016, 0.25), axis, bevel=0.004)
    aligned_box("Metal_Guard", hand + axis * 0.036, (0.118, 0.032, 0.028), axis, bevel=0.004)
    sphere("Shade_Pommel", hand - axis * 0.052, 0.024, seg=6, rings=4)


# ---------- 2. 哨兵子（Crossed）：长戟卫兵——身后交叉双长戟（矛尖+月牙斧刃），胸前小盾 ----------

def build_sentry():
    knight(plume=False, crest_ridge=True)
    cross = Vector((0, 0.135, G + 0.64))
    lean = math.radians(32)
    for i, side in enumerate((1, -1)):
        d = Vector((side * math.sin(lean), 0.0, math.cos(lean)))
        up_perp = Vector((-side * math.cos(lean), 0.0, math.sin(lean)))
        lo, hi = cross - d * 0.63, cross + d * 0.36
        rod(f"Cloth_Spear{i}", tuple(lo), tuple(hi), 0.018, verts=6)
        tip = hi + d * 0.075
        bpy.ops.mesh.primitive_cone_add(vertices=4, radius1=0.044, radius2=0, depth=0.15, location=tip,
                                        rotation=(0, math.acos(d.z), math.atan2(d.y, d.x)))
        finish(f"Metal_SpearTip{i}", smooth=False)
        # 月牙戟斧刃（朝外展开，强化交叉剪影）
        axe_c = hi - d * 0.045 + up_perp * 0.055
        aligned_box(f"Metal_HalberdAxe{i}", axe_c, (0.095, 0.016, 0.11), d, bevel=0.004)
        cyl(f"Enamel_Tassel{i}", tuple(hi - d * 0.035), 0.032, 0.048,
            rot=(0, math.acos(d.z), math.atan2(d.y, d.x)), verts=6)
    sphere("Enamel_Binding", tuple(cross), 0.036, seg=6, rings=4)
    profile = [(-0.105, 0.068), (0.105, 0.068), (0.105, -0.05), (0.0, -0.135), (-0.105, -0.05)]
    loc = (0, -0.155, G + 0.18)
    rot = (math.radians(-40), 0, 0)
    prism("Enamel_ChestShield", profile, 0.03, loc, rot)
    prism_anchor(loc, rot, 0.03, (0, -0.01), 0.15)
    arm(-1, (-0.15, -0.07, G + 0.19))
    arm(1, (0.19, 0.02, G + 0.25))


# ---------- 3. 旗手子（Banner）：旗手——竖杆 + 飘动曲线尖尾战旗 ----------

def build_bannerman():
    knight()
    px, py = -0.21, -0.02
    top = G + 1.06
    cyl("Cloth_Pole", (px, py, (G + top) / 2), 0.018, top - G, verts=6)
    cone("Metal_Finial", (px, py, top + 0.035), 0.034, 0.0, 0.08, verts=4, smooth=False)
    box("Metal_Crossbar", (px + 0.08, py, top - 0.02), (0.18, 0.022, 0.022))
    # 微弯曲战旗：前段展平给徽记，后段自然波浪燕尾
    loc = (px + 0.014, py, top - 0.035)
    rot = (math.radians(-24), 0, 0)
    curved_banner("Enamel_Flag", 0.34, 0.30, 0.024, loc, rot=rot, cols=5, wave=0.026)
    m = Euler(rot).to_matrix()
    p = local_point(rot, (0.16, -0.012, -0.15), loc)
    emblem_anchor(p, m @ Vector((0, -1, 0)), m @ Vector((0, 0, 1)), 0.25)
    arm(-1, (px + 0.02, -0.06, G + 0.25))
    arm(1, (0.15, -0.07, G + 0.18))


# ---------- 4. 匠人（Tooling）：露脸工匠——敞口盔 + 护目镜 + 围裙 + 倒角锻铁重锤 ----------

def build_artisan():
    knight(plume=False, tabard="Cloth")
    for name in ("Metal_Helmet", "Metal_BrowTrim", "Shade_VisorH", "Shade_VisorV"):
        bpy.data.objects.remove(bpy.data.objects[name], do_unlink=True)
    sphere("Stone_Face", (0, -0.01, HEAD_Z - 0.018), HEAD_R * 0.94, seg=12, rings=6)
    for side, tag in ((-1, "L"), (1, "R")):
        sphere(f"Shade_Eye{tag}", (side * 0.052, -0.155, HEAD_Z - 0.022), 0.020, scale=(0.8, 0.5, 1.2), seg=6, rings=4)
        # 护目镜架在头盔前额上方，俯视更俏皮明显
        cyl(f"Metal_Goggle{tag}", (side * 0.060, -0.148, HEAD_Z + 0.082), 0.044, 0.028,
            rot=(math.radians(66), 0, side * math.radians(12)), verts=10, smooth=False)
        cyl(f"Crystal_Lens{tag}", (side * 0.060, -0.156, HEAD_Z + 0.085), 0.029, 0.014,
            rot=(math.radians(66), 0, side * math.radians(12)), verts=8, smooth=False)
    cyl("Shade_GoggleStrap", (0, 0.015, HEAD_Z + 0.070), HEAD_R * 1.07, 0.024, rot=(math.radians(-12), 0, 0), verts=14, caps=False)
    shell("Enamel_Cap", (0, 0.01, HEAD_Z + 0.015), HEAD_R * 1.05, 0.042, seg=12, rings=7)
    cyl("Metal_CapBrim", (0, -0.005, HEAD_Z + 0.050), 0.198, 0.016, rot=(math.radians(-12), 0, 0), verts=14, smooth=False)
    apron = [(-0.12, -0.11), (0.12, -0.11), (0.095, 0.072), (-0.095, 0.072)]
    loc = (0, -0.148, G + 0.16)
    rot = (math.radians(-14), 0, 0)
    prism("Enamel_Apron", apron, 0.022, loc, rot)
    prism_anchor(loc, rot, 0.022, (0, -0.02), 0.16)
    # 锻铁重锤
    grip = Vector((0.15, -0.12, G + 0.18))
    head_c = Vector((-0.25, 0.12, HEAD_Z + 0.10))
    rod("Cloth_HammerHandle", tuple(grip), tuple(head_c), 0.023)
    arm(1, tuple(grip))
    arm(-1, (-0.13, -0.03, SHOULDER[2] + 0.07))
    d = head_c - grip
    sx, sy = d.x, 0.866 * d.y + 0.5 * d.z
    k = -sx / sy
    det = 0.866 * d.z - 0.5 * d.y
    b_ = (k * d.z + 0.5 * d.x) / det
    c_ = (-d.x - d.y * b_) / d.z
    up = Vector((1.0, b_, c_)).normalized()
    aligned_box("Shade_HammerHead", tuple(head_c), (0.145, 0.145, 0.30), up, bevel=0.014)
    for tag, s in (("A", 1), ("B", -1)):
        aligned_box(f"Metal_HammerBand{tag}", tuple(head_c + up * (s * 0.10)), (0.156, 0.156, 0.038), up)


# ---------- 5. 铁链子（Interlock）：重装链枷骑士——棱冠盔、包边鸢形盾、三环相扣链枷 ----------

def build_chain():
    knight(crest_ridge=True)
    profile = [(-0.115, 0.105), (0.115, 0.105), (0.115, -0.04), (0.0, -0.175), (-0.115, -0.04)]
    loc = (-0.175, -0.125, G + 0.23)
    rot = (math.radians(-50), 0, math.radians(-25))
    prism("Enamel_KiteShield", profile, 0.03, loc, rot)
    prism_anchor(loc, rot, 0.03, (0, 0.005), 0.19)
    arm(-1, (-0.13, -0.06, G + 0.21))
    hand = Vector((0.17, -0.07, G + 0.23))
    arm(1, tuple(hand))
    tip = hand + Vector((0.04, -0.01, 0.13))
    rod("Cloth_FlailHandle", tuple(hand - Vector((0, 0, 0.04))), tuple(tip), 0.022)
    u = Vector((0.25, -0.09, 0.96)).normalized()
    a = u.cross(Vector((0, 1, 0))).normalized()
    major, minor, stretch, pitch = 0.054, 0.017, 1.38, 0.098
    for i in range(3):
        c = tip + u * (0.05 + i * pitch)
        axis = a if i % 2 == 0 else u.cross(a)
        bpy.ops.mesh.primitive_torus_add(major_radius=major, minor_radius=minor, major_segments=9,
                                         minor_segments=4, location=c, rotation=frame_rotation(axis, u))
        bpy.context.active_object.scale = (1, stretch, 1)
        slot = "Metal" if i == 1 else "Shade"
        finish(f"{slot}_Link{i}")
    ball = tip + u * (0.05 + 2 * pitch + major * stretch + 0.075)
    sphere("Shade_Ball", tuple(ball), 0.072, seg=8, rings=5)
    for i, dv in enumerate(((1, 0, 0), (-1, 0, 0), (0, -1, 0), (0, 1, 0), (0, 0, 1))):
        dv = Vector(dv)
        bpy.ops.mesh.primitive_cone_add(vertices=4, radius1=0.025, radius2=0, depth=0.062,
                                        location=ball + dv * 0.078,
                                        rotation=frame_rotation(dv, Vector((0, 1, 0)) if dv.z else Vector((0, 0, 1))))
        finish(f"Metal_Spike{i}", smooth=False)


# ---------- 6. 堡垒子（TowerMass）：阶梯石基 + 挑檐圆石堡 + 阵营垛口 + 木拱门 + 双箭窗 ----------

def build_fortress():
    cyl("Shade_Footing", (0, 0, G + 0.025), 0.34, 0.05, verts=16, smooth=False)
    cyl("Stone_Plinth", (0, 0, G + 0.075), 0.305, 0.05, verts=16, smooth=False)
    # 微收腰石塔
    cone("Stone_Tower", (0, 0, G + 0.33), 0.285, 0.255, 0.46, verts=18)
    cyl("Stone_Molding", (0, 0, G + 0.33), 0.285, 0.036, verts=18, smooth=False)
    cone("Enamel_Corbel", (0, 0, G + 0.59), 0.258, 0.33, 0.065, verts=18)
    cyl("Enamel_Parapet", (0, 0, G + 0.655), 0.33, 0.068, verts=18)
    cyl("Cloth_Floor", (0, 0, G + 0.695), 0.275, 0.02, verts=12, smooth=False)
    for i in range(8):
        ang = math.radians(22.5 + 45 * i)
        x, y = math.cos(ang) * 0.288, math.sin(ang) * 0.288
        box(f"Enamel_Merlon{i}", (x, y, G + 0.725), (0.076, 0.118, 0.078), rot=(0, 0, ang), bevel=0.008)
    # 拱形木门 + 石门框
    prism("Stone_DoorFrame", arch_profile(0.095, 0.13, 0.075), 0.04, (0, -0.268, G + 0.08))
    prism("Cloth_Door", arch_profile(0.074, 0.12, 0.06), 0.052, (0, -0.274, G + 0.08))
    for side, tag in ((-1, "L"), (1, "R")):
        ang = math.radians(-90 + side * 44)
        box(f"Shade_Slit{tag}", (math.cos(ang) * 0.262, math.sin(ang) * 0.262, G + 0.44), (0.032, 0.038, 0.095),
            rot=(0, 0, ang + math.pi / 2))
    banner = [(-0.105, 0.0), (0.105, 0.0), (0.105, -0.175), (0.0, -0.24), (-0.105, -0.175)]
    loc = (0, -0.292, G + 0.555)
    rot = (math.radians(-6), 0, 0)
    prism("Enamel_Banner", banner, 0.016, loc, rot)
    rod("Metal_BannerRod", (-0.13, -0.295, G + 0.56), (0.13, -0.295, G + 0.56), 0.012)
    prism_anchor(loc, rot, 0.016, (0, -0.095), 0.17)


# ---------- 7. 连珠子（Connection）：双尖顶瞭望圆塔 + 垛口城墙 + 中央垂旗 ----------

def build_line():
    box("Shade_WallBase", (0, 0, G + 0.025), (0.68, 0.24, 0.05), bevel=0.008)
    for side, tag in ((-1, "L"), (1, "R")):
        x = side * 0.26
        cyl(f"Stone_Plinth{tag}", (x, 0, G + 0.06), 0.145, 0.06, verts=12, smooth=False)
        cyl(f"Stone_Tower{tag}", (x, 0, G + 0.25), 0.122, 0.38, verts=12)
        cyl(f"Stone_Eave{tag}", (x, 0, G + 0.445), 0.138, 0.036, verts=12, smooth=False)
        cone(f"Enamel_Roof{tag}", (x, 0, G + 0.46 + 0.115), 0.158, 0.0, 0.23, verts=12, smooth=False)
        sphere(f"Metal_Finial{tag}", (x, 0, G + 0.70), 0.022, seg=6, rings=4)
        box(f"Shade_Window{tag}", (x, -0.116, G + 0.34), (0.034, 0.028, 0.08))
    box("Stone_Wall", (0, 0, G + 0.16), (0.34, 0.14, 0.26), bevel=0.008)
    box("Enamel_WallCap", (0, 0, G + 0.295), (0.34, 0.158, 0.026))
    for i, x in enumerate((-0.105, 0.0, 0.105)):
        box(f"Enamel_Merlon{i}", (x, 0, G + 0.335), (0.066, 0.135, 0.058), bevel=0.006)
    banner = [(-0.10, 0.0), (0.10, 0.0), (0.10, -0.15), (0.0, -0.205), (-0.10, -0.15)]
    loc = (0, -0.085, G + 0.265)
    rot = (math.radians(-8), 0, 0)
    prism("Enamel_Banner", banner, 0.015, loc, rot)
    prism_anchor(loc, rot, 0.015, (0, -0.08), 0.16)


# ---------- 8. 倍增子（Radial）：哥特微缩修道院——扶壁中殿 + 钟楼尖塔 + 四角星风向标 ----------

def build_multiplier():
    box("Shade_Base", (0, 0.01, G + 0.022), (0.50, 0.62, 0.044), bevel=0.008)
    box("Stone_Nave", (0, 0.09, G + 0.155), (0.39, 0.44, 0.24), bevel=0.008)
    # 两侧扶壁装饰柱
    for side, tag in ((-1, "L"), (1, "R")):
        for i, y in enumerate((-0.03, 0.19)):
            box(f"Stone_Buttress{tag}{i}", (side * 0.20, y, G + 0.14), (0.045, 0.065, 0.21), bevel=0.005)
    prism("Enamel_Roof", [(-0.245, 0.0), (0.245, 0.0), (0.0, 0.205)], 0.48, (0, 0.09, G + 0.275))
    # 屋顶山墙石框（从俯视打破大块纯色屋面，增强修道院轮廓）
    for side, tag in ((-1, "F"), (1, "B")):
        prism(f"Stone_Gable{tag}", [(-0.23, 0.0), (0.23, 0.0), (0.0, 0.19)], 0.032, (0, 0.09 + side * 0.23, G + 0.285))
    box("Cloth_Ridge", (0, 0.09, G + 0.485), (0.045, 0.50, 0.028))
    # 前方钟楼
    box("Stone_Belfry", (0, -0.17, G + 0.25), (0.22, 0.22, 0.46), bevel=0.008)
    box("Stone_BelfryCap", (0, -0.17, G + 0.485), (0.245, 0.245, 0.03), bevel=0.006)
    box("Shade_BellOpening", (0, -0.17, G + 0.40), (0.085, 0.225, 0.105))
    box("Shade_BellOpeningX", (0, -0.17, G + 0.40), (0.225, 0.085, 0.105))
    cone("Enamel_Spire", (0, -0.17, G + 0.50 + 0.175), 0.175, 0.0, 0.35, rot=(0, 0, math.radians(45)), verts=4, smooth=False)
    # 四向放射星芒风向标（俯视读作辐射中心）
    vane_z = G + 0.94
    rod("Metal_VanePole", (0, -0.17, G + 0.78), (0, -0.17, vane_z + 0.03), 0.012)
    sphere("Metal_VaneHub", (0, -0.17, vane_z), 0.032, seg=6, rings=4)
    for i in range(4):
        ang = math.radians(90 * i)
        dv = Vector((math.cos(ang), math.sin(ang), 0))
        bpy.ops.mesh.primitive_cone_add(vertices=4, radius1=0.032, radius2=0, depth=0.14,
                                        location=Vector((0, -0.17, vane_z)) + dv * 0.095,
                                        rotation=frame_rotation(dv, Vector((0, 0, 1))))
        finish(f"Metal_VaneArm{i}", smooth=False)
    prism("Cloth_Door", arch_profile(0.055, 0.10, 0.045), 0.032, (0, -0.278, G + 0.04))
    loc = (0, -0.295, G + 0.26)
    rot = (math.radians(-40), 0, 0)
    prism("Enamel_Lintel", [(-0.095, -0.075), (0.095, -0.075), (0.095, 0.075), (-0.095, 0.075)], 0.016, loc, rot)
    prism_anchor(loc, rot, 0.016, (0, 0), 0.15)


# ---------- 9. 协同子（MultiNode）：阶梯八角符文坛 + 七根六棱晶簇 ----------

def crystal(name, base, direction_deg, lean_deg, length, radius):
    d, l = math.radians(direction_deg), math.radians(lean_deg)
    u = Vector((math.sin(l) * math.cos(d), math.sin(l) * math.sin(d), math.cos(l)))
    body_end = Vector(base) + u * length * 0.68
    tip = Vector(base) + u * length
    rod(f"Crystal_{name}", base, tuple(body_end), radius, verts=6, smooth=False)
    bpy.ops.mesh.primitive_cone_add(vertices=6, radius1=radius, radius2=0, depth=length * 0.32,
                                    location=(body_end + tip) / 2, rotation=(0, math.acos(u.z), math.atan2(u.y, u.x)))
    finish(f"Crystal_{name}Tip", smooth=False)


def build_synergy():
    oct_rot = (0, 0, math.radians(22.5))
    cyl("Shade_PlinthFoot", (0, 0, G + 0.025), 0.37, 0.05, rot=oct_rot, verts=8, smooth=False)
    cyl("Stone_Plinth", (0, 0, G + 0.075), 0.335, 0.05, rot=oct_rot, verts=8, smooth=False)
    cyl("Enamel_Trim", (0, 0, G + 0.118), 0.315, 0.036, rot=oct_rot, verts=8, smooth=False)
    cyl("Stone_Altar", (0, 0.015, G + 0.172), 0.275, 0.075, rot=oct_rot, verts=8, smooth=False)
    top = G + 0.21
    # 前倾小石板挂徽记（完全伸出 Stone_Altar 半径外侧，避免徽记切入坛体）
    loc = (0, -0.268, top - 0.045)
    rot = (math.radians(-42), 0, 0)
    box("Enamel_Plaque", loc, (0.22, 0.022, 0.138), rot=rot)
    m = Euler(rot).to_matrix()
    emblem_anchor(Vector(loc) + m @ Vector((0, -0.011, 0)), m @ Vector((0, -1, 0)), m @ Vector((0, 0, 1)), 0.125)
    crystal("Center", (0, 0.06, top - 0.02), 90, 4, 0.48, 0.072)
    crystal("CenterB", (0.055, 0.05, top - 0.02), 20, 22, 0.32, 0.046)
    crystal("Left", (-0.16, 0.06, top - 0.02), 160, 26, 0.35, 0.054)
    crystal("LeftB", (-0.12, -0.04, top - 0.02), 210, 34, 0.22, 0.038)
    crystal("Right", (0.17, 0.08, top - 0.02), 20, 28, 0.32, 0.052)
    crystal("RightB", (0.13, -0.05, top - 0.02), 320, 36, 0.21, 0.036)
    crystal("Back", (-0.02, 0.20, top - 0.02), 100, 30, 0.28, 0.045)


# ---------- 10. 界碑子（Slab）：双层阶梯宽座 + 雕花侧柱弧顶碑 + 阵营石额 ----------

def build_boundary():
    box("Shade_BaseLow", (0, 0.0, G + 0.025), (0.72, 0.28, 0.05), bevel=0.01)
    box("Stone_BaseTop", (0, 0.01, G + 0.07), (0.62, 0.21, 0.04), bevel=0.008)
    w, h, arch = 0.29, 0.20, 0.16
    loc = (0, 0.035, G + 0.09)
    rot = (math.radians(-26), 0, 0)
    prism("Stone_Stele", arch_profile(w, h, arch, steps=10), 0.12, loc, rot)
    # 两侧立柱边框
    for side, tag in ((-1, "L"), (1, "R")):
        pil_c = local_point(rot, (side * 0.255, -0.01, 0.11), loc)
        box(f"Stone_Pilaster{tag}", tuple(pil_c), (0.065, 0.14, 0.21), rot=rot, bevel=0.008)
    crown = [(-w - 0.016, h - 0.01), (w + 0.016, h - 0.01)]
    for i in range(1, 10):
        t = math.pi * i / 10
        crown.append(((w + 0.016) * math.cos(t), h - 0.01 + (arch + 0.016) * math.sin(t)))
    prism("Enamel_Crown", crown, 0.148, loc, rot)
    keystone = local_point(rot, (0, 0, h + arch + 0.005), loc)
    box("Metal_Keystone", tuple(keystone), (0.065, 0.16, 0.045), rot=rot, bevel=0.006)
    panel_c = local_point(rot, (0, -0.064, 0.105), loc)
    box("Enamel_Panel", tuple(panel_c), (0.35, 0.016, 0.175), rot=rot, bevel=0.004)
    m = Euler(rot).to_matrix()
    emblem_anchor(panel_c + m @ Vector((0, -0.008, 0)), m @ Vector((0, -1, 0)), m @ Vector((0, 0, 1)), 0.165)


PIECES = {
    "basic": build_basic,
    "fortress": build_fortress,
    "line": build_line,
    "multiplier": build_multiplier,
    "synergy": build_synergy,
    "artisan": build_artisan,
    "bannerman": build_bannerman,
    "chain": build_chain,
    "sentry": build_sentry,
    "boundary": build_boundary,
}


def body_objects():
    return [o for o in bpy.data.objects if o.type == "MESH" and not o.name.startswith("Line_")]


def evaluated_world(obj, depsgraph):
    ev = obj.evaluated_get(depsgraph)
    mesh = ev.to_mesh()
    mesh.transform(obj.matrix_world)
    return ev, mesh


def bake_vertex_ao():
    """在导出前为全部本体零件烘焙平滑顶点色 AO（接地压暗 + 朝下暗部 + 邻近零件遮蔽）。"""
    depsgraph = bpy.context.evaluated_depsgraph_get()
    world_samples = []
    for obj in body_objects():
        ev, mesh = evaluated_world(obj, depsgraph)
        pts = [Vector(v.co) for v in mesh.vertices]
        world_samples.append((obj.name, pts))
        ev.to_mesh_clear()

    other_trees = {}
    for name, _ in world_samples:
        foreign = [p for other_name, pts in world_samples if other_name != name for p in pts]
        if foreign:
            kd = KDTree(len(foreign))
            for idx, p in enumerate(foreign):
                kd.insert(p, idx)
            kd.balance()
            other_trees[name] = kd

    for obj in body_objects():
        mesh = obj.data
        mat = obj.matrix_world
        rot = mat.to_3x3()
        kd = other_trees.get(obj.name)
        while mesh.color_attributes:
            mesh.color_attributes.remove(mesh.color_attributes[0])
        attr = mesh.color_attributes.new(name="Color", type="BYTE_COLOR", domain="CORNER")
        mesh.color_attributes.active_color = attr

        vert_ao = []
        for v in mesh.vertices:
            wco = mat @ v.co
            wnorm = (rot @ v.normal).normalized()
            z_ao = 0.78 + 0.22 * max(0.0, min(1.0, wco.z / 0.34))
            up_ao = 0.88 + 0.12 * max(0.0, min(1.0, wnorm.z * 0.5 + 0.5))
            crevice = 1.0
            if kd is not None:
                hits = kd.find_range(wco, 0.085)
                if hits:
                    min_d = min(d for _, _, d in hits)
                    crevice = 0.76 + 0.24 * max(0.0, min(1.0, min_d / 0.085))
            ao = max(0.68, min(1.0, min(z_ao, up_ao) * crevice))
            vert_ao.append((ao, ao, ao, 1.0))

        for poly in mesh.polygons:
            for loop_idx in poly.loop_indices:
                v_idx = mesh.loops[loop_idx].vertex_index
                attr.data[loop_idx].color = vert_ao[v_idx]


def build_outline():
    """按零件位置焊接平滑法线外推 OUTLINE，消除锐角立方体/棱柱描边破面。"""
    depsgraph = bpy.context.evaluated_depsgraph_get()
    verts, faces = [], []
    for obj in body_objects():
        ev, mesh = evaluated_world(obj, depsgraph)
        bm = bmesh.new()
        bm.from_mesh(mesh)
        ev.to_mesh_clear()
        bm.normal_update()

        acc = {}
        for f in bm.faces:
            fn = f.normal * max(f.calc_area(), 1e-6)
            for v in f.verts:
                key = (round(v.co.x, 4), round(v.co.y, 4), round(v.co.z, 4))
                acc[key] = acc.get(key, Vector((0.0, 0.0, 0.0))) + fn

        base = len(verts)
        for v in bm.verts:
            key = (round(v.co.x, 4), round(v.co.y, 4), round(v.co.z, 4))
            n = acc.get(key, v.normal)
            n = n.normalized() if n.length > 1e-6 else v.normal
            verts.append(tuple(v.co + n * OUTLINE))
        for f in bm.faces:
            faces.append([base + v.index for v in f.verts])
        bm.free()

    mesh = bpy.data.meshes.new("Line_Hull")
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new("Line_Hull", mesh)
    bpy.context.collection.objects.link(obj)
    return obj


def triangles_and_extent(objects):
    depsgraph = bpy.context.evaluated_depsgraph_get()
    total, half_w, low = 0, 0.0, 1e9
    for obj in objects:
        ev, mesh = evaluated_world(obj, depsgraph)
        mesh.calc_loop_triangles()
        total += len(mesh.loop_triangles)
        for v in mesh.vertices:
            half_w = max(half_w, abs(v.co.x), abs(v.co.y))
            low = min(low, v.co.z)
        ev.to_mesh_clear()
    return total, half_w, low


def check_ring_budget():
    source = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "src", "godot", "scripts", "PieceModels.cs")
    with open(source, encoding="utf-8") as f:
        match = re.search(r"const int FootRingSegments = (\d+);", f.read())
    if match is None:
        print(f"[chibi] {source} 里找不到 FootRingSegments，无法核对 RUNTIME_RING_TRIS")
        sys.exit(1)
    segments = int(match.group(1))
    if segments * 4 != RUNTIME_RING_TRIS:
        print(f"[chibi] PieceModels.FootRingSegments = {segments}（{segments * 4} 个三角形）与 RUNTIME_RING_TRIS = {RUNTIME_RING_TRIS} 不一致")
        sys.exit(1)


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    out_dir = os.path.abspath(argv[0] if argv else "src/godot/parts/pieces_chibi")
    only = set(argv[1:])
    unknown = only - PIECES.keys()
    if unknown:
        print(f"[chibi] 未知键名 {sorted(unknown)}，可选 {sorted(PIECES)}")
        sys.exit(1)
    check_ring_budget()
    os.makedirs(out_dir, exist_ok=True)
    failures = []
    for key, build in PIECES.items():
        if only and key not in only:
            continue
        clear()
        build()
        # 应用修改器后再烘焙 AO 与计算平滑描边
        bpy.ops.object.select_all(action="DESELECT")
        for obj in body_objects():
            if obj.modifiers:
                bpy.context.view_layer.objects.active = obj
                for mod in list(obj.modifiers):
                    bpy.ops.object.modifier_apply(modifier=mod.name)
        bake_vertex_ao()
        bad = [o.name for o in bpy.data.objects if o.name != ANCHOR and o.name.split("_", 1)[0] not in SLOTS]
        assert not bad, f"{key}: 物体名缺少材质槽前缀 {bad}"
        anchors = [o for o in bpy.data.objects if o.name == ANCHOR]
        body_tris, half_w, low = triangles_and_extent(body_objects())
        hull = build_outline()
        hull_tris, _, _ = triangles_and_extent([hull])
        slots = sorted({o.name.split("_", 1)[0] for o in bpy.data.objects if o.type == "MESH"} | {"Enamel"})
        problems = []
        if body_tris + RUNTIME_RING_TRIS > MAX_BODY:
            problems.append(f"本体 {body_tris} + 圆环 {RUNTIME_RING_TRIS} > {MAX_BODY}")
        if body_tris + RUNTIME_RING_TRIS + hull_tris > MAX_TOTAL:
            problems.append(f"合计 {body_tris + RUNTIME_RING_TRIS + hull_tris} > {MAX_TOTAL}")
        if len(slots) > MAX_SLOTS:
            problems.append(f"材质槽 {len(slots)} > {MAX_SLOTS}")
        if half_w > MAX_HALF_WIDTH:
            problems.append(f"占地半宽 {half_w:.3f} > {MAX_HALF_WIDTH}")
        if len(anchors) != 1:
            problems.append(f"徽记锚点 {len(anchors)} 个")
        if low < G - 0.035:
            problems.append(f"最低点 {low:.3f} 低于格面")
        if problems:
            failures.append(f"{key}: {'；'.join(problems)}")
            print(f"[chibi] {key}: 不导出——{'；'.join(problems)}")
            continue
        path = os.path.join(out_dir, f"{key}.glb")
        bpy.ops.export_scene.gltf(
            filepath=path,
            export_format="GLB",
            export_apply=True,
            export_yup=True,
            export_materials="NONE",
            export_vertex_color="ACTIVE",
            export_active_vertex_color_when_no_material=True,
        )
        parts = len(body_objects())
        print(f"[chibi] {key}: {parts} 个零件，本体 {body_tris} + 圆环 {RUNTIME_RING_TRIS} + 描边 {hull_tris} = "
              f"{body_tris + RUNTIME_RING_TRIS + hull_tris} 三角形，"
              f"占地半宽 {half_w:.3f}，材质槽 {len(slots)} 个 {slots} → {path}")
    if failures:
        print("[chibi] 未通过：" + " | ".join(failures))
        sys.exit(1)


main()
