# C3 调研：新玩法段 C 的 Godot 接线（带入面板、清算面板、写回、关窗、自检）

调研对象：worktree `E:\wws\geme_demo-simul-c`（分支 simul-c，C1 3eedce94、C2 de009e72）。本文件只写调研与方案，未改任何源代码。

---

## 0. 现状要点（读代码所得）

### 0.1 经典模式的带入带出接线（`GameRoot.Carry.cs`、`Hud.Carry.cs`、`MatchSession.cs`）

| 环节 | 位置 | 做法 |
|---|---|---|
| 启动选项 | `GameRoot.Carry.ReadCarryArgs`（GameRoot.cs:220 调用） | `--profile=` / `--no-carry` / `--carry-preview=supply\|settlement`。自动化模式（`Unattended || RevealPreviewing`）不构造档案存取；否则 `_carryStore = new RelicProfileStore(path ?? DefaultPath(), 墙钟)`。 |
| 带入面板入口 | `BeginSupply(map)`：GameRoot.cs:424（`--map=` 直接开局）与 GameRoot.MapSelect.cs:475（新局面板「开始」） | 两处都有 `if (!_simulMode)`，**新玩法现在完全跳过带入面板**。 |
| 面板阶段 | `BeginSupply` | `Load()` → 提示进 `_supplyNotices`；版本更新则只读、只剩「开始（不带入）」；`RelicPoints.Supports(人数)` 不支持则关闭；`SettleAbandoned()` 处理上一局残留，并写"上一局中途退出：保险件…已归还"提示。面板数据为 `SupplyPanelData(Notices, Current, Picker, Feedback, CarryAllowed, Preview)`。 |
| 面板操作 | `ConnectCarry` | 兑换 `TryExchange`、加件、移除、勾保险都经 `CarryPicker`（Presentation），合法性来自 Core 的 `RelicLoadout.RefusalAgainst`。 |
| 开局 | `FinishSupply(mine)` | 用 `MatchSession.Create(..., carryInOut: true, carry: mine)` 重建对局（AI 带入在里面调 `RelicCarryAi.ForHumanMatch`）→ `_session.BeginCarry(store, $"{_matchSeed:X16}-{Stopwatch.GetTimestamp():X}")`（内部即 `store.Begin`）→ `AutoAcceptQuit = false`。**空清单也调 Begin**（只要带入带出开启），终局才能经 `Settle` 写回。 |
| 结算 | `MatchSession.Resign` / `SettleCarryIfDue` + `GameRoot.CheckCarrySettlement` / `ShowCarrySettlement` | 弃赛、出局立即 `Settle`（`EarlySettlementFor`）；终局 `SettleCarried().Of(Me)`。写完 `AutoAcceptQuit = true`，弹 `Hud.ShowSettlement(headline, lines, detail)`（居中偏上，标题固定为"带出结算"）。 |
| 关窗 | `OnCarryNotification`（GameRoot.cs:2178 的 `_Notification` 调用） | 只看经典 `_session`：有带入（`MyCarry.Count > 0`）、未结算、未终局时用 `Hud.ShowConfirm` 提示"退出将丢失带入的非保险信物；弃赛可带回保险件并带出一半补给点"；否则直接退出。**确认退出时不调 `SettleAbandoned`**，残留的在途记录留到下次 `BeginSupply` 处理。 |
| 截图预览 | `--carry-preview=supply\|settlement` | 用内存里的示例档案 / 示例结算挂面板，不碰档案文件。 |

### 0.2 新玩法现有接线（`GameRoot.Simul.cs`、`SimulSession.cs`、`Hud.Simul*.cs`）

- 流程：新局面板选「新玩法」→ `StartMatch` 建未插旗的经典预览会话（显示座位）→ 点出生座位 → `StartSimul(zone)` → `SimulSession.Start(map, seed, zone)` → `SimulFlow.Create(map, seed, players)`，**不传 `SimulOptions`**。
- 每帧 `DriveSimul`：演出中不推进；`_simul.IsOver` 时直接 return（探针另走 `FinishSimulProbe`）。
- 终局面板：`Hud.RefreshSimulCenter` 里 `Result != null && !deferResult` 时由 `BuildSimulResult` 显示原因、胜者和名次（中央面板 `CenterBox`）。
- 认输：`_hud.SimulResignPressed → s.Resign()`，**没有二次确认**。认输后对局由 AI 继续；只有参赛者不超过 1 人时才直接终局（SimulFlow.Resign）。
- 关窗：`OnCarryNotification` 读的是经典预览 `_session`，它的 `CarryStore` 为 null，所以新玩法关窗直接退出。
- 信物面板 `SimulRelicPanel.Build` 的名字是 `#id 种类`，没有"带入"标记（C1 已在 `SimulHeldRelic` 上加了 `Carried` / `Insured`，界面还没用上）。

### 0.3 档案隔离的现有隐患（必须在 C3 修）

`Unattended`（GameRoot.cs:2045）= `_autoDemo || _pickCheck || _screenshotFrame >= 0 || _shotPending`，不含 `_simulCheck`；而且 `ReadCarryArgs` 在 `ReadSimulArgs` 之前调用。结果是 **`--simul-check` 现在就在缺省路径 `%APPDATA%\Siege\profile.json` 上构造了 `_carryStore`**，只是新玩法跳过了 `BeginSupply` 才没读写。C3 一接上带入，自检就会读写用户的真实档案（`Load()` 本身在新建、迁移、损坏重置时都会写）。

