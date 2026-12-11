"""Generate hard-edge HD-2D pixel art textures for the pixel-3D prototype.

Outputs crisp 16x16 terrain tile/side textures and 32x32 piece/prop textures to:
    src/godot/art/pixel3d_proto/

Run:
    python tools/pixel3d/generate_pixel_textures.py
"""
from __future__ import annotations

import hashlib
import os
import sys
from pathlib import Path
from PIL import Image


def clamp_rgb(r: int, g: int, b: int) -> tuple[int, int, int, int]:
    return (max(0, min(255, r)), max(0, min(255, g)), max(0, min(255, b)), 255)


def mix(c1: tuple[int, int, int], c2: tuple[int, int, int], t: float) -> tuple[int, int, int]:
    return (
        int(round(c1[0] + (c2[0] - c1[0]) * t)),
        int(round(c1[1] + (c2[1] - c1[1]) * t)),
        int(round(c1[2] + (c2[2] - c1[2]) * t)),
    )


def h2(seed: int, x: int, y: int) -> int:
    data = f"{seed}:{x}:{y}".encode("utf-8")
    return int.from_bytes(hashlib.blake2b(data, digest_size=4).digest(), "little")


def new_img(w: int, h: int, base: tuple[int, int, int]) -> Image.Image:
    return Image.new("RGBA", (w, h), (*base, 255))


def put(img: Image.Image, x: int, y: int, c: tuple[int, int, int]) -> None:
    if 0 <= x < img.width and 0 <= y < img.height:
        img.putpixel((x, y), (*c, 255))


def add_tile_bevel(img: Image.Image, hi: tuple[int, int, int], lo: tuple[int, int, int]) -> None:
    """Crisp 1px top/left highlight & bottom/right shadow border for readable grid tiles."""
    w, h = img.size
    px = img.load()
    for x in range(w):
        # top highlight (soft)
        r, g, b, _ = px[x, 0]
        px[x, 0] = clamp_rgb(int(r * 0.72 + hi[0] * 0.28), int(g * 0.72 + hi[1] * 0.28), int(b * 0.72 + hi[2] * 0.28))
        # bottom edge shadow
        r, g, b, _ = px[x, h - 1]
        px[x, h - 1] = clamp_rgb(int(r * 0.65 + lo[0] * 0.35), int(g * 0.65 + lo[1] * 0.35), int(b * 0.65 + lo[2] * 0.35))
    for y in range(1, h - 1):
        r, g, b, _ = px[0, y]
        px[0, y] = clamp_rgb(int(r * 0.80 + hi[0] * 0.20), int(g * 0.80 + hi[1] * 0.20), int(b * 0.80 + hi[2] * 0.20))
        r, g, b, _ = px[w - 1, y]
        px[w - 1, y] = clamp_rgb(int(r * 0.68 + lo[0] * 0.32), int(g * 0.68 + lo[1] * 0.32), int(b * 0.68 + lo[2] * 0.32))


def make_grass(seed: int, mid: tuple[int, int, int], hi: tuple[int, int, int], lo: tuple[int, int, int],
               accent: tuple[int, int, int]) -> Image.Image:
    img = new_img(16, 16, mid)
    for y in range(16):
        for x in range(16):
            v = h2(seed, x, y) % 100
            if v < 14:
                put(img, x, y, lo)
            elif v < 26:
                put(img, x, y, hi)
    # 2px grass tufts in crisp L shapes
    tufts = [(3, 4), (10, 3), (6, 10), (12, 11)]
    for tx, ty in tufts:
        put(img, tx, ty, lo)
        put(img, tx, ty - 1, hi)
        put(img, tx + 1, ty, hi)
    # tiny wildflower or bright tip
    if seed % 3 == 1:
        put(img, 11, 5, accent)
        put(img, 4, 12, accent)
    elif seed % 3 == 2:
        put(img, 5, 4, accent)
    add_tile_bevel(img, mix(hi, (255, 250, 228), 0.35), mix(lo, (32, 42, 30), 0.55))
    return img


def make_road() -> Image.Image:
    base = (182, 134, 96)
    hi = (212, 168, 124)
    lo = (138, 94, 66)
    edge = (118, 146, 82)
    img = new_img(16, 16, base)
    for y in range(16):
        for x in range(16):
            v = h2(101, x, y) % 100
            if v < 18:
                put(img, x, y, lo)
            elif v < 34:
                put(img, x, y, hi)
    # Stepping cobble / wheel track texture
    stones = [(3, 3, 2, 2), (8, 2, 3, 2), (5, 7, 3, 2), (10, 8, 2, 2), (3, 12, 3, 2), (9, 12, 3, 2)]
    for sx, sy, sw, sh in stones:
        for dy in range(sh):
            for dx in range(sw):
                put(img, sx + dx, sy + dy, hi if dy == 0 else mix(base, lo, 0.45))
        put(img, sx, sy + sh, lo)
    # slight grassy edge hints
    for y in (0, 15):
        for x in (0, 1, 14, 15):
            put(img, x, y, edge)
    add_tile_bevel(img, hi, lo)
    return img


