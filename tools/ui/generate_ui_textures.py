"""Deterministic hand-drawn 9-slice UI texture generator for Siege v2.

Generates parchment, dark slate wood, wooden relic slots, tactile buttons,
sliders, progress bars, scrollbars, and ornate dividers into ``src/godot/art/ui``.
All assets are drawn at 2x supersampled resolution with a fixed RNG seed and
downsampled with Lanczos for crisp storybook outlines and clean 9-slice centers.
"""

from __future__ import annotations

import argparse
from pathlib import Path
from typing import Tuple

import numpy as np
from PIL import Image, ImageDraw

INK = (36, 26, 28, 255)
INK_SOFT = (36, 26, 28, 215)
WALNUT_HI = (158, 120, 74, 255)
WALNUT_MID = (124, 92, 54, 255)
WALNUT_LO = (86, 60, 34, 255)
BRASS_HI = (232, 200, 118, 255)
BRASS_MID = (196, 152, 74, 255)
BRASS_LO = (132, 98, 42, 255)
CREAM_PAPER = (242, 232, 208, 245)
CARD_PAPER = (248, 241, 222, 252)
SLATE_WOOD = (54, 48, 52, 240)
HINT_WOOD = (44, 38, 42, 236)


def _clamp_rgba(arr: np.ndarray) -> np.ndarray:
    return np.clip(np.rint(arr), 0, 255).astype(np.uint8)


def _ss_canvas(w: int, h: int, ss: int = 2) -> Image.Image:
    return Image.new("RGBA", (w * ss, h * ss), (0, 0, 0, 0))


def _finish(img: Image.Image, target_w: int, target_h: int) -> Image.Image:
    if img.size != (target_w, target_h):
        return img.resize((target_w, target_h), Image.Resampling.LANCZOS)
    return img


