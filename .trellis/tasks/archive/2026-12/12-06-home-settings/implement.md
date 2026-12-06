# 实施步骤（trellis-implement，分两期；worktree `E:\wws\geme_demo-home-settings`，分支 home-settings）

**通用约束**：
- 只在 worktree 里改；任务文件在主目录 `E:\wws\geme_demo\.trellis\tasks\12-06-home-settings\`，只读。
- 不 commit（主会话检查后提交）；不碰 `src/godot/parts/terrain_plateau_temp/`。
- 理解代码优先用 codegraph（索引是主目录的；新写的文件直接 Read）。不整篇读大文件，也不回传大文件或媒体内容。
- 用 `python`，不用 `python3`；只跑快测 `dotnet test --filter "Category!=Slow&Category!=Perf"`；不跑 200 局，不跑满终局。
- 测试与自检**绝不读写** `%APPDATA%\Siege\profile.json` 和真实的 `user://settings.cfg`（测试用临时目录）。
- 现有测试、基线、经典 / 新玩法对局行为零改动；新增文案不写"棋盘 / 棋子 / 大回合"。
- Godot：`D:\software\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe`，传给 Godot 的路径用 `C:/` 写法；中间产物、日志、对比截图放 C 盘 scratchpad；正式截图放 worktree 的 `art/home-settings/`。跑过 Godot 后把 worktree 里 `.import` 的换行还原（`git checkout -- '*.import'` 仅限 worktree）。截图逐字节对比时排除水面区域。

## 第一期（裁决 1–9、13）

1. 构建两个工程，跑一次快测，记下基线通过数。
2. Core：`RelicProfileStore.Peek` + 测试（临时目录：不存在 / 正常 / v1 / 损坏 / 更新版本，各断言**文件内容与目录列表不变**）。
3. Presentation：`GameSettings` + `SettingsText`（往返、容错、夹紧）、档案条投影、首页文案、`KeyHelp`（与 InputBindings 条数核对的测试放 Presentation 能覆盖的范围；Godot 侧另打自检行）+ 测试。
4. Godot 首页重排（`Hud.MapSelect` → 顶栏 / 滚动区 / 固定开始），档案条接线，`--carry-preview=home`。1600×900 下打印面板矩形，核对底边 ≤ 886。
5. Godot 设置页 + `SettingsStore` + 应用逻辑 + `--settings` 截图入口 + `SelfCheckMapSelect` 的设置步骤。
6. 带入面板「返回首页」。
7. 文案清理（裁决 13，仅首页、带入面板、设置页自己的文案）。
8. 规格 `openspec/specs/map-selection/spec.md` 增补（首页布局、档案条、设置入口、带入返回）。
9. 验证：两个构建零警告；快测全绿；`--map-select --auto-demo`、`--auto-demo` 自检通过；`--auto-demo` 对局内截图与改前逐字节相同（排除水面）；截图：首页大 / 小 / 新玩法、设置页、带入面板。
10. 回传：文件清单、偏离与理由、测试对应表、快测前后通过数、自检结论行、截图路径。

## 第二期（裁决 10–12，主会话检查第一期并提交后续派）

1. 记住上次新局选择（`GameSettings` 增字段、`MapSelectModel` 初值、`--difficulty` / `--map` 优先）+ 测试。
2. 对局内菜单（`Hud.Menu` / `GameRoot.Menu`），抽出 `ConfirmLeave`，经典与新玩法共用。
3. 回到首页 / 再来一局（`PendingHome` + 重载场景）；带入面板返回如第一期另写了回退，可改走此路径。
4. `--home-check` 自检；结果框按钮截图。
5. 规格同步（记住选择的"首次启动"措辞、回到首页）。
6. 验证同第一期；对局内截图因「菜单」按钮变化属预期，列出差异区域。
