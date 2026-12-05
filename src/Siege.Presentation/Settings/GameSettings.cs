namespace Siege.Presentation.Settings;

/// <summary>
/// 玩家设置（home-settings 裁决 8 / 9，零引擎依赖）：音效开关、音量、全屏、带入带出开关。不可变，改一项即得一份新值；
/// 缺省值 = 首次启动的口径（音效开、音量 100%、窗口、带入带出开）。读写只经 <see cref="SettingsText"/>，与档案 profile.json 分开存放。
/// </summary>
public sealed record GameSettings
{
    /// <summary>音量上限（百分比）。</summary>
    public const int MaxVolume = 100;

    private readonly int _volume = MaxVolume;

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

    /// <summary>带入带出开关（缺省开）：从下一次点「开始」起生效。</summary>
    public bool CarryOn { get; init; } = true;
}
