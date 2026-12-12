# 新玩法棋子体系重设计与多子地图效果 —— 实施计划（implement.md）

> 任务目录：`12-12-simul-unit-redesign` · 对应 OpenSpec：`openspec/changes/simul-unit-redesign/`
> 注意：当前处于 `planning` 阶段，须等待负责人审阅 `prd.md` / `design.md` / `implement.md` 与 OpenSpec 草案并确认后，再执行 `task.py start` 启动阶段 1。

---

## 一、阶段拆分与独占边界

### 阶段 1：Core 内核与全量守门测试（Core Only）
**目标**：在 `Siege.Core` 完成 8 单位体系、4 类多子地图效果、9 步无环结算与 D4 计分，保持经典模式零变更。

- **新增文件（`src/Siege.Core/Simul/`）**：
  - `SimulUnitType.cs`（8 单位枚举、品质档位、类别、基础战力、基础军势、未校准权重表与开局手牌表）
  - `SimulUnitCodec.cs`（与 8 个复用视觉载体 `PieceType` 的双向校验编码器）
  - `SimulFieldMap.cs`（纯派生动态场域层：直线连线、星穹仪万能节点、6 组组合技、3 类光环、三角圣域纯整数叉积算法）
  - `SimulTerraformResolver.cs`（5 类永久改地检测、单次触发过滤、D5 构筑期范围校验、D3 唯一确定性优先级、顺位冲突裁决）
  - `SimulCaptureResolver.cs`（整合盾墙/双碑气脉/生机林域浅滩气的顺位围杀与重算链式崩解）
  - `SimulPowerCalculator.cs`（基于终算 `SimulFieldMap` 的新玩法覆盖、领地与 `BigInteger` 军势计算）
  - `SimulBlueprintPreview.cs`（暂放/悬停差异纯计算，供投影层输出蓝图预览）
- **修改文件**：
  - `src/Siege.Core/Board/TerrainWriter.cs` & `GameBoard.cs`（新增 `ApplySimulTerraforms` 新玩法写入口，经典 `Apply` 零改动）
  - `src/Siege.Core/Recruit/HandLedger.cs`（新增 `internal` 自定义权重与开局手牌构造重载）
  - `src/Siege.Core/Simul/SimulFlow.cs`、`SimulRules.cs`、`SimulTypes.cs`、`SimulProjection.cs`（接入 9 步无环流水线、8 单位征募池、场域叠加与投影载荷）
- **测试文件（`tests/Siege.Core.Tests/Simul/`，先红后绿）**：
  - `SimulUnitsAndPoolTests.cs`（8 单位权重、开局手牌、编解码强校验）
  - `SimulGeometricEffectsTests.cs`（盾墙断敌气、交叉火廊、石城防线免压制、双碑气脉跨地形、三碑三角圣域 `×1.5` 整数算例）
  - `SimulCombosAndAurasTests.cs`（6 组跨兵种组合技、星穹仪万能补位、生机林域、星穹领域多效果加成）
  - `SimulTerraformTests.cs`（5 类自动改地优先级、老单位不重复触发铁律、顺位冲突作废、第 1–3 回合 D5 范围拦截）
  - `SimulChainCaptureTests.cs`（双碑被提引发跨区连锁断气、生机林域节点被提后浅滩瞬间失气、冲突仅读 `S0Field`）
  - `SimulClassicIsolationTests.cs`（验证经典模式全部基线与测试无回归；配合已有 IL 地形写入口守门与四邻接守门）
- **阶段 1 变异验证要求**：
  - 对 `SimulFieldMap`（去掉星穹仪限制/去掉不叠乘/改用浮点叉积）、`SimulCaptureResolver`（去掉提子后立即重算场域）、`SimulTerraformResolver`（允许跨回合老单位重复触发或无视 D5 范围）做主动变异验证，确认对应守门测试全部变红后逐字节还原。

### 阶段 2：AI 适配与 Sim 跑局平衡观测
**目标**：让 `SimulGreedyAi` 理解 8 单位与多子效应，并通过 `Siege.Sim simul` 验证对局收敛性与玩法分布。

- **修改文件**：
  - `src/Siege.Core/Simul/SimulGreedyAi.cs`（适配 `SimulUnitType`；征召按品质/战力估值；选点前经 `SimulBlueprintPreview` 计算落子后的预期场域与改地势力增量，给予形成多子阵型/改地合适未校准引导权重）
  - `src/Siege.Sim/Simul/SimulCommand.cs` & `src/Siege.Sim/Play/BoardRenderer.cs`（日志与终端打印记录 8 单位名称、触发的多子场域/组合技名称、永久改地明细与链式崩解统计）
- **测试与冒烟**：
  - `tests/Siege.Core.Tests/Simul/SimulAiRedesignTests.cs`（AI 确定性、只读公开视图 + 私有句柄、主动凑双子几何或改地）
  - 跑局命令（每配置 `≤ 20` 局）：
    `dotnet run --project src/Siege.Sim -c Release -- simul --players 4 --map link:1:4 --seed 1 --rounds 0`（单局与 20 局批量检查无报错、无死循环，记录大回合分布、8 单位出场/改地/圣域/气脉触发次数）。

### 阶段 3：Presentation 与 Godot 3D 场域特效及蓝图交互
**目标**：把多子效果和悬停蓝图真正“画出来、演出来”，达到实机可玩验收标准。

- **修改文件**：
  - `src/Siege.Presentation/Recruit/CardQuality.cs` & `Text/Labels.cs` & `Text/CodexCatalog.cs`（8 单位名称/效果/图鉴/品质映射、Phase 2.5 演出节拍结构 `SimulSettlementPlan`）
  - `src/godot/scripts/`（`BoardView` 新增贴地光带/三角圣域多边形结界/生机林域与星穹领域地面光晕/悬停虚线蓝图节点层；`GameRoot.Simul.cs` 传入悬停格查询蓝图；`SimulPresentationDirector.cs` 播放 Phase 2.5 共鸣激活/崩解与改地粒子特效；`Hud.Simul*.cs` / `Hud.Codex.cs` 适配新单位名称与效果提示）
