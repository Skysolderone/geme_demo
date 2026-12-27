using System.Collections.Generic;
using System.Linq;
using Godot;
using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Presentation.MapSelect;
using Siege.Presentation.Settings;
using Siege.Presentation.Text;

namespace Siege.Godot;

/// <summary>
/// 设置（home-settings 裁决 7–9）：持有当前设置与设置文件存取；应用音量 / 音效（Master 总线）、全屏（窗口模式）、带入带出（下一次点「开始」时决定是否建档案存取）；首页档案条（只读预览）。
/// </summary>
/// <remarks>
/// <para>命令行优先与锁定说明只问表现层的 <see cref="SettingsPage"/>；文件格式只在 <see cref="SettingsText"/>；这里不判断。</para>
/// <para>只在<b>有人值守的正常运行</b>（<see cref="_attended"/>）里建 <see cref="SettingsStore"/>、读写 <c>user://settings.cfg</c>、改音频总线与窗口模式、只读预览档案；
/// 无人值守 / 截图 / 自检 / 预览一律用缺省设置、只改内存，档案条写"自动化模式不读档案"。</para>
/// </remarks>
public sealed partial class GameRoot
{
    private GameSettings _settings = GameSettings.Default;
    private bool _carryPreferenceExplicit;
    private SettingsStore? _settingsStore;
    private LaunchOverrides _launch = LaunchOverrides.None;

    /// <summary>有人值守的正常运行：不是自动演示 / 拾取自检 / 截图 / 揭示预览 / 新玩法自检 / 带入带出预览。</summary>
    private bool _attended;

    /// <summary><c>--settings</c>：截图前在新局面板之上打开设置页（须与 <c>--map-select</c> 和 <c>--screenshot=</c> 同用）。</summary>
    private bool _settingsShot;

    /// <summary>按命令行建好的档案存取（未经设置开关）；每次开局前按设置决定 <see cref="_carryStore"/> 用不用它。</summary>
    private RelicProfileStore? _carryArgStore;

    /// <summary>首页档案条的当前文案（进入首页、从带入面板返回、切带入带出开关时才重算，不随悬停刷新读文件）。</summary>
    private string _homeProfileLine = string.Empty;

    /// <summary>命令行 <c>--difficulty=</c> 的原值（没给为 <c>null</c>）：给了才压过记住的难度（home-settings 裁决 10）。</summary>
    private Siege.Core.Ai.AiDifficulty? _difficultyArg;

    private GameSettings _settingsCheckEntry = GameSettings.Default;
    private (bool Exists, long Ticks) _settingsFileEntry;

    /// <summary>读 <c>--settings</c>（在 <c>EnsureRecognized</c> 之前调用）。</summary>
    private void ReadSettingsArgs(LaunchArgs args) => _settingsShot = args.Flag("settings");

    /// <summary>
    /// 命令行读完之后：校验 <c>--settings</c> / <c>--carry-preview=home</c> 的搭配，定下"有人值守"，有人值守时读设置文件并应用（音频节点建好之后调用）。
    /// </summary>
    private void InitSettings(bool mapSelect)
    {
        if (_settingsShot && (!mapSelect || _screenshotFrame < 0))
        {
            throw new System.FormatException("--settings 须与 --map-select 和 --screenshot= 同用（在新局面板之上截设置页）。");
        }

        if (_carryPreview == "home" && !mapSelect)
        {
            throw new System.FormatException("--carry-preview=home 须与 --map-select 同用（首页档案条用内存示例档案）。");
        }

        _launch = new LaunchOverrides(_mute, _noCarryArg, _carryProfileGiven);
        _carryArgStore = _carryStore;
        _attended = !Unattended && !RevealPreviewing && !_simulCheck && _carryPreview is null;
        if (_attended)
        {
            _settingsStore = new SettingsStore(SettingsStore.GlobalPath());
            _settings = _settingsStore.Load();
            _carryPreferenceExplicit = _settings.CarryPreferenceExplicit;
            if (!_carryPreferenceExplicit && _carryArgStore is not null && System.IO.File.Exists(_carryArgStore.FilePath))
            {
                _settings = _settings with { CarryOn = true };
                _carryPreferenceExplicit = true;
                _settings = _settings with { CarryPreferenceExplicit = true };
                _settingsStore.Save(_settings); // 已有档案而无旧设置：迁移旧版默认开启，避免重新套用新手缺省。
            }
            GD.Print($"[settings] 设置文件 {_settingsStore.FilePath}：音效 {(_settings.SoundOn ? "开" : "关")}，音量 {_settings.VolumePercent}%，{(_settings.Fullscreen ? "全屏" : "窗口")}，带入带出 {(_settings.CarryOn ? "开" : "关")}");
            ApplySettings(startup: true);
        }

        ResolveCarryStore();
    }

