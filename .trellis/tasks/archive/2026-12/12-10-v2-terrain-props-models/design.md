# C2：v2 地形装饰与地表点缀模型重做——技术设计（Design）

> 所属父任务：`12-10-visual-redesign-v2` · 本任务：`12-10-v2-terrain-props-models` · 状态：`planning`

---

## 一、Blender 雕塑升级与约束守护（`tools/blender/chibi_terrain.py`）

1. **造型升级方向**：
   - **`pines` / `trees` / `grass` / `marsh`**：提升树冠层次感与轮廓饱满度（三层错落带缺口树冠裙边、饱满草簇与香蒲叶弯弧），避免机械几何锥体感。
   - **`rock` / `ruins` / `arch` / `crag` / `rock_slab`**：用不规则多面切角与阶梯石块取代单一光滑球/方体，强化手绘石材棱角。
   - **`bridge` / `fence` / `chest`**：强化木板横纹切角、拱起桥面（中间微拱同时满足格心脚底净空与衔接高度）与黄铜包角。
2. **顶点色 AO 与平滑描边**：
   - 在 `body` 网格写入 `Col` 顶点色（接地阴影 `0.72` → 顶部 `1.0`），贴地 `FLAT` 零件标记保持不进入 `Line_Hull`。
   - `build_outline` 改用位置量化焊接平滑法线，消除直角木箱/石碑/栅栏描边破面。
3. **保留所有脚本安全检查**：
   - `check_variants()` 核对 `TerrainParts.cs` 档数；
   - `OLD_BOUNDS`（± `0.006`）逐档/按类并集检验；
   - `PLAYABLE` 格心 `r < 0.36` 高度上限检查；
   - `inward_parts()` 镜像后法线朝外检查（特别保护 `desert_4/5`、`marsh`、`shallows`）。

---

## 二、Godot 运行时与图库更新（`TerrainParts.cs`, `TerrainGallery.cs`）

1. **`TerrainParts.cs` 材质与着色**：
   - 保持 `"根下一层、每槽一个网格 + Outline"` 合批拓扑，使 `BoardView.PartBatchSet` 无需修改即可完成 100% MultiMesh 合批（要求 `MaterialOverlay == null`、`Transparency == 0`、`GetChildCount() == 0`）。
   - `ChibiColor` 调色对标暖晴绘本卡通风格，并与 `TerrainPalette.A` 协调（不得触发与棋子/地表的混淆）。
   - 为 `TerrainParts.ChibiMaterial` 对接统一手绘卡通着色器（开启 `VertexColorUseAsAlbedo` 以消费 Blender 顶点 AO；`Flame`/`Glow` 保持无光照与关阴影；`Crystal`/`Water`/`Gold` 开启卡通高光）。
2. **`TerrainGallery.cs`**：
   - 在展示网格中加入 `TerrainParts.RockSlab`（`rock_slab`），保证 19 类（含 `fence_x/z` 合称 18+1）全覆盖对照。
   - 保持禁止在 `TerrainGallery.cs` 直接引用 `Surface.Desert|Marsh|Crag|Shallows|Rock` 枚举名（仅 `BoardView.cs` 在 `新地表判断唯一Tests` 白名单内）。

---

## 三、测试与性能约束

- 不改变 `TerrainParts` 中任何结构件（`tile_top`、`side_slope`、`side_cliff` 等）的 `Variants` 常量与网格原点。
- 绘制调用与图元数控制在可接受范围内，小图与大图均保持 **0 未合批装饰**。
