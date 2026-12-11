"""卡通地形装饰 v2（12-10-v2-terrain-props-models）：在 Blender 里用代码雕塑 20 种 Kind（71 档）高精手绘风地形装饰 glb，
含顶点色 AO + 微风摆动权重（COLOR_0 RGB+A）、应用倒角修改器、位置量化焊接平滑描边（Line_Hull）及全量硬校验。

运行（无界面，全部）：
  "C:/Program Files/Blender Foundation/Blender 5.3/blender.exe" -b --factory-startup \
      --python tools/blender/chibi_terrain.py -- src/godot/parts/terrain_chibi
只生成其中几种：在输出目录后面追加 Kind 名，如 `... -- src/godot/parts/terrain_chibi rock chest`。
生成后必须在 Godot 里重新导入：Godot --headless --path src/godot --import
"""
import math
import os
import random
import re
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector
from mathutils.kdtree import KDTree

SLOTS = {"Stone", "Shade", "Wood", "Leaf", "Moss", "Water", "Crystal", "Gold", "Flame", "Glow", "Bloom", "Bone"}
MAX_BODY = 600
MAX_SLOTS = 7
BOUNDS_TOL = 0.006
CENTER_CLEAR = 0.36
CENTER_MAX_Z = 0.0072
CENTER_MAX_Z_OF = {"stele": 0.045}
FLAT = "chibi_flat"
WIND = "chibi_wind"  # 自定义属性 [z0, z1, strength]：烘焙到顶点 Alpha（微风摆动权重）

# 描边厚度：大件障碍 0.018–0.022，小件与设施按体量收细。
OUTLINE = {
    "rock": 0.022, "ruins": 0.020, "pines": 0.019, "crystal": 0.020, "brazier": 0.018, "arch": 0.020, "chest": 0.018,
    "trees": 0.015, "desert": 0.014, "marsh": 0.012, "crag": 0.013, "shallows": 0.010,
    "fence_x": 0.014, "fence_z": 0.014, "bridge": 0.013, "stele": 0.014, "rock_slab": 0.012,
    "grass": 0.010, "pebble": 0.010, "flower": 0.007, "islet": 0.018,
}

# 档数：与 TerrainParts.Kind 一一对应（脚本启动时从 C# 读出来核对）。
VARIANTS = {
    "rock": 6, "ruins": 4, "pines": 7, "trees": 4, "desert": 6, "marsh": 6, "crag": 4, "shallows": 6,
    "fence_x": 1, "fence_z": 1, "bridge": 1, "grass": 4, "crystal": 3, "brazier": 2, "arch": 2, "chest": 2,
    "pebble": 3, "flower": 3, "stele": 2, "rock_slab": 4, "islet": 3,
}

# 放在可落子格上的装饰：格心圆内只许贴地薄片。
PLAYABLE = {"trees", "desert", "marsh", "crag", "shallows", "bridge", "grass", "pebble", "flower", "stele", "rock_slab"}

# terrain_full_art 现有部件的包围盒（Godot 坐标 min x,y,z / max x,y,z）。
OLD_BOUNDS = {
    "arch_0": ((-0.370, -0.015, -0.100), (0.370, 0.700, 0.338)),
    "arch_1": ((-0.100, -0.020, -0.370), (0.339, 0.700, 0.370)),
    "brazier_0": ((-0.240, -0.020, -0.240), (0.300, 0.600, 0.250)),
    "brazier_1": ((-0.237, -0.011, -0.237), (0.311, 0.600, 0.246)),
    "bridge": ((-0.450, -0.060, -0.450), (0.450, 0.130, 0.450)),
    "chest": ((-0.286, -0.020, -0.336), (0.335, 0.247, 0.282)),
    "crag": ((-0.450, -0.030, -0.450), (0.450, 0.056, 0.450)),
    "crystal": ((-0.357, -0.052, -0.327), (0.331, 0.570, 0.318)),
    "desert": ((-0.430, -0.001, -0.430), (0.428, 0.230, 0.428)),
    "fence_x": ((-0.480, 0.000, -0.025), (0.480, 0.303, 0.025)),
    "fence_z": ((-0.025, 0.000, -0.480), (0.025, 0.303, 0.480)),
    "flower_0": ((0.325, 0.000, -0.450), (0.457, 0.054, -0.331)),
    "flower_1": ((0.319, 0.000, 0.327), (0.449, 0.062, 0.415)),
    "flower_2": ((-0.437, 0.000, 0.317), (-0.316, 0.057, 0.435)),
    "grass_0": ((-0.436, -0.004, -0.428), (-0.272, 0.167, -0.277)),
    "grass_1": ((0.280, -0.004, -0.410), (0.423, 0.169, -0.283)),
    "grass_2": ((0.294, -0.004, 0.288), (0.409, 0.195, 0.438)),
    "grass_3": ((-0.433, -0.004, 0.280), (-0.291, 0.189, 0.409)),
    "marsh": ((-0.395, 0.000, -0.396), (0.402, 0.215, 0.400)),
    "pebble_0": ((-0.449, -0.017, -0.458), (-0.334, 0.047, -0.306)),
    "pebble_1": ((0.302, -0.014, -0.449), (0.417, 0.041, -0.341)),
    "pebble_2": ((0.313, -0.013, 0.300), (0.440, 0.045, 0.418)),
    "pines": ((-0.366, 0.000, -0.339), (0.366, 0.720, 0.339)),
    "rock": ((-0.395, -0.130, -0.388), (0.407, 0.448, 0.397)),
    "ruins": ((-0.320, 0.000, -0.320), (0.320, 0.545, 0.320)),
    "shallows": ((-0.434, -0.013, -0.431), (0.429, 0.031, 0.433)),
    "stele_0": ((-0.390, 0.000, -0.365), (-0.210, 0.340, -0.235)),
    "stele_1": ((-0.390, 0.000, -0.365), (-0.210, 0.370, -0.235)),
    "trees": ((-0.426, 0.000, -0.427), (0.430, 0.254, 0.428)),
    "rock_slab": ((-0.450, -0.030, -0.450), (0.450, 0.060, 0.450)),
    "islet_0": ((-0.420, -0.960, -0.420), (0.420, 0.005, 0.420)),
    "islet_1": ((-0.440, -1.080, -0.440), (0.440, 0.005, 0.440)),
    "islet_2": ((-0.460, -0.840, -0.460), (0.460, 0.005, 0.460)),
}

CORNERS = [(-1.0, 1.0), (1.0, 1.0), (1.0, -1.0), (-1.0, -1.0)]


def old_center(stem):
    (lo, hi) = OLD_BOUNDS[stem]
    return Vector(((lo[0] + hi[0]) / 2, -(lo[2] + hi[2]) / 2, 0.0))


def corner(k, reach):
    cx, cy = CORNERS[k % 4]
    return Vector((cx * reach, cy * reach, 0.0))


# ---------- 场景与基础雕塑图元 ----------

def clear():
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete()
    for block in (bpy.data.meshes, bpy.data.materials):
        for item in list(block):
            block.remove(item)


_names = {}


def unique(name):
    n = _names.get(name, 0)
    _names[name] = n + 1
    return name if n == 0 else f"{name}{n}"


def finish(name, smooth=True, bevel=0.0, flat=False, wind=None):
    slot = name.split("_", 1)[0]
    assert slot in SLOTS, name
    name = unique(name)
    obj = bpy.context.active_object
    obj.name = name
    obj.data.name = name
    if bevel > 0:
        mod = obj.modifiers.new("Bevel", "BEVEL")
        mod.width = bevel
        mod.segments = 1
        mod.limit_method = "NONE"
    obj.data.shade_flat()
    if flat:
        obj[FLAT] = True
    if wind is not None:
        obj[WIND] = list(wind)
    return obj


def sphere(name, loc, radius, scale=(1, 1, 1), seg=8, rings=5, rot=(0, 0, 0), smooth=True, wind=None):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=seg, ring_count=rings, radius=radius, location=loc, rotation=rot)
    bpy.context.active_object.scale = scale
    return finish(name, smooth, wind=wind)


def faceted_rock(name, loc, radius, scale=(1, 1, 1), rng=None, jitter=0.14, subdiv=1, rot=(0, 0, 0), flatten_top=False, smooth=False):
    """手绘削面石块：二十面体按散列切角挤捏，可平顶削面以呈现层次化岩体。"""
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=subdiv, radius=radius, location=(0, 0, 0))
    obj = bpy.context.active_object
    if rng is not None and jitter > 0:
        for v in obj.data.vertices:
            f = 1.0 + jitter * (rng.random() * 2 - 1)
            v.co.x *= f
            v.co.y *= f
            v.co.z *= 1.0 + jitter * 0.65 * (rng.random() * 2 - 1)
            if flatten_top and v.co.z > radius * 0.42:
                v.co.z = radius * (0.42 + 0.14 * rng.random())
    obj.location = loc
    obj.rotation_euler = rot
    obj.scale = scale
    return finish(name, smooth)


