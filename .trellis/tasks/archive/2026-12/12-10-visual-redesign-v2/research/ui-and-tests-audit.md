# UI/HUD 架构、表现层边界与自动化测试约束盘点（`e:\wws\geme_demo`）

> 盘点日期：2026-12-10 · 所属父任务：`12-10-visual-redesign-v2`

---

## 一、运行时渲染层级与全界面/全弹窗清单

- **100% C# 程序化构建**：`src/godot/scenes/Main.tscn` 仅含 `Node3D`（`GameRoot.cs`），`src/godot/` 下无任何 UI `.tscn` 或 `.tres` 主题文件。
- **视口配置（`project.godot`）**：`1600×900`，`canvas_items` / `expand`。
- **图层栈**：
  1. `BoardView`（`Node3D`）
  2. `Hud`（`CanvasLayer`, Layer 1）：`_root`（局内 HUD + `PowerBuildFx` + `ZIndex=75` 回合结算演出层 + `ZIndex=90` 盲盒横幅 + `ZIndex=95` 跳过按钮）、`_selectRoot`（首页）、`_carryRoot`（带入/带出栏/经典结算/二次确认）、`_menuRoot`（局内菜单）、`_settingsRoot`（设置页）
  3. `MinimapLayer`（`CanvasLayer`, Layer 2）：`180×180px` `Minimap`
  4. `UiGallery`（`CanvasLayer`, `--ui-gallery=`）

### 15 个界面与面板完整清单（经典 + 新玩法 Simul v0.1）

