# C5：v2 全游戏界面重构——实施清单（Implement）

> 所属父任务：`12-10-visual-redesign-v2` · 本任务：`12-10-v2-ui-screens-overhaul` · 状态：`completed`

---

## 一、已实施改造

1. **核心对局 HUD 与底部横向卡牌重做**：
   - 更新 `Hud.cs`、`Hud.PowerCard.cs`、`Hud.Simul.cs`、`Minimap.cs`：完成深板岩木顶条（`TurnBanner` / `OrderBar`）与右上 `RankPanel`、羊皮纸势力卡（`_powerCard`）与随内容自适应展开的 `批次预演`（`_previewPanel`）、底部横向手绘插画卡牌（`128×132` 含 `54px` 3D 烘焙立绘与选中抬升）、紧凑底部信息层条与羊皮纸-海图色温小地图。
   - 使用 C1 导出的 `res://art/icons/pieces/*.png` 3D 烘焙立绘。
2. **新玩法左侧木框信物栏与盲盒翻牌重做**：
   - 更新 `Hud.SimulRelics.cs` 与 `Ui.cs`：左侧常驻 5 槽紧凑木框信物带（`58×44`，避开底部手牌区与信息层），弹窗加高以完整容纳底部 `信物 [R]` 主按钮，并放大木槽顶部内边距使 `安全槽 1/2` 避开黄铜锁扣。
   - 更新 `Hud.SimulRecruit.cs`：移除全部深蓝 `StyleBoxFlat`，改用暖棕暗幕 + `PanelTier.Secondary` 顶部条 + 木雕卡背/蜡封 + 羊皮纸/品质边框 + `52px` 3D 立绘卡面。
3. **首页、带入、设置、菜单与结算界面全量迁入新主题**：
   - 更新 `Hud.MapSelect.cs`、`MapThumbnail.cs`、`Hud.Carry.cs`、`Hud.Settings.cs`、`Hud.Menu.cs`、`Hud.SimulSettlement.cs`、`Hud.SimulEndgame.cs`；
   - 修复浅羊皮纸底高对比色与 `ShowSupply` 在 `1600×900` 下的滚动布局，并保持 `Hud.MapSelect.cs` / `Hud.Settings.cs` / `Hud.Carry.cs#ShowSupply` 中 `棋盘|棋子|大回合` 零命中。
4. **测试同步与截图验收**：
   - 更新 `tests/Siege.Core.Tests/VisualStyleBaseline/信息面板分列Tests.cs` 中 4 处深底高对比色正则（同步 `SecondaryMutedText` / `PanelTop` / `SecondaryText`）。

---

## 二、验证记录（最终微调后复跑）

- **构建**：
  - `dotnet build siege.sln -v q`：0 警告、0 错误。
  - `dotnet build src/godot/Siege.Godot.csproj --no-restore -v q`：0 警告、0 错误。
- **全量快速单元测试与 OpenSpec（最终收尾后）**：
  - `dotnet test tests/Siege.Core.Tests/Siege.Core.Tests.csproj -c Release --no-build --filter "Category!=Slow&Category!=Perf"`：**2382 通过、0 失败、1 既有跳过**（总计 2383）。
  - `openspec validate --specs --strict`：**35/35 全部通过**（已补全 `simultaneous-round/spec.md` 中 21 处 `SHALL` 关键字）。
- **无头探针**：
  - 最终收尾后实测：`--auto-demo --pick-check`（退出 0，1934/1934，且 `[terrain-chibi]` 卡通 glb 1332 件、回退 0 件、缺 glb 档 无）；`--simul-check --map=link:1:4` 与 `--simul-check --map=link:1:2`（新增 `TryStageCheckRelic` 自检步骤后均退出 0、`失败 0 条；通过`）；此前还跑通 `--auto-demo --home-check`（0）、`--simul --auto-demo --rounds=6 --map=link:1:4`（0）、`--auto-demo`（0）、`--map-select --auto-demo`（0）。
- **非无头验收截图（15 张，均存放在 `art/visual-redesign-v2/screens/` 并已视觉检查）**：
  - `home-large.png`、`home-small.png`、`settings.png`、`supply.png`
  - `hud-classic.png`、`hud-hand-info.png`、`hud-menu.png`、`hud-result.png`、`recruit-classic.png`、`recruit-classic-collapsed.png`
  - `hud-simul.png`、`recruit-blindbox.png`（新增 `--simul-recruit` 实机翻牌+卡背验收）、`relic-slots.png`、`simul-endgame.png`、`settlement-show.png`

---

## 三、回滚点
- 本任务仅修改 `src/godot/scripts/Hud*.cs`、`Ui.cs`、`Minimap.cs`、`MapThumbnail.cs` 与 `信息面板分列Tests.cs`，独立改动可整体回滚而不影响 `C1`–`C4`。
