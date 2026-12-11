# C3：v2 地块崖壁水体浮岛与光照天空重做——技术设计（Design）

> 所属父任务：`12-10-visual-redesign-v2` · 本任务：`12-10-v2-world-terrain-lighting` · 状态：`planning`

---

## 一、世界空间手绘地表与崖壁着色器

1. **为什么不用 UV**：`LowPolyMesh` 与大图流式 `BoxMesh` 均无 UV（或动态合批多尺寸），世界坐标三平面（World-space Triplanar / Top-down XZ + Side XY/ZY）是唯一同时适配小图、大图 MultiMesh 与任意拼图的方案。
2. **地表着色器 `TerrainTileShader`**：
   - 顶面（`NORMAL.y > 0.7`）：读取 `u_albedo` 与程序化噪声/笔触叠加，产生 ±4% 柔和水彩明暗起伏（严格控制幅度，防止跨入相邻地表灰度档）；叠加温和的暖金日光 3 阶卡通光照与浅天青冷阴影；
   - **高台提亮与灰阶守门**：`TerrainPalette.A` 的 `Color.Color8(R, G, B)` 与 `HighWashHigh` 被 `新地表的灰度可辨Tests` 正则读取，因此**色板基础反照率档位不动（或微调后确保实测差 ≥ 17、反照率差 ≥ 13）**，手绘纹理只围绕基准色做零均值扰动。
   - 侧面（`side_slope` / `side_cliff`）：根据世界 Y 坐标与水平坐标叠层理岩缝、隐窝阴影与顶部草缘微渗透。
   - **大图合批与拾取兼容**：通过 `MaterialOverride` + `u_damp`（信息层降饱和）更新，不使用 `MaterialOverlay`；配合 `C1` 完成的 `BoardView.Picking.cs:IsOpaque` 修复，确保不透明地面遮挡正常。

---

## 二、水体、高差描边、边框与光照大气

1. **水体与岸线泡沫**：
   - `AddWater` 水面使用半通透渐变水色 `DeepWater` + 岸边浅青提亮，叠加 `Visuals.WaterFlow` 多层次岸线白沫与流动波纹；`Waterfall` 增加顶部浪花泡沫与水柱手绘描边感。
2. **高差描边与棋盘边框柔化**：
   - `TerrainParts.ReliefOutline` 改用暖深墨 `(36,26,28)`，微调 `EdgeOutlineMesh` 压边与 `IslandOutlineWidth` 避免近景发黑；
   - `AddBoardPlates` 出生棋盘框由厚重 `0.24` 宽纯色砖条优化为更精致的镶边/贴地描金线或斜角框（保持出生/公共/占位灰度与高亮契约）。
3. **光照与后处理（`BoardView.cs`）**：
   - 替换淡暮紫环境光 `(214,206,234)` → 晴空柔白 `(182, 214, 236)`（Energy `0.55`），主光 `(255, 241, 208)`（Energy `1.15`），补光 `(148, 190, 232)`（Energy `0.38`）。
   - 开启克制的 `Glow`（Intensity `0.22`, Bloom `0.15`, Threshold `1.05`）仅提亮水晶、火盆焰心与水面反光，避免泛白过曝。
   - 同步微调 `SurfaceSwatch` 灯光与背景使其和局内效果保持一致。
4. **`SkyBackdrop.cs`**：
   - `--sky=image` 优化暖晴绘本色阶与柔和远景雾融；`--sky=toon` 升级多层次手绘感蓬松云朵与远景浮岛剪影。

---

## 三、测试与性能约束

- 不改变 `BoardView.cs` 之外任何脚本对 `Surface.*` 枚举的引用（守住 `新地表判断唯一Tests`）。
- 不动 `DrawPlacementMarks` 近景参数与 `AddPlaceholders` 禁止项。
- 实测大图（150×150）建场 ≤ 2s，静止帧 ≥ 30 fps。
