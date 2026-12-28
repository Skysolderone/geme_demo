---
name: siege-visual-qa
description: >-
  Use this skill before registering a Siege release in RELEASES.md or after
  modifying src/godot/scripts/Hud*.cs, Ui.cs, Minimap.cs, or MapThumbnail.cs to
  audit all 15 2D UI screenshots in art/visual-redesign-v2/screens/ with
  gemini-decision-2 (ultra_high resolution, 0 output tokens).
---

# Siege 15-Screen 2D Visual Regression QA (`gemini-decision-2`)

Automate the 15-screen 2D non-headless screenshot verification required by `RELEASES.md` (`art/visual-redesign-v2/screens/*.png`) with calibrated probabilities and **`0` output tokens**.

## Procedure
1. **Offline Completeness & Resolution Check (No API Key Needed)**:
   `python3 tools/ui/audit_screens_decision2.py --offline-check`
2. **Live Multimodal Decision-2 Audit (`ultra_high`, `v1beta`)**:
   Ensure `google-genai >= 3.8.0` and `GEMINI_API_KEY` are configured, then run:
   `python3 tools/ui/audit_screens_decision2.py --out build/ui-visual-audit.json`
3. **Inspect Flagged Screens & Update Ledger**:
   - Any screen with `p_missing_or_legacy_blue >= 0.35`, `p_text_clipping_or_overlap >= 0.35`, or `polish_score_0_to_2 < 1.4` exits non-zero for human inspection.
   - Paste the printed acceptance summary directly into the `RELEASES.md` verification column.
