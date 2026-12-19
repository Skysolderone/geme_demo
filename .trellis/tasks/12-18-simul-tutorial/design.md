# 新玩法独立预设教学关卡（新手引导） —— 技术设计（design.md）

> 任务目录：`12-18-simul-tutorial` · 状态：`planning`
> 架构守门参照：[boundaries.md](file:///e:/wws/geme_demo/.trellis/spec/core/boundaries.md) · [determinism.md](file:///e:/wws/geme_demo/.trellis/spec/core/determinism.md)

---

## 一、架构总览与跨层边界

```
Siege.Core (零 Godot、零浮点、BigInteger)
  ├── SimulTutorialSetup.cs            [新增] 纯不可变教学建局参数（手牌、预置棋子、固定盲盒候选）
  ├── HandLedger.SetPredrawnCandidates [新增] 写入固定盲盒候选（不消费正常 recruit 子流）
  └── SimulFlow.CreateTutorial       [新增] 基于 MapCatalog 合法地图创建教学沙盘

Siege.Presentation (零 Godot、零浮点、不持有可变对局对象、不调用规则计算入口)
  └── Tutorial/
       ├── TutorialModels.cs           [新增] 关卡/步骤/高亮区域/输入快照/只读视图模型
       ├── TutorialCatalog.cs          [新增] 3 关完整剧本参数（坐标、手牌、AI 走法、文案）
       └── TutorialController.cs       [新增] 纯确定性步骤状态机 + 软拦截反馈校验

Siege.Godot (只读 Presentation 视图模型，唯一坐标映射 BoardGeometry)
  ├── SimulSession.cs                  [修改] StartTutorial + PlayScriptedAi + RecruitPickedCount
  ├── BoardView.Tutorial.cs            [新增] 3D 目标格暖金脉冲高亮环（只经 CenterOf 取位）
  ├── Hud.Tutorial.cs                  [新增] 羊皮纸×深板岩木教学指引浮卡 + 结业弹窗
  ├── GameRoot.Tutorial.cs             [新增] 入口重载、软引导拦截、剧本 AI、--tutorial-check / --shot-tutorial
  ├── Hud.Title.cs / GameRoot.Title.cs [修改] 主标题页增加「新手引导」按钮
  ├── Hud.Menu.cs / GameRoot.Menu.cs   [修改] 对局菜单增加「新手引导」按钮
  └── GameRoot.cs / GameRoot.Simul.cs  [修改] 注册 CLI 参数、接入教学推进与退出清理
```

### 强制守门核对
- **`UI层不含规则计算Tests`**：`Siege.Presentation.Tutorial` 不含任何 `float` / `double` / `decimal`（常量、字段、返回值、局部变量全部整型/字符串/不可变记录），不引用 `SimulFlow` / `HandLedger` / `GameBoard` 写入或规则计算方法。
- **`Godot层不含规则计算Tests`**：`src/godot/scripts/*.cs` 不出现 `.Debug.`、不调用 `SimulRules.Validate` / `Adjacency` 等规则入口；3D 目标圈坐标只经 `BoardView.CenterOf`（内部走 `BoardGeometry`）。
- **`选图界面守门Tests`**：`MapCatalog` 公开成员仍只有 `DefaultId` 与 `Resolve`；教学地图通过 `MapCatalog.Resolve("link:1:2")` 获取，不新增任何 `new TerrainData`（`地形写入口Tests` 安全）或第二份地图生成器调用。
- **零档案污染**：`SimulSession.StartTutorial` 不创建 `RelicProfileStore`，不读写 `%APPDATA%\Siege\profile.json`，也不读写 `user://settings.cfg`。

---

## 二、已核对的三关 `link:1:2` 精确坐标与规则算式

全部 3 关共用 `MapCatalog.Resolve("link:1:2")`（28×18 紧凑浮空岛，2 人局：1 号出生座位 `D7..I12`，2 号出生座位 `U7..Z12`，中央中立平台 `M4..R9`）。以下坐标已通过 `Siege.Sim map --map link:1:2` 实测地形图核对：

| 关卡 | `Seed` | 回合 | 聚焦格 | 初始盘面 `S0`（零意外场域/改地） | 初始手牌与盲盒 | 玩家操作 | 剧本对手 (`P1`) | 确定性预期结果 |
|---|---|---|---|---|---|---|---|---|
| **第 1 关：盲盒征召与隔格部署** | `10001` | 第 1 回合（构筑期，限 1 号出生岛） | `F9` | 空盘 | `P0`: `Shieldbearer ×2, Builder ×1`；固定 5 张盲盒：`[Shieldbearer, Watchtower, Builder, Shieldbearer, Builder]`；`P1`: `Shieldbearer ×3, Builder ×2` | 1. 盲盒翻开并至少选取 1 张（鼓励选满 3 张后收起）<br>2. 在 `E9` 与 `G9`（`h=2` 草地，切比雪夫距 `2`）暂放 2 枚<br>3. 点击提交 | `[(V9, Shieldbearer)]`（2 号出生岛 `h=2` 草地） | 无冲突，2 枚全部落盘；形成独占空格与初始军势 |
| **第 2 关：同格冲突与支援对决** | `10002` | 第 4 回合（全图解禁，跳过开场征召横幅） | `O6` | `P0`: `N6(Shieldbearer)`, `O7(Shieldbearer)`（斜邻不触发盾墙，各为 `O6` 气边四邻提供 `+1`，共 `+2` 支援）<br>`P1`: `P6(Builder)`（`O6` 东侧气边邻格提供 `+1` 支援，另有 `P5/P7` 气存活）, `V9(Shieldbearer)` | `P0`: `Bastion ×1, Shieldbearer ×2`；`P1`: `Builder ×2` | 1. 在 `O6`（`h=2` 平坦草地）暂放 1 枚单位（推荐要塞 `4+2=6`，选盾卫亦为 `2+2=4`）<br>2. 点击提交 | `[(O6, Builder)]`（战力 `1+1=2`） | **100% 确定性冲突胜出**（`6 > 2` 或 `4 > 2`，`DiceRolled == 0`），完整播 Phase 1 双剑预兆与 Phase 2 冲突特写击飞 |
| **第 3 关：围杀提子与领地制胜** | `10003` | 第 4 回合（全图解禁，跳过开场征召横幅） | `O5` | `P1`: `O5(Shieldbearer)`, `O6(Builder)`（2 子棋串仅剩 `O4` 与 `O7` 2 口气），东岛 `V9(Shieldbearer)`<br>`P0`: `N5(Builder)`, `N6(Shieldbearer)`, `P5(Shieldbearer)`, `P6(Builder)`（特意交错兵种防止 `S0` 形成横向盾墙或双筑工/双熔炉改地，且各自至少 1–2 口气） | `P0`: `Shieldbearer ×2, Watchtower ×1`；`P1`: `Builder ×2` | 1. 在 `O4` 与 `O7`（切比雪夫距 `3 >= 2`，`O4` 剩 `N4/P4` 两气、`O7` 剩 `N7/P7/O8` 三气绝不自绝）暂放 2 枚<br>2. 点击提交 | `[(W9, Builder)]`（东岛远端无干扰） | Phase 1 落盘 → Phase 3 `P0` 顺位先判围杀，`{O5, O6}` 气归零 **100% 确定性提掉 2 枚敌子**，播错开坍塌演出；空地转为 `P0` 独占领地与势力跃升 → 毕业弹窗 |

> **关键防坑点（第 1–3 关通用）**：
> - `link:1:2` 的中立平台 1（`M4..R9`）左下角为 `M4`，其中 `N4..P7` 为 `h=2` 平坦草地（仅 `Q6-R6` 等东缘有局部栅栏/深水，未触及 `N4..P7`）；第 2/3 关所有棋子与目标格均严格落在 `N4..P7` 内，安全避开栅栏、崖壁与深水。
> - `StartRound = 4` 时，`SimulFlow.CreateTutorial` 须同步推进回合计数至 `4` 并刷新 `EffectSnapshot` / `S0`，使 `PublicRules.LegalRange` 正确开放全图部署。

---

## 三、Core 层设计细节

### 3.1 `SimulTutorialSetup.cs`
- `public sealed record SimulTutorialStone(PlayerId Owner, Coord Coord, PieceType Type);`
- `public sealed record SimulTutorialHand(PlayerId Player, ImmutableArray<(PieceType Type, int Count)> Entries);`
- `public sealed record SimulTutorialRecruitOffer(PlayerId Player, ImmutableArray<PieceType> Candidates);`
- `public sealed record SimulTutorialSetup(...)`：
  - `string MapId`（`"link:1:2"`）
  - `ulong Seed`
  - `ImmutableArray<(PlayerId Player, int Zone)> Seats`
  - `int StartRound`（`>= 1`）
  - `ImmutableArray<PlayerId> StartOrder`
  - `ImmutableArray<SimulTutorialStone> InitialStones`
  - `ImmutableArray<SimulTutorialHand> InitialHands`
  - `ImmutableArray<SimulTutorialRecruitOffer> RecruitOffers`

### 3.2 `HandLedger.SetPredrawnCandidates`
在 `HandLedger.cs` 新增 `internal void SetPredrawnCandidates(PlayerId player, ImmutableArray<PieceType> candidates)`：
- 校验 `state.Phase == TurnPhase.Organize` 且 `state.Turn is not null`；
- 校验 `candidates` 非默认且长度等于 `state.Snapshot!.RevealCount`（或正数）；
- 写入 `state.Turn.Predrawn = candidates`，不消费 `_recruit` 子流。

### 3.3 `SimulFlow.CreateTutorial(MapData map, SimulTutorialSetup setup)`
1. 参数合法性校验（`map` 非空、人数 `2..4`、与 `setup.Seats` 一致、`setup.StartRound >= 1`）。
2. 调用 `GameBoard.Load(map)`（不跳过校验），构建 `SimulFlow` 实例（`SimulOptions.Default`）。
3. 锁定 `setup.Seats`（`Flags.RestoreLocked` + 写各座位 `BirthZone`、`SeedRank`）。
4. 设 `Phase = SimulPhase.InProgress`、`Round = setup.StartRound - 1`（或先摆放 `InitialStones` 再调用一次教学 `StartTutorialRound(setup)`）。
5. 顺序要求：**先**设置各玩家初始手牌（`Hands.SeedHand`），**再**放置 `setup.InitialStones` 到 `Board`，**再**执行 `StartRound(setup.StartOrder)` 使 `Round == setup.StartRound`、`_s0` 与 `_s0Field` 与预置棋子一致，随后对 `setup.RecruitOffers` 覆盖 `Hands.SetPredrawnCandidates(offer.Player, offer.Candidates)`，最后 `Recalculate()` 刷新 `Power`。
6. 若为 `StartRound > 1` 且不需要弹出征召面板的关卡（第 2、3 关），`GameRoot.Tutorial` 启动后直接传 `instant: true` 或跳过征召横幅直入部署准备。

---

## 四、Presentation 层设计细节（`src/Siege.Presentation/Tutorial/`）

### 4.1 状态流转（`TutorialController`）
- **状态机输入 `TutorialProgressInput`**：
  - `int Round`
  - `bool RecruitPanelOpen`
  - `int RecruitPickedCount`
  - `ImmutableArray<Coord> StagedCoords`
  - `bool MySubmitted`
  - `bool ShowPlaying`
  - `bool LastReportSettled`（是否刚结算完本关目标回合）
  - `int LastRoundConflicts`
  - `int LastRoundCapturedStones`
- **第 1 关步骤**：`RecruitPick`（至少选取 1 张盲盒卡且面板已关闭，或选满 `FreePick` 后可继续/提示关闭面板）→ `StageTargets`（已暂放集合 == `{E9, G9}`）→ `SubmitRound`（等待点击提交）→ `WatchShow`（等待结算演出完成）→ `LessonComplete`。
- **第 2 关步骤**：`StageTargets`（已暂放集合 == `{O6}`）→ `SubmitRound` → `WatchShow` → `LessonComplete`。
- **第 3 关步骤**：`StageTargets`（已暂放集合 == `{O4, O7}`）→ `SubmitRound` → `WatchShow` → `Graduated`（展示 3 关通关结业）。
- **软引导拦截方法**：
  - `bool IsCellAllowed(Coord cell)`：处于 `StageTargets` 时只允许点目标格或已暂放的目标格（用于撤回）；在 `RecruitPick` / `SubmitRound` / `WatchShow` 等非落子阶段点击棋盘格时返回 `false` 并更新友好提示。
  - `bool CanSubmitNow(ImmutableArray<Coord> staged)`：仅当处于 `SubmitRound` 且 `staged` 与目标集合一致时允许提交（提前点「提交」或点「不部署」时返回 `false` 并写入反馈提示）。

---

## 五、Godot 层与入口设计细节

### 5.1 场景切换与生命周期
- **从主标题页进入**：点击「新手引导」→ `_titleOpen = false; _hud.HideTitle();` → 直接调用 `StartTutorialLesson(0)`，加载 `MapCatalog.Resolve("link:1:2")` 并建局、切视角至 `FocusCoord`。
- **从实战对局内菜单进入**：弹出 `ConfirmLeave("离开当前对局进入新手引导？", ...)` → 确认后置 `PendingTutorial = true` 并调用 `ReloadCurrentScene()`（与 `GoHome` 完全同构，防止旧局状态或档案在途状态残留）；新场景 `_Ready()` 读到 `PendingTutorial` 后清空静态标志并直接启动第 1 关。
- **从教学内重开 / 选关 / 退出**：
  - 教学内菜单点「新手引导 / 重开教学」：无需二确，直接重启第 1 关；
  - 教学内点「退出引导」或毕业弹窗「返回主标题」：设 `PendingHome = null` 后重载场景回到主标题（或清理教学态进主标题），确保零 RID / 状态残留；
  - 毕业弹窗「开始实战新局」：设 `PendingHome = HomeReturn.Home(NewGameChoice.Default, NewMapSeed())` 并重载直接进入选图页。

### 5.2 3D 高亮与 HUD 风格
- **`BoardView.Tutorial.cs`**：使用 `ImmediateMesh` 或低面数 `ArrayMesh` 在每个目标格 `CenterOf(c)` 顶部 `+0.024f` 绘制双层暖金色圆环/方框脉冲指示器，随 `_Process(delta)` 呼吸缩放与明暗脉冲；所有资源挂于 `_tutorialRoot` 节点下并在 `ClearTutorialTargets` / `_ExitTree` 释放。
- **`Hud.Tutorial.cs`**：复用 `Ui.Panel(PanelTier.Primary / Secondary)`、`Ui.Heading`、`Ui.Action` / `Ui.Primary`，位于顶部中央行动条下方偏右侧空白区（不挡左侧手牌/势力卡与右侧排名/行动区），宽度约 `460px`；结业弹窗居中展示（`PanelTier.Primary` + 黄铜标题匾额）。
- **CLI 支持**：
  - `--tutorial-check`：无头跑通第 1–3 关（每步校验步骤流转、目标格、盲盒选取、第 2 关 `Conflicts == 1 && DiceRolled == 0`、第 3 关 `Captured >= 2` 与毕业状态），打印 `[tutorial-check]` 汇总并 `QuitChecked(0)`。
  - `--shot-tutorial=1|2|3`：配 `--screenshot=<绝对路径>` 进入指定教学关卡并摆好目标格高亮供截图验收。
