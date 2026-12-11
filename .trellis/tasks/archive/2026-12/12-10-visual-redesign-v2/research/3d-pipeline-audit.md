# 3D 资产、着色器、光照与棋子/地形渲染管线技术盘点（`e:\wws\geme_demo`）

> 盘点日期：2026-12-10 · 所属父任务：`12-10-visual-redesign-v2`

---

## 一、完整 3D 模型与网格清单

### A. 10 种卡通棋子（`tools/blender/chibi_pieces.py` → `src/godot/parts/pieces_chibi/*.glb`）
- **磁盘资产**：`src/godot/parts/pieces_chibi/` 下 10 个 `.glb`（回退链路：10 个 `src/godot/parts/pieces/*.tscn` → `src/godot/scripts/LowPoly.cs` 程序建模）。
- **加载器**：`PieceModels.TryBuild` / `MergeScene`（`src/godot/scripts/PieceModels.cs`）。
- **脚本硬约束与预算（`chibi_pieces.py`）**：
  - 站立面 `G = 0.0`，`MAX_BODY = 1200`（含 `RUNTIME_RING_TRIS = 96`），`MAX_TOTAL = 2400`（本体 + 圆环 + 描边外壳），`MAX_SLOTS = 7`，`MAX_HALF_WIDTH = 0.42`，`OUTLINE = 0.03`，`low >= G - 0.035`，恰 1 个名为 `Anchor_Emblem` 的空物体。
  - 材质槽（`SLOTS`）：`Stone`、`Shade`、`Metal`、`Enamel`、`Cloth`、`Crystal`、`Ink`、`Line`。运行时忽略 GLB 自带材质（`export_materials="NONE"`）。
  - Blender 导出：`bpy.ops.export_scene.gltf(filepath=path, export_format="GLB", export_apply=True, export_yup=True, export_materials="NONE")`。坐标约定：Blender `-Y` → Godot `+Z`（朝相机），`+Z` → `+Y`。
  - **脚下圆环契约**：`PieceModels.MergeScene` 把运行时圆环（`FootRingOuter = 0.36f`、`FootRingWidth = 0.05f`、`FootRingHeight = 0.02f`、`FootRingSegments = 24` → 96 三角形，仅顶面 + 外壁，顶点色乘 `FootTint = 0.68`）通过 `WithTintedPart` 合并进 `Enamel` 槽。`chibi_pieces.py:check_ring_budget()` 会正则读取 `PieceModels.cs` 的 `const int FootRingSegments = (\d+);`，若 `segments * 4 != RUNTIME_RING_TRIS` 立即拒绝导出。
  - **徽记锚点契约**：空物体 `Anchor_Emblem` 局部 `+Z` = 正面法线，局部 `+Y` = 图案上方，缩放 = 徽记边长。`PieceModels.TryBuild` 沿 `Basis.Y.Normalized()` 外移 `+0.004f`。
  - **单颗运行时绘制调用**：`slot_count`（含 `Line` → `Outline`）+ 1（`Emblem` `MeshInstance3D`）。棋子不走 MultiMesh 合批（独立 `Node3D` 挂在 `BoardView._pieces`，通过 `_boardPieces` / `_capturedPieces` 增量更新）。

