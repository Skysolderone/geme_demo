using System.Collections.Immutable;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using Siege.Core.Ai;
using Siege.Core.Board;
using Siege.Core.Board.Maps;
using Siege.Core.Match;
using Siege.Core.Recruit;
using Siege.Presentation.Camera;
using Siege.Presentation.Diagnostics;
using Siege.Presentation.Hand;
using Siege.Presentation.Hud;
using Siege.Presentation.Layers;
using Siege.Presentation.MapSelect;
using Siege.Presentation.Preview;
using Siege.Presentation.Show;
using Siege.Presentation.Text;
using Siege.Presentation.Visibility;

namespace Siege.Godot;

/// <summary>
/// 主场景脚本：搭 3D 棋盘与 HUD、接输入、按 tactical-ui 裁决 11 在<b>主线程</b>推进对局。
/// </summary>
/// <remarks>
/// <para>AI 回合之间用 <c>_Process</c> 的计时器留出可见停顿，不开线程、不 <c>Sleep</c>。</para>
/// <para>无人值守自检：命令行传 <c>-- --auto-demo</c> 时自动插旗、每回合自动 Pass，跑到终局打印一行结果后退出；
/// 传 <c>-- --pick-check</c> 时对每个可落子格做"格心投影到屏幕再分层拾取回同一格"的往返检查（terrain-model 6.1），全过退出码 0，否则 1。</para>
/// </remarks>
public sealed partial class GameRoot : Node3D
{
    private const double AiPauseSeconds = 0.6;
    private const double FlashSeconds = 1.2;

    private readonly TacticalLayerState _layers = new();
    private readonly HandPanelState _handPanel = new();
    private readonly RecruitPanelCollapse _recruitCollapse = new();
    private readonly InputBindings _bindings = new();
    private MatchSession _session = null!;
    private BoardView _board = null!;
    private Hud _hud = null!;
    private TurnFlash _flash = TurnFlash.None;

    /// <summary>
    /// 结算演出时间线（settlement-show D2 / D5）：未播完时主循环不推进对局。无人值守下以零时长创建（创建即播完，D8），
    /// 对局开始、演出播完或弃赛终止后为 <see cref="ShowTimeline.Finished"/>。
    /// </summary>
    private ShowTimeline _show = ShowTimeline.Finished;

    private readonly CameraFollow _follow = new();

    /// <summary>演出播完后要挂上的"回合高亮"（落子格 / 被提格，由节拍推出）：玩家提速看完后仍能找到刚才发生的位置（D6）。</summary>
    private TurnFlash _pendingFlash = TurnFlash.None;

    /// <summary><c>--shot-show=placement|capture|power|banner</c>：截图等到含该节拍的结算、在该节拍进行中取图（仅截图用，见 <see cref="ShotShowWants"/>）。</summary>
    private string? _shotShow;
    private double _aiTimer;
    private double _flashTimer;
    private double _pause = AiPauseSeconds;
    private int _demoStep;
    private int _seenEdits;
    private int _frame;
    private int _screenshotFrame = -1;
    private string _screenshotPath = string.Empty;
    private bool _shotPending;

    /// <summary><c>--shot-show=banner</c> 截到终局横幅后不立即退出：继续把演出播完，自证终局面板此前关、播完后开（settlement-show-callouts「横幅节拍」）。</summary>
    private bool _verifyResultAfterShow;
    private bool _autoDemo;
    private bool _pickCheck;
    private int _auditedBuildRound;
    private bool _auditedUnlock;

    /// <summary>`--auto-demo` 全流程自检（board-link-mode tasks 4.6 → open-map D7 四步）：判定在 Presentation（<see cref="LinkDemoAudit"/>），这里只在相应时机喂数据、打 <c>[flow]</c> 行、按结论定退出码。</summary>
    private readonly LinkDemoAudit _audit = new();

    /// <summary><c>--mute</c>：不创建音效节点、不合成波形（show-sound-cues D3）。</summary>
    private bool _mute;

    /// <summary>结算演出的占位音效（show-sound-cues D2 / D3）；<c>--mute</c> 或无人值守下为 <c>null</c>，场景树里没有任何音频节点。</summary>
    private ShowSounds? _sounds;
    private bool _shotOverview;
    private bool _shotPower;
    private int? _shotBoard;

    /// <summary><c>--zone=N</c>（board-link-mode F.4b）：无人值守演示里本机锁定的出生棋盘编号（1 起，缺省 1）。用来演示"本机为被贴方"的拼接——本机在 1 号时永远是锚点。大图没有座位编号，显式给出即报错（段 B 追加裁决 31）。</summary>
    private int? _autoZoneArg;
    private int AutoZone => _autoZoneArg ?? 1;

    /// <summary>右下角小地图（big-map 裁决 8 / D9）：只在大图上显示，M 键显隐，点击跳转注视点。</summary>
    private Minimap _minimap = null!;
    private bool _minimapHidden;

    /// <summary><c>--pick-check</c> 在大图上的抽样格数（D9：按坐标散列确定性抽）。</summary>
    private const int PickSample = 2000;

    /// <summary>无人值守大图插旗的点击路径自检（<see cref="DemoPlantFlag"/>）是否失败：计入 <see cref="FinishAutoDemo"/> 的退出码。</summary>
    private bool _flagCheckFailed;
    private bool _shotGroups;
    private bool _shotOwnership;
    private double _perfSampleSeconds;
    private bool _shotRecruitCollapsed;
    private bool _shotForbidden;
    private bool _shotHandInfo;
    private Coord? _shotCell;
    private bool _shotNear;

    /// <summary>
    /// 本局 AI 难度（expert-lookahead D10）：<c>--difficulty=&lt;名称&gt;</c> 或选图界面的难度选择，缺省标准。
    /// 无人值守（自动演示 / 拾取自检 / 截图）固定标准。
    /// </summary>
    private AiDifficulty _difficulty = AiDifficulty.Standard;
    private bool _dirty = true;

    /// <summary>最近一次打印过的大回合上限提示（cycle-stop S3）：文字变化时打一行 <c>[round-cap]</c>，供无人值守自检留痕。</summary>
    private string? _loggedRoundCapNotice;
    private bool _mouseInside;
    private bool _opened;
    private int _poseChangesAfterOpening;
    private ulong _firstFrameMsec;
    private Coord? _hover;

    /// <summary>左键按下时的屏幕位置（按下落在棋盘上、尚未松开）；松开时没拖过才算一次点击，点击按这个位置拾取。</summary>
    private Vector2? _pressAt;

    /// <summary>按下时指针所指的地面点（世界坐标）；拖动中每移完一次相机就重新锚定，夹到地图边时不会"攒"出一跳。</summary>
    private Vector3? _dragGround;

    /// <summary>本次按住已越过拖动阈值：算拖动镜头，松开不落子。</summary>
    private bool _dragging;

    /// <summary>按下后指针移过这么多像素才算拖动，小于它的抖动仍是点击。</summary>
    private const float DragThresholdPx = 6f;

