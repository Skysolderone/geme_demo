using System.Collections.Immutable;
using Siege.Core.Ai;
using Siege.Core.Board;
using Siege.Core.Board.Maps;
using Siege.Presentation.MapSelect;

namespace Siege.Presentation.Settings;

/// <summary>
/// 玩家设置（home-settings 裁决 8 / 9，零引擎依赖）：音效开关、音量、全屏、垂直同步、窗口尺寸、镜头速度、边缘推屏、带入带出开关。
/// 不可变，改一项即得一份新值；缺省值 = 首次启动的口径。读写只经 <see cref="SettingsText"/>，与档案 profile.json 分开存放。
/// </summary>
/// <remarks>
/// 第二期（裁决 10）另记上次点「开始」时的新局选择：玩法、人数、尺寸、难度，各自可空（空 = 没记住，首页取缺省）。越界 / 未定义的值在赋值时就记成空，
/// 所以从文件读回的坏值与手写的坏值同样回到"没记住"。
/// </remarks>
public sealed record GameSettings
{
    /// <summary>音量上限（百分比）。</summary>
    public const int MaxVolume = 100;

    /// <summary>镜头平移速度下限（百分比）。</summary>
    public const int MinCameraSpeedPercent = 50;

    /// <summary>镜头平移速度缺省值（百分比）。</summary>
    public const int DefaultCameraSpeedPercent = 100;

    /// <summary>镜头平移速度上限（百分比）。</summary>
    public const int MaxCameraSpeedPercent = 200;
    /// <summary>新玩家默认关闭带入带出的对局数（与三关教学对应）。</summary>
    public const int NewPlayerCarryProtectionMatches = 3;

    /// <summary>常用窗口分辨率预设。</summary>
    public static ImmutableArray<(int Width, int Height, string Label)> WindowPresets { get; } =
    [
        (1280, 720, "1280×720"),
        (1600, 900, "1600×900"),
        (1920, 1080, "1920×1080"),
    ];

    /// <summary>镜头移动速度档位预设。</summary>
    public static ImmutableArray<(int Percent, string Label)> CameraSpeedPresets { get; } =
    [
        (75, "舒缓"),
        (100, "标准"),
        (135, "灵敏"),
    ];

    private readonly int _volume = MaxVolume;
    private readonly int _windowWidth;
    private readonly int _windowHeight;
    private readonly int _cameraSpeed = DefaultCameraSpeedPercent;
    private readonly GameMode? _lastMode;
    private readonly int? _lastPlayers;
    private readonly AiDifficulty? _lastDifficulty;
    private readonly string? _lastThemeId;
    private readonly CampaignScale? _lastScale;

    /// <summary>缺省设置（首次启动、无人值守 / 截图 / 自检时一律用它）。</summary>
    public static GameSettings Default { get; } = new();

    /// <summary>音效开关（缺省开）。</summary>
    public bool SoundOn { get; init; } = true;

    /// <summary>音量百分比，0–100（越界夹紧；缺省 100）。</summary>
    public int VolumePercent
    {
        get => _volume;
        init => _volume = Math.Clamp(value, 0, MaxVolume);
    }

    /// <summary>全屏（缺省窗口）。</summary>
    public bool Fullscreen { get; init; }

    /// <summary>垂直同步 VSync（缺省开启）。</summary>
    public bool Vsync { get; init; } = true;

    /// <summary>预设窗口宽度（0 表示沿用默认窗口大小；≥ 640 时与高度成对生效）。</summary>
    public int WindowWidth
    {
        get => _windowWidth;
        init => _windowWidth = value >= 640 ? value : 0;
    }

    /// <summary>预设窗口高度（0 表示沿用默认窗口大小；≥ 480 时与宽度成对生效）。</summary>
    public int WindowHeight
    {
        get => _windowHeight;
        init => _windowHeight = value >= 480 ? value : 0;
    }

    /// <summary>镜头移动速度百分比，50–200（越界夹紧；缺省 100）。</summary>
    public int CameraSpeedPercent
    {
        get => _cameraSpeed;
        init => _cameraSpeed = Math.Clamp(value, MinCameraSpeedPercent, MaxCameraSpeedPercent);
    }

    /// <summary>鼠标贴近窗口边缘自动平移镜头（缺省开启）。</summary>
    public bool EdgePan { get; init; } = true;

