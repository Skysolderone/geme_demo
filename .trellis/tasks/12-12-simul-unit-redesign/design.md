# 新玩法棋子体系重设计与多子地图效果 —— 技术设计（design.md）

> 任务目录：`12-12-simul-unit-redesign` · 对齐 `openspec/changes/simul-unit-redesign/design.md`

---

## 一、架构总览与经典模式零污染边界

为确保经典轮流模式（`MatchFlow`、`PieceType` 10 棋子、`PieceEffects`、`PowerCalculator`、`HeuristicAi` 与 2387 条回归测试/决策基线）**零改动、零回归**，新玩法单位体系全部收口在 `Siege.Core.Simul` 命名空间内，仅复用现有地图拓扑（`MapData` / `GameBoard`）、活形（`LifeShapeReport`）、顺位（`InitiativeOrder`）、手牌账本（`HandLedger`）与信物框架（`SimulRelicLedger`）。

### 1.1 单位建模与视觉载体映射（`SimulUnitCodec`）

- **不扩张 `PieceType` 枚举**：修改 `PieceType` 会影响 `ContentSets`、`MatchSession` 序列化键与大量守门测试。
- **新增 `SimulUnitType`（8 个枚举值）**：`Shieldbearer`（盾卫）、`Builder`（筑工）、`Watchtower`（哨塔）、`Geomancer`（织地师）、`Bastion`（要塞）、`Obelisk`（方尖碑）、`MagmaForge`（地脉熔炉）、`Astrolabe`（星穹仪）。
- **视觉载体强绑定（D6 第一期）**：`SimulUnitCodec` 提供 `SimulUnitType ↔ PieceType` 唯一双向映射（8 个载体槽位：`Basic↔Shieldbearer`、`Artisan↔Builder`、`Line↔Watchtower`、`Bannerman↔Geomancer`、`Fortress↔Bastion`、`Synergy↔Obelisk`、`Boundary↔MagmaForge`、`Multiplier↔Astrolabe`）。
  - `GameBoard` 仍为盘面占用的**唯一事实源**（不维护第二份占用字典），`SimulFlow`、`SimulRules`、`SimulFieldMap` 一律经 `SimulUnitCodec.Decode(occupant.Type)` 读取真实 `SimulUnitType`；若在未预期的载体 slot（`Chain` / `Sentry`）上解码，立即抛出 `SiegeRuleException`（响亮失败）。
  - 待后续阶段 4 正式重做 Blender 模型时，只需替换视觉层载体或扩展表现层 `PieceSilhouette` 映射即可，规则层零改动。

### 1.2 征募池与开局手牌隔离（`HandLedger` 最小扩展）

- 经典 `HandLedger` 构造函数签名与行为保持 100% 不变。
- 新增 `internal` 重载，允许 `SimulFlow` 显式传入自定义棋池权重表（`SimulUnitCatalog.SamplingTable()`：`[26,24,14,14,8,8,3,3] × SamplingScale`）与开局手牌配置（`Shieldbearer×3, Builder×2`）。
- 仍然只消费 `GameSeed.Recruit` 子流，按预抽次序调用 `WeightedPick`，保持可复现契约。

---

## 二、既有仓库硬边界与守门排雷设计

本设计必须严格通过现有源码扫描与 IL 守门测试：

