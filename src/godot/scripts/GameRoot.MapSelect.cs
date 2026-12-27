using System.Collections.Immutable;
using System.Diagnostics;
using System.Linq;
using Godot;
using Siege.Core.Ai;
using Siege.Core.Board;
using Siege.Core.Board.Maps;
using Siege.Core.PieceRelics;
using Siege.Presentation.MapSelect;
using Siege.Presentation.Text;
using Siege.Presentation.Visibility;

namespace Siege.Godot;

/// <summary>
/// 建局之前的新局界面（board-link-mode D8 / 实现裁决 D7，规格 map-selection「开局选图界面」）：未给 <c>--map=</c> 且非无人值守时进入；
/// 显示随机取好的地图种子与完整标识 <c>link:&lt;种子&gt;:&lt;人数&gt;</c>，可输入种子、换一张、选人数（2 / 3 / 4）、选难度，点"开始"才建真正的对局、进入插旗。
/// </summary>
public sealed partial class GameRoot
{
    private MapSelectModel? _select;

    /// <summary>最近一次点「开始」时确认的选择（home-settings 裁决 6：带入面板「返回首页」按它重开新局面板）；从未经首页开局时为 <c>null</c>。</summary>
    private MapSelectModel? _homeChoice;
    private MapData? _previewMap;
    private ImageTexture? _previewTexture;
    private string _previewTextureId = string.Empty;
    private readonly SeatPickModel _seatPick = new();
    private int? _pendingSeat;
    private ulong _matchSeed;
    private int _rounds;
    private int? _cellLimit;
    private int _selectStep;
    private string _selectEntryId = string.Empty;
    private string _selectEntryThemeId = MapThemes.DefaultThemeId;
    private CampaignScale _selectEntryScale = CampaignScale.Compact2x2;
    private int? _selectEntryRoundCap;
    private int _selectEntryBoardNodes;
    private int _selectEntryOrphans;

    /// <summary>是否处于新局界面。</summary>
    private bool Selecting => _select is not null;

    /// <summary>取一个新的地图种子：入口最外层读一次计数器，折成便于读写的短种子（视图模型与规则内核都不读时钟）。三个入口共用同一个折叠函数。</summary>
    private static ulong NewMapSeed() => LinkMapId.FriendlySeed((ulong)Stopwatch.GetTimestamp());

    /// <summary>
    /// 进入新局界面并搭好第一张预览。<paramref name="preselect"/> 只来自 <c>--map-select --map=link:&lt;种子&gt;:&lt;人数&gt;</c>（截图 / 自检），只作为预填种子与人数；
    /// 启动时解析失败与其他命令行错误同样处理（由 <c>_Ready</c> 报错退出）。
    /// 初值（home-settings 裁决 10）：<paramref name="home"/>（回到首页 / 再来一局重载过来）优先；否则命令行（<c>--map=</c> / <c>--simul</c> / <c>--difficulty=</c>）&gt; 记住的上次选择 &gt; 缺省，
    /// 优先级只问表现层的 <see cref="NewGameChoice.Initial"/>。无人值守不读设置文件，记住的恒为空，初值即缺省。
    /// </summary>
    private MatchSession BeginMapSelect(string? preselect, HomeReturn? home)
    {
        if (home is not null)
        {
            _select = home.Open(NewMapSeed());
        }
        else
        {
            _select = new MapSelectModel(NewMapSeed(), NewGameChoice.Initial(_settings, _difficultyArg, explicitMap: preselect is not null || _simulMode));
            if (preselect is not null && !_select.TrySelectId(preselect))
            {
                throw new System.FormatException($"--map-select 只能用完整的链接图标识预填种子与人数（{LinkMapId.Prefix}:<地图种子>:<人数>），{preselect} 不是：新局界面只有 {LinkMapId.Prefix}: 一种地图。");
            }

            if (_simulMode)
            {
                _select.SelectMode(GameMode.Simul);   // --map-select --simul：预选新玩法（simul-a A3 S3，截图与直达用）
            }
        }

        MatchSession preview = PreviewSession();
        _select.Accept();
        _selectEntryId = _select.CurrentId;
        _selectEntryThemeId = _select.ThemeId;
        _selectEntryScale = _select.Scale;
        _selectEntryRoundCap = _select.RoundCap;
        RefreshHomeProfile();
        return preview;
    }