| 键名 | PieceType / 轮廓 / 轮廓语言 | 当前造型摘要 | `Anchor_Emblem` 位置/尺寸 | 本体 / 圆环 / 描边 = 总面数 | 材质槽（含 `Line`） |
|---|---|---|---|---:|---|
| `basic` | `Basic` / `RoundPawn` / `Rounded` | 闭盔剑士（`HEAD_R=0.165, HEAD_Z=0.40`, T 字面甲, 羽缨）、斜圆盾（`34°`）、斜举短剑 | 圆盾正面 / `0.21` | 936 / 96 / 936 = 1968 | 4 (`Enamel, Metal, Shade, Line`) |
| `fortress` | `Fortress` / `Tower` / `TowerMass` | 圆石塔、塔基、挑檐、女墙、木顶、8 垛口、拱木门、2 箭窗、塔身挂旗 | 塔身挂旗 / `0.17` | 504 / 96 / 504 = 1104 | 6 (`Cloth, Enamel, Metal, Shade, Stone, Line`) |
| `line` | `Line` / `TwinOrbBar` / `Connection` | 双尖顶圆塔 + 3 垛口连接城墙 + 墙面挂旗 | 墙面挂旗 / `0.16` | 264 / 96 / 264 = 624 | 4 (`Enamel, Shade, Stone, Line`) |
| `multiplier` | `Multiplier` / `Pyramid` / `Radial` | 修道院中殿 + 坡屋顶 + 前置方钟楼 + 尖顶 + 4 臂钢制风向标（`z=0.92`）+ 门楣挂牌（`-40°`） | 门楣挂牌 / `0.15` | 258 / 96 / 258 = 612 | 6 (`Cloth, Enamel, Metal, Shade, Stone, Line`) |
| `synergy` | `Synergy` / `CrystalCluster` / `MultiNode` | 八角石座 + `Enamel` 边沿 + 祭坛 + 7 根六棱晶簇（`Crystal` 槽）+ 前沿石板 | 台面前沿石板 / `0.12` | 306 / 96 / 306 = 708 | 4 (`Crystal, Enamel, Stone, Line`) |
| `artisan` | `Artisan` / `Scaffold` / `Tooling` | 露脸工匠（`Stone_Face` + 2 `Shade_Eye`）、`Enamel` 敞口盔 + `Metal` 檐、`Cloth` 罩袍、`Enamel` 围裙、斜压左肩大锤 | 围裙正面 / `0.16` | 766 / 96 / 766 = 1628 | 6 (`Cloth, Enamel, Metal, Shade, Stone, Line`) |
| `bannerman` | `Bannerman` / `Pennant` / `Banner` | 闭盔骑士 + 左侧竖杆（`top=1.05`, 金属顶球）+ 后仰 `-25°` 尖尾大旗 | 旗面 / `0.26` | 784 / 96 / 784 = 1664 | 5 (`Cloth, Enamel, Metal, Shade, Line`) |
| `chain` | `Chain` / `ChainLinks` / `Interlock` | 闭盔骑士 + 左手鸢形盾（`-50°`）+ 右手链枷（短柄 + 3 节垂直相扣圆环 + 4 刺铁球） | 鸢形盾 / `0.19` | 1092 / 96 / 1092 = 2280 | 5 (`Cloth, Enamel, Metal, Shade, Line`) |
| `sentry` | `Sentry` / `CrossedSpears` / `Crossed` | 闭盔骑士 + 身后 X 形交叉木杆双矛（`lean=31°`, 四棱矛尖, 矛缨与束环）+ 胸前小盾（`-40°`） | 胸前小盾 / `0.15` | 856 / 96 / 856 = 1808 | 5 (`Cloth, Enamel, Metal, Shade, Line`) |
| `boundary` | `Boundary` / `Stele` / `Slab` | 矮宽深色石座（`0.72×0.26`）+ 后仰 `-28°` 圆顶石碑 + `Enamel` 碑额 + 碑面石板 | 碑面石板 / `0.16` | 144 / 96 / 144 = 384 | 4 (`Enamel, Shade, Stone, Line`) |

---