    /// <summary>开局之前按"命令行优先、其次设置"决定本局用不用档案存取（裁决 9；自动化模式下设置恒为缺省，结果与引入设置之前相同）。</summary>
    private void ResolveCarryStore()
    {
        bool effective = SettingsPage.CarryEffective(_settings, _launch);
        bool existingProfile = _carryArgStore is not null && System.IO.File.Exists(_carryArgStore.FilePath);
        if (!_launch.NoCarry && !_launch.ProfileGiven)
        {
            effective = _settings.CarryEnabledByDefault(existingProfile);
        }

        _carryStore = effective ? _carryArgStore : null;
    }

    /// <summary>把音量 / 音效与全屏应用到引擎（只在有人值守时；启动时窗口设置为"窗口"就不去动当前窗口）。</summary>
    private void ApplySettings(bool startup)
    {
        if (!_attended)
        {
            return;
        }

        if (_sounds is not null)
        {
            // --mute 时根本没有音频节点（与引入设置之前相同）；音效关或音量 0 即静音 Master 总线，否则按线性百分比换成分贝。
            int master = AudioServer.GetBusIndex("Master");
            bool audible = SettingsPage.SoundEffective(_settings, _launch) && _settings.VolumePercent > 0;
            AudioServer.SetBusMute(master, !audible);
            if (_settings.VolumePercent > 0)
            {
                AudioServer.SetBusVolumeDb(master, Mathf.LinearToDb(_settings.VolumePercent / (float)GameSettings.MaxVolume));
            }
        }

        DisplayServer.WindowMode mode = DisplayServer.WindowGetMode();
        bool full = mode is DisplayServer.WindowMode.Fullscreen or DisplayServer.WindowMode.ExclusiveFullscreen;
        if (full != _settings.Fullscreen && !(startup && !_settings.Fullscreen))
        {
            DisplayServer.WindowSetMode(_settings.Fullscreen ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Windowed);
        }

        DisplayServer.WindowSetVsyncMode(_settings.Vsync ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
        if (!_settings.Fullscreen && _settings.HasWindowSize)
        {
            var targetSize = new Vector2I(_settings.WindowWidth, _settings.WindowHeight);
            if (DisplayServer.WindowGetSize() != targetSize)
            {
                DisplayServer.WindowSetSize(targetSize);
                if (!startup)
                {
                    int screen = DisplayServer.WindowGetCurrentScreen();
                    Rect2I usable = DisplayServer.ScreenGetUsableRect(screen);
                    DisplayServer.WindowSetPosition(usable.Position + ((usable.Size - targetSize) / 2));
                }
            }
        }
    }

    private void ConnectSettings()
    {
        _hud.SettingsPressed += OpenSettings;
        _hud.SettingsClosePressed += CloseSettings;
        _hud.SettingsSoundPicked += OnSettingsSound;
        _hud.SettingsVolumeChanged += OnSettingsVolume;
        _hud.SettingsSoundTestPressed += OnSettingsSoundTest;
        _hud.SettingsFullscreenPicked += OnSettingsFullscreen;
        _hud.SettingsWindowSizePicked += OnSettingsWindowSize;
        _hud.SettingsVsyncPicked += OnSettingsVsync;
        _hud.SettingsCameraSpeedPicked += OnSettingsCameraSpeed;
        _hud.SettingsEdgePanPicked += OnSettingsEdgePan;
        _hud.SettingsCarryPicked += OnSettingsCarry;
        _hud.SettingsOpenProfileDirPressed += OnSettingsOpenProfileDir;
        _hud.SettingsResetPressed += OnSettingsReset;
    }

    // 设置页的按钮入口（具名：自检与按钮走同一入口）。

    private void OnSettingsSound(bool on) => ChangeSettings(_settings with { SoundOn = on });

    private void OnSettingsVolume(int percent) => ChangeSettings(_settings with { VolumePercent = percent });

    private void OnSettingsSoundTest()
    {
        if (_sounds is not null && SettingsPage.SoundEffective(_settings, _launch) && _settings.VolumePercent > 0)
        {
            _sounds.PlayTestCue();
        }
    }

    private void OnSettingsFullscreen(bool fullscreen) => ChangeSettings(_settings with { Fullscreen = fullscreen });

    private void OnSettingsWindowSize(int width, int height) => ChangeSettings(_settings with { Fullscreen = false, WindowWidth = width, WindowHeight = height });

    private void OnSettingsVsync(bool vsync) => ChangeSettings(_settings with { Vsync = vsync });

    private void OnSettingsCameraSpeed(int percent) => ChangeSettings(_settings with { CameraSpeedPercent = percent });

    private void OnSettingsEdgePan(bool edgePan) => ChangeSettings(_settings with { EdgePan = edgePan });

    private void OnSettingsCarry(bool on)
    {
        _carryPreferenceExplicit = true;
        ChangeSettings(_settings with { CarryOn = on, CarryPreferenceExplicit = true });
    }

    private void OnSettingsOpenProfileDir()
    {
        if (!_attended || string.IsNullOrEmpty(_carryPath))
        {
            return;
        }

        string? dir = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(_carryPath));
        if (string.IsNullOrEmpty(dir))
        {
            return;
        }

        System.IO.Directory.CreateDirectory(dir);
        OS.ShellOpen(dir);
    }