### 0.4 C1 / C2 的 Core 接口（Godot 直接用，不必改 Core）

- `SimulOptions.CarryIn`；`RelicCarryAi.ForHumanMatch(seed, players, me, loadout)`：本机空清单时返回空字典，AI 也不带入；`carry-ai` 是独立子流，不影响其他随机。
- `SimulFlow.Endgame`（`SimulEndgameSession`）：`Step`、`Pending`、`Pool`、`Remaining`、`Report`、`Refusal(p, ids)`、`Submit(p, ids)`、`View()`。
  - 只有保留这一步可以交 `null`（表示沿用当前安全槽）；带出和挑选要交数组，可以是空数组。
- `SimulEndgameAi.Advance(session, aiPlayers)`：把 AI 的选择一路交完，停在轮到本机的那一项（返回它），完成时返回 null。
- `SimulEndgamePending(Player, Step, Limit, Candidates, Default)`：保留的 `Default` 是当前安全槽；带出和挑选的 `Default` 为空。带出的 `Limit = min(5, 持有数)`，挑选的 `Limit = min(额度, 剩余)`，所以可能为 0。
- `SimulEndgameReport.Of(p)` / `ProfileSettlementFor(p)`：`Gains` 对胜者是带出 + 挑选，对败者是保留；`SimulCarry.WriteBack(store, matchId, report, me)` 内部调 `Settle`，同一局再调返回 false。
- 认输者的保留件是"认输时的安全槽"与"清算时仍持有"的交集（`SimulEndgame.DefaultRetain`），要到清算完成才确定。
- `SimulEndgameView`、`SimulEndgamePending`、`SimulEndgameInput`、`SimulEndgameSeat` 都是 public record，`SimulEndgame.Settle` 是 public 纯函数。截图预览可以手工造视图和报告，**不需要把 `SimulEndgameSession` 的 internal 构造函数公开**。

---

## 1. 带入面板在新玩法下的复用

### 1.1 入口与时机

- **面板时机**（建议默认，见 N1）：新局面板选「新玩法」点「开始」之后、选座之前，与经典"插旗之前"同位。
  - `StartMatch` 与 `_Ready` 两处的 `if (!_simulMode) BeginSupply(...)` 改为 `BeginSupply(map, simul: _simulMode)`。
  - 背景仍是未插旗的预览会话，面板关闭后进入现有的选座画面。
- **Begin 的时机**：在**点座位开局**（`StartSimul`）时调，不在面板点「开始」时调。
  - 理由：`CarryIn` 必须在 `SimulFlow.Create` 时给出，而对局到点座位才建立。面板「开始」只把清单存进 `_simulCarry`，不写档案。
  - 选座期间关窗不扣库存，也不算中途退出。
- **空清单也调 Begin**（与经典一致）：本机不带入，也能在终局带出地图信物、挑奖池。只有调过 Begin、留下在途记录，`Settle` 才写得进去。
- **对局标识**：`$"simul-{_matchSeed:X16}-{Stopwatch.GetTimestamp():X}"`，沿用经典的"种子 + 计时器读数"，加 `simul-` 前缀便于在档案里区分；不参与任何对局随机。

### 1.2 开局接线

- `SimulSession.Start(map, seed, zone, RelicLoadout? carry = null, int drawAll = 0, int? roundCap = null)`：
  - `carry`（有人值守、档案开启时）：用 `RelicCarryAi.ForHumanMatch(new GameSeed(seed), players, me, carry)` 生成全员带入；`carry` 为 null 表示带入带出关闭。
  - `drawAll`（只给探针 `--simul-carry=K` 用）：全员（本机也算 AI）按 `RelicCarryAi.Draw(seed, 全体, K)` 带入，不走 `ForHumanMatch`、不读写档案；与 `carry` 互斥。
  - `roundCap`（只给 `--simul-finish` 与 `--simul-check` 用）：写进 `SimulOptions.RoundCap`；null 即缺省。
  - 三个参数都不给时 `CarryIn` 为空、`RoundCap` 缺省，与现在逐步相同。
  - 经 `SimulOptions { CarryIn = ..., RoundCap = ... }` 建局，再 `PlantPrototype`。
- 随后 `SimulSession.BeginCarry(store, matchId)`：调 `store.Begin(matchId, carry)`，记下 `CarryStore` / `MatchId`，然后设 `AutoAcceptQuit = false`。
- 开局打一行 `[simul] 开局带入 …；库存 …`，格式同经典。

### 1.3 面板内容：哪些照旧、哪些改