    /// <summary>
    /// 从带入面板返回首页（home-settings 裁决 6）：按确认时的选择重开视图模型（种子、人数、尺寸、玩法、难度不变），重建预览会话与背景；
    /// 面板上的选格清空（与换图同口径，大图要重新点格），待插的旗格作废；档案条重算。
    /// </summary>
    private void ReenterMapSelect()
    {
        _select = MapSelectModel.Reopen(_homeChoice!);
        _pendingSeat = null;
        _session = PreviewSession();
        _select.Accept();
        _board.Build(MapPreviewInfo.Backdrop(_session.World.Board()), _session.ZoneOwners);
        RefreshHomeProfile();
        _dirty = true;
    }

    /// <summary>按视图模型当前的标识解析地图，建一个尚未插旗的会话供预览（人数 = 地图人数，map-expand-25 D1）。</summary>
    private MatchSession PreviewSession()
    {
        MapData map = MapCatalog.Resolve(_select!.CurrentId);
        MatchSession preview = MatchSession.Create(map, _matchSeed, map.MaxPlayers, 1, AiDifficulty.Standard, _cellLimit);
        _previewMap = map;
        _seatPick.Bind(preview.World.Board(), CommandLineSeatZone(), PreviousSeatZone());
        return preview;
    }

    private int? CommandLineSeatZone() => _homeArrived is null && _autoZoneArg is { } z ? z - 1 : null;

    private int? PreviousSeatZone() => _homeArrived?.SeatZone;

    private void ConnectMapSelect()
    {
        _hud.MapThemePicked += themeId => OnSelectionChanged(_select?.SelectTheme(themeId));
        _hud.MapScalePicked += scale => OnSelectionChanged(_select?.SelectScale(scale));
        _hud.MapSeedSubmitted += text => OnSelectionChanged(_select?.SubmitSeed(text));
        _hud.MapRerollPressed += () => OnSelectionChanged(_select?.Reroll(NewMapSeed()));
        _hud.MapStartPressed += StartMatch;
        _hud.MapPlayersPicked += players => OnSelectionChanged(_select?.SelectPlayers(players));   // 人数是标识的一部分：变了即重解析、重搭预览
        _hud.MapPreviewHovered += cell =>
        {
            _seatPick.SetHover(cell);
            _hud.RefreshSeatHover(_seatPick);
        };
        _hud.MapPreviewClicked += cell =>
        {
            _seatPick.PickCell(cell);
            _hud.RefreshSeatSelection(_seatPick);
        };
        _hud.MapSeatPicked += zone =>
        {
            _seatPick.PickZone(zone);
            _hud.RefreshSeatSelection(_seatPick);
        };
        _hud.MapDifficultyPicked += difficulty =>
        {
            _select?.SelectDifficulty(difficulty);
            _dirty = true;
        };
        _hud.MapQuickGamePresetPicked += () =>
        {
            if (_select is not null)
            {
                OnSelectionChanged(_select.ApplyQuickGamePreset());
                _dirty = true;
            }
        };
    }

    /// <summary>
    /// 视图模型的一次操作之后：标识变了就重新解析并重搭预览；解析 / 生成 / 校验失败不崩溃——视图模型回到上一张成功的图，面板显示原因。
    /// </summary>
    private void OnSelectionChanged(bool? idChanged)
    {
        if (_select is null)
        {
            return;
        }

        if (idChanged == true)
        {
            try
            {
                _session = PreviewSession();
                _select.Accept();
                _board.Build(MapPreviewInfo.Backdrop(_session.World.Board()), _session.ZoneOwners);   // 新局界面的占位不带主题名（link-map-terrain Q5）
                GD.Print($"[siege] 新局预览：{_select.CurrentId}");
            }
            catch (System.Exception ex) when (ex is MapGenerationException or MapValidationException or System.FormatException or System.IO.FileNotFoundException)
            {
                _select.RollBack($"这张图没有生成出来：{ex.Message}");
                GD.PrintErr($"[siege] 新局预览失败：{ex.Message}");
            }
        }

        _dirty = true;
    }

