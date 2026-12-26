#!/usr/bin/env python3
"""Siege 15-Screen 2D Visual Regression Audit via `gemini-decision-2` (0 output tokens).

Audits all 15 non-headless UI acceptance screenshots under `art/visual-redesign-v2/screens/`:
1. Offline baseline check (`--offline-check`): verifies all 15 PNGs exist, parses PNG IHDR
   dimensions (e.g. 1600x900), computes SHA-256 hashes, and validates the Decision-2 rubric.
2. Live multimodal QA (default when `GEMINI_API_KEY` is set): runs `gemini-decision-2`
   (`v1beta`, `resolution="ultra_high"`, 0 output tokens) concurrently across all 15 screens
   to catch legacy dark-blue `StyleBoxFlat` leaks, missing textures/icons, text clipping or
   brass-lock overlaps, and v2 warm-wood/parchment theme regressions, then prints a ready-to-paste
   `RELEASES.md` acceptance summary.
"""

from __future__ import annotations

import argparse
import base64
from concurrent.futures import ThreadPoolExecutor, as_completed
import hashlib
import json
import os
from pathlib import Path
import struct
from typing import Any

PNG_SIGNATURE = b"\x89PNG\r\n\x1a\n"

# Exact 15 required 2D UI acceptance screens for Siege (v2 visual redesign baseline)
SIEGE_15_SCREENS: dict[str, str] = {
    "home-large.png": "新局面板（大图缺省）：右侧羊皮纸-海图缩略图显示，底部『插旗并开始』/状态文案完整无裁切。",
    "home-small.png": "新局面板（小图/快速局预设）：缩略图按规格隐藏，表单与难度/人数控件对齐无越界。",
    "settings.png": "设置界面：浅羊皮纸底配深色高对比文字清晰可读，滑块与开关无重叠。",
    "supply.png": "带入补给面板（ShowSupply）：1600x900 视口内滚动区域与新手保护/点数提示无溢出截断。",
    "hud-classic.png": "经典模式对局 HUD：深板岩木顶条、右上 RankPanel、羊皮纸势力卡、底部 128x132 手绘卡牌含 3D 烘焙立绘。",
    "hud-hand-info.png": "底部横向手牌选中抬升态与紧凑信息层条：立绘清晰，抬升卡牌不遮挡关键数值。",
    "hud-menu.png": "对局内菜单弹窗：暖棕木框弹窗居中，按钮文字居中无溢出。",
    "hud-result.png": "经典对局结果结算面板：名次与得分排版整齐，按钮完整可见。",
    "recruit-classic.png": "经典征召面板（展开态）：卡牌立绘、费用与按钮清晰无遮挡。",
    "recruit-classic-collapsed.png": "经典征召面板（折叠态）：折叠条紧凑不遮挡棋盘核心视野。",
    "hud-simul.png": "同步回合（simul）对局 HUD：左侧常驻 5 槽紧凑木框信物带（58x44）避开底部手牌区与信息层，批次预演自适应展开。",
    "recruit-blindbox.png": "盲盒翻牌界面（--simul-recruit）：暖棕暗幕 + 木雕蜡封卡背 + 羊皮纸品质边框，严禁残留旧版深蓝 StyleBoxFlat 色块。",
    "relic-slots.png": "信物槽弹窗：弹窗高度充足，底部『信物 [R]』主按钮完整显示，『安全槽 1/2』标题避开黄铜锁扣不重叠。",
    "simul-endgame.png": "同步回合终局清算面板：名次点、带出清算与守恒明细排版清晰无截断。",
    "settlement-show.png": "回合结算六阶段演出画面：浮标提示（callouts）与棋盘演出信息清晰可读无乱码。",
}


def build_questions() -> dict[str, dict[str, Any]]:
    return {
        "has_missing_asset_or_legacy_blue": {
            "type": "noul",
            "instructions": (
                "Does this game UI screenshot show any broken/missing texture placeholders "
                "(magenta/purple/checkerboard squares, missing icon blanks) OR unmigrated "
                "legacy flat dark-navy-blue StyleBoxFlat panels clashing with the warm wood & parchment UI?"
            ),
            "criteria": {
                "true_description": "Visible missing texture placeholder, blank broken icon box, or legacy flat dark-blue panel leak.",
                "false_description": "All icons, 3D board tiles, wood frames, and parchment panels render cleanly.",
            },
        },
        "has_text_clipping_or_overlap": {
            "type": "noul",
            "instructions": (
                "Is any Chinese/numeric UI text, button label, or card badge visibly clipped at panel edges, "
                "overlapping decorative hardware (such as brass locks), or unreadable due to low contrast on light parchment?"
            ),
            "criteria": {
                "true_description": "Text or primary button is cut off, colliding with icons/locks, or washed out/unreadable.",
                "false_description": "All visible text labels, numbers, and buttons are legible and properly padded.",
            },
        },
        "visual_polish": {
            "type": "score",
            "instructions": "Rate the visual completeness and layout cohesion of this Siege v2 2D screen.",
            "criteria": [
                "Fail: broken layout, severe element collision, missing textures, or truncated primary button.",
                "Warn: functional and readable, but minor tight padding or slight contrast weakness worth human check.",
                "Pass: clean v2 warm-wood & parchment aesthetic, crisp 3D-baked icons, balanced spacing, high text contrast.",
            ],
        },
    }


def read_png_metadata(path: Path) -> dict[str, Any]:
    raw = path.read_bytes()
    if len(raw) < 24 or raw[:8] != PNG_SIGNATURE:
        raise ValueError(f"{path} is not a valid PNG file")
    width, height = struct.unpack(">II", raw[16:24])
    sha256 = hashlib.sha256(raw).hexdigest().upper()
    return {
        "file": path.name,
        "width": width,
        "height": height,
        "size_bytes": len(raw),
        "sha256_prefix": sha256[:16],
    }


