# 设计（home-settings）

## 分层

| 层 | 新增 / 改动 | 说明 |
|---|---|---|
| Siege.Core | `RelicProfileStore.Peek(string path)`（静态，只读） | 返回 `RelicProfilePeek`（状态：Missing / Loaded / NewerVersion / Corrupt / NeedsMigration，及可读时的补给点与库存件数）。只 `File.Exists` + `ReadAllText` + `RelicProfile.Parse`，**绝不写文件、不改名**。v1 档案按解析结果给出数据但状态标 NeedsMigration（不写回）。 |
| Siege.Presentation | `Settings/GameSettings`（不可变 record）+ `Settings/SettingsText`（序列化成 `key=value` 行、容错解析：未知键忽略、坏值回缺省） | 字段：`SoundOn`（true）、`VolumePercent`（100，0–100 夹紧）、`Fullscreen`（false）、`CarryOn`（true）；第二期加 `LastMode` / `LastPlayers` / `LastTier` / `LastDifficulty`（可空 = 未记住）。纯函数，可测。 |
| Siege.Presentation | `MapSelect/HomePanelText`（或并入 `Labels`） | 首页各段文案：玩法卡片一行说明、随玩法变的一行顶部说明、地图一行摘要 + 悬停全文、档案条文案（由 Peek 结果 / 关闭原因 投影）。文案不含"棋盘 / 棋子 / 大回合"。 |
| Siege.Presentation | `Settings/KeyHelp` | 按键一览的行（键 → 作用），与 `InputBindings` 的注册表一一对应（单测核对条数 / 不重复）。 |
| Siege.Presentation | `MapSelectModel` 构造增加可选初值（玩法 / 人数 / 尺寸，第二期） | 新玩法锁小图的不变式不变。 |
| Godot | `SettingsStore.cs` | `ConfigFile` 读写 `user://settings.cfg`（或直接用 `SettingsText` 写纯文本）。由 GameRoot 在**有人值守**时创建；无人值守 / 截图 / 自检 / 预览为 `null`，所有读写为空操作。 |
| Godot | `Hud.Home.cs`（改写 `Hud.MapSelect.cs` 的 `BuildMapSelect`） | 左栏：顶栏（标题 + 设置按钮）→ `ScrollContainer`（玩法卡片、对局、地图、档案条）→ 底部固定「开始」与提示。面板锚定上下（top 14、bottom −14），总高 ≤ 视口高 − 28。既有探针（`MapStartEnabled`、`MapStartText`、`MapSelectRect`、缩略相关）全部保留。 |
| Godot | `Hud.Settings.cs` | 居中覆盖面板（独立根节点，盖在新局面板 / 对局面板之上）：声音（CheckButton + HSlider）、画面（窗口 / 全屏两按钮）、档案（开关 + 路径只读）、关于（版本、按键一览、命令行用法，可滚动）、「关闭」。只发事件，不持有设置。 |
| Godot | `GameRoot.Settings.cs` | 持有 `GameSettings` 当前值与 `SettingsStore?`；应用：音量 → `AudioServer` Master 总线 `VolumeDb`（`Mathf.LinearToDb(p/100)`，0% 静音）；音效关 → Master 总线 Mute（`--mute` 时根本不建 ShowSounds，与现在一致）；全屏 → `DisplayServer.WindowSetMode`（无人值守不调）；带入带出 → 下一次 `StartMatch` 时决定是否建 `_carryStore`（命令行 `--no-carry` / `--profile=` 优先）。 |
| Godot | 带入面板「返回首页」 | `Hud.Carry` 发事件；GameRoot 撤带入面板、重建新局面板（`_select` 以返回前的种子 / 人数 / 尺寸 / 玩法 / 难度重建，大图选格清空），不调用 `Begin`。实现可复用第二期的"重载场景 + 强制首页 + 预选"路径，以少写一条状态回退为准。 |
| Godot（第二期） | `Hud.Menu.cs` + `GameRoot.Menu.cs` | HUD 右上角「菜单」按钮 → 覆盖面板：继续 / 设置 / 回到首页 / 退出游戏。回到首页 / 退出走同一个"离开对局"守卫：有带入且未结算时复用关窗的二次确认文案（经典 `OnCarryNotification`、新玩法 `OnSimulCloseRequest` 的同一判断，抽成 `ConfirmLeave(Action then)`），确认后按中途退出处理（在途记录留给下次 `SettleAbandoned`，与关窗一致）。 |
| Godot（第二期） | 回到首页 / 再来一局 | 静态 `GameRoot.PendingHome`（record：强制首页、预选玩法 / 人数 / 尺寸 / 难度、种子是否换新、是否直接开局）→ `GetTree().ReloadCurrentScene()`；`_Ready` 读到后无视 `--map=` 进入新局面板（或小图"再来一局"直接 `StartMatch`）。命令行其余参数在重载后照常生效。 |

## 档案条状态 → 文案（Presentation 投影，Godot 不判断）

- 有人值守 + 带入带出开：Peek → Loaded：`补给点 N · 信物库存 M 件 · 开局前可带入`；Missing：`首次开局时新建档案（赠送 3 件信物）`；NeedsMigration：`旧版档案，开局时自动升级`；Corrupt：`档案无法读取，开局时备份并重置`；NewerVersion：`档案来自更新版本，本局不提供带入`。
- 设置关闭：`带入带出已关闭（设置）`；`--no-carry`：`带入带出已关闭（命令行）`；无人值守：`自动化模式不读档案`。
- `--carry-preview=home`：内存示例档案（与 supply 预览同一份），文案后缀 `· 预览`。

## 自检与截图入口

- `--settings`：须与 `--map-select` 和 `--screenshot=` 同用；新局面板之上打开设置页再截图。
- `--carry-preview=home`：须与 `--map-select` 同用；档案条用示例档案。
- `SelfCheckMapSelect` 在既有步骤之后、「开始」之前插三步：打开设置 → 改音量 / 开关（只改内存）→ 关闭；核对设置页可见性、`SettingsStore` 为 null、`user://settings.cfg` 的存在性 / 修改时间与进入时相同。
- 新增 `Hud.SettingsOpen` 探针。第二期：`--auto-demo --home-check`（跑 2 个回合后经菜单"回到首页"，重载后核对新局面板打开、选择保持、再退出），以及结果框按钮的截图入口（可复用现有终局截图路径）。

## 兼容

- 规格 map-selection：首页布局、档案条、带入面板返回、记住选择（"首次启动时"缺省为 :4:l）需同步；`--map-select --auto-demo` 自检步骤只增不改。
- 对局内截图在第二期会多出「菜单」按钮——经典对局截图不再逐字节相等，属预期；第一期对局内画面应逐字节不变（排除水面）。
- 版本号：`project.godot` 加 `application/config/version="0.12.0"`，关于页读 `ProjectSettings`；与 `export_presets.cfg` 的版本一致性由单测或发版清单核对。