| # | 界面/面板 | 脚本 | 模式 | 当前布局与锚点（1600×900） | 当前视觉构造与核心控件 |
|---|---|---|---|---|---|
| 1 | **首页 / 新局面板** | `Hud.MapSelect.cs`, `GameRoot.MapSelect.cs` | 通用 | 左侧贴边 `360px` 宽（`14..-14`） | 走遗留 `Ui.Panel(12,6)`；顶栏（标题+设置）→ 一行动态说明 → 滚动区（2 玩法卡片、2/3/4 人、4 难度、大/小尺寸、种子输入+采用+换一张、ID/提示/一行摘要、只读档案条）→ 固定底栏「开始/插旗并开始」 |
| 1b | **首页大图缩略插旗** | `Hud.MapSelect.cs`, `MapThumbnail.cs`, `Minimap.cs` | 经典大图 | 右侧 `AspectRatioContainer`（`L=388..R=-14`）+ 下方悬停读数 | `Minimap.Backdrop` + `Nearest` 像素图 + 不可插遮罩 + 遗址金区/白点 + 13×13 绿/红悬停框 |
| 2 | **设置页弹窗** | `Hud.Settings.cs`, `GameRoot.Settings.cs` | 首页+局内 | 居中 `600px` 宽（`T=40, B=-40`）+ 半透明黑幕 | 走遗留 `Ui.Panel(14,6)`；声音（开/关 + `HSlider` 音量）、画面（窗口/全屏）、档案（带入开关+只读路径）、关于（版本/按键/CLI）、底部「关闭」 |
| 3 | **局内菜单与按钮** | `Hud.Menu.cs`, `GameRoot.Menu.cs` | 通用 | 右上按钮（`-396, 14, -312, 48`）+ 居中 `300px` 弹窗 | 按钮在排名面板左侧；弹窗含 继续/设置/回到首页/退出游戏（危险） |
| 4 | **顶部行动顺序条** | `Hud.cs`, `Hud.SimulRelics.cs` | 通用 | 顶中 `580×46`（`-290, 14, 290, 60`）；军旗调序行 `T=64..92` | `PanelTier.Secondary`；全行按钮含 `14×14 EmblemIcon` + 阵营名 + `›`，当前行动者金色字+底条 |
| 5 | **左上状态列** | `Hud.cs`, `Hud.PowerCard.cs` | 通用 | `_leftColumn` VBox（`14, 14, 392, 14`） | ① 回合横幅（`min 308×54`, `34×34 EmblemIcon` + 标题/副标题）<br>② 个人势力卡片（`min 308` 宽，`30px` 大数字+4px 描边+实时增量+领地/军势+预演预测）<br>③ 信息层详单面板（`378px` 宽，按 1/2/3/4 键显隐，新玩法重绘信物层） |
| 6 | **右上排名与预演** | `Hud.cs` | 通用 | 排名 `Anchor(1,0, -300, 14, -14, 146)`；预演 `T=158..560` | 排名 6 列 `GridContainer`（3px 本机标记条、`16×16 EmblemIcon`、名次、名称、势力、明细/排名变化）；预演（Quota/手牌消耗/失败原因/改造/提子/棋串/军势/势力排名/将拾取） |
| 7 | **左下/底部手牌区** | `Hud.cs`, `Hud.Simul.cs` | 通用 | `Anchor(0,1, 14, -186, 378, -58)`, `GrowVertical=Begin` | 每种棋子 1 条 `44px` 双行宽按钮（名称+数量 / 效果截断+Tooltip），无缩略图标 |
| 8a | **经典征募弹窗与收起条** | `Hud.cs` | 经典 | 居中 `600px` 宽；收起条 `Anchor(0.5,0, -260, 96, 260, 134)` | 候选行（`22×22 PieceIcon` + 名称 + 已有/新类型 + 效果/拒绝原因 + 状态徽记）+ 完成 + 收起 [V] |
| 8b | **新玩法盲盒横幅与翻牌** | `Hud.SimulRecruit.cs` | 新玩法 | 全屏横幅 `ZIndex=90`；居中 `740px` 翻牌区（5 列 `130×198` 卡牌） | **硬编码深蓝 `StyleBoxFlat` 与原始 `Color(...)`**；3 阶段横幅 → 卡背 `◈` → 翻面显品质标签/`34px PieceIcon`/名称/数量/说明 + 一键翻开 |
| 8c | **全员手牌信息弹窗（H）** | `Hud.cs`, `Hud.Simul.cs` | 通用 | 居中 `760px` 宽 | 经典隐藏对手数量，新玩法公开全员数量；展示4项手牌结构参数 |
| 9 | **新玩法信物插槽弹窗（R）** | `Hud.SimulRelics.cs` | 新玩法 | 居中 `520px` 宽 | 5 固定槽（前 2 安全槽）+ 临时槽，支持点击/拖拽调序与卸下、持有列表、军旗顺位明细 |
| 10 | **右下动作区与小地图** | `Hud.cs`, `Hud.Simul.cs`, `Minimap.cs` | 通用（小地图限经典大图） | 动作区 `Anchor(1,1, -300, -186, -14, -58)`；小地图 `180×180` 在 `-194, -372` | 经典：额度、确认/Pass/清空；新玩法：座位状态+信物摘要按钮、≤3 行校验错误、提交/不部署/征召/清空/撤回/信物/认输/快进；小地图为像素地形+信物+出生区+视口框 |
| 11 | **底部信息层工具条** | `Hud.cs` | 通用 | `Anchor(0.5,1, -366, -50, 366, -10)`（`732×40`） | `PanelTier.Secondary` 横排 Toggle：`盘面[1]`、`势力[2]`、`信物[3]`、读法[Tab]、`手牌[H]`、`按住/点击[T]`、`跟随[F]`、全局[M] |
| 12 | **带入面板/带入栏/经典结算/确认框** | `Hud.Carry.cs` | 通用 | 带入面板 `14..500`；带入栏手牌之上；结算 `T=110`；确认居中 | 均挂在 `_carryRoot` 走遗留 `Ui.Panel(...)`；带入支持经典保险勾选与新玩法 5 槽配置；带入栏含 `OptionButton` 挂出下拉与「弃赛」 |
| 13 | **终局结果、回合演出总结与清算** | `Hud.cs`, `Hud.Menu.cs`, `Hud.SimulSettlement.cs`, `Hud.SimulEndgame.cs` | 通用 | 经典 `700px`；新玩法 `620/680px`；Phase 5a 总结 `ZIndex=75` | 经典结果+「回到首页/再来一局」；新玩法回合演出（**硬编码深蓝 `StyleBoxFlat` 冲突气泡与总结面板** + 进度条 + 右下跳过）与终局三步清算 |
| 14 | **悬浮提示、飘字与 Tooltip** | `Hud.cs`, `Hud.PowerCard.cs`, `PowerBuildFx.cs` | 通用 | `_notice` `66..90`, `_turnSummary` `60..96`, `_showBanner` 居中, `_hoverReadout` `334,28` | 通知条、回合摘要条、演出大字、悬停坐标读数、世界投影飘字与飞向卡片光束火花 |
| 15 | **UI 样式总览页** | `UiGallery.cs` | `--ui-gallery=` | 全屏展示 | 展示三级面板、3×5 按钮状态、Toggle/输入框/下拉、5 档字号阶梯 |

