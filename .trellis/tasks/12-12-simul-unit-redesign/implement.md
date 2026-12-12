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

---

## 五、阶段 2 完成与 20 局冒烟观测报告（已提交 R2 = 889618f1）

### 5.1 阶段 2 代码改动清单（相对 `R1 = 38812534`）
1. `src/Siege.Core/Simul/SimulRules.cs`：扩展 `ProjectAloneWithField` 返回值增加 `int AppliedTerraforms`（本次落子触发改地操作数）。
2. `src/Siege.Core/Simul/SimulGreedyAi.cs`：新增 `Uncalibrated` 引导常数（`UncalibratedLineEffectBonus = 2`、`UncalibratedSanctuaryBonus = 4`、`UncalibratedComboBonus = 2`、`UncalibratedAuraBonus = 3`、`UncalibratedTerraformBonus = 2`）；征召按 `(Rarity desc, BaseConflictPower desc, BaseScorePower desc, Index asc)` 排序；新增共线距离 `d=2..4` 与友方锚点邻近探测、多子场域增量估值 `FieldBonusOf`，并将中立信物格估算改为按当前势力缩放以保持跨岛抢点活性。
3. `src/Siege.Sim/Play/BoardRenderer.cs` & `src/Siege.Sim/Simul/SimulCommand.cs`：新增 Simul 专用 `SimulLetter`/`SimulName`（未触碰经典字母/名称表）；跑局日志输出 8 单位中文名、自动 `协同改地` 结果、`动态场域` 激活明细、`场域摘要` 及 `星穹奖`。
4. `tests/Siege.Core.Tests/Simul/SimulAiRedesignTests.cs`：新增 5 个阶段 2 单测（征召顺序、确定性与公开视图隔离、AI 主动构筑交叉火廊、AI 主动双筑工架桥、Sim 日志输出 8 单位与 `场域摘要` 且不含禁用旧词）。

### 5.2 阶段 2 构建与测试结果（冒烟期间未再修改 `.cs` 代码）
- `dotnet build siege.sln -c Release`（冒烟前）：0 警告、0 错误
- `dotnet build src/godot/Siege.Godot.csproj -c Debug`（冒烟前）：0 警告、0 错误
- `dotnet test tests/Siege.Core.Tests/Siege.Core.Tests.csproj -c Release --no-build --filter "(FullyQualifiedName~Simul|FullyQualifiedName~建筑|FullyQualifiedName~架构|FullyQualifiedName~新地表|FullyQualifiedName~总势力|FullyQualifiedName~崖壁阈值|FullyQualifiedName~Sim源码)&Category!=Slow&Category!=Perf"`（Stage 2 最终复验）：**454/454 通过**（Failed: 0, Skipped: 0, Duration: 1m 55s；覆盖全量 Simul 单测、`SimulAiRedesignTests` 5/5、`信物跑局与日志Tests`、`清算跑局与日志Tests`、`AI装槽与抢信物Tests`、`贪心AITests`、`跑局入口Tests` 及上述架构守卫）
- `openspec validate simul-unit-redesign --strict`：`Change 'simul-unit-redesign' is valid`

### 5.3 Sim 冒烟观测（严格控制在 ≤ 20 局配置）
1. **Smoke A（自然无回合上限观测：`--players 4 --map link:1:4 --seed 1 --rounds 0`）**：
   - 运行 180s 推进至第 24 回合无崩溃；因 4 岛总容积大、前 23 回合几乎无围杀，AI 单步评估在后半程逐步拉长，`--rounds 0` 自然填满预估约 5–7 分钟。第 23 回合已观得 `连线 159 / 圣域 229 / 组合 131 / 光环 21`，`P0=4697 (领地 67 + 星穹奖 2907 + 军势 1723)`。依预案触发重规划门限取消长局，改用 20 局 12 回合扫局。
