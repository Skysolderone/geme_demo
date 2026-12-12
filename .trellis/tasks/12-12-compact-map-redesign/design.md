# 紧凑地图重设计与取消大小图两档 — 技术设计（design.md）

> 关联需求：[prd.md](./prd.md)
> 边界规范：[boundaries.md](../../spec/core/boundaries.md) · [determinism.md](../../spec/core/determinism.md) · [coordinates.md](../../spec/core/coordinates.md) · [testing.md](../../spec/core/testing.md)

---

## 1. 核心架构决策

1. **单一紧凑地图体系**：移除 `MapTier.Large` 大图生成与分支，整个游戏（经典模式 + 新玩法）统一由 `LinkMapGenerator` 按人数（2 / 3 / 4）生成紧凑浮空岛；标识规范为三段 `link:<地图种子>:<人数>`。
2. **保留整数确定性与子流隔离**：
   - `MapRandom` 保留 4 条小图流：`ForLinkLayout`、`ForLinkSurfaces`、`ForLinkCoast`、`ForLinkLandscape`。
   - 移除大图专属的 `ForLinkRelicSites` 与 `TierDomain`。
   - 保持纯整数运算、零时钟/环境读取，邻接只走 `Adjacency.Neighbors` / `Adjacency.LibertyNeighbors`（`Landscape` / `Coast` 的四邻格算术继续遵守既有不直接枚举规则的约定）。
3. **快速失败原则（不静默回退）**：
   - 遇到 `:l` 标识、旧大图地图文件（含 `Tier: Large` / 非空 `RelicSites`）、旧大图存档（含 `Flags` / `MapTier=Large`）或旧大图回放日志，在入口解析/反序列化处立即抛出明确异常并提示“大图档已移除”。
   - 唯一例外：`user://settings.cfg` 中的历史 `tier` 配置键读取时忽略，避免已安装用户的本地配置文件无法启动。

---

## 2. 紧凑地图几何与生成器参数对照表

### 2.1 总体尺度与平台布局（`LinkMapGenerator.cs`）

| 参数 / 符号 | 旧小图（45×33 / 45×45） | 旧大图（60×60） | 新统一紧凑图（推荐口径） |
| :--- | :--- | :--- | :--- |
| `IslandSize(2)` | `45×33`（画布 `49×37`） | `60×60`（画布 `64×64`） | `24×14`（画布 `28×18`，D1-A） |
| `IslandSize(3)` | `45×45`（画布 `49×49`） | `60×60`（画布 `64×64`） | `25×21`（画布 `29×25`） |
| `IslandSize(4)` | `45×45`（画布 `49×49`） | `60×60`（画布 `64×64`） | `25×25`（画布 `29×29`，D2-A） |
| `Margin` | `2` | `2` | `2`（保持画布外缘留白一致） |
| `EdgeGap` | `2` | `2` | `1`（缩减边缘闲置环带） |
| `PlateGap` | `3` | `3` | `2`（低地走廊 2 格即可双线绕行） |
| `SeatSide` | `8` | 自由插旗 `13×13` | `6`（保留 `3×3` 核心区 + 7 格中间带 + 外圈） |
| `SeatGap`（两座位最小间距） | `25` | `7`（旗距 `20-13`） | 按人数：`2p=10`、`3p=7`、`4p=11`（入 `Budget`） |
| `PlateMinSide / PlateMaxSide` | `6..8` | `8..15` | `6..7`（`2p/3p` 仅 `6×6`；`4p` `6..7`） |
| `NeutralPlateCount(players)` | `2p:2-3 / 3p:3-4 / 4p:4-5` | `5-8` | `2p:1-1 / 3p:1-2 / 4p:2-3` |
| 河道数 `rivers` | `players`（2/3/4） | `2–3` | `2p:1`、`3p:1–2`、`4p:2` |
| `MinRiverLength` | `6` | `6` | `5`（去掉两端后剩 3 格，可放 2 座不相邻桥） |
| `RiverReach` | `18` | `24` | `2p:6`、`3p:8`、`4p:10`（按紧凑宽高比例缩） |