1. **地形写入口 IL 守门（`地形写入口Tests`）**：
   - 全仓只有 `TerrainWriter`（加 `TerrainData.Flat` 与 `MapFile`）允许 `new TerrainData(...)`。
   - 为支持 D3 永久改地（包括新动作：架桥、开土路、抬高地 `+1` 上限 `2`、焦化岩台、蒸发浅滩、震碎栅栏、拆桥还原深水、隆起 `h=2` 陡崖），在 [TerrainWriter.cs](file:///e:/wws/geme_demo/src/Siege.Core/Board/TerrainWriter.cs) 新增独立的新玩法写原语 `ApplySimulTerraforms(MapData, IReadOnlyList<SimulTerraformOp>)`，**不改写经典 `TerrainWriter.Apply(TerrainData, TerrainEdit)` 的不可逆约束**。
   - 在 [GameBoard.cs](file:///e:/wws/geme_demo/src/Siege.Core/Board/GameBoard.cs) 新增 `internal void ApplySimulTerraforms(IEnumerable<SimulTerraformOp> ops)`：调用 `TerrainWriter.ApplySimulTerraforms` 后通过 `ReplaceMap(edited)` **整表重建 `MapTables`**（因为新玩法包含整段栅栏震碎、高程变化等跨格变动，不走经典 `EditReach = 2` 增量失效，彻底杜绝缓存脏数据）。
2. **四邻接单一实现守门（`四邻接Tests`）**：
   - `SimulFieldMap`、`SimulTerraformResolver` 枚举格四邻时**只能调用 `board.Neighbors(c)` / `board.LibertyNeighbors(c)` / `board.CoverageTargets(c)`**，禁止直接调用 `Adjacency.Neighbors(...)`。
3. **零浮点与 `BigInteger` 守门**：
   - 直线判定、曼哈顿/切比雪夫距离、三角圣域内部格点包含（二维整数叉积同号判定，含边）与所有加乘倍率全用整数与 `BigInteger`；禁止在 `Siege.Core.Simul` 或 `Siege.Presentation` 的非相机类型中出现 `float`/`double`。
4. **AI 与表现层守门**：
   - `SimulGreedyAi` 只读 `SimulPublicView` + `SimulPrep`，不触碰对手暂放、不消费随机、不自带第二套眼判定（眼信息只读 `LifeShapeReport`）。
   - `Siege.Presentation` 与 `src/godot/` 不得调用 `SimulFieldMap.Compute` 或 `SimulTerraformResolver`，一切光带/结界/悬停蓝图数据一律由 `SimulProjection` 与 `SimulPrep` 投影提供。

---

## 三、核心新玩法模块设计

### 3.1 `SimulTerraformResolver`（多子永久改地结算器）

- **触发铁律**：对每个永久改地配方，只有当构成该配方的单位集合中**至少包含 1 枚本回合 `landed` 新落盘单位**时才可生成改地指令；上一回合留存的老单位组合不重复触发。
- **构筑期约束（D5）**：若 `round <= PublicRules.BuildProtectionRounds (3)`，调用 `PublicRules.EditScope(board, birthZone, round)`，目标格（或栅栏边两端）有任何一端不在己方出生岛内则跳过该候选。
- **确定性顺位与防冲突**：按本回合结算顺位 `_order` 依次解析各玩家待执行改地，汇总成全局目标锁（`已改格集合` / `已改边集合`）；先顺位玩家声明的目标立即占坑，后顺位玩家同目标直接记作 `ConflictLost/DuplicateTarget` 作废并写入 `SimulRoundReport`。
- **5 类改地唯一优先级**：
  1. **双筑工直连（`d ∈ [2, 4]`）**：扫描相邻同行/同列筑工对（中间无障碍、邻格高差 `< 2`）。若中间格全部为未架桥深水→全部 `SetBridge`；否则筛选中间格中的 `Forest | Marsh`→全部 `SetSurface(Road)`。
  2. **三筑工成角（`2×2` L 形）**：按左下角坐标升序扫描含 3 枚己方筑工的 `2×2` 区块；取空缺第 4 格，若不可落子/未架桥深水/`h == 2` 则改取直角顶点自身格；若该目标格 `h < 2` 则执行 `RaiseHeight(+1)`。
  3. **磐石工程（筑工 + 盾卫气边相邻）**：收集两者共同气边/几何邻格之间的无栅栏合法边（两格可落子且 `|Δh| < 2`），按优先级排序取第 1 条执行 `AddFence`：① 另一端被非己方单位占据 → ② 另一端受敌方覆盖 → ③ `FenceEdge` 字典序最小。
  4. **破壁工坊（筑工 + 地脉熔炉气边相邻）**：收集两者 `board.Neighbors(c)` 并集格，按优先级排序取第 1 格：① 存在已架桥深水格时，取距离最近敌方单位曼哈顿距离最小者（同距按坐标序）执行 `RemoveBridge`；② 否则筛选与非己方单位气边相邻且非未架桥深水、`h < 2` 的空格，优先使该敌串剩余气最少（同值按坐标序），执行 `SetHeight(2)`。
  5. **双熔炉直连（`d ∈ [2, 4]`）**：扫描相邻同行/同列熔炉对，中间格中的 `Forest | Marsh` → `SetSurface(Crag)`、`DeepWater`（未架桥）→ `SetSurface(Shallows)`；中间格及两端点所连的全部已有栅栏边执行 `RemoveFence`。

### 3.2 `SimulFieldMap`（纯派生动态地图场域层）

`SimulFieldMap.Compute(GameBoard board)` 每次全量重算，结构不可变、零缓存，产出以下派生查询：

1. **万能补位（星穹仪）确定性展开**：
   - **直线锚点**：扫描同行/同列某类型锚点序列时，允许己方 1 枚星穹仪作为**1 个**缺失的该类锚点参与相邻锚点配对（两枚星穹仪互不配对成虚空特效，星穹仪仅补强其他 7 种之一；若某枚星穹仪在一条线上同时可补多类，按单位类型枚举序确定性各生效一次、不引发组合爆炸）。
   - **邻接/区域**：星穹仪在切比雪夫距离 `≤ 2` 或气边相邻判定中同理可代偿 1 枚非史诗单位触发跨兵种组合或织地师光环。
2. **直线效应提取**（按相邻锚点对成段，防止共线跨段重复）：
   - **盾墙**：同主盾卫直连 `d ∈ [2, 3]`，贴地阻断（无障碍、沿线 `|Δh| < 2`），记录被盾墙切断的垂直跨线边为 `ShieldWallBlockedEdges(enemy)`。
   - **交叉火廊**：同主哨塔直连 `d ∈ [2, 4]`，中间格高度 `≤ max(hA, hB) + 1`（无山峰遮挡），廊内格标记：己方额外覆盖、敌方冲突 `-2`、敌方单元禁覆。
   - **石城防线**：同主要塞直连 `d ∈ [2, 4]`，贴地阻断，线内空格标记 `BastionClaimedCells(owner)` 且免疫敌方跨崖高地压制与远距覆盖。
   - **双碑气脉**：同主方尖碑直连 `d ∈ [2, 5]`（无视障碍/高度），建立双向虚气边连接两端点；若端点旁另有织地师激活 **灵脉林阵**，连线所经格附着 `SpiritForest`（敌禁覆、己方军势 `+2`）。
3. **跨兵种组合 & 光环提取**：
   - 逐格扫描己方气边相邻对，激活 **烽火要塞**（要塞享远距覆盖 + 四邻敌冲突 `-1`）、**铁壁阵线**（两格及共有外缘空格免疫敌高地压制与火廊）、**穿林伏击**（本组单位覆盖穿林地）。
   - **生机林域**：同整体 `≥ 2` 或切比雪夫距离 `≤ 2` 的织地师对，将自身及气边四邻置入域内（荒漠计领地分、浅滩恢复气、己方军势 `+1`、敌无法提供冲突支援）。
   - **三角圣域**：同主不共线 3 座方尖碑（两两切比雪夫距离 `≤ 5` 且整数叉积 `≠ 0`），用三边同侧整数叉积扫描外接矩形内可落子格，标为 `SanctuaryCells(owner)`（不叠乘，每格最多属 1 阶圣域指数）。
   - **星穹领域**：满足与 `≥ 3` 种其他不同己方单位类型同整体或切比雪夫距离 `≤ 2` 的星穹仪，激活自身为中心 `5×5` 矩形域（己方冲突 `+2`；统计域内激活中的多子地图效果实例数 `K`，为域内每个己方计分领地格加 `K` 点势力）。

### 3.3 规则查询桥接与 9 步结算集成（`SimulFlow` / `SimulRules` / `SimulCaptureResolver`）

1. **冲突阶段（只读 `S0` 与 `S0Field`）**：
   - `SimulRules.ResolveConflicts` 接收 `S0Field`：基础战力取 `SimulUnitCatalog.BaseConflictPower`；支援数除原气边四邻己方单位外，扣除处于 `S0Field` 敌方生机林域缠绕或相邻敌方地脉熔炉的单位；哨塔支援额外 `+1`；再加上 `S0Field` 对落点格的加减修正（火廊 `−2`、警戒区 `−1`、星穹领域 `+2`，铁壁阵线免疫火廊 `−2`）与槽位信物（战鼓/军旗）。
2. **动态围杀与链式崩解（`SimulCaptureResolver`）**：
   - 新玩法气边查询 `EffectiveLibertyNeighbors(board, field, owner, c)` = `board.LibertyNeighbors(c)` 减去敌方盾墙阻断边，再加上 `owner` 的双碑气脉对端连接（若该连接允许跨地形同串，则整体收集与找气走同一份逻辑）。
   - 格给气判定 `EffectiveGivesLiberty(board, field, owner, c)` = 空格且（非浅滩，或 `c` 在 `owner` 的生机林域内）。
   - **顺位循环**：对 `_order` 中每名玩家，找出全部无气非己方整体并一次性移除；**只要移除数 `> 0`，立刻重算 `SimulFieldMap.Compute(Board)`** 后再进入下一顺位。所有顺位走完后，循环执行孤立自绝（仍无气整体移除并重算 `SimulFieldMap`）直至一轮零移除。
3. **计分阶段（`SimulPowerCalculator`）**：
   - 基于终算 `SimulFieldMap` 覆盖修正（含哨塔/烽火要塞远距覆盖、穿林伏击、火廊禁覆、石城/铁壁免疫、灵林禁覆）重算 `SimulCoverageMap`，得出独占领地并合入活形内部格、石城防线独占格、三角圣域独占格，仅允许生机林域内荒漠计分，并叠加星穹领域效应计数加分。
   - 整体军势：`⌊(Σ单枚有效基础军势) × 3^n / 2^n⌋`（`BigInteger` 精确整数），其中 `n = 阵型阶数 + (整体含至少 1 枚处于己方三角圣域的单位 ? 1 : 0)`；常规高地压制 `+1` 仍沿用被石城/铁壁过滤后的有效覆盖关系。

### 3.4 表现层与交互投影（`SimulProjection` & Godot）

- `SimulViewerPayload` 新增 `SimulFieldOverlayView`（包含生效中连线几何端点、多边形圣域顶点、领域覆盖格集、永久改地高亮，以及若当前观察者正在悬停某格时由 Core 现算返回的 `SimulBlueprintDiff` 预览差异）。
- `CardQualityResolver` 保持 `DefaultFor` 对经典 10 兵种不变，在 `Simul` 对局由 `SimulUnitCatalog` 注入 `SetTypeOverride`（普通：盾卫/筑工，精良：哨塔/织地师，稀有：要塞/方尖碑，史诗：熔炉/星穹仪）。
- `CodexCatalog` 与 `Labels` 新增新玩法单位目录，使图鉴可按当前/新玩法展示 8 单位完整效果说明。
- `SimulSettlementPlan` 在 Phase 2（冲突声明落盘）与 Phase 3（顺位围杀）之间插入 **Phase 2.5 共鸣与改地节拍**，并在 Phase 3 围杀组移除节点时驱动光带崩解特效。

---

## 四、数据兼容与回滚策略

- **零存档负担**：新玩法目前明确不支持存档续局（[simultaneous-round/spec.md](file:///e:/wws/geme_demo/openspec/specs/simultaneous-round/spec.md) §1），无旧新玩法存档兼容包袱。
- **阶段回滚**：阶段 1–3 全程局限于 `Siege.Core.Simul`、`HandLedger` 新增 `internal` 重载、`TerrainWriter` 新增独立写入口及新玩法表现层，任意阶段发现问题均可整目录/单模块回退，不影响经典模式发版能力。