2. **Smoke B（20 局扫局：`--players 4 --map link:1:4 --seed 1..20 --rounds 12 --finish`）**：
   - **完成率**：**20/20**（全部退出码 `0` 且输出 `清算摘要：`，全部 `RoundCap` 第 12 回合终局，`ZeroDeployTurns = 0`）；5 批 4 路并行总耗时 `280.04s`，单局耗时 `27.42s`–`68.21s`，AI 单回合平均耗时 `899.3 ms`（均值评价 `1590.9` 次）。
   - **8 单位部署与征召分布**（20 局 240 回合共部署 `3010` 次、征召 `3020` 次）：
     - `盾卫`：部署 `792`（`26.31%`）/ 征召 `664`（`21.99%`）
     - `哨塔`：部署 `590`（`19.60%`）/ 征召 `612`（`20.26%`）
     - `织地师`：部署 `510`（`16.94%`）/ 征召 `569`（`18.84%`）
     - `要塞`：部署 `391`（`12.99%`）/ 征召 `391`（`12.95%`）
     - `方尖碑`：部署 `311`（`10.33%`）/ 征召 `347`（`11.49%`）
     - `地脉熔炉`：部署 `155`（`5.15%`）/ 征召 `163`（`5.40%`）
     - `星穹仪`：部署 `136`（`4.52%`）/ 征召 `136`（`4.50%`）
     - `筑工`：部署 `125`（`4.15%`）/ 征召 `138`（`4.57%`）
   - **第 12 回合终盘多子场域汇总**（与每局 `场域摘要` 100% 校验一致）：
     - **连线（合计 `1485`，场均 `74.25`）**：`盾墙` `508`（`25.4`）、`双碑气脉` `292`（`14.6`）、`灵脉林阵` `290`（`14.5`）、`交叉火廊` `270`（`13.5`）、`石城防线` `125`（`6.25`）
     - **三角圣域**：`三角圣域` `1552`（场均 `77.6`）
     - **实时组合（合计 `1354`，场均 `67.7`）**：`穿林伏击` `417`（`20.85`）、`铁壁阵线` `336`（`16.8`）、`烽火要塞` `311`（`15.55`）、`灵脉林阵` `290`（`14.5`）
     - **实时光环（合计 `195`，场均 `9.75`）**：`星穹领域` `117`（`5.85`）、`生机林域` `78`（`3.9`）
     - **累计永久协同改地（生效 `228`，另有 `2` 次 `DuplicateTarget` 作废）**：`磐石工程立栅` `181`（`9.05`）、`双熔炉焦土碎栅` `36`（`1.80`）、`双筑工架桥` `10`（`0.50`）、`破壁工坊拆桥` `1`（`0.05`）
   - **冲突 / 围杀 / 信物 / 终盘分数（`n = 80` 席位终盘状态）**：
     - 冲突：`212` 次（场均 `10.6`，20/20 局均有冲突），掷骰 `148` 次（`7.4`），围杀移除 `14` 个（`0.7`），取得信物 `198` 次（`9.9`）
     - `TotalPower`：min `384` / avg `1732.09` / max `4849`（其中 `领地` avg `47.28`，`星穹奖` avg `846.22`、`占比` avg `36.89%`、max `82.08%`，`军势` avg `838.59`，`存活单位` avg `29.52`）
     - 席位胜率：`P0` 第一名 `5`（Top2 `8`）、`P1` 第一名 `3`（Top2 `7`）、`P2` 第一名 `7`（Top2 `14`）、`P3` 第一名 `5`（Top2 `11`）

### 5.4 待调优的 `Uncalibrated` 数值观测（供 R2 评审决策）
1. **`AstrolabeDomain`（星穹领域）`EffectCount` 爆炸**：`5×5` 域内按“每条连线/每个三角/每个组合实例”逐一累加 `EffectCount`，高密方尖碑+星穹仪阵列第 12 回合单局 `星穹奖` 最高达 `3980`（占比 `82.08%`），Smoke A 第 23 回合已达 `2907/4697`。后续数值调优阶段可考虑给 `EffectCount` 设上限、对同类效果去重，或降低倍率基数。
2. **三角圣域组合膨胀**：方尖碑较多时 `C(k,3)` 导致第 12 回合场均 `77.6` 个三角形实例（Smoke A 第 23 回合 `229` 个）；虽然 `SimulPowerCalculator` 严格限制了 `sanctuaryExponent <= 1` 不叠乘，但作为 `EffectCount` 传入星穹领域与 AI 启发分时仍需注意。
3. **预紧凑大图冲突密度低**：当前 `link:1:4` 四岛宽阔（约 550 格），12 回合内除抢中立信物格外极少跨岛贴身围杀（20 局合计围杀移除 `14` 个）；紧凑地图基线合流后会显著提高接敌密度。

---