def cyl(name, loc, radius, depth, rot=(0, 0, 0), verts=8, smooth=True, bevel=0.0, caps=True, scale=(1, 1, 1), flat=False, wind=None):
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=radius, depth=depth, location=loc, rotation=rot,
                                        end_fill_type="NGON" if caps else "NOTHING")
    bpy.context.active_object.scale = scale
    return finish(name, smooth, bevel, flat, wind=wind)


def cone(name, loc, r1, r2, depth, rot=(0, 0, 0), verts=8, smooth=True, caps=True, scale=(1, 1, 1), wind=None):
    bpy.ops.mesh.primitive_cone_add(vertices=verts, radius1=r1, radius2=r2, depth=depth, location=loc, rotation=rot,
                                    end_fill_type="NGON" if caps else "NOTHING")
    bpy.context.active_object.scale = scale
    return finish(name, smooth, wind=wind)


def box(name, loc, size, rot=(0, 0, 0), bevel=0.0, wind=None):
    bpy.ops.mesh.primitive_cube_add(size=1, location=loc, rotation=rot)
    bpy.context.active_object.scale = size
    return finish(name, smooth=False, bevel=bevel, wind=wind)


def rod(name, p0, p1, radius, verts=6, caps=True, smooth=True, wind=None):
    d = Vector(p1) - Vector(p0)
    mid = (Vector(p0) + Vector(p1)) / 2
    tilt = math.acos(max(-1.0, min(1.0, d.z / d.length)))
    heading = math.atan2(d.y, d.x)
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=radius, depth=d.length, location=mid,
                                        rotation=(0, tilt, heading), end_fill_type="NGON" if caps else "NOTHING")
    return finish(name, smooth, wind=wind)


def spike(name, base, direction, length, radius, verts=6, smooth=False, wind=None):
    d = Vector(direction).normalized()
    center = Vector(base) + d * (length / 2)
    bpy.ops.mesh.primitive_cone_add(vertices=verts, radius1=radius, radius2=0, depth=length, location=center,
                                    rotation=(0, math.acos(max(-1.0, min(1.0, d.z))), math.atan2(d.y, d.x)))
    return finish(name, smooth, wind=wind)


def mesh_object(name, verts, faces, smooth=False, flat=False, wind=None):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new("tmp", mesh)
    bpy.context.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    return finish(name, smooth, flat=flat, wind=wind)


def prism(name, profile, thickness, loc, rot=(0, 0, 0), smooth=False, bevel=0.0):
    n = len(profile)
    verts = [(x, -thickness / 2, z) for x, z in profile] + [(x, thickness / 2, z) for x, z in profile]
    faces = [list(range(n)), list(reversed(range(n, 2 * n)))]
    for i in range(n):
        j = (i + 1) % n
        faces.append([j, i, n + i, n + j])
    obj = mesh_object(name, verts, faces, smooth)
    obj.location = loc
    obj.rotation_euler = rot
    if bevel > 0:
        mod = obj.modifiers.new("Bevel", "BEVEL")
        mod.width = bevel
        mod.segments = 1
        mod.limit_method = "NONE"
    return obj


def fluted_cyl(name, loc, r_outer, r_inner, height, ribs=8, tilt=(0, 0, 0), smooth=False):
    """带槽纹（凹肋）的古柱/棱柱，封闭流形。"""
    n = ribs * 2
    hz = height / 2
    verts = []
    for z in (-hz, hz):
        for i in range(n):
            a = 2 * math.pi * i / n
            r = r_outer if i % 2 == 0 else r_inner
            verts.append((math.cos(a) * r, math.sin(a) * r, z))
    faces = [list(reversed(range(n))), list(range(n, 2 * n))]
    for i in range(n):
        j = (i + 1) % n
        faces.append([i, j, n + j, n + i])
    obj = mesh_object(name, verts, faces, smooth=smooth)
    obj.location = loc
    obj.rotation_euler = tilt
    return obj


def scalloped_pine_tier(name, loc, r_outer, r_inner, height, lobes=8, rot_z=0.0, droop=0.015, wind=None):
    """手绘感星形扇贝松针层：交替凸出枝梢与内凹裙边，闭合多面体。"""
    n = lobes * 2
    verts = [(0.0, 0.0, height), (0.0, 0.0, 0.01)]  # 0 树尖, 1 底心
    for i in range(n):
        a = rot_z + 2 * math.pi * i / n
        outer = (i % 2 == 0)
        r = r_outer if outer else r_inner
        z = -droop if outer else droop * 0.45
        verts.append((math.cos(a) * r, math.sin(a) * r, z))
    faces = []
    for i in range(n):
        j = (i + 1) % n
        faces.append([0, 2 + i, 2 + j])
        faces.append([1, 2 + j, 2 + i])
    obj = mesh_object(name, verts, faces, smooth=False, wind=wind)
    obj.location = loc
    return obj


def curved_blade(name, base, dir_xy, height, width, lean_out=0.055, curl_drop=0.015, twist=0.0, wind=None):
    """微弯弧形草叶/芦苇/火舌（闭合棱锥截面 3 段）：造型自然弧垂、支持微风权重。"""
    d = Vector((dir_xy[0], dir_xy[1], 0.0))
    d = d.normalized() if d.length > 1e-6 else Vector((1.0, 0.0, 0.0))
    side = Vector((-d.y, d.x, 0.0))
    b = Vector(base)
    mid1 = b + d * (lean_out * 0.42) + Vector((0, 0, height * 0.46)) + side * (twist * 0.5)
    mid2 = b + d * (lean_out * 0.88) + Vector((0, 0, height * 0.82)) + side * twist
    tip = b + d * (lean_out * 1.15) + Vector((0, 0, height - curl_drop)) + side * (twist * 1.3)
    rings = []
    for pos, w in ((b, width), (mid1, width * 0.68), (mid2, width * 0.34)):
        rings.append([
            tuple(pos - side * w - d * (w * 0.42)),
            tuple(pos + side * w - d * (w * 0.42)),
            tuple(pos + d * (w * 0.52)),
        ])
    verts = [p for ring in rings for p in ring] + [tuple(tip)]
    top_idx = len(verts) - 1
    faces = [[0, 2, 1]]  # 底封
    for r in range(2):
        o0, o1 = r * 3, (r + 1) * 3
        for k in range(3):
            nk = (k + 1) % 3
            faces.append([o0 + k, o0 + nk, o1 + nk, o1 + k])
    o2 = 6
    for k in range(3):
        nk = (k + 1) % 3
        faces.append([o2 + k, o2 + nk, top_idx])
    return mesh_object(name, verts, faces, smooth=True, wind=wind)


def arch_profile(half_w, rect_h, arch_h, steps=8):
    pts = [(-half_w, 0.0), (half_w, 0.0), (half_w, rect_h)]
    for i in range(1, steps):
        t = math.pi * i / steps
        pts.append((half_w * math.cos(t), rect_h + arch_h * math.sin(t)))
    pts.append((-half_w, rect_h))
    return pts


def ribbon(name, points, widths, z=0.004, thick=0.006):
    """贴地的渐细折线带（支持定宽或逐点宽度列表），不进描边。"""
    n = len(points)
    if isinstance(widths, (int, float)):
        ws = [float(widths)] * n
    else:
        ws = list(widths)
    left, right = [], []
    for i, p in enumerate(points):
        a = points[max(i - 1, 0)]
        b = points[min(i + 1, n - 1)]
        t = Vector((b[0] - a[0], b[1] - a[1], 0)).normalized()
        nrm = Vector((-t.y, t.x, 0)) * (ws[i] / 2)
        left.append(Vector((p[0], p[1], 0)) + nrm)
        right.append(Vector((p[0], p[1], 0)) - nrm)
    verts = []
    for p in left + right:
        verts.append((p.x, p.y, z - thick))
    for p in left + right:
        verts.append((p.x, p.y, z))
    faces = []
    top = 2 * n
    for i in range(n - 1):
        faces.append([top + i, top + i + 1, top + n + i + 1, top + n + i])
        faces.append([i, n + i, n + i + 1, i + 1])
        faces.append([i, i + 1, top + i + 1, top + i])
        faces.append([n + i, top + n + i, top + n + i + 1, n + i + 1])
    faces.append([0, top, top + n, n])
    faces.append([n - 1, 2 * n - 1, top + 2 * n - 1, top + n - 1])
    return mesh_object(name, verts, faces, smooth=False, flat=True)