def make_forest() -> Image.Image:
    base = (44, 114, 68)
    hi = (66, 142, 86)
    lo = (26, 76, 46)
    leaf = (126, 94, 58)
    img = new_img(16, 16, base)
    for y in range(16):
        for x in range(16):
            v = h2(202, x, y) % 100
            if v < 24:
                put(img, x, y, lo)
            elif v < 40:
                put(img, x, y, hi)
            elif v < 46:
                put(img, x, y, leaf)
    # mossy patch corners
    for cx, cy in [(2, 3), (12, 4), (4, 11), (11, 12)]:
        put(img, cx, cy, lo)
        put(img, cx + 1, cy, lo)
        put(img, cx, cy - 1, hi)
    add_tile_bevel(img, hi, (18, 52, 32))
    return img


def make_desert() -> Image.Image:
    base = (240, 204, 122)
    hi = (252, 226, 156)
    lo = (206, 164, 88)
    deep = (176, 134, 68)
    img = new_img(16, 16, base)
    # diagonal wind ripples
    for y in range(16):
        for x in range(16):
            diag = (x + y * 2) % 8
            if diag == 0:
                put(img, x, y, hi)
            elif diag == 3:
                put(img, x, y, lo)
            elif h2(303, x, y) % 23 == 0:
                put(img, x, y, deep)
    add_tile_bevel(img, (255, 240, 185), deep)
    return img


def make_marsh() -> Image.Image:
    base = (52, 84, 72)
    hi = (74, 112, 86)
    lo = (34, 56, 48)
    puddle = (46, 108, 122)
    puddle_hi = (88, 156, 166)
    img = new_img(16, 16, base)
    for y in range(16):
        for x in range(16):
            v = h2(404, x, y) % 100
            if v < 24:
                put(img, x, y, lo)
            elif v < 36:
                put(img, x, y, hi)
    # Crisp pixel puddle in lower-left/mid area
    puddle_pts = [
        (4, 9), (5, 9), (6, 9), (7, 9),
        (3, 10), (4, 10), (5, 10), (6, 10), (7, 10), (8, 10),
        (4, 11), (5, 11), (6, 11), (7, 11),
        (9, 4), (10, 4), (10, 5), (11, 5),
    ]
    for px_, py_ in puddle_pts:
        put(img, px_, py_, puddle)
    put(img, 4, 9, puddle_hi)
    put(img, 5, 9, puddle_hi)
    put(img, 9, 4, puddle_hi)
    add_tile_bevel(img, hi, lo)
    return img


def make_crag() -> Image.Image:
    base = (114, 120, 126)
    hi = (148, 154, 160)
    lo = (74, 78, 86)
    crack = (48, 52, 60)
    img = new_img(16, 16, base)
    # Stone flagstone slabs
    for y in range(16):
        for x in range(16):
            v = h2(505, x, y) % 100
            if v < 15:
                put(img, x, y, lo)
            elif v < 28:
                put(img, x, y, hi)
    # crisp cracks
    cracks = [(2, 4), (3, 5), (4, 5), (5, 6), (6, 6), (6, 7), (10, 3), (11, 4), (11, 5), (9, 11), (10, 12), (11, 12)]
    for cx, cy in cracks:
        put(img, cx, cy, crack)
        put(img, cx, cy - 1, hi)
    # heavy stone rim (bottom/right double border)
    for i in range(16):
        put(img, i, 0, hi)
        put(img, i, 1, hi)
        put(img, 0, i, hi)
        put(img, i, 14, lo)
        put(img, i, 15, crack)
        put(img, 14, i, lo)
        put(img, 15, i, crack)
    return img


def make_shallows() -> Image.Image:
    base = (108, 210, 214)
    hi = (164, 236, 236)
    lo = (74, 174, 186)
    pebble_hi = (224, 214, 198)
    pebble_lo = (168, 156, 142)
    img = new_img(16, 16, base)
    for y in range(16):
        for x in range(16):
            if (x + y * 3) % 7 == 0:
                put(img, x, y, hi)
            elif (x * 2 + y) % 9 == 0:
                put(img, x, y, lo)
    # submerged pebbles
    for px_, py_ in [(3, 4), (10, 3), (5, 11), (12, 10)]:
        put(img, px_, py_, pebble_hi)
        put(img, px_ + 1, py_, pebble_hi)
        put(img, px_, py_ + 1, pebble_lo)
        put(img, px_ + 1, py_ + 1, pebble_lo)
    # foam shimmer lines
    for fx, fy in [(7, 6), (8, 6), (9, 6), (2, 13), (3, 13)]:
        put(img, fx, fy, (236, 252, 252))
    add_tile_bevel(img, (196, 246, 246), lo)
    return img


