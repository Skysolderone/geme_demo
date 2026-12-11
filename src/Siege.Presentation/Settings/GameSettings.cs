using Siege.Core.Ai;
using Siege.Core.Board;
using Siege.Core.Board.Maps;
using Siege.Presentation.MapSelect;

namespace Siege.Presentation.Settings;

/// <summary>3D 画面像素化后处理档位（HD-2D 像素立体默认关，玩家可在设置中切为复古低分）。</summary>
public enum PixelationMode
{
    Off = 0,
    Light = 1,
    Strong = 2,
}

/// <summary>
/// 玩家设置（home-settings 裁决 8 / 9，零引擎依赖）：音效开关、音量、全屏、带入带出开关、像素化档位。不可变，改一项即得一份新值；
/// 缺省值 = 首次启动的口径（音效开、音量 100%、窗口、带入带出开）。读写只经 <see cref="SettingsText"/>，与档案 profile.json 分开存放。
/// </summary>
/// <remarks>
/// 第二期（裁决 10）另记上次点「开始」时的新局选择：玩法、人数、尺寸、难度，各自可空（空 = 没记住，首页取缺省）。越界 / 未定义的值在赋值时就记成空，
/// 所以从文件读回的坏值与手写的坏值同样回到"没记住"。
/// </remarks>
public sealed record GameSettings
{
    /// <summary>音量上限（百分比）。</summary>
    public const int MaxVolume = 100;

    private readonly int _volume = MaxVolume;
    private readonly PixelationMode _pixelation = PixelationMode.Off;
    private readonly GameMode? _lastMode;
    private readonly int? _lastPlayers;
    private readonly MapTier? _lastTier;
    private readonly AiDifficulty? _lastDifficulty;

    /// <summary>缺省设置（首次启动、无人值守 / 截图 / 自检时一律用它）。</summary>
    public static GameSettings Default { get; } = new();

    /// <summary>复古像素化档位（缺省 <see cref="PixelationMode.Off"/> 即 HD-2D 高清像素立体）。</summary>
    public PixelationMode Pixelation
    {
        get => _pixelation;
        init => _pixelation = Enum.IsDefined(value) ? value : PixelationMode.Off;
    }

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

    /// <summary>带入带出开关（缺省开）：从下一次点「开始」起生效。</summary>
    public bool CarryOn { get; init; } = true;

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

    /// <summary>上次新局的尺寸（经典玩法下的尺寸，见 <see cref="NewGameChoice.Tier"/>）；<c>null</c> = 没记住。</summary>
    public MapTier? LastTier
    {
        get => _lastTier;
        init => _lastTier = value is { } tier && Enum.IsDefined(tier) ? tier : null;
    }

    /// <summary>上次新局的 AI 难度；<c>null</c> = 没记住。</summary>
    public AiDifficulty? LastDifficulty
    {
        get => _lastDifficulty;
        init => _lastDifficulty = value is { } difficulty && Enum.IsDefined(difficulty) ? difficulty : null;
    }

    /// <summary>记住一次新局选择（点「开始」时调用）：四项一起写入，其余设置不变。</summary>
    public GameSettings Remember(NewGameChoice choice)
    {
        ArgumentNullException.ThrowIfNull(choice);
        return this with { LastMode = choice.Mode, LastPlayers = choice.Players, LastTier = choice.Tier, LastDifficulty = choice.Difficulty };
    }
}