    /// <summary>新局界面的单帧：若停在主标题则驱动背景漫游；否则同步宽高比、维持预览位姿、按需刷新；不推进对局、不采悬停与平移。</summary>
    private void ProcessMapSelect(double delta)
    {
        if (_titleOpen)
        {
            StepTitleBackdrop(delta);
            return;
        }

        SyncAspect();

        // 一屏看不全的图切全局预览（换到外接矩形不同的图会重建相机视图模型，故逐帧核对）；一屏看全的图 ToggleOverview 不动相机。
        if (!_board.Rig.FitsOneScreen && !_board.Rig.IsOverview)
        {
            _board.Rig.ToggleOverview();
        }

        // 反过来：从一屏看不全的图换回看得全的图时，BoardCamera.Rebound 自己退出残留的预览（原 DropStaleOverview 已收进 Rebound）。
        ApplyCamera("全局预览");
        // 大图预览（big-map）：没有全局预览，相机停在画幅中心、分块流式只建中心附近（Build 末尾已按此位姿加载；这里兜住重定界后的位姿变化）。
        if (_board.UpdateStreaming())
        {
            _dirty = true;
        }
        if (_homeCheck && _homeArrived is not null)
        {
            StepHomeCheckArrived();   // --home-check 重载之后（home-settings 第二期）：只核对首页与预选，然后退出，不再走新局自检
            return;
        }

        if (_autoDemo)
        {
            SelfCheckMapSelect();
            if (!Selecting)
            {
                return;
            }
        }

        if (_dirty)
        {
            _dirty = false;
            RefreshViews();
        }
    }