| 部分 | 新玩法 |
|---|---|
| 档案提示（新建 / 迁移 / 损坏 / 版本更新 / 上一局中途退出） | 照旧（共用 `BeginSupply` 的 Load + SettleAbandoned）。 |
| 库存、带入 1 件、已选清单、勾保险、移除、Core 给的不合规原因 | 照旧（`CarryPicker`）。 |
| 兑换（普通件 8 点） | **照旧可用**（M3）；补给点只从经典模式来。 |
| `RelicPoints.Supports(人数)` 检查 | 新玩法跳过（M3，没有补给点）。人数本来就是 2–4，实际不会触发，但不该依赖经典的点数表。 |
| 规则说明段 | **改成新玩法文案**。经典段里的"部署时挂到新落的单位上才生效""按名次带出补给点"对新玩法是错的。拟稿（放 `SimulTexts.SupplyRules`）："每局至多带入 5 件，其中至多 2 件勾为保险。开局时保险件放进安全槽 1、2，其余依次放进槽 3–5，第 1 回合起生效，不会因失地被移除。终局时，胜者从持有的信物里带出至多 5 件，并按名次挑选公共奖池（第一名 3 件、第二名 2 件）；败者保留至多 2 件，其余进入公共奖池；认输者按认输时的安全槽保留；中途退出只归还带入时勾了保险的件。新玩法不发补给点，普通信物可用经典模式攒下的补给点兑换。" |
| 「开始」按钮 | 文案照旧（"开始（不带入）" / "开始（带入 N 件）"）。按下后进入选座，不建局。 |

**共享类增量（保证经典输出不变）**：

- `SupplyPanelData` 末尾加一个可选参数 `string? Rules = null`，`ShowSupply` 在它为 null 时用原经典文案（原字符串原样保留）。经典调用点不传，面板逐字不变。
- `BeginSupply(MapData map, bool simul = false)`：`simul` 时跳过 `RelicPoints.Supports`，`SupplyPanelData` 带上新玩法文案。
- `FinishSupply`：开头加 `if (_simulMode) { FinishSimulSupply(mine); return; }`，经典分支一行不动。`FinishSimulSupply` 的做法：
  1. 不合规时同样刷原因；
  2. 合规时把清单存进 `_simulCarry`；
  3. 版本更新时 `_simulCarry = null`，本局关闭；
  4. 清空 `_supplyMap` / `_supplyData`，`HideSupply`，`_dirty = true`。
  - 不重建会话，也不插旗。
- 面板按钮的 lambda 抽成具名方法（如 `OnSupplyAdd(kind)`），HUD 事件和 `--simul-check` 走同一入口；行为不变。

### 1.4 AI 带入

沿用 `RelicCarryAi.ForHumanMatch`（M2）：件数等于本机带入件数；本机不带入时 AI 也不带入；只抽普通四种，稀有（军旗）不进 AI 带入。带入带出关闭（`--no-carry`、自动化、版本更新）时不调用，`CarryIn` 为空，与 C3 之前的对局逐步相同。

---

## 2. 终局后的保留、带出、挑选面板

### 2.1 推进逻辑（`GameRoot.Simul` 的 `DriveSimul`）

`_simul.IsOver` 分支（原来直接 return）改为 `DriveSimulEndgame()`。

- 演出播完之后（`DriveSimul` 开头已经挡住了 `ShowPlaying`）才推进。
- `SimulSession.AdvanceEndgame()` 调 `SimulEndgameAi.Advance(flow.Endgame, 除本机外的全体)`，把返回值记为 `EndgamePending`（轮到本机的那一项，或 null 表示已完成）。
  - 调用时机：进入清算时一次，**本机每次 Submit 之后再一次**。
  - 例如本机是第二名胜者时：本机带出 → AI 第一名挑选 → 轮到本机挑选。
- 本机的步数可能是 0、1、2：
  - 认输者 0 步；
  - 正常判负者 1 步（保留）；
  - 胜者 2 步（带出、挑选）。
- **候选为空自动跳过**：本项 `Candidates` 为空，或 `Limit` 为 0（持有 0 件、奖池已空）时，不弹面板，直接代交（保留交 null，带出和挑选交空数组），总结里写一行"没有可选的信物"。
- 完成（`Report` 出现）的那一刻**立即写回**（见 §3），再显示总结。
- 无人值守探针：本机也算 AI，`Advance(全体)` 一次走完。

### 2.2 选件状态与视图模型（Presentation，新文件 `Hud/SimulEndgamePanel.cs`）

- `SimulEndgamePicker`：当前项的已选编号集合。
  - `Reset(pending, preselect)` 按 N3 的预选规则初始化；
  - `Toggle(id)`：取消总是可以；已满时不能再加；
  - `Selected` 按点选先后保存，挑选时它就是"意愿顺序"。
- `SimulEndgamePanel.Build(SimulEndgameView view, SimulEndgamePending? mine, SimulEndgamePicker picker, PlayerId me)` 返回 `SimulEndgamePanelView`，所有文字已排好：
  - 标题、说明；
  - 每件候选一行：名字、所在位置、带入 / 保险标记、是否已选、能否点；
  - 计数 "已选 k / 上限"；
  - 主按钮文案与是否可点；
  - 保留这一步另有"沿用安全槽"按钮；
  - 奖池名单行。
- 引擎层只摆放、转发点击。这与 `SimulRelicPanel` / `CarryPicker` 的分工相同，可以在 Siege.Core.Tests 里快测（已有先例：`PieceRelics/带入面板选件Tests.cs`、`Simul/信物插槽面板Tests.cs`）。
- 提交走 `SimulSession.SubmitEndgame()`：`flow.Endgame.Submit(Me, picker.Selected)` 包在现有的 `Guard` 里，被拒原因（`SiegeRuleException`）进 `Notice`，状态不变。