def disc(name, loc, radius, height, rng, verts=10, wobble=0.18, scale=(1, 1), flat=True, rot=0.0, notch=None):
    """贴地的扁圆斑（水洼、缺口睡莲叶）：支持 V 形缺口以表现睡莲轮廓。"""
    pts = []
    for i in range(verts):
        a = rot + 2 * math.pi * i / verts
        r = radius * (1 + wobble * (rng.random() * 2 - 1))
        if notch is not None and i == notch:
            r *= 0.32
        pts.append((loc[0] + math.cos(a) * r * scale[0], loc[1] + math.sin(a) * r * scale[1]))
    z0, z1 = loc[2] - height, loc[2]
    vs = [(x, y, z0) for x, y in pts] + [(x, y, z1) for x, y in pts]
    faces = [list(reversed(range(verts))), list(range(verts, 2 * verts))]
    for i in range(verts):
        j = (i + 1) % verts
        faces.append([i, j, verts + j, verts + i])
    return mesh_object(name, vs, faces, smooth=False, flat=flat)


def rotate_all(angle_deg, mirror_x=False):
    bpy.context.view_layer.update()
    m = Matrix.Rotation(math.radians(angle_deg), 4, "Z")
    if mirror_x:
        m = m @ Matrix.Scale(-1, 4, (1, 0, 0))
    for obj in bpy.data.objects:
        if obj.type == "MESH":
            obj.matrix_world = m @ obj.matrix_world
    if mirror_x:
        for obj in bpy.data.objects:
            if obj.type == "MESH":
                apply_transform(obj)
                bm = bmesh.new()
                bm.from_mesh(obj.data)
                bmesh.ops.reverse_faces(bm, faces=bm.faces)
                bm.to_mesh(obj.data)
                bm.free()


def apply_modifiers(obj):
    if not obj.modifiers:
        return
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    for mod in list(obj.modifiers):
        bpy.ops.object.modifier_apply(modifier=mod.name)


def apply_transform(obj):
    obj.data.transform(obj.matrix_world)
    obj.matrix_world = Matrix.Identity(4)


# ---------- 20 类 v2 精雕地形装饰 ----------

def build_rock(v):
    """障碍巨石 v2：平顶削面阶梯主岩 + 暗色肩岩 + 侧麓岩块 + 碎岩屑；偶数档嵌双紫晶，奇数档覆双层苔垫。"""
    rng = random.Random(701 + v * 16)
    faceted_rock("Stone_Big", (-0.05, -0.02, 0.145), 0.225, scale=(1.18, 0.98, 1.05), rng=rng, jitter=0.14, subdiv=1, flatten_top=True)
    faceted_rock("Shade_Shoulder", (0.14, 0.10, 0.065), 0.155, scale=(1.08, 1.02, 0.95), rng=rng, jitter=0.14, subdiv=1, flatten_top=True)
    faceted_rock("Stone_Foot", (0.09, -0.21, 0.022), 0.085, scale=(1.22, 0.95, 0.78), rng=rng, jitter=0.16, subdiv=1)
    faceted_rock("Shade_ChipA", (-0.23, 0.18, 0.015), 0.058, scale=(1.25, 0.92, 0.75), rng=rng, jitter=0.15, subdiv=1)
    faceted_rock("Shade_ChipB", (-0.18, -0.17, 0.012), 0.045, scale=(1.10, 1.15, 0.72), rng=rng, jitter=0.15, subdiv=1)
    if v % 2 == 0:
        crystal_rod("Crystal", (-0.09, 0.02, 0.26), 25, 14, 0.145, 0.044)
        crystal_rod("Crystal", (-0.01, -0.04, 0.27), -125, 22, 0.095, 0.032)
    else:
        faceted_rock("Moss_CapA", (-0.06, -0.02, 0.305), 0.125, scale=(1.18, 1.00, 0.34), rng=rng, jitter=0.08, subdiv=1, smooth=True)
        faceted_rock("Moss_CapB", (0.13, 0.09, 0.175), 0.080, scale=(1.12, 0.95, 0.32), rng=rng, jitter=0.08, subdiv=1, smooth=True)
    rotate_all(v * 60 + 15)


def build_ruins(v):
    """障碍遗迹 v2：阶梯石台与翘角碎砖 + 带凹肋的折断多立克石柱 + 倒伏沟纹柱鼓 + 苔藓与遗迹金碎片。"""
    rng = random.Random(1601 + v)
    box("Shade_Plinth", (0, 0, 0.032), (0.58, 0.58, 0.064), bevel=0.014)
    box("Stone_FlagA", (-0.14, 0.11, 0.072), (0.28, 0.28, 0.024), bevel=0.006)
    box("Stone_FlagB", (0.14, -0.14, 0.068), (0.24, 0.22, 0.020), rot=(0, 0, 0.08), bevel=0.005)
    box("Stone_Base", (-0.15, 0.12, 0.105), (0.22, 0.22, 0.046), bevel=0.010)
    h = 0.26 + 0.055 * (v & 1)
    fluted_cyl("Stone_Column", (-0.15, 0.12, 0.128 + h / 2), 0.086, 0.073, h, ribs=8)
    cone("Stone_Break", (-0.15, 0.12, 0.128 + h + 0.018), 0.082, 0.048, 0.044, rot=(0.38, 0.22, 0.3), verts=8, smooth=False)
    fluted_cyl("Stone_Drum", (0.13, -0.14, 0.128), 0.064, 0.055, 0.21, ribs=6, tilt=(0, math.pi / 2, -0.34))
    faceted_rock("Shade_RubbleA", (0.18, 0.18, 0.085), 0.058, scale=(1.2, 1.0, 0.72), rng=rng, subdiv=1)
    faceted_rock("Shade_RubbleB", (0.22, 0.05, 0.078), 0.040, scale=(1.2, 0.9, 0.70), rng=rng, subdiv=1)
    spike("Gold_Shard", (0.16, 0.01, 0.065), (0.28, -0.10, 1.0), 0.125, 0.032, verts=6)
    if v % 2 == 0:
        faceted_rock("Moss_IvyA", (-0.23, 0.02, 0.095), 0.072, scale=(1.15, 0.95, 0.42), rng=rng, smooth=True)
        faceted_rock("Moss_IvyB", (-0.08, 0.22, 0.092), 0.055, scale=(1.05, 1.0, 0.40), rng=rng, smooth=True)
    rotate_all(v * 90)


def build_pines(v):
    """障碍松树丛 v2：星形扇贝错落松针三层裙边 + 粗壮微张木干（对标 reference.png 右上角松林），带微风摆动权重。"""
    spots = {
        0: [((-0.155, -0.095), 1.14), ((0.175, 0.115), 0.88)],
        1: [((0.015, -0.015), 1.18), ((-0.210, 0.185), 0.74), ((0.210, -0.185), 0.80)],
        2: [((0.135, -0.110), 1.12), ((-0.175, 0.095), 0.96)],
    }[v % 3]
    for i, ((x, y), s) in enumerate(spots):
        cone("Wood_Trunk", (x, y, 0.07 * s), 0.048 * s, 0.028 * s, 0.14 * s, verts=6, smooth=False)
        slot = "Leaf" if (v + i) % 2 == 0 else "Moss"
        wind = (0.10, 0.70, 0.85)
        for tier in range(3):
            r_out = (0.168 - tier * 0.036) * s
            r_in = r_out * 0.74
            height = (0.215 - tier * 0.016) * s
            bottom = (0.115 + tier * 0.138) * s
            lobes = 7 if len(spots) >= 3 else 8
            scalloped_pine_tier(
                f"{slot}_Tier",
                (x, y, bottom),
                r_out,
                r_in,
                height,
                lobes=lobes,
                rot_z=tier * 0.42 + i * 0.9,
                droop=0.016 * s,
                wind=wind,
            )


def build_trees(v):
    """林地小树 v2（PLAYABLE）：粗根树干 + 双层错落膨松绘本卡通树冠（带微风权重），严格留在 r >= 0.36 外侧。"""
    rng = random.Random(801 + v * 8)
    for k in range(4):
        if k == v:
            continue
        s = 0.92 + 0.07 * rng.random()
        at = corner(k, 0.336)
        cone("Wood_Trunk", (at.x, at.y, 0.055), 0.032 * s, 0.018 * s, 0.11, verts=6, smooth=False)
        wind = (0.08, 0.25, 0.75)
        out = at.normalized()
        side = Vector((-out.y, out.x, 0.0))
        sphere("Leaf_Lower", (at.x, at.y, 0.142), 0.080 * s, scale=(1.04, 1.04, 0.84), seg=8, rings=5, wind=wind)
        sphere("Moss_Top", (at.x + out.x * 0.018, at.y + out.y * 0.018, 0.196), 0.054 * s, scale=(1.0, 1.0, 0.90), seg=8, rings=5, wind=wind)
        sphere("Leaf_Puff", (at.x + side.x * 0.026, at.y + side.y * 0.026, 0.168), 0.046 * s, scale=(1.0, 1.0, 0.92), seg=7, rings=4, wind=wind)