def make_rock() -> Image.Image:
    # Darkest Rec.601 luma tier per spec (distinct from Marsh/Forest/Road)
    base = (52, 48, 52)
    hi = (78, 74, 80)
    lo = (32, 28, 32)
    seam = (22, 20, 24)
    img = new_img(16, 16, base)
    for y in range(16):
        for x in range(16):
            v = h2(606, x, y) % 100
            if v < 22:
                put(img, x, y, lo)
            elif v < 34:
                put(img, x, y, hi)
    # basalt fracture lines
    for fx, fy in [(3, 2), (4, 3), (5, 3), (6, 4), (11, 7), (10, 8), (10, 9), (4, 11), (5, 11), (6, 12)]:
        put(img, fx, fy, seam)
        put(img, fx, fy - 1, hi)
    add_tile_bevel(img, hi, seam)
    return img


def make_water() -> Image.Image:
    base = (36, 128, 194)
    hi = (78, 174, 224)
    foam = (212, 246, 252)
    lo = (22, 92, 152)
    img = new_img(16, 16, base)
    for y in range(16):
        for x in range(16):
            if ((x * 3 + y * 5) % 11) == 0:
                put(img, x, y, lo)
    # crisp horizontal pixel ripples
    for rx, ry in [(2, 3), (3, 3), (4, 3), (9, 7), (10, 7), (11, 7), (12, 7), (4, 12), (5, 12), (6, 12)]:
        put(img, rx, ry, hi)
    put(img, 10, 7, foam)
    put(img, 3, 3, foam)
    return img


def make_side_slope() -> Image.Image:
    earth = (162, 104, 62)
    earth_hi = (188, 132, 82)
    earth_lo = (122, 74, 44)
    grass_top = (104, 186, 74)
    grass_shadow = (68, 134, 52)
    img = new_img(16, 16, earth)
    for y in range(16):
        for x in range(16):
            v = h2(707, x, y) % 100
            if v < 20:
                put(img, x, y, earth_lo)
            elif v < 34:
                put(img, x, y, earth_hi)
    # Overhanging pixel grass lip at top
    for x in range(16):
        put(img, x, 0, grass_top)
        put(img, x, 1, grass_top if (x % 3 != 1) else grass_shadow)
        if x % 4 in (0, 2):
            put(img, x, 2, grass_shadow)
            put(img, x, 3, earth_lo)
    # bottom soil rim
    for x in range(16):
        put(img, x, 15, earth_lo)
    return img


def make_side_cliff() -> Image.Image:
    rock = (104, 114, 150)
    rock_hi = (138, 148, 184)
    rock_lo = (70, 78, 112)
    mortar = (52, 58, 86)
    img = new_img(16, 16, rock)
    # Stratified pixel brick courses
    for y in range(16):
        for x in range(16):
            row = y // 4
            offset = (row % 2) * 4
            if y % 4 == 0:
                put(img, x, y, mortar)
            elif (x + offset) % 8 == 0:
                put(img, x, y, mortar)
            elif y % 4 == 1:
                put(img, x, y, rock_hi if (h2(808, x, y) % 4 != 0) else rock)
            elif y % 4 == 3:
                put(img, x, y, rock_lo)
            elif h2(808, x, y) % 9 == 0:
                put(img, x, y, rock_lo)
    # top bright ledge
    for x in range(16):
        put(img, x, 0, (164, 174, 206))
        put(img, x, 1, rock_hi)
    return img


def make_bridge() -> Image.Image:
    wood = (196, 142, 86)
    wood_hi = (224, 174, 114)
    wood_lo = (146, 98, 56)
    gap = (88, 56, 34)
    nail = (74, 78, 88)
    img = new_img(16, 16, wood)
    for y in range(16):
        for x in range(16):
            if y % 4 == 0:
                put(img, x, y, gap)
            elif y % 4 == 1:
                put(img, x, y, wood_hi if h2(909, x, y) % 5 != 0 else wood)
            elif y % 4 == 3:
                put(img, x, y, wood_lo)
            elif h2(909, x, y) % 7 == 0:
                put(img, x, y, wood_lo)
    # nails
    for y in (2, 6, 10, 14):
        put(img, 2, y, nail)
        put(img, 13, y, nail)
    return img