### B. 20 类 / 71 档地形装饰（`tools/blender/chibi_terrain.py` → `src/godot/parts/terrain_chibi/*.glb`）
- **加载链**（`TerrainParts.Create` / `Template`，`src/godot/scripts/TerrainParts.cs`）：`res://parts/terrain_chibi/<file>.glb` → `res://parts/terrain_full_art/<file>.tscn` → `LowPoly.*` 程序回退。
- **脚本硬断言（`chibi_terrain.py`）**：
  - 材质槽（12 本体 + `Line`）：`Stone, Shade, Wood, Leaf, Moss, Water, Crystal, Gold, Flame, Glow, Bloom, Bone`。
  - 预算：`MAX_BODY = 600` 三角形，`hull_tris <= body_tris`，`MAX_SLOTS = 7`（含 `Line`）。
  - `check_variants()`：正则核对 `TerrainParts.cs` + `LowPoly.cs` 的 `Kind.Variants`，不一致拒绝导出。
  - `OLD_BOUNDS`：本体包围盒相对 `terrain_full_art` 实测包围盒容差 `BOUNDS_TOL = 0.006`。
  - `PLAYABLE` 格心留空：`{trees, desert, marsh, crag, shallows, bridge, grass, pebble, flower, stele, rock_slab}` 在半径 `CENTER_CLEAR = 0.36` 内最高点 `z <= CENTER_MAX_Z (0.0072)`（`stele` 例外 `<= 0.045`）。
  - `inward_parts()`：面积加权法线必须朝外（镜像档 `desert_4/5` 后需翻面）。
  - `FLAT = "chibi_flat"` 属性：贴地薄片（沙纹、裂纹、水洼、睡莲叶、浅滩水纹）不生成 `Line_Hull`。
  - **`rock_slab` 注意**：共 4 档（`rock_slab_0..3.glb`，磁盘总计 71 个 `.glb`），在 `TerrainParts.All` / `chibi_terrain.py` / `SurfaceSwatch.cs` 中已接入，但**尚未加入 `TerrainGallery.cs`**（`TerrainGallery` 仍只展示 18/19 类）。

| 种类 | 档数 | 用途 | `OUTLINE` | 本体 / 描边面数 | 材质槽 | 说明 |
|---|---:|---|---:|---:|---|---|
| `rock` | 6 | 场景/浮石 | `0.022` | 280 / 340 | 4 | 偶数档双紫晶，奇数档青苔 |
| `ruins` | 4 | 场景/浮石 | `0.020` | 326 / 246 | 4–5 | 石台+断柱+倒伏柱+金片 |
| `pines` | 7 | 场景/浮石 | `0.020` | 164 / 246 | 4 | 2–3 棵三层圆锥松，高 ≤ 0.72 |
| `crystal` | 3 | 场景/浮石 | `0.020` | 270 / 270 | 5 | 扁石座+主副六棱晶 |
| `brazier` | 2 | 场景/浮石 | `0.018` | 472 / 472 | 7 | 无光照 `Flame` + `Glow`（关阴影） |
| `arch` | 2 | 场景/浮石 | `0.020` | 492 / 492 | 5 | 装饰最高面数（492） |
| `chest` | 2 | 场景/浮石 | `0.018` | 356 / 356 | 5 | 拱盖木箱+金箍+金币 |
| `trees` | 4 | 林地可落子格 | `0.015` | 468 / 468 | 4 | 3 格角棒棒糖小树（r>0.36） |
| `desert` | 6 | 荒漠可落子格 | `0.014` | 424 / 352 | 5 | 仙人掌+兽骨 + 2 贴地沙纹（flat） |
| `marsh` | 6 | 沼泽可落子格 | `0.012` | 232–268 / 136 | 4 | 芦苇香蒲 + 贴地水洼/睡莲（flat） |
| `crag` | 4 | 岩台可落子格 | `0.014` | 452–472 / 392 | 3 | 格边矮石沿（h≤0.045）+ 贴地裂纹（flat） |
| `shallows` | 6 | 浅滩可落子格 | `0.010` | 296–344 / 240–288 | 4 | `r=0.40` 鹅卵石 + 贴地水纹（flat） |
| `rock_slab` | 4 | 岩石可落子格 | `0.012` | ≤600 | 3 | 格角平板岩片（h≤0.05）+ 贴地石缝（flat） |
| `fence_x` / `fence_z` | 1 / 1 | 格边栅栏 | `0.014` | 364 / 364 | 4 | 3 立柱（金顶）+ 2 横杆，厚 ≤ 0.05 |
| `bridge` | 1 | 深水木桥 | `0.013` | 452 / 452 | 6 | 7 桥板（y=0）+ 立柱绳栏 |
| `grass` | 4 | 草/土路格角 | `0.010` | 78 / 78 | 3 | 7 片草叶+矮草墩 |
| `pebble` | 3 | 草/土路格角 | `0.010` | 192 / 192 | 3 | 3 颗圆石 |
| `flower` | 3 | 草/土路格角 | `0.007` | 456 / 456 | 4 | 3 朵五瓣小花 |
| `stele` | 2 | 信物遗址西北角 | `0.014` | 120 / 124 | 4 | `v=0` 紫晶，`v=1` 金顶+金宝石；挂在 `Tiles` 下不被信息层压暗 |