---

## 二、Presentation 与 Godot 边界及现有单点真理绕过问题

### `Siege.Presentation` 铁律（IL 反射强制守门）
- **零 Godot、零规则、零 `Siege.Sim`**；
- **零浮点**：除 6 个白名单 `Camera` 类与 `MatchOptions..cctor` 外，禁止任何 `float`/`double`/`decimal` 与浮点 IL 指令；所有颜色用整型 `Rgba(R,G,B,A)`，动画/透明度/缩放用整型毫秒与千分比（`0..1000`）。
- 样式基准集中在 `Siege.Presentation.Style.UiTheme`（`VisualBaseline.cs` + `UiThemeLevels.cs`）及 `CardQualityStyles`（`CardQuality.cs`）。

### 必须在 UI 重设计中一并清理的 7 处深色主题绕过（仅改 `UiTheme` 无法覆盖它们！）
1. **`Ui.Panel(int margin, int separation)` / `Ui.PanelStyle`（`Ui.cs:332–357`）**：遗留重载被 `Hud.MapSelect`、`Hud.Settings`、`Hud.Menu`、`Hud.Carry` 使用，绕过 `PanelTier` 主题变体，硬编码非对称边框与深海蓝阴影 `(0.015, 0.025, 0.035, 0.66)`。
2. **`Hud.SimulRecruit.cs`**：硬编码深蓝紫 `StyleBoxFlat`（横幅遮罩 `(0.086,0.11,0.18,0.78)`、卡背/卡底 `(0.11,0.14,0.22,0.96)`、边框 `(0.32,0.38,0.52,0.9)` 等），且引用暗色底导向的 `CardQualityStyles` Hex 色。
3. **`Hud.SimulSettlement.cs`**：硬编码深蓝 `StyleBoxFlat`（Phase 5a 总结卡片 `(0.08,0.10,0.17,0.94)`、冲突气泡 `(0.08,0.10,0.16,0.90)`）及亮黄色/亮金飘字。
4. **`EmblemIcon.cs:41`**：硬编码深蓝灰八角底板 `Color(0.055f, 0.095f, 0.12f, 0.96f)`。
5. **`Minimap.cs:110` & `MapThumbnail.cs:27`**：硬编码深暗背景 `(0.08,0.07,0.11,0.72)` 与遮罩 `(0.05,0.04,0.08,0.62)`。
6. **散落的内联字号算术与提亮色**：`Hud.cs` 使用 `BodyFontPx + 4` / `BodyFontPx - 2` / `BodyFontPx * 3` 与内联描边；`Hud.PowerCard.cs` 使用 `CardValueFontPx = 30` 与 `.Lightened(...)`。
7. **`Ui.BuildTheme()` 缺省控件样式**：`HSlider`、`ProgressBar`、`VScrollBar`、`PopupMenu`（`OptionButton` 弹出列表）目前未配样式，全部回落到 Godot 默认深灰引擎样式。

---

## 三、自动化测试约束全量分类清单