    private void OnSettingsReset() => ChangeSettings(_settings.ResetPreferences());

    /// <summary>改一项设置：保存（有设置文件时）、即时应用音频与窗口、带入带出开关变了就重算首页档案条（是否建档案存取到下一次点「开始」才定）。</summary>
    private void ChangeSettings(GameSettings next)
    {
        if (next == _settings)
        {
            return;
        }

        bool carryChanged = next.CarryOn != _settings.CarryOn;
        _settings = next;
        _settingsStore?.Save(next);
        ApplySettings(startup: false);
        if (carryChanged)
        {
            RefreshHomeProfile();
        }

        if (_hud.SettingsOpen)
        {
            _hud.ShowSettings(SettingsViewNow());
        }

        _dirty = true;
    }

    /// <summary>
    /// 点「开始」时记住这次新局选择（home-settings 裁决 10）：只在有设置文件时（有人值守）写入并保存；无人值守 / 截图 / 自检没有设置存取，不读不写、内存里的设置也不动。
    /// </summary>
    private void RememberChoice(MapSelectModel confirmed)
    {
        if (_settingsStore is null)
        {
            return;
        }

        NewGameChoice choice = NewGameChoice.Of(confirmed);
        ChangeSettings(_settings.Remember(choice));
        GD.Print($"[settings] 记住新局选择：{choice.Mode} · {choice.Players} 人 · {choice.Difficulty} · {choice.ThemeId} · {CampaignScales.Code(choice.Scale)}");
    }

    private void OpenSettings()
    {
        _hud.ShowSettings(SettingsViewNow());
        _dirty = true;
    }

    private void CloseSettings()
    {
        _hud.HideSettings();
        _dirty = true;
    }

    /// <summary>设置页此刻的显示数据。</summary>
    private SettingsView SettingsViewNow() =>
        SettingsPage.View(_settings, _launch, _settingsStore?.FilePath, _attended ? _carryPath : null, VersionText(), Siege.Core.Ai.AiDifficultyNames.Usage);

    /// <summary>版本号（project.godot 的 <c>application/config/version</c>）。</summary>
    private static string VersionText()
    {
        string version = ProjectSettings.GetSetting("application/config/version", string.Empty).AsString();
        return version.Length > 0 ? version : "未标注";
    }

