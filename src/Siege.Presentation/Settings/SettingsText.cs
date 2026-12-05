using System.Globalization;
using System.Text;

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

    /// <summary>写出：固定键序、LF 换行、布尔写 <c>true</c> / <c>false</c>。</summary>
    public static string Serialize(GameSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var text = new StringBuilder();
        text.Append("# 围杀 Siege 设置（游戏内设置页写出；删掉本文件即恢复缺省）\n");
        text.Append(SoundKey).Append('=').Append(Bool(settings.SoundOn)).Append('\n');
        text.Append(VolumeKey).Append('=').Append(settings.VolumePercent.ToString(CultureInfo.InvariantCulture)).Append('\n');
        text.Append(FullscreenKey).Append('=').Append(Bool(settings.Fullscreen)).Append('\n');
        text.Append(CarryKey).Append('=').Append(Bool(settings.CarryOn)).Append('\n');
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
                CarryKey => settings with { CarryOn = ParseBool(value) ?? GameSettings.Default.CarryOn },
                _ => settings,
            };
        }

        return settings;
    }

    private static string Bool(bool value) => value ? "true" : "false";

    private static bool? ParseBool(string value) =>
        value.Equals("true", StringComparison.OrdinalIgnoreCase) ? true
        : value.Equals("false", StringComparison.OrdinalIgnoreCase) ? false
        : null;
}