def make_fence() -> Image.Image:
    wood = (132, 88, 58)
    hi = (166, 116, 78)
    lo = (88, 56, 36)
    img = new_img(16, 16, wood)
    for y in range(16):
        for x in range(16):
            if x % 4 == 0:
                put(img, x, y, lo)
            elif x % 4 == 1:
                put(img, x, y, hi)
            elif h2(1010, x, y) % 6 == 0:
                put(img, x, y, lo)
    return img


def make_pixel_material_32(seed: int, style: str) -> Image.Image:
    """Crisp 32x32 neutral/toned material textures for 3D hard-edge pieces & props."""
    img = new_img(32, 32, (210, 210, 210))
    if style == "armor":
        # Neutral steel/enamel weave ready for faction tinting (near-white midtone + dark seams)
        base = (232, 232, 236)
        hi = (252, 252, 255)
        lo = (182, 184, 194)
        seam = (134, 138, 150)
        img = new_img(32, 32, base)
        for y in range(32):
            for x in range(32):
                if y % 8 == 0:
                    put(img, x, y, seam)
                elif y % 8 == 1:
                    put(img, x, y, hi)
                elif y % 8 == 7:
                    put(img, x, y, lo)
                elif h2(seed, x, y) % 19 == 0:
                    put(img, x, y, lo)
        # pixel rivets along plates
        for y in (4, 12, 20, 28):
            for x in (4, 12, 20, 28):
                put(img, x, y, hi)
                put(img, x + 1, y + 1, seam)
    elif style == "stone":
        base = (212, 208, 204)
        hi = (238, 234, 228)
        lo = (172, 168, 166)
        mortar = (128, 124, 126)
        img = new_img(32, 32, base)
        for y in range(32):
            row = y // 8
            off = (row % 2) * 8
            for x in range(32):
                if y % 8 == 0 or (x + off) % 16 == 0:
                    put(img, x, y, mortar)
                elif y % 8 == 1 or (x + off) % 16 == 1:
                    put(img, x, y, hi)
                elif y % 8 == 7:
                    put(img, x, y, lo)
                elif h2(seed, x, y) % 11 == 0:
                    put(img, x, y, lo)
    elif style == "cloth":
        base = (234, 230, 224)
        hi = (254, 250, 244)
        lo = (184, 178, 172)
        img = new_img(32, 32, base)
        for y in range(32):
            for x in range(32):
                if (x + y) % 4 == 0:
                    put(img, x, y, hi)
                elif (x - y) % 6 == 0:
                    put(img, x, y, lo)
                if y in (2, 3, 28, 29):
                    put(img, x, y, hi if y in (2, 28) else lo)
    elif style == "metal":
        base = (196, 202, 214)
        hi = (242, 246, 254)
        lo = (132, 138, 152)
        img = new_img(32, 32, base)
        for y in range(32):
            for x in range(32):
                band = (x + y * 2) % 12
                if band in (0, 1):
                    put(img, x, y, hi)
                elif band in (6, 7):
                    put(img, x, y, lo)
                elif h2(seed, x, y) % 15 == 0:
                    put(img, x, y, lo)
    elif style == "gold":
        base = (236, 206, 128)
        hi = (255, 240, 176)
        lo = (184, 146, 72)
        img = new_img(32, 32, base)
        for y in range(32):
            for x in range(32):
                band = (x * 2 + y) % 10
                if band == 0:
                    put(img, x, y, hi)
                elif band in (5, 6):
                    put(img, x, y, lo)
    elif style == "wood":
        base = (168, 118, 76)
        hi = (198, 146, 98)
        lo = (122, 80, 48)
        img = new_img(32, 32, base)
        for y in range(32):
            for x in range(32):
                if x % 6 == 0:
                    put(img, x, y, lo)
                elif x % 6 == 1:
                    put(img, x, y, hi)
                elif h2(seed, x, y) % 9 == 0:
                    put(img, x, y, lo)
    elif style == "foliage":
        base = (72, 162, 98)
        hi = (118, 206, 124)
        lo = (42, 108, 66)
        deep = (28, 72, 46)
        img = new_img(32, 32, base)
        for y in range(32):
            for x in range(32):
                cx = (x % 8) - 4
                cy = (y % 8) - 4
                d = cx * cx + cy * cy
                if d <= 5:
                    put(img, x, y, hi if cy < 0 else base)
                elif d >= 14:
                    put(img, x, y, deep)
                elif h2(seed, x, y) % 5 == 0:
                    put(img, x, y, lo)
    elif style == "pine":
        base = (52, 132, 92)
        hi = (92, 176, 122)
        lo = (30, 86, 62)
        img = new_img(32, 32, base)
        for y in range(32):
            for x in range(32):
                if (x + y) % 4 == 0:
                    put(img, x, y, hi)
                elif (x * 2 + y) % 5 == 0:
                    put(img, x, y, lo)
    elif style == "basalt":
        base = (98, 96, 110)
        hi = (134, 132, 148)
        lo = (64, 62, 74)
        img = new_img(32, 32, base)
        for y in range(32):
            for x in range(32):
                v = h2(seed, x, y) % 100
                if v < 22:
                    put(img, x, y, lo)
                elif v < 36:
                    put(img, x, y, hi)
                if (x + y * 3) % 15 == 0:
                    put(img, x, y, (46, 44, 54))
    elif style == "cactus":
        base = (88, 164, 96)
        hi = (134, 208, 124)
        lo = (54, 114, 62)
        spine = (244, 236, 198)
        img = new_img(32, 32, base)
        for y in range(32):
            for x in range(32):
                if x % 4 == 0:
                    put(img, x, y, lo)
                elif x % 4 == 1:
                    put(img, x, y, hi)
                if x % 4 == 2 and y % 6 == 2:
                    put(img, x, y, spine)
    elif style == "reed":
        base = (176, 164, 98)
        hi = (212, 200, 128)
        lo = (126, 114, 64)
        img = new_img(32, 32, base)
        for y in range(32):
            for x in range(32):
                if x % 3 == 0:
                    put(img, x, y, lo)
                elif x % 3 == 1:
                    put(img, x, y, hi)
    elif style == "crystal":
        # Crisp bright crystal facet shimmer (neutral white/cyan tint ready for faction multiplication)
        base = (224, 236, 248)
        hi = (255, 255, 255)
        lo = (178, 198, 224)
        img = new_img(32, 32, base)
        for y in range(32):
            for x in range(32):
                band = (x + y * 3) % 10
                if band in (0, 1):
                    put(img, x, y, hi)
                elif band in (5, 6):
                    put(img, x, y, lo)
                elif (x * 3 + y * 5) % 17 == 0:
                    put(img, x, y, hi)
    return img