---

### C. 地块、崖壁、水体、浮岛、边框与标记网格
- **13 类结构件 `TerrainParts.Kind`**（`PartExport.Run` 烘焙至 `src/godot/parts/terrain_full_art/*.tscn`，全 33 类共 99 份 `.tscn`；运行时经 `TerrainParts.PieceOf` + `Toonify` 替换材质）：
  1. `tile_top` (3)：`LowPolyMesh.BeveledSlab(0.90, 0.12, 0.90, TileBevel=0.038)` + 刻纹。**仅小图使用**；大图流式模式改用无倒角 `BoxMesh(1.0, 0.12, 1.0)`。
  2. `liner` (1)：小图缝隙衬底 `BeveledSlab(1.0, 0.03, 1.0)`。
  3. `side_slope` (2) / `side_cliff` (3)：`LowPolyMesh.Strata`（缓坡 2 带土层，崖壁 2 带岩层+岩缝，h=2 叠两层）。
  4. `bank_lip` (3)：两级岸线泡沫+浅滩带（`BankLipWidth = 0.10`）。
  5. `rim` (3)：已退役。
  6. `zone_strip` (1)：出生区外沿嵌条。
  7. `plate_frame` (2) / `plate_corner` (1)：连体棋盘外框；独立棋盘用 `AddBoardPlates` 四条 `BoxMesh`（出生宽 `0.24`、公共 `0.08`、高 `0.07`）+ 外推描边盒。
  8. `island_layer` (3)、`island_spike` (4)、`cloud` (3)、`islet` (3)。
- **运行时程序化网格（`BoardView*.cs`, `TerrainParts.cs`, `MarkerArt.cs`）**：
  - 高差描边 `EdgeOutlineMesh` / `CornerOutlineMesh`（`ReliefOutlineWidth = 0.035`）、浮岛四层阶梯断崖 `IslandCliffs` + `IslandOutlineWidth = 0.08` 外壳 + `IslandRoots` + `Waterfalls`、`AddWater`（`Toon(DeepWater, specular:true)` + `WaterFlow`）、`RuneRingMesh`、`BoardView.TerrainShadow.cs:AddTerrainRelief`（贴地暗条、3 级台阶、7 种平面 `SurfaceHint` 色块）、`LocalGrid`、`FlagPreview`、`Placeholders`、`CoordinateLabels`（`Label3D`, `Billboard=Disabled`）、`MarkerArt`（`RelicToken`, `InkSlab`, `HullOf`）、`BoardView.SimulShow.cs` 特效节点。

---

## 二、当前着色器、光照与渲染瓶颈（对比 `art/chibi-pieces/reference.png`）

### 引擎与相机配置
- `src/godot/project.godot`：Godot `4.7` Forward Plus，`1600×900`（`canvas_items`, `expand`），MSAA 3D 4x。
- `BoardCamera.cs`：固定 `PitchDegrees = 60°`、`FovDegrees = 54°`、`FarthestCap = 28f`、`NearestSpan = 7f`。