### (a) 玩法、架构、文案与布局守门（重设计中必须严格保留）
1. **`BatchPreview/UI层不含规则计算Tests.cs` & `Godot层不含规则计算Tests.cs`**：禁止规则类/私有视图泄漏、禁止 Presentation 非白名单浮点、`BoardGeometry.cs` 唯一坐标映射计数（10 + 2）。
2. **3D 风格与阵营/轮廓基准**：`阵营区分不得只依赖颜色Tests.cs`、`六种棋子的轮廓语言Tests.cs`（不扫 `PieceIcon.cs`）、其余 3D 棋盘/地形/标注测试。
3. **HUD 只摆放不拼文字（`信息面板分列Tests.cs`）**：`RefreshRank` / `RefreshOrderBar` / `RefreshHand` 签名与最小字符下限、禁用 `CompactText|▶|◀`、第一参数严格白名单、只取呈现层模型字段。
4. **手牌说明与征募条约束**：
   - `HandInfoPanel/手牌效果说明Tests.cs`：禁调 `PieceEffect(`；`RefreshHand` / `BuildHandInfo` / `HandInfoRow` 必须直接消费 `EffectText`（若改手牌为横排卡牌，需保持或同步更新对应控件结构断言）。
   - `HandInfoPanel/征募面板可收起Tests.cs`：禁写 `"已收起"` / `IsCollapsed =`；`_recruitBar` 与 `_notice` / `_orderBar` / `_leftColumn` 互不遮挡（注意 L349–387 通过正则解析 `Ui.Anchor(...)` 坐标）。
5. **首页、设置与带入禁用词与探针**：
   - `MapSelection/首页布局Tests.cs`：扫描 `HomePanelText.cs`、`Settings/*.cs`、`Hud.MapSelect.cs`、`Hud.Settings.cs`、`GameRoot.Settings.cs` 以及 `Hud.Carry.cs` 的 `ShowSupply` 到 `HideSupply` 之间，**严禁出现 `棋盘|棋子|大回合`**（样本下限 `>= 8` 文件、`>= 60` 字面量）。
   - `Settings/按键一览Tests.cs`：`KeyHelp.Rows` 与 `InputBindings.cs` `siege_*` 1:1 对应。
   - 运行时自检：`GameRoot.MapSelect` 刷新前后游离节点数增量为 `0`、`MapSelectRect`/`MapStartRect` 在 1600×900 视口内、`!MenuButtonRect.Intersects(RankPanelRect)`、`RankPanelRect.End.X <= viewportWidth`。

### (b) 旧深海蓝金边规范与钉值测试（切换羊皮纸/木框主题时须与规格同步修改）