    /// <summary>是否已设置有效窗口尺寸。</summary>
    public bool HasWindowSize => _windowWidth >= 640 && _windowHeight >= 480;

    /// <summary>带入带出开关（新档案缺省关；已有设置中的值保留）：从下一次点「开始」起生效。</summary>
    public bool CarryOn { get; init; }

    /// <summary>玩家是否在设置页明确选择过带入带出；用来区分新档案缺省值与旧版设置。</summary>
    public bool CarryPreferenceExplicit { get; init; }

    /// <summary>有人值守完成的正式对局数；自动演示、自检与教学不计。</summary>
    public int CompletedMatches { get; init; }

    /// <summary>玩家是否已看过或完成新手引导（缺省未看）。</summary>
    public bool TutorialSeen { get; init; }

    /// <summary>上次新局的玩法（裁决 10）；<c>null</c> = 没记住。</summary>
    public GameMode? LastMode
    {
        get => _lastMode;
        init => _lastMode = value is { } mode && Enum.IsDefined(mode) ? mode : null;
    }

    /// <summary>上次新局的人数（2–4，越界记成 <c>null</c>）。</summary>
    public int? LastPlayers
    {
        get => _lastPlayers;
        init => _lastPlayers = value is >= LinkMapId.MinPlayers and <= LinkMapId.MaxPlayers ? value : null;
    }

    /// <summary>上次新局的 AI 难度；<c>null</c> = 没记住。</summary>
    public AiDifficulty? LastDifficulty
    {
        get => _lastDifficulty;
        init => _lastDifficulty = value is { } difficulty && Enum.IsDefined(difficulty) ? difficulty : null;
    }

    /// <summary>上次新局的地图主题标识（uiux-redesign-v3）；未知值记成 <c>null</c>（没记住）。</summary>
    public string? LastThemeId
    {
        get => _lastThemeId;
        init => _lastThemeId = MapThemes.FindById(value)?.ThemeId;
    }

    /// <summary>上次新局的战役规模（uiux-redesign-v3）；未定义记成 <c>null</c>（没记住）。</summary>
    public CampaignScale? LastScale
    {
        get => _lastScale;
        init => _lastScale = value is { } scale && Enum.IsDefined(scale) ? scale : null;
    }

    /// <summary>
    /// 记住一次新局选择（点「开始」时调用）：玩法、人数、难度、主题与规模一起写入，其余设置不变。
    /// 主题与规模取缺省值时记为 <c>null</c>，使 <see cref="SettingsText.Serialize"/> 仅在非缺省时写出新键且读写往返相等。
    /// </summary>
    public GameSettings Remember(NewGameChoice choice)
    {
        ArgumentNullException.ThrowIfNull(choice);
        string? normalizedTheme = MapThemes.FindById(choice.ThemeId)?.ThemeId;
        return this with
        {
            LastMode = choice.Mode,
            LastPlayers = choice.Players,
            LastDifficulty = choice.Difficulty,
            LastThemeId = normalizedTheme == MapThemes.DefaultThemeId ? null : normalizedTheme,
            LastScale = choice.Scale == CampaignScale.Compact2x2 ? null : choice.Scale,
        };
    }

    /// <summary>恢复画面、声音、操控与带入偏好为缺省值，同时保留已记住的上次开局选择。</summary>
    public GameSettings ResetPreferences() => Default with
    {
        LastMode = LastMode,
        LastPlayers = LastPlayers,
        LastDifficulty = LastDifficulty,
        LastThemeId = LastThemeId,
        LastScale = LastScale,
        TutorialSeen = TutorialSeen,
        CompletedMatches = CompletedMatches,
    };

    /// <summary>仅当档案尚不存在且完成局数不足 3 时处于新手保护期。</summary>
    public bool IsNewPlayerCarryProtection(bool profileExists) => !profileExists && CompletedMatches < NewPlayerCarryProtectionMatches;

    /// <summary>无显式偏好时，旧档案玩家与保护期结束的新玩家沿用带入带出旧默认开启。</summary>
    public bool CarryEnabledByDefault(bool profileExists) => CarryPreferenceExplicit
        ? CarryOn
        : profileExists || CompletedMatches >= NewPlayerCarryProtectionMatches;
}
