# 紧凑地图重设计与取消大小图两档 — 实施计划（implement.md）

> 前置条件：负责人确认 [prd.md](./prd.md) 的 **D1–D5 裁决**后，执行 `python ./.trellis/scripts/task.py start 12-12-compact-map-redesign` 进入 Phase 2。
> 原则：先红后绿、每段结束独立构建与测试、新守门测试做变异验证并刷新 mtime。

---

## 阶段 1：Core 紧凑浮空岛生成器与静态校验（含千种实测钉值）

- [ ] **1.1 清理与调整 `LinkMapGenerator` 核心几何**
  - 按 D1 / D2 裁决更新 `IslandSize(players)`、`SeatSide = 6`、`EdgeGap = 1`、`PlateGap = 2`、`PlateMinSide = 6`、`PlateMaxSide = 7`、`NeutralPlateCount`、`SeatGap`（2p/3p/4p）。
  - 删除 `Large*`、`TierGeometry`、`PlaceLargePlates`、`ScatterPlate`、`LibertyGraph` 与 `LinkMapGenerator.Sites.cs`。
  - 调整 `DrawRiver`（适配 `PlateGap = 2` 走廊的 `Cliff` 限制与 `RiverReach`）。
- [ ] **1.2 收紧岸线、内陆要素与自然地貌**
  - 更新 `LinkMapGenerator.Coast.cs`（切角 `1–3`、海湾深 `1–2` / 长 `2–5`、`ReservedShore = 2`、湖泊 `2–5`、岩区 `2–4`、非可落子目标 `18–22%` / 上限 `28%`）。
  - 更新 `LinkMapGenerator.Landscape.cs`（`elevScale = 5`、`bioScale = 6`、`maxRoadCells` 按人数 `48/64/80`，移除 `tier == MapTier.Large` 分支）。
- [ ] **1.3 更新 `LinkMapId` / `MapRandom` / `MapValidator`**
  - `LinkMapId.cs` 按 D3 裁决收紧为三段格式（明确拒绝 `:l`）。
  - `MapRandom.cs` 删除 `ForLinkRelicSites` 与 `TierDomain`。
  - `MapValidator.cs` 合并为单档预算表与清单规则，并把 `MinPlayable / MaxPlayable` 暂设宽带用于扫描。
- [ ] **1.4 千种扫描与精准钉值**
  - 运行种子 `0–1000 × 2/3/4 人`（共 3,003 张图）统计：生成成功率（要求 100%）、耗时、陆地格数最小/中位/最大、重抽次数。
  - 按实测极值 `×0.95`（向下取整到十）/ `×1.05`（向上取整到十）钉入 `MapValidator` 区间。
- [ ] **阶段 1 门禁**：`dotnet build src/Siege.Core/Siege.Core.csproj` 零警告；千种生成测试全通过。

---

## 阶段 2：退场大图档（Core + Sim）与测试/基线更新

- [ ] **2.1 Core 退场大图机制**
  - 删除 `FlagRules.cs`、`LargeMapFocus.cs`。
  - 更新 `FlagPlanting.cs`、`PrototypeZoneAssignment.cs`、`MatchOptions.cs`（D4）、`RelicSpawner.cs`、`HeuristicTurnController.cs`、`ExpertLookahead.cs`。
  - 在 `MapFile.cs`、`MatchFlow.Persistence.cs` 中添加/保留对旧大图地图/存档的明确拒绝报错。
- [ ] **2.2 Sim 适配与拒绝旧大图日志**
  - 更新 `Program.cs`、`PlayCommand.cs`、`MatchSession.cs`、`MatchLog.cs`、`RunConfig.cs`，删除/精简 `SeatedMap.cs`。
- [ ] **2.3 更新单元测试与历史拒绝守门（先红后绿 + 变异验证）**
  - 删除 11 份大图专属测试文件。
  - 更新 `浮空岛布局Tests`、`岛形Tests`、`链接档地图标识与确定性Tests`、`物化状态校验Tests`、`建局与插旗Tests` 等，并新增 `:l` / 旧大图存档 / 旧大图地图拒绝守门测试（记录变异验证）。
  - 重钉 `decisions-link1-*.txt`（5 份）与相关黄金哈希，记录 `rebaseline.txt`。
- [ ] **阶段 2 门禁**：
  ```powershell
  dotnet build siege.sln -c Release
  dotnet test tests/Siege.Core.Tests/Siege.Core.Tests.csproj --filter "Category!=Slow&Category!=Perf"
  ```
  全绿且零警告。

---

## 阶段 3：Presentation + Godot UI / 镜头 / 自检重构

- [ ] **3.1 Presentation 去两档与文案更新**
  - 删除 `FlagPickModel.cs`。
  - 更新 `MapSelectModel.cs`、`NewGameChoice.cs`、`HomeReturn.cs`、`HomePanelText.cs`、`Labels.cs`、`SettingsText.cs`（兼容忽略 `settings.cfg` 中的旧 `tier`）、`SettingsPage.cs`、`DefaultBoardView.cs`。
  - 更新 Presentation 相关测试（`选图视图模型Tests`、`首页布局Tests`、`新局面板玩法Tests`、`记住上次新局选择Tests`、`回到首页与再来一局Tests`、`带入面板返回首页Tests`）。
- [ ] **3.2 Godot 选图页、渲染与相机适配**
  - `Hud.MapSelect.cs` / `GameRoot.MapSelect.cs` / `GameRoot.cs` / `GameRoot.Menu.cs`：移除尺寸按钮行与缩略选点插旗逻辑，按 D5 调整右侧预览；更新 `--map-select --auto-demo` 与 `--home-check` 自检流程。
  - `BoardView.cs`：移除 `_streaming` 大图流式分块逻辑；`BoardCamera` 核对 `28×18` / `29×25` / `29×29` 一屏完整取景与边界夹取。
- [ ] **阶段 3 门禁**：
  - `dotnet build src/godot/Siege.Godot.csproj`（Debug）与 `dotnet build siege.sln` 零警告。
  - Godot 无头全套自检（`$G --headless --path src/godot ...`）全部退出码 0：
    - `-- --auto-demo`（2p / 4p）
    - `-- --auto-demo --pick-check --seed=5`
    - `-- --map-select --auto-demo`
    - `-- --auto-demo --rounds=0 --seed=5`
    - `-- --simul --auto-demo --rounds=6 --seed=1`

---

## 阶段 4：全量验收、Sim 冒烟与规格/文档收口

- [ ] **4.1 Sim 节奏冒烟验证（每配置 ≤ 20 局）**
  - 分别跑 2p 与 4p 经典（`run --count 10`）及新玩法（`simul`）冒烟，统计中位回合数、占满/Pass 终局比、单局耗时，确认符合 15–22 回合紧凑体验。
- [ ] **4.2 全量测试与 OpenSpec 同步**
  - 更新受影响的 `openspec/specs/*/spec.md`，运行 `openspec validate --specs --strict`。
  - 运行全量 `dotnet test siege.sln`（含 Slow 测试）。
  - 视需求更新 `2026-09-10-siege-core-gameplay-design-v1.md` / `HANDOFF.md` / `RELEASES.md`（发版另按流程走）。
- [ ] **4.3 规范更新与收尾**
  - 执行 Phase 3.3 Spec 检查与 Phase 3.4 分批提交计划确认。
