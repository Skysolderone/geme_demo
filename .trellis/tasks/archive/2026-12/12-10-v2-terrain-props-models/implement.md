# C2：v2 地形装饰与地表点缀模型重做——实施清单（Implement）

> 所属父任务：`12-10-visual-redesign-v2` · 本任务：`12-10-v2-terrain-props-models` · 状态：`completed`

---

## 一、实施步骤

1. **升级 `tools/blender/chibi_terrain.py`**：
   - 新增顶点色 AO 烘焙与位置焊接平滑描边 `build_outline()`；
   - 逐一重做 20 类（71 档）装饰与地表点缀造型；
   - 运行 Blender 导出全部 71 个 `.glb`，确保 `OLD_BOUNDS`、格心净空、预算与法线断言全部通过。
2. **更新 `TerrainParts.cs` 与 `TerrainGallery.cs`**：
   - `TerrainParts.cs` 对接 `ToonStylized` 材质与暖晴调色，保证合批条件不被破坏；
   - `TerrainGallery.cs` 补入 `rock_slab` 展示位（不直接引用 `Surface.*` 枚举）。
3. **重导入与验证**：
   - 运行 `--import`、编译、快测、`--pick-check` 与图库/对局近景截图。

---

## 二、验证命令（PowerShell）

```powershell
$B = "C:/Program Files/Blender Foundation/Blender 5.3/blender.exe"
$G = "D:/software/godot/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64_console.exe"
$R = (Get-Location).Path -replace '\\','/'
$O = "$R/art/visual-redesign-v2/terrain-props"

& $B -b --factory-startup --python tools/blender/chibi_terrain.py -- src/godot/parts/terrain_chibi
& $G --headless --path src/godot --import
dotnet build siege.sln
dotnet build src/godot/Siege.Godot.csproj
dotnet test tests/Siege.Core.Tests --filter "Category!=Slow&Category!=Perf"

# 无头拾取与合批核验
& $G --headless --path src/godot -- --auto-demo --pick-check
& $G --headless --path src/godot -- --auto-demo --rounds=6 --seed=9 --map=link:9:4:l

# 视觉验收拍图（非 headless）
& $G --path src/godot -- "--terrain-gallery=$O/terrain-gallery.png"
& $G --path src/godot -- --terrain-gallery-variants "--terrain-gallery=$O/terrain-gallery-variants.png"
python -c "from PIL import Image; Image.open('art/visual-redesign-v2/terrain-props/terrain-gallery.png').convert('L').save('art/visual-redesign-v2/terrain-props/terrain-gallery-gray.png')"
& $G --path src/godot -- --auto-demo --rounds=30 --seed=9 --map=link:9:4:l --shot-cell=BD17 --shot-near "--screenshot=$O/terrain-board-near.png:300"
```

---

## 三、回滚点
- 删除或还原 `src/godot/parts/terrain_chibi/` 即可退回 `terrain_full_art/*.tscn` 样式；代码修改局限在 `chibi_terrain.py`、`Visuals.cs`、`TerrainParts.cs`、`TerrainGallery.cs`。

## 四、C2 交付与验证记录（2026-12-11）
- Blender 5.3 重导 `src/godot/parts/terrain_chibi/*.glb`（20 类共 **71 档**，全数烘焙顶点 AO `COLOR_0.rgb`、微风摆动权重 `COLOR_0.a`、应用 Bevel 修改器并以位置焊接平滑法线外扩 `Line_Hull`，满足 `MAX_BODY = 600`、`MAX_SLOTS = 7`、`OLD_BOUNDS ± 0.006`、`CENTER_CLEAR = 0.36` 及 `inward_parts` 法线朝外检查）：
  - 本体最大三角面数：`trees` 570（全 71 档导出 0 失败，最大槽数 `brazier` 7）。
  - 核心雕塑升级：星形扇贝松针层（`pines`）、平顶削面石脊/玄武岩片（`rock`/`crag`/`rock_slab`）、凹肋古柱（`ruins`）、独立楔形拱石（`arch`）、弧卷火舌+内焰（`brazier`）、防卫木桩栅栏（`fence_x`/`fence_z`）、悬垂绳桥（`bridge`）、八棱仙人掌+渐细沙纹（`desert`）、缺口睡莲+弧弯芦苇（`marsh`）、弧弯草叶与杯状小花（`grass`/`flower`）及浮雕碑柱石碑（`stele`）。
- 运行时与图库改动：
  - `src/godot/scripts/Visuals.cs`：新增 `ToonTerrainShader` / `UnshadedTerrainShader` / `OutlineTerrainShader`（全全同步世界坐标风动顶点位移公式；`OutlineTerrain` 标记 `TransparentMeta` 跳过拾取遮挡）。
  - `src/godot/scripts/TerrainParts.cs`：切换至 `ToonTerrain` / `UnshadedTerrain` / `OutlineTerrain` 与暖晴绘本调色，保留 `PartBatchSet` MultiMesh 100% 合批拓扑。
  - `src/godot/scripts/TerrainGallery.cs`：补齐 `RockSlab`（`rock_slab`），使第 0 档对照图涵盖 19 类（`AllKinds` 全部档含 `fence_x/z` 共 20 类 / 71 档）；仅引用 `Visuals.TileRock`，严守 `新地表判断唯一Tests`。
- 最新验证（全部修改与 Godot 重导完成后执行）：
  - `dotnet build siege.sln --no-restore -v q` 与 `dotnet build src/godot/Siege.Godot.csproj --no-restore -v q`：0 警告、0 错误。
  - `dotnet test tests/Siege.Core.Tests --no-build --filter "FullyQualifiedName~VisualStyleBaseline|FullyQualifiedName~ViewportCamera|FullyQualifiedName~BatchPreview|FullyQualifiedName~Terrain|FullyQualifiedName~MapSelection|FullyQualifiedName~HandInfoPanel|FullyQualifiedName~Settings"`：391 passed, 0 failed, 0 skipped。
  - Godot `--headless --path src/godot -- --auto-demo --pick-check`：退出码 0。
  - Godot `--headless --path src/godot -- --auto-demo --rounds=6 --seed=9 --map=link:9:4:l`：`[flow] 自检 5 条，失败 0 条`、`[camera] 开局对准自检 71 格整格在画面内`、`区块里未合批的装饰累计 0 格`，20 类装饰 0 缺失。
- **收尾补齐（2026-12-11）**：`tools/blender/chibi_terrain.py` 补充雕塑级 `islet_0..2.glb`（3 档，最多 126 三角面、5 材质槽）并在 `TerrainParts.cs` 接入 `ChibiColor` 暖晴色板；重导后 `--auto-demo --pick-check` 确认 `[terrain-chibi] 装饰：卡通 glb 1332 件、回退旧样式 0 件；缺 glb 的档 无`。
  - 非无头图库与对局截图：`terrain-gallery.png`（卡通 glb 19 件/回退 0）、`terrain-gallery-variants.png`（卡通 glb 71 件/回退 0）、`terrain-gallery-gray-small.png`（400×225）、`terrain-board-near.png`（`AK15`）与 `terrain-board-small.png`（`J4`）均已 `read_file` 视觉验收通过。
