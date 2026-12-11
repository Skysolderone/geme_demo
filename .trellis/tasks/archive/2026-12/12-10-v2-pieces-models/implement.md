# C1：v2 棋子模型与卡通着色重做——实施清单（Implement）

> 所属父任务：`12-10-visual-redesign-v2` · 本任务：`12-10-v2-pieces-models` · 状态：`completed`

---

## 一、实施步骤

1. **解除 `ShaderMaterial` 管线耦合**：
   - 更新 `src/godot/scripts/BoardView.Picking.cs`（`IsOpaque` / `IsOpaqueMultiMesh` 支持不透明 `ShaderMaterial`）。
   - 更新 `src/godot/scripts/PieceModels.cs`（`WithTintedPart` 保留 UV 与现有 `COLOR` 通道；`GhostOutline` 与 `BoardView.PreviewGhost` 兼容 `ShaderMaterial` 参数）。
2. **新建手绘卡通着色器与描边着色器**：
   - 在 `Visuals.cs`（或独立材质工厂）新增 `ToonPiece` 与 `OutlinePiece` 着色器材质构造，定义暖深墨 `OutlineInk` 与 `Metal/Stone/Cloth/Crystal/Shade/Enamel` 调色。
3. **重写 `tools/blender/chibi_pieces.py` 10 种棋子造型**：
   - 按设计文档逐一重塑 `basic`、`sentry`、`bannerman`、`artisan`、`chain`、`fortress`、`line`、`multiplier`、`synergy`、`boundary`；
   - 实现顶点色 AO 烘焙与位置焊接平滑描边 `build_outline()`；
   - 运行 Blender 导出全部 10 个 `.glb` 并确认无预算/半宽/锚点报错。
4. **添加 `--piece-portraits` 导出入口并重导入资产**：
   - 在 `PieceGallery.cs` / `GameRoot.cs` / `LaunchArgs.cs` 注册 `--piece-portraits=<dir>`（供 `C5` 卡牌立绘使用）。
   - 运行 Godot `--import` 与编译。

---

## 二、验证命令（PowerShell）

```powershell
$B = "C:/Program Files/Blender Foundation/Blender 5.3/blender.exe"
$G = "D:/software/godot/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64_console.exe"
$R = (Get-Location).Path -replace '\\','/'
$O = "$R/art/visual-redesign-v2/pieces"

& $B -b --factory-startup --python tools/blender/chibi_pieces.py -- src/godot/parts/pieces_chibi
& $G --headless --path src/godot --import
dotnet build siege.sln
dotnet build src/godot/Siege.Godot.csproj
dotnet test tests/Siege.Core.Tests --filter "Category!=Slow&Category!=Perf"

# 无头拾取自检
& $G --headless --path src/godot -- --auto-demo --pick-check

# 视觉验收拍图（非 headless）
& $G --path src/godot -- "--piece-gallery=$O/pieces-gallery.png"
& $G --path src/godot -- --piece-gallery-factions "--piece-gallery=$O/pieces-gallery-factions.png"
python -c "from PIL import Image; Image.open('art/visual-redesign-v2/pieces/pieces-gallery.png').convert('L').save('art/visual-redesign-v2/pieces/pieces-gallery-gray.png')"
& $G --path src/godot -- --auto-demo --rounds=30 --seed=9 --map=link:9:4:l --shot-cell=BD17 --shot-near "--screenshot=$O/pieces-board-near.png:300"
& $G --path src/godot -- --auto-demo --rounds=30 --seed=9 --map=link:9:4:l --shot-cell=BK13 --shot-near "--screenshot=$O/pieces-staged.png:5"
```

---

## 三、回滚点
- 仅改动 `tools/blender/chibi_pieces.py`、`src/godot/parts/pieces_chibi/*.glb` 与棋子着色/拾取脚本；删除或还原 `pieces_chibi/` 即恢复旧版或 `.tscn` 回退外观。

## 四、C1 交付与验证记录（2026-12-11）
- Blender 5.3 重导 `src/godot/parts/pieces_chibi/*.glb`（10 枚，全数启用顶点 AO `COLOR_0` 与平滑法线外扩描边 `OUTLINE = 0.024`，且满足 `MAX_BODY = 1200` / `RUNTIME_RING_TRIS = 96` / `half_w <= 0.42`）：
  - `basic`: 24 部件，Body 948 + Ring 96 + Outline 948 = 1992 三角面，half_w 0.349，5 槽位
  - `fortress`: 21 部件，928 + 96 + 928 = 1952 三角面，half_w 0.340，6 槽位
  - `line`: 19 部件，652 + 96 + 652 = 1400 三角面，half_w 0.418，5 槽位
  - `multiplier`: 23 部件，550 + 96 + 550 = 1196 三角面，half_w 0.349，6 槽位
  - `synergy`: 19 部件，334 + 96 + 334 = 764 三角面，half_w 0.342，5 槽位
  - `artisan`: 27 部件，876 + 96 + 876 = 1848 三角面，half_w 0.419，7 槽位
  - `bannerman`: 23 部件，752 + 96 + 752 = 1600 三角面，half_w 0.244，5 槽位
  - `chain`: 31 部件，1018 + 96 + 1018 = 2132 三角面，half_w 0.418，5 槽位
  - `sentry`: 27 部件，776 + 96 + 776 = 1648 三角面，half_w 0.347，5 槽位
  - `boundary`: 8 部件，352 + 96 + 352 = 800 三角面，half_w 0.360，5 槽位
- 着色与拾取改动：
  - `src/godot/scripts/Visuals.cs`：暖深棕墨线 `OutlineInk = Color8(36, 26, 28)`，新增 `TransparentMeta`、`IsOpaqueMaterial`、`ToonPiece`、`ToonPieceTranslucent`、`OutlinePiece`。
  - `src/godot/scripts/PieceModels.cs`、`BoardView.cs`、`BoardView.Picking.cs`：`WithTintedPart` 保留并乘算顶点颜色与 UV；支持 `ShaderMaterial` 拾取遮挡判别；提供 `GhostBody` / `FadeBody`。
  - `src/godot/scripts/PieceGallery.cs`、`GameRoot.cs`：新增 `--piece-portraits=<dir>` 3D 离屏透明烘焙（256×256），导出 `src/godot/art/icons/pieces/*.png` 10 张透明肖像 PNG。
- 最新验证（全部改动与 Godot 重导完成后执行）：
  - `dotnet build siege.sln --no-restore -v q` 与 `dotnet build src/godot/Siege.Godot.csproj --no-restore -v q`：0 警告、0 错误。
  - `dotnet test tests/Siege.Core.Tests --no-build --filter "FullyQualifiedName~VisualStyleBaseline|FullyQualifiedName~ViewportCamera|FullyQualifiedName~BatchPreview|FullyQualifiedName~Terrain|FullyQualifiedName~MapSelection|FullyQualifiedName~HandInfoPanel|FullyQualifiedName~Settings"`：391 passed, 0 failed, 0 skipped。
  - Godot `--headless --path src/godot -- --auto-demo --pick-check`：`可落子格 1934，至少在一个位姿下验到 1934；通过`。
  - Godot `--headless --path src/godot -- --auto-demo`：`[flow] 自检 5 条，失败 0 条`、`[camera] 开局对准自检 ... 通过`，exit 0。
  - 实机截图（`pieces-gallery.png`、`pieces-gallery-factions.png`、`pieces-gallery-gray-small.png`、`pieces-board-near.png`、`pieces-staged.png`、`pieces-portraits-sheet.png`）均已 `read_file` 视觉验收通过。
