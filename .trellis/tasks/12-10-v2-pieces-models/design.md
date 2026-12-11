# C1：v2 棋子模型与卡通着色重做——技术设计（Design）

> 所属父任务：`12-10-visual-redesign-v2` · 本任务：`12-10-v2-pieces-models` · 状态：`planning`

---

## 一、Blender 建模与法线/AO 管线设计（`tools/blender/chibi_pieces.py`）

1. **雕塑级图元与分层**：
   - 在现有 `sphere/cyl/cone/prism` 基础上引入带倒角切分的 `beveled_cylinder`、`arch_roof`、`wave_banner`（正弦曲面飘动旗面，确保 60° 俯视下呈自然立体折曲同时保留平坦徽记区）、`faceted_crystal`（切面错落晶柱）及可复用盔甲细节模块（护肩甲片叠层、腰带扣、盔顶冠座）。
   - 为建筑类（`fortress` / `line` / `multiplier` / `boundary` / `synergy`）增加基座石阶、屋檐出挑、砖石横带与门窗凹凸，提高近景微缩模型感。
2. **自动烘焙平滑顶点色 AO（`COLOR_0`）**：
   - 导出前对每个 `body_objects()` 网格按局部高度（贴地/根部/缝隙压暗至 `0.68..0.85`，顶部受光面保持 `1.0`）与邻近零件遮蔽关系计算柔和顶点色 `Col`，经 `export_attributes=True` 随 GLB 导出。
   - **关键配合**：`PieceModels.WithTintedPart` 必须读取原网格 `ArrayType.Color`（若有则与 `tint` 相乘，否则默认白色）并保留 `TexUV`（若有），避免丢失顶点 AO 与贴图坐标。
3. **焊接法线平滑描边外壳（`build_outline()`）**：
   - 现行 `build_outline()` 对立方体/棱柱各面独立顶点沿硬边法线外推，导致尖角开裂。
   - 改为按世界空间坐标量化焊接（`round(co, 4)`）求面积加权平均平滑法线，再仅对非贴地平片零件沿平滑法线外推 `OUTLINE`，消除箱体棱角裂口。
4. **预算守护**：
   - 默认保持 `MAX_BODY = 1200`（含 `RUNTIME_RING_TRIS = 96`）、`MAX_TOTAL = 2400`、`MAX_SLOTS = 7`、`MAX_HALF_WIDTH = 0.42`（若 D1 确认放宽则同步调整常量）。
   - `check_ring_budget()` 保持与 `PieceModels.FootRingSegments` 同步校验。

---

## 二、Godot 着色器与运行时修改（`PieceModels.cs` & `BoardView.Picking.cs`）

1. **棋子三阶手绘卡通着色器（`PieceToonShader`）**：
   - 替换 `Visuals.Toon` 的生硬二阶内置漫反射：
     - `diffuse_step`：3 阶色带（暗部偏冷青紫调阴影、中间过渡柔和带、受光面暖金高光）；
     - 乘以顶点色 `COLOR.rgb`（脚下圆环 `FootTint` 0.68 与 Blender 烘焙 AO 均自然生效）；
     - 柔和菲涅尔边缘光（只作用于受光侧上缘，提升角色立体感）；
     - 支持 `u_albedo`（Color）、`u_specular`（bool/float，仅 Metal/Crystal 开启卡通高光）、`u_emission`（Crystal 微发光）、`u_ghost_alpha` & `u_ghost_tint`（供 `BoardView.PreviewGhost` 暂放半透明发光，无需强转 `StandardMaterial3D`）。
2. **距离夹取描边着色器（`OutlineClampedShader`）**：
   - `CullMode = Front`, `Unshaded`, 暖深墨 `(36, 26, 28)`；支持 `u_ink` 与 `u_alpha`（`PieceModels.GhostOutline` 通过统一材质参数接口淡化，不再强转 `StandardMaterial3D`）。
3. **修复 `BoardView.Picking.cs` 拾取遮挡陷阱**：
   - `IsOpaque` / `IsOpaqueMultiMesh` 当前写死 `if (material is ShaderMaterial) return false`。
   - 改造为：检查材质是否带半透明/透明模式（或由辅助方法 `Visuals.IsOpaqueMaterial(Material)` 判定——只跳过 `BaseMaterial3D` 的透明材质、`Outline` 节点，以及显式标记为非不透明的特效/水波 `ShaderMaterial`），确保高台后面棋子与地形遮挡拾取 100% 精准。
4. **棋子立绘烘焙模式（`--piece-portraits=<dir>`）**：
   - 新增 `PiecePortraits.cs`（仿 `PieceGallery.cs` 结构，仅用于离屏/窗口抓取 10 张单颗棋子透明背景 PNG，注册进 `LaunchArgs.cs`）。

---

## 三、测试与回归保护

- 保留 `六种棋子的轮廓语言Tests.cs`、`阵营区分不得只依赖颜色Tests.cs`、`Godot层不含规则计算Tests.cs`。
- 新增/重构着色器与立绘导出不引入任何 Core 规则或 `Surface.*` 枚举字面量。
