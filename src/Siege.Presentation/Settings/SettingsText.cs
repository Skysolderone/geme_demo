using System.Globalization;
using System.Text;
using Siege.Core.Ai;
using Siege.Core.Board;
using Siege.Core.Board.Maps;
using Siege.Presentation.MapSelect;

namespace Siege.Presentation.Settings;

/// <summary>
/// 设置文件的文本格式（home-settings 裁决 9：<c>user://settings.cfg</c>，与档案分开）：每行 <c>键=值</c>，<c>#</c> / <c>;</c> 开头为注释。
/// 读取一律容错——文件缺失或为空即缺省值；未知键忽略；值坏了（拼错、不是数字）该项回缺省；音量越界夹紧到 0–100；同一键出现多次以最后一次为准。
/// </summary>
public static class SettingsText
{
    /// <summary>音效开关的键。</summary>
    public const string SoundKey = "sound_on";

    /// <summary>音量的键。</summary>
    public const string VolumeKey = "volume_percent";

    /// <summary>全屏的键。</summary>
    public const string FullscreenKey = "fullscreen";

    /// <summary>带入带出开关的键。</summary>
    public const string CarryKey = "carry_on";
    public const string CompletedMatchesKey = "completed_matches";
    public const string CarryPreferenceExplicitKey = "carry_preference_explicit";

    /// <summary>是否已看过新手引导的键。</summary>
    public const string TutorialSeenKey = "tutorial_seen";

    /// <summary>上次新局玩法的键（第二期，裁决 10）：<c>classic</c> / <c>simul</c>。</summary>
    public const string LastModeKey = "last_mode";

    /// <summary>上次新局人数的键：2–4。</summary>
    public const string LastPlayersKey = "last_players";

    /// <summary>上次新局难度的键：难度名（与 <c>--difficulty=</c> 同一份解析）。</summary>
    public const string LastDifficultyKey = "last_difficulty";

    /// <summary>上次新局地图主题的键（uiux-redesign-v3）：写 <see cref="MapThemeInfo.ThemeId"/>，仅非缺省时写出。</summary>
    public const string LastThemeKey = "last_map_theme";

    /// <summary>上次新局战役规模的键（uiux-redesign-v3）：写 <c>2x2</c> / <c>4x4</c>，仅非缺省时写出。</summary>
    public const string LastScaleKey = "last_campaign_scale";

    /// <summary>垂直同步的键。</summary>
    public const string VsyncKey = "vsync";

    /// <summary>窗口预设分辨率的键（<c>宽x高</c>）。</summary>
    public const string WindowSizeKey = "window_size";

    /// <summary>镜头移动速度百分比的键。</summary>
    public const string CameraSpeedKey = "camera_speed_percent";

    /// <summary>边缘推屏的键。</summary>
    public const string EdgePanKey = "edge_pan";

    /// <summary>写出：固定键序、LF 换行、布尔写 <c>true</c> / <c>false</c>；上次新局的四项与扩展偏好只在非缺省 / 记住了时写（没记住 / 缺省就不出现这一行）。</summary>
    public static string Serialize(GameSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var text = new StringBuilder();
        text.Append("# 围杀 Siege 设置（游戏内设置页写出；删掉本文件即恢复缺省）\n");
        text.Append(SoundKey).Append('=').Append(Bool(settings.SoundOn)).Append('\n');
        text.Append(VolumeKey).Append('=').Append(settings.VolumePercent.ToString(CultureInfo.InvariantCulture)).Append('\n');
        text.Append(FullscreenKey).Append('=').Append(Bool(settings.Fullscreen)).Append('\n');
        text.Append(CarryKey).Append('=').Append(Bool(settings.CarryOn)).Append('\n');
        text.Append(CarryPreferenceExplicitKey).Append('=').Append(Bool(settings.CarryPreferenceExplicit)).Append('\n');
        Line(text, CompletedMatchesKey, settings.CompletedMatches > 0 ? settings.CompletedMatches.ToString(CultureInfo.InvariantCulture) : null);
        Line(text, TutorialSeenKey, settings.TutorialSeen ? Bool(true) : null);
        Line(text, LastModeKey, settings.LastMode is { } mode ? ModeCode(mode) : null);
        Line(text, LastPlayersKey, settings.LastPlayers?.ToString(CultureInfo.InvariantCulture));
        Line(text, LastDifficultyKey, settings.LastDifficulty?.ToString());
        Line(text, LastThemeKey, settings.LastThemeId is { } theme && theme != MapThemes.DefaultThemeId ? theme : null);
        Line(text, LastScaleKey, settings.LastScale is { } scale && scale != CampaignScale.Compact2x2 ? CampaignScales.Code(scale) : null);
        Line(text, VsyncKey, settings.Vsync ? null : Bool(false));
        Line(text, WindowSizeKey, settings.HasWindowSize ? $"{settings.WindowWidth.ToString(CultureInfo.InvariantCulture)}x{settings.WindowHeight.ToString(CultureInfo.InvariantCulture)}" : null);
        Line(text, CameraSpeedKey, settings.CameraSpeedPercent != GameSettings.DefaultCameraSpeedPercent ? settings.CameraSpeedPercent.ToString(CultureInfo.InvariantCulture) : null);
        Line(text, EdgePanKey, settings.EdgePan ? null : Bool(false));
        return text.ToString();
    }

