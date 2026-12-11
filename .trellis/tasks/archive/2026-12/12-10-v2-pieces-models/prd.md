# C1：v2 棋子模型与卡通着色重做——PRD

> 所属父任务：`12-10-visual-redesign-v2` · 本任务：`12-10-v2-pieces-models` · 状态：`completed`

---

## 一、目标与范围

对标 `art/chibi-pieces/reference.png`，彻底重做 10 种棋子（5 名闭盔/工匠 Q 版角色 + 5 座微缩建筑）的 3D 造型、结构细节、顶点 AO 烘焙、平滑描边外壳、定制卡通着色器以及棋子立绘烘焙接口，全面消除当前“基础球柱拼接、塑料纯色、棱角描边断缝”的质感问题。

### 独占范围
- `tools/blender/chibi_pieces.py`
- `src/godot/parts/pieces_chibi/*.glb`
- `src/godot/scripts/PieceModels.cs`、`PieceGallery.cs`、新增棋子空间着色器（如 `src/godot/scripts/ToonShaders.cs`）
- 修复 `src/godot/scripts/BoardView.Picking.cs` 对 `ShaderMaterial` 的不透明遮挡判定

---

## 二、需求清单

- **R1 十种棋子高完成度雕塑重做**：在 60° 俯视角下轮廓鲜明、易混对（铁链/连珠、界碑/堡垒、旗手/匠人）去色小图仍一眼可辨，同时补强比例美感、铆钉/披风/甲片/瓦片/砖石等微缩工艺细节：
  - `basic`（普通子）：圆润厚重盔甲骑士 + 宽边 T 字护目面甲 + 蓬松流线羽缨 + 边缘铆钉圆盾 + 护手短剑。
  - `sentry`（哨兵子）：加强护肩与胸前鸢形小盾，身后双长戟/矛增加戟刃/矛樱垂穗与木纹绑带细节。
  - `bannerman`（旗手子）：长袍骑士 + 黄铜枪尖竖杆 + 带自然波浪褶皱的尖尾战旗（徽记居中展平可读）。
  - `artisan`（匠人）：圆头露脸工匠 + 护目镜/皮帽沿 + 厚皮围裙口袋 + 锻铁双头重锤（金属箍带+木纹斜柄）。
  - `chain`（铁链子）：重装盔甲 + 曲面鸢形盾 + 三节错落立体铁链（加粗环身避免远景断线）+ 多刺大流星锤球。
  - `fortress`（堡垒子）：收腰石砌圆塔 + 挑檐砖石支撑 + 8 垛口带斜顶帽 + 拱形铁钉木门 + 塔身双杆垂旗。
  - `line`（连珠子）：两座对称尖顶角楼（带屋檐与窗洞）+ 中央带垛口与石拱廊的连接城墙 + 正面垂旗。
  - `multiplier`（倍增子）：哥特微缩修道院（人字陡斜坡屋顶+山墙木桁架+尖塔钟楼+四向锐利银色星芒风向标+斜向门楣挂牌）。
  - `synergy`（协同子）：多层阶梯八角符文石坛 + 金/阵营色包边 + 7 根通透感多棱聚能水晶簇 + 前倾底座徽记牌。
  - `boundary`（界碑子）：厚重阶梯底座 + 浮雕弧顶界碑 + 阵营色镶嵌石额与铭文框。
- **R2 顶点 AO 与着色器升级**：Blender 导出时为零件写入平滑顶点色 AO（`COLOR_0` 隐窝/接缝压暗），运行时换用统一的三阶手绘卡通着色器（暖受光/冷阴影/菲涅尔轮廓光/Metal 与 Crystal 高光），描边采用焊接平滑法线 + 距离夹取描边着色器。
- **R3 拾取与硬契约保持**：修复 `BoardView.Picking.cs:IsOpaque`/`IsOpaqueMultiMesh`，确保切换 `ShaderMaterial` 后 `--pick-check` 100% 通过；保留 `FootRingSegments = 24`（96 面）、`MAX_BODY <= 1200`（D1 确认前按此设计）、`MAX_HALF_WIDTH <= 0.42`、`Anchor_Emblem` 契约、`Outline` 节点名。
- **R4 棋子立绘烘焙导出（配合 D5）**：新增命令行入口 `--piece-portraits=<目录>`，为 10 种棋子输出透明背景高精度高角度正交/透视 PNG 立绘（供 `C5` 卡牌使用）。

---

## 三、验收标准

- [ ] Blender 脚本导出 10 个 `.glb` 零报错、零超预算。
- [ ] `dotnet build siege.sln` & `dotnet build src/godot/Siege.Godot.csproj` 零警告；`dotnet test` 全绿。
- [ ] `--auto-demo --pick-check` 退出码 0；删去 `pieces_chibi/` 仍可回退 `.tscn`。
- [ ] 产出 `pieces-gallery.png`、`pieces-gallery-gray.png`、`pieces-gallery-factions.png`、`pieces-board-near.png`、`pieces-staged.png` 并经负责人验收。
