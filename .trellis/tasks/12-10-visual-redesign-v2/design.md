# 全量模型与界面重设计（精致手绘卡通战棋风 v2）——技术设计（Design）

> 所属任务：`12-10-visual-redesign-v2`（父任务） · 状态：`planning`

---

## 一、统一视觉圣经（Visual Bible）

### 1.1 色彩令牌体系
- **3D 世界色调（暖晴绘本卡通）**
  - 日光主光：暖金日光 `(255, 241, 208)`，能量 `1.15`，柔和投影（Blur `1.8`）。
  - 晴空环境光：取代旧版淡暮紫 `(214,206,234)`，改用天青柔白 `(182, 214, 236)`，能量 `0.56`；冷影补光 `(148, 190, 232)`，能量 `0.38`。
  - 暖深墨描边：`OutlineInk = (36, 26, 28)`（比纯黑更有绘本暖感，保留极高对比度）。
  - 棋子材质槽：`Enamel`（高饱和四阵营色）、`Stone`（暖米白雕塑石 `(222, 212, 192)`）、`Metal`（冷蓝灰钢 `(132, 146, 168)` 带卡通高光）、`Cloth`（暖橡木/焦糖皮 `(166, 108, 62)`）、`Shade`（深炭棕 `(62, 50, 56)`）、`Crystal`（高光发光阵营晶）、`Gold`（暖黄铜 `(228, 178, 72)`）。
  - 地表 8 档灰度基准（保持 Rec.601 单调拉开且全满足 `Rock` 差 ≥ 13 反照率 / ≥ 17 渲染）：`Rock < Marsh < Forest < Crag < Road < Grass(A/B/C) < Shallows < Desert`。
- **2D UI 色板（羊皮纸 × 深板岩木 × 黄铜）**
  - **主内容面板（`PanelTier.Primary`）**：暖奶油羊皮纸 `Rgba(242, 232, 208, 245)`（`Luma ≈ 232`），木质/深棕金边框 `Rgba(124, 92, 54)`（`R>G>B`），外沿 2px 深墨线 `Rgba(38, 28, 24)`。
  - **头部/顺序/排行/提示条（`PanelTier.Secondary` & `Hint`）**：深板岩木 `Rgba(54, 48, 52, 238)`（`Luma ≈ 50`），黄铜边框 `Rgba(196, 152, 74)`，浅暖羊皮纸字 `Rgba(248, 240, 220)`。
  - **羊皮纸上的墨水文字**：主正文 `EspressoInk = Rgba(44, 32, 26)`（`Luma ≈ 35`，与羊皮纸差值 `~197 ≥ 160`），次要文字 `SepiaMuted = Rgba(96, 78, 62)`，警示文字 `TerracottaDanger = Rgba(178, 48, 36)`（与羊皮纸差值 `~145 ≥ 80`）。
  - **按钮语义**：
    - `Default`：羊皮纸微凹木边按钮（Hover 暖杏高亮、Pressed 暖棕压暗）。
    - `Primary`：绘本青蓝釉面 `Rgba(52, 114, 136)` + 亮青高光边 + 奶白粗字（对应 `reference.png` 提交计划按钮）。
    - `Danger`：暗赤陶红 `Rgba(172, 58, 48)` + 奶白字。
  - **阵营双通道色表**：盘上/深底徽章沿用 `FactionTable.Primary`（红/蓝/金/紫）；**浅羊皮纸面板上的阵营文字**强制走高对比深色映射 `FactionInkOnPaper`（红 `#A82E26`、蓝 `#24549E`、金 `#8C6008`、紫 `#683496`），彻底解决金方黄字在浅底不可读的问题。

---

## 二、3D 着色器与渲染架构改造要点

