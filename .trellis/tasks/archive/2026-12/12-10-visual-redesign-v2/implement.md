# 全量模型与界面重设计（精致手绘卡通战棋风 v2）——实施总纲（Implement）

> 所属任务：`12-10-visual-redesign-v2`（父任务） · 状态：`completed`

---

## 一、阶段依赖图与执行顺序

```text
[Phase 1: 规划与概念图确认] (当前阶段)
        │
        ├──▶ C1: v2 棋子模型与卡通着色 (独立) ──┬──▶ C3: 地块崖壁水体与光照天空 (联调3D)
        ├──▶ C2: v2 地形装饰模型 (独立) ─────────┘
        │
        └──▶ C4: v2 UI 设计系统与规格测试 (独立) ──┬──▶ C5: v2 全游戏界面重构 (依赖 C4 + C1立绘)
                                                 │
        [集成复核 + OpenSpec 规格归档 + 全套实机截图] ◀┘
```

---

## 二、每子任务交付门控清单

| 子任务 | 构建与核心测试门控 | Godot 无头/自检门控 | 视觉验收截图（`art/visual-redesign-v2/`） |
|---|---|---|---|
| **C1 (`v2-pieces-models`)** | `blender` 10 颗零报错导出；`dotnet build siege.sln` & `Siege.Godot.csproj` 零警告；`dotnet test` 全绿 | `--auto-demo --pick-check` 退出 0 | `pieces-gallery.png`, `pieces-gallery-gray.png`, `pieces-gallery-factions.png`, `pieces-board-near.png`, `pieces-staged.png` |
| **C2 (`v2-terrain-props-models`)** | `blender` 71 档零报错导出；`dotnet build` 零警告；`dotnet test` 全绿 | `--auto-demo --pick-check` 退出 0；`[terrain-chibi]` 回退 0、未合批 0 | `terrain-gallery.png`, `terrain-gallery-variants.png`, `terrain-gallery-gray.png`, `terrain-board-near.png` |
| **C3 (`v2-world-terrain-lighting`)** | `新地表的灰度可辨Tests` / `占位轮廓灰度Tests` / `棋盘台面的可视表现Tests` / `禁手标记的远近可辨Tests` 全绿 | `--auto-demo --pick-check` 退出 0；大图 `build ≤ 2s`, `fps ≥ 30` | `surface-swatch-A.png`, `surface-swatch-A-gray.png`, `board-far.png`, `board-near.png`, `board-ownership.png`, `board-edge-sky.png` |
| **C4 (`v2-ui-design-system`)** | `openspec validate --specs --strict` 通过；`UI风格约束Tests` / `基础主题移植Tests` 更新并变异验证通过；`dotnet test` 全绿 | `--map-select --auto-demo` 退出 0 | `ui-gallery-v2.png` |
| **C5 (`v2-ui-screens-overhaul`)** | `信息面板分列Tests` / `手牌效果说明Tests` / `征募面板可收起Tests` / `首页布局Tests` / `按键一览Tests` 全绿；`dotnet test` 全绿 | `--auto-demo`、`--map-select --auto-demo`、`--simul-check` 全部退出 0 | `home-large.png`, `home-small.png`, `settings.png`, `supply.png`, `hud-classic.png`, `hud-simul.png`, `recruit-blindbox.png`, `relic-slots.png`, `settlement-show.png`, `endgame.png`, `match-menu.png` |

---

## 三、收尾与回滚策略

- 每个子任务均从各自独立分支/worktree 推进，通过所有门控并由负责人看图确认后合并主线。
- 保留 `parts/pieces/*.tscn`、`parts/terrain_full_art/*.tscn` 与 `LowPoly` 作为结构与测试对照基线；任何子任务若需回退，可直接通过对应 Git 提交与 `parts/pieces_chibi` / `parts/terrain_chibi` 资源快照回滚。
- 所有子任务验收完成后，更新 `2026-09-10-siege-core-gameplay-design-v1.md`（若涉及 §20 UI 描述）、`HANDOFF.md` 与 `.trellis/workspace/rubioc/journal-1.md`，再执行归档。