### 2.3 布局草案（复用中央面板，`Hud.Simul.RefreshSimulCenter`）

- 中央面板在终局时的内容为（`--simul-endgame-preview` 例外：没有 `SimulResult`，只画清算段，见 §5.4）：终局段（原 `BuildSimulResult` 原样：原因、胜者、名次）+ 分隔线 + 清算段。名次与清算放同一面板（常规做法，直接定）：少一次点击，选保留或带出时名次就在眼前，名次段原样复用、不加新状态。
- 清算段按当前状态取下列四种之一。

**（a）保留（本机是正常终局的败者）**

```
信物丢弃：选至多 2 件保留，其余进入公共奖池
不调整即保留当前安全槽里的件：#3 战鼓、#5 号令
[✓ #3 战鼓 · 带入·保 · 安全槽 1]
[✓ #5 号令 · 安全槽 2]
[  #6 望台 · 槽 3]
[  #9 百变 · 列表]
已选 2 / 2
[确认保留]  [沿用安全槽]
```

**（b）带出（本机是胜者）**

```
胜者带出：选至多 5 件带入档案，没选的件消失（不进奖池）
（同样的候选行，预选见 N3）
已选 4 / 5
[确认带出]
```

**（c）挑选（本机是胜者，轮到本机时）**

```
公共奖池挑选：第 2 名可选 2 件（第一名已选走 #2 军旗、#7 号令、#8 战鼓）
（候选行 = Remaining）
已选 2 / 2
[确认挑选]
```

**（d）等待**：本机已交、AI 还在交。实际上 `Advance` 是同步一路交完的，这个状态只存在一帧，不单独做界面。

- 行按钮复用 `Ui.Toggle`，与信物插槽面板列表行的风格一致。
- 名字文字复用 `SimulTexts.RelicName`；位置复用 `SimulTexts.SlotName` 的口径：安全槽 1、2，槽 3–5，临时槽 n，列表。
- 带入标记写成"带入"或"带入·保"。
- 行数多时（持有件数加临时槽可能超过 10 行）中央面板改用 `ScrollContainer` 包住候选区，高度封顶约 560 px。
- **清算期间关闭其他中央面板**：征召面板和手牌面板本来就随终局失效；信物插槽面板仍可按 R 打开看各家配置（只读），关掉后回到清算段。
- 行动面板在终局时只列座位（现状），不另加按钮；清算操作全部在中央面板里。

### 2.4 可复用的现有控件

| 现有 | 用法 |
|---|---|
| `BuildSimulResult` | 终局段原样复用，清算段接在它下面。 |
| `CenterBox` / `_centerBody` | 清算面板的容器，与终局面板同一个。 |
| `Ui.Toggle` / `Ui.Action` / `Ui.Primary` | 候选行与按钮。 |
| `SimulTexts.RelicName` / `SlotName` / `LoadoutSummary` | 名字、位置、座位行摘要。 |
| `CarryTexts.Stock` / `CarryTexts.Relic` | 总结里的"结算后库存"。 |
| `Hud.ShowConfirm` | 认输确认（N5）与关窗提示（新文案）。 |
| `Hud.ShowSettlement` | **不复用**：它的标题固定为"带出结算"，只有一行文字，承载不了每人的保留、入池、带出、挑选；而且它是独立面板，与中央面板会叠在一起。 |

---

## 3. 结算总结与写回

### 3.1 写回时机

`Report` 出现的那一刻（`AdvanceEndgame` 返回 null 且首次看到 `Step == Done`）：

1. 如果 `CarryStore` 不为 null：调 `SimulCarry.WriteBack(store, matchId, report, Me)`，结果（true / false）记进 `CarryWritten`。
2. `AutoAcceptQuit = true`，此后关窗不再提示。
3. 打 `[simul] 清算 …` 行（格式与 Sim 的 `WriteEndgame` 相同），再加一行 `[simul] 写回档案：+… → 库存 …`。
4. 最后才刷出总结。

总结显示的是写回之后的库存，所以在总结界面关窗不会丢东西。

### 3.2 总结内容（清算段的第四种状态）

```
信物清算完成
你：胜者第 2 名 · 带出 #4 战鼓、#11 望台 · 挑选 #6 望台、#9 百变 · 没带出而消失 —
银方(P1)：胜者第 1 名 · 带出 … · 挑选 …
赤方(P2)：败者 · 保留 … · 入池 …
青方(P3)：认输 · 按认输时的安全槽保留 … · 入池 …
公共奖池 6 件：…；被挑走 5 件，剩下消失：#12 号令
写入档案：库存 +4（战鼓、望台 ×2、百变）→ 结算后：<CarryTexts.Stock>
[收起]
```

- 每人一行。§12 清算结果全部公开，与经典终局列"每件信物的去向"同一口径。
- 档案行有五种情形：
  - 已写入：上面的写法；
  - 带入带出关闭："本局未开启带入带出，不写档案"；
  - 版本更新："档案来自更新的版本，本局不写回"；
  - `Settle` 返回 false："档案没有本局的在途记录（可能已按中途退出结算），未写入"；
  - 预览："预览：示例清算，不读写任何档案"。
- 「收起」只隐藏中央面板（`SimulSession.EndgameDismissed`）。文案和 `SimulTexts` 新条目全部走 Presentation，可快测。

---

## 4. 中途退出提示