- **测试与自检**：
  - Presentation 单元测试（`CardQualityResolver` 经典不变量 + 新玩法 8 单位覆盖、蓝图与图鉴文案禁用词检查、`Godot层不含规则计算Tests` 守门更新并变异验证）。
  - Godot Headless 与截图验收（顺序单跑，见下方验证命令）。

### 阶段 4（后续独立任务 · 本次不实施）
- 待阶段 3 实机试玩手感和玩法定型后，单独开立项重做 `tools/blender/chibi_pieces.py` 8 枚全新 Q 版雕塑模型与 `--piece-portraits` 透明立绘。

---

## 二、全套验证命令（每阶段收口执行）

```powershell
# 1. OpenSpec 严格校验
openspec validate simul-unit-redesign --strict

# 2. 解决方案 Release 构建（0 警告）+ 快速测试（含经典全部守门）
$env:DOTNET_CLI_UI_LANGUAGE = "en"
dotnet build siege.sln -c Release
dotnet test tests/Siege.Core.Tests/Siege.Core.Tests.csproj -c Release --filter "Category!=Slow&Category!=Perf"

# 3. Godot 工程 Debug 构建（0 警告）
dotnet build src/godot/Siege.Godot.csproj

# 4. Godot Headless 自检（阶段 3 执行，顺序单跑）
$G = "D:/software/godot/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64_console.exe"
& $G --headless --path src/godot -- --simul-check --map=link:1:4 --no-carry
& $G --headless --path src/godot -- --simul --auto-demo --map=link:5:4 --rounds=6 --seed=1 --mute --no-carry
& $G --headless --path src/godot -- --auto-demo --rounds=4 --seed=5 --mute --no-carry
```

---

## 三、评审门控与回滚点

1. **规划门控（当前）**：负责人确认 `prd.md` / `design.md` / `implement.md` 与 `openspec/changes/simul-unit-redesign/` 后，方可运行 `task.py start`。
2. **阶段 1 门控**：Core 全量快测（含经典 2387 条测试不减少、不改基线）+ 变异验证全通过，提交阶段 1 节点 commit（回滚点 R1）。
3. **阶段 2 门控**：AI 确定性测试 + 20 局 `Sim` 冒烟数据报告经负责人确认合理后，提交阶段 2 节点 commit（回滚点 R2）。
4. **阶段 3 门控**：`Siege.Godot.csproj` 零警告 + `--simul-check` / `--simul --auto-demo` / 经典 `--auto-demo` 全部退出码 `0` + 实机截图验收通过后，合并并推进 OpenSpec 归档。

---

## 四、阶段 1 完成与实跑验收记录（回滚点 R1 待提交）

- **独立工作区**：`E:\wws\geme_demo-simul-unit-redesign`（分支 `feat/simul-unit-redesign`，基于提交 `6b01fced`），主目录 `E:\wws\geme_demo` 未受任何并发干扰或反向改动。
- **构建与规格验证**：
  - `dotnet build siege.sln -c Release`：**0 警告，0 错误**
  - `dotnet build src/godot/Siege.Godot.csproj`：**0 警告，0 错误**
  - `openspec validate simul-unit-redesign --strict`：**通过（`Change 'simul-unit-redesign' is valid`）**
- **测试套件实跑结果**：
  - 阶段一新增 6 组测试（`SimulUnitsAndPoolTests`、`SimulGeometricEffectsTests`、`SimulCombosAndAurasTests`、`SimulTerraformTests`、`SimulChainCaptureTests`、`SimulClassicIsolationTests`）：**25/25 全部通过**（147 ms）
  - 架构守门 + 对齐后的 Simul 测试（含 `总势力Tests`、`新地表判断唯一Tests`、`崖壁阈值唯一Tests`、`地形写入口Tests`、`四邻接Tests`、`UI层不含规则计算Tests`、`Godot层不含规则计算Tests`、`落下与地形改造Tests`）：**全部通过**
  - 全量快速测试 `dotnet test tests/Siege.Core.Tests/Siege.Core.Tests.csproj -c Release --no-build --filter "Category!=Slow&Category!=Perf"`：**Passed: 2412, Failed: 0, Skipped: 1（既有已知跳过项）, Total: 2413**
- **变异验证记录（M1–M4，均在 `E:\wws\geme_demo-simul-unit-redesign` 实跑后逐字节还原并刷新 mtime 复测全绿）**：
  - **M1（`SimulTerraformResolver.cs` 双筑工放开 `newlyLanded` 检查）**：`SimulTerraformTests` 转红（exit 1）→ 还原后 **6/6 通过**（49 ms）
  - **M2（`SimulPowerCalculator.cs` 重叠三角圣域倍率指数改为叠乘计数）**：`SimulGeometricEffectsTests` 转红（exit 1）→ 还原后 **5/5 通过**（70 ms）
  - **M3（`SimulCaptureResolver.cs` 顺位提子后跳过 `SimulFieldMap.Compute(board)` 重算）**：`SimulChainCaptureTests.织地师被提导致生机林域消散并引发同回合浅滩失气连锁自绝` 转红（exit 1）→ 还原后 **4/4 通过**（37 ms）
  - **M4（`SimulFieldMap.cs` 取消 `Astrolabe + Astrolabe` 禁配拦截）**：`SimulCombosAndAurasTests` 转红（exit 1）→ 还原后 **5/5 通过**（15 ms）