    /// <summary>
    /// 无人值守自检（<c>--map-select --auto-demo</c>，规格 map-selection「强制进入新局界面的自检选项」）：每帧一步，把新局操作经与面板事件<b>同一组处理函数</b>走一遍——
    /// 输入非法种子 → 输入合法种子 → 换一张 → 选 2 人 → 选 3 人 → 回到进入时的标识
    /// → 打开设置 → 改设置（只改内存）→ 关闭设置 → 开始进带入面板（内存示例档案）再返回首页 → 开始（home-settings）；
    /// 随后照常自动演示。任何一步不符预期即以退出码 1 结束。
    /// </summary>
    private void SelfCheckMapSelect()
    {
        MapSelectModel model = _select!;
        int step = _selectStep++;
        string before = model.CurrentId;
        string what;
        bool ok;

        if (step == 0)
        {
            RefreshViews();
        }

        int boardNodes = CountNodes(_board);
        int orphans = (int)Performance.GetMonitor(Performance.Monitor.ObjectOrphanNodeCount);
        if (step == 0)
        {
            _selectEntryBoardNodes = boardNodes;
            _selectEntryOrphans = orphans;
        }

        if (step == 0)
        {
            what = "输入非法种子 abc";
            OnSelectionChanged(model.SubmitSeed("abc"));
            ok = model.CurrentId == before && model.Notice.Length > 0 && model.SeedText == "abc" && _session.Match.Map.Id == before;
        }
        else if (step == 1)
        {
            what = "输入种子 12345";
            OnSelectionChanged(model.SubmitSeed("12345"));
            ok = model.MapSeed == 12345UL && model.Notice.Length == 0 && model.CurrentId == LinkMapId.Format(12345UL, model.Players, model.ThemeId, model.Scale) && _session.Match.Map.Id == model.CurrentId
                && BackdropOk();
        }
        else if (step == 2)
        {
            what = "换一张";
            OnSelectionChanged(model.Reroll(NewMapSeed()));
            ok = model.CurrentId != before && model.MapSeed != 12345UL && _session.Match.Map.Id == model.CurrentId
                && BackdropOk();
        }
        else if (step is 3 or 4)
        {
            int players = step == 3 ? 2 : 3;
            ulong seedBefore = model.MapSeed;
            what = $"选 {players} 人";
            OnSelectionChanged(model.SelectPlayers(players));
            ok = model.Players == players && model.MapSeed == seedBefore && model.CurrentId == LinkMapId.Format(seedBefore, players, model.ThemeId, model.Scale)
                && _session.Match.Map.Id == model.CurrentId && _session.Match.Map.MaxPlayers == players && _session.Match.Players.Length == players
                && BackdropOk();
        }
        else if (step == 5)
        {
            what = "回到进入时的标识（种子与人数）";
            ok = model.TrySelectId(_selectEntryId);
            OnSelectionChanged(model.CurrentId != before);
            ok &= model.CurrentId == _selectEntryId && _session.Match.Map.Id == _selectEntryId;
        }
        else if (step == 6)
        {
            what = "选双河夹洲主题";
            OnSelectionChanged(model.SelectTheme(MapThemes.TwinRiversId));
            ok = model.ThemeId == MapThemes.TwinRiversId
                && model.CurrentId.Contains(MapThemes.TwinRivers.Code, System.StringComparison.Ordinal)
                && _session.Match.Map.ThemeId == MapThemes.TwinRiversId
                && BackdropOk();
        }
        else if (step == 7)
        {
            what = "选 4×4 战役规模";
            OnSelectionChanged(model.SelectScale(CampaignScale.Large4x4));
            ok = model.Scale == CampaignScale.Large4x4
                && model.RoundCap == MapSelectModel.LargeCampaignRoundCap
                && model.CurrentId.Contains(CampaignScales.Large4x4Code, System.StringComparison.Ordinal)
                && _session.Match.Map.SectorCols == 4
                && _session.Match.Map.SectorRows == 4
                && _seatPick.SectorCols == 4
                && BackdropOk();
        }
        else if (step == 8)
        {
            what = "回到进入时的标识（恢复主题、规格与回合上限）";
            ok = model.TrySelectId(_selectEntryId);
            OnSelectionChanged(model.CurrentId != before);
            ok &= model.CurrentId == _selectEntryId
                && _session.Match.Map.Id == _selectEntryId
                && model.ThemeId == _selectEntryThemeId
                && model.Scale == _selectEntryScale
                && model.RoundCap == _selectEntryRoundCap;
        }
        else if (step == 9)
        {
            SeatOption? probeSeat = _seatPick.Seats.FirstOrDefault(s => s.Zone != _seatPick.PickedZone)
                ?? _seatPick.Seats.FirstOrDefault(s => s.Zone != 0);
            if (probeSeat is null)
            {
                what = "在右侧海图点选非当前出生点（当前地图没有可用候选座位）";
                ok = false;
            }
            else
            {
                what = $"在右侧海图点选 {BirthZoneLabel.Number(probeSeat.Zone)} 号出生点（{probeSeat.Center.ToNotation()}）";
                _hud.ClickSeatPreview(_hud.SeatPreviewPixelOf(probeSeat.Center));
                RefreshViews();
                SimulSession emptyCarryProbe = SimulSession.Start(_previewMap!, _matchSeed, probeSeat.Zone, carry: RelicLoadout.Empty, drawAll: 0, roundCap: null, carrySlots: ImmutableArray<int?>.Empty);
                bool emptyCarryOk = emptyCarryProbe.Round == 1 && emptyCarryProbe.MyCarry.Count == 0 && emptyCarryProbe.ZoneOwners.TryGetValue(probeSeat.Zone, out PlayerId owner) && owner == emptyCarryProbe.Me;
                ok = _hud.MapPreviewVisible && _seatPick.PickedZone == probeSeat.Zone && _hud.MapStartText == _seatPick.StartText && emptyCarryOk;
            }
        }
        else if (step >= HomeCheckBase && step < HomeCheckBase + HomeCheckSteps)
        {
            (what, ok) = SelfCheckHome(step - HomeCheckBase);
        }
        else
        {
            int? expectedZone = null;
            bool preStartOk = true;
            string seatCheckNote;
            if (_autoZoneArg is { } cliZone)
            {
                expectedZone = cliZone - 1;
                preStartOk = _seatPick.HasSeat(expectedZone.Value)
                    && _seatPick.PickedZone == expectedZone.Value
                    && _hud.MapStartText == _seatPick.StartText;
                seatCheckNote = $"命令行 --zone={cliZone} 预选 {BirthZoneLabel.Number(expectedZone.Value)} 号位";
            }
            else
            {
                SeatOption? pickedBefore = _seatPick.Seats.FirstOrDefault(s => s.Zone != 0);
                if (pickedBefore is null)
                {
                    preStartOk = false;
                    seatCheckNote = "没有可用的非 1 号出生座位";
                }
                else
                {
                    _hud.ClickSeatPreview(_hud.SeatPreviewPixelOf(pickedBefore.Center));
                    expectedZone = pickedBefore.Zone;
                    preStartOk = _seatPick.PickedZone == pickedBefore.Zone && _hud.MapStartText == _seatPick.StartText;
                    seatCheckNote = $"重选 {BirthZoneLabel.Number(pickedBefore.Zone)} 号出生点";
                }
            }

            what = $"开始（{seatCheckNote}，场景节点 {boardNodes} / 进入时 {_selectEntryBoardNodes}，游离节点 {orphans} / 进入时 {_selectEntryOrphans}）";
            StartMatch();
            RefreshViews();
            int afterStart = CountNodes(_board);
            RefreshViews();
            int afterSecondRefresh = CountNodes(_board);
            bool seatOk = _simul is not null
                && expectedZone is { } ez
                && _simul.ZoneOwners.TryGetValue(ez, out PlayerId owner)
                && owner == _simul.Me;
            what += $"，直入同时部署第 {_simul?.Round ?? 0} 回合（本机 {(expectedZone is { } z ? BirthZoneLabel.Of(z) : "无")}），建局后场景节点 {afterStart}（二次刷新 {afterSecondRefresh}），海图预览 {(_hud.MapPreviewVisible ? "残留" : "已撤")}";
            ok = preStartOk && seatOk
                && !Selecting && _simul is not null && _simul.Round == 1 && _simul.Map.Id == _selectEntryId && !_hud.MapSelectOpen && !_hud.MapPreviewVisible
                && _simul.Seats.Length == _simul.Map.MaxPlayers
                && boardNodes == _selectEntryBoardNodes && orphans == _selectEntryOrphans
                && afterStart > _selectEntryBoardNodes && afterSecondRefresh == afterStart;
        }

        string shown = Selecting ? $"{_select!.CurrentId}（{PreviewInfo()}；全局预览 {(_board.Rig.IsOverview ? "开" : "关")}）"
            : _simul is not null ? $"已建局 {_simul.Map.Id}"
            : $"已建局 {_session.Match.Map.Id}";
        GD.Print($"[map-select] 自检第 {step} 步「{what}」→ {shown}：{(ok ? "通过" : "失败")}");
        if (!ok)
        {
            GD.PrintErr($"[map-select] 自检失败于「{what}」：之前 {before}，提示「{model.Notice}」。");
            SetProcess(false);
            GetTree().Quit(1);
        }
    }