def main() -> int:
    root = Path(__file__).resolve().parents[2]
    out_dir = Path(sys.argv[1]) if len(sys.argv) > 1 else root / "src" / "godot" / "art" / "pixel3d"
    out_dir.mkdir(parents=True, exist_ok=True)

    textures: dict[str, Image.Image] = {
        # 16x16 terrain & facility textures
        "tile_grass_a.png": make_grass(11, (108, 190, 74), (138, 214, 94), (78, 148, 54), (246, 224, 108)),
        "tile_grass_b.png": make_grass(22, (88, 184, 98), (118, 210, 122), (62, 142, 74), (242, 168, 194)),
        "tile_grass_c.png": make_grass(33, (118, 188, 78), (148, 212, 102), (88, 146, 56), (250, 232, 142)),
        "tile_road.png": make_road(),
        "tile_forest.png": make_forest(),
        "tile_desert.png": make_desert(),
        "tile_marsh.png": make_marsh(),
        "tile_crag.png": make_crag(),
        "tile_shallows.png": make_shallows(),
        "tile_rock.png": make_rock(),
        "tile_water.png": make_water(),
        "side_slope.png": make_side_slope(),
        "side_cliff.png": make_side_cliff(),
        "bridge_deck.png": make_bridge(),
        "fence_wood.png": make_fence(),
        # 32x32 piece & prop textures
        "piece_armor.png": make_pixel_material_32(1, "armor"),
        "piece_stone.png": make_pixel_material_32(2, "stone"),
        "piece_cloth.png": make_pixel_material_32(3, "cloth"),
        "piece_metal.png": make_pixel_material_32(4, "metal"),
        "piece_gold.png": make_pixel_material_32(5, "gold"),
        "piece_wood.png": make_pixel_material_32(6, "wood"),
        "piece_crystal.png": make_pixel_material_32(12, "crystal"),
        "prop_foliage.png": make_pixel_material_32(7, "foliage"),
        "prop_pine.png": make_pixel_material_32(8, "pine"),
        "prop_rock.png": make_pixel_material_32(9, "basalt"),
        "prop_cactus.png": make_pixel_material_32(10, "cactus"),
        "prop_reed.png": make_pixel_material_32(11, "reed"),
    }

    for name, im in textures.items():
        im.save(out_dir / name)

    print(f"[pixel3d-textures] Generated {len(textures)} textures in {out_dir}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