    /// <inheritdoc/>
    public override void _Ready()
    {
        InstallEngineErrorCounter();
        _bindings.Install();

        // 命令行：先把全部选项读完，再结算未知选项（LaunchArgs：合法选项集合 = 读取过的名字，没有第二张表）。
        // --map=link:<地图种子>:<人数>：与批量 / 终端版共用 Core 的 MapCatalog（frontier-map D5；board-link-mode 实现裁决 D7：只接受 link:，旧标识由 MapCatalog.Resolve 报错、退出码 1）。
        // 未给时有人值守进新局界面、无人值守取 link:1:4（MapCatalog.DefaultId）；选项拼错、值解析不了、地图解析不了或校验不过，都在建局之前报错退出，MUST NOT 静默回落到缺省值。
        ulong seed;
        int rounds;
        bool mapSelect;
        string? mapId;
        try
        {
            var args = new LaunchArgs(OS.GetCmdlineUserArgs(), OS.GetCmdlineArgs());
            _autoDemo = args.Flag("auto-demo");
            _pickCheck = args.Flag("pick-check");
            _shotOverview = args.Flag("overview");

            // --shot-power：截图时打开势力层（restore-go-core-rules 段 E：给负责人看独占格着色与"领地 + 棋串"）。
            // 势力层的文字面板在左侧、不盖棋盘中心；手牌信息面板照旧收起。
            _shotPower = args.Flag("shot-power");

            // --shot-board=<棋盘清单下标>：截图前把相机对准棋盘清单里的第几块棋盘（board-map 3.4：给负责人看一块棋盘的近景，仅截图用）。
            // 须与 --screenshot= 同用；下标越界报错退出。棋盘的外接矩形取自视图模型的棋盘清单。
            _shotBoard = args.Value<int>("shot-board", "棋盘清单下标（非负整数，截图时对准该棋盘）", t => int.TryParse(t, out int v) && v >= 0 ? v : null);
            // 上界随地图（seat-gap-25：出生座位数 = 人数），这里只拦非正整数；建局之后按本图的出生座位数再查（见下方 --zone 越界检查）。
            _autoZoneArg = args.Value<int>("zone", "无人值守演示里本机锁定的出生座位编号（正整数，1–本图出生座位数 = 人数；中立平台不可选；大图没有座位）", t => int.TryParse(t, out int v) && v >= 1 ? v : null);

            // --shot-groups：截图时打开盘面层的棋串读法（life-shape 3.4：给负责人看"已活"标记——实线环 + 悬浮眼徽记）。
            _shotGroups = args.Flag("shot-groups");

            // --shot-ownership：截图时打开盘面层的归属读法（board-render-perf 2.3：验证地砖归并后信息层着色与压暗不变，仅截图用）。
            _shotOwnership = args.Flag("shot-ownership");

            // --perf-sample=<秒>：取图之后画面保持冻结再跑这么多秒，打印这段时间的稳态帧率与渲染读数后退出（board-render-perf 2.3，仅窗口模式取图路径）。
            // 既有 [perf] 行在取图那一刻打印，帧率 / 单帧处理是引擎"最近一秒"的读数，启动后不久取图时含搭建帧；这里量的是同一幅静止画面的稳态。
            _perfSampleSeconds = args.Value<double>("perf-sample", "正数（取图后冻结采样的秒数）", t => double.TryParse(t, System.Globalization.CultureInfo.InvariantCulture, out double v) && v > 0d ? v : null) ?? 0d;

            // --shot-recruit-collapsed：截征募面板的展开 / 收起两张（recruit-panel-collapse 1.3，仅截图用）。须与 --auto-demo 和 --screenshot= 同用：
            // 到达截图帧之后，等本机玩家下一次进入征募阶段（自动演示已选取一枚）再截；第一张为展开（--screenshot 给的路径），
            // 随后经与 V 键同一入口收起，再截一张（同名加 -collapsed）。
            _shotRecruitCollapsed = args.Flag("shot-recruit-collapsed");

            // --shot-forbidden：截一张带单子禁手标记的图（forbidden-marks 2.4，仅截图用）。须与 --auto-demo 和 --screenshot= 同用：
            // 到达截图帧之后，等轮到本机玩家、处在部署阶段且默认棋盘上至少有一个单子禁手的那一帧再截；未给 --overview / --shot-cell= 时
            // 相机对准其中第一个禁手格（缩放不变）。演示跑完仍没等到即以退出码 1 结束。
            _shotForbidden = args.Flag("shot-forbidden");

            // --shot-hand-info：截图那一帧把全玩家手牌信息面板（H 键）打开（hand-effects 实机点验用，仅截图用）。须与 --screenshot= 同用；
            // 经与 H 键同一入口打开，取景自证行照常打印"手牌信息面板 开"。
            _shotHandInfo = args.Flag("shot-hand-info");

            // --shot-cell=<记法坐标>：截图前把相机注视点移到该格（缩放不变；仅截图用，如截底边的列标）。须与 --screenshot= 同用。
            string? shotCell = args.Text("shot-cell", "围棋记法坐标（如 AB1）");

            // --shot-near：配合 --shot-cell= 把缩放拉到最近（map-elements-v2 0.1，截地块 / 水系近景用；一屏看得全的图上 --shot-cell= 单用不会拉近）。仅截图用。
            _shotNear = args.Flag("shot-near");

            // --shot-show=placement|capture|power|banner（turn-settlement-show 3.3 / 3.4，settlement-show-callouts 2.2，仅截图用）：须与 --auto-demo 和 --screenshot= 同用。
            // 到达截图帧之后，等下一次结算的节拍序列里含所选节拍（placement = 落子、capture = 提子、power = 势力重算、banner = 横幅），
            // 该次演出按正常时长播放（其余无人值守结算仍为零时长），以固定 16 ms/帧推进到该节拍进行中（见 ShotShowReady）取图。不给此项时无人值守路径与引入演出之前完全相同。
            // power-card / power-card-roll（power-map）：本机确认后地图势力飘字播到收束段 / 个人卡片飙升段时取图（见 PowerCardShotReady）。
            _shotShow = args.Text("shot-show", "placement / capture / power / banner / power-card / power-card-roll（等该节拍进行中再截图）");

            ReadRevealArgs(args);

            // --map-select：强制进入选图界面（仅用于截图 / 自检；可再给 --map=<标识> 预选一项）。
            // 配 --screenshot 截选图界面；配 --auto-demo 则先把选图操作自动走一遍（SelfCheckMapSelect）再照常演示。
            mapSelect = args.Flag("map-select");
            seed = args.Value<ulong>("seed", "无符号整数种子", t => ulong.TryParse(t, out ulong v) ? v : null)
                ?? (_autoDemo || args.Flag("simul-check") ? 20260915UL : (ulong)Stopwatch.GetTimestamp());   // --simul-check 也取固定种子（simul-b B3：信物步骤要可复现）

            // --rounds=N：自动演示跑满 N 个大回合后停止（缺省 4；0 = 跑到终局）。这只是无人值守演示的停止点，<b>不是规则</b>——
            // 规则层已无大回合上限（restore-go-core-rules 裁决 #4），手动对局不受它约束。
            rounds = args.Value<int>("rounds", "非负整数（自动演示的停止大回合，0 = 跑到终局）", t => int.TryParse(t, out int v) && v >= 0 ? v : null)
                ?? (_autoDemo ? 4 : 0);

            // --cell-limit=K：AI 候选格上限（0 = 不限制）；未给出由 Core 按地图的可落子格数取缺省值。
            int? cellLimit = args.Value<int>("cell-limit", "非负整数（AI 候选格上限，0 = 不限制）", t => int.TryParse(t, out int v) && v >= 0 ? v : null);
            mapId = args.Text("map", "地图标识（link:<地图种子>:<人数>）");
            ReadScreenshotArg(args.Text("screenshot", "截图路径[:第几帧]"));

            // --profile=<档案路径> / --no-carry / --carry-preview=：带入带出（carry-in-out D10，见 GameRoot.Carry）。自动化模式一律关闭、不读写档案。
            ReadCarryArgs(args, Unattended || RevealPreviewing);

            // --export-parts=<目录>：把地形 / 设施部件导出成 .tscn（PartExport），导完即退出，不建局。
            string? exportParts = args.Text("export-parts", "导出目录（如 res://parts/terrain）");

            // --piece-gallery=<PNG 路径>：不建局，拍一张十种棋子轮廓对照图后退出（more-pieces-relics 段 D 人工检查清单用，见 PieceGallery）。
            string? pieceGallery = args.Text("piece-gallery", "PNG 输出路径");
            // --piece-gallery-factions：与 --piece-gallery 同用，改拍四阵营并排的对照图（chibi-pieces）。
            bool pieceGalleryFactions = args.Flag("piece-gallery-factions");
            // --piece-portraits=<目录>：不建局，烘焙十张 256×256 透明背景棋子立绘 PNG 供卡牌使用（visual-redesign-v2 C1）。
            string? piecePortraits = args.Text("piece-portraits", "立绘输出目录");
            string? uiGallery = args.Text("ui-gallery", "PNG 输出路径");
            // --terrain-gallery=<PNG 路径>：不建局，拍一张 18 类地形装饰对照图后退出（chibi-world 段 ① 人工检查清单用，见 TerrainGallery）；
            // --terrain-gallery-variants：与之同用，改拍全部档。
            string? terrainGallery = args.Text("terrain-gallery", "PNG 输出路径");
            bool terrainGalleryVariants = args.Flag("terrain-gallery-variants");

            // --palette=A：地块 + 浮岛色板（chibi-world 段 ② 选定 A，候选 B / C 已删；留作以后调色的入口，缺省 A）。须在建局与一切画廊之前定下，套名不认识即报错退出。
            string? palette = args.Text("palette", "色板套名（A）");
            if (palette is not null && !TerrainPalette.TrySelect(palette))
            {
                throw new System.FormatException($"--palette={palette} 无效：现只有 A。");
            }

            GD.Print($"[palette] 地块色板 {TerrainPalette.Current.Name}：{TerrainPalette.Current.Intent}");

            // --sky=image|toon：对局背景天空（chibi-world 段 ③，两版待负责人看图选定，缺省 image = 原画调色）。须在建局之前定下，名字不认识即报错退出。
            string? sky = args.Text("sky", "天空版本（image / toon）");
            if (sky is not null && !SkyBackdrop.TrySelect(sky))
            {
                throw new System.FormatException($"--sky={sky} 无效：应为 image 或 toon。");
            }

            GD.Print($"[sky] 背景天空 {SkyBackdrop.Name}：{SkyBackdrop.Intent}");

            // --surface-swatch=<PNG 路径>：不建局，拍一张七种地表色块对照图（带高台侧面、领地着色与高差描边）后退出（chibi-world 段 ②，见 SurfaceSwatch）。
            string? surfaceSwatch = args.Text("surface-swatch", "PNG 输出路径");

            // --marker-swatch=<PNG 路径>：不建局，拍一张信物标记在九种地表上的对照图（改前 / 改后 / 候选三行）后退出（chibi-world 段 ③，见 MarkerSwatch）。
            string? markerSwatch = args.Text("marker-swatch", "PNG 输出路径");

            // --difficulty=<名称>：AI 难度（expert-lookahead D10），经 Core 的唯一解析——只认 Easy / Standard / Hard / Expert（不区分大小写），
            // 数字与未知名称由结算报错退出，不回落到标准。未给出取标准；进入选图界面时作为难度选择的预选。
            AiDifficulty? difficulty = args.Value<AiDifficulty>(
                "difficulty", $"难度名称（{AiDifficultyNames.Usage}，不区分大小写）", t => AiDifficultyNames.TryParse(t, out AiDifficulty d) ? d : null);

            // --mute：结算演出不发任何声音（show-sound-cues）；优先于设置页的音效开关（home-settings 裁决 9）。
            _mute = args.Flag("mute");
            // --settings：截图时在新局面板之上打开设置页（home-settings，见 GameRoot.Settings）。
            ReadSettingsArgs(args);
            // --shot-title / --shot-codex：独立主标题落地页与玩法图鉴页截图。
            ReadTitleArgs(args);
            // --home-check / --shot-menu / --shot-result：对局内菜单与回到首页的自检和截图（home-settings 第二期，见 GameRoot.Menu）。
            ReadMenuArgs(args);
            // 新玩法（同时决策，simul-a A3）的命令行入口，见 GameRoot.Simul.ReadSimulArgs：--simul / --simul-hold= / --simul-check。
            ReadSimulArgs(args);
            args.EnsureRecognized();
            CheckSimulArgs(mapSelect, mapId, rounds);

            CheckRevealArgs(mapSelect);
            CheckMenuArgs(mapSelect, rounds);
            CheckTitleArgs(mapSelect);
            if (_shotRecruitCollapsed && (!_autoDemo || _screenshotFrame < 0))
            {
                throw new System.FormatException("--shot-recruit-collapsed 须与 --auto-demo 和 --screenshot= 同用。");
            }

            if (_shotHandInfo && (_screenshotFrame < 0 || _shotRecruitCollapsed))
            {
                throw new System.FormatException("--shot-hand-info 须与 --screenshot= 同用，且不与 --shot-recruit-collapsed 同用。");
            }

            if (_shotForbidden && (!_autoDemo || _screenshotFrame < 0 || _shotRecruitCollapsed))
            {
                throw new System.FormatException("--shot-forbidden 须与 --auto-demo 和 --screenshot= 同用，且不与 --shot-recruit-collapsed 同用。");
            }

            if (_shotShow is not null)
            {
                if (_shotShow is not ("placement" or "capture" or "power" or "banner" or "power-card" or "power-card-roll" or "conflict"))
                {
                    throw new System.FormatException($"--shot-show={_shotShow} 无效：应为 placement、capture、power、banner、power-card、power-card-roll 或 conflict（conflict 只在 --simul 下有：新玩法的冲突节拍；open-map：expand / field 随拼接演出与战场横幅删除）。");
                }

                if (!_autoDemo || _screenshotFrame < 0 || _shotRecruitCollapsed || _shotForbidden)
                {
                    throw new System.FormatException("--shot-show= 须与 --auto-demo 和 --screenshot= 同用，且不与 --shot-recruit-collapsed / --shot-forbidden 同用。");
                }
            }

            if (shotCell is not null)
            {
                if (_screenshotFrame < 0 || _shotOverview || mapSelect || _shotBoard is not null)
                {
                    throw new System.FormatException("--shot-cell= 须与 --screenshot= 同用，且不与 --overview / --map-select / --shot-board= 同用。");
                }

                _shotCell = Coord.TryParse(shotCell, out Coord parsed)
                    ? parsed
                    : throw new System.FormatException($"--shot-cell={shotCell} 无效：应为围棋记法坐标（如 AB1）。");
            }

            if (_shotNear && shotCell is null)
            {
                throw new System.FormatException("--shot-near 须与 --shot-cell= 同用。");
            }

            if (_shotBoard is not null && (_screenshotFrame < 0 || _shotOverview || mapSelect))
            {
                throw new System.FormatException("--shot-board= 须与 --screenshot= 同用，且不与 --overview / --map-select 同用。");
            }

            if (exportParts is not null)
            {
                SetProcess(false);
                SetProcessInput(false);
                SetProcessUnhandledInput(false);
                GetTree().Quit(PartExport.Run(exportParts) == 0 ? 0 : 1);
                return;
            }

            if (pieceGallery is not null)
            {
                SetProcess(false);
                SetProcessInput(false);
                SetProcessUnhandledInput(false);
                AddChild(new PieceGallery(pieceGallery, pieceGalleryFactions) { Name = "PieceGallery" });
                return;
            }

            if (piecePortraits is not null)
            {
                SetProcess(false);
                SetProcessInput(false);
                SetProcessUnhandledInput(false);
                AddChild(new PiecePortraits(piecePortraits) { Name = "PiecePortraits" });
                return;
            }

            if (terrainGallery is not null)
            {
                SetProcess(false);
                SetProcessInput(false);
                SetProcessUnhandledInput(false);
                AddChild(new TerrainGallery(terrainGallery, terrainGalleryVariants) { Name = "TerrainGallery" });
                return;
            }

            if (surfaceSwatch is not null)
            {
                SetProcess(false);
                SetProcessInput(false);
                SetProcessUnhandledInput(false);
                AddChild(new SurfaceSwatch(surfaceSwatch) { Name = "SurfaceSwatch" });
                return;
            }

            if (markerSwatch is not null)
            {
                SetProcess(false);
                SetProcessInput(false);
                SetProcessUnhandledInput(false);
                AddChild(new MarkerSwatch(markerSwatch) { Name = "MarkerSwatch" });
                return;
            }

            if (uiGallery is not null)
            {
                SetProcess(false);
                SetProcessInput(false);
                SetProcessUnhandledInput(false);
                AddChild(new UiGallery(uiGallery) { Name = "UiGallery" });
                return;
            }

            if (mapSelect && _pickCheck && !_autoDemo)
            {
                throw new System.FormatException("--map-select 下没有人点「开始」：--pick-check 须与 --auto-demo 同用（先自动走完选图再自检拾取）。");
            }

            // 自动演示、拾取自检与截图模式固定标准难度（simulation-harness「各入口的难度选项」）：同时给出 --difficulty= 即报错，不静默忽略。
            if (difficulty is not null && Unattended)
            {
                throw new System.FormatException("--auto-demo / --pick-check / --screenshot 固定标准难度，不接受 --difficulty=。");
            }

            _difficulty = difficulty ?? AiDifficulty.Standard;
            _difficultyArg = difficulty;   // home-settings 裁决 10：命令行给了难度才压过记住的难度（给 Standard 也算给了）

            _pause = _autoDemo ? 0d : AiPauseSeconds;
            _matchSeed = seed;
            _rounds = rounds;
            _cellLimit = cellLimit;

            // 结算演出的占位音效（show-sound-cues D3）：--mute 或无人值守（演出零时长）下不创建节点、不合成波形——
            // 场景树里没有任何音频节点，自动演示的帧数与截图与引入音效之前相同。
            if (!_mute && !Unattended)
            {
                _sounds = new ShowSounds { Name = "ShowSounds" };
                AddChild(_sounds);
                GD.Print($"[sound] 结算演出占位音效：合成 {_sounds.VoiceCount} 段波形，播放器 {ShowSounds.PoolSize} 个（--mute 关闭）");
            }

            // 设置（home-settings 裁决 9）：有人值守时读 user://settings.cfg 并应用（音频节点已建好）；按"命令行优先、其次设置"定下本局用不用档案存取。
            // 自动化 / 预览模式不读不写设置文件，设置恒为缺省，开局行为与引入设置之前相同。
            InitSettings(mapSelect);

            // --map=link：随机取一个地图种子。规则内核不读时钟，取种子只在入口最外层做；时间戳折成九位以内的短种子（与新局界面"换一张"同一个折叠函数），
            // 拼成完整标识、打印出来，再交给 MapCatalog。地图种子与上面的对局种子各取各的，互不相干（map-generator D2 / D3）。
            // 旧的裸 gen / 裸 board 不再识别（board-link-mode 实现裁决 D7）：与其他旧标识一样由 MapCatalog.Resolve 报错退出。
            if (LinkMapId.IsBareRequest(mapId))
            {
                // map-expand-25 D1：图形版没有人数选项（人数在新局界面里选），裸 link 取新局界面的缺省人数 4。
                mapId = LinkMapId.Format(LinkMapId.FriendlySeed((ulong)Stopwatch.GetTimestamp()), MapSelectModel.DefaultPlayers);
                GD.Print($"[siege] 随机取了一个地图种子：本次地图为 {mapId}（用 --map={mapId} 可重开同一张图）");
            }

            // 新局界面（board-link-mode D8）：未给 --map= 且非无人值守才进入；无人值守未给 --map= 时取缺省图 link:1:4、跳过新局界面（既有自检命令不变）。
            // 回到首页 / 再来一局（home-settings 裁决 12）：重载前记下的去处优先——无视 --map= 进首页并按它预选（玩法由预选带着，不看 --simul）。
            if (_homeArrived is not null)
            {
                _simulMode = false;
                _session = BeginMapSelect(null, _homeArrived);
            }
            else if (mapSelect || (mapId is null && !Unattended && !RevealPreviewing))
            {
                _session = BeginMapSelect(mapId, null);
            }
            else
            {
                MapData map = MapCatalog.Resolve(mapId);
                _session = MatchSession.Create(map, seed, map.MaxPlayers, 1, _difficulty, cellLimit);
                BeginSupply(map, _simulMode);   // 带入带出开启时先进补给阶段（本会话留作未插旗的预览）；新玩法同一面板（simul-c C3 / N1）
            }

            // --zone= 越界：按本图出生座位数校验，与其他选项的错值同样在开局之前报错、退出码 1（原写死的上限 5 / 12 不随地图变，越界要到锁定时才抛）。
            // 选图界面路径上 _session 是进入时那张图的预览；自检（SelfCheckMapSelect）开始之前换回进入时的标识，锁定时用的正是这张图。
            int seats = _session.Match.Map.BirthZones.Length;   // seat-gap-25：只数出生座位（中立平台不可出生）
            if (_session.IsLargeMap)
            {
                // big-map：大图基图没有出生座位（锁定时才物化），自由插旗没有座位编号可选——显式给了 --zone= 即报错，不静默忽略（段 B 追加裁决 31）。
                if (_autoZoneArg is { } given)
                {
                    throw new System.FormatException($"--zone={given} 只对小图的出生座位有意义：地图 {_session.Match.Map.Id} 是大图（全图自由插旗，无人值守演示取合规旗格集合的正中一格）。");
                }
            }
            else if (AutoZone > seats)
            {
                throw new System.FormatException($"--zone={AutoZone} 越界：地图 {_session.Match.Map.Id} 的出生座位共 {seats} 个（中立平台不可出生），应为 1–{seats}。");
            }

            // 新玩法只开小图（K4）：大图在开局之前报错退出。
            if (_simulMode && _session.IsLargeMap)
            {
                throw new System.FormatException($"--simul 只开小图：地图 {CurrentMap.Id} 是大图。");
            }
        }
        catch (System.Exception ex) when (ex is System.IO.FileNotFoundException or System.FormatException or System.Text.Json.JsonException or MapValidationException or MapGenerationException)
        {
            GD.PrintErr($"[siege] 错误：{ex.Message}");
            SetProcess(false);
            SetProcessInput(false);
            SetProcessUnhandledInput(false);
            GetTree().Quit(1);
            return;
        }

        _board = new BoardView { Name = "Board" };
        AddChild(_board);
        // 停在新局界面时背景占位不带主题名（link-map-terrain Q5），插旗阶段才显示。
        _board.Build(Selecting ? MapPreviewInfo.Backdrop(_session.World.Board()) : _session.World.Board(), _session.ZoneOwners);
        if (!Selecting && !Unattended && !RevealPreviewing)
        {
            EnterOverviewForPlanting();   // --map= 直接开局（有人值守）：插旗阶段同样以整岛取景（D9）；无人值守的自检 / 截图与揭示预览的取景不变
        }

        _hud = new Hud { Name = "Hud" };
        AddChild(_hud);
        _hud.Build();
        // 小地图（big-map 裁决 8）：右下角、行动面板之上；只在大图上显示（RefreshViews 同步），点击跳转注视点。
        var minimapLayer = new CanvasLayer { Name = "MinimapLayer", Layer = 2 };
        AddChild(minimapLayer);
        _minimap = new Minimap { Name = "Minimap", Visible = false };
        Ui.Anchor(_minimap, 1f, 1f, -14f - Minimap.SizePx, -192f - Minimap.SizePx, -14f, -192f);
        minimapLayer.AddChild(_minimap);
        _minimap.CellClicked += JumpTo;
        _hud.CameraHintVisible = !_board.Rig.FitsOneScreen;
        _hud.OverviewAvailable = _board.Rig.OverviewAvailable;
        Connect();
        ConnectMapSelect();
        ConnectCarry();
        ConnectSimul();
        ConnectSettings();
        ConnectMenu();
        ConnectTitleAndCodex();
        _titleOpen = _shotTitle || (Selecting && _attended && !mapSelect && mapId is null && _homeArrived is null);
        ShowCarryPreview();
        if (_settingsShot)
        {
            OpenSettings();   // --settings：截图前在新局面板之上打开设置页（与按钮同一入口）
        }

        ShowTitleAndCodexShots();

        if (_homeArrived is { DirectStart: true })
        {
            StartMatch();   // 小图再来一局（裁决 12）：同选择、新种子直接开局（与点「开始」同一入口；带入带出开启时照常先进带入面板）
        }

        GD.Print(Selecting
            ? $"[siege] 新局界面：当前 {_select!.CurrentId}（点「开始」后建局；命令行给 --map=link:<地图种子>:<人数> 可跳过新局界面）"
            : $"[siege] 地图 {_session.Match.Map.Id}，对局种子 {seed}，你是 {Labels.Player(_session.Me)}，{DifficultyText()}{(_autoDemo ? $"，自动演示模式（{(rounds == 0 ? "跑到终局" : $"跑满 {rounds} 个大回合停止")}）" : string.Empty)}");
    }

    /// <summary>
    /// <c>--screenshot=&lt;路径&gt;[:第几帧]</c>：跑到指定帧存一张 PNG 后退出。
    /// 裁决 7 的人工检查清单要的就是截图，这里给一条不用手忙脚乱按键的路径；运行中随时按 F12 也能存一张。
    /// </summary>
    private void ReadScreenshotArg(string? value)
    {
        if (value is null)
        {
            return;
        }

        int split = value.LastIndexOf(':');
        if (split > 2 && int.TryParse(value[(split + 1)..], out int frame))
        {
            _screenshotPath = value[..split];
            _screenshotFrame = frame;
        }
        else
        {
            _screenshotPath = value;
            _screenshotFrame = 60;
        }
    }