### 光照与环境现状
- 局内主光：`DirectionalLight3D` `(-52, -38, 0)`，暖白 `(255, 238, 200)`，能量 `1.0`，开启阴影（`Parallel2Splits`, Blur `2.2`）。
- 补光：`(-20, 140, 0)`，冷蓝 `(190, 196, 240)`，能量 `0.36`。
- 环境光：**遗留淡暮紫 `(214, 206, 234)`**，能量 `0.50`（chibi-world 段③ 裁决 9 遗留未改，导致阴影偏灰紫而非晴空冷青）。
- 色调映射：`Filmic`（`TonemapWhite = 1.4`）；SSAO 开启（`Radius=0.5`, `Intensity=2.0`）；**Glow 关闭**。
- 仓库内目前仅有 **4 个着色器**：`Visuals.WaterFlow`、`Visuals.Waterfall`、`SkyBackdrop.GradeMaterial`、`SkyBackdrop.ToonMaterial`。其余全部为无贴图纯色 `StandardMaterial3D`。

### 相对 `reference.png` 的主要短板与改进空间
1. **无贴图与生硬二阶 Toon**：`StandardMaterial3D.Toon` + 无 UV 网格导致草地/岩面像塑料块，大图 `BoxMesh` 尤甚；需要支持世界坐标/三平面程序手绘笔触、草叶/石纹纹理、暖亮/冷暗 3 阶色带与菲涅尔轮廓光。
2. **统一粗黑描边与生硬棱线**：所有物体一律 `(28, 24, 30)` 反面壳，锐角盒体法线分裂；`EdgeOutlineMesh` 压边与 `0.24` 宽出生边框过重；可改为随距离夹取屏幕厚度的着色器描边 + 平滑焊接法线 + 暖深墨/材质微调墨色。
3. **关键 C# 耦合陷阱（改自定义 `ShaderMaterial` 前必解）**：
   - **陷阱 1（拾取遮挡失效）**：`BoardView.Picking.cs:344-372` 的 `IsOpaque` / `IsOpaqueMultiMesh` **对任意 `ShaderMaterial` 一律返回 `false`**！若不修改此处判定（改用元数据或自定义不透明集合判定），把地形或棋子换成 `ShaderMaterial` 会静默破坏高台遮挡拾取！
   - **陷阱 2（材质属性改写）**：`BoardView.cs` 中 `_tileMaterials`、`_linerMaterials`、`PreviewGhost`、`Translucent`、`PieceModels.GhostOutline`、`PartExport.ShareMaterials` 均强转 `StandardMaterial3D` 并改 `.AlbedoColor`；需抽象为支持 `ShaderMaterial` 参数（`albedo`/`damp`/`ghost`）的统一更新接口。
   - **陷阱 3（UV 丢失）**：`PieceModels.WithTintedPart` 只复制 `Vertex/Normal/Color/Index`，**会丢弃 `TexUV`**；若 GLB 使用 UV 贴图，必须一并保留并给 `FootRingMesh` 补 UV（或采用世界坐标/三平面 + 顶点色 AO `COLOR_0`）。
   - **陷阱 4（MultiMesh 合批条件）**：`BoardView.PartBatchSet.IsPlainPart` 要求 `MaterialOverlay == null`、`Transparency == 0`、`GetChildCount() == 0` 且无表面覆盖材质。因此使用 `MaterialOverride`（含 `NextPass`）可正常合批，而 `MaterialOverlay` 会破坏合批。
4. **缺少生命感与氛围**：Glow 未开启（火焰/水晶/水面反光平淡）；草树/花/旗帜/火焰完全静止（可用确定性 `TIME` 顶点摆动，配合截图冻结模式）。

---

## 三、不可破坏的几何、玩法与自动守门契约

