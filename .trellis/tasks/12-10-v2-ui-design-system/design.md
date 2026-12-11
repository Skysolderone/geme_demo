# C4：v2 手绘羊皮纸木框 UI 设计系统与规范测试重构——技术设计（Design）

> 所属父任务：`12-10-visual-redesign-v2` · 本任务：`12-10-v2-ui-design-system` · 状态：`planning`

---

## 一、令牌与对比度架构（`Siege.Presentation.Style`）

| 语义角色 | 目标色彩（整型 `Rgba`） | Luma | 说明 |
|---|---|---:|---|
| `PanelFill` (`Primary`) | `(242, 232, 208, 245)` | ~232 | 暖奶油羊皮纸 |
| `PanelBorder` (`Primary`) | `(124, 92, 54)` | ~97 | 暖胡桃木/古铜金边（`R > G > B`） |
| `SecondaryPanelFill` | `(54, 48, 52, 240)` | ~50 | 深板岩木（顶条、排行胶囊、标题头、卡背） |
| `SecondaryPanelBorder` | `(196, 152, 74)` | ~156 | 黄铜框线（与 Primary 边框亮度差 ≥ 40） |
| `HintFill` | `(44, 38, 42, 236)` | ~40 | 棋盘上方提示横幅深底（确保浅色字在明亮草地上清晰） |
| `InfoText` (on Primary) | `(44, 32, 26)` | ~35 | 深浓咖墨（与羊皮纸差值 197 ≥ 160） |
| `SecondaryText` (on Secondary/Hint) | `(246, 238, 218)` | ~238 | 浅羊皮纸字（与深板岩木差值 188 ≥ 160） |
| `DangerText` | `(178, 48, 36)` | ~86 | 赤陶警示红（与羊皮纸差值 146 ≥ 80） |
| `Accent` | `(52, 114, 136)` | ~98 | 绘本青蓝（主操作、选中、焦点） |
| `MutedTextAlphaPermille` | `720` | — | 浅羊皮纸上柔和棕墨更清晰（需同步更新 `次要文字透明度` 测试） |
| `FactionInkOnPaper` | 红 `(168,46,38)` · 蓝 `(36,84,158)` · 金 `(140,96,8)` · 紫 `(104,52,150)` | ≤105 | 浅底专用高对比阵营墨色 |

---

## 二、9-Slice 贴图生成脚本（`tools/ui/generate_ui_textures.py`）

- 统一生成 `src/godot/art/ui/` 下的透明边界 PNG（配合 Godot `StyleBoxTexture` 的 `TextureMargin*`、`RegionRect`、`ExpandMargin*`）：
  1. `panel_parchment.png`（64×64 九宫格）：内暗角 + 羊皮纸微纤维纹理 + 仿手绘不规则深墨外边 + 暖木内框 + 边角小铆钉点缀。
  2. `panel_slate_wood.png`（64×64 九宫格）：深板岩木横向木纹 + 黄铜镶边 + 四角菱形铜钉。
  3. `panel_hint_ribbon.png`（64×32 九宫格）：深木缎带横幅，左右微斜切或圆弧收边。
  4. `card_parchment.png` / `card_back_wood.png`（64×96 九宫格）：卡牌立绘框 + 内框压线；盲盒卡背带菱形木雕纹与中央火漆徽章印。
  5. `slot_wood_normal.png` / `slot_wood_safe.png` / `slot_wood_temp.png`（48×48 九宫格）：木框信物槽，安全槽顶部带小黄铜锁标。
  6. `btn_default_{normal,hover,pressed,disabled}.png`、`btn_primary_{...}.png`、`btn_danger_{...}.png`、`btn_selected.png`（48×36 九宫格）：含顶部 1–2px 暖高光倒角与底部厚实阴影边、外层 2px 深墨描边。
  7. `slider_track.png` / `slider_grabber.png`、`progress_bg.png` / `progress_fill.png`、`scroll_track.png` / `scroll_grabber.png`、`divider_ornate.png`。

- **确定性加载与容错**：`Ui.cs` 通过 `ResourceLoader.Load<Texture2D>` 加载，若直接源码运行未导入则退回 `Image.LoadFromFile`（与 `SkyBackdrop.cs` 同款回退），绝不因缺 `.import` 崩溃。

---

## 三、`Ui.cs` 控件工厂与测试更新策略

1. **主题变体扩张**：在保留现有 `Ui.Action` / `Ui.Toggle` / `Ui.Panel` 公开签名兼容的前提下：
   - 新增 `PanelTier.Card`（或独立变体 `SiegeCardPanel`）与 `PanelTier.WoodSlot`；
   - `Ui.Panel(int margin, int separation)` 不再创建旧深海蓝 `InkRimBox`，改为委托 `PanelTier.Primary` 统一羊皮纸样式，保证向后兼容同时消除旧风遗留；
   - 在 `Ui.BuildTheme()` 中注册 `HSlider`、`ProgressBar`、`VScrollBar`、`PopupMenu`、`TooltipPanel`、`TooltipLabel`（浅羊皮纸 Tooltip 终于匹配全套风格！）。
2. **`UiGallery.cs` 扩展**：新增“深板岩木次面板”、“羊皮纸与木框控件（HSlider/ProgressBar/VScrollBar/PopupMenu）”、“阵营羊皮纸 ink 对比”、“EmblemIcon 与 PieceIcon 矩阵”展示区块，全面自证。
3. **测试更新与变异验证**：
   - `UI风格约束Tests.cs`：更新亮羊皮纸 `PanelFill.Luma >= 190`、文字对比 `PanelFill.Luma - InfoText.Luma >= 150` & `PanelFill.Luma - DangerText.Luma >= 80`（若提高边框像素至 3/4 同步放宽 `BorderWidthPx`），保留按钮高度 < 56 与正文字号 `12..16`；做变异验证（M-UI1 降低对比度 → 红）。
   - `基础主题移植Tests.cs`：更新 `primary.Fill` 钉值为羊皮纸基准，验证 `Primary` 与 `Secondary` 的明暗反差、按钮 5 态区分、阶梯完整性。
   - `盘面标注避让与对比Tests.cs`：同步更新 `MutedTextAlphaPermille` 新钉值。
