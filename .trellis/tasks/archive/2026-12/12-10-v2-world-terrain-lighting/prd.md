# C3：v2 地块崖壁水体浮岛与光照天空重做——PRD

> 所属父任务：`12-10-visual-redesign-v2` · 本任务：`12-10-v2-world-terrain-lighting` · 状态：`completed`

---

## 一、目标与范围

将棋盘地面、缓坡、崖壁、水体、瀑布、浮岛、光照环境与天空背景全面升级为暖晴绘本卡通风格（对标 `art/chibi-pieces/reference.png`），彻底解决当前“地面平坦如塑料块、大图无纹理方盒、淡暮紫环境光压灰画面、高差描边与棋盘边框过重”的视觉割裂。

> **前置依赖**：建议在 `C1`（棋子）与 `C2`（地形装饰）完成或就绪后联调，确保棋子、装饰与地面光照、描边、饱和度完整统一。

### 独占范围
- `src/godot/scripts/TerrainPalette.cs`、`Visuals.cs`（水体/瀑布/光照/世界着色器）
- `src/godot/scripts/BoardView.cs`、`BoardView.TerrainShadow.cs`、`SkyBackdrop.cs`、`SurfaceSwatch.cs`
- 若更新 `terrain_full_art/*.tscn` 几何，须经 `PartExport.cs` 同步重建

---

## 二、需求清单

- **R1 手绘笔触地面与大图无格升级**：引入世界坐标三平面手绘草地/泥土/沙石笔触与微明暗变化，使小图倒角地砖与大图无格地面都呈现绘本水彩/厚涂质感（同时保持大图无格、局部格网只在部署与信息层出现）。
- **R2 崖壁、缓坡与悬草唇边**：`side_slope` 与 `side_cliff` 增加冷暖分层岩面与手绘垂直石缝纹理，崖顶接入自然微凸草唇/石沿，柔化生硬的黑框 `EdgeOutlineMesh` 压边，令 `h=0/1/2` 三档高差清晰且富有绘本立体感。
- **R3 动态手绘水体与岸线泡沫**：升级 `Visuals.WaterFlow` 与 `Visuals.Waterfall`，加入岸线多层白沫环带、清澈浅绿-碧蓝水体渐变与柔和闪光，让河流、湖泊、瀑布与 `reference.png` 的碧蓝水系一致。
- **R4 `TerrainShadow` 融合与棋盘边框轻量化**：替换 `AddSurfaceHint` 的生硬平面矩形贴片，改为与地表材质融合的手绘纹理/柔和边缘印记；优化出生区与公共棋盘边框（减轻 0.24 宽暗红厚条的压迫感，保持出生/公共一眼可分与接缝无缝）。
- **R5 暖晴光照与天空**：将遗留淡暮紫环境光 `(214,206,234)` 改为晴空暖调反射光，微开柔和 `Glow` 提亮水晶/火盆/水光；升级 `SkyBackdrop.cs` 原画调色与 `--sky=toon` 绘本云海天空。
- **R6 硬契约零破坏**：
  - `新地表的灰度可辨Tests`：8 种地表 Rec.601 灰度单调区分，`Rock` 与相邻地表反照率灰度差 `≥ 13.0`（渲染后 `≥ 17`），4 阵营独占着色距离 `≥ 45`。
  - `BoardPlatePalette` 占位轮廓灰度差 `≥ 40`、`禁手标记的远近可辨Tests` 近景标记不变、CoordinateLabels 禁用 Billboard、大图 `build ≤ 2s` & `fps ≥ 30`。

---

## 三、验收标准

- [ ] `dotnet build siege.sln` & `Siege.Godot.csproj` 零警告；`dotnet test`（含 `新地表的灰度可辨Tests`、`棋盘台面的可视表现Tests` 等）全绿。
- [ ] `--auto-demo --pick-check` 退出 0；大图 `--perf-sample=5` 满足 `build ≤ 2s`、`fps ≥ 30`。
- [ ] 产出 `surface-swatch-A.png`、`surface-swatch-A-gray.png`、`board-far.png`、`board-near.png`、`board-ownership.png`、`board-edge-sky.png` 并经确认。
