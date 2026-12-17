# 新玩法战斗棋子动画现状与守门约束审计（Combat Animation Audit）

> 任务目录：`12-17-simul-combat-anim` · 审计日期：2026-12-17

---

## 一、三阶段战斗动画现状缺口

### 1.1 Phase 1（部署波次与同格撞车）
- 锚点：[BoardView.SimulShow.cs](file:///e:/wws/geme_demo/src/godot/scripts/BoardView.SimulShow.cs#L48-L91)、[AddOmenBeacon](file:///e:/wws/geme_demo/src/godot/scripts/BoardView.SimulShow.cs#L174-L202)、[SimulPresentationDirector.cs](file:///e:/wws/geme_demo/src/Siege.Presentation/Show/SimulPresentationDirector.cs#L500-L560)
- **现状问题**：
  1. `BoardView.SimulShow.cs:75` 对争抢格（`item.IsContested`）仅在 `t < 0.7f` 期间显示落下幽灵棋子，到达 `0.7f` 后直接消失；当后续波次的第二个竞争者触发 `TriggersCollision` 时，格上没有先到驻留的对手棋子，无法表现“两枚棋子当面撞击并各自弹开对峙”。
  2. `AddOmenBeacon`（`174-202`）只画静态交叉双剑与圆环，缺少撞车瞬间的碰撞闪光、弹开震颤与星火迸溅。
  3. 仅靠静态 `ghostPiece` 下坠（建筑 `IsBuilding` 仅多一层高度公式与尾段震屏），缺乏落定/弹开姿态差。

### 1.2 Phase 2（同格冲突特写）
- 锚点：[BoardView.SimulShow.cs](file:///e:/wws/geme_demo/src/godot/scripts/BoardView.SimulShow.cs#L257-L371)、[SimulPresentationDirector.cs](file:///e:/wws/geme_demo/src/Siege.Presentation/Show/SimulPresentationDirector.cs#L850-L993)
- **现状问题**：
  1. **每帧整树重建**：`ApplySimulShow`（`31` 行）每帧调用 `ClearChildren(_simulShowRoot!)`，在 `AddConflictActors`（`360` 行）中逐帧重新 `BuildPiece(...)`，以 60 FPS 频繁创建和销毁 3D 网格与材质节点。
  2. **前四个子阶段完全静止**：在 `ZoomIn`、`Base`、`Steps`、`Dice` 期间，所有投入者仅静止站立在圆周点 `offset = dir * radius`、`Scale = 0.88f`、`Rotation = 0`，既不朝向冲突格心，也对邻接支援、战鼓/军旗加乘、掷骰胜负毫无肢体反馈。
  3. **支援联动缺失**：`AddConflictSupportArcs`（`257-291`）仅生成 5 颗静止球体连线；棋盘 `_boardPieces` 上实际提供支援的友军单位没有任何蓄力/前倾动作，能量弧上也没有飞向主体的脉冲光球。
  4. **交锋动作单一且无兵种分化**：`Clash`（`325-350`）仅有沿 `dir` 方向的线性前后平移；没有前摇蓄力、扑击弧线/沉砸下坠、碰撞爆点闪光/冲击波/星火，也不区分「作战单位（灵巧扑击/翻滚击飞）」与「建筑（沉重抬升砸落/倾倒碎裂）」。
  5. **败者突兀消失、胜者无落定缓冲**：`Claim`（`309, 351-358`）开始时败者直接 `continue` 消失，胜者直接瞬移归零、`Scale = 1.0f`。

### 1.3 Phase 3（围杀与孤立自绝）
- 锚点：[BoardView.SimulShow.cs](file:///e:/wws/geme_demo/src/godot/scripts/BoardView.SimulShow.cs#L108-L121)、[BoardView.cs](file:///e:/wws/geme_demo/src/godot/scripts/BoardView.cs#L3240-L3277)、[SimulSettlementPlan.cs](file:///e:/wws/geme_demo/src/Siege.Presentation/Show/SimulSettlementPlan.cs#L281)、[SimulPresentationDirector.cs](file:///e:/wws/geme_demo/src/Siege.Presentation/Show/SimulPresentationDirector.cs#L581-L601)
- **现状问题**：
  1. `SimulSettlementPlan.CaptureStaggerMs = 80`（`SimulSettlementPlan.cs:281`）已定义但从未接入 `SimulPresentationDirector`，同组全部被提子每帧使用完全一致的 `captureFade = p`。
  2. `PosePiece(..., captured: true)`（`BoardView.cs:3260-3266`）只做了线性缩小（`1f - 0.4f * fade`）和无效的 `SetTransparency`，没有击退方向、受击震颤、单位翻滚或建筑坍塌碎块。
  3. 负责围杀的周边己方施压单位（`_boardPieces`）全程静止，无法一眼看清“是谁堵死了退路并完成围杀”。

---

## 二、卡通 Toon 着色器透明失效与共享材质风险

- 锚点：[Visuals.cs](file:///e:/wws/geme_demo/src/godot/scripts/Visuals.cs#L224-L350)、[PieceModels.cs](file:///e:/wws/geme_demo/src/godot/scripts/PieceModels.cs#L101-L162)、[BoardView.cs](file:///e:/wws/geme_demo/src/godot/scripts/BoardView.cs#L3280-L3309)
- **核心缺陷**：
  1. v2 Q 版 `.glb` 棋子（10 种模型全部走 `cartoon: true`）在运行时使用 `ShaderMaterial`（`PieceToonShader` 与 `OutlineOpaqueShader`）。两个着色器的 `fragment()` 均未写入 `ALPHA`，导致 Godot 节点上的 `GeometryInstance3D.Transparency`（即 `BoardView.SetTransparency`）对所有卡通棋子**完全无效**——棋子到最后一帧仍保持 100% 不透明，然后在结束瞬间凭空消失。
  2. `PieceModels.FadeBody`（`PieceModels.cs:137-162`）虽然能切换到 `ToonPieceTranslucent` / `OutlinePiece(ink, alpha)`，但存在两处问题：
     - 每次调用都会 `new ShaderMaterial`，不能原地改 `u_alpha`；
     - 对 `StandardMaterial3D` 直接就地修改 `AlbedoColor` 与 `Emission`，若节点树里包含挂着静态共享材质 `WaterRingMaterial`（`BoardView.cs:3308`）的 `"WaterRing"` 子节点，会直接污染全局所有深水棋子的水纹环！
  3. `PieceTranslucentShader`（`Visuals.cs:261-294`）还缺少 `u_emission` / `u_emission_energy`（水晶发光槽切换后会丢自发光），且两套棋子着色器都缺少受击/蓄力闪光参数（`u_flash` / `u_flash_mix`）。

---

## 三、既有硬约束与守门测试清单

实施期间任何设计不得破坏以下已核实守门测试：

| 守门测试文件 | 保护的不变量 | 对本任务的具体要求 |
|---|---|---|
| [UI层不含规则计算Tests.cs](file:///e:/wws/geme_demo/tests/Siege.Core.Tests/BatchPreview/UI%E5%B1%82%E4%B8%8D%E5%90%AB%E8%A7%84%E5%88%99%E8%AE%A1%E7%AE%97Tests.cs#L117-L159) | `Siege.Core` 与 `Siege.Presentation`（除 6 个相机类型外）严禁出现 `float` / `double` / `decimal` 及其 IL 指令 | 表现层所有战斗动画进度、冲撞子阶段比例、错开时间、推力方向向量全部用整数（千分比 `0..1000`、毫秒、`int` 整数分量）。 |
| [UI层不含规则计算Tests.cs](file:///e:/wws/geme_demo/tests/Siege.Core.Tests/BatchPreview/UI%E5%B1%82%E4%B8%8D%E5%90%AB%E8%A7%84%E5%88%99%E8%AE%A1%E7%AE%97Tests.cs#L18-L57)、[Godot层不含规则计算Tests.cs](file:///e:/wws/geme_demo/tests/Siege.Core.Tests/BatchPreview/Godot%E5%B1%82%E4%B8%8D%E5%90%AB%E8%A7%84%E5%88%99%E8%AE%A1%E7%AE%97Tests.cs#L37-L75) | `Siege.Presentation` 与 `src/godot/` 严禁调用规则邻接/计算入口 | Phase 3 围杀施压者（`Assailants`）只能在 `Siege.Core.Simul.SimulCaptureResolver.ResolveDetailed` 提子前采集并随 `SimulCaptureStep` 输出，表现层与 Godot 只读消费。 |
| [四邻接Tests.cs](file:///e:/wws/geme_demo/tests/Siege.Core.Tests/BoardTopology/%E5%9B%9B%E9%82%BB%E6%8E%A5Tests.cs#L89-L161) | `Adjacency.Neighbors` 与 `GameBoard.Neighbors` 在 Core 内受白名单限制 | `SimulCaptureResolver` 采集施压者只能走 `EffectiveLibertyNeighbors` / `board.LibertyNeighbors` 与 `field.Lines`，绝不直接调用 `Adjacency.Neighbors` 或 `board.Neighbors`。 |
| [方格边界与合法落点始终清晰Tests.cs](file:///e:/wws/geme_demo/tests/Siege.Core.Tests/VisualStyleBaseline/%E6%96%B9%E6%A0%BC%E8%BE%B9%E7%95%8C%E4%B8%8E%E5%90%88%E6%B3%95%E8%90%BD%E7%82%B9%E5%A7%8B%E7%BB%88%E6%B8%85%E6%99%B0Tests.cs#L45-L49) | 对 `BoardView.cs` 的文本扫描守门 | 必须原样保留 `"cell.WaterRing);"`、`"piece.AddChild(WaterRingOf());"` 与 `"shown.WaterRing == waterRing"`。 |
| [回合结算演出计划Tests.cs](file:///e:/wws/geme_demo/tests/Siege.Core.Tests/Simul/%E5%9B%9E%E5%90%88%E7%BB%93%E7%AE%97%E6%BC%94%E5%87%BA%E8%AE%A1%E5%88%92Tests.cs#L80-L98) | `BoardHiddenPieces`（`ClaimEndMs` 解锁）与 `BoardRestoredCaptures`（`CaptureEndMs` 移除）生命周期契约 | 不改变 `BoardHiddenPieces` 与 `BoardRestoredCaptures` 的集合内容与时机；Phase 3 接管动画时仅从 `ShowMask.StillShown` 排除当前正被舞台动画接管的格，避免重影。 |
| [SimulPresentationRedesignTests.cs](file:///e:/wws/geme_demo/tests/Siege.Core.Tests/Simul/SimulPresentationRedesignTests.cs#L106-L109) | 新玩法面向玩家的文案禁用词（`"棋盘"`, `"棋子"`, `"大回合"`, `"看盘"`） | 本任务不新增带禁用词的玩家可见 HUD 文案。 |
| [占位轮廓灰度Tests.cs](file:///e:/wws/geme_demo/tests/Siege.Core.Tests/VisualStyleBaseline/%E5%8D%A0%E4%BD%8D%E8%BD%AE%E5%BB%93%E7%81%B0%E5%BA%A6Tests.cs#L34-L44) | `Visuals.cs` 台面与占位颜色只能经调色板转换取用 | 仅在 `Visuals.cs` 棋子着色器源码与材质工厂扩展参数，不改动调色板颜色常量。 |