### 4.1 经典做法（照抄的部分）

- 开局 Begin 之后 `AutoAcceptQuit = false`，关窗进 `_Notification` → `OnCarryNotification` → 用 `ShowConfirm` 确认后 `Quit`。
- 确认退出**不当场结算**：在途记录留在档案里，下次进带入面板时由 `SettleAbandoned` 处理，只回带入时勾了保险的件，并显示提示。
- 进程被杀时也走这条路。

### 4.2 新玩法接法

`OnCarryNotification` 里，新玩法分支放在现有守卫 `if (what != NotificationWMCloseRequest || GetTree().AutoAcceptQuit) return;` **之后**、经典判断之前（`_Notification` 会收到鼠标进出窗口等所有通知，分支放在守卫前面会在任意通知上退出或弹框）。经典分支不动：

```
if (what != NotificationWMCloseRequest || GetTree().AutoAcceptQuit) return;   // 现有守卫，原样
if (_simul is not null && _simul.CarryStore is not null)
{
    if (_simul.CarryWritten is null) → ShowConfirm(SimulTexts.QuitWarning(...), "确认退出", Quit)
    else → Quit
    return;
}
// 以下为经典原有判断，不动
```

`AutoAcceptQuit` 只在 Begin 之后置 false、写回之后置 true，所以新玩法分支实际只在"已 Begin、未写回"时进入。

- **提示条件**：从 Begin 到写回之前一律提示，包括带入 0 件的情形和终局后三步面板期间。理由是新玩法即使不带入，也可能在终局带出地图信物、挑选奖池，中途退出会把这些一起丢掉。
- **文案三种**（经典提示里"弃赛带出一半补给点"不适用，不沿用）：
  - 对局中："现在退出按中途退出处理：只归还带入时勾了保险的 N 件（…），其余带入件和局内取得的信物都不计。确认退出？"
  - 已认输、对局未结束："你已认输，要等对局结束才按认输时的安全槽结算；现在退出按中途退出处理，只归还带入时勾了保险的 N 件。确认退出？"
  - 清算未完成："信物清算还没完成；现在退出按中途退出处理，只归还带入时勾了保险的 N 件。确认退出？"
- 确认后直接 `Quit`，在途记录留到下次 `BeginSupply`。两种玩法共用一份档案，`BeginSupply` 总会先做 `SettleAbandoned`。这满足"对局开始后、清算完成前退出 → SettleAbandoned"，也满足 M6。
- 选座之前（还没 Begin）关窗直接退出，没有扣任何库存。

---

## 5. 自检方案

### 5.1 档案隔离（硬约束）

- `--simul-check` **必须显式给 `--profile=<路径>`**，否则不构造档案存取，带入带出关闭，与现在的行为一致。
- 解析出的路径等于 `RelicProfileStore.DefaultPath()` 时报错退出，退出码 1。
- 做法：`ReadCarryArgs` 记下 `_carryProfileGiven`；`CheckSimulArgs` 里 `_simulCheck && !_carryProfileGiven` 时置 `_carryStore = null`，落到缺省路径则抛 `FormatException`。
- 自检用的档案放 C 盘 scratchpad：`C:\Users\DELL\AppData\Local\Temp\claude\68c61b2d4b0b9cdb\a27e9f62-225c-4b6d-9cc8-07f2967d8f92\scratchpad\simul-c\profile.json`。跑之前删掉，让 `Load()` 新建档案（赠送 3 件普通：战鼓、号令、望台）。
- `--simul --auto-demo` 探针与截图都是无人值守，保持不构造档案存取；探针的带入用新开关 `--simul-carry=K`，全员按 `RelicCarryAi.Draw` 生成，不读写档案（同 M8 的 Sim `--carry`）。
- 核对档案时另建一个 `RelicProfileStore` 实例读同一路径。文件已存在时 `Load()` 不写盘。

### 5.2 `--simul` 探针（无人值守）增补

- 新开关 `--simul-finish`（须与 `--rounds=N` 同用）：`RoundCap = N`，到第 N 回合即按"回合上限"终局（同 Sim 的 `--finish`）。新开关 `--simul-carry=K`（0–5）。
- **只在给了 `--simul-finish` 时**，终局后 `Advance(全体含本机)` 一次走完，然后断言：
  - 清算完成；
  - 每人件数守恒：持有 = 保留 + 入池 + 带出 + 消失；
  - 挑选件都在奖池里；被挑走数 + 剩余消失数 = 奖池件数；
  - 带入件在第 1 回合的插槽位置符合 G1（保险件在安全槽，其余在槽 3 起）。
- 打 `[simul] 清算 …` 各行和一行 `[simul] 探针：清算 … 通过 / 失败`，经 `QuitChecked` 退出。
- 不给新开关时，现有探针命令逐字节不变：包括 `--rounds=0` 跑到自然终局的情形，也不推进清算、不多打清算行（清算阶段照常建立，只是探针不碰它）。
- 发版口径：`--rounds=8 --simul-finish --simul-carry=3`，不跑满终局。

### 5.3 `--simul-check`（有人值守）增补：分两次跑

**为什么分两次**：带入件开局就占了安全槽 1、2 和槽 3，现有信物步骤里的"再点槽 3 装入""装入第一个空槽（安全槽 1）"会失效。所以不带档案的那次保持原来的信物步骤，带档案的那次走带入和写回。