## 六、阶段 3 完成与实机自检/截图验收报告（已获实机视觉确认，R3 待本步骤提交）

### 6.1 阶段 3 代码改动清单（相对 `R2 = 889618f1`）
1. **Core 演出与蓝图投影钩子（零经典改动）**：
   - `src/Siege.Core/Simul/SimulCaptureResolver.cs`：新增 `ResolveWithInitialField` 统一委托内部 `ResolveDetailed`，一次性返回围杀前初始场域与围杀后终算场域。
   - `src/Siege.Core/Simul/SimulTypes.cs` & `SimulFlow.cs`：在 `SimulRoundReport` 新增只读字段 `FieldBefore` / `FieldPreCapture`（供 Phase 2.5 共鸣与 Phase 3 崩解差分）。
   - `src/Siege.Core/Simul/SimulPrep.cs`：新增 `PreviewBlueprint(Placement? hover = null)` 只读转发。
2. **`Siege.Presentation` 适配（全整数毫秒与千分比、零浮点）**：
   - `src/Siege.Presentation/Recruit/CardQuality.cs`：保留经典 `DefaultFor` 不变，新增 `ApplySimulOverrides()` / `ForSimul()` 按 `SimulUnitCatalog` 映射 8 单位至四档品质。
   - `src/Siege.Presentation/Text/SimulTexts.cs` & `Labels.cs` & `CodexCatalog.cs`：新增 8 单位名称/定位/效果、5 类连线、4 类组合、2 类光环、5 类改地及蓝图/崩解文案；刷新 `Labels.SimulIntro`、`KeysHint` 与 `CodexCatalog.SimulUnits`（8 项）/ `SimulSynergies`（16 项），全部严格避开禁用词（`棋盘`/`棋子`/`大回合`）。
   - `src/Siege.Presentation/Hud/HudPanelRows.cs` & `Hand/SimulHandInfo.cs`：新增 `SimulHandRow` / `SimulRecruitRow`（复用共用行构造辅助函数）并切换全员公开手牌信息行至新玩法名称/文案。
   - `src/Siege.Presentation/Show/SimulSettlementPlan.cs` & `SimulPresentationDirector.cs`：在 Phase 2 与 Phase 3 之间插入 Phase 2.5（`SimulPhaseKind.Resonance`，`ResonanceMs = 900`，无改地与无新增场域时 0 ms 自动跳过），补齐 `TerraformApply` / `FieldResonance` / `FieldCollapse` 音效提示、`SimulFieldCollapsePlan` 与各阶段 `ActiveFieldOverlay` 切换（跳过即立即同步终态并解冻排行）。
3. **Godot 3D 表现与 UI（`src/godot/scripts/`，坐标仅走 `CenterOf`）**：
   - `src/godot/scripts/SimulSession.cs`：接入 `CardQualityResolver.ForSimul()`、停用旧单子 `CycleEdit`、新增 `ActiveStageType()` 与 `PreviewBlueprintAt(Coord? hover)`。
   - `src/godot/scripts/BoardView.SimulFields.cs`（新建）：批处理绘制激活态贴地连线/双碑高空弧线/三角圣域结界与地面柔光/生机林域与星穹领域光环（`SetSimulField`），以及准备期悬停+暂放虚线蓝图预览（`SetSimulBlueprint`），带结构键缓存避免无谓重绘。
   - `src/godot/scripts/BoardView.SimulShow.cs` & `ShowSounds.cs` & `Hud.SimulSettlement.cs`：接入 Phase 2.5 改地冲击波/共鸣脉冲光环、Phase 3 节点移除碎裂消散粒子、3 段合成提示音与屏幕投影漂浮标签（`"场域崩解"` 等）。
   - `src/godot/scripts/GameRoot.Simul.cs` & `GameRoot.cs` & `GameRoot.Title.cs`：悬停格变化局部刷新 `OnSimulHoverChanged`；演出与准备期同步 `SetSimulField` / `SetSimulBlueprint`；图鉴默认直达新玩法标签页；更新 `--simul-check` 的 `TryStageCheckRelic` 优先征募并选用高战力新单位抢信物。
   - `src/godot/scripts/Hud.Simul.cs` & `Hud.SimulRecruit.cs` & `Hud.Codex.cs`：切换手牌与盲盒征召卡至 8 单位文案与四档品质（并将盲盒卡高宽放大至 `154×268` + 启用裁剪防止底边遮挡）；右侧预演面板新增 `"多子蓝图预览"` 区块；玩法图鉴扩为 5 页含 `"新玩法图鉴"`。
