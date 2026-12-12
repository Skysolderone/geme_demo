# 紧凑地图重设计与取消大小图两档

> 状态：已完成并验证（D1–D5 全按推荐实施，构建、测试、千种扫描、Godot 无头自检与 Sim 冒烟全部完成）
> 创建日期：2026-12-12

## 1. 背景与问题

原《围杀 Siege》存在小图过空（`45×33`/`45×45`、`1,120–1,700` 格）与大图（`MapTier.Large`，`150×150` 自由插旗 + `RelicSites` + `LargeMapFocus` + 缩略选点 UI）两套分裂体系，导致 1v1 与 4 人局战线过长、无法一屏看全且双端维护成本高。

## 2. 实施定案（D1–D5 全部落实）

- **D1（1v1 2 人）**：外接矩形 `24×14`（画布 `28×18`，`Margin=2`）、东西镜像 `6×6` 出生座位（`SeatGap=10`）、1 块中央 `6×6` 中立平台、1 条河 2 座桥。
- **D2（3 人 / 4 人）**：
  - 3 人：外接矩形 `25×21`（画布 `29×25`），SW/SE/N 3 个 `6×6` 出生座位（`SeatGap=7`），1–2 块 `6×6` 中立平台，1–2 条河。
  - 4 人：外接矩形 `25×25`（画布 `29×29`），四角 4 个 `6×6` 出生座位（`SeatGap=11`），2–3 块 `6×6`–`7×7` 中立平台，2 条河。
- **D3（兼容与显式拒绝）**：
  - 规范标识为三段 `link:<种子>:<人数>`；`:s` 兼容归一为三段。
  - `:l` 标识、含 `Tier=Large` 或非空 `RelicSites` 的地图文件、含 `MapTier=Large` 或非空 `FlagCell` 的存档、含 `MapTier=Large`/`Flags`/`RelicSites` 的对局日志首部均显式抛出 `FormatException`。
  - `user://settings.cfg` 对历史 `last_tier`/`tier` 静默忽略且不再写出。
- **D4（大回合上限）**：`MatchOptions.DefaultRoundCap` 统一为 `100`。
- **D5（选图界面）**：移除尺寸选择器与大图缩略图插旗 UI（删除 `FlagPickModel.cs`、`MapThumbnail.cs`、`LargeMapFocus.cs`、`FlagRules.cs`、`LinkMapGenerator.Sites.cs`），恢复 3D 浮空岛占位实时全览。

## 3. 校验区间与关键修复

- 依据 `0..1000` 全量种子实测 `LandCount`（2 人 `249–299`、3 人 `398–470`、4 人 `497–564`）按 `floor10(min*0.95)..ceil10(max*1.05)` 重钉 `MapValidator` 区间：
  - 2 人：`230–320`
  - 3 人：`370–500`
  - 4 人：`470–600`
- 修复 `LinkMapGenerator.cs` 两处紧凑地图边界缺陷：
  1. `Free(Coord c)` 排除 `!layout.InPlate(c) && !lakes.Contains(c) && !rockClusters.Contains(c)`，防止岛缘点缀与切角后露出的平台角/湖泊/岩区重叠。
  2. `Bank(Coord c)` 排除 `!river.Contains(c)` 且 `apart` 回退过滤 `twoBanks`，保证每条低地河桥均连接 `>= 2` 格非桥陆地气边。

## 4. 验收结果

- **千种确定性扫描（`SIEGE_SLOW=1`，`紧凑浮空岛全量种子0到1000均通过校验`）**：`2 / 3 / 4` 人 × `0..1000` 种子共 3,003 张地图 `0` 失败、全部通过 `MapValidator.Validate` 且全部低地河桥具备 `>= 2` 非桥陆地气边。
- **变异验证**：对 `:l` 后缀、旧大图 `RelicSites`、`MatchFlow.Restore` `MapTier/FlagCell`、`SeatedMap.Of` 四处拒绝路径完成破坏性变异与还原测试，均在预期断言失败、还原后 `36/36` 全绿。
- **AI 决策基线与黄金哈希**：按新紧凑地图重录 15 份 `decisions-link1-*.txt` 与 8 个黄金哈希并记录于 [rebaseline.txt](file:///e:/wws/geme_demo/.trellis/tasks/12-12-compact-map-redesign/rebaseline.txt)，重钉套件 `162/162` 通过。
- **全量构建与测试**：
  - `dotnet build siege.sln -c Debug` / `Release` / `src/godot/Siege.Godot.csproj -c Debug` 均 0 警告 0 错误。
  - `dotnet test tests/Siege.Core.Tests/Siege.Core.Tests.csproj -c Release --filter "Category!=Slow&Category!=Perf"`：`2332` 通过、`1` 跳过；仅余 4 条失败均属工作区既有的未提交 `simul-unit-redesign` WIP（`新地表判断唯一Tests`、`落下与地形改造Tests`×2、`总势力Tests`）。
- **Godot 无头自检**：6 条命令（`--auto-demo`、`--map=link:1:2`、`--pick-check --seed=5`、`--map-select --auto-demo`、`--simul --map=link:1:4`、`--simul --map=link:1:2`）全部退出码 `0`。
- **Sim 冒烟与 OpenSpec**：
  - `Siege.Sim run --count 10 --map link:1:2 --map-per-match`：10/10 完局（`LastBattlefieldSettled`），总大回合 545（均 54.5）。
  - `Siege.Sim run --count 10 --map link:1:4 --map-per-match`：10/10 完局（`LastBattlefieldSettled`），总大回合 622（均 62.2）。
  - `Siege.Sim simul`（2 人 `link:1:2` 与 4 人 `link:1:4`，`--seed 1 --rounds 0`）：均正常终局（4 人局于 `RoundCap` 第 100 回合结算），退出码 0。
  - `openspec validate --specs --strict`：`35 passed, 0 failed`。