def evaluate_single_screen(
    client: Any,
    path: Path,
    screen_spec: str,
    questions: dict[str, dict[str, Any]],
) -> dict[str, Any]:
    meta = read_png_metadata(path)
    b64_data = base64.b64encode(path.read_bytes()).decode("ascii")

    resp = client.decisions.create(
        model="gemini-decision-2",
        input=[
            {
                "type": "text",
                "text": f"Screen: {path.name} ({meta['width']}x{meta['height']})\nAcceptance spec: {screen_spec}\n",
            },
            {
                "type": "image",
                "data": b64_data,
                "mime_type": "image/png",
                "resolution": "ultra_high",
            },
        ],
        questions=questions,
    )

    p_missing = float(resp.answers["has_missing_asset_or_legacy_blue"].noul)
    p_clipping = float(resp.answers["has_text_clipping_or_overlap"].noul)
    polish_ans = resp.answers["visual_polish"]
    raw_score = float(polish_ans.score)
    norm_score = raw_score / 2.0  # 3 levels: 0, 1, 2

    passed = (p_missing < 0.35) and (p_clipping < 0.35) and (raw_score >= 1.4)
    usage = getattr(resp, "usage", None)
    in_tokens = int(getattr(usage, "total_input_tokens", 0) or 0)
    out_tokens = int(getattr(usage, "total_output_tokens", 0) or 0)

    return {
        **meta,
        "passed": passed,
        "p_missing_or_legacy_blue": round(p_missing, 4),
        "p_text_clipping_or_overlap": round(p_clipping, 4),
        "polish_score_0_to_2": round(raw_score, 4),
        "polish_normalized": round(norm_score, 4),
        "polish_confidence": round(float(polish_ans.confidence), 4),
        "input_tokens": in_tokens,
        "output_tokens": out_tokens,
    }


def main() -> int:
    repo_root = Path(__file__).resolve().parents[2]
    parser = argparse.ArgumentParser(description="Audit Siege 15 2D UI screenshots with gemini-decision-2")
    parser.add_argument(
        "--screens-dir",
        type=Path,
        default=repo_root / "art" / "visual-redesign-v2" / "screens",
        help="Directory containing the 15 Siege UI acceptance PNGs",
    )
    parser.add_argument(
        "--out",
        type=Path,
        default=repo_root / "build" / "ui-visual-audit.json",
        help="Path to write JSON audit report",
    )
    parser.add_argument("--workers", type=int, default=5, help="Parallel requests to gemini-decision-2")
    parser.add_argument(
        "--offline-check",
        action="store_true",
        help="Verify all 15 PNG files, dimensions, hashes, and Decision-2 rubric offline without API calls",
    )
    args = parser.parse_args()

    missing_files = [name for name in SIEGE_15_SCREENS if not (args.screens_dir / name).is_file()]
    if missing_files:
        raise SystemExit(f"[FAIL] Missing {len(missing_files)}/15 required screenshots in {args.screens_dir}: {missing_files}")

    questions = build_questions()
    offline_records = [read_png_metadata(args.screens_dir / name) for name in SIEGE_15_SCREENS]

    if args.offline_check:
        resolutions = sorted({f"{r['width']}x{r['height']}" for r in offline_records})
        print(
            json.dumps(
                {
                    "status": "offline_baseline_ok",
                    "screens_verified": len(offline_records),
                    "resolutions": resolutions,
                    "model": "gemini-decision-2",
                    "api_version": "v1beta",
                    "image_resolution_tier": "ultra_high",
                    "questions_per_screen": list(questions.keys()),
                    "output_tokens_billed": 0,
                    "screens": offline_records,
                },
                indent=2,
                ensure_ascii=False,
            )
        )
        return 0

    if not os.environ.get("GEMINI_API_KEY"):
        raise SystemExit(
            "GEMINI_API_KEY is not set. Run with --offline-check to verify the 15 PNG files offline, "
            "or export GEMINI_API_KEY to run live gemini-decision-2 visual scoring."
        )

    from google import genai

    client = genai.Client(http_options={"api_version": "v1beta"})
    results: list[dict[str, Any]] = []
    with ThreadPoolExecutor(max_workers=max(1, args.workers)) as pool:
        futures = {
            pool.submit(evaluate_single_screen, client, args.screens_dir / name, spec, questions): name
            for name, spec in SIEGE_15_SCREENS.items()
        }
        for fut in as_completed(futures):
            results.append(fut.result())

    order = list(SIEGE_15_SCREENS.keys())
    results.sort(key=lambda r: order.index(r["file"]))
    passed_count = sum(1 for r in results if r["passed"])
    total_in = sum(r["input_tokens"] for r in results)
    total_out = sum(r["output_tokens"] for r in results)

    args.out.parent.mkdir(parents=True, exist_ok=True)
    report = {
        "model": "gemini-decision-2",
        "passed_screens": passed_count,
        "total_screens": len(results),
        "all_passed": passed_count == len(results),
        "total_input_tokens": total_in,
        "total_output_tokens": total_out,
        "results": results,
    }
    args.out.write_text(json.dumps(report, indent=2, ensure_ascii=False))

    failed = [r["file"] for r in results if not r["passed"]]
    ledger_note = (
        f"已完成全 {len(results)} 个 2D 界面非无头实机截图验收"
        f"（`gemini-decision-2` ultra_high {passed_count}/{len(results)} 通过，输出 Token {total_out}）"
    )
    print(f"[{'PASS' if not failed else 'WARN'}] {ledger_note}")
    if failed:
        print(f"需人工复核界面：{', '.join(failed)}")
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
