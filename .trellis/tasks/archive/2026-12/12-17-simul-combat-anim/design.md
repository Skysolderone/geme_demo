# 新玩法战斗单位与建筑动画效果 —— 技术设计（design.md）

> 任务目录：`12-17-simul-combat-anim` · 状态：`planning`
> 对齐 PRD：[prd.md](file:///e:/wws/geme_demo/.trellis/tasks/12-17-simul-combat-anim/prd.md)

---

## 一、三层架构边界与契约

为严格遵守 [boundaries.md](file:///e:/wws/geme_demo/.trellis/spec/core/boundaries.md) 与既有的零浮点/零邻接泄漏守门，三层职责切分如下：

```
Siege.Core (仅记录围杀施压者快照)
   │  SimulCaptureStep.Assailants
   ▼
Siege.Presentation (纯整数毫秒/千分比动画态编译器，零浮点)
   │  SimulPresentationState (ContestedStandbys / ActiveConflict / ActiveCapture)
   ▼
Siege.Godot (3D 动作插值、单位/建筑差异曲线、Toon 原地透明度与闪光、演员池化)
```

---

## 二、Siege.Core 数据契约扩展

### 2.1 新增 `SimulCaptureAssailant` 与 `SimulCaptureStep.Assailants`
- 文件：[SimulTypes.cs](file:///e:/wws/geme_demo/src/Siege.Core/Simul/SimulTypes.cs)
- 新增结构：
  ```csharp
  public readonly record struct SimulCaptureAssailant(
      Coord Coord,
      PlayerId Owner,
      PieceType Type,
      Coord TargetCell);
  ```
- 在 `SimulCaptureStep`（`SimulTypes.cs:208`）新增 init 属性（缺省空数组，不破坏现有位置参数签名）：
  ```csharp
  public ImmutableArray<SimulCaptureAssailant> Assailants { get; init; } = [];
  ```

### 2.2 `SimulCaptureResolver.ResolveDetailed` 采集逻辑
- 文件：[SimulCaptureResolver.cs](file:///e:/wws/geme_demo/src/Siege.Core/Simul/SimulCaptureResolver.cs#L186-L197)
- 在 `foreach (PlayerId capturer in order)` 内、`!removed.IsEmpty` 且**调用 `board.RemoveStones` 之前**，调用静态辅助方法 `CollectAssailants(board, field, capturer, removed)`：
  1. 收集 `removedSet`（本步所有被提子坐标）。
  2. 对每枚受害格 `victim`：
     - 遍历 `EffectiveLibertyNeighbors(board, field, victim.Owner, victim.Coord)` 与 `board.LibertyNeighbors(victim.Coord)`：若邻格 `n` 不在 `removedSet` 且 `board.OccupantAt(n)` 存在且 `occ.Owner != victim.Owner`，记录为施压候选。
     - 遍历 `field.Lines` 中 `Kind == SimulLineKind.ShieldWall && line.Owner != victim.Owner`：若 `field.IsShieldWallBlockedFor(victim.Owner, victim.Coord, adj)`（只看四邻中已被 `EffectiveLibertyNeighbors` 或 `board.LibertyNeighbors` 覆盖的阻断边），将对应敌方盾卫锚点 `line.Start` / `line.End`（若在盘上且非 `removedSet`）纳入施压候选。
  3. 按施压者坐标 `Coord` 去重（若一名施压者紧贴多枚受害子，优先取 `occ.Owner == capturer` 且曼哈顿距离最近的 `TargetCell`），最后按 `Coord` 升序返回。
  4. **绝不调用 `Adjacency.Neighbors` 或 `board.Neighbors`**，完全满足 `四邻接Tests` 守门。
  5. 孤立自绝步（`By is null`）保持 `Assailants = []`。

---

## 三、Siege.Presentation 纯整数动画态设计（严格零浮点）

> 所有新增字段均位于 `Siege.Presentation.Show`，**不得出现 `float`/`double`/`decimal`**（受 `UI层不含规则计算Tests.内核与表现层不出现浮点` IL 守门）。

### 3.1 共用类别判断
- 文件：[SimulSettlementPlan.cs](file:///e:/wws/geme_demo/src/Siege.Presentation/Show/SimulSettlementPlan.cs)
- 新增 `public static bool IsBuildingPiece(PieceType type)`：
  ```csharp
  public static bool IsBuildingPiece(PieceType type) =>
      SimulUnitCodec.TryFromCarrier(type, out SimulUnitType unit)
          ? SimulUnitCatalog.CategoryOf(unit) == SimulUnitCategory.Building
          : type == PieceType.Fortress;
  ```
- Phase 1（394 行）与 Phase 2 / Phase 3 统一复用该方法，消除重复分类分支。

### 3.2 Phase 1：争抢格驻留与碰撞弹开态
- 文件：[SimulPresentationDirector.cs](file:///e:/wws/geme_demo/src/Siege.Presentation/Show/SimulPresentationDirector.cs)
- 常量：`public const int CollisionRecoilMs = 220;`
- `SimulActiveWaveItem` 新增 init 属性：
  - `public int ArrivalIndex { get; init; } = 0;`
  - `public int TotalContenders { get; init; } = 1;`
  - `public int CollisionPermille { get; init; } = 0;`（自碰撞中点 `StartMs + DurationMs / 2` 起算 `0..1000‰`）
- 新增记录 `SimulContestedStandbyItem`：
  ```csharp
  public sealed record SimulContestedStandbyItem(
      PlayerId Owner,
      PieceType Type,
      Coord Coord,
      bool IsBuilding,
      int SlotIndex,
      int TotalContenders,
      int RecoilPermille);
  ```
- `SimulPresentationState` 新增 `public ImmutableArray<SimulContestedStandbyItem> ContestedStandbys { get; init; } = [];`：
  - 仅在 `t < plan.ConflictStartMs` 期间产出；
  - 对 `IsContested == true` 的部署项：当 `t >= item.StartMs + (item.DurationMs * 7 / 10)` 且当前波次已过或该棋子已落定（不在 `ActiveWaveItems` 前 `700‰` 区间内）时，进入 `ContestedStandbys`；
  - 若同格有任何竞争者在 `hitMs = other.StartMs + (other.DurationMs / 2)` 触发 `TriggersCollision`，取最近一次 `t >= hitMs && t < hitMs + CollisionRecoilMs` 计算 `RecoilPermille = RatioPermille(t - hitMs, CollisionRecoilMs)`（否则 `0`）。

### 3.3 Phase 2：冲突全子阶段与支援脉冲态
- `SimulActiveConflictEntrant` 扩展（新增 init 属性或构造兼容字段）：
  - `public bool IsBuilding { get; init; }`
  - `public bool StepIsMultiplier { get; init; }`（当前步是否为 `"mul"` / `RelicKind.Banner`）
  - `public int? ActiveDieValue { get; init; }`（`Dice` 子阶段期间本轮掷出的点数）
  - `public bool IsDiceLeader { get; init; }`（本轮掷骰中最高点数者）
  - `public bool IsEliminatedBeforeDice { get; init; }`（进入 `Dice` 阶段但非本轮参投者，即前期战力落后者）
- `SimulActiveConflictState` 扩展：
  - `public int SubStageProgressPermille { get; init; }`：当前子阶段（`ZoomIn` / `Base` / `Steps` / `Dice` / `Clash` / `Claim` / `ZoomOut`）内统一 `0..1000‰` 进度；
  - `public ImmutableArray<SimulSupportPulse> ActiveSupportPulses { get; init; } = [];`（`public readonly record struct SimulSupportPulse(Coord SourceCell, PlayerId Owner, int ProgressPermille);`）：在 `Steps` 子阶段期间与活跃支援步骤同步产出，驱动盘面支援单位脉冲与弧线飞行光球。

### 3.4 Phase 3：围杀施压与 80ms 错开受害者态
- `SimulCaptureGroupPlan`（`SimulSettlementPlan.cs:169`）扩展：
  - `public ImmutableArray<SimulCaptureAssailant> Assailants { get; init; } = [];`（直接由 `cap.Assailants` 传入）。
- 新增记录：
  ```csharp
  public sealed record SimulActiveCaptureVictim(
      Coord Coord,
      PlayerId Owner,
      PieceType Type,
      bool IsBuilding,
      int ProgressPermille,
      int PushDirX,
      int PushDirY);

  public sealed record SimulActiveCaptureAssailant(
      Coord Coord,
      PlayerId Owner,
      PieceType Type,
      bool IsBuilding,
      Coord TargetCell,
      int StrikePermille);
  ```
- `SimulActiveCaptureState`（`SimulPresentationDirector.cs:61`）扩展：
  - `public ImmutableArray<SimulActiveCaptureVictim> Victims { get; init; } = [];`
  - `public ImmutableArray<SimulActiveCaptureAssailant> Assailants { get; init; } = [];`
- **80 ms 有界错开算式（纯整数）**：
  - `int count = grp.Stones.Length;`
  - `int maxStagger = grp.DurationMs / 3;`（`900 / 3 = 300 ms`，保底末枚至少有 `600 ms` 完整退场淡出）
  - 对第 `i` 枚受害子（`0 <= i < count`）：
    - `int delayMs = count <= 1 ? 0 : Math.Min(i * SimulSettlementPlan.CaptureStaggerMs, maxStagger * i / (count - 1));`
    - `int durMs = Math.Max(1, grp.DurationMs - delayMs);`
    - `int stoneP = elapsed <= delayMs ? 0 : RatioPermille(elapsed - delayMs, durMs);`
  - **整数推力方向 `(PushDirX, PushDirY)`**：
    - `SelfCapture` 时 `(0, 0)`；
    - 敌方围杀时累加所有直接相邻或指向该格的施压者坐标差 `(victim.X - assailant.X, victim.Y - assailant.Y)`，归一化符号到 `Math.Sign(dx)` / `Math.Sign(dy)`（若合力为零则取该格与首个施压者方向或 `(0, 1)` 兜底）。
- **防止重影的同时保住契约**：
  - `SimulPresentationState.BoardRestoredCaptures`（`回合结算演出计划Tests.cs:201-209` 断言目标）继续包含所有尚未到 `capEnd` 的被提子；
  - 构造 `ShowMask.StillShown` 时，过滤掉 `activeCapture` 正在舞台接管的格（`activeCaptureCells`），使 `BoardView.DrawPieces` 不再重复绘制同一枚棋子。

---

## 四、Siege.Godot 材质与 3D 动作实现设计

### 4.1 卡通 Toon 透明渐隐与受击闪光（`Visuals.cs` & `PieceModels.cs`）
- **`Visuals.cs` 着色器更新**：
  - `PieceToonShader` 新增 `uniform vec4 u_flash : source_color = vec4(1.0);`、`uniform float u_flash_mix = 0.0;`：
    - `fragment()` 中：`base = mix(base, u_flash.rgb, clamp(u_flash_mix, 0.0, 1.0));`
    - `EMISSION = (u_emission.rgb * u_emission_energy) + (base * (0.14 * u_ghost)) + (u_flash.rgb * (0.65 * clamp(u_flash_mix, 0.0, 1.0)));`
    - 注意：当 `u_flash_mix == 0.0` 时数学上完全等价于原表达式，静止帧 0 差异。
  - `PieceTranslucentShader` 新增 `u_emission`、`u_emission_energy`、`u_flash`、`u_flash_mix`：
    - `EMISSION = (u_emission.rgb * u_emission_energy) + (base * 0.42) + (u_flash.rgb * (0.65 * clamp(u_flash_mix, 0.0, 1.0)));`
    - `ToonPieceTranslucent` 工厂补入 `Color? emission = null, float emissionEnergy = 0f` 可选参数（默认 `Black / 0f`，向后兼容）。
- **`PieceModels.ApplyVisualState(Node root, float alpha, Color flashColor, float flashMix)`**：
  - 原地参数更新与一次性跨界切换：
    1. 遇到 `node.Name == "WaterRing"` 的 `MeshInstance3D`：仅设 `instance.Transparency = 1f - alpha`，**绝不触碰静态共享的 `WaterRingMaterial`**。
    2. 遇到 `"Outline"`（`IsOutline(instance)`）：首次切换为透明/不透明时记录基础墨色至节点 Meta，之后原地 `SetShaderParameter("u_alpha", alpha)`；恢复不透明（`alpha >= 0.999f`）时切回 `OutlineOpaqueShader`。
    3. 遇到卡通身体槽（`ShaderMaterial`）：在节点 Meta 缓存 `u_albedo`、`u_specular`、`u_emission`、`u_emission_energy`；
       - 当 `alpha < 0.999f` 且当前为 `PieceToonShader` → 切换一次为 `ToonPieceTranslucent`（保留 `emission`）；
       - 当 `alpha >= 0.999f` 且当前为 `PieceTranslucentShader` → 切回 `ToonPiece`；
       - 其余帧仅原地调用 `SetShaderParameter("u_alpha", alpha)`、`SetShaderParameter("u_flash", flashColor)`、`SetShaderParameter("u_flash_mix", flashMix)`，**零材质分配**。
    4. 遇到普通 `StandardMaterial3D`（`"Emblem"` 或 `.tscn` 回退材质）：先确保对共享材质（如首次通过 `Visuals.Flat` 生成、若有多处引用的情况用节点 Meta 标记为已克隆独立实例）克隆一次后原地更新透明度与自发光，再恢复常态。
- **经典模式顺带修复**：[BoardView.cs](file:///e:/wws/geme_demo/src/godot/scripts/BoardView.cs#L3260-L3266) `PosePiece(..., captured: true)` 改调 `PieceModels.ApplyVisualState(piece, 1f - fade, Colors.White, 0f)`，并保留 `SetTransparency`（供非棋子辅助节点使用）与水纹环全部既有签名。

### 4.2 演员节点池化与盘面棋子归位（`BoardView.SimulShow.cs`）
- 将舞台根节点拆分为两层挂在 `_simulShowRoot` 下：
  - `_simulFxRoot`（每帧清空重建：光柱、半透明压暗、圆环、星火、爆点闪光球、坍塌碎块）；
  - `_simulActorsRoot`（按 `string slotKey` 缓存 `ShowActor(Node3D Pivot, Node3D Piece, PlayerId Owner, PieceType Type)`，每帧只对当前帧命中的 `slotKey` 更新位姿与材质；未命中的池化节点在帧末销毁或 `ClearSimulShow()` 时统一销毁）。
- **盘面已有棋子安全归位**：
  - 维护 `HashSet<Coord> _posedBoardPieces = []`；
  - `ApplySimulShow` 首行先调用 `ResetPosedBoardPieces()`：对 `_posedBoardPieces` 中仍存在于 `_boardPieces` 的节点恢复 `Position = CenterOf(c)`、`Rotation = Vector3.Zero`、`Scale = Vector3.One`、`PieceModels.ApplyVisualState(node, 1f, Colors.White, 0f)`，然后清空集合；
  - 当帧需要让支援友军或围杀施压者做出前倾/脉冲动画时，写入 `_boardPieces[c].Node` 并将 `c` 加入 `_posedBoardPieces`；
  - `ClearSimulShow()` 同样调用 `ResetPosedBoardPieces()`，确保跳过、快进或正常结束演出后盘面棋子 100% 回到正位。

### 4.3 三阶段动作曲线与单位/建筑质感分化
1. **Phase 1（部署与撞车）**：
   - `Unit` 落下：`y = Sin(t * π) * 0.48f`，Scale `X/Z` 落地瞬间轻度挤压回弹；
   - `Building` 落下：`y = (1 - t²) * 1.25f` 重坠，落地 `t >= 0.7f` 伴随纵轴压扁回弹与轻震；
   - `ContestedStandbys`：先到者沿圆周半径 `0.26f` 停驻并朝向格心，碰撞发生时 `RecoilPermille` 驱动向后微弹与短暂白金闪光；`CollisionPermille > 0` 时在格心加一圈脉冲双剑扩展环 + 6 颗琥珀色飞溅星火。
2. **Phase 2（冲突特写，按 `Pivot` 朝向格心 `LookAt`）**：
   - `ZoomIn`：`Unit` 轻跃至圆周位、`Building` 自高 `0.28f` 重压落位；
   - `Base`：柔和呼吸起伏（`Unit` 轻快上下呼吸、`Building` 稳固脉动）；
   - `Steps`：活跃步骤投入者 `ActiveStepLabel != null`：
     - 普通步：`Unit` 前倾轻跃、`Building` 沉稳抬升压地，伴随淡青/暖白闪光；
     - `StepIsMultiplier`（军旗倍率）：`Unit` 高跃、`Building` 拔高蓄能，亮金色闪光 + 脚下扩张光环；
     - `ActiveSupportPulses`：棋盘上供能友军向冲突格方向前倾 `0.10f` 格距并亮起青蓝闪光，支援弧线上增加 1 颗随 `ProgressPermille` 高速飞向冲突格心的能量光球。
   - `Dice`：未淘汰者随 `diceP` 产生快速抖动，领先者上浮 `0.09f` 并微亮；淘汰者退后 `0.08f` 略压暗（`alpha = 0.68f`）。
   - `Clash`（`0..1000‰`）：
     - `0..350‰` 前摇：`Unit` 向后屈身蓄力；`Building` 抬升 `0.22f` 蓄势；
     - `350..500‰` 冲撞：`Unit` 沿弧线（带 `0.18f` 跃高）猛扑向格心；`Building` 平直沉砸重压向格心；
     - `450..650‰` 爆点：格心生成 1 枚纯白瞬闪球 + 扩散冲击环 + 8 颗四散星火 + 镜头震动 `850‰`；
     - `500..1000‰` 胜负分流：
       - **胜者**：受震小幅后顿，随后滑回格心弹性定格；
       - **败者 `Unit`**：沿外向 vector 抛物线击飞 `0.62f`、绕侧轴高速翻滚 `260°`、线性淡出 `alpha: 1 -> 0`；
       - **败者 `Building`**：左右高频震颤、绕外向切线轴倾倒 `48°` 并下沉 `-0.24f`、崩出 6 块碎石/余烬粒子并线性淡出 `alpha: 1 -> 0`。
   - `Claim`：胜者以阻尼弹跳收势，在 `990‰` 交接给正式盘面。
3. **Phase 3（围杀与孤立自绝）**：
   - **施压方（`_boardPieces` 原地动画）**：前半拍（`StrikePermille < 450‰`）沿指向 `TargetCell` 方向前冲 `0.13f`（`Unit` 轻快前扑、`Building` 沉稳前压并微亮），后半拍回正；
   - **受害者（舞台演员池）**：按 `Victims[i].ProgressPermille` 错开启动：
     - `0..250‰` 受击阶段：瞬时白红（自绝为暖橙）受击闪光 `u_flash_mix` + 高频左右震颤；
     - `250..1000‰` 退场阶段：
       - 敌方围杀 `Unit`：沿 `(PushDirX, PushDirY)` 击退 `0.38f`、抛物线跌落并倾倒 `75°`、淡出；
       - 敌方围杀 `Building`：原地剧震、倾倒 `42°`、下沉 `-0.26f`、迸出 4 块碎块并淡出；
       - `SelfCapture`：原地微缩内陷至 `0.55f`、暖橙闪光并下沉淡出。

---

## 五、兼容与回退策略

- `SimulSettlementPlan` 与 `SimulPresentationDirector` 中新增字段均使用 `init` 属性或向后兼容默认值，不破坏既有构造调用与测试夹具。
- 若关闭或回退，无需改任何规则与存档格式；`ShowActor` 与 `_posedBoardPieces` 完全内聚于 `BoardView.SimulShow.cs`。