def build_desert(v):
    """荒漠点缀 v2（PLAYABLE）：八棱纹仙人掌（带弯臂与沙漠小花）+ 矮棱柱仙人掌 + 交叉兽骨 + 渐细弯曲沙丘纹（贴地）。"""
    rng = random.Random(901 + v * 16)
    for i in (-1, 1):
        pts, widths = [], []
        for k in range(6):
            t = -0.30 + k * 0.12
            wave = 0.020 * math.sin(k * 1.15 + v) + 0.010 * (rng.random() * 2 - 1)
            a = math.radians(-18)
            along, across = (math.cos(a), math.sin(a)), (-math.sin(a), math.cos(a))
            pts.append((along[0] * t + across[0] * (i * 0.11 + wave), along[1] * t + across[1] * (i * 0.11 + wave)))
            widths.append(0.014 + 0.016 * math.sin(math.pi * k / 5))
        ribbon("Shade_Ripple", pts, widths)
    c = Vector((0.34, 0.34, 0))
    fluted_cyl("Leaf_Cactus", (c.x, c.y, 0.082), 0.052, 0.041, 0.16, ribs=4)
    sphere("Leaf_CactusTop", (c.x, c.y, 0.162), 0.049, scale=(1, 1, 1.05), seg=8, rings=4)
    arm = -1 if v % 3 == 0 else 1
    t = Vector((1, -1, 0)).normalized() * arm
    elbow = c + t * 0.082
    rod("Leaf_ArmOut", tuple(c + t * 0.03 + Vector((0, 0, 0.084))), tuple(elbow + Vector((0, 0, 0.084))), 0.023, verts=6)
    cyl("Leaf_ArmUp", (elbow.x, elbow.y, 0.118), 0.023, 0.068, verts=6, caps=True)
    sphere("Leaf_ArmTop", (elbow.x, elbow.y, 0.152), 0.023, seg=6, rings=4)
    for p in range(4):
        pa = math.radians(p * 90 + 20)
        sphere("Bloom_Petal", (c.x + math.cos(pa) * 0.014, c.y + math.sin(pa) * 0.014, 0.214), 0.013, scale=(1.1, 1.1, 0.55), seg=5, rings=3)
    s = Vector((-0.34, -0.34, 0))
    fluted_cyl("Leaf_Small", (s.x, s.y, 0.045), 0.044, 0.035, 0.09, ribs=4)
    sphere("Leaf_SmallTop", (s.x, s.y, 0.090), 0.041, scale=(1, 1, 1.0), seg=8, rings=4)
    b = Vector((0.32, -0.32, 0))
    for (dx, dy), half in (((1, 1), 0.082), ((1, -0.45), 0.062)):
        d = Vector((dx, dy, 0)).normalized()
        p0 = b + d * half + Vector((0, 0, 0.016))
        p1 = b - d * half + Vector((0, 0, 0.016))
        rod("Bone_Shaft", tuple(p0), tuple(p1), 0.012, verts=6, caps=True)
        for p in (p0, p1):
            sphere("Bone_Knob", tuple(p), 0.019, seg=6, rings=3)
    rotate_all((v % 4) * 90, mirror_x=v >= 4)


def build_marsh(v):
    """沼泽点缀 v2（PLAYABLE）：多叶有机水洼 + 缺口睡莲叶 + 格角弧形芦苇叶（微风摇曳）+ 饱满香蒲穗。"""
    rng = random.Random(1001 + v * 16)
    sx = 1 if v % 2 == 0 else -1
    puddles = [((-0.10, -0.05), 0.195), ((0.16, 0.10), 0.125), ((-0.16, 0.15), 0.085)] if v % 3 == 0 else \
        [((0.08, -0.10), 0.170), ((-0.14, 0.08), 0.140), ((0.18, 0.18), 0.085)]
    for i, ((x, y), r) in enumerate(puddles):
        disc("Water_Puddle", (x * sx, y, 0.006), r * 0.92, 0.008, rng, verts=11, wobble=0.18, rot=v * 0.5 + i)
    (px, py), pr = puddles[0]
    pad_x, pad_y = px * sx + pr * 0.28, py - pr * 0.18
    disc("Leaf_Pad", (pad_x, pad_y, 0.007), 0.044, 0.002, rng, verts=10, wobble=0.05, notch=0)
    disc("Bloom_Lily", (pad_x + 0.006, pad_y + 0.004, 0.0072), 0.014, 0.002, rng, verts=6, wobble=0.12)
    for ci, (cx, cy) in enumerate(((0.335 * sx, 0.335), (-0.335 * sx, -0.335))):
        wind = (0.02, 0.21, 0.92)
        for k in range(4):
            a = math.radians(k * 90 + v * 17 + ci * 45)
            d = Vector((math.cos(a), math.sin(a), 0))
            base = (cx + d.x * 0.018, cy + d.y * 0.018, 0.0)
            height = 0.145 + 0.025 * ((k + v) % 3)
            curved_blade("Leaf_Reed", base, (d.x, d.y), height, 0.013, lean_out=0.036, curl_drop=0.010, twist=0.005, wind=wind)
        rod("Wood_Stalk", (cx, cy, 0.0), (cx + 0.008 * sx, cy + 0.006, 0.165), 0.006, verts=4, caps=True, wind=wind)
        sphere("Wood_Cattail", (cx + 0.008 * sx, cy + 0.006, 0.175), 0.019, scale=(1, 1, 1.95), seg=6, rings=4, wind=wind)


def build_crag(v):
    """岩台石面 v2（PLAYABLE）：错落削面石脊沿四边围合（取代方盒子）、自然分叉石隙（贴地）、格角碎石（r >= 0.365 且不出 ±0.450）。"""
    rng = random.Random(1101 + v * 16)
    half = 0.408
    sides = [((0, half), True), ((0, -half), True), ((-half, 0), False), ((half, 0), False)]
    for (cx, cy), along_x in sides:
        for seg in (-1, 0, 1):
            jitter = 0.015 * (rng.random() * 2 - 1)
            pos = seg * 0.235 + jitter
            px = cx + (pos if along_x else 0.0)
            py = cy + (0.0 if along_x else pos)
            if math.hypot(px, py) < 0.388:
                continue
            sx = 0.105 + 0.018 * rng.random()
            sy = 0.032 + 0.006 * rng.random()
            sz = 0.026 + 0.010 * rng.random()
            scale = (sx / 0.09, sy / 0.09, sz / 0.09) if along_x else (sy / 0.09, sx / 0.09, sz / 0.09)
            faceted_rock("Stone_Ledge", (px, py, 0.012), 0.082, scale=scale, rng=rng, jitter=0.10, subdiv=1, flatten_top=True)
    for k in range(4):
        at = corner(k, 0.382)
        faceted_rock("Stone_Corner", (at.x, at.y, 0.014), 0.055, scale=(1.08, 0.96, 0.56), rng=rng, jitter=0.10, subdiv=1, flatten_top=True)
    turn = math.radians((v * 41) % 90)
    cracks = [((-0.12, 0.08), 0.28, 25), ((0.02, 0.02), 0.20, -40), ((0.12, -0.12), 0.24, 70), ((-0.16, -0.16), 0.15, -10)]
    for (x, y), ln, ang in cracks[:len(cracks) - (v % 2)]:
        a = math.radians(ang) + turn
        d = Vector((math.cos(a), math.sin(a), 0))
        n = Vector((-d.y, d.x, 0))
        c = Vector((x, y, 0))
        bend = n * (0.024 * (rng.random() * 2 - 1))
        pts = [c - d * (ln / 2), c - d * (ln * 0.12) + bend, c + d * (ln * 0.18) - bend * 0.5, c + d * (ln / 2)]
        ribbon("Shade_Crack", [(p.x, p.y) for p in pts], [0.008, 0.024, 0.020, 0.007])
    sx = 1 if v % 2 == 0 else -1
    faceted_rock("Shade_Chip", (0.315 * sx, 0.315, 0.014), 0.042, scale=(1.15, 1.0, 0.65), rng=rng, subdiv=1)