**几何算术验证（`SeatSide = 6`、`EdgeGap = 1`、`PlateGap = 2`）**：
- **2 人（`24×14`）**：
  - 西座 `x = [3..8]`、东座 `x = [17..22]`（画布含 `Margin=2`），东西座位间隔 `17 - 9 = 8`？注意：`IslandWidth = 24`，`west = 2+1 = 3`（占 `3..8`），`east = 2+24-1-6 = 19`（占 `19..24`），两座相隔 `19 - 9 = 10` 格！
  - 中间 `[9..18]` 共 10 列宽，减两侧 `PlateGap=2` 恰好居中放下 1 块 `6×6` 中立平台（`x = 11..16`），纵向 `y = 2 + (14-6)/2 = 6..11`，上下各余 `3` 格低地。
- **3 人（`25×21`）**：
  - 西南 `x=3..8, y=3..8`、东南 `x=20..25, y=3..8`（横向间距 `20 - 9 = 11`），北中 `x=11..16, y=16..21`（纵向间距 `16 - 9 = 7`）。
  - 南部中央 `[11..17]` 宽 `7` 格、中部带高 `7` 格，可放下 `1–2` 块 `6×6` 中立平台（配合 `PlateSpots` 贴紧候选）。
- **4 人（`25×25`）**：
  - 四角 `6×6` 座位：`west=3..8`、`east=20..25`，`south=3..8`、`north=20..25`，任意两座位横/纵间距最小均为 `11` 格。
  - 中央四向通道宽 `11` 格（减两侧 `PlateGap=2` 得 `7×7` 最大可放中立平台区，以及上下左右十字廊道），可稳定放置 `2–3` 块 `6×6`–`7×7` 中立平台。

### 2.2 岸线、河道与内陆要素（`LinkMapGenerator.Coast.cs` & `LinkMapGenerator.cs`）

| 参数 / 逻辑 | 旧小图 | 新统一紧凑图 | 理由 |
| :--- | :--- | :--- | :--- |
| `CornerCutMin / Max` | `4..7` | `1..3`（座位角自动封顶 ≤ 2） | `EdgeGap=1` 下座位角距矩形角曼哈顿距离为 `2`，小切角保持圆润不吃掉大量低地 |
| `BayMinDepth / BayMaxDepth` | `1..4` | `1..2` | 控制紧凑岛内陷深度，不挤压 `PlateGap=2` 通道 |
| `BayMinLength / BayMaxLength` | `3..9` | `2..5` | 适配 `14–25` 边长 |
| `ReservedShore` | `3` | `2` | 保住 `ISLAND_EXTENT` 外接矩形不缩水 |
| `LakeMin / LakeMax` | `4..9` | `2..5` | 防止单团湖泊过大会占满紧凑低地通道 |
| `RockClusterMin / Max` | `3..6` | `2..4` | 同上 |
| `TargetNonPlayableMin / Max` | `27..29` | `18..22` | 减少边缘虚空与废格比例，保证中心与通道可部署空间 |
| `MaxNonPlayablePercent` | `35` | `28` | 对应收紧硬上限 |
| `DrawRiver` 的 `Cliff(c)` 约束 | 走满 `RiverReach` 前全程避 `UnderCliff` | 在 `PlateGap=2` 下平台间廊道宽 2 格，两侧皆紧挨崖壁；仅要求**起点**与**第 1 步**不在崖下，后续允许沿 2 格低地走廊穿行，靠每条河后 `LibertySplit` 保障连通 | 若全程禁止 `UnderCliff`，河道无法穿过平台间 2 格走廊，会导致高重抽率 |

### 2.3 自然阶梯地貌（`LinkMapGenerator.Landscape.cs`）

- 取消 `tier == MapTier.Large` 分支。
- 调整紧凑尺度定点数 FBM 周期与阈值：
  - `elevScale = 5`（原小图 `7`），`elevThreshold = 605`（保证山麓/山脊在 24×14～25×25 上成团且不过度碎片化）。
  - `bioScale = 6`（原小图 `9`），`drySide` 偏移阈值由 `> 4` 改为 `> 2`。
  - `maxRoadCells` 按人数取 `48`（2p）/ `64`（3p）/ `80`（4p）（原固定 `140`），避免古土路占满全部低地。

### 2.4 静态校验器（`MapValidator.cs`）

