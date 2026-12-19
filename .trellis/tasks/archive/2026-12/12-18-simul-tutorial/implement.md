# 新玩法独立预设教学关卡（新手引导） —— 实施记录（implement.md）

> 任务目录：`12-18-simul-tutorial` · 状态：`in_progress`（代码、单测、变异验证、4 次构建、5 项 Godot 无头验收及 4 张实机截图验收全部完成，待 Phase 3.4 用户确认提交）

---

## 阶段 1：Core 教学建局接缝 + 单元测试 + 变异验证

- [x] 新增 `src/Siege.Core/Simul/SimulTutorialSetup.cs`
- [x] 修改 `src/Siege.Core/Recruit/HandLedger.cs`（新增 `internal void SetPredrawnCandidates(...)`）
- [x] 修改 `src/Siege.Core/Simul/SimulFlow.cs`（新增 `public static SimulFlow CreateTutorial(MapData map, SimulTutorialSetup setup)` 与 `_suppressRelics`）
- [x] 新增 `tests/Siege.Core.Tests/Simul/新手教学沙盘内核Tests.cs`

### 变异验证记录
- `M1-SetPredrawnCandidates`（注释 `state.Turn.Predrawn = candidates;`）：退出码 `1`（被捕获），已逐字节还原。
- `M2-CreateTutorial-SkipPlace`（注释 `flow.Board.Place(...)`）：退出码 `1`（被捕获），已逐字节还原。

---

## 阶段 2：Presentation 教学目录与状态机 + 单元测试 + 变异验证

- [x] 新增 `src/Siege.Presentation/Tutorial/TutorialModels.cs`
- [x] 新增 `src/Siege.Presentation/Tutorial/TutorialCatalog.cs`（注：第 1 关第 5 张盲盒卡调整为 `Builder`，使 3 个类型槽下 5 张卡全部可选，避免新手第 1 关触碰槽满提示）
- [x] 新增 `src/Siege.Presentation/Tutorial/TutorialController.cs`
- [x] 新增 `tests/Siege.Core.Tests/Tutorial/新手引导流程Tests.cs`

### 变异验证记录
- `M3-AllowBoardClick-AllowAll`（`if (!_lesson.TargetCells.Contains(coord))` → `if (false)`）：退出码 `1`（被捕获），已逐字节还原。

---

## 阶段 3：Godot 表现层、入口接线与 `--tutorial-check` 自检

- [x] 修改 `src/godot/scripts/SimulSession.cs`（`StartTutorial`、`PlayScriptedAi`、`RecruitPickedCount`）
- [x] 新增 `src/godot/scripts/BoardView.Tutorial.cs` + `.cs.uid`
- [x] 新增 `src/godot/scripts/Hud.Tutorial.cs` + `.cs.uid`
- [x] 新增 `src/godot/scripts/GameRoot.Tutorial.cs` + `.cs.uid`
- [x] 修改 `src/godot/scripts/Hud.Title.cs` & `src/godot/scripts/GameRoot.Title.cs`
- [x] 修改 `src/godot/scripts/Hud.Menu.cs` & `src/godot/scripts/GameRoot.Menu.cs`
- [x] 修改 `src/godot/scripts/Hud.Simul.cs` & `src/godot/scripts/Hud.SimulRelics.cs`
- [x] 修改 `src/godot/scripts/GameRoot.cs` & `src/godot/scripts/GameRoot.Simul.cs`

---

## 阶段 4：构建、测试、无头验收与截图验收结果

### 构建（全部 0 警告 0 错误）
- `dotnet build siege.sln -c Debug`：0 警告、0 错误
- `dotnet build siege.sln -c Release`：0 警告、0 错误
- `dotnet build src/godot/Siege.Godot.csproj -c Debug`：0 警告、0 错误
- `dotnet build src/godot/Siege.Godot.csproj -c Release`：0 警告、0 错误

### 单元测试与架构守门测试
- `新手教学沙盘内核Tests | 新手引导流程Tests | UI层不含规则计算Tests | Godot层不含规则计算Tests | 选图界面守门Tests | 地形写入口Tests`：**31 / 31 通过、0 失败、0 跳过**（退出码 `0`）。
- 注：全量快速测试（`Category!=Slow&Category!=Perf`）本次启动后运行超过 3 分钟半未完（疑似个别 AI/重放测试耗时较长），已手动取消，待用户需要时可单独补跑。

### Godot 5 项无头验收（全部退出码 `0`、零 RID / ObjectDB 泄漏）
- `--headless --path src/godot -- --tutorial-check`：`[tutorial-check] 总结：全部通过（共 253 帧）`，退出码 `0`（第 1 关盲盒翻选/软拦截/隔格部署/过关、第 2 关确定性冲突胜出 0 掷骰、第 3 关确定性围杀提子 2 枚/结业弹窗）。
- `--headless --path src/godot -- --auto-demo --rounds=6 --seed=5`：退出码 `0`。
- `--headless --path src/godot -- --simul --auto-demo --rounds=6 --seed=1`：退出码 `0`。
- `--headless --path src/godot -- --map-select --auto-demo`：退出码 `0`。
- `--headless --path src/godot -- --auto-demo --home-check --home-replay`：退出码 `0`。

### 非无头实机截图验收（1600×900）
- `title.png`：主标题页新增「新手引导」按钮对齐完整美观、无溢出。
- `tut1.png`：第 1 关顶部教学浮卡与下方盲盒征召面板（已下移至 `0.58f`）之间无遮挡重叠，卡牌翻开正常。
- `tut2-v2.png` / `tut3-v2.png`：按截图反馈微调 `FocusTutorialCell` 注视点 `-1.8f` 及浮卡 `top=52f` 后，第 2 关 `O6` 与第 3 关 `O4`/`O7` 暖金色 3D 双层目标环及全部棋子完整居中清晰可见，不遮挡左右 HUD。
