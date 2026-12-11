# C5：v2 全游戏界面重构——PRD

> 所属父任务：`12-10-visual-redesign-v2` · 本任务：`12-10-v2-ui-screens-overhaul` · 状态：`completed`

---

## 一、目标与范围

基于 `C4` 的手绘羊皮纸/深板岩木/黄铜徽章 UI 设计系统与 `C1` 的高精度棋子立绘，全面重构《围杀》全部 15 个界面与弹窗（覆盖经典模式与新玩法 Simul v0.1），消灭所有硬编码深蓝 `StyleBoxFlat` 绕过与浅底对比度陷阱，提升信息可读性与桌面策略卡牌质感。

> **前置依赖**：强依赖 `C4`（`Ui.cs` 主题与 9-slice 资产）；`C1` 棋子立绘到位后可接入卡牌立绘（若提前开发可先用 `PieceIcon` 回退，立绘合入后自动切换）。

### 独占范围
- `src/godot/scripts/Hud*.cs`（`Hud.cs`、`Hud.PowerCard.cs`、`Hud.MapSelect.cs`、`Hud.Settings.cs`、`Hud.Menu.cs`、`Hud.Carry.cs`、`Hud.Simul.cs`、`Hud.SimulRecruit.cs`、`Hud.SimulRelics.cs`、`Hud.SimulSettlement.cs`、`Hud.SimulEndgame.cs`）
- `src/godot/scripts/Minimap.cs`、`MapThumbnail.cs`、`PowerBuildFx.cs`
- 同步更新受布局/色值正则约束的测试：`tests/Siege.Core.Tests/VisualStyleBaseline/信息面板分列Tests.cs`、`HandInfoPanel/手牌效果说明Tests.cs`、`HandInfoPanel/征募面板可收起Tests.cs`

---

## 二、需求清单（逐界面全覆盖）

- **R1 核心对局 HUD 重构（`Hud.cs`, `Hud.PowerCard.cs`, `Hud.Simul.cs`, `Minimap.cs`）**：
  - **左上状态块**：深板岩木回合铭牌（突出大回合数字与阶段名，配大号黄铜徽章）+ 暖羊皮纸个人势力卡片（加粗深墨大数字，预演预测套深底胶囊避免近白文字发淡）。
  - **顶中行动顺序条**：深板岩木缎带条 + 圆形纹章徽记 + 铜色箭头分隔；新玩法军旗调序条同步换肤。
  - **右上菜单与势力排名**：堆叠式深板岩木+黄铜边排名胶囊（皇冠/名次标、阵营纹章、右对齐加粗势力、本机左侧标记），左侧紧邻精致木纹齿轮「菜单」按钮（互不重叠）；下方「批次预演」改为清晰分区羊皮纸面板。
  - **底部横向手牌卡牌区（配合 D4）**：把原本左下竖向 44px 纯文字列表重构为**底部横向插画卡牌排布**（经典与新玩法共用：卡牌内含棋子立绘、左上角库存角标、名称与简明效果条；选中卡牌上浮 + 金边发光；经典弃牌警告走赤陶红框）。
  - **底部信息层工具条**：收拢为不遮挡手牌与近边坐标标注的紧凑深木胶囊条。
  - **右下角动作区与小地图**：暖羊皮纸部署面板（清晰额度 + 青蓝斜切主按钮「确认落子 / 提交」+ 木边次级按钮）+ 铜框/木框小地图（`Minimap.Backdrop` 替换为暖羊皮纸地图纸感底色）。
- **R2 新玩法左侧竖向信物栏与信物弹窗（`Hud.SimulRelics.cs`, 配合 D6）**：
  - 局内常驻左侧紧凑竖向木框 5 槽（顶部 2 安全槽带黄铜锁标、底部 3 槽，展示已装入信物图标/缩写）；点击任一槽或「信物 [R]」打开完整羊皮纸/木框拖拽配置弹窗。
- **R3 盲盒翻牌与经典征募（`Hud.SimulRecruit.cs`, `Hud.cs`）**：
  - 彻底清除 `Hud.SimulRecruit.cs` 硬编码深蓝 `StyleBoxFlat`；改为暖羊皮纸+木框+火漆卡背盲盒牌面、品质彩带徽章与棋子立绘正面，保留三阶段入场横幅与翻牌缩放动画。
  - 经典征募弹窗与手牌信息弹窗（`H` 键）同步改用插画卡牌/徽章列表。
- **R4 首页与大图缩略插旗（`Hud.MapSelect.cs`, `MapThumbnail.cs`）**：
  - 左侧新局面板重制为羊皮纸卷轴风格（玩法卡片、人数/难度木钮、尺寸/种子/只读档案条、固定青蓝底栏「开始」）；
  - 严格遵守 `首页布局Tests.cs`（**零出现 `棋盘|棋子|大回合`**），1600×900 完整可见，游离节点增量 = 0；大图缩略图框同步换暖地图边框。
- **R5 设置、局内菜单、带入与结算（`Hud.Settings.cs`, `Hud.Menu.cs`, `Hud.Carry.cs`, `Hud.SimulSettlement.cs`, `Hud.SimulEndgame.cs`）**：
  - 全量迁移至 `Ui.cs` 统一羊皮纸/深板岩木主题，清除 `Hud.SimulSettlement.cs` 硬编码深蓝气泡与汇总卡；
  - 解决浅底 8 处对比度陷阱（`_turnSummary`、`_cardForecastMain`、`FactionInkOnPaper` 等）。
- **R6 守门测试同步与保留**：保留“不拼文字 / 第一参数白名单 / 零规则计算 / 禁用词”全部铁律，仅同步受颜色令牌（`Ui.PanelBorder` → 新高亮令牌）或卡牌控件/锚点变化影响的正 则与结构断言，并做变异验证。

---

## 三、验收标准

- [ ] `dotnet build siege.sln` & `Siege.Godot.csproj` 零警告；`dotnet test` 全绿。
- [ ] 全套 Godot 无头自检退出 0：`--auto-demo`、`--auto-demo --pick-check`、`--map-select --auto-demo`、`--auto-demo --rounds=0 --seed=5`、`--simul-check --map=link:1:4`、`--auto-demo --home-check`。
- [ ] 全套 11 张界面截图产出并经负责人看图确认（1600×900 下无遮挡、无截断、对比度清楚）。