- 删除 `Budgets` 与 `PlateList` 中的 `MapTier.Large` 分支，合并为单档（`MapTier.Small` 或直接移除 `MapTier` 字典层级，按 `MaxPlayers` 查 `Budget`）。
- 将 `SeatGap` 从 `PlateRules` 移入 `Budget`（`2p: 10, 3p: 7, 4p: 11`），因为不同人数下的紧凑外接矩形导致座位间距随人数变化。
- `PlateRules` 更新为：`Side: (6, 7)`, `BirthSide: (6, 6)`, `MinEditTargets: 2`, `MaxSpecialSurfaces: 4`, `MinGap: 2`, `Ramps: (2, 3)`, `BirthTerrain: true`, `BirthGap: 2`。
- `MinPlayable / MaxPlayable` 区间在 Phase 2 阶段 1 完成生成器参数调优后，运行种子 `0–1000 × 2/3/4 人` 实测统计，按 `min * 0.95`（向下取整到十）与 `max * 1.05`（向上取整到十）精确钉入。

---

## 3. 退场大图档（`MapTier.Large`）的模块改动清单

| 层级 / 模块 | 文件 | 具体改动 |
| :--- | :--- | :--- |
| **Core / Board** | `LinkMapId.cs` | 规范格式 `link:<seed>:<players>`；移除 `:l` 支持，读到 `:l` 明确抛 `FormatException` 提示“大图档已移除”（`:s` 写法依 D3 决定）。 |
| | `MapRandom.cs` | 删除 `ForLinkRelicSites` 与 `TierDomain`；移除 `Create` 中 `tier == MapTier.Large` 分支。 |
| | `LinkMapGenerator.Sites.cs` | **删除**（不再生成信物遗址）。 |
| | `LinkMapGenerator.cs` | 删除 `Large*` 常量、`TierGeometry`、`PlaceLargePlates`、`ScatterPlate`、`LibertyGraph`、遗址放置调用；保留精简后的单档 `Layout`。 |
| | `MapData.cs` / `MapFile.cs` / `MapTier.cs` / `RelicSite.cs` | `MapFile.FromJson` 读到 `Tier: Large` 或非空 `RelicSites` 时明确抛 `FormatException` 拒绝加载（“大图档已移除”）；评估清理不再使用的 `RelicSite` / `MapTier` 导出分支。 |
| | `MapValidator.cs` | 合并预算表与清单规则；读到 `MapTier.Large` 或非空 `RelicSites` 时直接报校验失败。 |
| **Core / Match** | `FlagRules.cs` | **删除**（大图自由插旗与落座图已取消）。 |
| | `FlagPlanting.cs` / `PrototypeZoneAssignment.cs` | 移除大图自由插旗分支与 `FlagRules` 调用；统一为出生座位盲选。 |
| | `MatchOptions.cs` | 移除 `DefaultRoundCapLarge`（统一使用 `DefaultRoundCap` = 100 或按 D4 定值）。 |
| | `MatchFlow.Persistence.cs` | 读到旧大图存档（`MapTier=Large` 或 `Flags` 非空）时明确报错拒绝恢复，不回填不回退。 |
| **Core / PieceRelics** | `RelicSpawner.cs` | 移除 `SiteCandidates`、`ForecastOnSites`、`SiteWeight` 与 `MapTier.Large` 分支；统一走 `Candidates`。 |
| | `RelicSites.cs`（若存在） | 确认无引用后删除或仅保留报错所需最小符号。 |
| **Core / Ai** | `LargeMapFocus.cs` | **删除**。 |
| | `HeuristicTurnController.cs` / `ExpertLookahead.cs` | 移除 `LargeMapFocus` 调用（24×14～25×25 全图本身仅 230–500 格，无需局部预筛）。 |
| **Sim** | `SeatedMap.cs` | **删除**（或保留头检查以拒绝大图回放日志）。 |
| | `Program.cs` / `PlayCommand.cs` / `MatchSession.cs` / `MatchLog.cs` / `RunConfig.cs` | 移除大图分支、大图输出与 `:l` 支持；读到旧大图日志首部字段报错拒绝。 |
| **Presentation** | `FlagPickModel.cs` | **删除**。 |
| | `MapSelectModel.cs` / `NewGameChoice.cs` / `HomeReturn.cs` / `HomePanelText.cs` / `Labels.cs` / `SettingsText.cs` / `SettingsPage.cs` / `DefaultBoardView.cs` | 移除 `Tier` / `TierOptions` / `SelectTier` / `TierLocked` 与“大图/小图/旧模式”文案；`SettingsText` 解析 `settings.cfg` 时忽略旧 `tier` 键；`DefaultBoardView` 去除遗址与大图分支。 |
| **Godot** | `Hud.MapSelect.cs` / `GameRoot.MapSelect.cs` / `GameRoot.cs` / `GameRoot.Menu.cs` | 移除尺寸选择按钮行、`FlagPickModel` 缩略插旗交互与大图自检分支；按 D5 处理右侧预览，更新 `--map-select --auto-demo` 与 `--home-check` 自检步骤。 |
| | `BoardView.cs` / `BoardGeometry.cs` / `Minimap.cs` / `MapThumbnail.cs` | `BoardView` 移除 `_streaming` 分块流式加载分支（29×29 画布直接常驻渲染）；`BoardGeometry` 移除缩略图反算若不再使用；确认 `BoardCamera` 对 `28×18` / `29×25` / `29×29` 一屏完整取景。 |