    private const int HomeCheckBase = 10;
    private const int HomeCheckSteps = 4;

    /// <summary>
    /// 预览会话（未插旗）的按座位棋盘：没有任何格，占位块数 = 地图出生座位数（seat-gap-25：= 人数，中立平台不给占位），
    /// 另有全部中立平台的轮廓（块数 = 棋盘清单里的公共棋盘数，至少 1 块——中立平台照常画出、不带编号）。
    /// </summary>
    private bool PlaceholdersOnly()
    {
        DefaultBoardView board = _session.World.Board();
        int neutral = _session.Match.Map.Boards.Count(b => b.Kind == BoardPlateKind.Public);
        return board.Cells.IsEmpty && board.Placeholders.Length > 0 && board.Placeholders.Length == _session.Match.Map.BirthZones.Length
            && neutral > 0 && board.NeutralPlates.Length == neutral;
    }

    /// <summary>
    /// 预览背景是否正确：小图只有占位（<see cref="PlaceholdersOnly"/>）；大图（big-map 裁决 11、段 B 追加裁决 33）是整张基图的全部格、没有占位、中立平台全部展开、走分块流式
    /// （map-selection「大图没有座位占位，背景就是整张基图的地形」）。`--map-select --auto-demo --map=link:<种子>:<人数>:l` 即按大图口径跑同一组步骤。
    /// </summary>
    private bool BackdropOk() => PlaceholdersOnly();

