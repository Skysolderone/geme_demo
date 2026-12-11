# C5：v2 全游戏界面重构——技术设计（Design）

> 所属父任务：`12-10-visual-redesign-v2` · 本任务：`12-10-v2-ui-screens-overhaul` · 状态：`planning`

---

## 一、1600×900 核心对局布局蓝图（防碰撞几何预算）

1. **顶部带（`Y: 14..104`）**：
   - 左上 `_leftColumn`（`X: 14..322`）：回合铭牌（深板岩木）→ 个人势力卡（羊皮纸）→ 信息层列表（按 1/2/3/4 展开时下延，保证 `right <= 392`）。
   - 顶中 `_orderBar`（`X: 510..1090, Y: 14..58`）：深板岩木顺序条；下方军旗调序条（`Y: 62..88`）、`_notice` / `_turnSummary`（`Y: 94..122`）、收起征募条 `_recruitBar`（须满足 `征募面板可收起Tests` 不压左列且不越界）。
   - 右上 `菜单` 按钮（`X: 1204..1288, Y: 14..48`）+ 势力排名胶囊列（`X: 1300..1586`）→ 下方预演面板（`Y: 158..540`）。
2. **左侧中部（仅新玩法常驻）**：
   - 紧凑竖向 5 槽木框信物架（`Anchor(0, 0.5)` 左缘 `X=14`, 宽 `78px`, 高 ~`310px`），仅在左列下方有充裕空白时停靠；顶部 2 槽显示黄铜锁图标，点击槽位直接触发 `SimulRelicPanelToggled`。
3. **底部带（对齐 `reference.png` 与概念图）**：
   - **底部横向手牌卡牌区**（`Anchor(0, 1)`, `X: 14..940`, `Y: -178..-56`）：每类一张手绘羊皮纸插画卡牌（宽 ~`112×122px`，横向排列并支持多类自动换行/紧凑缩放），含左上角数量角标、中央棋子立绘、底部名称与短效果、Tooltip 全文。选中卡牌向上偏移 `8px` + 暖金/青蓝发光框。
   - **底部信息层胶囊条**（`Anchor(0.5, 1)`, `Y: -48..-10`）：深板岩木紧凑胶囊按钮组（盘面/势力/信物/读法/手牌/按住/跟随/全局），高度 ≤ 38px，紧贴手牌下方无重叠。
   - **右下角动作区与小地图**：动作区（`X: 1280..1586`, 贴底 `Y: -56` 向上生长），经典大图时小地图在其上方（`SizePx = 180`, 暖海图卷羊皮纸底色 `Minimap.Backdrop`）。

---

## 二、硬编码绕过清除与对比度安全处理

1. **`Hud.SimulRecruit.cs`**：
   - 横幅遮罩改为暖暗褐半透明 `(0.12, 0.09, 0.08, 0.72)`，横幅本身使用 `PanelTier.Secondary`（深板岩木+黄铜边框）；
   - 盲盒卡牌取消内联 `StyleBoxFlat`，改为 `Ui.CardStyle(CardVisualState)`（卡背木雕纹+火漆印，卡面暖羊皮纸+品质彩带+棋子立绘）。
2. **`Hud.SimulSettlement.cs`**：
   - Phase 5a 总结框与冲突气泡改为使用 `Ui` 提供的羊皮纸/深木样式盒与自定义进度条主题；阵营行在浅羊皮纸底上使用 `UiTheme.FactionInkOnPaper(player)` 保证对比度。
3. **`Hud.PowerCard.cs` & `Hud.cs`**：
   - 弃用 `_turnSummary` 的 `.Lightened(0.35f)`（改用深木 Hint 横幅上的亮暖色）；
   - `_cardForecastMain` 的 `NumberTierStyle.RevealColor` 套在深色木纹胶囊底（或加 2px `Ui.Ink` 描边），解决 Tier 1/2 在浅纸不可见问题；
   - `_cardLive` 增量在浅底上用 `FactionInkOnPaper`；
   - `_showBanner` 与 `_showCaption` 统一改用 `Ui.ShowBanner` 主题变体。
4. **`Hud.MapSelect.cs` & `Hud.Carry.cs` & `Hud.Settings.cs` & `Hud.Menu.cs`**：
   - 所有 `Ui.Panel(int, int)` 迁移到 `Ui.Panel(PanelTier.*)`；
   - 严守 `首页布局Tests` 禁用词（不出现 `棋盘|棋子|大回合`）；
   - 保持 `ShowMapSelect` 零游离节点增长（不销毁/重建控件树）。

---

## 三、受影响测试的精确同步方案

- **`信息面板分列Tests.cs`**：保持全部“不拼文字 / 第一参数白名单 / 6 列网格 / `Ui.FillButton`”断言；仅当高亮色从 `Ui.PanelBorder` 变为 `Ui.HighlightInk`（或 `Ui.Accent`）时同步更新 L521–524 正则，并保留变异校验（替换回字面量必红）。
- **`手牌效果说明Tests.cs`**：保持禁止 `PieceEffect(` 与消费 `view.EffectText` 断言；若横向手牌卡牌调整 `EffectText` 字号或位置，同步匹配新控件调用。
- **`征募面板可收起Tests.cs`**：若调整 `_recruitBar` 与 `_notice` 锚点位置以避让新布局，同步更新 L349–387 矩形不重叠测试并做锚点冲突变异校验。