1. **统一定制空间着色器 `ToonStylized.gdshader`（供 `C1`/`C2`/`C3` 复用）**：
   - 使用 `light()` 编写 3 阶卡通光照（暖受光面 / 柔和过渡带 / 冷晴阴影面），叠加法线-视线菲涅尔暖边缘高光，以及读取顶点色 `COLOR`（来自 Blender 烘焙 AO + 地形色带）作为阴影与结构加深。
   - 对无 UV 地形网格使用世界坐标程序笔触（草叶方向笔触、石材层理噪点、沙漠波纹、水面焦散网格），让大图无倒角方盒也呈现手绘质感。
   - 通过 shader uniform `u_albedo`、`u_damp`、`u_ghost`、`u_specular`、`u_wind_amp` 统一驱动信息层降饱和（`Visuals.Damp`）、暂放半透明发光、以及草木/旗帜微风摆动（支持 `--screenshot` 等冻结时间参数）。
2. **距离夹取描边着色器 `OutlineClamped.gdshader`**：
   - 在顶点阶段按裁剪空间深度适度限制外推宽度，防止镜头拉远时描边糊成黑块、拉近时过细。
   - Blender 端在生成 `Line_Hull` 前按**位置焊接顶点法线**计算平滑外推方向（避免棱角分裂断缝）。
3. **三大核心 C# 管线解除耦合（必须与着色器同步完成）**：
   - **`BoardView.Picking.cs:IsOpaque` / `IsOpaqueMultiMesh`**：不再把所有 `ShaderMaterial` 当作透明跳过；改为通过节点/材质不透明标记（如剔除 `Outline` 与透明水波/半透明预演层）正确识别不透明 `ShaderMaterial`，确保高台遮挡拾取 `--pick-check` 100% 正确。
   - **`PieceModels.WithTintedPart`**：补全 `TexUV` 与原网格 `COLOR` 复制，不丢失任何属性。
   - **`BoardView.PartBatchSet`**：严禁使用 `MaterialOverlay`；全部合批零件只改 `MaterialOverride`（或 `NextPass`），保持 0 未合批与大图 `build <= 2s` / `fps >= 30`。

---

## 三、UI 9-Slice 资产与主题统一管线

1. **可复现资产生成脚本**：新增 `tools/ui/generate_ui_textures.py`（Python + Pillow/NumPy），程序化绘制并输出 `src/godot/art/ui/*.png`：
   - 羊皮纸九宫格面板底图（纸张纤维微噪点 + 内暗角 + 手绘木/金边 + 外墨线）；
   - 深板岩木九宫格头部底图（木纹笔触 + 黄铜包角铆钉）；
   - 木框信物槽底图（安全槽黄铜锁徽章框 / 普通槽 / 临时槽）；
   - 3 种语义 × 4 态九宫格按钮（斜切高光底缘 + 墨线描边）；
   - 手绘滑条轨道/手柄、进度条槽/填充、滚动条轨道/滑块、分隔线装饰纹章。
2. **`Ui.cs` 全面收口**：
   - 删除或重定向遗留 `Ui.Panel(int, int)` / `Ui.PanelStyle`，全部界面统一走 `Ui.Panel(PanelTier, ...)` 与 `StyleBoxTexture`。
   - `Ui.BuildTheme()` 完整注册 `PanelContainer`、`Button`（含 Primary/Danger/Selected）、`LineEdit`、`OptionButton`、`PopupMenu`、`HSlider`、`ProgressBar`、`VScrollBar`、`HSeparator`、`TooltipPanel`（避免原生深灰弹窗漏网）。
   - 清理 `Hud.SimulRecruit.cs` 与 `Hud.SimulSettlement.cs` 中所有硬编码深蓝 `StyleBoxFlat` 和 `Color(...)`。
3. **测试与规格同步（Spec-first）**：
   - 先更新 `openspec/specs/visual-style-baseline/spec.md` 中 `Requirement: UI 风格约束`，再更新 `UI风格约束Tests.cs`、`基础主题移植Tests.cs`、`盘面标注避让与对比Tests.cs`、`信息面板分列Tests.cs`、`手牌效果说明Tests.cs`、`征募面板可收起Tests.cs` 中受颜色/布局影响的断言，并逐条做变异验证（红→绿）。