    /// <summary>把当前画面存成 PNG。无头模式下没有可截取的画面，直接跳过（不去碰 <c>GetViewport().GetTexture()</c>）。</summary>
    private void Capture(string path)
    {
        if (DisplayServer.GetName() == "headless")
        {
            GD.Print("[siege] 无头模式没有可截取的画面，已跳过截图。");
            return;
        }

        Image image = GetViewport().GetTexture().GetImage();
        Error error = image.SavePng(path);
        GD.Print($"[siege] 截图 {path}：{error}（{image.GetWidth()}×{image.GetHeight()}，第 {_frame} 帧，第 {CurrentRound} 大回合，信息层 {(_layers.Active is { } layer ? Names.Layer(layer) : "关")}，手牌信息面板 {(_handPanel.IsOpen ? "开" : "关")}，中央面板 {(_hud.CenterPanelOpen ? "开" : "关")}）");
        if (_shotCell is { } aimed && GetViewport().GetCamera3D() is { } eye)
        {
            // terrain-bonus 段 B：对准格格心（含层高）在画面上的像素位置——对照图按它取样，不靠"画面正中"（层高与纵深夹取会让格心偏离正中）。
            Vector2 at = eye.UnprojectPosition(_board.CenterOf(aimed));
            GD.Print($"[siege] 截图对准格 {aimed.ToNotation()} 格心在画面 ({at.X:0}, {at.Y:0})");
        }

        DefaultBoardView shot = CurrentWorld.Board();

        // 势力栏与独占格（取景自证：HUD 概览栏的"领地 + 棋串"文字、势力层着色的独占格数，都读视图模型）。
        var powerLayer = (PowerLayerContent)CurrentWorld.Layer(TacticalLayer.Power);
        GD.Print("[siege] 势力栏：" + string.Join("；", powerLayer.Players.Select(p => $"{Labels.Player(p.Player)} {p.CompactText}")));
        GD.Print($"[siege] 独占格 {powerLayer.Territory.Length}（" + string.Join("、", powerLayer.Territory.GroupBy(c => c.Owner!.Value).OrderBy(g => g.Key.Value).Select(g => $"{Labels.Player(g.Key)} {g.Count()}")) + "）");
        Rect2 rank = _hud.RankPanelRect;
        float viewportWidth = GetViewport().GetVisibleRect().Size.X;
        GD.Print($"[siege] 势力排名面板 左 {rank.Position.X:0} 右 {rank.End.X:0} / 视口宽 {viewportWidth:0}：{(rank.End.X <= viewportWidth && rank.Position.X >= 0 ? "完整可见" : "越界")}");

        // 盘上六种棋子各多少枚、本局已完成哪些改造，供 art/artisan-v4/README 的人工清单对照（都读视图模型，不读地图、不判规则）。
        GD.Print("[siege] 棋子：" + string.Join("；", shot.Cells
            .Where(c => c.Occupant is not null)
            .GroupBy(c => c.Occupant!.Value.Type)
            .OrderBy(g => g.Key)
            .Select(g => $"{Labels.Piece(g.Key)} {g.Count()}（{string.Join("、", g.Select(c => c.Coord.ToNotation()))}）")));
        GD.Print($"[siege] 本局改造 {shot.Edits.Length} 处：" + string.Join("、", shot.Edits.Select(Labels.TerrainEdit)));
        if (CurrentWorld.Preview() is { } shownPreview)
        {
            GD.Print("[siege] 暂放：" + string.Join("；", shownPreview.StagedPieces.Select(s =>
                $"{s.Coord.ToNotation()} {Labels.Piece(s.Type)}{(s.EditText is null ? string.Empty : " + " + s.EditText)}")));
            GD.Print("[siege] 改造高亮：" + string.Join("；", shownPreview.ArtisanEdits.Select(a =>
                $"{a.ArtisanCell.ToNotation()} 已选 {a.ChosenText}，候选 桥 {a.BridgeCells.Length} / 栅 {a.FenceEdges.Length} / 林 {a.BurnCells.Length}"
                + $"（格目标 {(a.BridgeCells.IsEmpty && a.BurnCells.IsEmpty ? "无" : Labels.Coords(a.BridgeCells.Concat(a.BurnCells)))}）")));
        }

        if (Selecting)
        {
            Rect2 panel = _hud.MapSelectRect;
            GD.Print($"[siege] 新局界面：地图种子 {_select!.MapSeed}，完整标识 {_select.CurrentId}，{PreviewInfo()}；全局预览 {(_board.Rig.IsOverview ? "开" : "关（一屏看全）")}；"
                + $"面板 ({panel.Position.X:0}, {panel.Position.Y:0}) {panel.Size.X:0}×{panel.Size.Y:0}，对局面板 {(_hud.MapSelectOpen ? "隐藏" : "显示")}；AI 难度 {Labels.Difficulty(_select.Difficulty)}");
            Rect2 start = _hud.MapStartRect;
            Rect2 settings = _hud.SettingsRect;
            float viewportHeight = GetViewport().GetVisibleRect().Size.Y;
            GD.Print($"[home] 首页面板底边 {panel.End.Y:0} / 视口高 {viewportHeight:0}（{(panel.End.Y <= viewportHeight - 14f + 0.5f ? "完整可见" : "越界")}），「开始」({start.Position.X:0}, {start.Position.Y:0}) {start.Size.X:0}×{start.Size.Y:0}；"
                + $"档案条「{_hud.HomeProfileText}」；设置页 {(_hud.SettingsOpen ? $"开 ({settings.Position.X:0}, {settings.Position.Y:0}) {settings.Size.X:0}×{settings.Size.Y:0}" : "关")}");
        }

        GD.Print(CarryShotLine());
        if (_simulMode)
        {
            GD.Print(SimulShotLine());   // simul-c C3-S2：新玩法截图的取景自证（经典截图不多打这一行）
        }

        GD.Print($"[siege] 落成反馈：{(_flash.Edits.IsEmpty ? "无" : string.Join("、", _flash.Edits.Select(Labels.TerrainEdit)))}");

        // 结算演出的取景自证（settlement-show 3.3 / 3.4）：截图那一帧时间线停在哪个节拍、进度多少，遮罩里隐藏 / 出现中 / 仍显示的被提棋子与滚动中的势力显示值。
        ShowMask shownMask = ShownMask();
        GD.Print(_show.IsFinished
            ? "[show] 截图时演出：无（遮罩为空，画面即结算后快照）"
            : $"[show] 截图时演出：当前节拍 {_show.Current?.GetType().Name ?? "空序列停顿"}，进度 {_show.ProgressPermille}‰，时长模式 {_show.Duration}；"
                + $"隐藏 {shownMask.Hidden.Count} 枚，出现中 {string.Join("、", shownMask.Appearing.OrderBy(k => k.Key).Select(k => $"{k.Key.ToNotation()} {k.Value}‰"))}，"
                + $"仍显示被提 {string.Join("、", shownMask.StillShown.Select(p => $"{p.Coord.ToNotation()}({Labels.Player(p.Owner)})"))} 淡出 {shownMask.CaptureFadePermille}‰，"
                + $"势力显示 {string.Join("；", shownMask.Power.OrderBy(k => k.Key.Value).Select(k => $"{Labels.Player(k.Key)} {k.Value.Change.OldValue}→{k.Value.Change.NewValue} 现显示 {k.Value.Value} {k.Value.Change.DeltaText}{(k.Value.Rolling ? " 滚动中" : " 旧值")}{(k.Value.Change.RankChanged ? $" 名次 {k.Value.Change.OldRank}→{k.Value.Change.NewRank}" : string.Empty)}{(k.Value.Stage is PowerStage.Territory or PowerStage.Group ? $"（{k.Value.StageText} 段内 {k.Value.StagePermille}‰）" : k.Value.Stage == PowerStage.Hold ? "（定格）" : string.Empty)}"))}；"
                // settlement-show-callouts 2.2：飘字 / 提子合计 / 信物闪光 / 横幅也进自证行（全部取自遮罩，图像里看到的就是这些）。
                + $"飘字 {shownMask.Callouts.Length} 条{(shownMask.Callouts.IsEmpty ? string.Empty : "（" + string.Join("、", shownMask.Callouts.Select(c => $"{c.Coord.ToNotation()} {c.Text} 年龄 {c.AgePermille}‰")) + "）")}，"
                + $"合计 {shownMask.CaptureSummary ?? "无"}，信物闪光 {(shownMask.RelicFlash.IsEmpty ? "无" : string.Join("、", shownMask.RelicFlash.OrderBy(k => k.Key).Select(k => $"{k.Key.ToNotation()} {k.Value}‰")))}，"
                + $"横幅 {(shownMask.Banner is { } shownBanner ? $"「{shownBanner.Text}」第 {shownBanner.Index + 1}/{shownBanner.Count} 条 {shownBanner.ProgressPermille}‰" : "无")}，中央面板 {(_hud.CenterPanelOpen ? "开" : "关")}");

        // 演出逐帧重画的自证（board-render-perf 2.2）：另起一行，上面那条取景自证行保持原样可与基线逐字比对。只在演出进行中取图时打印。
        if (!_show.IsFinished)
        {
            GD.Print($"[show-perf] {_board.ShowRedrawReadout()}");
        }
        if (RevealPreviewing || _shotShow is not null)
        {
            PrintTierShot(shownMask);
        }

        // 渲染开销读数（frontier-map 5.6）：帧率受垂直同步封顶，绘制调用数才反映"750 格要不要合批"。
        CameraPose pose = _board.Rig.Pose;
        GD.Print($"[perf] 帧率 {Performance.GetMonitor(Performance.Monitor.TimeFps):0}，单帧处理 {Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000d:0.0} ms，"
            + $"绘制调用 {Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame):0}，对象 {Performance.GetMonitor(Performance.Monitor.RenderTotalObjectsInFrame):0}，"
            + $"图元 {Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame):0}；相机注视点 ({pose.FocusX:0.###}, {pose.FocusZ:0.###}) 距离 {pose.Distance:0.###}");
    }

    private void Connect()
    {
        _hud.HandTypeSelected += type =>
        {
            _session.SelectedType = type;
            _dirty = true;
        };
        _hud.DiscardRequested += type =>
        {
            _session.Discard(type);
            _dirty = true;
        };
        _hud.RecruitPicked += index =>
        {
            _session.Pick(index);
            _dirty = true;
        };
        _hud.RecruitFinished += () =>
        {
            _session.EnterDeploy();
            _dirty = true;
        };
        _hud.ConfirmPressed += () =>
        {
            _session.Confirm();
            _dirty = true;
        };
        _hud.PassPressed += () =>
        {
            _session.Pass();
            _dirty = true;
        };
        _hud.ClearPressed += () =>
        {
            _session.ClearBatch();
            _dirty = true;
        };
        _hud.HandPanelPressed += () =>
        {
            _handPanel.ClickButton();
            _dirty = true;
        };
        _hud.RecruitCollapsePressed += ToggleRecruitCollapse;
        _hud.LayerModePressed += () =>
        {
            _layers.SetMode(_layers.Mode == LayerInputMode.HoldToShow ? LayerInputMode.ClickToToggle : LayerInputMode.HoldToShow);
            _dirty = true;
        };
        _hud.LayerPressed += ToggleLayer;
        _hud.ReadingPressed += CycleReading;
        _hud.OverviewPressed += ToggleOverview;
        _hud.FollowPressed += ToggleFollow;
    }

    private void ToggleFollow()
    {
        _follow.Toggle();
        _dirty = true;
    }

    /// <summary>
    /// 插旗阶段的初始取景（map-expand-25 D9）：浮空岛（40 + 4 = 44 格见方）在平时的最远缩放下一屏看不全，切全局预览让整座岛（各块平台的占位）一屏可见；
    /// 一屏看得全的图 <see cref="BoardCamera.ToggleOverview"/> 不起作用。拉近即退出预览、照常缩放与平移；锁定后开局对准自己的平台时也退出预览。
    /// </summary>
    private void EnterOverviewForPlanting()
    {
        if (_board.Rig.OverviewAvailable && !_board.Rig.IsOverview)
        {
            _board.Rig.ToggleOverview();
        }
    }

    /// <summary>全局预览开关（按钮与 M 键同一入口）：位姿计算全在视图模型里，这里只转发并刷新按钮状态。大图（big-map D9）没有全局预览，M 键改为小地图显隐。</summary>
    private void ToggleOverview()
    {
        if (_board.Streaming)
        {
            _minimapHidden = !_minimapHidden;
            GD.Print($"[minimap] 小地图 {(_minimapHidden ? "隐藏" : "显示")}（M 键）");
            _dirty = true;
            return;
        }

        _follow.ManualInput(opponentActing: !MyTurnNow);
        if (_board.Rig.ToggleOverview())
        {
            ApplyCamera("全局预览");
            _dirty = true;
        }
    }
    /// <summary>小地图点击（big-map 裁决 8）：注视点跳到该格（缩放不变，经视图模型夹取）。</summary>
    private void JumpTo(Coord cell)
    {
        _follow.ManualInput(opponentActing: !MyTurnNow);
        (float x, float z) = _board.PlaneCenterOf(cell);
        _board.Rig.Home(x, z);
        ApplyCamera("小地图跳转");
        _dirty = true;
    }

    /// <summary>
    /// 征募面板收起 / 展开（V 键、面板上的"收起"按钮、点顶部提示条同一入口，recruit-panel-collapse）：先把当前征募阶段同步给状态模型，
    /// 再交给模型切换——"在不在本机征募阶段、手牌面板开没开"的判断都在模型里，这里不复写。
    /// </summary>
    private void ToggleRecruitCollapse()
    {
        SyncRecruitCollapse();
        if (_recruitCollapse.Toggle(_handPanel.IsOpen))
        {
            _dirty = true;
        }
    }

    /// <summary>把当前是否处在本机征募阶段（及是哪一次）告诉收起状态模型；换了阶段模型自己重置为展开。</summary>
    private void SyncRecruitCollapse() => _recruitCollapse.Sync(RecruitPhaseKey.Of(_session.World.Public.View, _session.Me));

    /// <summary>按钮点选信息层：与按键走同一个可见性状态机（D5），只是进入 / 退出的触发条件不同——判断本身在状态机里，这里不复写。</summary>
    private void ToggleLayer(TacticalLayer layer)
    {
        _layers.Toggle(layer);
        _dirty = true;
    }

    /// <summary>切换盘面层的读法（Tab 或按钮）。不改变任何层的可见性——读法是盘面层内部的维度（merge-board-layer D3）。</summary>
    private void CycleReading()
    {
        _layers.CycleReading();
        _dirty = true;
    }

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        if (_shotPending)
        {
            // 已进入截图流程：冻结演示与刷新，等 FramePostDraw 取图后退出（见 BeginCapture）。
            return;
        }

        if (_frame == 0)
        {
            _firstFrameMsec = Time.GetTicksMsec();
        }

        if (_flashTimer > 0d)
        {
            _flashTimer -= delta;
            if (_flashTimer <= 0d)
            {
                _flash = TurnFlash.None;
                _dirty = true;
            }
        }

        if (Selecting || Supplying)
        {
            // 选图 / 补给阶段：不推进对局、不采悬停与平移；只剩定帧截图这一条无人值守路径（--map-select --screenshot、--carry-preview=supply --screenshot）。
            if (Selecting)
            {
                ProcessMapSelect(delta);
            }
            else
            {
                ProcessSupply();
                if (_simulCheck && Supplying)
                {
                    StepSimulCheckSupply();   // --simul-check 带档案时的带入面板步骤（simul-c C3）：这一阶段不经过 DriveSimul
                }
            }

            _frame++;
            if (_screenshotFrame >= 0 && _frame >= _screenshotFrame)
            {
                _screenshotFrame = -1;
                BeginCapture();
            }

            return;
        }

        try
        {
            if (_simulMode)
            {
                DriveSimul(delta);   // 新玩法（simul-a A3）：取代经典的本机演出 / 回合推进 / 带入结算三步
            }
            else
            {
                TakeLocalShow();
                Drive(delta);
                CheckCarrySettlement();
            }
        }
        catch (System.Exception ex) when (Unattended)
        {
            // testing.md「自检中途抛异常 MUST 以非 0 退出」：引擎会把 _Process 里的异常记成错误后继续下一帧，自动演示照样跑完并报 0（段 D-a 实测：
            // 链接后公开补充载荷抛出被吞掉三次、退出码仍为 0）。无人值守下在这里接住、打印、以 1 退出；有人值守照旧由引擎记录。
            GD.PrintErr($"[siege] 错误：无人值守自检第 {_frame} 帧推进对局时抛出：{ex}");
            SetProcess(false);
            SetProcessInput(false);
            SetProcessUnhandledInput(false);
            GetTree().Quit(1);
            return;
        }

        UpdateCamera(delta);
        StepPowerBursts(delta);
        // 分块流式加载（big-map D9）：相机输入之后按注视点更新加载集，变了就重画棋子与叠加层；小图恒为 false。
        if (_board.UpdateStreaming())
        {
            _dirty = true;
        }

        if (_minimap.Visible)
        {
            _minimap.SetView(_board.Rig.Pose, _board.Rig.VisibleWidth, _board.Rig.VisibleDepth);
        }

        UpdateHover();

        if (_dirty)
        {
            _dirty = false;
            if (NewEdits() is { IsEmpty: false } fresh)
            {
                _flash = _flash with { Edits = fresh };
                _flashTimer = FlashSeconds;
                GD.Print($"[terrain-edit] 第 {_frame} 帧、第 {CurrentRound} 大回合落成：{string.Join("、", fresh.Select(Labels.TerrainEdit))}");
            }

            RefreshViews();
        }