| 文件与测试/条款 | 当前断言或规则 | 迁往手绘羊皮纸/木框/徽章 UI 的改造动作 |
|---|---|---|
| **`openspec/specs/visual-style-baseline/spec.md`**<br>`Requirement: UI 风格约束` (L78–89) | 要求"深色半透明面板、克制的金色边框与高对比信息色" | 同步更新为"暖色羊皮纸与深色木框/板岩木质感面板、高对比深墨信息色与青蓝/赤陶点缀"，保留"PC 策略信息密度、禁用手游广告式大按钮/夸张弹窗/塑料玩具感"。 |
| **`tests/.../VisualStyleBaseline/UI风格约束Tests.cs`**<br>`信息密度()` (L8–23) | `PanelFill.A in 128..240`、`PanelFill.Luma <= 48`、`PanelBorder R>G>B`、`BorderWidthPx in 1..2`、`InfoText.Luma - PanelFill.Luma >= 160`、`DangerText.Luma - PanelFill.Luma >= 80`、`ButtonHeightPx < MobileStyleButtonHeightPx`、`BodyFontPx in 12..16` | **必改**：亮羊皮纸 `PanelFill.Luma` 在 200–240 区间，须改为亮底区间（如 `>= 190`）并反转文字-底色亮度差方向（`PanelFill.Luma - InfoText.Luma >= 150`、`PanelFill.Luma - DangerText.Luma >= 80`，或按深浅面板分档验证）；若木框边宽超过 2px 须同步放宽 `BorderWidthPx` 范围；保留 `ButtonHeightPx < 56` 与 `BodyFontPx in 12..16`。 |
| **`tests/.../VisualStyleBaseline/基础主题移植Tests.cs`**<br>(L8–52) | 钉死 `primary.Fill == new Rgba(16, 25, 34, 222)`、`abs(primary.Fill.Luma - secondary.Fill.Luma) >= 8`、`abs(primary.Border.Luma - secondary.Border.Luma) >= 40`、`hint.BorderWidthPx == 0`、`selected.Bottom.Color == PanelBorder`、`FontLadder == [13,14,15,17,19]`、`SpaceLadder == [0,2,4,6,8,12]` | **必改**：更新 `primary.Fill` 为新羊皮纸基准色（或语义范围校验）；确认 `Secondary`（深板岩木）与 `Primary`（羊皮纸）亮度差更大（自然满足 ≥8）；若 `Hint` 改用深木横幅或带细边须同步更新 `hint` 断言；若选中态由底边条改为金/木高亮框或底条换色须同步更新 `selected` 断言。 |
| **`tests/.../VisualStyleBaseline/盘面标注避让与对比Tests.cs`**<br>`次要文字透明度()` (L298–302) | `Assert.Equal(620, UiTheme.MutedTextAlphaPermille);` | 若羊皮纸上深棕次要文字提高不透明度（如 720–780），须同步更新该钉值。 |
| **`tests/.../VisualStyleBaseline/信息面板分列Tests.cs`**<br>L327 & L521–524 | 正则硬匹配 `RefreshOrderBar` 与 `RefreshRank` 中使用 `Ui.PanelBorder` 作为高亮字色与标记条颜色 | **重做 `Hud.cs` 时密切关注**：若在亮羊皮纸上高亮颜色改用 `Ui.Accent` / `Ui.HighlightText`（因浅木金边在羊皮纸上发淡），或本机标记改用徽章，须同步更新 L521–524 正则；`ViewerMarkWidthPx` 若调整亦同步 L327。 |

---

## 四、迁往浅色羊皮纸底色时必须解决的 8 个对比度陷阱

1. **`Hud.cs:181`（`_turnSummary`）**：`color.Lightened(0.35f)` 在浅色提示条上会失去对比度（`Hint` 建议保持深板岩木底 + 浅暖白字，或按底色反转明暗）。
2. **`Hud.cs:194`（`_turnTitle`）**：原用浅金 `PanelTop`（`#E4C37E`）——若左上回合块采用深板岩木（对标 `reference.png`），则浅金字刚好醒目；若放浅羊皮纸上则必须用深墨/深棕红。
3. **`Hud.PowerCard.cs:151`（`_cardLive`）**：`factionColor.Lightened(0.2f)` 在浅羊皮纸上会看不清（尤其金方），应改为深色调阵营墨色或深底胶囊标签。
4. **`Hud.PowerCard.cs:159`（`_cardForecastMain`）**：`NumberTierStyle` 1 档近白 `(244,240,230)`、2 档浅金 `(244,226,164)`，直接画在浅羊皮纸上几乎不可见——必须套深色木纹/墨边胶囊底，或增加深墨描边。
5. **`Hud.cs:517` & `Hud.SimulSettlement.cs:290`**：直接使用 `FactionTable.Primary`（尤其金方 `(214,170,52)` Luma 169）作浅羊皮纸正文会对比不足，须提供深色羊皮纸文字映射（如金方文字用深琥珀褐 `#8C5E08`）或深底徽章条。
6. **`Hud.cs:137/142`（`_showCaption` / `_showBanner`）& `PowerBurst`**：浮在明亮 3D 天空/棋盘之上，**不贴在羊皮纸上**，仍需深墨粗描边或深木丝带底条。
7. **`CardQualityStyles`（`CardQuality.cs`）**：当前徽章底/字/边框 Hex 面向深蓝底，移至羊皮纸卡牌时须重配高饱和暖色系/漆封色。
8. **`HSlider` / `ProgressBar` / `VScrollBar` / `PopupMenu`**：须在 `Ui.BuildTheme()` 补齐完整手绘样式，彻底消除 Godot 默认深灰控件。
