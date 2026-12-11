# C4：v2 手绘羊皮纸木框 UI 设计系统与规范测试重构——PRD

> 所属父任务：`12-10-visual-redesign-v2` · 本任务：`12-10-v2-ui-design-system` · 状态：`completed`

---

## 一、目标与范围

为整个游戏建立全新的**手绘羊皮纸 × 深板岩木 × 雕花木框 × 黄铜徽章** UI 设计系统，先更新 OpenSpec 规格与 Presentation 主题数据层及测试守门，再以可复现脚本生成整套 9-slice 手绘贴图资源，彻底统一 `Ui.cs` 控件工厂（消除所有 Godot 默认深灰控件与 `Ui.Panel(int,int)` 遗留绕过），并重绘阵营纹章 `EmblemIcon` 与图标 `PieceIcon`。

### 独占范围
- `openspec/specs/visual-style-baseline/spec.md`（仅 `Requirement: UI 风格约束` 及相关颜色表述）
- `src/Siege.Presentation/Style/VisualBaseline.cs`、`UiThemeLevels.cs`、`src/Siege.Presentation/Recruit/CardQuality.cs`
- `tools/ui/generate_ui_textures.py` → `src/godot/art/ui/*.png`
- `src/godot/scripts/Ui.cs`、`EmblemIcon.cs`、`PieceIcon.cs`、`UiGallery.cs`
- `tests/Siege.Core.Tests/VisualStyleBaseline/UI风格约束Tests.cs`、`基础主题移植Tests.cs`、`盘面标注避让与对比Tests.cs`

---

## 二、需求清单

- **R1 规格先行（Spec-first）**：更新 `openspec/specs/visual-style-baseline/spec.md` `Requirement: UI 风格约束` 为“暖色手绘羊皮纸与深色板岩木/木框面板、高对比深墨信息色、PC 策略游戏信息密度，禁用手游广告式大按钮与塑料质感”。
- **R2 Presentation 主题重构**：
  - 在 `UiTheme` 定义全套羊皮纸/深木/黄铜/青蓝/赤陶整型 `Rgba` 令牌；
  - 新增 `UiTheme.FactionInkOnPaper(PlayerId)`（确保红/蓝/金/紫在浅羊皮纸上有高对比度深色墨水映射，尤其解决金方黄字发淡问题）；
  - 重配 `CardQualityStyles` 为暖羊皮纸/漆封徽章色板（绿/蓝/紫/金在浅纸底清晰可读）；
  - 保留 `Siege.Presentation` 零浮点铁律（全部 `Rgba` 整数 + 整型 px/千分比）。
- **R3 确定性 9-Slice 手绘 UI 贴图管线**：编写 `tools/ui/generate_ui_textures.py`（Python + Pillow/NumPy）确定性生成面板、按钮、卡牌、信物槽、滑条、进度条、滚动条、分割线、锁图标等 9-slice 贴图至 `src/godot/art/ui/`。
- **R4 `Ui.cs` 全主题统一**：
  - 将 `Ui.BuildTheme()` 全面升级为 `StyleBoxTexture`（支持 `Primary` 羊皮纸、`Secondary` 深板岩木、`Hint` 深木提示带、`Card` 卡牌框、4 态按钮含青蓝主按钮/赤陶危险/选中金边、以及 `LineEdit`/`OptionButton`/`PopupMenu`/`HSlider`/`ProgressBar`/`VScrollBar`/`HSeparator`/`TooltipPanel`）；
  - **淘汰遗留 `Ui.Panel(int margin, int separation)`**：将所有面板入口统一收归 `PanelTier` 体系（或映射为标准变体）。
- **R5 徽章与图标重绘**：
  - 重绘 `EmblemIcon.cs`：取代硬编码深蓝底，改为带黄铜圆/八角包边、质感底盘与阵营色纹章的精致徽章；
  - 升级 `PieceIcon.cs`：支持优先显示 `C1` 烘焙的高精棋子立绘 PNG（若不存在则以升级版手绘双层描边矢量图标回退，支持亮底与暗底着色）。
- **R6 测试更新与变异验证**：更新 `UI风格约束Tests.cs`、`基础主题移植Tests.cs`、`盘面标注避让与对比Tests.cs`，并通过变异验证确保每项对比度/质感/尺寸约束真实有效。

---

## 三、验收标准

- [ ] `openspec validate --specs --strict` 通过（若本机已装 `openspec`，否则按规格格式人工+测试核验）。
- [ ] `dotnet build siege.sln` & `Siege.Godot.csproj` 零警告；`dotnet test` 全绿（含变异验证记录）。
- [ ] 产出并人工验收 `art/visual-redesign-v2/ui/ui-gallery-v2.png`（完整展示三级面板、所有按钮状态、控件、滑条/进度条/滚动条、卡牌品质色、字号阶梯与徽章）。