4. **守门与单测**：
   - `tests/Siege.Core.Tests/BatchPreview/UI层不含规则计算Tests.cs` & `Godot层不含规则计算Tests.cs`：补齐 `SimulFieldMap.Compute`、`SimulTerraformResolver`、`SimulCaptureResolver`、`SimulPowerCalculator`、`SimulBlueprintPreview`、`SimulRules` 规则入口与 `ApplySimulTerraforms` 禁止名单。
   - `tests/Siege.Core.Tests/Simul/SimulPresentationRedesignTests.cs`：新增 5 条阶段 3 单测（8 单位品质映射与顿点、图鉴/文案禁用词检查、Phase 2.5 插入/自动跳过与一键跳过、Phase 3 场域崩解、悬停蓝图纯投影）。

### 6.2 构建、全量测试与变异验证
- `dotnet build siege.sln -c Release`：0 警告、0 错误
- `dotnet test tests/Siege.Core.Tests/Siege.Core.Tests.csproj -c Release --no-build --filter "Category!=Slow&Category!=Perf"`：**Passed: 2422, Failed: 0, Skipped: 1（预置跳过 `前瞻宽度为1且关闭多样候选时与高难逐步相同`）, Total: 2423**，耗时 `6m 56s`（含阶段 1 经典全部用例与 `SimulPresentationRedesignTests` 5/5）。
- `dotnet build src/godot/Siege.Godot.csproj`：0 警告、0 错误
- `Godot层不含规则计算Tests`（`Hud.SimulRecruit.cs` 终版修改后复验）：**3/3 通过**（16 ms）。
- **架构守门变异验证**：
  - **M5（`SimulSettlementPlan.cs` 内临时调用 `SimulFieldMap.Compute`）**：`UI层不含规则计算Tests.表现层不调用规则计算入口` 转红（Failed: 1, Passed: 0）→ 还原后转绿。
  - **M6（`BoardView.SimulFields.cs` 内临时调用 `SimulFieldMap.Compute`）**：`Godot层不含规则计算Tests.Godot层不调用规则计算入口` 转红（命中 `BoardView.SimulFields.cs: SimulFieldMap.Compute`）→ 还原后转绿（3/3）。

### 6.3 Godot Headless 自检与实机视觉截图（均于末次 `.cs` 修改后顺序单跑通过）
1. **Godot Headless 三项顺序自检**：
   - `--headless --path src/godot -- --simul-check --map=link:1:4 --no-carry`：**退出码 `0`**，`[simul-check] 有人值守路径自检：失败 0 条；通过`（覆盖新玩法盲盒品质解析、`ActiveFieldPrimitivesShown` 场域同步、信物插槽与终局清算）。
   - `--headless --path src/godot -- --simul --auto-demo --map=link:5:4 --rounds=6 --seed=1 --mute --no-carry`：**退出码 `0`**，两条 `[simul] 探针` 全部 `通过`。
   - `--headless --path src/godot -- --auto-demo --rounds=4 --seed=5 --mute --no-carry`：**退出码 `0`**，经典模式 `[flow] 自检 5 条，失败 0 条；通过`、`[camera] ... 通过`。
2. **实机视觉截图验收（`1600×900` Vulkan Forward+，均退出码 `0`）**：
   - 场域与蓝图预览（`shot_simul_fields.png`）：清晰可见多组盾墙连线光带、8 单位手牌卡面，以及右侧 `"多子蓝图预览"`（`改地 · 磐石工程立栅 · K5–K6`）与地面虚线指示框。
   - 盲盒征召与四档品质（`shot_simul_recruit.png`）：初版截图发现卡片底部效果文案略微溢出到 `"一键翻开"`/`"完成征召"` 按钮上方；已加高卡面至 `154×268` 并开启裁剪后重拍复验，四档品质角标（普通/精良/稀有/史诗）、未翻卡背与完整效果文案排版清晰零遮挡。
   - 新玩法图鉴页（`shot_simul_codex.png`）：打开即直达第 3 页 `"新玩法图鉴"`，8 枚专属单位与四大类多子协同卡组展示完整、字体清晰无错位。