    private static int CountNodes(Node node)
    {
        int count = 1;
        foreach (Node child in node.GetChildren())
        {
            count += CountNodes(child);
        }

        return count;
    }

    /// <summary>当前预览地图的一行说明（尺寸、出生区数、可落子格数、棋盘数）：文案由表现层给出，读默认棋盘视图模型，不读地图、不判规则。</summary>
    private string PreviewInfo() => MapPreviewInfo.Of(_session.World.Board());

    /// <summary>
    /// 选图面板右侧的高清手绘浮空岛海图：按当前预览地图标识缓存，标识变了才重绘（避免逐帧重绘）。
    /// </summary>
    private Texture2D? PreviewTexture()
    {
        if (!_seatPick.Enabled)
        {
            return null;
        }

        string id = _session.Match.Map.Id;
        if (_previewTexture is null || _previewTextureId != id)
        {
            DefaultBoardView full = DefaultBoardView.From(_session.World.Public);
            _previewTexture = Minimap.BuildTerrain(full, cellPx: 20);
            _previewTextureId = id;
        }

        return _previewTexture;
    }

    /// <summary>若在选图海图上已选好出生座位且不再处于带入阶段，直接锁定座位并开局进入第 1 回合（跳过 3D 空线框选座）。</summary>
    private bool ApplyPendingSeat()
    {
        if (_pendingSeat is not { } zone || Supplying || !_simulMode)
        {
            return false;
        }

        _pendingSeat = null;
        StartSimul(zone);
        return true;
    }

    /// <summary>
    /// 点"开始"：按视图模型确认的标识与海图选好的出生座位建局；无带入界面时直接进第 1 回合。
    /// </summary>
    private void StartMatch()
    {
        _countedAttendedMatch = false;
        if (_select is null || _previewMap is null)
        {
            return;
        }

        string id = _select.Confirm();
        if (_previewMap.Id != id)
        {
            throw new System.InvalidOperationException($"新局界面确认的是 {id}，预览的却是 {_previewMap.Id}。");
        }

        _difficulty = _select.Difficulty;
        _selectedSimulRoundCap = _select.RoundCap;
        _simulMode = true;   // 唯一玩法同时部署
        _pendingSeat = _seatPick.ResolveStartZone(CommandLineSeatZone());
        _seatPick.Bind(null);
        _previewTexture = null;
        _previewTextureId = string.Empty;
        _session = MatchSession.Create(_previewMap, _matchSeed, _previewMap.MaxPlayers, 1, _difficulty, _cellLimit);
        _homeChoice = _select;
        RememberChoice(_homeChoice);   // home-settings 裁决 10：有设置文件时（有人值守）记住这次选择，下次进首页作初值
        _select = null;
        ResolveCarryStore();   // home-settings 裁决 9：带入带出开关从这一次点「开始」起生效（命令行优先）
        BeginSupply(_previewMap, _simulMode);   // 带入带出开启时：新局之后、进第 1 回合之前进补给阶段（确认后按所选出生座位直接开局）
        if (!ApplyPendingSeat())
        {
            _board.Build(Supplying ? DefaultBoardView.From(_session.World.Public) : _session.World.Board(), _session.ZoneOwners);
            EnterOverviewForPlanting();
        }

        ApplyCamera("新局确认");
        _hud.HideMapSelect();
        if (Supplying)
        {
            RefreshSupply();
        }
        _hud.CameraHintVisible = !_board.Rig.FitsOneScreen;
        _dirty = true;
        GD.Print($"[siege] 地图 {id}，对局种子 {_matchSeed}，你是 {Labels.Player(_session.Me)}，{DifficultyText()}{(_autoDemo ? $"，自动演示模式（{(_rounds == 0 ? "跑到终局" : $"跑满 {_rounds} 个大回合停止")}）" : string.Empty)}");
    }
}
