# 新玩法战斗单位与建筑动画效果 —— PRD

> 任务目录：`12-17-simul-combat-anim` · 状态：`planning`
> 前置审计：[combat-anim-audit.md](file:///e:/wws/geme_demo/.trellis/tasks/12-17-simul-combat-anim/research/combat-anim-audit.md)

---

## 一、目标与用户价值（Goal & User Value）

让新玩法（同时部署）回合结算中的每一次战斗事件——从部署同格撞车、特写抢点对决到围杀链式崩解——都拥有清晰、爽快、有打击感的 3D 棋子本体动作与材质反馈，并让「作战单位」与「战略建筑」在视觉手感上鲜明分化，同时严格保持规则、AI、随机流、结算总时长与经典模式零侵入。

---

## 二、已确认的设计裁决（D1–D5）

| 编号 | 裁决项 | 已确认口径 |
|---|---|---|
| **D1** | 战斗动画覆盖范围 | **完整三阶段套件**：覆盖 Phase 1（部署撞车与格缘对峙驻留）+ Phase 2（同格冲突全子阶段对决）+ Phase 3（围杀施压脉冲与受害者错开坍塌消散）。 |
| **D2** | 兵种动作质感分化 | 按 `SimulUnitCatalog.CategoryOf` 区分两套动作曲线：<br>① **作战单位（`Unit`：盾卫 / 筑工 / 织地师）**：灵巧弹性——轻跃入场、前倾蹲伏蓄力、抛物线扑击、受击抛物线翻滚击飞与渐隐；<br>② **战略/奇观建筑（`Building`：哨塔 / 要塞 / 方尖碑 / 地脉熔炉 / 星穹仪，含经典回退 `Fortress`）**：厚重沉稳——沉降挤压入位、蓄力拔起沉砸、受击高频震颤、倾斜下沉坍塌并迸出碎块。 |
| **D3** | 卡通 Toon 渐隐与受击闪光 | 修复 v2 卡通着色器 `SetTransparency` 失效缺陷，统一走可原地修改 `u_alpha` 与受击/蓄力 `u_flash` 参数的着色器通道；常态静止帧（`alpha=1, flash=0`）像素零变化，共享 `WaterRingMaterial` 不被污染。 |
| **D4** | 规则、随机与时序零侵入 | 不改变 `SimulSettlementPlan` 各阶段基准总时长（激活未使用的 `CaptureStaggerMs = 80` 错开动画），不消费任何规则随机流，经典模式规则与既有测试 100% 零回归（同时顺带修复经典提子淡出在卡通棋子上的透明生效）。 |
| **D5** | 节点池化复用与位姿归位 | Phase 1–3 舞台临时棋子演员按槽位键池化复用，消除 60 FPS 逐帧销毁重建；盘面已有棋子（`_boardPieces`）原地做支援/围杀施压动画后，每帧开头与演出结束自动精确归位。 |

---

## 三、已核实代码事实与锚点（Confirmed Repository Facts）

| 模块 | 事实与现有锚点 |
|---|---|
| 兵种分类 | [SimulUnitType.cs](file:///e:/wws/geme_demo/src/Siege.Core/Simul/SimulUnitType.cs#L158-L164) 已定义 `SimulUnitCatalog.CategoryOf` 区分 `Unit` 与 `Building`。 |
| 围杀事实源 | [SimulCaptureResolver.cs](file:///e:/wws/geme_demo/src/Siege.Core/Simul/SimulCaptureResolver.cs#L175-L220) 在 `ResolveDetailed` 移子前持有完整 `board` 与 `field`，是采集围杀施压者（`Assailants`）的唯一合规入口（`UI层` 与 `Godot` 严禁自算邻接）。 |
| 演出时间线与零浮点边界 | [SimulSettlementPlan.cs](file:///e:/wws/geme_demo/src/Siege.Presentation/Show/SimulSettlementPlan.cs#L263-L291) 与 [SimulPresentationDirector.cs](file:///e:/wws/geme_demo/src/Siege.Presentation/Show/SimulPresentationDirector.cs#L581-L993) 全程仅用整数毫秒与千分比（受 [UI层不含规则计算Tests.cs](file:///e:/wws/geme_demo/tests/Siege.Core.Tests/BatchPreview/UI%E5%B1%82%E4%B8%8D%E5%90%AB%E8%A7%84%E5%88%99%E8%AE%A1%E7%AE%97Tests.cs#L117-L159) IL 守门保护）。`CaptureStaggerMs = 80` 已声明但尚未启用。 |
| 3D 演出渲染与模型材质 | [BoardView.SimulShow.cs](file:///e:/wws/geme_demo/src/godot/scripts/BoardView.SimulShow.cs#L25-L371) 当前每帧 `ClearChildren` 销毁重建演员，且 Phase 2 前段静止；[Visuals.cs](file:///e:/wws/geme_demo/src/godot/scripts/Visuals.cs#L224-L320) 卡通着色器未写 `ALPHA`，导致 [BoardView.cs](file:///e:/wws/geme_demo/src/godot/scripts/BoardView.cs#L3280-L3291) 的 `SetTransparency` 对卡通棋子无效。 |
| 守门测试约束 | `BoardView.cs` 必须保留水纹环三处文本签名（[方格边界与合法落点始终清晰Tests.cs](file:///e:/wws/geme_demo/tests/Siege.Core.Tests/VisualStyleBaseline/%E6%96%B9%E6%A0%BC%E8%BE%B9%E7%95%8C%E4%B8%8E%E5%90%88%E6%B3%95%E8%90%BD%E7%82%B9%E5%A7%8B%E7%BB%88%E6%B8%85%E6%99%B0Tests.cs#L45-L49)）；`BoardHiddenPieces` 与 `BoardRestoredCaptures` 语义须与 [回合结算演出计划Tests.cs](file:///e:/wws/geme_demo/tests/Siege.Core.Tests/Simul/%E5%9B%9E%E5%90%88%E7%BB%93%E7%AE%97%E6%BC%94%E5%87%BA%E8%AE%A1%E5%88%92Tests.cs#L80-L210) 一致。 |

---

## 四、功能需求规格（R1–R5）

### R1 — Phase 1：部署落子分化与同格撞车对峙
1. 争抢格（`IsContested`）的先到者在落地后**驻留于该格边缘微错位**（不再于 `t >= 0.7f` 突然消失），直到 Phase 2 `ConflictStartMs` 接管。
2. 当后续波次的竞争者落入同一格（到达时间过半触发碰撞）时，在格心触发一次 **撞击弹开（`RecoilPermille`）+ 琥珀色星火迸溅 + 交叉双剑冲击缩放**，形成明确的对峙预兆。
3. 落子曲线分化：`Unit` 为轻快抛物线腾跃带落地微压；`Building` 为高空垂直加速重坠、落地微压扁回弹。

### R2 — Phase 2：同格冲突全子阶段棋子对决演出
1. **入场朝向与站位（`ZoomIn` / `Base`）**：2–4 名参战演员朝向格心展开圆周对峙；`ZoomIn` 阶段按兵种分化入场（`Unit` 轻跃落位、`Building` 沉降压地），`Base` 阶段展示战备呼吸/脉动并微亮基础气场。
2. **蓄力与支援联动（`Steps`）**：
   - 当前正在演绎步骤（`ActiveStepLabel != null`）的投入者：普通加值步做前倾轻跳/脉动，`relic`（尤其军旗倍率 `StepIsMultiplier == true`）做明显拔高蓄力与金色/暖白闪光脉冲。
   - **支援联动**：棋盘 `_boardPieces` 上正在供能的 `ActiveSupportCells` 友军单位朝冲突格方向前倾压步并亮起微光，同时沿抛物线支援弧飞出 1 颗快速光球汇入冲突格。
3. **并列掷骰反应（`Dice`）**：参与掷骰的未出局者随骰点刷新产生高频轻震；本轮领先者短暂高光上扬；已于前置战力比较淘汰者轻微后退压暗，突出焦点。
4. **交锋爆点与胜负分流（`Clash`）**：
   - 前摇（`0..350‰`）：`Unit` 后仰屈膝蓄力、`Building` 拔升蓄势；
   - 扑击/沉砸（`350..500‰`）：所有交锋者冲向格心，`480‰` 左右触发碰撞爆点（纯白瞬闪球 + 扩散冲击环 + 8 颗飞溅星火 + 镜头震动）；
   - 胜负分流（`500..1000‰`）：
     - **胜者**：小幅受震回弹，随后向格心滑步回正并微幅弹跳收势；
     - **败者（`Unit`）**：沿外向向量抛物线击飞、高速翻滚旋转并线性淡出（`alpha: 1 -> 0`）；
     - **败者（`Building`）**：受击高频左右震颤、向后倾倒下沉、原地崩出 6 块碎石/余烬粒子并渐隐消散。
5. **占格落定（`Claim`）**：胜者于格心以弹性微震收尾，在 `ClaimEndMs` 无缝交接给正式盘面棋子。

### R3 — Phase 3：围杀施压脉冲与受害者错开坍塌
1. **围杀施压（敌方围杀 `By != null`）**：`Siege.Core` 在提子前记录周围施压者（含有效气边敌军与隔断敌方盾墙锚点）；演出中 `_boardPieces` 上对应施压单位在前半拍向目标格方向前压脉冲并微亮，明确指出合围来源。
2. **受害者 80ms 错开退场**：激活 `SimulSettlementPlan.CaptureStaggerMs`（`80 ms`，总错开上限 `DurationMs / 3` 以保末尾淡出充足），同组多枚被提棋子依次受击退场。
3. **退场动作分化**：
   - **敌方围杀 `Unit`**：瞬时受击白红闪光 → 震颤 → 沿远离施压方的方向小幅击退、倾斜倒下并淡出；
   - **敌方围杀 `Building`**：瞬时受击闪光 → 剧烈震颤 → 倾斜下沉坍塌、迸出 4 块碎块并淡出；
   - **孤立自绝（`SelfCapture == true`）**：无外部施压冲撞，所有受害者微缩内陷、暖橙闪光并下沉消散。

### R4 — 卡通 Toon 着色器透明渐隐与受击闪光修复
1. `PieceToonShader` 与 `PieceTranslucentShader` 增加 `u_flash` / `u_flash_mix`；`PieceTranslucentShader` 补齐 `u_emission` / `u_emission_energy`（保水晶发光）。当 `u_flash_mix == 0` 且不透明时画面与改前逐像素一致。
2. `PieceModels.ApplyVisualState(Node root, float alpha, Color flashColor, float flashMix)` 支持原地更新材质参数（只在透明/不透明跨界时切换一次材质），**绝不修改静态共享的 `WaterRingMaterial`**（`"WaterRing"` 节点仅改自身 `Transparency`）。
3. 经典模式 `BoardView.PosePiece(..., captured: true)` 同步改走 `PieceModels.ApplyVisualState`，修复经典提子淡出在卡通棋子上透明不生效的问题。

### R5 — 演员池化与盘面棋子位姿安全归位
1. `BoardView.SimulShow.cs` 将演出节点拆分为每帧重建的轻量 VFX 容器（`_simulFxRoot`）和按槽位字符串键复用的棋子演员容器（`_simulActorsRoot`），消除逐帧 `BuildPiece` 分配抖动。
2. 维护受临时位姿影响的盘面格集合（`_posedBoardPieces`），在每帧 `ApplySimulShow` 开头与 `ClearSimulShow()` 时先将上一帧动过的 `_boardPieces` 还原至 `(CenterOf(c), Zero, One, alpha=1, flash=0)`，杜绝跳过或中断演出后棋子歪斜残留。

---

## 五、可测试验收标准（Acceptance Criteria）

1. **AC1（Phase 1 契约与表现）**：争抢格先到者在 `0.7..1.0` 至 `ConflictStartMs` 期间由 `State.ContestedStandbys` 持续产出并在后到者触发碰撞时产出 `RecoilPermille > 0`；3D 舞台可见驻留对峙与撞击星火。
2. **AC2（Phase 2 契约与表现）**：`SimulActiveConflictState` 正确输出 `SubStageProgressPermille`、`ActiveSupportPulses`、`IsBuilding`、`StepIsMultiplier`、`ActiveDieValue`、`IsDiceLeader`、`IsEliminatedBeforeDice`（全整数，零浮点）；3D 舞台在 `ZoomIn/Base/Steps/Dice/Clash/Claim` 均有对应动作，且败者在 `Clash` 后半程真正淡出、不再突兀消失。
3. **AC3（Phase 3 契约与表现）**：`SimulCaptureStep.Assailants` 在敌方围杀时非空且仅在 `SimulCaptureResolver` 内部采集，孤立自绝时为空；`SimulActiveCaptureState` 输出按 `80 ms` 错开的 `Victims` 进度与整数推力方向；3D 舞台施压方前压脉冲、受害者错开倒下/坍塌淡出，且不与 `BoardView.DrawPieces` 重影。
4. **AC4（材质与水纹环安全）**：卡通棋子透明淡出（`alpha < 1`）真实可见，`u_flash_mix = 0` 且不透明时不破坏原有渲染；对带 `"WaterRing"` 的深水棋子执行渐隐后，静态 `WaterRingMaterial` 的透明度保持不变。
5. **AC5（全量守门全绿）**：`UI层不含规则计算Tests`（含零浮点 IL 扫）、`Godot层不含规则计算Tests`、`四邻接Tests`、`方格边界与合法落点始终清晰Tests`、`回合结算演出计划Tests`、`SimulPresentationRedesignTests`、`SimulClassicIsolationTests` 全部通过。
6. **AC6（双解决方案零警告）**：`dotnet build siege.sln -c Release` 与 `dotnet build src/godot/Siege.Godot.csproj` 均 **0 警告 0 错误**，快测全绿。
7. **AC7（Godot 实机自检与截图验收）**：`--simul-check --map=link:1:4 --no-carry`、`--simul --auto-demo --map=link:5:4 --rounds=6 --seed=1 --mute --no-carry`、`--auto-demo --rounds=4 --seed=5 --mute --no-carry` 均退出码 `0` 且无引擎报错或对象泄漏，冲突演出截图可清晰观测到战斗动作与击打特效。

---

## 六、明确不做（Out of Scope）

- 不重做 Blender `.glb` 骨骼绑定或修改 3D 模型拓扑文件。
- 不修改任何规则判定、AI 估值、随机子流消费或平衡性数值。
- 不替换 `ShowSounds` 占位音频波形表。
- 不改动玩家可见的 HUD 文本词汇表。