def build_shallows(v):
    """浅滩 v2（PLAYABLE）：聚簇削面溪涧鹅卵石（保持在 r >= 0.385 外圈，不侵占格心）与渐细弧形水纹泡沫。"""
    rng = random.Random(1201 + v * 16)
    sx = 1 if v % 2 == 0 else -1
    for i in (-1, 1):
        cx, cy = 0.06 * i * sx, -0.14 * i
        start = math.radians(-20 * sx + i * 8 + 38 * (rng.random() * 2 - 1))
        pts = []
        for k in range(5):
            a = start + k * 0.30
            pts.append((cx + math.cos(a) * 0.17 - math.cos(start + 0.60) * 0.17, cy - (math.sin(a) * 0.08 - math.sin(start + 0.60) * 0.08)))
        ribbon("Bone_Ripple", pts, [0.006, 0.016, 0.020, 0.016, 0.006], z=0.003)
    for i in range(6 - (v % 2)):
        r = 0.023 + 0.007 * rng.random()
        a = math.radians(i * 60 + v * 17 + 18 * (rng.random() * 2 - 1))
        slot = "Moss" if i == 2 else "Stone"
        px, py = math.cos(a) * 0.402, math.sin(a) * 0.402
        faceted_rock(f"{slot}_Pebble", (px, py, r * 0.18), r, scale=(1.12, 0.94, 0.56), rng=rng, jitter=0.09, subdiv=1, rot=(0, 0, rng.random() * math.pi), smooth=True)
        if i % 2 == 0:
            a2 = a + 0.10
            faceted_rock("Shade_SubPebble", (math.cos(a2) * 0.398, math.sin(a2) * 0.398, r * 0.12), r * 0.58, scale=(1.1, 0.95, 0.52), rng=rng, jitter=0.08, subdiv=1, smooth=True)


def build_rock_slab(v):
    """岩石地砖平板岩片 v2（PLAYABLE）：双层平顶削面玄武岩片（格角 r >= 0.375）+ 分叉深色玄武岩裂纹（贴地）。"""
    rng = random.Random(1301 + v * 16)
    for k in range(4 - (v % 2)):
        cx, cy = CORNERS[(k + v) % 4]
        reach = 0.342 + 0.008 * (rng.random() * 2 - 1)
        px, py = cx * reach, cy * reach
        faceted_rock("Stone_Slab", (px, py, 0.010), 0.084, scale=(1.22, 0.96, 0.44), rng=rng, jitter=0.12, subdiv=1, flatten_top=True)
        faceted_rock("Stone_SlabCap", (px + cx * 0.018, py + cy * 0.018, 0.024), 0.056, scale=(1.12, 0.94, 0.36), rng=rng, jitter=0.10, subdiv=1, flatten_top=True)
    turn = math.radians((v * 37) % 90)
    cracks = [((-0.06, -0.04), 0.34, 20), ((0.08, 0.06), 0.24, -55), ((0.02, -0.14), 0.18, 80)]
    for (x, y), ln, ang in cracks[:len(cracks) - (v % 2)]:
        a = math.radians(ang) + turn
        d = Vector((math.cos(a), math.sin(a), 0))
        n = Vector((-d.y, d.x, 0))
        c = Vector((x, y, 0))
        bend = n * (0.022 * (rng.random() * 2 - 1))
        pts = [c - d * (ln / 2), c - d * (ln * 0.1) + bend, c + d * (ln * 0.2) - bend * 0.4, c + d * (ln / 2)]
        ribbon("Shade_Crack", [(p.x, p.y) for p in pts], [0.007, 0.022, 0.018, 0.006])
    sx = 1 if v % 2 == 0 else -1
    faceted_rock("Shade_Chip", (0.0, 0.398 * sx, 0.012), 0.032, scale=(1.25, 0.92, 0.65), rng=rng, subdiv=1)


def build_fence(along_x):
    """木栅栏 v2：3 根带金色柱冠的削角重柱 + 4 根削尖防卫木桩 + 2 道带倒角横梁（严格收在 |y| <= 0.024 边界内）。"""
    for x in (-0.40, 0.0, 0.40):
        box("Shade_Post", (x, 0, 0.125), (0.040, 0.040, 0.25), bevel=0.004)
        cone("Gold_Cap", (x, 0, 0.268), 0.022, 0.008, 0.036, verts=6, smooth=False)
    for x in (-0.26, -0.13, 0.13, 0.26):
        box("Wood_Stake", (x, 0, 0.110), (0.028, 0.024, 0.220), bevel=0.003)
        cone("Wood_Tip", (x, 0, 0.238), 0.016, 0.0, 0.036, verts=4, smooth=False)
    for z in (0.095, 0.195):
        box("Wood_Rail", (0, 0, z), (0.955, 0.026, 0.034), bevel=0.004)
    if not along_x:
        rotate_all(90)


def build_fence_x(_v):
    build_fence(True)


def build_fence_z(_v):
    build_fence(False)


def build_bridge(_v):
    """预置木桥 v2（PLAYABLE）：7 块微变化错缝木桥板（中心 z <= 0.005 留足脚底净空）、重木托梁、6 根护栏柱+黄铜顶帽、两段悬垂绳索。"""
    planks, seam = 7, 0.018
    w = (0.9 - (planks - 1) * seam) / planks
    for i in range(planks):
        y = -0.45 + w / 2 + i * (w + seam)
        len_x = 0.892 - 0.012 * (i % 2)
        box("Bloom_Plank", (0, y, -0.018), (len_x, w, 0.038))
    for x in (-0.28, 0.28):
        box("Shade_Stringer", (x, 0, -0.048), (0.078, 0.90, 0.024))
    side, pier, post = 0.415, 0.068, 0.042
    end = 0.45 - pier / 2 - 0.015
    tops = []
    for sx in (-side, side):
        for y, size, top, bottom in ((-end, pier, 0.112, -0.06), (end, pier, 0.112, -0.06), (0.0, post, 0.104, 0.0)):
            box("Wood_Post", (sx, y, (top + bottom) / 2), (size, size, top - bottom))
            tops.append((sx, y, top, size))
    for sx, y, top, size in tops:
        cone("Gold_Cap", (sx, y, top + 0.009), size * 0.52, size * 0.18, 0.018, verts=6, smooth=False)
    reach = end
    for sx in (-side, side):
        for z in (0.100, 0.056):
            for a, b in ((-reach, 0.0), (0.0, reach)):
                mid = (a + b) / 2
                rod("Bone_Rope", (sx, a, z), (sx, mid, z - 0.020), 0.0075, verts=4, caps=False)
                rod("Bone_Rope", (sx, mid, z - 0.020), (sx, b, z), 0.0075, verts=4, caps=False)


def build_grass(v):
    """草丛 v2（PLAYABLE）：格角内侧紧实苔藓基座 + 6 枚舒展弯垂草叶（微风权重），严格留在各档旧包围盒与 r >= 0.36 内。"""
    rng = random.Random(2101 + v * 11)
    c = corner(v, 0.354)
    wind = (0.01, 0.16, 1.0)
    sphere("Moss_Clump", (c.x, c.y, 0.016), 0.030, scale=(1.15, 1.15, 0.65), seg=6, rings=4)
    for i in range(6):
        a = 2 * math.pi * i / 6 + rng.random() * 0.45
        r = 0.0 if i == 0 else 0.012 + 0.016 * rng.random()
        base = c + Vector((math.cos(a) * r, math.sin(a) * r, -0.003))
        height = 0.105 + 0.045 * rng.random()
        # 朝格角外侧微倾，不侵占 r < 0.36
        out_dir = (c.normalized() * 0.65 + Vector((math.cos(a), math.sin(a), 0)) * 0.35).normalized()
        curved_blade(
            f"{'Leaf' if (i + v) % 2 == 0 else 'Moss'}_Blade",
            tuple(base),
            (out_dir.x, out_dir.y),
            height,
            0.014,
            lean_out=0.036,
            curl_drop=0.012,
            twist=0.004 * (1 if i % 2 == 0 else -1),
            wind=wind,
        )


def crystal_rod(slot, base, direction_deg, lean_deg, length, radius):
    d, l = math.radians(direction_deg), math.radians(lean_deg)
    u = Vector((math.sin(l) * math.cos(d), math.sin(l) * math.sin(d), math.cos(l)))
    body_end = Vector(base) + u * length * 0.72
    tip = Vector(base) + u * length
    rod(f"{slot}_Prism", base, tuple(body_end), radius, verts=6, smooth=False)
    bpy.ops.mesh.primitive_cone_add(vertices=6, radius1=radius, radius2=0, depth=length * 0.28,
                                    location=(body_end + tip) / 2, rotation=(0, math.acos(u.z), math.atan2(u.y, u.x)))
    finish(f"{slot}_Tip", smooth=False)