**两次都加的部分**：`--simul-check` 时设 `RoundCap = SimulCheckRelicDeadline + 4`（即 16）。

- 新玩法标题栏只显示回合号，不显示上限，界面文字不变。上限只在回合 ≥ 16 时起作用，不影响第 12 回合之前的步骤。
- 信物步骤做完后不退出，改为快速代打（零演出）到终局，再进清算步骤。
- 本机终局是胜是负由固定种子决定，不跑 Godot 预先不知道，所以清算步骤**按身份分支**：
  - 败者：面板显示保留候选，预选 = 安全槽 → 点掉一件、点上一件 → 「确认保留」→ 报告里本机的保留件就是所点的。
  - 胜者：带出面板显示预选 → 取消一件 → 「确认带出」→ 若有挑选：面板显示 Remaining，点满额度 → 「确认挑选」→ 报告里本机的带出件、挑选件就是所点的。
  - 认输者：没有面板（自检不走认输，只做防御分支）。
- 每个分支都断言：
  - 总结出现；
  - `AutoAcceptQuit == true`；
  - 越过上限的点选被拒（已选数不变）。
  - （"非保留步骤交 null 被拒"在 Godot 里走不到——`SubmitEndgame` 交的总是 `picker.Selected`——已由 C1 的清算阶段测试覆盖，不放进自检。）
- 打 `[simul-check]` 行。

**第 1 次**：`--simul-check --map=<小图>`（不带档案）。现有步骤原样，再接上面的清算步骤；带入带出关闭，总结显示"本局未开启带入带出，不写档案"。

**第 2 次**：`--simul-check --map=<小图> --profile=<scratchpad>\simul-c\profile.json`。

> 驱动注意：带入面板阶段 `_Process` 走 `Selecting || Supplying` 分支，调完 `ProcessSupply()` 就 return（GameRoot.cs:755–775），到不了 `DriveSimul`，而 `StepSimulCheck` 现在只在 `DriveSimul` 里被调。所以要在这个分支里、`ProcessSupply()` 之后加一句 `if (_simulCheck && Supplying) StepSimulCheckSupply();`（每帧至多一步，同样留两帧再核对）。下面第 1、2 步和第 3 次自检的断言都由它执行；这处算进 GameRoot.cs 的改动。

1. 带入面板出现，提示"已新建档案"，库存 3 件。
2. 经具名入口加 2 件，第 1 件勾保险 → 「开始」→ 面板关闭，进入选座。
3. 点座位开局后核对：
   - 档案里有在途记录，标识与 `MatchId` 相同，库存少 2；
   - 保险件在安全槽 1、另一件在槽 3（G1）；
   - 信物面板的行名带"带入·保" / "带入"。
4. 直接调 `_Notification(NotificationWMCloseRequest)`：提示框打开，文案含"中途退出"和"保险的 1 件" → 取消（`Hud` 加一个 `HideConfirm`，或复用"取消"按钮的入口）。
5. 跳过信物面板步骤，快速代打到终局，走清算分支。
6. 写回之后核对档案：在途记录已清；库存 = 开局后库存 + `report.Of(me).Gains` 的种类；再调一次 `WriteBack` 返回 false（同一局只结算一次）。
7. 顺手把第 3 步时的档案复制一份为 `profile-inflight.json`（同一 scratchpad 目录），供第 3 次用。

**第 3 次（可选，便宜）**：`--simul-check --map=<小图> --profile=<scratchpad>\simul-c\profile-inflight.json`。带入面板一出现就断言：提示含"上一局中途退出：保险件 X 已归还"，库存 = 第 3 步时的库存 + 1 件保险件（G10）。断言完即退出。

### 5.4 截图（`art/simul-c/`，每张一行 `[simul-c]` 取景自证：面板开关与矩形、步骤、已选数）

| 文件 | 命令要点 | 说明 |
|---|---|---|
| `supply-simul.png` | `--simul --carry-preview=supply --map=link:1:4 --screenshot=` | 新玩法规则文案的带入面板（内存示例档案）。`CheckSimulArgs` 放行这个组合。 |
| `carried-slots.png` | `--simul --auto-demo --simul-carry=3 --simul-hold=1 --simul-panel --screenshot=` | 第 1 回合信物面板：带入件在安全槽和槽 3 起，带"带入"标记。 |
| `endgame-retain.png` / `endgame-carryout.png` / `endgame-pick.png` / `endgame-summary.png` | `--simul-endgame-preview=retain\|carryout\|pick\|summary --map=link:1:4 --screenshot=` | 手工构造 4 人局的清算输入：本机为败者，或为第 2 名胜者，第一名已挑走 3 件。直接造 `SimulEndgameView` / `SimulEndgamePending`，总结用 public 的 `SimulEndgame.Settle` 出报告。没有 `SimulResult`，所以预览**只画清算段**，顶上用一行示例说明（"预览：4 人局示例清算，胜者 银方、你"）代替终局段。不需要 Core 增量，不碰档案。背景为开局后的岛面。 |
| （可选）`quit-prompt.png` | 由第 2 次自检在第 4 步截 | 关窗提示。 |

