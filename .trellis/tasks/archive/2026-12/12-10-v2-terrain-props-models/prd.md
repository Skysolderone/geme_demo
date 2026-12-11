# C2：v2 地形装饰与地表点缀模型重做——PRD

> 所属父任务：`12-10-visual-redesign-v2` · 本任务：`12-10-v2-terrain-props-models` · 状态：`completed`

---

## 一、目标与范围

对标 `art/chibi-pieces/reference.png`，全面升级 `tools/blender/chibi_terrain.py` 全部 20 类 / 71 档地形障碍、地表点缀、桥栅栏与遗迹石碑的 3D 模型造型，加入顶点色 AO、自然层叠枝叶、手绘感石材倒角、平滑描边外壳及微风摇曳权重，并在 `TerrainGallery.cs` 中补齐遗漏的 `rock_slab`。

### 独占范围
- `tools/blender/chibi_terrain.py`
- `src/godot/parts/terrain_chibi/*.glb`
- `src/godot/scripts/TerrainParts.cs`、`TerrainGallery.cs`

---

## 二、需求清单

- **R1 20 类装饰雕塑级重做**：
  - **大型障碍/浮石装饰（7 类）**：`rock`（层次化圆润岩块+细腻苔藓/双晶嵌石）、`ruins`（风化神庙断柱+藤蔓苔藓+倒伏柱鼓）、`pines`（饱满错层圆锥松针簇+粗壮根部树干，更贴近 `reference.png` 右上角松林）、`crystal`（多晶面聚能紫晶簇+石座）、`brazier`（石刻火盆+火焰内外层）、`arch`（风化古石拱门+楔形拱心石+苔藓）、`chest`（包金木宝箱+锁扣+散落金币）。
  - **可落子地表点缀（6 类，严格遵守 `r < 0.36` 格心留空）**：`trees`（圆润多层棒棒糖小树林冠）、`desert`（带棱纹的仙人掌+红花+兽骨+柔和沙纹）、`marsh`（不规则水洼+睡莲+挺拔芦苇香蒲簇）、`crag`（与地砖融为一体的贴边石脊块与细缝）、`shallows`（圆润鹅卵石+弧形波纹）、`rock_slab`（层次化平板玄武岩片+石缝）。
  - **设施与格角小件（7 类）**：`fence_x`/`fence_z`（立柱削尖木桩+横梁铆钉）、`bridge`（弧度木拱桥面+立柱金帽+下垂绳栏）、`grass`（丰满交错草簇）、`pebble`（圆润鹅卵石组）、`flower`（立体花萼+五瓣小花）、`stele`（雕花遗迹石碑+镶嵌宝石，稀有款带金顶）。
- **R2 顶点 AO、风吹权重与材质兼容**：在顶点色写入 AO 与风动遮罩（例如树冠/草叶/芦苇顶部微风摆动权重），运行时兼容 `ToonStylized` 着色器与 `BoardView.PartBatchSet` MultiMesh 合批（0 未合批）。
- **R3 `TerrainGallery.cs` 补齐 `rock_slab`**：使 19/20 类（含 `rock_slab`）全部进入图库对照页。
- **R4 硬校验不放水**：`check_variants()`、`OLD_BOUNDS ± 0.006`、`CENTER_CLEAR = 0.36`（`z <= 0.0072` / `stele <= 0.045`）、`inward_parts()` 法线朝外、`MAX_BODY <= 600`、`MAX_SLOTS <= 7` 全部自动校验通过。

---

## 三、验收标准

- [ ] Blender 导出 71 个 `.glb` 零失败、零超限。
- [ ] `dotnet build siege.sln` & `Siege.Godot.csproj` 零警告；`dotnet test` 全绿。
- [ ] `--auto-demo --pick-check` 退出 0；日志 `[terrain-chibi]` 回退旧样式 0 件、未合批装饰 0 格。
- [ ] 产出 `terrain-gallery.png`、`terrain-gallery-variants.png`、`terrain-gallery-gray.png`、`terrain-board-near.png` 经确认验收。
