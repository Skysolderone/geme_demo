# C3：v2 地块崖壁水体浮岛与光照天空重做——实施清单（Implement）

> 所属父任务：`12-10-visual-redesign-v2` · 本任务：`12-10-v2-world-terrain-lighting` · 状态：`in_progress`

---

## 一、实施步骤

1. **构建世界空间地表/崖壁/浮岛卡通着色器**：
   - 在 `Visuals.cs` 新增世界空间手绘笔触卡通着色器（支持 `u_albedo` / `u_damp` / 顶点色）。
   - 改造 `BoardView.cs` 中 `_tileMaterials`、`_surfaceMaterials`、`_linerMaterials`、`TerrainParts.Toonify` 的材质管理与信息层降饱和同步。
2. **升级水体、瀑布、岸线泡沫与 `TerrainShadow`**：
   - 升级 `Visuals.WaterFlow`、`Visuals.Waterfall` 着色器；
   - 优化 `BoardView.TerrainShadow.cs` 表面纹理融合，柔化 `AddBoardPlates` 与高差描边。
3. **调优日光、晴空环境光、Glow 与 `SkyBackdrop.cs`**：
   - 更新 `BoardView.cs` 灯光/环境光/Glow 参数；升级 `SkyBackdrop.cs` 两种模式。
4. **全量灰度、色差、拾取与性能自检**。

---

## 二、验证命令（PowerShell）

```powershell
$G = "D:/software/godot/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64_console.exe"
$R = (Get-Location).Path -replace '\\','/'
$O = "$R/art/visual-redesign-v2/world"

dotnet build siege.sln
dotnet build src/godot/Siege.Godot.csproj
dotnet test tests/Siege.Core.Tests --filter "Category!=Slow&Category!=Perf"

# 拾取与大图性能
& $G --headless --path src/godot -- --auto-demo --pick-check
& $G --headless --path src/godot -- --auto-demo --pick-check --seed=5 --map=link:5:4:l --rounds=1 --mute --no-carry
& $G --path src/godot -- --auto-demo --map=link:7:4:l --rounds=1 --mute --no-carry "--screenshot=$O/perf-large.png:8" --perf-sample=5

# 色板、远近景与天空对照截图
& $G --path src/godot -- --palette=A "--surface-swatch=$O/surface-swatch-A.png"
python -c "from PIL import Image; Image.open('art/visual-redesign-v2/world/surface-swatch-A.png').convert('L').save('art/visual-redesign-v2/world/surface-swatch-A-gray.png')"
& $G --path src/godot -- --palette=A --sky=image --auto-demo --rounds=30 --seed=9 --map=link:9:4:l "--screenshot=$O/board-far.png:300"
& $G --path src/godot -- --palette=A --sky=image --auto-demo --rounds=30 --seed=9 --map=link:9:4:l --shot-cell=BD17 --shot-near "--screenshot=$O/board-near.png:300"
& $G --path src/godot -- --palette=A --sky=image --auto-demo --rounds=30 --seed=9 --map=link:9:4:l --shot-ownership "--screenshot=$O/board-ownership.png:300"
& $G --path src/godot -- --palette=A --sky=toon --auto-demo --rounds=30 --seed=9 --map=link:9:4:l --shot-cell=BO60 "--screenshot=$O/board-edge-sky.png:300"
```

---

## 三、回滚点
- 纯代码与着色器改造，不涉及 Core 规则，按分支 git revert 即可回滚。

## 四、C3 交付与验证记录（2026-12-11）
- 世界着色器与地表/崖壁/水体升级（`src/godot/scripts/Visuals.cs`）：
  - 新增 `ToonSurfaceShader` / `ToonSurface`（世界坐标 XZ+斜向手绘笔触零均值扰动 + 三阶暖阳/天青暗部卡通光照）、`ToonCliffShader` / `ToonCliff`（陡崖水波岩层理 + 垂直裂隙 + 顶沿柔亮）、`ToonWaterShader` / `ToonWater`（碧蓝-浅青波动水体 + 卡通高光）及 `SetAlbedo` 统一改色接口（适配信息层降饱和）。
  - 升级 `WaterFlow`（双股手绘白沫浪带 + 闪光）与 `Waterfall`（顶部浪冠白沫 + 多层垂落水花条纹）。
- 轮廓、浮石与世界场景升级（`TerrainParts.cs`、`BoardView.cs`、`BoardView.TerrainShadow.cs`、`SurfaceSwatch.cs`、`SkyBackdrop.cs`）：
  - `ReliefOutlineWidth` `0.035f -> 0.026f`，`IslandOutlineWidth` `0.08f -> 0.055f`；新增 `ToonifyIslet` 为 50 座岛外浮石统一挂载 `ToonSurface` + `ToonCliff`，并维持 `PartBatchSet` 0 未合批。
  - `BoardView.cs`：清理遗留暮紫环境光 `(214,206,234)` → 晴空淡天青 `(182,214,236)`，暖白主光 `(255,242,212)` 能量 `1.08f`，开启柔和 `Glow`（`0.22f` / bloom `0.15f` / threshold `1.05f`）；出生棋盘边框收窄为 `0.13f`、高度降至 `0.042f`、阵营深染放亮至 `Darkened(0.32f)` 并配 `0.02f` 描边。
  - `BoardView.TerrainShadow.cs`：崖脚阴影改冷青灰透叠，楼梯踏面改为暖砂岩，地表暗示纹路柔和融合。
  - `SkyBackdrop.cs`：`--sky=image` 优化暖晴云冠高光与地平线青 mist；`--sky=toon` 升级双层蓬松卡通云海、远景浮岛剪影及柔蓝细勾边（`cloud_rim (0.54,0.74,0.90)`）。
- 最新验证（全部修改完成后执行）：
  - `dotnet build siege.sln --no-restore -v q` 与 `dotnet build src/godot/Siege.Godot.csproj --no-restore -v q`：0 警告、0 错误。
  - `dotnet test tests/Siege.Core.Tests --no-build --filter "FullyQualifiedName~VisualStyleBaseline|FullyQualifiedName~ViewportCamera|FullyQualifiedName~BatchPreview|FullyQualifiedName~Terrain|FullyQualifiedName~MapSelection|FullyQualifiedName~HandInfoPanel|FullyQualifiedName~Settings"`：**391 passed, 0 failed, 0 skipped**。
  - Godot `--headless --path src/godot -- --auto-demo --pick-check`（默认小图）与 `--seed=5 --map=link:5:4:l`（大图）：均退出码 `0`、`通过`、失败 `0`。
  - 大图性能 `--perf-sample=5`（`link:7:4:l`，4096 格）：`[build] 建场景 925 ms`（≤ 2000 ms），`[perf-steady]` 平均 **59.7 帧/秒**（≥ 30 fps）。
  - `surface-swatch-A.png` 实测灰度/色差指标：`rock_flat_gap = 20.7`（≥ 17）、`rock_h2_gap = 22.3`（≥ 17）、`rock_min_faction_dist = 129.1`（≥ 45）。
  - 全部 7 张截图（`surface-swatch-A.png`、`surface-swatch-A-gray.png`、`board-far.png`、`board-near.png`、`board-ownership.png`、`board-edge-sky.png`、`perf-large.png`）已 `read_file` 视觉验收通过。
