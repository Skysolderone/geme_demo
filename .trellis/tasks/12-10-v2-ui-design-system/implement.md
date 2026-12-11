# C4：v2 手绘羊皮纸木框 UI 设计系统与规范测试重构——实施清单（Implement）

> 所属父任务：`12-10-visual-redesign-v2` · 本任务：`12-10-v2-ui-design-system` · 状态：`in_progress`（待视觉签收）

---

## 一、实施记录

1. **OpenSpec + Presentation 令牌 + 单元测试与变异验证**：
   - 更新 `openspec/specs/visual-style-baseline/spec.md` `Requirement: UI 风格约束`（双材质暖羊皮纸 × 深板岩木 + 四方浅底可读性约束），`openspec validate visual-style-baseline --type spec --strict` 通过；
   - 更新 `src/Siege.Presentation/Style/VisualBaseline.cs`（`UiTheme` 全整型令牌 + `UiTheme.FactionInkOnPaper(PlayerId)`）、`UiThemeLevels.cs`（扩展 `PanelTier` 为 5 级：`Primary/Secondary/Hint/Card/WoodSlot`，更新 `PanelStyleOf` 与 `ButtonStyleOf` 语义色彩，保持全项目零浮点）、`src/Siege.Presentation/Recruit/CardQuality.cs`（四档品质色重配为暖纸火漆色板，计时参数零改动）；
   - 更新 `UI风格约束Tests.cs`、`基础主题移植Tests.cs`、`盘面标注避让与对比Tests.cs`；
   - **变异验证 M-UI1**：将 `UiTheme.PanelFill.A` 临时改为 `255` 运行 `UI风格约束Tests` → 红 1（预期拦截）；恢复为 `245` 后重跑转绿；
   - 全量定向测试（`VisualStyleBaseline|BatchPreview|Simul`）**478/478 通过**（含零浮点 IL 扫描与源码扫描）。
2. **确定性 9-Slice 手绘贴图生成器**：
   - 新增 `tools/ui/generate_ui_textures.py`（Python 3 + Pillow/NumPy，固定随机种子 42，2x 超采样 Lanczos 缩采样），确定性输出 39 张 `src/godot/art/ui/*.png`；
   - 运行 Godot `--headless --path src/godot --import` 全部 39 张贴图导入完成。
3. **控件工厂与图标升级**：
   - 升级 `src/godot/scripts/Ui.cs`：全控件切换至 `StyleBoxTexture` 9-Slice（覆盖 5 级面板、卡背、安全/临时信物木槽、3 语义 × 5 状态按钮、选中状态、输入框、下拉列表与 `PopupMenu`、滑条、进度条、滚动条、手绘菱花分割线、`TooltipPanel`/`TooltipLabel`），淘汰旧版深海蓝 `InkRimBox` 绕过（统一收归羊皮纸 9-Slice）；
   - 重绘 `src/godot/scripts/EmblemIcon.cs`：暖咖墨外圈 + 倒角黄铜八角托盘 + 深板岩木内芯 + 微浮雕阵营纹章；
   - 升级 `src/godot/scripts/PieceIcon.cs`：大尺寸与 `Portrait(...)` 优先显示 C1 烘焙高精 3D 透明 PNG 立绘（带羊皮纸胡桃木相框），小尺寸或按需走 `CreateVector(...)` 双层墨线矢量回退；
   - 扩展 `src/godot/scripts/UiGallery.cs`：双栏 1600×900 总览布局。
4. **实机渲染与冒烟验收**：
   - `dotnet build siege.sln` & `src/godot/Siege.Godot.csproj` 零警告零错误；
   - 非无头 `--ui-gallery` 生成 `art/visual-redesign-v2/ui/ui-gallery-v2.png`（1600×900，视觉检查零裁剪/零拉伸畸变）；
   - 无头 `--map-select --auto-demo` 与 `--auto-demo --pick-check`（1934/1934 可落子格全部往返通过）退出码均为 0。

---

## 二、验证命令（PowerShell 5.1）

```powershell
$env:APPDATA = "e:\wws\geme_demo\src\godot"
$G = "D:/software/godot/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64_console.exe"
$R = "e:/wws/geme_demo"
$O = "$R/art/visual-redesign-v2/ui"

openspec validate visual-style-baseline --type spec --strict
python tools/ui/generate_ui_textures.py --out src/godot/art/ui
& $G --headless --path src/godot --import
dotnet build siege.sln -v q
dotnet build src/godot/Siege.Godot.csproj -v q
dotnet test tests/Siege.Core.Tests --no-build --filter "FullyQualifiedName~VisualStyleBaseline|FullyQualifiedName~BatchPreview|FullyQualifiedName~Simul" -v minimal
& $G --path src/godot -- "--ui-gallery=$O/ui-gallery-v2.png"
& $G --headless --path src/godot -- --map-select --auto-demo
& $G --headless --path src/godot -- --auto-demo --pick-check
```

---

## 三、回滚点
- 贴图集中在 `src/godot/art/ui/` 与 `tools/ui/`；Presentation/Godot 样式修改均可在分支内独立回退，暂未执行 `git commit`。
