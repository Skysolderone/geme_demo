# 新玩法战斗单位与建筑动画效果 —— 实施计划（implement.md）

> 任务目录：`12-17-simul-combat-anim` · 当前状态：`in_progress`（代码实现与全量验证已完成，待 Phase 3.4 提交确认）

---

## 一、有序实施清单（Phase 2 Execution Checklist）

### Step 1：Siege.Core 围杀施压者采样契约
- [x] 修改 [SimulTypes.cs](file:///e:/wws/geme_demo/src/Siege.Core/Simul/SimulTypes.cs)：新增 `SimulCaptureAssailant` 与 `SimulCaptureStep.Assailants`（默认值 `[]`）。
- [x] 修改 [SimulCaptureResolver.cs](file:///e:/wws/geme_demo/src/Siege.Core/Simul/SimulCaptureResolver.cs)：在 `ResolveDetailed` 移子前，经 `EffectiveLibertyNeighbors`、`board.LibertyNeighbors` 与 `field.Lines`（敌盾墙）采集围杀施压者（严禁调用 `Adjacency.Neighbors` 或 `board.Neighbors`）；孤立自绝步 `Assailants` 为空。
- [x] 新增 Core 单元测试验证：敌方围杀正确采集周边施压单位及盾墙锚点，孤立自绝步为空，且不触犯 `四邻接Tests`。

### Step 2：Siege.Presentation 纯整数动画态扩展（严格零浮点）
- [x] 修改 [SimulSettlementPlan.cs](file:///e:/wws/geme_demo/src/Siege.Presentation/Show/SimulSettlementPlan.cs)：
  - 抽取共用 `IsBuildingPiece(PieceType)`；
  - 将 `SimulCaptureStep.Assailants` 传入 `SimulCaptureGroupPlan.Assailants`；补充 `SimulConflictStepBeat.IsMultiplier`。
- [x] 修改 [SimulPresentationDirector.cs](file:///e:/wws/geme_demo/src/Siege.Presentation/Show/SimulPresentationDirector.cs)：
  - Phase 1：补充 `ContestedStandbys`（`RecoilPermille`）及 `SimulActiveWaveItem` 撞车进度；
  - Phase 2：补充 `SubStageProgressPermille`、`ActiveSupportPulses`、`IsBuilding`、`StepIsMultiplier`、`ActiveDieValue`、`IsDiceLeader`、`IsEliminatedBeforeDice`；
  - Phase 3：激活 `CaptureStaggerMs = 80`（总错开上限 `DurationMs / 3`），生成 `Victims`（含 `IsBuilding`、错开进度与整数推力方向）与 `Assailants`；`ShowMask.StillShown` 排除当前正在舞台演出的围杀格，同时保持 `BoardRestoredCaptures` 既有语义不变。
- [x] 新增 [SimulCombatAnimationTests.cs](file:///e:/wws/geme_demo/tests/Siege.Core.Tests/Simul/SimulCombatAnimationTests.cs) 覆盖 Phase 1 撞车驻留弹开、Phase 2 子阶段与支援脉冲、Phase 3 80ms 错开与推力方向、零浮点与水纹环隔离守门（M-CA1 红 2、M-CA2 红 1、M-CA3 红 1 均实测通过）。

### Step 3：Siege.Godot 材质透明/闪光修复与三阶段 3D 战斗动画
- [x] 修改 [Visuals.cs](file:///e:/wws/geme_demo/src/godot/scripts/Visuals.cs)：为 `PieceToonShader` / `PieceTranslucentShader` 增加 `u_flash`、`u_flash_mix`（`0` 时零变化），补全 `PieceTranslucentShader` 自发光参数。
- [x] 修改 [PieceModels.cs](file:///e:/wws/geme_demo/src/godot/scripts/PieceModels.cs)：实现 `ApplyVisualState(Node, float alpha, Color flashColor, float flashMix)`，跨界切换一次材质并在原地更新参数，跳过并保护 `"WaterRing"` 的静态共享 `WaterRingMaterial`。
- [x] 修改 [BoardView.cs](file:///e:/wws/geme_demo/src/godot/scripts/BoardView.cs)：`PosePiece(..., captured: true)` 改走 `PieceModels.ApplyVisualState`，完整保留水纹环三处源码扫描锚点。
- [x] 修改 [BoardView.SimulShow.cs](file:///e:/wws/geme_demo/src/godot/scripts/BoardView.SimulShow.cs)：
  - 保留 `_simulShowRoot` 为轻量 VFX 容器并新增池化 `_simulActorsRoot`，维护 `_posedBoardPieces` 并在每帧首与 `ClearSimulShow()` 还原；
  - 实现 Phase 1 落子分化与撞车对峙火花、Phase 2 全子阶段单位/建筑对决与爆点特效、Phase 3 施压脉冲与受害者错开倒下/坍塌碎裂。

### Step 4：全量构建、守门验证与 Godot 实机自检（顺序单跑）
```powershell
$env:DOTNET_CLI_UI_LANGUAGE = "en"
dotnet build siege.sln -c Release
dotnet test tests/Siege.Core.Tests/Siege.Core.Tests.csproj -c Release --filter "Category!=Slow&Category!=Perf"
dotnet build src/godot/Siege.Godot.csproj

$G = "D:/software/godot/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64_console.exe"
& $G --headless --path src/godot -- --simul-check --map=link:1:4 --no-carry
& $G --headless --path src/godot -- --simul --auto-demo --map=link:5:4 --rounds=6 --seed=1 --mute --no-carry
& $G --headless --path src/godot -- --auto-demo --rounds=4 --seed=5 --mute --no-carry
```
- 另运行冲突演出截图自检（`--simul --auto-demo --shot-show=conflict --screenshot=...`）核查动作与爆点渲染，确认无泄漏、无报错，再执行 Phase 3 收尾与规格回顾。

---

## 二、高风险点与回退锚点

| 风险点 | 守门机制 / 注意事项 |
|---|---|
| `Siege.Presentation` 引入隐式浮点 | `UI层不含规则计算Tests.内核与表现层不出现浮点` 会扫出一切 `float` / `double` / `ldc.r4`；`SimulPresentationDirector` 与 `SimulSettlementPlan` 内严禁任何浮点字面量或强转。 |
| `BoardView.cs` 水纹环文本扫描 | `方格边界与合法落点始终清晰Tests` 检查精确子串 `"cell.WaterRing);"`、`"piece.AddChild(WaterRingOf());"`、`"shown.WaterRing == waterRing"`，不得改动这三行写法。 |
| 共享 `WaterRingMaterial` 污染 | `ApplyVisualState` 必须显式按 `Name == "WaterRing"` 分流，只改 `GeometryInstance3D.Transparency`，严禁改 `WaterRingMaterial.AlbedoColor`。 |
| 跳过演出残留歪斜棋子 | `ClearSimulShow()` 与 `ApplySimulShow` 帧首必须复位 `_posedBoardPieces`，`--simul-check` 覆盖提前交互/跳帧路径。 |
| 并行构建冲突 | 按仓库约定，每次只顺序运行一条 `dotnet` / `Godot` 命令。 |