- **格距与层高（`BoardGeometry.cs`）**：`CellSize = 1.0f`、`TileSize = 0.90f`、`TileHeight = 0.12f`、`LayerHeight = 0.36f`（h=0/1/2 顶面 0.06/0.42/0.78）、`WaterDrop = 0.10f`。
- **坐标映射唯一性（`Godot层不含规则计算Tests.坐标映射在Godot侧唯一`）**：全 `src/godot/scripts/*.cs` 中 `(?:width|height|_width|_height)\s*-\s*1` 只能出现在 `BoardGeometry.cs` 且恰 10 处，`RoundToInt` 只能出现在 `BoardGeometry.cs` 且恰 2 处。
- **规则隔离（`Godot层不含规则计算Tests`, `崖壁阈值唯一Tests`, `新地表判断唯一Tests`）**：Godot 侧仅 `BoardView.cs` 被允许出现 `Surface.Desert|Marsh|Crag|Shallows|Rock` 枚举名，**严禁在新增 `.cs` 脚本中直接写这些枚举名**。
- **可落子格中心留空与棋子占地**：`PLAYABLE` 装饰在 `r < 0.36` 内高度 `<= 0.0072`（`stele <= 0.045`）；棋子半宽 `<= 0.42`，`FootRingOuter = 0.36`，`FootRingSegments = 24` 与 `RUNTIME_RING_TRIS = 96` 同步。
- **拾取与 60° 俯角**：所有描边网格节点名必须保持 `"Outline"`（`PieceModels.IsOutline`）；60° 俯角不可改，保证 `--pick-check` 全格往返通过。
- **16×16 流式区块（`ChunkSide = 16`, `ChunkRadius = 2`）与确定性散列**：大图 `build <= 2s`、`fps >= 30`；渲染禁止用 `Random`，只用确定性坐标散列，不扰动小图 `Variant()` 顺序。
- **灰度与阵营可读性守门**：
  - `新地表的灰度可辨Tests`：正则解析 `TerrainPalette.A` 中 `Color.Color8(R, G, B)` 与 `HighWashHigh`，断言 `Rock` 与 `Road/GrassPatchA/B/C/Marsh` 反照率 Rec.601 灰度差 `>= 13.0`（平地与 `h=2` 均满足；对应渲染后 `>= 17`），8 种地表灰度分档清晰，四阵营领地着色欧氏距离 `>= 45`。
  - `阵营区分不得只依赖颜色Tests` & `六种棋子的轮廓语言Tests`：4 阵营（红三角/蓝塔/金日/紫莲）+ 10 种轮廓 1:1 映射（重点区分铁链/连珠、界碑/堡垒、旗手/匠人）+ `LowPoly.cs` 10 个 `PieceSilhouette` 分支。
  - `禁手标记的远近可辨Tests`、`占位轮廓灰度Tests`、`棋盘台面的可视表现Tests`、`棋盘坐标标注Tests`（禁用 `Billboard`）。

---

## 四、本机工具链与现有验收命令

- **工具路径**：
  - Blender 5.3：`C:/Program Files/Blender Foundation/Blender 5.3/blender.exe`
  - Godot 4.7.2 Mono Console：`D:/software/godot/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64_console.exe`（执行截图/导入时按环境需 `BypassSandbox: true`）
  - .NET SDK：`8.0.425`；Python 含 `PIL` + `numpy`
  - **禁区**：不碰 `src/godot/parts/terrain_plateau_temp/`；跑过 Godot 后注意还原 worktree 中 `.import` 文件的换行符。
- **常用命令（PowerShell）**：
  - 导出棋子：`& $B -b --factory-startup --python tools/blender/chibi_pieces.py -- src/godot/parts/pieces_chibi`
  - 导出地形装饰：`& $B -b --factory-startup --python tools/blender/chibi_terrain.py -- src/godot/parts/terrain_chibi`
  - Godot 导入与编译：`& $G --headless --path src/godot --import`; `dotnet build src/godot/Siege.Godot.csproj -v q`
  - 棋子图库与四阵营对照：`& $G --path src/godot -- "--piece-gallery=$R/..."`; `--piece-gallery-factions`
  - 地形图库与色板对照：`& $G --path src/godot -- "--terrain-gallery=$R/..."`; `--terrain-gallery-variants`; `--palette=A "--surface-swatch=$R/..."`; `"--marker-swatch=$R/..."`
  - 无头拾取与演示：`& $G --headless --path src/godot -- --auto-demo --pick-check`; `-- --auto-demo --rounds=6 --seed=9 --map=link:9:4:l`
  - 远/近景/暂放截图：`--auto-demo --rounds=30 --seed=9 --map=link:9:4:l` 配合 `--shot-cell=BD17 --shot-near`、`--shot-ownership`、`--shot-groups`、`--screenshot=<abs>:300`