    /// <summary>
    /// 重算首页档案条（裁决 5）：来源按"预览 → 自动化 → 命令行关 → 设置关 → 读档案"判定；只有最后一种读文件，而且只经 Core 的只读预览（不新建、不迁移、不备份）。
    /// </summary>
    private void RefreshHomeProfile()
    {
        bool profileExists = _carryArgStore is not null && System.IO.File.Exists(_carryArgStore.FilePath);
        bool carryEffective = SettingsPage.CarryEffective(_settings, _launch);
        if (!_launch.NoCarry && !_launch.ProfileGiven)
        {
            carryEffective = _settings.CarryEnabledByDefault(profileExists);
        }

        HomeProfileSource source = _carryPreview == "home" ? HomeProfileSource.Preview
            : !_attended || (_carryArgStore is null && !_launch.NoCarry) ? HomeProfileSource.Unattended
            : _launch.NoCarry ? HomeProfileSource.CommandLineOff
            : !carryEffective ? HomeProfileSource.SettingsOff
            : HomeProfileSource.Peek;
        RelicProfilePeek? peek = source switch
        {
            HomeProfileSource.Preview => RelicProfilePeek.Of(RelicProfilePeekStatus.Loaded, SampleCarryProfile()),
            HomeProfileSource.Peek => RelicProfileStore.Peek(_carryArgStore!.FilePath),
            _ => null,
        };
        _homeProfileLine = FormatHomeProfileStrip(source, peek, HasExistingCarryProfile(peek), _settings);
        _dirty = true;
    }

    /// <summary>
    /// 按来源、档案存在性与设置拼出首页档案条（含新手保护期提示后缀）；<see cref="RefreshHomeProfile"/> 与 <see cref="SelfCheckHome"/> 共用，保证口径一致。
    /// </summary>
    private static string FormatHomeProfileStrip(HomeProfileSource source, RelicProfilePeek? peek, bool profileExists, GameSettings settings)
    {
        string strip = HomePanelText.ProfileStrip(source, peek);
        if (settings.IsNewPlayerCarryProtection(profileExists))
        {
            strip += " · " + HomePanelText.CarryProtectionNote(true);
        }

        return strip;
    }

    /// <summary>按与 <see cref="RefreshHomeProfile"/> 相同的口径判断是否存在既有档案文件。</summary>
    private bool HasExistingCarryProfile(RelicProfilePeek? peek = null) =>
        peek is not null
            ? peek.Status is not RelicProfilePeekStatus.Missing
            : (_carryArgStore is not null && System.IO.File.Exists(_carryArgStore.FilePath))
              || (_carryArgStore is null && _carryPath is not null && System.IO.File.Exists(_carryPath));

    /// <summary>设置文件此刻的存在性与修改时间（自检核对"没写任何文件"；只看元数据，不读内容）。</summary>
    private static (bool Exists, long Ticks) SettingsFileStamp()
    {
        string path = SettingsStore.GlobalPath();
        return System.IO.File.Exists(path) ? (true, System.IO.File.GetLastWriteTimeUtc(path).Ticks) : (false, 0L);
    }

    /// <summary>按键一览与运行时 InputMap 的键鼠动作一一对应（手柄动作 <c>_pad</c> 不列）；<paramref name="detail"/> 给出两边条数与差集。</summary>
    private static bool KeyHelpMatchesInputMap(out string detail)
    {
        HashSet<string> registered = [.. InputMap.GetActions().Select(a => a.ToString()).Where(a => a.StartsWith("siege_", System.StringComparison.Ordinal) && !a.EndsWith("_pad", System.StringComparison.Ordinal))];
        List<string> listed = [.. KeyHelp.Rows.SelectMany(r => r.Actions)];
        string[] missing = [.. registered.Except(listed).Order(System.StringComparer.Ordinal)];
        string[] extra = [.. listed.Except(registered).Order(System.StringComparer.Ordinal)];
        bool unique = listed.Count == listed.Distinct().Count();
        detail = $"按键一览 {KeyHelp.Rows.Length} 行、{listed.Count} 个动作 / InputMap 键鼠动作 {registered.Count} 个"
            + (missing.Length > 0 ? $"，未列 {string.Join("、", missing)}" : string.Empty)
            + (extra.Length > 0 ? $"，多列 {string.Join("、", extra)}" : string.Empty)
            + (unique ? string.Empty : "，有重复");
        return unique && missing.Length == 0 && extra.Length == 0;
    }