- 截图前收起可关的面板，等本帧绘制完成再取（testing.md 的规则）。
- 回归项：**经典小图截图逐字节相等**，另加 `--carry-preview=supply` 与 `--carry-preview=settlement` 两张经典截图逐字节相等，因为 `Hud.Carry` 和 `GameRoot.Carry` 有改动。
- 跑过 Godot 后还原 `.import` 的换行；所有中间产物放 C 盘 scratchpad；截图对比也在 C 盘做，只把定稿 PNG 放进 `art/simul-c/`。

### 5.5 快测（Siege.Core.Tests）

- `Simul/清算面板Tests.cs`（Presentation 视图模型与选件）：
  - 预选规则；
  - 上限：满了不能再加，取消总是可以；
  - 挑选按点选顺序保存意愿；
  - `Limit` 为 0 和空候选时自动跳过的判定；
  - 保留这一步"沿用安全槽"的显示；
  - 带入 / 保险标记文案；
  - 总结每人一行的五种身份写法；
  - 档案行的五种情形。
- `Simul/新玩法带入面板Tests.cs`：新玩法规则文案不含"补给点带出""挂到"；经典文案在不传 `Rules` 时逐字不变（锁住原字符串）。
- `SimulRelicPanel` 名字的"带入"标记：只对 `Carried` 的件加；现有信物插槽面板测试零改动。
- 规格：在 `openspec/specs/simultaneous-round/spec.md` 增补三条 Requirement 和对应 Scenario，测试同名：「新玩法带入面板」「清算面板」「新玩法关窗提示」。

---

## 6. 需要用户拍板的选项

| 编号 | 问题 | 选项 | 建议默认 | 理由 |
|---|---|---|---|---|
| N1 | 新玩法的带入面板放在哪一步 | A. 新局面板「开始」之后、选座之前（同经典"插旗之前"）；B. 选座之后、进入第 1 回合之前 | A | 选座点下去就开局，A 不多一步；Begin 放在点座位时调，选座期间关窗不扣库存。B 要在点座位之后再弹一个面板，打断"点座位即开局"。 |
| N2 | 认输之后什么时候写回档案（G3 要到清算完成才知道保留哪几件，而认输后对局由 AI 继续） | A. 继续观战到终局再写回，中途关窗按中途退出（只回带入时的保险件）；B. 同 A，另加「快进到终局」按钮（零演出、AI 不停顿，跑完就进总结）；C. 认输当时就按"认输时安全槽里的件"写回 | B | A 下认输的人想拿回保留件就得看完整局，否则只回保险件，与 G3 不一致。C 与终局报告可能对不上：认输后这几件若因失地被人拿走，就会多算，而且要动 Core。B 不动规则，只加一个按钮。 |
| N3 | 带出、挑选面板的预选 | A. 带出按 AI 排序预选满额（持有不超过 5 件时全选），挑选按 AI 排序预选满额；B. 全不选，由玩家自己点 | A | Core 给的带出缺省是空，直接点确认就等于全部消失（M5）。A 下误点确认最多是"选得不如自己挑"，不会丢件。保留的预选由规则定（当前安全槽），不在此列。 |
| N4 | 带入带出关闭时（`--no-carry`、档案版本更新）清算面板还走不走 | A. 照走（规则的一部分，只是不写档案，总结里注明）；B. 本机也由 AI 默认代选，只显示总结 | A | 清算是新玩法规则的一部分，与档案无关；A 也让不带档案的第 1 次自检能覆盖面板。 |
| N5 | 新玩法的认输要不要加二次确认（现在一点即生效） | A. 加，确认框写明"按此刻安全槽里的件保留（终局时仍持有的为准），对局由 AI 继续"；B. 不加，保持现状 | A | 有了带入带出，认输会决定保留哪几件，误点代价变大；经典弃赛也有二次确认。自检不走认输，不受影响。 |

---

## 7. 改动文件与工作量预估

| 文件 | 改动 | 估计行数 |
|---|---|---|
| `src/godot/scripts/GameRoot.Carry.cs` | `BeginSupply(map, simul)`、`FinishSupply` 新玩法分支、面板 lambda 抽成具名方法、`OnCarryNotification` 新玩法分支、`_carryProfileGiven` | +80 |
| `src/godot/scripts/GameRoot.cs` / `GameRoot.MapSelect.cs` | 去掉 `if (!_simulMode)`，改传 `simul` 参数；`Supplying` 分支里加 `--simul-check` 的带入阶段步进 | +8 / −4 |
| `src/godot/scripts/GameRoot.Simul.cs` | `StartSimul` 带入与 Begin、`DriveSimul` 的终局分支、探针 `--simul-finish` / `--simul-carry`、`CheckSimulArgs` 档案隔离与新组合 | +120 |
| `src/godot/scripts/GameRoot.SimulEndgame.cs`（新） | 清算推进、写回、HUD 事件、`--simul-check` 的带入和清算步骤、`--simul-endgame-preview` | +300 |
| `src/godot/scripts/SimulSession.cs` | `Start` 加 `carry` / `drawAll` / `roundCap` 参数，`BeginCarry`、`CarryStore`、`MatchId`、`CarryWritten`、`EndgamePending`、`EndgamePicker`、`AdvanceEndgame`、`SubmitEndgame`、`EndgameDismissed`、认输确认与快进（N2 / N5） | +110 |
| `src/godot/scripts/Hud.Carry.cs` | `SupplyPanelData.Rules` 可选参数；`HideConfirm` | +10 |
| `src/godot/scripts/Hud.Simul.cs` + `Hud.SimulEndgame.cs`（新） | 中央面板接清算段，四种状态的摆放与事件 | +20 / +180 |
| `src/Siege.Presentation/Hud/SimulEndgamePanel.cs`（新） | 选件与视图模型 | +200 |
| `src/Siege.Presentation/Text/SimulTexts.cs` | 带入规则、清算标题和说明、行文、总结、档案行、关窗三种提示、认输确认 | +80 |
| `src/Siege.Presentation/Hud/SimulRelicPanel.cs` | 带入件名字加标记 | +5 |
| `tests/Siege.Core.Tests/Simul/清算面板Tests.cs`、`新玩法带入面板Tests.cs`（新） | 快测 | +250 |
| `openspec/specs/simultaneous-round/spec.md` | 三条 Requirement 与 Scenario | +60 |

