"""像素 3D（HD-2D）全套十种棋子生成器：在 Blender 中生成十种硬边棱角低模棋子并导出 GLB。

运行（无界面，全部十种）：
  "C:/Program Files/Blender Foundation/Blender 5.3/blender.exe" -b --factory-startup --python tools/blender/chibi_pieces.py -- src/godot/parts/pieces_chibi
生成后必须在 Godot 中重新导入：Godot --headless --path src/godot --import

约定（与 PieceModels.MergeScene 一致）：
- 物体名 = "<材质槽>_<部件名>"，槽限于 Stone / Shade / Metal / Enamel / Cloth / Crystal / Ink。
- 全部本体网格使用 flat shading、世界比例 Box UV 展开（uv_scale=2.0，匹配 32×32 最近邻像素纹理）及平滑顶点 AO（COLOR_0）。
- 空物体 Anchor_Emblem 标出徽记摆放处：局部 +Z = 正面法线，局部 +Y = 图案上方，缩放 = 徽记边长。
- 不导出反向描边壳 Line_Hull（采用 HD-2D 锐利像素纹理与明暗阶调区分轮廓）；保留脚下 96 三角形圆环预算检查。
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
SLOTS = {"Stone", "Shade", "Metal", "Enamel", "Cloth", "Crystal", "Ink"}
MAX_BODY = 1200
RUNTIME_RING_TRIS = 96
MAX_SLOTS = 7
MAX_HALF_WIDTH = 0.42
ANCHOR = "Anchor_Emblem"
UV_SCALE = 2.0


def clear():
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete()
    for block in (bpy.data.meshes, bpy.data.materials):
        for item in list(block):
            block.remove(item)


def finish(name):
    slot = name.split("_", 1)[0]
    assert slot in SLOTS, name
    assert name not in bpy.data.objects, f"重名零件 {name}"
    obj = bpy.context.active_object
    obj.name = name
    obj.data.name = name
    obj.data.shade_flat()
    return obj


# ---------- 硬边基础图元 ----------

def box(name, loc, size, rot=(0.0, 0.0, 0.0)):
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=loc, rotation=rot)
    bpy.context.active_object.scale = size
    return finish(name)


def prism(name, loc, r1, r2, depth, verts=6, rot=(0.0, 0.0, 0.0)):
    bpy.ops.mesh.primitive_cone_add(
        vertices=verts, radius1=r1, radius2=r2, depth=depth,
        location=loc, rotation=rot, end_fill_type="NGON"
    )
    return finish(name)


def hex_ring(name, loc, outer_r, inner_r, height, rot=(0.0, 0.0, 0.0)):
    bm = bmesh.new()
    segs = 6
    top_o, top_i, bot_o, bot_i = [], [], [], []
    hz = height * 0.5
    for i in range(segs):
        a = (math.tau * i) / segs
        ca, sa = math.cos(a), math.sin(a)
        top_o.append(bm.verts.new((ca * outer_r, sa * outer_r, hz)))
        top_i.append(bm.verts.new((ca * inner_r, sa * inner_r, hz)))
        bot_o.append(bm.verts.new((ca * outer_r, sa * outer_r, -hz)))
        bot_i.append(bm.verts.new((ca * inner_r, sa * inner_r, -hz)))
    for i in range(segs):
        j = (i + 1) % segs
        bm.faces.new((top_o[i], top_o[j], top_i[j], top_i[i]))
        bm.faces.new((bot_i[i], bot_i[j], bot_o[j], bot_o[i]))
        bm.faces.new((top_o[i], bot_o[i], bot_o[j], top_o[j]))
        bm.faces.new((top_i[j], bot_i[j], bot_i[i], top_i[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new("tmp")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new("tmp", mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = loc
    obj.rotation_euler = rot
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    return finish(name)


def diamond(name, loc, radius, half_h, verts=4, rot=(0.0, 0.0, 0.0)):
    """尖角菱晶块：上下对锥合成的硬边晶体。"""
    bm = bmesh.new()
    top = bm.verts.new((0.0, 0.0, half_h))
    bot = bm.verts.new((0.0, 0.0, -half_h))
    ring = []
    for i in range(verts):
        a = (math.tau * i) / verts + (math.pi / verts)
        ring.append(bm.verts.new((radius * math.cos(a), radius * math.sin(a), 0.0)))
    for i in range(verts):
        j = (i + 1) % verts
        bm.faces.new((ring[i], ring[j], top))
        bm.faces.new((ring[j], ring[i], bot))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new("tmp")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new("tmp", mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = loc
    obj.rotation_euler = rot
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    return finish(name)


def frame_rotation(axis_z, axis_y):
    z = Vector(axis_z).normalized()
    y = Vector(axis_y)
    y = (y - z * y.dot(z)).normalized()
    x = y.cross(z)
    return Matrix((x, y, z)).transposed().to_euler()


def emblem_anchor(loc, normal, up, size, lift=0.008):
    assert ANCHOR not in bpy.data.objects, "每颗棋子只有一个徽记锚点"
    obj = bpy.data.objects.new(ANCHOR, None)
    bpy.context.collection.objects.link(obj)
    n = Vector(normal).normalized()
    obj.location = Vector(loc) + n * lift
    obj.rotation_euler = frame_rotation(n, up)
    obj.scale = (size, size, size)
    return obj


# ---------- 共用像素甲士基座与头盔 ----------

def pixel_knight_body(tag="", tabard_slot="Enamel", cape=True):
    p = f"{tag}_" if tag else ""
    box(f"Shade_{p}BootL", (-0.072, -0.015, G + 0.044), (0.082, 0.112, 0.088))
    box(f"Shade_{p}BootR", (0.072, -0.015, G + 0.044), (0.082, 0.112, 0.088))
    box(f"{tabard_slot}_{p}Torso", (0.0, 0.0, G + 0.175), (0.24, 0.175, 0.185))
    box(f"Cloth_{p}Belt", (0.0, 0.0, G + 0.128), (0.255, 0.19, 0.042))
    box(f"Ink_{p}Buckle", (0.0, -0.098, G + 0.128), (0.062, 0.022, 0.052))
    box(f"Metal_{p}PauldronL", (-0.158, 0.0, G + 0.242), (0.09, 0.14, 0.09))
    box(f"Metal_{p}PauldronR", (0.158, 0.0, G + 0.242), (0.09, 0.14, 0.09))
    if cape:
        box(f"Cloth_{p}CapeT", (0.0, 0.105, G + 0.198), (0.20, 0.030, 0.155), rot=(math.radians(8), 0.0, 0.0))
        box(f"Cloth_{p}CapeB", (0.0, 0.125, G + 0.082), (0.22, 0.028, 0.105), rot=(math.radians(12), 0.0, 0.0))
    box(f"Metal_{p}Helm", (0.0, -0.005, G + 0.372), (0.22, 0.21, 0.20))
    box(f"Metal_{p}HelmCrown", (0.0, -0.005, G + 0.482), (0.18, 0.17, 0.032))
    box(f"Shade_{p}VisorH", (0.0, -0.110, G + 0.386), (0.16, 0.022, 0.032))
    box(f"Shade_{p}VisorV", (0.0, -0.110, G + 0.352), (0.032, 0.022, 0.09))


# ---------- 1. 普通子（basic）：像素盾卫 ----------

def build_basic():
    pixel_knight_body()
    box("Enamel_HelmCrest", (0.0, 0.01, G + 0.518), (0.052, 0.19, 0.052))
    # 左手倾斜方盾
    s_loc = (-0.185, -0.135, G + 0.215)
    s_rot = (0.0, 0.0, math.radians(-14))
    box("Enamel_ShieldBody", s_loc, (0.185, 0.034, 0.23), rot=s_rot)
    box("Metal_ShieldRim", (-0.185, -0.142, G + 0.315), (0.205, 0.042, 0.030), rot=s_rot)
    box("Enamel_ShieldTip", (-0.185, -0.135, G + 0.088), (0.105, 0.034, 0.052), rot=s_rot)
    m = Euler(s_rot).to_matrix()
    emblem_anchor(Vector(s_loc) + m @ Vector((0.0, -0.017, 0.01)), m @ Vector((0.0, -1.0, 0.0)), m @ Vector((0.0, 0.0, 1.0)), 0.145)
    # 右手宽刃像素长剑
    box("Metal_ArmR", (0.165, -0.08, G + 0.195), (0.068, 0.105, 0.068))
    box("Ink_Crossguard", (0.182, -0.135, G + 0.21), (0.12, 0.030, 0.028))
    box("Shade_Grip", (0.182, -0.135, G + 0.165), (0.028, 0.028, 0.068))
    box("Metal_Blade", (0.182, -0.135, G + 0.335), (0.046, 0.020, 0.215))
    box("Metal_BladeTip", (0.182, -0.135, G + 0.455), (0.026, 0.018, 0.042))


# ---------- 2. 堡垒子（fortress）：高耸石砌箭塔 ----------

def build_fortress():
    box("Stone_Base", (0.0, 0.0, G + 0.055), (0.56, 0.56, 0.11))
    for sx in (-1, 1):
        for sy in (-1, 1):
            box(f"Stone_Buttress_{sx}_{sy}", (sx * 0.215, sy * 0.215, G + 0.20), (0.135, 0.135, 0.29))
    box("Stone_Shaft", (0.0, 0.0, G + 0.29), (0.43, 0.43, 0.41))
    box("Shade_Gate", (0.0, -0.220, G + 0.125), (0.135, 0.028, 0.155))
    box("Metal_GateBar", (0.0, -0.226, G + 0.155), (0.155, 0.020, 0.024))
    # 正面石盾铭牌（避开箭孔，置放清晰徽记）
    box("Enamel_Plaque", (0.0, -0.222, G + 0.345), (0.195, 0.024, 0.155))
    emblem_anchor((0.0, -0.234, G + 0.345), (0.0, -1.0, 0.0), (0.0, 0.0, 1.0), 0.135)
    # 侧面/背面箭孔
    box("Shade_SlitB", (0.0, 0.220, G + 0.35), (0.034, 0.024, 0.115))
    box("Shade_SlitL", (-0.220, 0.0, G + 0.35), (0.024, 0.034, 0.115))
    box("Shade_SlitR", (0.220, 0.0, G + 0.35), (0.024, 0.034, 0.115))
    box("Enamel_Band", (0.0, 0.0, G + 0.50), (0.48, 0.48, 0.052))
    box("Stone_Deck", (0.0, 0.0, G + 0.56), (0.53, 0.53, 0.072))
    merlon_coords = [
        (-0.205, -0.205), (0.0, -0.205), (0.205, -0.205),
        (-0.205, 0.205), (0.0, 0.205), (0.205, 0.205),
        (-0.205, 0.0), (0.205, 0.0),
    ]
    for idx, (mx, my) in enumerate(merlon_coords):
        box(f"Stone_Merlon{idx}", (mx, my, G + 0.64), (0.112, 0.112, 0.092))
    box("Enamel_Roof", (0.0, 0.0, G + 0.63), (0.25, 0.25, 0.072))
    box("Metal_FlagPole", (0.0, 0.0, G + 0.765), (0.026, 0.026, 0.21))
    box("Enamel_Pennant", (0.075, 0.0, G + 0.825), (0.135, 0.024, 0.072))
    box("Ink_Finial", (0.0, 0.0, G + 0.885), (0.044, 0.044, 0.042))


# ---------- 3. 连珠子（line）：双晶连桥（与铁链子明显区隔）----------

def build_line():
    # 横跨左右的方石双座 + 粗重金钢连桥横梁 + 两枚对称晶塔
    box("Stone_PlinthL", (-0.23, 0.0, G + 0.065), (0.22, 0.26, 0.13))
    box("Stone_PlinthR", (0.23, 0.0, G + 0.065), (0.22, 0.26, 0.13))
    box("Metal_BridgeSpan", (0.0, 0.0, G + 0.22), (0.58, 0.16, 0.09))
    box("Ink_BridgeTrim", (0.0, 0.0, G + 0.27), (0.48, 0.18, 0.032))
    box("Enamel_CenterMedallion", (0.0, -0.09, G + 0.22), (0.18, 0.024, 0.16))
    emblem_anchor((0.0, -0.102, G + 0.22), (0.0, -1.0, 0.0), (0.0, 0.0, 1.0), 0.135)
    # 左右高耸菱晶双塔
    for side, tag in ((-1, "L"), (1, "R")):
        x = side * 0.23
        box(f"Metal_Collar{tag}", (x, 0.0, G + 0.155), (0.18, 0.18, 0.055))
        box(f"Crystal_Pillar{tag}", (x, 0.0, G + 0.34), (0.13, 0.13, 0.28))
        diamond(f"Crystal_Tip{tag}", (x, 0.0, G + 0.56), 0.095, 0.105, verts=4)
        box(f"Enamel_Cap{tag}", (x, 0.0, G + 0.45), (0.16, 0.16, 0.04))


# ---------- 4. 倍增子（multiplier）：阶梯金字塔 + 放射四翼 ----------

def build_multiplier():
    # 三层阶梯方金字塔底座
    box("Stone_Tier1", (0.0, 0.0, G + 0.055), (0.54, 0.54, 0.11))
    box("Enamel_Tier2", (0.0, 0.0, G + 0.155), (0.40, 0.40, 0.095))
    box("Stone_Tier3", (0.0, 0.0, G + 0.245), (0.28, 0.28, 0.09))
    # 四向放射状斜展尖翼（强放射星形剪影）
    for i in range(4):
        ang = i * (math.pi * 0.5) + (math.pi * 0.25)
        dx, dy = math.cos(ang) * 0.22, math.sin(ang) * 0.22
        box(f"Ink_Wing{i}", (dx, dy, G + 0.31), (0.20, 0.048, 0.16), rot=(0.0, math.radians(-18), ang))
        box(f"Crystal_WingGem{i}", (dx * 1.18, dy * 1.18, G + 0.39), (0.08, 0.044, 0.10), rot=(0.0, math.radians(-18), ang))
    # 中心核心方柱 + 悬浮菱晶
    box("Metal_Core", (0.0, 0.0, G + 0.37), (0.15, 0.15, 0.18))
    diamond("Crystal_Crown", (0.0, 0.0, G + 0.60), 0.125, 0.145, verts=4)
    # 正面二层阶牌放徽记
    box("Enamel_Plaque", (0.0, -0.208, G + 0.155), (0.16, 0.022, 0.12))
    emblem_anchor((0.0, -0.220, G + 0.155), (0.0, -1.0, 0.12), (0.0, 0.12, 1.0), 0.11)


# ---------- 5. 协同子（synergy）：多节点水晶簇阵 ----------

def build_synergy():
    prism("Stone_Base", (0.0, 0.0, G + 0.055), 0.34, 0.30, 0.11, verts=6)
    box("Metal_Ring", (0.0, 0.0, G + 0.13), (0.44, 0.44, 0.045))
    # 中央主晶柱
    box("Crystal_Main", (0.0, 0.0, G + 0.34), (0.15, 0.15, 0.38))
    diamond("Crystal_MainTip", (0.0, 0.0, G + 0.61), 0.11, 0.11, verts=4)
    # 4 枚环绕聚合小晶柱（高低错落）
    nodes = [(-0.20, -0.06, 0.24, 15), (0.20, -0.06, 0.26, -15), (-0.12, 0.19, 0.29, 10), (0.14, 0.18, 0.23, -12)]
    for i, (nx, ny, h_top, tilt) in enumerate(nodes):
        rot = (math.radians(tilt * 0.5), math.radians(tilt), 0.0)
        box(f"Crystal_Node{i}", (nx, ny, G + 0.18), (0.095, 0.095, h_top), rot=rot)
        box(f"Enamel_NodeCollar{i}", (nx, ny, G + 0.115), (0.12, 0.12, 0.045), rot=rot)
    # 正前方倾斜阵营铭牌
    box("Enamel_FrontTag", (0.0, -0.215, G + 0.135), (0.16, 0.032, 0.13), rot=(math.radians(-18), 0.0, 0.0))
    m = Euler((math.radians(-18), 0.0, 0.0)).to_matrix()
    emblem_anchor(Vector((0.0, -0.215, G + 0.135)) + m @ Vector((0.0, -0.016, 0.0)), m @ Vector((0.0, -1.0, 0.0)), m @ Vector((0.0, 0.0, 1.0)), 0.11)


# ---------- 6. 匠人（artisan）：斜扛重锤的像素工匠（与旗手子明显区分）----------

def build_artisan():
    pixel_knight_body(cape=False)
    # 平顶工匠帽檐 + 黄铜护目镜凸框
    box("Cloth_Apron", (0.0, -0.094, G + 0.155), (0.18, 0.024, 0.20))
    box("Ink_GoggleRim", (0.0, -0.114, G + 0.395), (0.195, 0.026, 0.062))
    box("Enamel_ApronBib", (0.0, -0.106, G + 0.175), (0.14, 0.018, 0.13))
    emblem_anchor((0.0, -0.116, G + 0.175), (0.0, -1.0, 0.0), (0.0, 0.0, 1.0), 0.11)
    # 右肩斜扛巨大方石/铁锻锤（强横向与斜向锤头轮廓！）
    h_rot = (math.radians(-15), math.radians(-38), math.radians(10))
    m = Euler(h_rot).to_matrix()
    handle_pos = Vector((0.18, -0.02, G + 0.34))
    box("Cloth_HammerShaft", tuple(handle_pos), (0.042, 0.042, 0.44), rot=h_rot)
    head_pos = handle_pos + m @ Vector((0.0, 0.0, 0.20))
    box("Stone_HammerHead", tuple(head_pos), (0.24, 0.135, 0.145), rot=h_rot)
    box("Ink_HammerBand", tuple(head_pos), (0.07, 0.148, 0.158), rot=h_rot)
    # 左手提方木工具箱
    box("Cloth_Toolbox", (-0.23, -0.04, G + 0.12), (0.13, 0.16, 0.13))
    box("Metal_ToolboxLid", (-0.23, -0.04, G + 0.195), (0.145, 0.175, 0.032))


# ---------- 7. 旗手子（bannerman）：高杆宽幅战旗官 ----------

def build_bannerman():
    pixel_knight_body(cape=True)
    # 双翼仪仗头盔
    box("Ink_WingL", (-0.125, 0.0, G + 0.435), (0.052, 0.042, 0.12))
    box("Ink_WingR", (0.125, 0.0, G + 0.435), (0.052, 0.042, 0.12))
    # 右前高耸方木旗杆 + 横梁
    box("Cloth_Pole", (0.155, -0.06, G + 0.45), (0.036, 0.036, 0.86))
    box("Ink_Crossbar", (-0.01, -0.06, G + 0.81), (0.36, 0.032, 0.032))
    box("Ink_SpearTop", (0.155, -0.06, G + 0.93), (0.058, 0.046, 0.092))
    box("Metal_HandR", (0.155, -0.07, G + 0.24), (0.064, 0.064, 0.064))
    # 宽大阶梯燕尾战旗
    box("Enamel_BannerMain", (-0.01, -0.06, G + 0.64), (0.31, 0.030, 0.30))
    box("Ink_BannerTrim", (-0.01, -0.075, G + 0.775), (0.32, 0.020, 0.034))
    box("Cloth_TailL", (-0.10, -0.06, G + 0.45), (0.105, 0.028, 0.088))
    box("Cloth_TailR", (0.08, -0.06, G + 0.45), (0.105, 0.028, 0.088))
    emblem_anchor((-0.01, -0.076, G + 0.635), (0.0, -1.0, 0.0), (0.0, 0.0, 1.0), 0.195)


# ---------- 8. 铁链子（chain）：互扣铁链锚柱 ----------

def build_chain():
    prism("Stone_PylonBase", (0.0, 0.0, G + 0.055), 0.30, 0.27, 0.11, verts=6)
    prism("Stone_PylonCore", (0.0, 0.0, G + 0.285), 0.20, 0.16, 0.37, verts=6)
    prism("Enamel_PylonCap", (0.0, 0.0, G + 0.505), 0.22, 0.14, 0.088, verts=6)
    box("Ink_Finial", (0.0, 0.0, G + 0.58), (0.078, 0.078, 0.072))
    # 粗大六边形互扣链环
    hex_ring("Metal_ChainBot", (0.0, 0.0, G + 0.16), 0.29, 0.20, 0.064, rot=(math.radians(8), math.radians(-10), 0.0))
    hex_ring("Metal_ChainL", (-0.18, -0.06, G + 0.29), 0.155, 0.085, 0.052, rot=(math.radians(68), 0.0, math.radians(24)))
    hex_ring("Metal_ChainR", (0.18, -0.05, G + 0.33), 0.155, 0.085, 0.052, rot=(math.radians(-68), 0.0, math.radians(-22)))
    hex_ring("Metal_ChainTop", (0.0, -0.02, G + 0.40), 0.25, 0.165, 0.058, rot=(math.radians(-12), math.radians(14), 0.0))
    box("Enamel_Clasp", (0.0, -0.225, G + 0.265), (0.14, 0.048, 0.135))
    emblem_anchor((0.0, -0.250, G + 0.265), (0.0, -1.0, 0.0), (0.0, 0.0, 1.0), 0.115)


# ---------- 9. 哨兵子（sentry）：背负交叉长矛的哨卫 ----------

def build_sentry():
    pixel_knight_body(cape=False)
    box("Ink_HelmPlume", (0.0, 0.0, G + 0.525), (0.055, 0.18, 0.065))
    # 高耸 X 交叉双长矛（强烈高耸交叉尖锋剪影）
    for side, tag in ((-1, "L"), (1, "R")):
        ang = math.radians(side * 24)
        rot = (0.0, ang, 0.0)
        m = Euler(rot).to_matrix()
        mid = Vector((0.0, 0.125 + (0.025 if side > 0 else 0.0), G + 0.44))
        box(f"Cloth_SpearShaft{tag}", tuple(mid), (0.032, 0.032, 0.78), rot=rot)
        tip = mid + m @ Vector((0.0, 0.0, 0.44))
        diamond(f"Metal_SpearHead{tag}", tuple(tip), 0.048, 0.095, verts=4, rot=rot)
        box(f"Enamel_Tassel{tag}", tuple(mid + m @ Vector((0.0, 0.0, 0.32))), (0.056, 0.056, 0.065), rot=rot)
    # 正前方塔盾
    box("Enamel_GuardShield", (0.0, -0.155, G + 0.195), (0.21, 0.036, 0.25), rot=(math.radians(-8), 0.0, 0.0))
    box("Metal_GuardRim", (0.0, -0.162, G + 0.31), (0.23, 0.042, 0.030), rot=(math.radians(-8), 0.0, 0.0))
    m = Euler((math.radians(-8), 0.0, 0.0)).to_matrix()
    emblem_anchor(Vector((0.0, -0.155, G + 0.195)) + m @ Vector((0.0, -0.018, 0.0)), m @ Vector((0.0, -1.0, 0.0)), m @ Vector((0.0, 0.0, 1.0)), 0.15)


# ---------- 10. 界碑子（boundary）：矮宽雕纹石界碑（与高耸堡垒明显区分）----------

def build_boundary():
    # 宽阔低矮基台
    box("Stone_Plinth", (0.0, 0.0, G + 0.048), (0.64, 0.34, 0.096))
    box("Stone_Step", (0.0, 0.0, G + 0.125), (0.54, 0.26, 0.072))
    # 矮宽主碑体
    box("Stone_Slab", (0.0, 0.01, G + 0.26), (0.48, 0.16, 0.24))
    box("Stone_Lintel", (0.0, 0.01, G + 0.40), (0.54, 0.20, 0.065))
    box("Ink_CapTrim", (0.0, 0.01, G + 0.45), (0.40, 0.15, 0.042))
    # 左右护碑矮石墩
    for side, tag in ((-1, "L"), (1, "R")):
        box(f"Stone_Bollard{tag}", (side * 0.275, -0.05, G + 0.21), (0.095, 0.11, 0.19))
        box(f"Ink_BollardCap{tag}", (side * 0.275, -0.05, G + 0.32), (0.108, 0.12, 0.036))
    # 宽大倾斜阵营铭碑面板
    box("Enamel_Tablet", (0.0, -0.088, G + 0.265), (0.34, 0.030, 0.17), rot=(math.radians(-6), 0.0, 0.0))
    m = Euler((math.radians(-6), 0.0, 0.0)).to_matrix()
    emblem_anchor(Vector((0.0, -0.088, G + 0.265)) + m @ Vector((0.0, -0.015, 0.0)), m @ Vector((0.0, -1.0, 0.0)), m @ Vector((0.0, 0.0, 1.0)), 0.155)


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
    return [o for o in bpy.data.objects if o.type == "MESH"]


def evaluated_world(obj, depsgraph):
    ev = obj.evaluated_get(depsgraph)
    mesh = ev.to_mesh()
    mesh.transform(obj.matrix_world)
    return ev, mesh


def bake_box_uv(obj):
    """按世界坐标比例与朝向投影硬边 Box UV，使所有表面以均一像素密度采样 32×32 最近邻纹理。"""
    mesh = obj.data
    bpy.context.view_layer.update()
    bm = bmesh.new()
    bm.from_mesh(mesh)
    uv_layer = bm.loops.layers.uv.verify()
    mat = obj.matrix_world
    rot_m = mat.to_3x3()
    for face in bm.faces:
        n = (rot_m @ face.normal).normalized()
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop in face.loops:
            wp = mat @ loop.vert.co
            if az >= ax and az >= ay:
                u, v = wp.x * UV_SCALE, wp.y * UV_SCALE
            elif ax >= ay and ax >= az:
                u, v = wp.y * UV_SCALE, wp.z * UV_SCALE
            else:
                u, v = wp.x * UV_SCALE, wp.z * UV_SCALE
            loop[uv_layer].uv = (u, v)
    bm.to_mesh(mesh)
    bm.free()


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
        bpy.ops.object.select_all(action="DESELECT")
        for obj in body_objects():
            bake_box_uv(obj)
        bake_vertex_ao()
        bad = [o.name for o in bpy.data.objects if o.name != ANCHOR and o.name.split("_", 1)[0] not in SLOTS]
        assert not bad, f"{key}: 物体名缺少材质槽前缀 {bad}"
        anchors = [o for o in bpy.data.objects if o.name == ANCHOR]
        body_tris, half_w, low = triangles_and_extent(body_objects())
        slots = sorted({o.name.split("_", 1)[0] for o in bpy.data.objects if o.type == "MESH"} | {"Enamel"})
        problems = []
        if body_tris + RUNTIME_RING_TRIS > MAX_BODY:
            problems.append(f"本体 {body_tris} + 圆环 {RUNTIME_RING_TRIS} > {MAX_BODY}")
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
            export_texcoords=True,
            export_normals=True,
            export_materials="NONE",
            export_vertex_color="ACTIVE",
            export_active_vertex_color_when_no_material=True,
        )
        parts = len(body_objects())
        print(f"[pixel3d] {key}: {parts} 个零件，本体 {body_tris} + 圆环 {RUNTIME_RING_TRIS} = {body_tris + RUNTIME_RING_TRIS} 三角形，"
              f"占地半宽 {half_w:.3f}，材质槽 {len(slots)} 个 {slots} → {path}")
    if failures:
        print("[chibi] 未通过：" + " | ".join(failures))
        sys.exit(1)


main()