    /// <summary>
    /// 首页自检的追加步骤（home-settings：<c>--map-select --auto-demo</c> 在既有步骤之后、「开始」之前）：
    /// 0 打开设置 → 1 改音效 / 音量 / 全屏 / 带入带出（只改内存）→ 2 关闭（核对设置文件存在性与修改时间不变、没有设置存取）→ 3 开始进带入面板（内存示例档案）再返回首页，核对选择不变；
    /// 大图另有 4 重新在缩略上点合规格（返回首页清空了选格）。返回本步的说明与是否通过。
    /// </summary>
    private (string What, bool Ok) SelfCheckHome(int k)
    {
        Vector2 viewport = GetViewport().GetVisibleRect().Size;
        if (k == 0)
        {
            _settingsCheckEntry = _settings;
            _settingsFileEntry = SettingsFileStamp();
            Rect2 panel = _hud.MapSelectRect;
            Rect2 start = _hud.MapStartRect;
            bool inside = panel.End.Y <= viewport.Y - 14f + 0.5f && start.End.Y <= panel.End.Y + 0.5f && start.Size.Y > 0f && panel.Position.Y >= 0f;
            OpenSettings();
            bool keys = KeyHelpMatchesInputMap(out string detail);
            string strip = FormatHomeProfileStrip(HomeProfileSource.Unattended, null, HasExistingCarryProfile(), _settings);
            bool ok = _hud.SettingsOpen && _settingsStore is null && keys && inside && _hud.HomeProfileText == strip;
            return ($"打开设置页（{detail}；首页面板 ({panel.Position.X:0}, {panel.Position.Y:0}) {panel.Size.X:0}×{panel.Size.Y:0}、底边 {panel.End.Y:0} / 视口 {viewport.Y:0}、「开始」底边 {start.End.Y:0}；档案条「{_hud.HomeProfileText}」）", ok);
        }

        if (k == 1)
        {
            DisplayServer.WindowMode windowBefore = DisplayServer.WindowGetMode();
            bool muteBefore = AudioServer.IsBusMute(AudioServer.GetBusIndex("Master"));
            OnSettingsSound(false);
            OnSettingsVolume(37);
            OnSettingsFullscreen(true);
            OnSettingsCarry(false);
            GameSettings expected = GameSettings.Default with
            {
                SoundOn = false,
                VolumePercent = 37,
                Fullscreen = true,
                CarryOn = false,
                CarryPreferenceExplicit = true,
            };
            string strip = FormatHomeProfileStrip(HomeProfileSource.Unattended, null, HasExistingCarryProfile(), _settings);
            bool ok = _settings == expected && _settingsStore is null && _hud.SettingsOpen
                && DisplayServer.WindowGetMode() == windowBefore && AudioServer.IsBusMute(AudioServer.GetBusIndex("Master")) == muteBefore
                && _hud.HomeProfileText == strip;
            return ("设置页改音效关、音量 37%、全屏、带入带出关（只改内存：窗口模式与音频总线不动，档案条仍不读档案）", ok);
        }

        if (k == 2)
        {
            CloseSettings();
            (bool exists, long ticks) = SettingsFileStamp();
            bool ok = !_hud.SettingsOpen && _settingsStore is null && (exists, ticks) == _settingsFileEntry;
            _settings = _settingsCheckEntry;   // 换回进入时的设置（自动化模式下即缺省），后面的开局与引入设置之前相同
            _carryPreferenceExplicit = _settingsCheckEntry.CarryPreferenceExplicit;
            ResolveCarryStore();
            return ($"关闭设置页（设置文件 {(exists ? "存在" : "不存在")}，与进入时{(ok ? "相同" : "不同")}；没有设置存取）", ok);
        }

        // k == 3：开始 → 带入面板（内存示例档案，不碰档案文件）→ 返回首页。与按钮同一入口：StartMatch / OnSupplyBack。
        MapSelectModel before = _select!;
        string id = before.CurrentId;
        GameMode mode = before.Mode;
        Siege.Core.Ai.AiDifficulty difficulty = before.Difficulty;
        _carryPreview = "supply";
        StartMatch();
        _carryPreview = null;
        RefreshViews();
        bool supplied = Supplying && !Selecting && _hud.SupplyOpen && _supplyData is { CanReturn: true };
        OnSupplyBack();
        RefreshViews();
        bool back = Selecting && !Supplying && _hud.MapSelectOpen && !_hud.SupplyOpen && _select!.CurrentId == id && _select.Mode == mode && _select.Difficulty == difficulty
            && _pendingSeat is null && _seatPick.Enabled && _carryStore is null && _session.Match.Map.Id == id;
        return ($"开始进带入面板（内存示例档案）{(supplied ? "已显示" : "没显示")}，点「返回首页」→ 回到 {_select!.CurrentId}", supplied && back);
    }
}