def _apply_paper_grain(
    img: Image.Image,
    rng: np.random.Generator,
    base_rgb: Tuple[int, int, int],
    base_alpha: int,
    margin_px: int,
    grain_amp: float = 4.5,
    vignette_dark: float = 12.0,
) -> Image.Image:
    """Fill inside mask with subtle warm parchment grain & gentle edge vignette."""
    arr = np.array(img, dtype=np.float32)
    h, w, _ = arr.shape
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)

    # Smooth separable noise so 9-slice center stretch produces no sharp seams
    coarse_h = max(4, h // 8)
    coarse_w = max(4, w // 8)
    coarse = rng.normal(0.0, 1.0, (coarse_h, coarse_w)).astype(np.float32)
    coarse_img = Image.fromarray(np.clip((coarse * 32.0 + 128.0), 0, 255).astype(np.uint8), mode="L")
    smooth = (np.array(coarse_img.resize((w, h), Image.Resampling.BICUBIC), dtype=np.float32) - 128.0) / 32.0
    fine = rng.normal(0.0, 0.35, (h, w)).astype(np.float32)
    # Dampen noise strongly in stretchable inner band so 9-slice scaling stays uniform
    cx_dist = np.minimum(xx, (w - 1) - xx)
    cy_dist = np.minimum(yy, (h - 1) - yy)
    edge_dist = np.minimum(cx_dist, cy_dist)
    center_damp = np.where(edge_dist > margin_px * 1.15, 0.35, 0.9)
    n = (smooth * 0.7 + fine) * grain_amp * center_damp

    # Soft inner vignette near frame boundary only
    t_edge = np.clip(1.0 - edge_dist / max(1.0, margin_px * 1.6), 0.0, 1.0)
    vig = (t_edge ** 1.7) * vignette_dark

    mask = arr[:, :, 3] > 0
    # Only replace pixels matching placeholder fill marker (pure green-alpha key or caller mask)
    return img


def _draw_parchment_panel(w: int, h: int, margin: int, rng: np.random.Generator, card: bool = False) -> Image.Image:
    ss = 2
    W, H = w * ss, h * ss
    M = margin * ss
    base_fill = CARD_PAPER if card else CREAM_PAPER
    frame_hi = (168, 130, 76, 255) if card else WALNUT_HI
    frame_mid = (138, 102, 58, 255) if card else WALNUT_MID
    frame_lo = (96, 68, 38, 255) if card else WALNUT_LO

    img = _ss_canvas(w, h, ss)
    d = ImageDraw.Draw(img)

    r_out = (8 if card else 7) * ss
    # Outer espresso ink contour
    d.rounded_rectangle([0, 0, W - 1, H - 1], radius=r_out, fill=INK)
    # Beveled walnut/bronze frame
    d.rounded_rectangle([2 * ss, 2 * ss, W - 1 - 2 * ss, H - 1 - 2 * ss], radius=max(2, r_out - 2 * ss), fill=frame_mid)
    # Top bevel highlight & bottom lip shadow inside frame band
    d.rounded_rectangle([2 * ss, 2 * ss, W - 1 - 2 * ss, H - 1 - 3 * ss], radius=max(2, r_out - 2 * ss), outline=frame_hi, width=ss)
    d.line([(5 * ss, H - 1 - 2 * ss), (W - 1 - 5 * ss, H - 1 - 2 * ss)], fill=frame_lo, width=ss)

    # Inner dark rule separating wood frame from parchment sheet
    inset = 5 * ss
    d.rounded_rectangle([inset, inset, W - 1 - inset, H - 1 - inset], radius=max(2, r_out - inset), fill=frame_lo)
    paper_in = 6 * ss
    d.rounded_rectangle([paper_in, paper_in, W - 1 - paper_in, H - 1 - paper_in], radius=max(2, r_out - paper_in), fill=base_fill)

    # Subtle paper fiber & edge vignette strictly inside paper region
    arr = np.array(img, dtype=np.float32)
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    is_paper = (xx >= paper_in) & (xx <= W - 1 - paper_in) & (yy >= paper_in) & (yy <= H - 1 - paper_in) & (arr[:, :, 3] > 200)
    # Identify paper pixels close to base_fill color
    dist_fill = np.abs(arr[:, :, 0] - base_fill[0]) + np.abs(arr[:, :, 1] - base_fill[1]) + np.abs(arr[:, :, 2] - base_fill[2])
    paper_mask = is_paper & (dist_fill < 6.0)

    coarse = rng.normal(0.0, 1.0, (max(4, H // 10), max(4, W // 10))).astype(np.float32)
    cimg = Image.fromarray(np.clip(coarse * 28.0 + 128.0, 0, 255).astype(np.uint8), mode="L")
    smooth = (np.array(cimg.resize((W, H), Image.Resampling.BICUBIC), dtype=np.float32) - 128.0) / 28.0
    dx = np.minimum(xx - paper_in, (W - 1 - paper_in) - xx)
    dy = np.minimum(yy - paper_in, (H - 1 - paper_in) - yy)
    de = np.minimum(dx, dy)
    vig = np.clip(1.0 - de / (10.0 * ss), 0.0, 1.0) ** 1.8
    tone = smooth * 2.2 - vig * 11.0
    arr[paper_mask, 0] += tone[paper_mask]
    arr[paper_mask, 1] += tone[paper_mask] * 0.92
    arr[paper_mask, 2] += tone[paper_mask] * 0.72
    img = Image.fromarray(_clamp_rgba(arr))
    d = ImageDraw.Draw(img)

    # Fine decorative inner hairline for card face
    if card:
        hl = 9 * ss
        d.rounded_rectangle([hl, hl, W - 1 - hl, H - 1 - hl], radius=3 * ss, outline=(182, 146, 92, 130), width=ss)

    # Corner brass studs strictly inside 9-slice corners (< M)
    stud_off = 3.5 * ss
    for sx, sy in [(stud_off, stud_off), (W - 1 - stud_off, stud_off), (stud_off, H - 1 - stud_off), (W - 1 - stud_off, H - 1 - stud_off)]:
        r = 1.7 * ss
        d.ellipse([sx - r, sy - r, sx + r, sy + r], fill=INK)
        r2 = 1.1 * ss
        d.ellipse([sx - r2, sy - r2, sx + r2, sy + r2], fill=BRASS_MID)
        d.point((int(sx - 0.3 * ss), int(sy - 0.3 * ss)), fill=BRASS_HI)

    return _finish(img, w, h)


def _draw_slate_wood_panel(w: int, h: int, margin: int, rng: np.random.Generator) -> Image.Image:
    ss = 2
    W, H = w * ss, h * ss
    img = _ss_canvas(w, h, ss)
    d = ImageDraw.Draw(img)
    r_out = 7 * ss

    d.rounded_rectangle([0, 0, W - 1, H - 1], radius=r_out, fill=INK)
    d.rounded_rectangle([2 * ss, 2 * ss, W - 1 - 2 * ss, H - 1 - 2 * ss], radius=r_out - 2 * ss, fill=BRASS_MID)
    d.rounded_rectangle([2 * ss, 2 * ss, W - 1 - 2 * ss, H - 1 - 3 * ss], radius=r_out - 2 * ss, outline=BRASS_HI, width=ss)
    d.rounded_rectangle([4 * ss, 4 * ss, W - 1 - 4 * ss, H - 1 - 4 * ss], radius=max(2, r_out - 4 * ss), fill=INK)
    d.rounded_rectangle([5 * ss, 5 * ss, W - 1 - 5 * ss, H - 1 - 5 * ss], radius=max(2, r_out - 5 * ss), fill=SLATE_WOOD)

    # Subtle horizontal wood grain streaks inside slate center
    arr = np.array(img, dtype=np.float32)
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    in_wood = (xx >= 6 * ss) & (xx <= W - 1 - 6 * ss) & (yy >= 6 * ss) & (yy <= H - 1 - 6 * ss)
    dist_fill = np.abs(arr[:, :, 0] - SLATE_WOOD[0]) + np.abs(arr[:, :, 1] - SLATE_WOOD[1]) + np.abs(arr[:, :, 2] - SLATE_WOOD[2])
    wood_mask = in_wood & (dist_fill < 4.0)

    row_grain = rng.normal(0.0, 1.0, (H, 1)).astype(np.float32)
    smooth_y = np.convolve(row_grain[:, 0], np.ones(5) / 5.0, mode="same")[:, None]
    dx = np.minimum(xx - 5 * ss, (W - 1 - 5 * ss) - xx)
    dy = np.minimum(yy - 5 * ss, (H - 1 - 5 * ss) - yy)
    top_hi = np.exp(-np.maximum(0.0, yy - 5 * ss) / (3.0 * ss)) * 6.0
    edge_sh = (np.clip(1.0 - np.minimum(dx, dy) / (8.0 * ss), 0.0, 1.0) ** 1.8) * 8.0
    tone = smooth_y * 2.5 + top_hi - edge_sh
    arr[wood_mask, 0] += tone[wood_mask]
    arr[wood_mask, 1] += tone[wood_mask] * 0.95
    arr[wood_mask, 2] += tone[wood_mask] * 0.9
    img = Image.fromarray(_clamp_rgba(arr))
    d = ImageDraw.Draw(img)

    # Diamond brass corner rivets
    off = 3.2 * ss
    for sx, sy in [(off, off), (W - 1 - off, off), (off, H - 1 - off), (W - 1 - off, H - 1 - off)]:
        r = 2.0 * ss
        d.polygon([(sx, sy - r), (sx + r, sy), (sx, sy + r), (sx - r, sy)], fill=INK)
        r2 = 1.3 * ss
        d.polygon([(sx, sy - r2), (sx + r2, sy), (sx, sy + r2), (sx - r2, sy)], fill=BRASS_HI)

    return _finish(img, w, h)


def _draw_hint_ribbon(w: int, h: int) -> Image.Image:
    ss = 2
    W, H = w * ss, h * ss
    img = _ss_canvas(w, h, ss)
    d = ImageDraw.Draw(img)
    r = 10 * ss
    d.rounded_rectangle([0, 0, W - 1, H - 1], radius=r, fill=INK_SOFT)
    d.rounded_rectangle([ss, ss, W - 1 - ss, H - 1 - ss], radius=max(2, r - ss), fill=HINT_WOOD)
    # Gold inner hairline along top & bottom
    d.rounded_rectangle([3 * ss, 3 * ss, W - 1 - 3 * ss, H - 1 - 3 * ss], radius=max(2, r - 3 * ss), outline=(196, 152, 74, 150), width=ss)
    return _finish(img, w, h)


def _draw_card_back(w: int, h: int) -> Image.Image:
    ss = 2
    W, H = w * ss, h * ss
    img = _draw_slate_wood_panel(w, h, 18, np.random.default_rng(108))
    img_ss = img.resize((W, H), Image.Resampling.BICUBIC)
    d = ImageDraw.Draw(img_ss)

    # Brass inner filigreed rectangle inside 9-slice margin corner-safe inset
    pad = 9 * ss
    d.rounded_rectangle([pad, pad, W - 1 - pad, H - 1 - pad], radius=3 * ss, outline=(196, 152, 74, 175), width=ss)
    return _finish(img_ss, w, h)


def _draw_wood_slot(w: int, h: int, variant: str) -> Image.Image:
    ss = 2
    W, H = w * ss, h * ss
    img = _ss_canvas(w, h, ss)
    d = ImageDraw.Draw(img)
    r = 7 * ss

    rim_hi = BRASS_HI if variant == "safe" else ((218, 158, 86, 255) if variant == "temp" else (164, 124, 74, 255))
    rim_mid = BRASS_MID if variant == "safe" else ((184, 122, 54, 255) if variant == "temp" else (126, 92, 54, 255))
    socket = (60, 48, 42, 244) if variant == "safe" else ((78, 60, 46, 242) if variant == "temp" else (72, 58, 48, 242))

    d.rounded_rectangle([0, 0, W - 1, H - 1], radius=r, fill=INK)
    d.rounded_rectangle([2 * ss, 2 * ss, W - 1 - 2 * ss, H - 1 - 2 * ss], radius=r - 2 * ss, fill=rim_mid)
    d.rounded_rectangle([2 * ss, 2 * ss, W - 1 - 2 * ss, H - 1 - 3 * ss], radius=r - 2 * ss, outline=rim_hi, width=ss)
    d.rounded_rectangle([4 * ss, 4 * ss, W - 1 - 4 * ss, H - 1 - 4 * ss], radius=max(2, r - 4 * ss), fill=INK)
    d.rounded_rectangle([5 * ss, 5 * ss, W - 1 - 5 * ss, H - 1 - 5 * ss], radius=max(2, r - 5 * ss), fill=socket)
    # Recessed top inner shadow
    d.line([(6 * ss, 5 * ss), (W - 1 - 6 * ss, 5 * ss)], fill=(38, 28, 24, 220), width=2 * ss)

    if variant == "safe":
        # Small top-center brass clasp badge (kept compact inside top margin <= 10px)
        cx = W // 2
        d.rounded_rectangle([cx - 6 * ss, 0, cx + 6 * ss, 7 * ss], radius=2 * ss, fill=INK)
        d.rounded_rectangle([cx - 5 * ss, ss, cx + 5 * ss, 6 * ss], radius=2 * ss, fill=BRASS_MID, outline=BRASS_HI, width=ss)
        d.ellipse([cx - 1.5 * ss, 2.5 * ss, cx + 1.5 * ss, 5.5 * ss], fill=INK)
    elif variant == "temp":
        # Four warm amber corner ticks inside rim
        for sx, sy in [(3 * ss, 3 * ss), (W - 1 - 3 * ss, 3 * ss), (3 * ss, H - 1 - 3 * ss), (W - 1 - 3 * ss, H - 1 - 3 * ss)]:
            d.ellipse([sx - ss, sy - ss, sx + ss, sy + ss], fill=(246, 198, 112, 255))

    return _finish(img, w, h)


def _draw_tooltip(w: int, h: int) -> Image.Image:
    ss = 2
    W, H = w * ss, h * ss
    img = _ss_canvas(w, h, ss)
    d = ImageDraw.Draw(img)
    r = 5 * ss
    d.rounded_rectangle([0, 0, W - 1, H - 1], radius=r, fill=INK)
    d.rounded_rectangle([ss, ss, W - 1 - ss, H - 1 - ss], radius=r - ss, fill=WALNUT_MID)
    d.rounded_rectangle([2 * ss, 2 * ss, W - 1 - 2 * ss, H - 1 - 2 * ss], radius=max(2, r - 2 * ss), fill=(250, 243, 224, 248))
    return _finish(img, w, h)


def _draw_input(w: int, h: int, readonly: bool) -> Image.Image:
    ss = 2
    W, H = w * ss, h * ss
    img = _ss_canvas(w, h, ss)
    d = ImageDraw.Draw(img)
    r = 5 * ss
    fill = (218, 210, 192, 228) if readonly else (250, 244, 230, 252)
    border = (146, 136, 120, 255) if readonly else WALNUT_MID
    d.rounded_rectangle([0, 0, W - 1, H - 1], radius=r, fill=INK)
    d.rounded_rectangle([ss, ss, W - 1 - ss, H - 1 - ss], radius=r - ss, fill=border)
    d.rounded_rectangle([2 * ss, 2 * ss, W - 1 - 2 * ss, H - 1 - 2 * ss], radius=max(2, r - 2 * ss), fill=fill)
    if not readonly:
        d.line([(3 * ss, 2 * ss), (W - 1 - 3 * ss, 2 * ss)], fill=(208, 194, 166, 220), width=ss)
    return _finish(img, w, h)


def _draw_button(
    w: int,
    h: int,
    fill: Tuple[int, int, int, int],
    hi: Tuple[int, int, int, int],
    lip: Tuple[int, int, int, int],
    border: Tuple[int, int, int, int],
    pressed: bool = False,
    selected: bool = False,
    disabled: bool = False,
) -> Image.Image:
    ss = 2
    W, H = w * ss, h * ss
    img = _ss_canvas(w, h, ss)
    d = ImageDraw.Draw(img)
    r = 6 * ss

    outline = (92, 84, 74, 220) if disabled else INK
    d.rounded_rectangle([0, 0, W - 1, H - 1], radius=r, fill=outline)
    d.rounded_rectangle([ss, ss, W - 1 - ss, H - 1 - ss], radius=max(2, r - ss), fill=border)
    d.rounded_rectangle([2 * ss, 2 * ss, W - 1 - 2 * ss, H - 1 - 2 * ss], radius=max(2, r - 2 * ss), fill=fill)

    if pressed:
        # Inner top shadow for depressed click feel
        d.line([(4 * ss, 2.5 * ss), (W - 1 - 4 * ss, 2.5 * ss)], fill=lip, width=2 * ss)
        d.line([(4 * ss, H - 1 - 2.5 * ss), (W - 1 - 4 * ss, H - 1 - 2.5 * ss)], fill=hi, width=ss)
    else:
        # Top warm bevel + bottom solid tactile lip
        d.line([(4 * ss, 2.5 * ss), (W - 1 - 4 * ss, 2.5 * ss)], fill=hi, width=2 * ss)
        d.line([(3 * ss, H - 1 - 2.5 * ss), (W - 1 - 3 * ss, H - 1 - 2.5 * ss)], fill=lip, width=3 * ss)

    if selected and not disabled:
        # Crisp walnut-brass bottom bar matching SelectedEdgeWidthPx
        d.rounded_rectangle([2 * ss, H - 1 - 4 * ss, W - 1 - 2 * ss, H - 1 - ss], radius=2 * ss, fill=WALNUT_MID)
        d.line([(4 * ss, H - 1 - 3 * ss), (W - 1 - 4 * ss, H - 1 - 3 * ss)], fill=BRASS_HI, width=ss)

    return _finish(img, w, h)


def _draw_focus(w: int, h: int) -> Image.Image:
    ss = 2
    W, H = w * ss, h * ss
    img = _ss_canvas(w, h, ss)
    d = ImageDraw.Draw(img)
    r = 6 * ss
    d.rounded_rectangle([0, 0, W - 1, H - 1], radius=r, outline=(52, 114, 136, 255), width=2 * ss)
    d.rounded_rectangle([2 * ss, 2 * ss, W - 1 - 2 * ss, H - 1 - 2 * ss], radius=max(2, r - 2 * ss), outline=(240, 212, 132, 235), width=ss)
    return _finish(img, w, h)


def _draw_slider_and_chrome(out_dir: Path) -> None:
    ss = 2
    # Slider track
    img = _ss_canvas(48, 12, ss)
    d = ImageDraw.Draw(img)
    W, H = img.size
    d.rounded_rectangle([0, 2 * ss, W - 1, H - 1 - 2 * ss], radius=4 * ss, fill=INK)
    d.rounded_rectangle([ss, 3 * ss, W - 1 - ss, H - 1 - 3 * ss], radius=3 * ss, fill=(84, 72, 62, 240))
    _finish(img, 48, 12).save(out_dir / "slider_track.png")

    # Slider fill (teal-brass)
    img = _ss_canvas(48, 12, ss)
    d = ImageDraw.Draw(img)
    d.rounded_rectangle([0, 2 * ss, W - 1, H - 1 - 2 * ss], radius=4 * ss, fill=INK)
    d.rounded_rectangle([ss, 3 * ss, W - 1 - ss, H - 1 - 3 * ss], radius=3 * ss, fill=(52, 114, 136, 255))
    d.line([(3 * ss, 4 * ss), (W - 1 - 3 * ss, 4 * ss)], fill=(116, 178, 198, 255), width=ss)
    _finish(img, 48, 12).save(out_dir / "slider_fill.png")

    # Slider grabber normal & highlight
    for name, core, rim in [
        ("slider_grabber.png", BRASS_MID, BRASS_HI),
        ("slider_grabber_hl.png", BRASS_HI, (255, 244, 200, 255)),
    ]:
        g = _ss_canvas(20, 20, ss)
        dg = ImageDraw.Draw(g)
        GW, GH = g.size
        dg.ellipse([ss, ss, GW - 1 - ss, GH - 1 - ss], fill=INK)
        dg.ellipse([3 * ss, 3 * ss, GW - 1 - 3 * ss, GH - 1 - 3 * ss], fill=core, outline=rim, width=ss)
        _finish(g, 20, 20).save(out_dir / name)

    # Progress background & fill
    pb = _ss_canvas(64, 18, ss)
    dpb = ImageDraw.Draw(pb)
    PW, PH = pb.size
    dpb.rounded_rectangle([0, 0, PW - 1, PH - 1], radius=5 * ss, fill=INK)
    dpb.rounded_rectangle([ss, ss, PW - 1 - ss, PH - 1 - ss], radius=4 * ss, fill=WALNUT_LO)
    dpb.rounded_rectangle([2 * ss, 2 * ss, PW - 1 - 2 * ss, PH - 1 - 2 * ss], radius=3 * ss, fill=(64, 54, 48, 242))
    _finish(pb, 64, 18).save(out_dir / "progress_bg.png")

    pf = _ss_canvas(64, 18, ss)
    dpf = ImageDraw.Draw(pf)
    dpf.rounded_rectangle([2 * ss, 2 * ss, PW - 1 - 2 * ss, PH - 1 - 2 * ss], radius=3 * ss, fill=(52, 114, 136, 255))
    dpf.line([(4 * ss, 3.5 * ss), (PW - 1 - 4 * ss, 3.5 * ss)], fill=(124, 188, 208, 255), width=2 * ss)
    dpf.line([(4 * ss, PH - 1 - 3 * ss), (PW - 1 - 4 * ss, PH - 1 - 3 * ss)], fill=(34, 76, 94, 255), width=ss)
    _finish(pf, 64, 18).save(out_dir / "progress_fill.png")

    # Scroll track & grabber
    img = _ss_canvas(12, 48, ss)
    # Use crisp rounded scroll grabber & subtle groove on track
    _finish(_ss_canvas(12, 48, ss), 12, 48)
    st = _ss_canvas(12, 48, ss)
    dst = ImageDraw.Draw(st)
    SW, SH = st.size
    dst.rounded_rectangle([1 * ss, 0, SW - 1 - 1 * ss, SH - 1], radius=4 * ss, fill=(182, 168, 140, 220))
    dst.rounded_rectangle([2 * ss, 1 * ss, SW - 1 - 2 * ss, SH - 1 - 1 * ss], radius=3 * ss, fill=(116, 98, 76, 190))
    _finish(st, 12, 48).save(out_dir / "scroll_track.png")

    for name, body, hi in [
        ("scroll_grabber.png", WALNUT_MID, WALNUT_HI),
        ("scroll_grabber_hl.png", BRASS_MID, BRASS_HI),
    ]:
        sg = _ss_canvas(12, 48, ss)
        dsg = ImageDraw.Draw(sg)
        dsg.rounded_rectangle([0, ss, SW - 1, SH - 1 - ss], radius=4 * ss, fill=INK)
        dsg.rounded_rectangle([ss, 2 * ss, SW - 1 - ss, SH - 1 - 2 * ss], radius=3 * ss, fill=body)
        dsg.line([(2.5 * ss, 4 * ss), (2.5 * ss, SH - 1 - 4 * ss)], fill=hi, width=ss)
        _finish(sg, 12, 48).save(out_dir / name)

    # Card-back wax-seal centerpiece texture (non-stretched icon)
    ws = _ss_canvas(40, 40, ss)
    dws = ImageDraw.Draw(ws)
    WW, WH = ws.size
    cx, cy = WW // 2, WH // 2
    for dy in (-12 * ss, 12 * ss):
        dws.polygon([(cx, cy + dy - 5 * ss), (cx + 5 * ss, cy + dy), (cx, cy + dy + 5 * ss), (cx - 5 * ss, cy + dy)],
                    outline=(196, 152, 74, 150), width=ss)
    r = 10 * ss
    dws.ellipse([cx - r, cy - r, cx + r, cy + r], fill=INK)
    r2 = 8 * ss
    dws.ellipse([cx - r2, cy - r2, cx + r2, cy + r2], fill=(154, 46, 38, 255), outline=BRASS_MID, width=ss)
    r3 = 4 * ss
    dws.polygon([(cx, cy - r3), (cx + r3, cy), (cx, cy + r3), (cx - r3, cy)], fill=BRASS_HI)
    _finish(ws, 40, 40).save(out_dir / "card_wax_seal.png")

    # Ornate divider
    dv = _ss_canvas(160, 12, ss)
    ddv = ImageDraw.Draw(dv)
    DW, DH = dv.size
    cy = DH // 2
    cx = DW // 2
    ddv.line([(4 * ss, cy), (cx - 10 * ss, cy)], fill=(124, 92, 54, 185), width=ss)
    ddv.line([(cx + 10 * ss, cy), (DW - 1 - 4 * ss, cy)], fill=(124, 92, 54, 185), width=ss)
    ddv.polygon([(cx, cy - 4 * ss), (cx + 6 * ss, cy), (cx, cy + 4 * ss), (cx - 6 * ss, cy)], fill=INK)
    ddv.polygon([(cx, cy - 2.6 * ss), (cx + 4.2 * ss, cy), (cx, cy + 2.6 * ss), (cx - 4.2 * ss, cy)], fill=BRASS_MID, outline=BRASS_HI, width=ss)
    for dx in (-12 * ss, 12 * ss):
        ddv.ellipse([cx + dx - 1.5 * ss, cy - 1.5 * ss, cx + dx + 1.5 * ss, cy + 1.5 * ss], fill=WALNUT_MID)
    _finish(dv, 160, 12).save(out_dir / "divider_ornate.png")


def generate_all(out_dir: Path) -> None:
    out_dir.mkdir(parents=True, exist_ok=True)
    rng = np.random.default_rng(42)

    _draw_parchment_panel(96, 96, 14, rng, card=False).save(out_dir / "panel_parchment.png")
    _draw_slate_wood_panel(96, 96, 14, rng).save(out_dir / "panel_slate_wood.png")
    _draw_hint_ribbon(96, 40).save(out_dir / "panel_hint_ribbon.png")
    _draw_parchment_panel(96, 128, 16, rng, card=True).save(out_dir / "card_parchment.png")
    _draw_card_back(96, 128).save(out_dir / "card_back_wood.png")
    _draw_wood_slot(64, 64, "normal").save(out_dir / "slot_wood_normal.png")
    _draw_wood_slot(64, 64, "safe").save(out_dir / "slot_wood_safe.png")
    _draw_wood_slot(64, 64, "temp").save(out_dir / "slot_wood_temp.png")
    _draw_tooltip(64, 48).save(out_dir / "tooltip_parchment.png")
    _draw_input(64, 36, readonly=False).save(out_dir / "input_parchment.png")
    _draw_input(64, 36, readonly=True).save(out_dir / "input_readonly.png")

    btn_palettes = {
        "default": {
            "normal": ((226, 212, 182, 248), (246, 236, 212, 255), (176, 152, 114, 255), (144, 114, 76, 255)),
            "hover": ((238, 226, 198, 252), (254, 246, 228, 255), (188, 166, 128, 255), (160, 128, 86, 255)),
            "pressed": ((198, 180, 146, 252), (218, 202, 170, 255), (148, 126, 92, 255), (124, 92, 54, 255)),
            "disabled": ((196, 188, 172, 210), (208, 200, 186, 210), (166, 158, 142, 210), (146, 136, 120, 220)),
        },
        "primary": {
            "normal": ((52, 114, 136, 250), (106, 174, 194, 255), (31, 74, 90, 255), (34, 74, 92, 255)),
            "hover": ((66, 134, 158, 252), (126, 196, 214, 255), (40, 92, 110, 255), (42, 94, 116, 255)),
            "pressed": ((38, 88, 108, 252), (76, 132, 152, 255), (24, 56, 70, 255), (28, 62, 78, 255)),
            "disabled": ((176, 174, 168, 210), (188, 186, 180, 210), (146, 144, 138, 210), (136, 130, 120, 220)),
        },
        "danger": {
            "normal": ((178, 56, 44, 250), (223, 115, 99, 255), (110, 31, 24, 255), (122, 34, 26, 255)),
            "hover": ((198, 72, 58, 252), (238, 132, 114, 255), (128, 38, 30, 255), (140, 42, 32, 255)),
            "pressed": ((144, 42, 34, 252), (178, 86, 74, 255), (90, 24, 18, 255), (102, 28, 22, 255)),
            "disabled": ((186, 172, 164, 210), (198, 184, 176, 210), (154, 142, 134, 210), (138, 128, 118, 220)),
        },
        "selected": {
            "normal": ((244, 224, 162, 252), (255, 242, 198, 255), (196, 156, 82, 255), (144, 108, 56, 255)),
            "hover": ((250, 236, 186, 252), (255, 248, 214, 255), (206, 166, 92, 255), (156, 118, 62, 255)),
            "pressed": ((223, 197, 122, 252), (238, 216, 154, 255), (168, 128, 62, 255), (124, 92, 54, 255)),
            "disabled": ((196, 188, 172, 210), (208, 200, 186, 210), (166, 158, 142, 210), (146, 136, 120, 220)),
        },
    }

    for kind, states in btn_palettes.items():
        for state, (fill, hi, lip, border) in states.items():
            img = _draw_button(
                64,
                40,
                fill,
                hi,
                lip,
                border,
                pressed=(state == "pressed"),
                selected=(kind == "selected"),
                disabled=(state == "disabled"),
            )
            img.save(out_dir / f"btn_{kind}_{state}.png")

    _draw_focus(64, 40).save(out_dir / "btn_focus.png")
    _draw_slider_and_chrome(out_dir)


def main() -> None:
    parser = argparse.ArgumentParser(description="Generate v2 9-slice UI textures.")
    parser.add_argument("--out", default="src/godot/art/ui", help="Output PNG directory")
    args = parser.parse_args()
    out_dir = Path(args.out)
    generate_all(out_dir)
    files = sorted(out_dir.glob("*.png"))
    print(f"[generate_ui_textures] generated {len(files)} textures in {out_dir}")


if __name__ == "__main__":
    main()