- **合计约 1400 行**（含测试约 250 行）。建议一个 implement 分两步走、各自过检：
  - S1：带入面板、Begin、写回、关窗、探针；
  - S2：清算面板、自检、截图。
- **Core 不需要改**。截图预览靠 public record 和 `SimulEndgame.Settle` 手工构造，不公开 `SimulEndgameSession` 的构造函数。
- **与经典共享的类**只做以下增量，每条都保证经典路径输出逐字节不变：
  1. `SupplyPanelData` 加可选 `Rules`：缺省走原文案。
  2. `BeginSupply` 加 `simul = false` 参数：经典调用点不传。
  3. `FinishSupply` 开头的新玩法分支：经典分支不动。
  4. 面板 lambda 抽成具名方法：行为相同。
  5. `OnCarryNotification` 前置的新玩法分支：只在 `_simul` 非空时生效。
  6. `Hud.HideConfirm`：新增方法，不改原有方法。
  7. `ReadCarryArgs` 记录 `_carryProfileGiven`：只给 `--simul-check` 用。
- `MatchSession`、`CarryPicker`、`CarryTexts`、`RelicProfileStore`、`RelicCarryAi`、`MatchFlow` 不动。
- 验证：
  - 经典小图截图和两张 `--carry-preview` 截图逐字节相等；
  - 快测全绿，零警告；
  - 现有 `--simul` 探针命令不给新开关时输出不变。

---

## 8. S1 实施记录（2026-11-30）

S1 的范围：带入面板复用、开局 Begin、写回、关窗提示、探针开关、`--simul-check` 档案隔离与带档案步骤。清算面板的完整界面放到 S2。

- **S1 的过渡做法**：本机清算的选择不弹面板，按 §2.2 的预选（N3，`SimulEndgamePanel.Preselect`）直接交上；没有可选的件时按 §2.1 代交。S2 的面板以同一份预选作为初始状态，换掉这一步即可。
- 清算完成即写回，然后打印每人一行、奖池一行、档案一行；本机那一行进提示条。S2 换成总结面板。
- N2（认输后「快进到终局」）与 N5（认输二次确认）是界面改动，放到 S2。
- 新开关：
  - 探针：`--simul-carry=K`、`--simul-finish`（须与 `--simul --auto-demo` 同用）。
  - `--simul-check` 显式给 `--profile=` 时设回合上限 16（`SimulCheckRelicDeadline + 4`）。
  - `--simul --carry-preview=supply --map=` 放行，供 S2 截新玩法带入面板。
- `SimulSession.Start` 的参数为 `carry` / `drawAll` / `roundCap`（§1.2 已同步）。
- 自检里读磁盘档案另建一个 `RelicProfileStore`，时钟用固定值：源码扫描守门要求图形版只在 `GameRoot.Carry.cs` 里出现一处 `TimeProvider`。
- 规格新增两条 Requirement：「新玩法带入与关窗提示」「清算推进与总结文字」。S2 再加「清算面板」。

## 9. S2 实施记录（2026-11-30）

- **清算面板**接在中央终局面板下方。
  - 视图模型 `SimulEndgamePanel.Step` / `Summary` 与选件状态 `SimulEndgamePicker` 都在 Presentation。
  - 允许多选，能否交由 Core 的 `Refusal` 判；不能交时确认禁用并写出原因。
  - 没有可选的件时仍直接代交。
  - 总结可以「收起」，行动面板的「清算总结」开关可再打开。
- **截图预览**：`--simul-endgame-preview=retain|carryout|pick|summary` 用 `SimulEndgameSamples` 手工构造示例清算，只用 Core 的公开记录与 `SimulEndgame.Settle`，不改 Core。
- **N2 / N5**：
  - 认输先过 `Hud.ShowConfirm`；
  - 认输后行动面板出现「快进到终局」，开启后零演出、AI 不停顿。
- **`--simul-check`**：两种跑法都设回合上限 16，信物步骤之后快速代打到终局，再走清算面板。另加两个仅限自检的开关：
  - `--simul-check-lose`：须带 `--profile=`；带入 3 件，快进阶段本机不部署，走败者的"信物丢弃"面板，覆盖超额时确认禁用与拒绝原因。
  - `--simul-check-resign`：走认输 → 二次确认 → 快进到终局，核对总结里的"认输"一行。