def build_crystal(v):
    """障碍晶簇 v2：削面岩石摇篮基座 + 粗大略倾六棱主晶 + 三根侧卫副晶 + 一枚浅色高频小晶 + 碎岩屑。"""
    rng = random.Random(2201 + v * 13)
    faceted_rock("Stone_Base", (0, 0, 0.036), 0.195, scale=(1.22, 1.05, 0.44), rng=rng, jitter=0.12, subdiv=1, flatten_top=True)
    faceted_rock("Shade_RockA", (0.20, 0.12, 0.022), 0.082, scale=(1.12, 1.0, 0.65), rng=rng, subdiv=1)
    faceted_rock("Shade_RockB", (-0.18, -0.16, 0.016), 0.062, scale=(1.2, 1.0, 0.60), rng=rng, subdiv=1)
    faceted_rock("Shade_RockC", (-0.16, 0.15, 0.014), 0.048, scale=(1.1, 1.1, 0.58), rng=rng, subdiv=1)
    crystal_rod("Crystal", (0.0, 0.0, 0.05), 38, 7, 0.46 + 0.03 * v, 0.072)
    for i in range(3):
        a = 120 * i + 45 * rng.random()
        r = 0.115 + 0.03 * rng.random()
        base = (math.cos(math.radians(a)) * r, math.sin(math.radians(a)) * r, 0.05)
        crystal_rod("Crystal", base, a, 18 + 10 * rng.random(), 0.22 + 0.08 * rng.random(), 0.042 + 0.01 * rng.random())
    g = 360 * rng.random()
    crystal_rod("Bloom", (math.cos(math.radians(g)) * 0.07, math.sin(math.radians(g)) * 0.07, 0.06), g, 22, 0.20, 0.031)
    rotate_all(v * 120 + 25)


def build_brazier(v):
    """障碍火盆 v2：倒角八角石座 + 凹槽石柱 + 外张八角石盆与金沿环 + 余烬丘 + 黄焰内芯 + 弧卷跃动火舌（微风抖动）。"""
    rng = random.Random(2301 + v * 7)
    box("Shade_Base", (0, 0, 0.026), (0.31, 0.31, 0.052), bevel=0.010)
    fluted_cyl("Stone_Pillar", (0, 0, 0.160), 0.105, 0.078, 0.220, ribs=4)
    cone("Stone_Bowl", (0, 0, 0.325), 0.092, 0.192, 0.110, verts=8, smooth=False)
    bpy.ops.mesh.primitive_torus_add(major_radius=0.188, minor_radius=0.021, major_segments=12, minor_segments=4, location=(0, 0, 0.380))
    finish("Gold_Rim", smooth=False)
    sphere("Bloom_Ember", (0, 0, 0.376), 0.158, scale=(1, 1, 0.32), seg=8, rings=4)
    wind = (0.38, 0.59, 0.55)
    sphere("Glow_Core", (0, 0, 0.432), 0.086, seg=8, rings=4, wind=wind)
    cone("Flame_Tip", (0, 0, 0.512), 0.078, 0.0, 0.165, verts=6, smooth=True, wind=wind)
    for i in range(3):
        a = math.radians(120 * i + 40 * v + 24 * rng.random())
        p = (math.cos(a) * 0.088, math.sin(a) * 0.088, 0.395)
        curved_blade("Flame_Lick", p, (math.cos(a), math.sin(a)), 0.135 + 0.025 * rng.random(), 0.044, lean_out=0.042, curl_drop=0.008, twist=0.018, wind=wind)
    faceted_rock("Shade_Rubble", (0.19, -0.15, 0.018), 0.042, scale=(1.2, 1.0, 0.68), rng=rng, subdiv=1)
    rotate_all(v * 45)


def build_arch(v):
    """障碍石拱门 v2：双阶梯柱础 + 倒角石柱与柱冠 + 分块楔形拱石拱券 + 凸出金色拱心石 + 青苔与坍落碎石。"""
    rng = random.Random(2401 + v * 5)
    for x in (-0.27, 0.27):
        box("Shade_Foot", (x, 0, 0.028), (0.20, 0.20, 0.056), bevel=0.010)
        box("Stone_Pillar", (x, 0, 0.258), (0.138, 0.138, 0.404), bevel=0.010)
        box("Stone_Capital", (x, 0, 0.482), (0.188, 0.188, 0.050), bevel=0.010)
    # 7 块独立楔形拱石组合成半椭圆拱圈（中块留给金色拱心石）
    n, base, depth = 7, 0.505, 0.132
    for i in range(n):
        if i == 3:
            continue
        t0 = math.pi * (i + 0.06) / n
        t1 = math.pi * (i + 0.94) / n
        ri_x, ri_z = 0.205, 0.095
        ro_x, ro_z = 0.342 - 0.004 * (i % 2), 0.175 - 0.004 * (i % 2)
        profile = [
            (ri_x * math.cos(t0), base + ri_z * math.sin(t0)),
            (ro_x * math.cos(t0), base + ro_z * math.sin(t0)),
            (ro_x * math.cos(t1), base + ro_z * math.sin(t1)),
            (ri_x * math.cos(t1), base + ri_z * math.sin(t1)),
        ]
        prism("Stone_Voussoir", profile, depth, (0, 0, 0))
    box("Gold_Keystone", (0, 0, 0.648), (0.096, 0.146, 0.096), bevel=0.010)
    faceted_rock("Moss_TuftA", (-0.29, 0.02, 0.520), 0.062, scale=(1.2, 1.1, 0.45), rng=rng, smooth=True)
    faceted_rock("Moss_TuftB", (0.26, -0.05, 0.068), 0.048, scale=(1.1, 1.0, 0.42), rng=rng, smooth=True)
    faceted_rock("Shade_Rubble", (0.12, -0.25, 0.028), 0.072, scale=(1.2, 1.0, 0.58), rng=rng, subdiv=1)
    rotate_all(v * 90)


def build_chest(v):
    """障碍宝箱 v2：微收腰橡木箱体 + 圆拱板条箱盖 + 双道金色铜箍/侧耳护角 + 浮雕大金锁 + 堆叠金币与碎石。"""
    rng = random.Random(2501 + v * 3)
    box("Wood_Body", (0, 0, 0.074), (0.296, 0.198, 0.148), bevel=0.010)
    semi = [(0.100 * math.cos(math.pi * i / 8), 0.074 * math.sin(math.pi * i / 8)) for i in range(9)]
    prism("Bloom_Lid", semi, 0.308, (0, 0, 0.148), rot=(0, 0, math.pi / 2))
    for x in (-0.092, 0.092):
        box("Gold_Band", (x, 0, 0.074), (0.032, 0.208, 0.152))
        band = [(0.105 * math.cos(math.pi * i / 8), 0.079 * math.sin(math.pi * i / 8)) for i in range(9)]
        prism("Gold_LidBand", band, 0.032, (x, 0, 0.148), rot=(0, 0, math.pi / 2))
    box("Gold_LockPlate", (0, -0.105, 0.142), (0.056, 0.020, 0.064), bevel=0.005)
    box("Shade_Keyhole", (0, -0.115, 0.136), (0.018, 0.008, 0.026))
    for i, (x, y, z) in enumerate(((0.198, -0.078, 0.006), (0.168, -0.148, 0.006), (0.222, -0.128, 0.012), (0.195, -0.115, 0.018))):
        cyl("Gold_Coin", (x, y, z), 0.027, 0.009, rot=(0.24 * (i >= 2), 0.12 * (i == 3), 0), verts=8, smooth=False)
    faceted_rock("Shade_RockA", (-0.20, 0.13, 0.015), 0.046, scale=(1.12, 1.0, 0.58), rng=rng, subdiv=1)
    faceted_rock("Shade_RockB", (-0.22, -0.10, 0.012), 0.036, scale=(1.2, 1.0, 0.58), rng=rng, subdiv=1)
    rotate_all(v * 90 + 18)


def build_pebble(v):
    """小石块 v2（PLAYABLE）：格角内侧 4 枚削面溪石堆叠（1 大浅石 + 2 暗碎石 + 1 苔石点缀），严格贴合各档包围盒。"""
    rng = random.Random(2601 + v * 7)
    c = old_center(f"pebble_{v}")
    specs = (
        ("Stone_Hero", 0.0, 0.0, 0.038, (1.15, 0.98, 0.60)),
        ("Shade_SubA", 0.030, 0.0, 0.025, (1.15, 1.0, 0.56)),
        ("Shade_SubB", -0.016, 0.026, 0.022, (1.05, 1.1, 0.55)),
        ("Moss_SubC", -0.016, -0.024, 0.019, (1.1, 0.95, 0.52)),
    )
    for slot_name, dx, dy, r, sc in specs:
        p = c + Vector((dx, dy, r * 0.24))
        faceted_rock(slot_name, tuple(p), r, scale=sc, rng=rng, jitter=0.10, subdiv=1, rot=(0, 0, rng.random() * math.pi), smooth=True)