---

## 4. 测试、基线与规格影响

### 4.1 需删除的大图专属测试（`tests/Siege.Core.Tests/`）
- `自由插旗Tests.cs`、`信物遗址Tests.cs`、`大图档Tests.cs`、`面板插旗视图模型Tests.cs`、`稀有遗址区域Tests.cs`、`大图跑局与回放Tests.cs`、`信物遗址刷新Tests.cs`、`信物遗址标记视图Tests.cs`、`大图候选预筛Tests.cs`、`锁定落座Tests.cs`、`大图构筑范围Tests.cs`。
- 说明：改在剩余相关测试中保留/补充“遇到 `:l` 标识、大图地图文件、大图存档、大图日志时明确报错拒绝”的守门测试，并执行变异验证。

### 4.2 需更新的测试与黄金基线
- 地图与校验：`浮空岛布局Tests.cs`、`岛形Tests.cs`、`链接档地图标识与确定性Tests.cs`、`物化状态校验Tests.cs`、`自然地貌Tests.cs`（如有）等。
- UI / Presentation：`选图视图模型Tests.cs`、`首页布局Tests.cs`、`新局面板玩法Tests.cs`、`记住上次新局选择Tests.cs`、`回到首页与再来一局Tests.cs`、`带入面板返回首页Tests.cs`、`建局与插旗Tests.cs`。
- 决策基线与黄金哈希：`tests/Siege.Core.Tests/AiDecision/Fixtures/decisions-link1-*.txt`（5 份）及地图/平衡/前瞻黄金哈希将因地图尺寸彻底重做而必须重钉（仅在 Phase 2 规则与生成器完全定稿后统一重钉，并在 `rebaseline.txt` 记录首分歧点）。

### 4.3 OpenSpec 规格同步
- 需同步更新 `openspec/specs/link-map-generation/spec.md`、`map-definition/spec.md`、`map-selection/spec.md`、`match-setup/spec.md`、`simultaneous-round/spec.md`、`relic-spawn/spec.md`、`ai-decision/spec.md`、`simulation-harness/spec.md` 等受影响章节，确保 `openspec validate --specs --strict` 全过。

---

## 5. 风险与回滚

| 风险 | 缓解措施 |
| :--- | :--- |
| 紧凑图下 `PlateGap=2` 导致 `DrawRiver` 绕不开崖壁或全图连通率下降 | 阶段 1 即调通 `DrawRiver` 的 `UnderCliff` 规则并用种子 `0–1000 × 2/3/4` 压测，保证 0 失败且平均重抽极低 |
| 4 人 `25×25` 放 3 块中立平台时部分种子放不下 | 若 `0–1000` 扫出放不下样本，调整 4 人中立平台边长/块数或按 D2 微调尺寸后再锁定 `MapValidator` |
| 删大图影响 Godot 现行 `--map-select --auto-demo` 与 `--home-check` 自检脚本 | 阶段 3 专设 Godot 无头全套自检与实机截图验证 |
| 黄金哈希与决策基线大面积变更难以排查意外回退 | 先完成阶段 1–2 的全量测试与 Sim 冒烟，再单步重钉基线并记录差异摘要 |