        _frame++;
        if (_pickCheck && _frame >= 2)
        {
            // 等到相机与视口都就绪的第 2 帧再投影，_Ready 里视口尺寸可能还没定。
            // 自检中途抛异常也必须以失败退出：否则异常只被引擎记一笔，自动演示接着跑完、退出码 0，等于自检没跑却报通过。
            _pickCheck = false;
            bool passed = false;
            try
            {
                passed = RunPickCheck();
            }
            finally
            {
                if (!passed || !_autoDemo)   // retire-legacy-maps 3.6：图形版只有链接模式，模式判定删除
                {
                    QuitChecked(passed && !_flagCheckFailed ? 0 : 1);
                }
            }

            if (passed && _autoDemo)
            {
                // open-map 实施裁决 A7：锁定后全图已可见，拾取只在锁定后对全图跑这一轮；"链接后重跑"随拼接一并取消（段 B 删代码），通过即退出。
                GD.Print("[pick-check] 锁定后全图一轮通过；open-map 起不再有链接，退出");
                QuitChecked(_flagCheckFailed ? 1 : 0);   // 大图插旗点击路径自检（[flag]）失败也要以失败退出
            }

            return;
        }

        // --overview：截图前两帧切到全局预览（只用于截全图；对局中用 M 键 / "全局"按钮）。
        if (_shotOverview && _screenshotFrame >= 0 && _frame >= _screenshotFrame - 2 && !_board.Rig.IsOverview)
        {
            ToggleOverview();
        }

        // --shot-board：截图前两帧把相机对准指定的那块棋盘（只用于截近景）。
        if (_shotBoard is { } plateIndex && _screenshotFrame >= 0 && _frame >= _screenshotFrame - 2)
        {
            _shotBoard = null;
            if (!FrameBoardForShot(plateIndex))
            {
                return;
            }
        }

        if (_screenshotFrame >= 0 && _frame >= _screenshotFrame && RecruitShotReady() && ForbiddenShotReady() && _shotShow is null && _revealAtMs < 0 && SimulShotReady())
        {
            _screenshotFrame = -1;
            BeginCapture();
        }