def build_flower(v):
    """小花 v2（PLAYABLE）：微倾绿茎 + 底叶萼托 + 立体杯状五瓣小花 + 金蕊（微风轻晃），严格贴合各档包围盒。"""
    rng = random.Random(2701 + v * 5)
    c = old_center(f"flower_{v}")
    wind = (0.005, 0.052, 0.85)
    for i in range(3):
        a = 2 * math.pi * i / 3 + rng.random()
        d = 0.024 + 0.005 * rng.random()
        p = c + Vector((math.cos(a) * d, math.sin(a) * d, 0))
        height = 0.028 + 0.010 * rng.random()
        lean = Vector((math.cos(a) * 0.004, math.sin(a) * 0.004, height))
        rod("Leaf_Stem", tuple(p), tuple(p + lean), 0.0045, verts=4, caps=True, wind=wind)
        spike("Leaf_Calyx", tuple(p + Vector((0, 0, 0.002))), (math.cos(a) * 0.55, math.sin(a) * 0.55, 0.85), 0.016, 0.0055, verts=4, smooth=False, wind=wind)
        spin = rng.random() * math.pi
        for k in range(5):
            b = spin + 2 * math.pi * k / 5
            q = p + lean + Vector((math.cos(b) * 0.011, math.sin(b) * 0.011, 0.0))
            sphere("Bloom_Petal", tuple(q), 0.010, scale=(1.15, 1.15, 0.52), seg=5, rings=3, wind=wind)
        sphere("Gold_Heart", tuple(p + lean + Vector((0, 0, 0.003))), 0.0075, scale=(1, 1, 0.7), seg=5, rings=3, wind=wind)


def build_stele(v):
    """信物遗址石碑 v2（PLAYABLE）：阶梯石座（内角 z <= 0.045）+ 侧柱肋雕花碑身 + 镶嵌宝石；稀有档（1）配金色冠顶。"""
    at = Vector((-0.30, 0.30, 0))
    box("Shade_Base", (at.x, at.y, 0.018), (0.178, 0.128, 0.036), bevel=0.006)
    box("Stone_SubBase", (at.x, at.y, 0.040), (0.144, 0.088, 0.008))
    w, h, arch = 0.06, 0.210, 0.060
    prism("Stone_Tablet", arch_profile(w, h, arch, steps=8) if v == 0 else [(-w, 0.0), (w, 0.0), (w, h), (-w, h)], 0.058, (at.x, at.y, 0.045))
    for sx in (-1, 1):
        box("Shade_Pilaster", (at.x + sx * 0.050, at.y + 0.002, 0.145), (0.014, 0.056, 0.18))
    gem = "Gold_Gem" if v == 1 else "Crystal_Gem"
    sphere(gem, (at.x, at.y - 0.030, 0.195), 0.022, scale=(1, 0.45, 1.25), seg=6, rings=4)
    if v == 1:
        crown = [(-w, h), (w, h)]
        for i in range(1, 8):
            t = math.pi * i / 8
            crown.append((w * math.cos(t), h + (arch + 0.018) * math.sin(t)))
        prism("Gold_Crown", crown, 0.058, (at.x, at.y, 0.045))
        cone("Gold_Finial", (at.x, at.y, 0.045 + h + arch + 0.025), 0.018, 0.0, 0.030, verts=4, smooth=False)


def tapered_polygon(name, radii, z_top, z_bot, scale_bot=0.90, rot_z=0.0, twist_bot=0.0):
    """闭合不规则多棱台（顶 z_top、底 z_bot），法线朝外，用于浮石草冠与岩层。"""
    n = len(radii)
    verts = [(0.0, 0.0, z_top), (0.0, 0.0, z_bot)]
    for i, r in enumerate(radii):
        a = rot_z + 2 * math.pi * i / n
        verts.append((math.cos(a) * r, math.sin(a) * r, z_top))
    for i, r in enumerate(radii):
        a = rot_z + twist_bot + 2 * math.pi * i / n
        verts.append((math.cos(a) * r * scale_bot, math.sin(a) * r * scale_bot, z_bot))
    faces = []
    for i in range(n):
        j = (i + 1) % n
        t0, t1 = 2 + i, 2 + j
        b0, b1 = 2 + n + i, 2 + n + j
        faces.append([0, t0, t1])
        faces.append([1, b1, b0])
        faces.append([t0, b0, b1, t1])
    return mesh_object(name, verts, faces, smooth=False)


def build_islet(v):
    """岛外浮石 v2（shore-islets，3 档）：手绘九边草皮顶帽（顶齐 z=0）+ 暖土层 + 阶梯灰岩 + 偏置主副垂岩尖。"""
    rng = random.Random(1101 + v)
    r = 0.36 + 0.02 * v
    spike_depth = [0.52, 0.64, 0.40][v % 3]
    turf_radii = [r * (0.91 + 0.14 * rng.random()) for _ in range(9)]
    tapered_polygon("Moss_Turf", turf_radii, 0.0, -0.055, scale_bot=1.02, rot_z=rng.random() * 0.6)

    soil_radii = [r * (0.87 + 0.12 * rng.random()) for _ in range(8)]
    tapered_polygon("Wood_Soil", soil_radii, -0.048, -0.190, scale_bot=0.88, rot_z=0.18 + v * 0.25, twist_bot=0.06)

    rock_radii = [r * (0.75 + 0.12 * rng.random()) for _ in range(8)]
    tapered_polygon("Stone_Rock", rock_radii, -0.175, -0.410, scale_bot=0.66, rot_z=0.35 + v * 0.4, twist_bot=-0.08)

    main_top_r = r * 0.46
    tilt_x = (rng.random() - 0.5) * 0.12
    tilt_y = (rng.random() - 0.5) * 0.12
    cone("Shade_Spire", (tilt_x * 0.2, tilt_y * 0.2, -0.405 - spike_depth * 0.5), 0.0, main_top_r, spike_depth + 0.03,
         rot=(tilt_y, tilt_x, rng.random() * math.pi), verts=6, smooth=False)

    side_count = 1 + (v % 2)
    for s in range(side_count):
        ang = 1.1 + s * 2.5 + v * 0.7
        off = r * 0.34
        sub_h = spike_depth * (0.48 + 0.10 * s)
        cone("Shade_SubSpire", (math.cos(ang) * off, math.sin(ang) * off, -0.37 - sub_h * 0.5), 0.0, r * 0.20, sub_h,
             rot=(0.08 * math.sin(ang), -0.08 * math.cos(ang), ang), verts=5, smooth=False)


BUILDERS = {
    "rock": build_rock, "ruins": build_ruins, "pines": build_pines, "trees": build_trees, "desert": build_desert,
    "marsh": build_marsh, "crag": build_crag, "shallows": build_shallows, "fence_x": build_fence_x, "fence_z": build_fence_z,
    "bridge": build_bridge, "grass": build_grass, "crystal": build_crystal, "brazier": build_brazier, "arch": build_arch,
    "chest": build_chest, "pebble": build_pebble, "flower": build_flower, "stele": build_stele, "rock_slab": build_rock_slab,
    "islet": build_islet,
}


# ---------- 顶点 AO + 风重烘焙 / 平滑描边 / 核对与导出 ----------

def body_objects():
    return [o for o in bpy.data.objects if o.type == "MESH" and not o.name.startswith("Line_")]


def evaluated_world(obj, depsgraph):
    ev = obj.evaluated_get(depsgraph)
    mesh = ev.to_mesh()
    mesh.transform(obj.matrix_world)
    return ev, mesh


def wind_alpha(z, wind):
    if not wind:
        return 0.0
    z0, z1, strength = wind
    span = max(z1 - z0, 1e-4)
    t = max(0.0, min(1.0, (z - z0) / span))
    return max(0.0, min(1.0, (t ** 1.35) * strength))


def box_project_uvs(obj, scale=2.0):
    """按世界坐标比例与法线主轴投影硬边 Box UV，使像素贴图以均一像素密度覆盖所有侧面。"""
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
                u, v = wp.x * scale, wp.y * scale
            elif ax >= ay and ax >= az:
                u, v = wp.y * scale, wp.z * scale
            else:
                u, v = wp.x * scale, wp.z * scale
            loop[uv_layer].uv = (u, v)
    bm.to_mesh(mesh)
    bm.free()


def bake_vertex_ao_and_wind():
    """在导出前为全部本体零件写入平滑顶点色（RGB=接地/缝隙AO，A=微风摆动权重）。"""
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
        is_flat = bool(obj.get(FLAT))
        is_luminous = obj.name.startswith("Flame_") or obj.name.startswith("Glow_")
        wind = obj.get(WIND)

        while mesh.color_attributes:
            mesh.color_attributes.remove(mesh.color_attributes[0])
        attr = mesh.color_attributes.new(name="Color", type="BYTE_COLOR", domain="CORNER")
        mesh.color_attributes.active_color = attr

        vert_rgba = []
        for v in mesh.vertices:
            wp = mat @ v.co
            a = wind_alpha(wp.z, wind)
            if is_luminous:
                vert_rgba.append((1.0, 1.0, 1.0, a))
                continue
            wn = rot @ v.normal
            if wn.length > 1e-6:
                wn.normalize()
            if is_flat:
                ao = 0.96
            else:
                ground = 0.78 + 0.22 * min(1.0, max(0.0, wp.z) / 0.18)
                down = 1.0 - 0.18 * max(0.0, -wn.z)
                prox = 1.0
                if kd is not None:
                    _, _, dist = kd.find(wp)
                    if dist < 0.08:
                        prox = 0.80 + 0.20 * (dist / 0.08)
                ao = max(0.70, min(1.0, ground * down * prox))
            r = min(1.0, ao * 1.02)
            g = ao
            b = min(1.0, ao * 0.97 + 0.02 * (1.0 - ao))
            vert_rgba.append((r, g, b, a))

        for poly in mesh.polygons:
            for li in poly.loop_indices:
                vi = mesh.loops[li].vertex_index
                attr.data[li].color = vert_rgba[vi]