    /// <summary>容错读取：<paramref name="text"/> 为 <c>null</c>（文件不存在）或空即 <see cref="GameSettings.Default"/>。</summary>
    public static GameSettings Parse(string? text)
    {
        GameSettings settings = GameSettings.Default;
        if (string.IsNullOrEmpty(text))
        {
            return settings;
        }

        bool? explicitCarryPreference = null;
        bool hasLegacyCarryKey = false;
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] is '#' or ';')
            {
                continue;
            }

            int eq = line.IndexOf('=', StringComparison.Ordinal);
            if (eq <= 0)
            {
                continue;
            }

            string key = line[..eq].Trim();
            string value = line[(eq + 1)..].Trim();
            settings = key switch
            {
                SoundKey => settings with { SoundOn = ParseBool(value) ?? GameSettings.Default.SoundOn },
                VolumeKey => settings with { VolumePercent = int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : GameSettings.Default.VolumePercent },
                FullscreenKey => settings with { Fullscreen = ParseBool(value) ?? GameSettings.Default.Fullscreen },
                CarryKey => ReadCarry(settings, value, ref hasLegacyCarryKey),
                CarryPreferenceExplicitKey => ReadCarryPreference(settings, value, ref explicitCarryPreference),
                CompletedMatchesKey => settings with { CompletedMatches = int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int matches) ? Math.Max(0, matches) : 0 },
                TutorialSeenKey => settings with { TutorialSeen = ParseBool(value) ?? GameSettings.Default.TutorialSeen },
                LastModeKey => settings with { LastMode = ParseMode(value) },
                LastPlayersKey => settings with { LastPlayers = int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int p) ? p : null },
                // compact-map-redesign D3：历史 settings.cfg 的 last_tier / tier 键静默忽略，不报错、不写出。
                LastDifficultyKey => settings with { LastDifficulty = ParseDifficulty(value) },
                LastThemeKey => settings with { LastThemeId = MapThemes.FindById(value)?.ThemeId },
                LastScaleKey => settings with { LastScale = CampaignScales.TryParseCode(value, out CampaignScale scale) ? scale : null },
                VsyncKey => settings with { Vsync = ParseBool(value) ?? GameSettings.Default.Vsync },
                WindowSizeKey => ParseWindowSize(settings, value),
                CameraSpeedKey => settings with { CameraSpeedPercent = int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int speed) ? speed : GameSettings.Default.CameraSpeedPercent },
                EdgePanKey => settings with { EdgePan = ParseBool(value) ?? GameSettings.Default.EdgePan },
                _ => settings,
            };
        }

        settings = settings with { CarryPreferenceExplicit = explicitCarryPreference ?? hasLegacyCarryKey };

        return settings;
    }

    private static GameSettings ReadCarry(GameSettings settings, string value, ref bool hasKey)
    {
        hasKey = true;
        return settings with { CarryOn = ParseBool(value) ?? GameSettings.Default.CarryOn };
    }

    private static GameSettings ReadCarryPreference(GameSettings settings, string value, ref bool? explicitPreference)
    {
        explicitPreference = ParseBool(value);
        return settings;
    }

    private static void Line(StringBuilder text, string key, string? value)
    {
        if (value is not null)
        {
            text.Append(key).Append('=').Append(value).Append('\n');
        }
    }

    /// <summary>
    /// 难度名：只认四个成员名（不区分大小写），数字串不认——与 Core <c>AiDifficultyNames</c> 同口径。表现层不调用 <c>Siege.Core.Ai</c> 命名空间里的任何方法（UI 层不含规则计算的守门），
    /// 所以这里按枚举名自己比对，不经那份解析。
    /// </summary>
    private static AiDifficulty? ParseDifficulty(string value)
    {
        string? name = Array.Find(Enum.GetNames<AiDifficulty>(), n => n.Equals(value, StringComparison.OrdinalIgnoreCase));
        return name is null ? null : Enum.Parse<AiDifficulty>(name);
    }

    private static string ModeCode(GameMode mode) => mode == GameMode.Simul ? "simul" : "classic";

    private static GameMode? ParseMode(string value) =>
        value.Equals("classic", StringComparison.OrdinalIgnoreCase) ? GameMode.Classic
        : value.Equals("simul", StringComparison.OrdinalIgnoreCase) ? GameMode.Simul
        : null;

    private static string Bool(bool value) => value ? "true" : "false";

    private static bool? ParseBool(string value) =>
        value.Equals("true", StringComparison.OrdinalIgnoreCase) ? true
        : value.Equals("false", StringComparison.OrdinalIgnoreCase) ? false
        : null;

    private static GameSettings ParseWindowSize(GameSettings settings, string value)
    {
        string[] parts = value.Split(['x', 'X'], StringSplitOptions.TrimEntries);
        if (parts.Length == 2
            && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int width)
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int height)
            && width >= 640
            && height >= 480)
        {
            return settings with { WindowWidth = width, WindowHeight = height };
        }

        return settings with { WindowWidth = 0, WindowHeight = 0 };
    }
}