        if (_screenshotFrame >= 0 && PowerCardShotReady())
        {
            _screenshotFrame = -1;
            GD.Print($"[power-card] 第 {_frame} 帧取图：{_hud.ViewerBurstFrameNow}");
            BeginCapture();
        }
    }

    /// <summary>
    /// <c>--shot-show=power-card</c> / <c>power-card-roll</c> 的取图点（power-map）：本机确认后地图飘字播到收束段三成（亮环、火花、总增量已出）/ 个人卡片飙升段三成。
    /// </summary>
    private bool PowerCardShotReady() => _shotShow switch
    {
        "power-card" => _hud.ViewerBurstFrameNow is { Phase: PowerBurstPhase.Finale, PhasePermille: >= 300 },
        "power-card-roll" => _hud.ViewerBurstFrameNow is { Phase: PowerBurstPhase.Soar, PhasePermille: >= 300 },
        _ => false,
    };

    /// <summary>
    /// <c>--shot-board=</c>：把相机对准棋盘清单里的第 <paramref name="index"/> 块棋盘——注视点取其外接矩形中心，
    /// 距离取"整块可见并在四周各留开局余量"（与开局对准出生平台同一口径，经视图模型夹取）。下标越界以退出码 1 结束。
    /// </summary>
    private bool FrameBoardForShot(int index)
    {
        ImmutableArray<BoardPlate> plates = CurrentWorld.Board().Boards;
        if (index >= plates.Length || CameraHome.Platform(plates[index].Cells(), _board.PlaneCenterOf) is not { } rect)
        {
            GD.PrintErr($"[siege] 错误：--shot-board={index} 越界，本图的棋盘清单共 {plates.Length} 块。");
            SetProcess(false);
            GetTree().Quit(1);
            return false;
        }

        Vector2 size = SyncAspect();
        float pad = 1f + (2f * BoardCamera.OpeningMargin);
        float aspect = size.X > 0f && size.Y > 0f ? size.X / size.Y : 16f / 9f;
        _board.Rig.Set(new CameraPose(rect.CenterX, rect.CenterZ, BoardCamera.DistanceToShow(System.Math.Max(rect.Depth + pad, (rect.Width + pad) / aspect))));
        ApplyCamera("截图对准棋盘");
        _dirty = true;
        BoardPlate plate = plates[index];
        GD.Print($"[siege] 截图取景：棋盘清单第 {index} 块（{(plate.Kind == BoardPlateKind.Birth ? "出生" : "公共")}棋盘，{plate.Width}×{plate.Height}，左下角 {plate.Origin.ToNotation()}），共 {plates.Length} 块");
        return true;
    }

    /// <summary>
    /// 截图时机：未给 <c>--shot-recruit-collapsed</c> 时恒为真（既有截图行为不变）；给了则要等本机玩家处在征募阶段、
    /// 自动演示已选取一枚（征募面板显示"已选"）的那一帧。
    /// </summary>
    private bool RecruitShotReady() =>
        !_shotRecruitCollapsed
        || (_session.IsMyTurn && _session.Match.Stage == TurnStage.Recruit && _session.RecruitPanel is { PicksMade: > 0 });

    /// <summary>
    /// 截图时机：未给 <c>--shot-forbidden</c> 时恒为真（既有截图行为不变）；给了则要等轮到本机玩家、处在部署阶段
    /// （征募面板已关，不盖棋盘）且默认棋盘上至少有一个单子禁手的那一帧。有没有禁手只读视图模型。
    /// </summary>
    private bool ForbiddenShotReady() =>
        !_shotForbidden
        || (_session.IsMyTurn && _session.Match.Stage == TurnStage.Deploy && _session.World.Board().Cells.Any(c => c.Forbidden is not null));

    /// <summary>
    /// <c>--shot-cell=</c> / <c>--shot-forbidden</c>：把相机注视点移到指定格（后者取第一个单子禁手格），缩放不变。
    /// 全局预览下不动相机。格不在棋盘上以退出码 1 结束。
    /// </summary>
    private bool AimForShot()
    {
        DefaultBoardView board = CurrentWorld.Board();
        Coord? target = _shotCell ?? (_shotForbidden ? board.Cells.FirstOrDefault(c => c.Forbidden is not null)?.Coord : null);
        if (target is { } cell && !_board.Rig.IsOverview)
        {
            if (cell.X >= board.Width || cell.Y >= board.Height)
            {
                GD.PrintErr($"[siege] 错误：--shot-cell={cell.ToNotation()} 不在本图棋盘上（{board.Width}×{board.Height}）。");
                SetProcess(false);
                GetTree().Quit(1);
                return false;
            }

            SyncAspect();
            (float x, float z) = _board.PlaneCenterOf(cell);
            _board.Rig.Set(new CameraPose(x, z, _shotNear ? _board.Rig.Nearest : _board.Rig.Pose.Distance));
            ApplyCamera("截图对准格");
        }

        if (_shotForbidden || _shotCell is not null)
        {
            BoardCellView[] marked = [.. board.Cells.Where(c => c.Forbidden is not null)];
            GD.Print($"[forbidden-marks] 截图取景：当前行动 {(_session.Match.CurrentPlayer is { } actor ? Labels.Player(actor) : "无")}"
                + $"（{(_session.IsMyTurn ? "本机玩家" : "非本机玩家")}），单子禁手 {marked.Length} 格"
                + $"（自杀手 {marked.Count(c => c.Block == PlacementBlock.Suicide)} / 同形 {marked.Count(c => c.Block == PlacementBlock.Superko)} / 破坏活形 {marked.Count(c => c.Block == PlacementBlock.BreaksLife)}）"
                + $"{(marked.Length == 0 ? string.Empty : "：" + string.Join("、", marked.Take(12).Select(c => HoverReadout.Of(c.Coord, board))))}"
                + $"；全局预览 {(_board.Rig.IsOverview ? "开" : "关")}，对准 {(target is { } t && !_board.Rig.IsOverview ? t.ToNotation() : "未动")}，"
                + $"地图 {board.Width}×{board.Height}，末列列标 {new Coord(board.Width - 1, 0).Column}（字号 {Siege.Presentation.Style.CoordinateLabelStyle.ColumnFontSizeOf(new Coord(board.Width - 1, 0).Column)}）");

            // 底边列标的取景自证：锚点（BoardGeometry 的唯一映射）投影到屏幕后落在画面内的有哪些、相邻两个相距多少像素。
            Rect2 screen = GetViewport().GetVisibleRect();
            (string Column, Vector2 At)[] shown =
            [
                .. Enumerable.Range(0, board.Width)
                    .Select(x => (Column: new Coord(x, 0).Column, Anchor: BoardGeometry.ColumnLabelAnchor(x, board.Width, board.Height, far: false)))
                    .Where(l => !_board.Camera.IsPositionBehind(l.Anchor))
                    .Select(l => (l.Column, At: _board.Camera.UnprojectPosition(l.Anchor)))
                    .Where(l => screen.HasPoint(l.At)),
            ];
            GD.Print(shown.Length == 0
                ? "[forbidden-marks] 底边列标：画面内 0 个"
                : $"[forbidden-marks] 底边列标：画面内 {shown.Length} 个（{shown[0].Column}–{shown[^1].Column}，其中双字母 {shown.Count(l => l.Column.Length > 1)} 个），"
                    + $"屏幕纵坐标 {shown.Min(l => l.At.Y):0}–{shown.Max(l => l.At.Y):0} / 视口高 {screen.Size.Y:0}，"
                    + $"相邻列标相距 {(shown.Length > 1 ? (shown[^1].At.X - shown[0].At.X) / (shown.Length - 1) : 0f):0.0} 像素");
        }

        return true;
    }

    /// <summary>
    /// 进入截图流程：<b>先把盖住棋盘的面板全部关掉</b>再重刷一次，等本帧绘制完成后才取画面。
    /// </summary>
    /// <remarks>
    /// 两个坑都在这里治：①「全玩家手牌信息面板」与信息层会整块盖住棋盘（无人值守演示每个部署回合都会开一次），
    /// 截到就废；②<c>GetViewport().GetTexture()</c> 拿的是<b>上一帧已绘制</b>的画面，在 <c>_Process</c> 里直接取
    /// 会截到本帧刷新之前的状态——控制台打印的读数与图像因此对不上（旧的 edit-targets / fence-after 两张就是这么废的）。
    /// 进入本流程后 <see cref="_shotPending"/> 冻结 <c>Drive</c>，画面不再变，打印的读数即图像所示。
    /// </remarks>
    private void BeginCapture()
    {
        _shotPending = true;
        _layers.Back();
        _handPanel.Back();
        if (_shotHandInfo)
        {
            _handPanel.ClickButton();
        }

        if (_shotPower)
        {
            _layers.Toggle(TacticalLayer.Power);
        }

        if (_shotGroups)
        {
            _layers.Toggle(TacticalLayer.Board);
            if (_layers.Reading != BoardReading.Groups)
            {
                _layers.CycleReading();
            }
        }

        if (_shotOwnership)
        {
            _layers.Toggle(TacticalLayer.Board);
            if (_layers.Reading != BoardReading.Ownership)
            {
                _layers.CycleReading();
            }
        }

        if (!AimForShot())
        {
            return;
        }

        _dirty = false;
        RefreshViews();
        ShowMenuShots();   // --shot-menu / --shot-result（home-settings 第二期）：对局面板刷新之后再叠菜单 / 示例结果框

        // life-shape 3.4 取景自证：打印本帧视图模型里的禁入格与已活棋串数量（都取自 Presentation，不在引擎侧判活形）。
        DefaultBoardView shotBoard = CurrentWorld.Board();
        int alive = CurrentWorld.Layer(TacticalLayer.Board, BoardReading.Groups) is LibertyLayerContent groups
            ? groups.Groups.Count(g => g.Mark == GroupMark.Alive)
            : 0;
        GD.Print($"[life-shape] 截图取景：当前行动 {(_session.Match.CurrentPlayer is { } actor ? Labels.Player(actor) : "无")}，禁入格 {shotBoard.Cells.Count(c => c.Block == PlacementBlock.LifeForbidden)}，已活棋串 {alive}，棋串读法 {(_layers.Active == TacticalLayer.Board && _layers.Reading == BoardReading.Groups ? "开" : "关")}");

        // chibi-world 段 ③ 取景自证：本帧视图模型里地图信物 / 预告 / 持物的格（取自 Presentation），方便挑一格拍信物标记近景。
        string RelicCells(RelicMarker marker) => string.Join(" ", shotBoard.Cells.Where(c => c.Relic == marker).Select(c => $"{c.Coord.ToNotation()}({c.Surface})"));
        GD.Print($"[relic-marks] 截图取景：地图信物 {RelicCells(RelicMarker.OnMap)}；预告 {RelicCells(RelicMarker.Forecast)}；持物 {RelicCells(RelicMarker.Held)}");
        if (_shotRecruitCollapsed)
        {
            CaptureRecruitPairWhenDrawn(_screenshotPath);
            return;
        }

        CaptureWhenDrawn(_screenshotPath);
    }

    /// <summary>把当前状态刷到棋盘与 HUD。选图阶段 HUD 只显示选图面板（对局面板隐藏），棋盘照常刷新——预览与插旗前的盘面是同一条渲染路径。</summary>
    private void RefreshViews()
    {
        if (_simul is not null)
        {
            RefreshViewsSimul();   // 新玩法开局之后（simul-a A3）；选座阶段仍走下面的现有刷新
            return;
        }

        ShowMask mask = ShownMask();
        _board.Refresh(_session.World, _layers.Active, _layers.Reading, _layers.Treatment, LibertyThresholds.Default, _flash, _hover, mask, GridRange());
        _hud.SetHoverReadout(HoverReadout.Of(_hover, _session.World.Board())); // life-shape 3.4：盘面变了（如新成活形），悬停格的禁入读数随之刷新
        _minimap.Visible = _board.Streaming && !Selecting && !Supplying && !_minimapHidden;
        if (_minimap.Visible)
        {
            _minimap.Refresh(_session.World.Board(), _session.ZoneOwners, _board.Rig.Pose, _board.Rig.VisibleWidth, _board.Rig.VisibleDepth);
        }

        if (Selecting)
        {
            if (_titleOpen)
            {
                _hud.ShowTitle(VersionText(), _homeProfileLine, SettingsViewNow().LastChoiceSummary);
                return;
            }

            _hud.HideTitle();
            // PreviewThumbnail 先于 _previewBoard 求值（参数自左向右）：两者按标识一起缓存。
            // 首页的地图摘要与全文、档案条都经 HomePanelText（home-settings 裁决 4 / 5）；档案条只在进入首页 / 返回 / 切开关时重算，这里不读文件。
            DefaultBoardView home = _session.World.Board();
            _hud.ShowMapSelect(_select!, HomePanelText.MapLine(home), HomePanelText.MapDetail(home), _homeProfileLine, PreviewThumbnail(), _previewBoard, _pick);
            return;
        }

        if (Supplying)
        {
            RefreshSupply();
            return;
        }

        _hud.OverviewActive = _board.Rig.IsOverview;
        _hud.FollowActive = _follow.Enabled;
        _hud.OverviewAvailable = _board.Rig.OverviewAvailable;   // 一屏看不全才出现"全局"按钮（viewport-camera「全局预览」）
        if (_session.RoundCapNotice is { } capNotice && capNotice != _loggedRoundCapNotice)
        {
            _loggedRoundCapNotice = capNotice;
            GD.Print($"[round-cap] 第 {_frame} 帧、第 {_session.Match.MajorRound} 大回合：{capNotice}");
        }
        SyncRecruitCollapse();
        // 演出未播完时终局面板不显示（settlement-show-callouts「横幅节拍」：终局面板在横幅播完后才出现）；无人值守零时长下时间线创建即播完，行为不变。
        _hud.Refresh(_session, _layers, _handPanel, _recruitCollapse, mask, deferResult: ShowPlaying);
        if (_simulMode)
        {
            _hud.RefreshSimulPickSeat();   // 新玩法选座阶段（simul-a A3 S3）：中央说明换成新玩法版
        }
        RefreshCarry();
    }

    /// <summary>
    /// 大图局部格网该画的范围（big-map 裁决 7）：本机部署阶段的合法落子范围（Core 唯一实现 <see cref="MatchSession.MyLegalRange"/>），盘上暂放了匠人时并上改造范围
    /// （<see cref="MatchFlow.EditScopeFor"/>）。其余时刻与小图为 <c>null</c>（不画）。
    /// </summary>
    private IReadOnlySet<Coord>? GridRange()
    {
        if (!_board.Streaming || !_session.IsMyTurn || _session.Match.Stage != TurnStage.Deploy)
        {
            return null;
        }

        IReadOnlySet<Coord> range = _session.MyLegalRange;
        if (!_session.Staged.Any(p => p.Type == PieceType.Artisan))
        {
            return range;
        }

        var merged = new HashSet<Coord>(range);
        merged.UnionWith(_session.Match.EditScopeFor(_session.Me));
        return merged;
    }

    private async void CaptureWhenDrawn(string path)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        Capture(path);
        if (_shotShow == "banner" && _session.IsOver && ShowPlaying)
        {
            // 终局横幅：截图已存盘，解冻继续播完演出，由 FinishShow 打印"横幅播完后中央面板开"的自证行再退出。
            _verifyResultAfterShow = true;
            _shotPending = false;
            return;
        }

        if (_perfSampleSeconds > 0d && DisplayServer.GetName() != "headless")
        {
            // 稳态采样（board-render-perf 2.3）：取图流程已冻结驱动与刷新，画面就是刚存盘的那一幅；数这段时间实际画了多少帧。
            ulong start = Time.GetTicksUsec();
            int frames = 0;
            while ((Time.GetTicksUsec() - start) / 1e6d < _perfSampleSeconds)
            {
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                frames++;
            }

            double seconds = (Time.GetTicksUsec() - start) / 1e6d;
            GD.Print($"[perf-steady] 取图后冻结 {seconds:0.00} 秒共 {frames} 帧：平均 {frames / seconds:0.0} 帧/秒（帧间隔 {seconds * 1000d / frames:0.00} ms）；"
                + $"引擎最近一秒读数 帧率 {Performance.GetMonitor(Performance.Monitor.TimeFps):0}，单帧处理 {Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000d:0.00} ms；"
                + $"绘制调用 {Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame):0}，对象 {Performance.GetMonitor(Performance.Monitor.RenderTotalObjectsInFrame):0}，"
                + $"图元 {Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame):0}；垂直同步 {DisplayServer.WindowGetVsyncMode()}");
        }

        QuitChecked(0);
    }

    /// <summary>
    /// <c>--shot-recruit-collapsed</c>：同一帧局面先截展开，再经 <see cref="ToggleRecruitCollapse"/>（与 V 键同一入口）收起、重刷、等下一帧绘制完成截收起。
    /// 演示在截图流程中已冻结，两张图只差面板与提示条。
    /// </summary>
    private async void CaptureRecruitPairWhenDrawn(string path)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        PrintRecruitShot();
        Capture(path);

        ToggleRecruitCollapse();
        _dirty = false;
        RefreshViews();
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        string collapsed = System.IO.Path.ChangeExtension(path, null) + "-collapsed" + System.IO.Path.GetExtension(path);
        PrintRecruitShot();
        Capture(collapsed);
        QuitChecked(_recruitCollapse.IsCollapsed && _hud.RecruitBarOpen && !_hud.CenterPanelOpen ? 0 : 1);
    }

    /// <summary>
    /// 征募截图的取景自证（testing.md「截图取图要等本帧绘制完成」第 ③ 条）：面板 / 提示条开关、提示条矩形，
    /// 以及棋盘四边坐标标注的锚点投影到屏幕后落在提示条（外扩 20 像素，约一个标注字的半宽）内的个数——应为 0。
    /// </summary>
    private void PrintRecruitShot()
    {
        Rect2 bar = _hud.RecruitBarRect;
        Rect2 grown = bar.Grow(20f);
        Rect2 view = GetViewport().GetVisibleRect();
        int width = CurrentMap.Width;
        int height = CurrentMap.Height;
        (Coord low, Coord high) = _board.Extent;
        Vector3[] anchors =
        [
            .. Enumerable.Range(low.X, high.X - low.X + 1).SelectMany(x => new[] { BoardGeometry.ColumnLabelAnchor(x, low.Y, width, height, far: false), BoardGeometry.ColumnLabelAnchor(x, high.Y, width, height, far: true) }),
            .. Enumerable.Range(low.Y, high.Y - low.Y + 1).SelectMany(y => new[] { BoardGeometry.RowLabelAnchor(y, low.X, width, height, right: false), BoardGeometry.RowLabelAnchor(y, high.X, width, height, right: true) }),
        ];
        Vector2[] onScreen = [.. anchors.Where(a => !_board.Camera.IsPositionBehind(a)).Select(a => _board.Camera.UnprojectPosition(a)).Where(view.HasPoint)];
        int covered = _hud.RecruitBarOpen ? onScreen.Count(grown.HasPoint) : 0;
        RecruitPanelView? panel = _session.RecruitPanel;
        GD.Print($"[recruit-collapse] 第 {_session.Match.MajorRound} 大回合征募：面板 {(_recruitCollapse.IsCollapsed ? "收起" : "展开")}，中央面板 {(_hud.CenterPanelOpen ? "开" : "关")}，"
            + $"提示条 {(_hud.RecruitBarOpen ? $"开 ({bar.Position.X:0}, {bar.Position.Y:0}) {bar.Size.X:0}×{bar.Size.Y:0}" : "关")}；"
            + $"展示 {panel?.ShowCount} 已选 {panel?.PicksMade} 还可选 {panel?.PicksRemaining}；"
            + $"坐标标注 共 {anchors.Length} 个、画面内 {onScreen.Length} 个、落在提示条内 {covered} 个");
    }

    /// <summary>
    /// 分层拾取往返检查：对视图模型里每个可落子格，把它（含高度）的格心投影到屏幕，再通过实际点击和悬停所用的 <see cref="BoardView.TryPickScreen"/> 拾取，
    /// 必须回到同一格。高台边缘格是最容易错的地方——射线若先落到身后低地格就会在这里暴露。只用视图模型与棋盘视图，不读地图。
    /// </summary>
    /// <remarks>
    /// <para>动态相机（viewport-camera「动态相机下的拾取正确」）分两层，任一层失败即整体失败，失败行指出位姿与格坐标：</para>
    /// <para>① <b>逐格居中</b>（全严格）：把每个可落子格尽量移到画面中心（受夹取），在最近、最远两种缩放下各验一次，必须往返到同一格。
    /// 这是「俯角 60° 下高台向远处只投 0.40 格遮挡」那条论证的直接验证——它只在注视点附近成立，所以就在注视点附近验；
    /// 一屏看全的地图上「最远」居中位姿就是旧固定相机。
    /// <b>例外只有一种</b>（map-generator 3.5，生成图上实测到）：注视点在<b>纵深方向</b>被边界夹取、该格落在注视点的<b>远侧</b>（最远缩放下贴近地图远边的几行），
    /// 视线比 60° 浅，上面那条论证的前提不成立——此时按 ② 的口径分类，且只认<b>紧邻</b>的格：拾到层数严格更高、离相机更近、在该格<b>正前或斜前一行</b>（行号小 1、列差不超过 1；同一行的左右邻格遮不住格心，不算）的格 → 记「遮挡」并打印，不算失败；其余仍是失败。
    /// 判据是注视点与格心的实际偏差，不是"凡失败就算没居中"。只有横向被夹取（纵深居中）的格<b>不在例外内</b>：台面向远处的遮挡只取决于纵深方向的视线分量，
    /// 横向偏移不加深它——段 C 检查实测：把横向夹取也算进例外，"缩放带 5° 俯角变化"这个真错误在 v4 上会被当成遮挡放过（<c>B5 → B4</c>，退出码 0）。
    /// 落在注视点近侧的格视线更陡，同样全严格。并且<b>每个可落子格至少要在一种缩放下严格往返到自己</b>，否则整体失败——
    /// 例外只免掉"这一档缩放下看不见它"，免不掉"哪一档都点不到它"。</para>
    /// <para>② <b>7 个位姿</b>（中心、四角夹取位、最近、最远；位姿表在视图模型里）：每个位姿验<b>格心落在画面内</b>的全部格。
    /// 透视相机下屏幕上部的射线俯角远小于 60°（视场 54° → 顶边只有 33°），紧贴 h=2 崖壁身后的低地格心在那里会被高台顶面<b>真实遮住</b>，
    /// 此时拾到高台才是对的（规格：点在某格顶面的屏幕投影内即选中该格）。故不一致时分类：拾到的格层数严格更高、且离相机更近 → 记「遮挡」并打印，不算失败；
    /// 未命中、拾到同层或更低的格 → 失败。另要求每个可落子格至少在一个位姿下被验到。
    /// 注视地图中心的位姿（中心 / 最近 / 最远 / 全局预览）画面内 MUST 有可落子格；四个角位姿在随机生成图上可能整屏都是深水与障碍
    /// （map-generator 3.5 实测 <c>gen:1:p5</c> 右上角），此时没有可验的格——打印出来、不算失败，由"每格至少验到一次"兜住覆盖面。</para>
    /// </remarks>
    private bool RunPickCheck()
    {
        Vector2 size = GetViewport().GetVisibleRect().Size;
        var view = new Rect2(Vector2.Zero, size);
        DefaultBoardView pickBoard = _session.World.Board();
        BoardCellView[] cells = [.. pickBoard.Cells.Where(c => c.Terrain == Terrain.Playable)];
        int allPlayable = cells.Length;
        if (_board.Streaming && cells.Length > PickSample)
        {
            // big-map D9：大图按坐标散列确定性抽 2000 格（整图 1.5 万格逐格两档居中 + 多位姿要跑很久，而拾取结论只取决于几何）；同一张图每次抽到同一批。
            cells = [.. cells.OrderBy(c => PickHash(c.Coord)).ThenBy(c => c.Coord).Take(PickSample)];
            GD.Print($"[pick-check] 大图抽样：按坐标散列从 {allPlayable} 个可落子格里确定性抽 {cells.Length} 格（区块已加载 {_board.ChunkCounts.Loaded} / {_board.ChunkCounts.Total}；未加载区块的格按几何拾取）");
        }

        CameraPose saved = _board.Rig.Pose;
        bool ok = cells.Length > 0;
        if (_board.Streaming)
        {
            // 小地图往返（裁决 8 / D9；段 B check）：格心 → 世界（BoardGeometry.Center 唯一映射）→ 格坐标（CellPositionOf 反算，须回到整数格）→ 小地图像素 → 格，须回到同一格；
            // 小地图点击跳转（Minimap.CellClicked → JumpTo → PlaneCenterOf）走的就是这两段映射的反向。
            var minimap = new Vector2(Minimap.SizePx, Minimap.SizePx);
            int roundTrips = cells.Count(c =>
            {
                (float x, float z) = _board.PlaneCenterOf(c.Coord);
                Vector2 at = BoardGeometry.CellPositionOf(new Vector3(x, 0f, z), pickBoard.Width, pickBoard.Height);
                Coord back = BoardGeometry.MinimapCellAt(BoardGeometry.MinimapPixelOf(at.X + 0.5f, at.Y + 0.5f, pickBoard.Width, pickBoard.Height, minimap), pickBoard.Width, pickBoard.Height, minimap);
                return Mathf.IsEqualApprox(at.X, c.Coord.X) && Mathf.IsEqualApprox(at.Y, c.Coord.Y) && back == c.Coord;
            });
            ok &= roundTrips == cells.Length;
            GD.Print($"[minimap] 格心 → 世界 → 格坐标 → 小地图像素 → 格 往返一致 {roundTrips} / {cells.Length}；{(roundTrips == cells.Length ? "通过" : "失败")}");
        }

        // board-link-mode D-c（回收 D12 / D24 的"无可验"例外）：注视中心的位姿不再注视画布中心，而是注视"画幅中心最近的可落子格"——
        // 多位姿层的中心 / 最近 / 最远三档都以它为注视点，画面内必须有格的要求照旧成立。
        // 没有可落子格（如插旗未锁定就跑自检）时注视画幅中心，随后按"可落子格 0"失败退出，不在这里抛异常。
        PlaneRect frame = _board.Rig.Bounds;
        (float centerX, float centerZ) = cells.Length == 0 ? (frame.CenterX, frame.CenterZ)
            : _board.PlaneCenterOf(cells.OrderBy(c => Flat(_board.CenterOf(c.Coord) - new Vector3(frame.CenterX, 0f, frame.CenterZ))).ThenBy(c => c.Coord).First().Coord);

        // ① 逐格居中
        var strict = new HashSet<Coord>();
        foreach ((string label, float distance) in new[] { ("最近", _board.Rig.Nearest), ("最远", _board.Rig.Farthest) })
        {
            var failures = new List<string>();
            var offCenter = new List<string>();
            foreach (BoardCellView cell in cells)
            {
                (float x, float z) = _board.PlaneCenterOf(cell.Coord);
                _board.Rig.Set(new CameraPose(x, z, distance));
                _board.ApplyCameraPose();
                Vector3 center = _board.CenterOf(cell.Coord);
                Vector2 screen = _board.Camera.UnprojectPosition(center);
                bool hit = _board.TryPickScreen(screen, out Coord picked);
                if (hit && picked == cell.Coord)
                {
                    strict.Add(cell.Coord);
                }
                else
                {
                    CameraPose at = _board.Rig.Pose;
                    Vector3 eye = _board.Camera.Position;
                    bool beyondFocus = at.FocusZ - z > 1e-3f;
                    bool adjacent = hit && picked.Y == cell.Coord.Y - 1 && System.Math.Abs(picked.X - cell.Coord.X) <= 1;
                    bool blocked = beyondFocus && adjacent && _board.LevelOf(picked) > cell.Height && Flat(_board.CenterOf(picked) - eye) < Flat(center - eye);
                    (blocked ? offCenter : failures).Add(
                        $"{cell.Coord.ToNotation()}(h{cell.Height}) → {(hit ? $"{picked.ToNotation()}(h{_board.LevelOf(picked)})" : "未命中")}〔注视点 ({at.FocusX:0.###}, {at.FocusZ:0.###})〕");
                }
            }

            ok &= failures.Count == 0;
            GD.Print($"[pick-check] 逐格居中·{label}（距离 {distance:0.###}）：可落子格 {cells.Length}，往返一致 {cells.Length - failures.Count - offCenter.Count}，"
                + $"纵深夹取后落在注视点远侧、被紧邻的更近高台遮挡 {offCenter.Count}{(offCenter.Count == 0 ? string.Empty : "（" + string.Join("、", offCenter) + "）")}，"
                + $"失败 {failures.Count}{(failures.Count == 0 ? string.Empty : "：" + string.Join("、", failures))}");
        }

        string[] neverStrict = [.. cells.Where(c => !strict.Contains(c.Coord)).Select(c => c.Coord.ToNotation())];
        ok &= neverStrict.Length == 0;
        GD.Print($"[pick-check] 逐格居中·合计：至少在一种缩放下严格往返的格 {strict.Count} / {cells.Length}"
            + (neverStrict.Length == 0 ? string.Empty : "；哪一档都点不到：" + string.Join("、", neverStrict)));

        // ② 7 个位姿
        var verified = new HashSet<Coord>();
        // 一屏看不全的地图另加"全局预览"一档：距离越过平时的最远上限，是拾取要另验的新距离段。
        // 四角位姿按画幅（当前战场 ∪ 占位的包围盒）取；注视中心的三档把注视点换到画幅中心最近的可落子格（距离不变，仍经视图模型夹取）。
        List<(string Name, System.Action Apply)> stages = [.. _board.Rig.CheckPoses().Select(p => (p.Name, (System.Action)(() =>
            _board.Rig.Set(p.Name is "中心" or "最近" or "最远" ? new CameraPose(centerX, centerZ, p.Pose.Distance) : p.Pose))))];
        if (_board.Rig.OverviewAvailable)
        {
            stages.Add(("全局预览", () =>
            {
                _board.Rig.Set(saved);
                _board.Rig.ToggleOverview();
            }));
        }

        if (_board.Streaming)
        {
            // 大图没有全局预览、7 个固定位姿看不全 150×150：另按最远缩放的所见范围在可行矩形上铺一组"扫描"位姿（相邻重叠 20%），让每个抽样格至少在一个位姿下被验到。
            _board.Rig.Set(new CameraPose(centerX, centerZ, _board.Rig.Farthest));
            PlaneRect feasible = _board.Rig.Feasible;
            float farthest = _board.Rig.Farthest;
            int columns = System.Math.Max(1, (int)System.Math.Ceiling(feasible.Width / (_board.Rig.VisibleWidth * 0.8f))) + 1;
            int rows = System.Math.Max(1, (int)System.Math.Ceiling(feasible.Depth / (_board.Rig.VisibleDepth * 0.8f))) + 1;
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < columns; c++)
                {
                    float x = columns == 1 ? feasible.CenterX : feasible.MinX + (feasible.Width * c / (columns - 1));
                    float z = rows == 1 ? feasible.CenterZ : feasible.MinZ + (feasible.Depth * r / (rows - 1));
                    stages.Add(($"扫描 {r + 1}/{rows}·{c + 1}/{columns}", () => _board.Rig.Set(new CameraPose(x, z, farthest))));
                }
            }

            _board.Rig.Set(saved);
            GD.Print($"[pick-check] 大图扫描位姿 {rows}×{columns} 个（最远缩放 {farthest:0.###}，可行矩形 {feasible.Width:0.#}×{feasible.Depth:0.#}）");
        }

        foreach ((string name, System.Action apply) in stages)
        {
            apply();
            CameraPose pose = _board.Rig.Pose;
            _board.ApplyCameraPose();
            Vector3 eye = _board.Camera.Position;
            var failures = new List<string>();
            var occluded = new List<string>();
            int inView = 0;
            foreach (BoardCellView cell in cells)
            {
                Vector3 center = _board.CenterOf(cell.Coord);
                if (_board.Camera.IsPositionBehind(center))
                {
                    continue;
                }

                Vector2 screen = _board.Camera.UnprojectPosition(center);
                if (!view.HasPoint(screen))
                {
                    continue;
                }

                inView++;
                verified.Add(cell.Coord);
                bool hit = _board.TryPickScreen(screen, out Coord picked);
                if (hit && picked == cell.Coord)
                {
                    continue;
                }

                string line = $"{cell.Coord.ToNotation()}(h{cell.Height}) → {(hit ? $"{picked.ToNotation()}(h{_board.LevelOf(picked)})" : "未命中")}";
                bool blocked = hit && _board.LevelOf(picked) > cell.Height && Flat(_board.CenterOf(picked) - eye) < Flat(center - eye);
                (blocked ? occluded : failures).Add(line);
            }

            // 注视中心的三档画面内必须有格（testing.md）：注视点已换到最近的可落子格，所以不需要任何"无可验"例外（D-c 回收 D12 / D24）。
            bool focusedOnCenter = name is "中心" or "最近" or "最远";
            ok &= failures.Count == 0 && (inView > 0 || !focusedOnCenter);
            GD.Print($"[pick-check] 位姿「{name}」注视点 ({pose.FocusX:0.###}, {pose.FocusZ:0.###}) 距离 {pose.Distance:0.###}：画面内可落子格 {inView}，"
                + $"往返一致 {inView - failures.Count - occluded.Count}，被更近的高台遮挡 {occluded.Count}{(occluded.Count == 0 ? string.Empty : "（" + string.Join("、", occluded) + "）")}，"
                + $"失败 {failures.Count}{(failures.Count == 0 ? string.Empty : "：" + string.Join("、", failures))}"
                + (inView == 0 && !focusedOnCenter ? "（该角视野内没有可落子格，无可验）" : string.Empty));
        }

        _board.Rig.Set(saved);
        _board.ApplyCameraPose();

        string[] missed = [.. cells.Where(c => !verified.Contains(c.Coord)).Select(c => c.Coord.ToNotation())];
        ok &= missed.Length == 0;
        GD.Print($"[pick-check] 可落子格 {cells.Length}{(cells.Length == allPlayable ? string.Empty : $"（抽样自 {allPlayable}）")}，至少在一个位姿下验到 {verified.Count}{(missed.Length == 0 ? string.Empty : "，未覆盖：" + string.Join("、", missed))}；{(ok ? "通过" : "失败")}");
        return ok;

        static float Flat(Vector3 v) => (v.X * v.X) + (v.Z * v.Z);

        // 抽样用的坐标散列（与地砖变体同一族散列，只决定抽哪些格，不进任何规则）。
        static uint PickHash(Coord c) => LowPolyMesh.Hash(unchecked((c.X * 73856093) ^ (c.Y * 19349663)), 7);
    }

    private void Drive(double delta)
    {
        if (RevealPreviewing)
        {
            DriveRevealPreview(delta);
            return;
        }

        // 结算演出播放中（settlement-show D5）：不调用任何推进对局的入口——不跑 AI 小回合、不推进本机玩家阶段、不收尾。
        // 镜头与信息层的输入在 _Process 里另行处理，不受影响。无人值守下时间线创建即播完，永远不进这里。
        if (!_show.IsFinished)
        {
            if (!_follow.IsTravelling)
            {
                AdvanceShow(delta);
            }
            return;
        }

        if (_session.IsMyTurn && (_follow.HasReturnPose || _follow.Suppressed))
        {
            _follow.OwnTurnStarted(_board.Rig.Pose);
        }

        // --home-check（home-settings 第二期）：跑满 2 个回合后经对局内菜单回到首页（重载场景），不走下面的停止点。
        if (_homeCheck && _autoDemo && StepHomeCheckLeave())
        {
            return;
        }

        // 自动演示的停止点（--rounds）：表现层自己的无人值守收尾，不改对局状态、不产生名次。
        if (_session.IsOver || (_autoDemo && _rounds > 0 && _session.Match.MajorRound > _rounds))
        {
            FinishAutoDemo();
            return;
        }

        if (_session.AwaitingZone)
        {
            if (_autoDemo)
            {
                if (_session.IsLargeMap)
                {
                    // big-map D9：大图没有座位，本机取合规旗格集合的正中一格（确定性次序），其余 AI 走既有盲选；经真实点击路径（OnBoardClicked → AfterFlagsLocked）并自检。
                    DemoPlantFlag();
                }
                else
                {
                    _session.ChooseZone(AutoZone - 1);
                    AfterFlagsLocked();
                }

                DefaultBoardView locked = _session.World.Board();
                Flow(_audit.FlagsLocked(locked, _session.World.OwnZone ?? -1, _session.MyBattlefieldCells));
            }

            return;
        }

        if (_session.IsMyTurn)
        {
            if (_autoDemo)
            {
                int round = _session.Match.MajorRound;
                if (round <= PublicRules.BuildProtectionRounds && _auditedBuildRound != round && _session.World.OwnZone is { } zone)
                {
                    // 构筑期（第 1–3 大回合）：合法落子范围只在自己的出生棋盘内（范围由 Core 唯一实现给出，这里只比对）。
                    _auditedBuildRound = round;
                    // 比对的是整块出生棋盘（棋盘清单），不是出生区（链接档的出生区是核心区，link-map-terrain D1）。
                    Flow(_audit.BuildingRange(round, _session.MyLegalRange, [.. _session.Match.Map.BirthBoard(zone).Cells()]));
                }
                else if (round > PublicRules.BuildProtectionRounds && !_auditedUnlock && _session.World.OwnZone is { } own)
                {
                    // 全图解禁（open-map D7）：第 4 大回合首次轮到本机时核对一次——范围 = 全图可落子格 − 本人禁入格（都读按座位视图模型），且大于自己棋盘的可落子格数。
                    _auditedUnlock = true;
                    DefaultBoardView board = _session.World.Board();
                    HashSet<Coord> playable = [.. board.Cells.Where(c => c.Terrain == Terrain.Playable).Select(c => c.Coord)];
                    HashSet<Coord> forbidden = [.. board.Cells.Where(c => c.LifeForbiddenBy is not null).Select(c => c.Coord)];
                    int ownPlayable = board.Placeholders.Where(p => p.Zone == own).SelectMany(p => p.Cells()).Count(playable.Contains);
                    Flow(_audit.Unlocked(round, _session.MyLegalRange, playable, forbidden, ownPlayable));
                }

                AutoStep();
                _dirty = true;
                return;
            }

            TurnStage before = _session.Match.Stage;
            _session.AdvanceHumanStages();
            if (_session.Match.Stage != before)
            {
                _dirty = true;
            }

            return;
        }

        // AI 回合：每回合之间留可见停顿，逐个小回合推进，高亮它的落子与被提子。
        _aiTimer -= delta;
        if (_aiTimer > 0d)
        {
            return;
        }

        // power-perf：地图势力飘字 / 个人卡片飙升还在播时不跑 AI 小回合。AI 想一手的那一帧要上百毫秒，
        // 压在飞光与卡片滚动中间画面会一顿一顿；等飘字播完再想（停顿计时与飘字并行，不额外叠加）。
        if (_hud.PowerBurstPlaying)
        {
            return;
        }

        PlayerId aiActor = _session.Match.CurrentPlayer!.Value;
        TurnFlash flash = _session.RunAiTurn();
        if (_session.LastAiLookahead is { } lookahead)
        {
            GD.Print($"[ai] {lookahead}");   // 专家的前瞻记录（会话日志可查）；前瞻宽度为 0 的三档不打
        }

        ImmutableArray<SettlementBeat> beats = _session.TakeSettlementBeats() ?? [];
        if (Unattended && !ShotShowWants(beats))
        {
            // 无人值守（D8）：节拍照常生成、时间线零时长；高亮与 AI 小回合之间的停顿保持引入演出之前的数值，帧序列不变。
            BeginShow(beats, ShowDuration.Zero, "AI");
            _flash = flash;
            _flashTimer = FlashSeconds;
            _aiTimer = _pause;
            _dirty = true;
            return;
        }

        // 有人在看：演出时长取代 AI 小回合之间的固定停顿（D5）；落子格 / 被提格的高亮等演出播完再挂（D6）。
        _pendingFlash = flash;
        BeginShow(beats, ShowDuration.Normal, "AI");
        FollowOpponent(aiActor, beats);
        _aiTimer = 0d;
    }

    private void FollowOpponent(PlayerId actor, ImmutableArray<SettlementBeat> beats)
    {
        _hud.SetTurnSummary(TurnSummary.Of(actor, beats), Visuals.FactionColorOf(actor));

        (float X, float Z)[] points =
        [
            .. beats.SelectMany(beat => beat switch
            {
                PlacementBeat placement => placement.Pieces.Select(p => p.Coord),
                CaptureBeat capture => capture.Pieces.Select(p => p.Coord),
                _ => [],
            }).Select(_board.PlaneCenterOf),
        ];
        SyncAspect();
        BoardCamera rig = _board.Rig;
        _follow.Begin(rig.Pose, rig.VisibleWidth, rig.VisibleDepth, rig.IsOverview, points);
    }

    // ---------- 结算演出（settlement-show）：节拍来自会话层，时间线与遮罩都在 Siege.Presentation.Show，这里只推进、取遮罩、画 ----------

    /// <summary>演出是否正在播放（经典时间线或新玩法两段六阶段演出）。</summary>
    private bool ShowPlaying => !_show.IsFinished || SimulShowPlaying;

    /// <summary>
    /// 本机玩家确认 / Pass 后（输入处理里已结算并重建世界）把会话层生成的节拍取来开演；无人值守（自动演示自己也会确认）零时长。
    /// 本机路径引入演出之前没有落子 / 被提高亮，无人值守下也照旧不挂，画面与基线相同。
    /// </summary>
    private void TakeLocalShow()
    {
        if (_session.TakeSettlementBeats() is not { } beats)
        {
            return;
        }

        if (Unattended && !ShotShowWants(beats))
        {
            BeginShow(beats, ShowDuration.Zero, "本机");
            return;
        }

        _pendingFlash = TurnFlash.Of(beats);
        _hud.SetTurnSummary(null, default);
        BeginShow(beats, ShowDuration.Normal, "本机");
    }

    private bool _burstShaking;

    /// <summary>逐帧推进地图势力飘字（跟着镜头投影走）；收束段的高档位轻震借用结算演出的镜头轻震入口，演出自己在播时由演出遮罩管轻震。</summary>
    private void StepPowerBursts(double delta)
    {
        int? shake = _hud.StepPowerBursts(delta, v => _board.Camera.IsPositionBehind(v) ? null : _board.Camera.UnprojectPosition(v));
        if (shake is { } permille)
        {
            _board.SetShake(permille);
            _burstShaking = true;
        }
        else if (_burstShaking)
        {
            _burstShaking = false;
            if (!ShowPlaying)
            {
                _board.SetShake(null);
            }
        }
    }

    /// <summary>
    /// 地图势力飘字（power-map）：正常时长的一次结算（本机或 AI），行动玩家 = 落子的主人；这一手让他自己势力上涨就在落子中心挂一条飘字，
    /// 本机玩家的那条定格后飞入个人卡片。Pass（没有落子）不挂。等演出走到势力节拍再开演。
    /// </summary>
    private void ArmPowerBurst(ImmutableArray<SettlementBeat> beats)
    {
        PlacedPiece[] placed = [.. beats.OfType<PlacementBeat>().SelectMany(b => b.Pieces)];
        if (placed.Length == 0)
        {
            return;
        }

        PlayerId actor = placed[0].Owner;
        if (beats.OfType<PowerBeat>().SelectMany(b => b.Changes).FirstOrDefault(c => c.Player == actor) is not { } change)
        {
            return;
        }

        Vector3 anchor = Vector3.Zero;
        PlacedPiece[] own = [.. placed.Where(p => p.Owner == actor)];
        foreach (PlacedPiece piece in own)
        {
            anchor += _board.CenterOf(piece.Coord);
        }

        _hud.ArmPowerBurst(change, anchor / own.Length, actor == _session.Me);
    }

    /// <summary>建时间线并打一行节拍数（3.1）。正常时长下先清掉上一回合残留的落子 / 被提高亮（改造落成一项原样保留）。</summary>
    private void BeginShow(ImmutableArray<SettlementBeat> beats, ShowDuration duration, string who)
    {
        _show = new ShowTimeline(beats, duration);
        _showClockMs = 0;
        GD.Print($"[show] 第 {_frame} 帧 {who}结算：节拍 {beats.Length}"
            + $"（落子 {beats.OfType<PlacementBeat>().Sum(b => b.Pieces.Length)} / 提子 {beats.OfType<CaptureBeat>().Sum(b => b.Pieces.Length)}"
            + $" / 信物 {beats.OfType<RelicRevealBeat>().Sum(b => b.Relics.Length)} / 势力 {beats.OfType<PowerBeat>().Sum(b => b.Changes.Length)} / 横幅 {beats.OfType<BannerBeat>().Sum(b => b.Banners.Length)}）"
            + (duration == ShowDuration.Zero ? "，零时长" : $"，{_show.TotalDurationMs} ms"));

        if (duration == ShowDuration.Normal)
        {
            _flash = _flash with { Placed = [], Captured = [] };
            _dirty = true;

            // 创建瞬间的提示（show-sound-cues D1）：首拍在进度 0 就已"当前"（势力 0 ms 即领地段、提子 / 信物 / 横幅 0 ms 即显示），没有 Advance 跨越它，
            // 以空遮罩为"前"导出一次。无人值守下 _sounds 为 null，且零时长遮罩恒空。
            EmitCues(SoundCues.Between(ShowMask.Empty, _show.Mask(), []), FastHeld());
            if (who != "预览")
            {
                ArmPowerBurst(beats);
            }
        }
    }

    /// <summary>提速是否按住（空格或鼠标左键，settlement-show D4）：时间线推进与音效降音量共用这一判定。</summary>
    private static bool FastHeld() => Input.IsActionPressed(InputBindings.CameraHomeAction) || Input.IsMouseButtonPressed(MouseButton.Left);

    /// <summary>
    /// 每帧推进时间线（D2）：帧间隔折成整数毫秒；按住空格或鼠标左键即提速 4 倍（D4，Open Questions 裁决）。跨过的节拍由遮罩自然呈现终态。
    /// 逐帧只重画棋子层与势力排名栏；播完挂上高亮并做一次完整刷新（遮罩已空，画面即结算后快照）。
    /// </summary>
    private void AdvanceShow(double delta)
    {
        bool shot = _shotShow is not null && _screenshotFrame >= 0;
        int ms = shot ? 16 : System.Math.Max(1, (int)System.Math.Round(delta * 1000d));
        bool fast = !shot && FastHeld();

        // 音效提示（show-sound-cues D1）：推进前后的遮罩与跨过的节拍交给纯函数导出，再按序号交给播放器池；有音效节点时才取前遮罩。
        ShowMask mask = StepShow(ms, fast);

        if (shot && ShotShowTarget(_show.Current) && ShotShowReady())
        {
            // 该节拍进行到取图点：冻结在此帧取图（BeginCapture 会带当前遮罩完整刷新一次）。
            _screenshotFrame = -1;
            BeginCapture();
            return;
        }

        if (_show.IsFinished)
        {
            FinishShow();
            return;
        }

        _board.RefreshShow(CurrentWorld, _layers.Treatment, mask);
        _hud.RefreshShow(CurrentWorld, mask);
    }

    /// <summary>
    /// <c>--shot-show</c> 的取图点：势力节拍要等到有玩家处在领地 / 军势段且段内过了三成（数字仍放大、段文案可见——只有一段时半拍处已经定格，看不到"领地 +a"）；
    /// 其余节拍取进行到一半。
    /// </summary>
    private bool ShotShowReady() => _shotShow switch
    {
        "power" => _show.Mask().Power.Values.Any(d => d.Stage is PowerStage.Territory or PowerStage.Group && d.StagePermille >= 300),
        // 地图势力飘字在结算演出之后还要播一阵：不在演出里取图，交给 _Process 的 PowerCardShotReady。
        "power-card" or "power-card-roll" => false,
        _ => _show.ProgressPermille >= 500,
    };

    /// <summary>演出播完：挂上本次落子格 / 被提格的高亮（保留现有固定时长再清除，D6），完整刷新一次。</summary>
    private void FinishShow()
    {
        _flash = _pendingFlash with { Edits = _flash.Edits };
        _pendingFlash = TurnFlash.None;
        _flashTimer = FlashSeconds;
        _dirty = true;
        _hud.ShowFinishedForPowerBurst();
        if (_verifyResultAfterShow)
        {
            _verifyResultAfterShow = false;
            _dirty = false;
            RefreshViews();
            GD.Print($"[show] 第 {_frame} 帧 横幅播完：遮罩 {(_show.Mask().IsEmpty ? "空" : "非空")}，中央面板 {(_hud.CenterPanelOpen ? "开" : "关")}（终局面板 {(_session.IsOver ? "应显示" : "无终局")}）");
            SetProcess(false);
            QuitChecked(_hud.CenterPanelOpen ? 0 : 1);
        }
    }

    /// <summary>演出中弃赛（design.md A5）：演出立即以终态结束（时间线换成已播完的实例、遮罩为空），再处理弃赛。不给时间线加"跳到结尾"的入口。</summary>
    private void CutShow()
    {
        if (!ShowPlaying)
        {
            return;
        }

        _show = ShowTimeline.Finished;
        _hud.CancelPowerBursts();
        FinishShow();
    }

    /// <summary><c>--shot-show</c> 是否要把这次结算按正常时长播（到达截图帧之后、且序列里含所选节拍）。</summary>
    private bool ShotShowWants(ImmutableArray<SettlementBeat> beats) =>
        _shotShow is not null && _screenshotFrame >= 0 && _frame >= _screenshotFrame && beats.Any(ShotShowTarget);

    private bool ShotShowTarget(SettlementBeat? beat) => _shotShow switch
    {
        "placement" => beat is PlacementBeat,
        "capture" => beat is CaptureBeat,
        "power" or "power-card" or "power-card-roll" => beat is PowerBeat,
        "banner" => beat is BannerBeat,
        "conflict" => beat is ConflictBeat,   // 新玩法（simul-a A3 S3）
        _ => false,
    };

    /// <summary>
    /// 无人值守演示的单帧步进：每帧只走一步，让 HUD 在每个阶段都真正渲染一次
    /// （征募面板 → 暂放与批次预演 → 逐个打开五个信息层 → 确认或 Pass），
    /// 这样 <c>--headless</c> 也能验证整条对局链路与全部面板不崩。
    /// </summary>
    private void AutoStep()
    {
        switch (_session.Match.Stage)
        {
            case TurnStage.Idle:
            case TurnStage.OrganizeHand:
                _session.AutoAdvanceToRecruit();
                _demoStep = 0;
                break;

            case TurnStage.Recruit:
                if (_demoStep++ == 0)
                {
                    // 征募面板原先只渲染不点：本人手里因此永远只有开局那几种棋子，匠人与改造在无人值守自检下一次都跑不到。
                    // 现在挑一个候选：有匠人就要匠人，否则要第一个可选的。
                    AutoPick();
                    break;
                }

                _session.EnterDeploy();
                _demoStep = 0;
                break;

            case TurnStage.Deploy:
                AutoDeployStep();
                break;

            default:
                break;
        }
    }

    /// <summary>无人值守演示：征募一枚——优先匠人（本轮要覆盖的正是它），否则第一个可选候选。选不动就算了，不拦流程。</summary>
    private void AutoPick()
    {
        if (_session.RecruitPanel is not { } panel)
        {
            return;
        }

        RecruitCandidateView? pick = panel.Candidates.FirstOrDefault(c => c.IsSelectable && c.Type == PieceType.Artisan)
            ?? panel.Candidates.FirstOrDefault(c => c.IsSelectable);
        if (pick is not null)
        {
            _session.Pick(pick.Index);
        }
    }

    /// <summary>当前那枚暂放匠人有烧林目标、但还没选中它。</summary>
    private bool WantsBurn() =>
        _session.World.Preview()?.ArtisanEdits.LastOrDefault() is { BurnCells.IsEmpty: false } a
        && a.Chosen?.Kind != TerrainEditKind.Burn;

    private void AutoDeployStep()
    {
        if (_demoStep == 0)
        {
            // 手里有匠人就优先摆匠人，摆下后按一次"轮换改造目标"：让无人值守自检也走一遍
            // 可改造目标枚举 → 选目标 → 带改造结算这条链路（原先这条链路在 --auto-demo 下完全没被跑到）。
            PieceType[] types = [.. _session.World.OwnHand.Types];
            bool artisan = types.Contains(PieceType.Artisan);
            _session.SelectedType = artisan ? PieceType.Artisan : _session.SelectedType ?? types.Cast<PieceType?>().FirstOrDefault();
            bool staged = artisan ? _session.StageArtisanPreferringBurn() : _session.StageFirstLegal();
            if (staged && artisan)
            {
                // 轮到第一个目标；若这个落点能烧林就一路轮到烧林——三种动作里烧林最难被跑到（全图 4 格林地 + 裁决 T-12 的候选拥挤）。
                _session.CycleEdit(null);
                for (int i = 0; i < 24 && WantsBurn(); i++)
                {
                    _session.CycleEdit(null);
                }

                if (_session.World.Preview() is { ArtisanEdits.IsEmpty: false } p)
                {
                    ArtisanEditView view = p.ArtisanEdits[^1];
                    GD.Print($"[auto-demo] 第 {_frame} 帧暂放匠人 {view.ArtisanCell.ToNotation()}："
                        + $"已选 {view.ChosenText}，可改造目标 {view.Targets.Length} 个"
                        + $"（桥 {view.BridgeCells.Length} / 栅 {view.FenceEdges.Length} / 林 {view.BurnCells.Length}）"
                        + $"；格目标 {(view.BridgeCells.IsEmpty && view.BurnCells.IsEmpty ? "无" : Labels.Coords(view.BridgeCells.Concat(view.BurnCells)))}");
                }
            }

            _demoStep++;
            return;
        }

        TacticalLayer[] all = System.Enum.GetValues<TacticalLayer>();
        if (_demoStep <= all.Length)
        {
            _layers.Press(all[_demoStep - 1]);
            _demoStep++;
            return;
        }

        if (_demoStep == all.Length + 1)
        {
            _layers.Back();
            _handPanel.ClickButton();
            _demoStep++;
            return;
        }

        _handPanel.Back();
        if (_session.World.Preview() is { CanConfirm: true, DeployUsed: > 0 })
        {
            _session.Confirm();
        }
        else
        {
            if (_session.World.Preview() is { Failure: { } why, DeployUsed: > 0 })
            {
                GD.Print($"[auto-demo] 第 {_frame} 帧本批被拒，改为 Pass：{why.Title}——{why.Detail}");
            }

            _session.Pass();
        }

        _demoStep = 0;
    }

    /// <summary>整棵子树里的音频播放节点数（<see cref="AudioStreamPlayer"/> / 2D / 3D）。</summary>
    private static int CountAudioNodes(Node node)
    {
        int count = node is AudioStreamPlayer or AudioStreamPlayer2D or AudioStreamPlayer3D ? 1 : 0;
        foreach (Node child in node.GetChildren())
        {
            count += CountAudioNodes(child);
        }

        return count;
    }

    private void FinishAutoDemo()
    {
        if (!_autoDemo)
        {
            return;
        }

        _autoDemo = false;
        MatchResult? result = _session.Match.Result;
        string standings = result is null
            ? "无名次"
            : string.Join("、", result.Standings.Select(s => $"第{s.Rank}名 {Labels.Player(s.Player)} 势力 {s.Input.Power}"));
        // --rounds 停止点（表现层的无人值守收尾，不是规则终局）：规则层没有结果，如实写"演示停止"而不是"终局"。
        GD.Print(result is null
            ? $"[auto-demo] 演示停止：跑满 {_rounds} 个大回合（--rounds 停止点，不是终局；对局停在第 {_session.Match.MajorRound} 大回合）；{standings}"
            : $"[auto-demo] 终局：第 {result.MajorRound} 大回合，{Names.End(result.Reason)}；{standings}");
        if (result is not null)
        {
            Flow(_audit.Ended(result));
        }

        if (_rounds == 0)
        {
            // 跑到终局的全流程（tasks 4.6 → open-map D7）：四步都必须见过；缺省 --rounds=4 只要求已见各步通过。
            Flow(_audit.Completeness());
        }

        GD.Print($"[flow] 自检 {_audit.Lines.Count} 条，失败 {_audit.Lines.Count(l => !l.Ok)} 条，已见步骤：{string.Join(" → ", _audit.Seen)}；{(_audit.AllOk ? "通过" : "失败")}");
        GD.Print($"[perf] 启动到首帧 {_firstFrameMsec} ms，启动到终局 {Time.GetTicksMsec()} ms，共 {_frame} 帧");
        // show-sound-cues 2.2 自证：无人值守下场景树里 MUST 没有任何音频播放节点（遍历整棵树数出来，不是看 _sounds 是否为 null）。
        GD.Print($"[sound] 音频节点 {CountAudioNodes(GetTree().Root)}（无人值守：不创建音效节点、不合成波形）");
        if (_shotForbidden && _screenshotFrame >= 0)
        {
            // 演示跑完也没等到"轮到本机玩家且盘上有单子禁手"的那一帧：响亮失败，不留在结算画面空等。
            GD.PrintErr("[siege] 错误：--shot-forbidden 直到演示结束都没有等到带单子禁手的本机玩家部署阶段。换一个 --seed= 或加大 --rounds=。");
            GetTree().Quit(1);
            return;
        }

        if (_shotShow is not null && _screenshotFrame >= 0)
        {
            GD.PrintErr($"[siege] 错误：--shot-show={_shotShow} 直到演示结束都没有等到含该节拍的结算。换一个 --seed= 或加大 --rounds=。");
            GetTree().Quit(1);
            return;
        }

        if (_screenshotFrame >= 0)
        {
            // 还等着截图：留在结算画面，由 --screenshot 的帧号或 --quit-after 决定何时退出，
            // 否则终局画面永远截不到（自检时最该看的就是它）。
            return;
        }

        bool framed = HomePlatformFramed();
        QuitChecked(framed && _audit.AllOk && !_flagCheckFailed ? 0 : 1);
    }

    /// <summary>打一行全流程自检结论（<c>[flow]</c>）；失败的条目另以错误打印，退出码由 <see cref="FinishAutoDemo"/> 汇总。</summary>
    private void Flow(AuditLine line)
    {
        GD.Print($"[flow] 第 {_frame} 帧、第 {_session.Match.MajorRound} 大回合 {line}");
        if (!line.Ok)
        {
            GD.PrintErr($"[flow] 自检失败：{line.Step}——{line.Detail}");
        }
    }

    /// <summary>
    /// 自上次刷新以来<b>新落成</b>的改造（visual-style-baseline「改造完成的那一刻 SHALL 有一次可察觉的反馈」）。
    /// 走默认棋盘视图的 <c>Edits</c>——AI 结算、本人确认、无人值守演示三条路径都经过它，不必各写一遍；
    /// 该清单无归属、不含改造者（R-3）。
    /// </summary>
    private ImmutableArray<TerrainEdit> NewEdits()
    {
        ImmutableArray<TerrainEdit> edits = CurrentWorld.Board().Edits;
        if (edits.Length <= _seenEdits)
        {
            _seenEdits = edits.Length;
            return [];
        }

        ImmutableArray<TerrainEdit> fresh = [.. edits.Skip(_seenEdits)];
        _seenEdits = edits.Length;
        return fresh;
    }

    private void UpdateHover()
    {
        // 无人值守（自动演示 / 定帧截图 / 拾取自检）同样不采悬停：指针恰好停在窗口内不该给定帧截图带上悬停读数与光标格。
        if (DisplayServer.GetName() == "headless" || Unattended)
        {
            return;
        }

        // 指针在界面面板上（被控件吃掉）或在窗口之外：不算悬停在格上，读数为空。
        Vector2 mouse = GetViewport().GetMousePosition();
        Coord? hover = _mouseInside && GetViewport().GuiGetHoveredControl() is null
            && _board.TryPickScreen(mouse, out Coord coord)
            ? coord
            : null;
        if (hover != _hover)
        {
            _hover = hover;
            _board.SetCursor(hover);
            _hud.SetHoverReadout(HoverReadout.Of(hover, CurrentWorld.Board()));
            // 大图插旗阶段（big-map D9）：光标处画 9×9 出生圈 / 13×13 构筑范围的预览，合规与否只问 Core 的唯一实现。
            _board.SetFlagPreview(_session.AwaitingZone && _session.IsLargeMap ? hover : null, hover is { } at && _session.IsLegalFlagCell(at));
            OnSimulHoverChanged(hover);
        }
    }
    /// <summary>
    /// 无人值守的大图插旗（big-map D9；段 B check 补的点击路径自检）：走与鼠标相同的 <see cref="OnBoardClicked"/>——先点一格不合规格（A1：旗心 13×13 出不了图，<c>FlagRules</c> 必拒）
    /// 验证"只提示、状态不变"，再直接经 <see cref="MatchSession.ChooseCell"/> 送同一格验证 Core 也拒绝，最后点合规旗格集合的正中一格验证"已插且锁定、旗在所点格"。任一不符打错误并计入退出码。
    /// </summary>
    private void DemoPlantFlag()
    {
        var illegal = new Coord(0, 0);
        OnBoardClicked(illegal);
        bool unchanged = _session.AwaitingZone && _session.Match.Flags.FlagCellOf(_session.Me) is null;
        bool noticed = _session.Notice.Contains("不是合规旗格", System.StringComparison.Ordinal);
        Check(unchanged && noticed, $"点不合规格 {illegal.ToNotation()}：状态{(unchanged ? "不变" : "变了")}、提示{(noticed ? "已给" : "缺失")}（{_session.Notice}）");

        _session.ChooseCell(illegal);
        Check(_session.AwaitingZone && _session.Match.Flags.FlagCellOf(_session.Me) is null, $"Core 拒绝不合规格 {illegal.ToNotation()}：{(_session.AwaitingZone ? "仍在插旗阶段" : "竟然锁定了")}（{_session.Notice}）");

        Coord flag = _session.DemoFlagCell();
        OnBoardClicked(flag);
        Coord? mine = _session.Match.Flags.FlagCellOf(_session.Me);
        Check(!_session.AwaitingZone && mine == flag, $"点合规格 {flag.ToNotation()}：{(_session.AwaitingZone ? "未锁定" : $"已锁定，本机旗 {mine?.ToNotation()}")}；{_session.Notice}");

        void Check(bool ok, string detail)
        {
            GD.Print($"[flag] {detail}；{(ok ? "通过" : "失败")}");
            if (!ok)
            {
                GD.PrintErr($"[flag] 自检失败：{detail}");
                _flagCheckFailed = true;
            }
        }
    }

    /// <summary>插旗锁定之后（两档、有人 / 无人值守共用）：按锁定后的归属重搭场景、开局对准自己的出生平台（大图：旗心 9×9 出生圈，近景）。</summary>
    private void AfterFlagsLocked()
    {
        _board.SetFlagPreview(null, false);
        _board.Build(_session.World.Board(), _session.ZoneOwners);
        FocusHome(opening: true);
        _dirty = true;
    }

    /// <summary>本局 AI 难度的一行说明（启动日志）：显示名、枚举名、实际生效的前瞻宽度与评价权重（地图专属覆盖或缺省表，v2-recalibration 2.4 人工核对用）。</summary>
    private string DifficultyText() =>
        $"AI 难度 {Labels.Difficulty(_session.Difficulty)}（{_session.Difficulty}，前瞻宽度 {_session.Search.LookaheadWidth}），AI 评价权重 {_session.Weights}";

    /// <summary>无人值守（自动演示 / 定帧截图 / 拾取自检）：不采贴边推屏，画面才可复现——指针恰好停在窗口边上不该改变截图。</summary>
    private bool Unattended => _autoDemo || _pickCheck || _screenshotFrame >= 0 || _shotPending;

    /// <summary>
    /// 相机输入（viewport-camera）：贴边感应带 + 方向键 / WASD 合成一个平移意图交给视图模型，夹取与速度都在那边算。
    /// 贴边推屏在三种情况下不触发：窗口失焦、指针在窗口之外、指针停在界面面板上（用控件现成的悬停信息，不另画感应区表）。
    /// </summary>
    private void UpdateCamera(double delta)
    {
        if (SimulShowPlaying)
        {
            return;
        }

        Vector2 size = SyncAspect();
        float right = Input.GetActionStrength(InputBindings.CameraRightAction) - Input.GetActionStrength(InputBindings.CameraLeftAction);
        float up = Input.GetActionStrength(InputBindings.CameraUpAction) - Input.GetActionStrength(InputBindings.CameraDownAction);
        // 拖动中指针常常拖到窗口边上，此时贴边推屏不能再叠加——否则抓住的地面会从指针底下滑走。
        if (!Unattended && _settings.EdgePan && !_dragging && _mouseInside && GetWindow().HasFocus() && GetViewport().GuiGetHoveredControl() is null)
        {
            Vector2 mouse = GetViewport().GetMousePosition();
            (float edgeRight, float edgeUp) = EdgePan.Intent(mouse.X, mouse.Y, size.X, size.Y);
            right += edgeRight;
            up += edgeUp;
        }

        if (right != 0f || up != 0f)
        {
            _follow.ManualInput(opponentActing: !MyTurnNow);
            _board.Rig.Pan(right, up, (float)delta * (_settings.CameraSpeedPercent / 100f));
        }
        else if (_follow.IsTravelling)
        {
            int ms = _shotShow is not null ? 16 : System.Math.Max(1, (int)System.Math.Round(delta * 1000d));
            _board.Rig.Set(_follow.Advance(ms));
            ApplyCamera("跟随对手");
            return;
        }

        ApplyCamera("输入");
    }

    /// <summary>把视口当前的宽高比同步给视图模型（所见范围、夹取、开局距离都依赖它）；返回视口尺寸。</summary>
    private Vector2 SyncAspect()
    {
        Vector2 size = GetViewport().GetVisibleRect().Size;
        if (size.X > 0f && size.Y > 0f)
        {
            _board.Rig.SetAspect(size.X / size.Y);
        }

        return size;
    }

    /// <summary>把视图模型位姿写到相机节点；无人值守模式下位姿一变就打一行，供核对"对手行动时相机不动"。</summary>
    private void ApplyCamera(string why)
    {
        if (_board.ApplyCameraPose() && Unattended)
        {
            // 开局对准之后，无人值守模式下没有任何输入：位姿再变就是相机在"自己动"（规格：MUST NOT 因其他玩家行动而自动移动）。
            // --overview 为截全图主动切的全局预览不算在内。
            _poseChangesAfterOpening += _opened && why != "全局预览" ? 1 : 0;
            CameraPose pose = _board.Rig.Pose;
            GD.Print($"[camera] 第 {_frame} 帧（{why}）注视点 ({pose.FocusX:0.###}, {pose.FocusZ:0.###})，距离 {pose.Distance:0.###}");
        }
    }

    /// <summary>
    /// 回家：注视点移到本机玩家出生平台（出生区格子的外接矩形）中心；尚未选区时为地图中心。出生区格子读默认棋盘视图模型，不读地图。
    /// <paramref name="opening"/> 为真即插旗锁定后的开局对准（距离取"平台整个可见并留余量"，平台整个可见优先于居中），否则是空格回家（缩放不变）。
    /// </summary>
    private void FocusHome(bool opening)
    {
        Coord[] cells = HomeCells();
        if (opening)
        {
            // 自动演示在第 0 帧的 Drive 里就锁定，早于本帧的 UpdateCamera：视图模型此时还是缺省宽高比，先同步再算开局距离。
            SyncAspect();
            _board.Rig.Open(CameraHome.Platform(cells, _board.PlaneCenterOf));
        }
        else
        {
            (float x, float z) = CameraHome.Target(cells, _board.PlaneCenterOf, _board.Rig.Bounds);
            _board.Rig.Home(x, z);
        }

        ApplyCamera(opening ? "开局对准出生平台" : "回家");
        _opened |= opening;
    }

    /// <summary>
    /// 回家 / 开局对准的目标格：本机玩家锁定的出生棋盘的全部格（读本机自己的锁定结果，不经 zone → 玩家表——链接模式下同一块棋盘可有多人，board-link-mode D-b）；
    /// 尚未锁定时为全部占位的外接矩形格（viewport-camera「回到出生平台」：未选区时空格键移到全部占位的外接矩形中心），旧地图未选区时为空（地图中心）。
    /// </summary>
    private Coord[] HomeCells()
    {
        DefaultBoardView board = CurrentWorld.Board();
        if (CurrentWorld.OwnZone is { } zone)
        {
            return [.. board.Cells.Where(c => c.BirthZone == zone).Select(c => c.Coord)];
        }

        return [.. board.Placeholders.SelectMany(p => p.Cells())];
    }

    /// <summary>
    /// 无人值守自检（viewport-camera「回到出生平台」：平台整个可见是 MUST）：用引擎的<b>真实透视投影</b>核对本机出生平台每格的四个格角都在视口内——
    /// 视图模型里的所见范围只是线性近似，不能自己给自己作证。自动演示全程不碰相机，终局时的位姿就是开局对准的位姿——
    /// 这一点本身也一并核对（「不跟随对手」）：开局对准之后位姿变过即失败。
    /// </summary>
    private bool HomePlatformFramed()
    {
        Coord[] cells = HomeCells();
        Rect2 view = GetViewport().GetVisibleRect();
        float half = 0.5f * BoardGeometry.CellSize;
        (float, float)[] corners = [(-half, -half), (half, -half), (-half, half), (half, half)];
        int inside = cells.Count(c => corners.All(d =>
        {
            Vector3 corner = _board.CenterOf(c) + new Vector3(d.Item1, 0f, d.Item2);
            return !_board.Camera.IsPositionBehind(corner) && view.HasPoint(_board.Camera.UnprojectPosition(corner));
        }));
        bool ok = inside == cells.Length && cells.Length > 0 && _poseChangesAfterOpening == 0;
        GD.Print($"[camera] 开局对准自检：出生平台 {cells.Length} 格，整格在画面内 {inside}；开局对准之后位姿变化 {_poseChangesAfterOpening} 次（对手行动时相机不得移动）；{(ok ? "通过" : "失败")}");
        return ok;
    }

    /// <inheritdoc/>
    public override void _Notification(int what)
    {
        // 指针进出窗口：出窗后 GetMousePosition 仍停在最后的窗内位置（往往正好在边上），不记这一笔就会一直推屏。
        if (what == NotificationWMMouseEnter)
        {
            _mouseInside = true;
        }
        else if (what == NotificationWMMouseExit)
        {
            _mouseInside = false;
        }

        OnCarryNotification(what);
    }

    /// <summary>主标题、玩法图鉴、对局内菜单或设置页此刻盖在画面上：对局键与滚轮不穿透（覆盖面板自身的按钮照常可点）。</summary>
    private bool OverlayOpen => _hud is not null && (_hud.MenuOpen || _hud.SettingsOpen || _hud.CodexOpen || _hud.TitleOpen);

    /// <inheritdoc/>
    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventMouseMotion motion)
        {
            // 启动时指针若本来就在窗内，不会有"进入窗口"的通知；第一次鼠标移动同样说明它在窗内。
            // 反过来初值不能取 true：启动时指针在窗外也不会有"离开"通知，GetMousePosition 常报 (0, 0)——正好在左上角感应带里。
            _mouseInside = true;
            OnPointerMoved(motion);
            return;
        }

        // 左键松开：按下落在棋盘上时才有 _pressAt。先于下面的演出提速与界面控件处理——没拖过才是点击，拖过就只是结束拖动。
        if (_pressAt is not null && @event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false })
        {
            OnLeftReleased();
            return;
        }

        // 演出期间按住鼠标左键提速（settlement-show「提速」，Open Questions 裁决）：指针不在界面控件上时先于棋盘点选认领，按住状态由 AdvanceShow 逐帧轮询。
        // 指针在控件上时不认领——信息层按钮、弃赛按钮在演出期间仍可点（3.7 / A5）；确认 / Pass 此刻本就不是本机小回合，会话层不接受。
        if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left } && _session is not null && !Selecting && !Supplying && ShowPlaying
            && GetViewport().GuiGetHoveredControl() is null)
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        // 选图阶段不认领相机键（map-generator D8）：相机本来就锁在预览位姿，而 W A S D / 空格 / 方向键 / 退格要能落到种子输入框。
        if (@event is not InputEventKey || _session is null || Selecting || Supplying)
        {
            return;
        }

        // 菜单或设置页开着（home-settings 实机点验 5）：对局键一律不穿透到下面的对局，事件只留给覆盖面板自己的控件。
        if (OverlayOpen)
        {
            return;
        }

        // 相机键先于界面控件认领：否则空格会按下当前获得焦点的按钮（误确认 / 误 Pass），方向键会在按钮间挪焦点。
        // 平移键的按住状态由 UpdateCamera 逐帧轮询，这里只负责"吃掉"事件与处理一次性的回家。
        foreach (string action in InputBindings.CameraKeyActions)
        {
            if (!@event.IsAction(action))
            {
                continue;
            }

            if (action == InputBindings.CameraHomeAction && @event.IsActionPressed(action))
            {
                // 演出期间空格是提速或提前跳过总结停留，不回家；非演出期间仍是镜头回家。
                if (!ShowPlaying)
                {
                    _follow.ManualInput(opponentActing: !MyTurnNow);
                    FocusHome(opening: false);
                    _dirty = true;
                }
                else if (SimulShowPlaying)
                {
                    OnSimulShowSpacePressed();
                }
            }
            else if (action == InputBindings.CameraOverviewAction && @event.IsActionPressed(action))
            {
                ToggleOverview();
            }
            else if (action == InputBindings.CameraFollowAction && @event.IsActionPressed(action))
            {
                ToggleFollow();
            }

            GetViewport().SetInputAsHandled();
            return;
        }
    }

    /// <inheritdoc/>
    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is null)
        {
            return;
        }

        if (@event is InputEventKey { Keycode: Key.F12, Pressed: true })
        {
            Capture($"user://siege-{System.DateTime.Now:yyyyMMdd-HHmmss}.png");
            return;
        }

        // 选图阶段不接受落子、插旗、缩放与信息层按键：点棋盘无效果（map-selection「预览阶段 MUST NOT 接受落子与插旗」）。补给阶段同样（对局尚未建立）。
        if (Selecting || Supplying || OverlayOpen)
        {
            return;
        }

        // 滚轮缩放：只改距离（俯角恒定），夹取在视图模型里。指针在面板上时事件到不了这里，滚轮不会穿透面板。
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel)
        {
            bool wasOverview = _board.Rig.IsOverview;
            _follow.ManualInput(opponentActing: !MyTurnNow);
            _board.Rig.Zoom(wheel.ButtonIndex == MouseButton.WheelUp ? 1 : -1);
            ApplyCamera("缩放");
            _dirty |= wasOverview != _board.Rig.IsOverview;
            return;
        }

        // 信息层：键鼠与手柄两套独立动作，解析全部交给 Presentation 的键位表。
        foreach ((string action, InputDevice device, string binding) in _bindings.LayerActions)
        {
            if (@event.IsActionPressed(action))
            {
                if (_bindings.Layers.Resolve(device, binding) is { } layer)
                {
                    _layers.Press(layer);
                    _dirty = true;
                }
            }
            else if (@event.IsActionReleased(action))
            {
                if (_bindings.Layers.Resolve(device, binding) is { } layer)
                {
                    _layers.Release(layer);
                    _dirty = true;
                }
            }
        }

        if (_simulMode && HandleSimulInput(@event))
        {
            return;   // 新玩法的按键（simul-a A3，D13）
        }

        if (@event.IsActionPressed(InputBindings.CycleReadingAction))
        {
            CycleReading();
        }
        else if (@event.IsActionPressed(InputBindings.HandPanelAction))
        {
            _handPanel.ClickButton();
            _dirty = true;
        }
        else if (@event.IsActionPressed(InputBindings.RecruitCollapseAction))
        {
            ToggleRecruitCollapse();
        }
        else if (@event.IsActionPressed(InputBindings.BackAction))
        {
            _layers.Back();
            _handPanel.Back();
            _dirty = true;
        }
        else if (@event.IsActionPressed(InputBindings.ToggleModeAction))
        {
            _layers.SetMode(_layers.Mode == LayerInputMode.HoldToShow ? LayerInputMode.ClickToToggle : LayerInputMode.HoldToShow);
            _dirty = true;
        }
        else if (@event.IsActionPressed(InputBindings.CycleEditAction))
        {
            // 光标停在某枚已暂放的匠人上就换那一枚的目标，否则换最后暂放的那一枚。
            _session.CycleEdit(_hover);
            _dirty = true;
        }
        else if (@event.IsActionPressed(InputBindings.ConfirmAction))
        {
            _session.Confirm();
            _dirty = true;
        }
        else if (@event.IsActionPressed(InputBindings.PassAction))
        {
            _session.Pass();
            _dirty = true;
        }
        else if (@event.IsActionPressed(InputBindings.UnstageAction) && PickCell() is { } unstage)
        {
            _session.Unstage(unstage);
            _dirty = true;
        }
        else if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
        {
            // 按下只记录，落子推迟到松开：按住拖过阈值是拖动镜头，没拖过才是点击——否则想拖的那一下会先把子暂放上去。
            Vector2 at = GetViewport().GetMousePosition();
            _pressAt = at;
            _dragging = false;
            _dragGround = BoardGeometry.TryGround(_board.Camera, at, out Vector3 ground) ? ground : null;
        }
    }

    /// <summary>
    /// 按住左键移动：越过阈值进入拖动，之后每次移动都把"抓点 − 指针此刻所指的地面点"交给视图模型，抓住的地面始终留在指针底下。
    /// 松开发生在窗外 / 切走窗口时收不到松开事件，按钮掩码里没有左键就静默作废——不落子也不拖。
    /// </summary>
    private void OnPointerMoved(InputEventMouseMotion motion)
    {
        if (_pressAt is not { } pressAt)
        {
            return;
        }

        if ((motion.ButtonMask & MouseButtonMask.Left) == 0)
        {
            ClearPress();
            return;
        }

        Vector2 mouse = GetViewport().GetMousePosition();
        if (!_dragging && mouse.DistanceTo(pressAt) < DragThresholdPx)
        {
            return;
        }

        if (_dragGround is not { } grab || !BoardGeometry.TryGround(_board.Camera, mouse, out Vector3 now))
        {
            return;
        }

        CameraPose before = _board.Rig.Pose;
        _board.Rig.Drag(grab.X - now.X, grab.Z - now.Z);
        if (!_dragging && _board.Rig.Pose == before)
        {
            // 相机动不了（全局预览、一屏看全的图、已贴着图边再往外拖）就不算拖动：松开仍是点击，不能把落子吃掉。
            return;
        }

        _dragging = true;
        _follow.ManualInput(opponentActing: !MyTurnNow);
        ApplyCamera("拖动");
        // 相机只平移，移完后指针底下正是抓点；夹到地图边时则不是——重新锚定，下一步从此刻的地面点量起，回拖时不会跳。
        _dragGround = BoardGeometry.TryGround(_board.Camera, mouse, out Vector3 anchored) ? anchored : null;
    }

    /// <summary>
    /// 左键松开：拖过就只是结束拖动；没拖过才是点击，按<b>按下位置</b>拾取（阈值内的抖动跨了格线时，以玩家瞄准的那格为准）。
    /// "点击能否到达棋盘"的门槛已在按下时由界面控件的消费决定（与改前同一道门），这里不再另设。
    /// </summary>
    private void OnLeftReleased()
    {
        if (_pressAt is not { } pressAt)
        {
            return;
        }

        bool dragged = _dragging;
        ClearPress();
        GetViewport().SetInputAsHandled();
        if (dragged || ShowPlaying || Selecting || Supplying)
        {
            return;
        }

        if (_board.TryPickScreen(pressAt, out Coord coord))
        {
            OnBoardClicked(coord);
        }
    }

    private void ClearPress()
    {
        _pressAt = null;
        _dragGround = null;
        _dragging = false;
    }

    private Coord? PickCell() =>
        _board.TryPickScreen(GetViewport().GetMousePosition(), out Coord coord)
            ? coord
            : null;

    private void OnBoardClicked(Coord coord)
    {
        if (_simulMode)
        {
            OnBoardClickedSimul(coord);   // 新玩法（simul-a A3）：选座即开局，开局后切换本机暂放
            return;
        }

        if (_session.AwaitingZone)
        {
            if (_session.IsLargeMap)
            {
                // big-map 裁决 4：点任一合规格即旗（合规判定 Core 唯一实现）；不合规只提示、不插。
                if (!_session.IsLegalFlagCell(coord))
                {
                    _session.Notice = $"{coord.ToNotation()} 不是合规旗格：旗须插在高度 0、非桥、不在平台内的可落子格上，旗心 {FlagRules.BirthPlateSide}×{FlagRules.BirthPlateSide} 在图内且不压中立平台，{FlagRules.BirthRingSide}×{FlagRules.BirthRingSide} 出生圈内可落子格 ≥ {FlagRules.MinRingPlayable}。";
                    _dirty = true;
                    return;
                }

                _session.ChooseCell(coord);
                if (_session.AwaitingZone)
                {
                    _dirty = true;   // Core 拒绝了（提示已在 Notice）
                    return;
                }

                AfterFlagsLocked();
                return;
            }

            if (_session.BirthZoneAt(coord) is not int zone)
            {
                return;
            }

            _session.ChooseZone(zone);
            AfterFlagsLocked();
            return;
        }

        _session.ToggleStage(coord);
        _dirty = true;
    }
}