def build_outline(thickness):
    """描边外壳：本体零件（flat 薄片除外）按位置焊接平滑法线外推 thickness，并写入相同风重 Alpha。"""
    depsgraph = bpy.context.evaluated_depsgraph_get()
    verts, faces, vert_alpha = [], [], []
    for obj in body_objects():
        if obj.get(FLAT):
            continue
        wind = obj.get(WIND)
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
        for vert in bm.verts:
            key = (round(vert.co.x, 4), round(vert.co.y, 4), round(vert.co.z, 4))
            n = acc.get(key, vert.normal)
            n = n.normalized() if n.length > 1e-6 else vert.normal
            verts.append(tuple(vert.co + n * thickness))
            vert_alpha.append(wind_alpha(vert.co.z, wind))
        for f in bm.faces:
            faces.append([base + vert.index for vert in f.verts])
        bm.free()

    if not faces:
        return None
    mesh = bpy.data.meshes.new("Line_Hull")
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    attr = mesh.color_attributes.new(name="Color", type="BYTE_COLOR", domain="CORNER")
    mesh.color_attributes.active_color = attr
    for poly in mesh.polygons:
        for li in poly.loop_indices:
            vi = mesh.loops[li].vertex_index
            attr.data[li].color = (1.0, 1.0, 1.0, vert_alpha[vi])

    obj = bpy.data.objects.new("Line_Hull", mesh)
    bpy.context.collection.objects.link(obj)
    return obj


def inward_parts(objects):
    depsgraph = bpy.context.evaluated_depsgraph_get()
    bad = []
    for obj in objects:
        ev, mesh = evaluated_world(obj, depsgraph)
        if len(mesh.vertices):
            centroid = sum((vert.co for vert in mesh.vertices), Vector()) / len(mesh.vertices)
            score = sum(poly.area * poly.normal.dot(poly.center - centroid) for poly in mesh.polygons)
            if score <= 0:
                bad.append(obj.name)
        ev.to_mesh_clear()
    return bad


def measure(objects):
    depsgraph = bpy.context.evaluated_depsgraph_get()
    total = 0
    lo = [1e9, 1e9, 1e9]
    hi = [-1e9, -1e9, -1e9]
    center_top = -1e9
    for obj in objects:
        ev, mesh = evaluated_world(obj, depsgraph)
        mesh.calc_loop_triangles()
        total += len(mesh.loop_triangles)
        for vert in mesh.vertices:
            g = (vert.co.x, vert.co.z, -vert.co.y)
            for i in range(3):
                lo[i] = min(lo[i], g[i])
                hi[i] = max(hi[i], g[i])
            if math.hypot(vert.co.x, vert.co.y) < CENTER_CLEAR:
                center_top = max(center_top, vert.co.z)
        ev.to_mesh_clear()
    return total, lo, hi, center_top


def file_stem(kind, v):
    return kind if VARIANTS[kind] == 1 else f"{kind}_{v}"


def bounds_of(kind, v):
    return OLD_BOUNDS.get(file_stem(kind, v)) or OLD_BOUNDS[kind]


def check_variants():
    root = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "src", "godot", "scripts")
    with open(os.path.join(root, "LowPoly.cs"), encoding="utf-8") as f:
        consts = {m.group(1): int(m.group(2)) for m in re.finditer(r"public const int (\w+Variants) = (\d+);", f.read())}
    with open(os.path.join(root, "TerrainParts.cs"), encoding="utf-8") as f:
        source = f.read()
    found = {}
    for m in re.finditer(r'public static readonly Kind \w+ = new\("(\w+)",\s*(?:LowPoly\.(\w+)|(\d+))', source):
        found[m.group(1)] = consts.get(m.group(2)) if m.group(2) else int(m.group(3))
    problems = []
    for kind, n in VARIANTS.items():
        if found.get(kind) != n:
            problems.append(f"{kind}: 脚本 {n} 档，TerrainParts {found.get(kind)} 档")
    if problems:
        print("[chibi-terrain] 档数与 TerrainParts 不一致：" + "；".join(problems))
        sys.exit(1)


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    out_dir = os.path.abspath(argv[0] if argv else "src/godot/parts/terrain_chibi")
    only = set(argv[1:])
    unknown = only - VARIANTS.keys()
    if unknown:
        print(f"[chibi-terrain] 未知种类 {sorted(unknown)}，可选 {sorted(VARIANTS)}")
        sys.exit(1)
    check_variants()
    missing = [k for k in VARIANTS if k not in BUILDERS]
    if missing and not only:
        print(f"[chibi-terrain] 缺少建模函数：{missing}")
        sys.exit(1)
    os.makedirs(out_dir, exist_ok=True)
    failures = []
    rows = []
    for kind in VARIANTS:
        if only and kind not in only:
            continue
        for v in range(VARIANTS[kind]):
            clear()
            _names.clear()
            BUILDERS[kind](v)
            bpy.context.view_layer.update()
            for obj in body_objects():
                apply_modifiers(obj)
                apply_transform(obj)
                box_project_uvs(obj, scale=2.0)
            stem = file_stem(kind, v)
            bad = [o.name for o in bpy.data.objects if o.name.split("_", 1)[0] not in SLOTS]
            assert not bad, f"{stem}: 物体名缺少材质槽前缀 {bad}"
            bake_vertex_ao_and_wind()
            body_tris, lo, hi, center_top = measure(body_objects())
            hull = None
            hull_tris = 0
            slots = sorted({o.name.split("_", 1)[0] for o in body_objects()} | ({"Line"} if hull else set()))
            problems = []
            inward = inward_parts(body_objects())
            if inward:
                problems.append(f"法线朝内的零件 {inward}")
            if body_tris > MAX_BODY:
                problems.append(f"本体 {body_tris} > {MAX_BODY}")
            if hull_tris > body_tris:
                problems.append(f"描边 {hull_tris} > 本体 {body_tris}")
            if len(slots) > MAX_SLOTS:
                problems.append(f"材质槽 {len(slots)} > {MAX_SLOTS}")
            (blo, bhi) = bounds_of(kind, v)
            for i, axis in enumerate("xyz"):
                if lo[i] < blo[i] - BOUNDS_TOL or hi[i] > bhi[i] + BOUNDS_TOL:
                    problems.append(f"{axis} [{lo[i]:.3f}, {hi[i]:.3f}] 超出旧包围盒 [{blo[i]:.3f}, {bhi[i]:.3f}]")
            center_max = CENTER_MAX_Z_OF.get(kind, CENTER_MAX_Z)
            if kind in PLAYABLE and center_top > center_max:
                problems.append(f"格心半径 {CENTER_CLEAR} 内最高 {center_top:.3f} > {center_max}")
            if problems:
                failures.append(f"{stem}: {'；'.join(problems)}")
                print(f"[chibi-terrain] {stem}: 不导出——{'；'.join(problems)}")
                continue
            path = os.path.join(out_dir, f"{stem}.glb")
            bpy.ops.export_scene.gltf(
                filepath=path,
                export_format="GLB",
                export_apply=True,
                export_yup=True,
                export_materials="NONE",
                export_vertex_color="ACTIVE",
                export_active_vertex_color_when_no_material=True,
            )
            rows.append((stem, len(body_objects()), body_tris, hull_tris, len(slots), slots))
            print(f"[chibi-terrain] {stem}: {len(body_objects())} 个零件，本体 {body_tris} + 描边 {hull_tris} 三角形，"
                  f"材质槽 {len(slots)} 个 {slots}，包围盒 ({lo[0]:.3f},{lo[1]:.3f},{lo[2]:.3f})–({hi[0]:.3f},{hi[1]:.3f},{hi[2]:.3f})"
                  f"{f'，格心圈内最高 {center_top:.3f}' if kind in PLAYABLE else ''} → {path}")
    if failures:
        print("[chibi-terrain] 未通过：" + " | ".join(failures))
        sys.exit(1)
    print(f"[chibi-terrain] 导出 {len(rows)} 件，本体最多 {max(r[2] for r in rows)} 三角形，槽最多 {max(r[4] for r in rows)} 个")


try:
    main()
except SystemExit:
    raise
except Exception:
    import traceback
    traceback.print_exc()
    sys.exit(1)
