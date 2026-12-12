using System.Collections.Immutable;
using Siege.Core.Board;
using Siege.Presentation.MapSelect;
using Siege.Presentation.Text;

namespace Siege.Presentation.Settings;

/// <summary>本次运行的命令行开关（home-settings 裁决 9：命令行优先于保存值）。</summary>
/// <param name="Mute"><c>--mute</c>：本次运行不发声。</param>
/// <param name="NoCarry"><c>--no-carry</c>：本次运行关闭带入带出。</param>
/// <param name="ProfileGiven"><c>--profile=</c>：显式指定档案，本次运行开启带入带出。</param>
public sealed record LaunchOverrides(bool Mute, bool NoCarry, bool ProfileGiven)
{
    /// <summary>命令行什么都没给。</summary>
    public static LaunchOverrides None { get; } = new(false, false, false);
}

/// <summary>设置页一次刷新所需的全部显示数据（Godot 只摆放，不判断）。</summary>
/// <param name="SoundOn">音效开关此刻显示的状态（命令行 <c>--mute</c> 时恒为关）。</param>
/// <param name="SoundLocked">音效开关被命令行锁定（不可点）。</param>
/// <param name="SoundNote">音效一行说明（锁定原因或空串）。</param>
/// <param name="VolumePercent">音量百分比。</param>
/// <param name="Fullscreen">全屏。</param>
/// <param name="CarryOn">带入带出开关此刻显示的状态（命令行优先）。</param>
/// <param name="CarryLocked">带入带出开关被命令行锁定（不可点）。</param>
/// <param name="CarryNote">带入带出一行说明（生效时机或锁定原因）。</param>
/// <param name="ProfileLocation">档案位置（只读）。</param>
/// <param name="StorageNote">设置保存在哪里（或"只改内存"）。</param>
/// <param name="Version">版本号一行。</param>
/// <param name="Keys">按键一览。</param>
/// <param name="CommandLines">命令行用法。</param>
/// <param name="Vsync">垂直同步开关。</param>
/// <param name="WindowWidth">窗口宽预设（0 = 默认）。</param>
/// <param name="WindowHeight">窗口高预设（0 = 默认）。</param>
/// <param name="CameraSpeedPercent">镜头移动速度百分比。</param>
/// <param name="EdgePan">边缘推屏开关。</param>
/// <param name="LastChoiceSummary">上次新局偏好的可读摘要。</param>
/// <param name="ProfileDirectory">档案所在目录（无档案或自动化模式时为 <c>null</c>）。</param>
/// <param name="KeyRows">结构化键位列表。</param>
public sealed record SettingsView(
    bool SoundOn, bool SoundLocked, string SoundNote, int VolumePercent, bool Fullscreen,
    bool CarryOn, bool CarryLocked, string CarryNote, string ProfileLocation, string StorageNote, string Version,
    ImmutableArray<string> Keys, ImmutableArray<string> CommandLines,
    bool Vsync = true, int WindowWidth = 0, int WindowHeight = 0, int CameraSpeedPercent = GameSettings.DefaultCameraSpeedPercent,
    bool EdgePan = true, string LastChoiceSummary = "", string? ProfileDirectory = null, ImmutableArray<KeyHelpRow> KeyRows = default);

/// <summary>
/// 设置页的视图模型与"命令行 vs 保存值"的唯一判断（home-settings 裁决 8 / 9，零引擎依赖）。
/// 生效值：音效 = 未给 <c>--mute</c> 且设置开；带入带出 = 未给 <c>--no-carry</c> 且（给了 <c>--profile=</c> 或设置开）。保存值本身不被命令行改写。
/// </summary>
public static class SettingsPage
{
    /// <summary>本次运行是否发声。</summary>
    public static bool SoundEffective(GameSettings settings, LaunchOverrides launch)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(launch);
        return !launch.Mute && settings.SoundOn;
    }

    /// <summary>下一次开局是否带入带出（档案存取是否建立另看是否自动化模式，由入口决定）。</summary>
    public static bool CarryEffective(GameSettings settings, LaunchOverrides launch)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(launch);
        return !launch.NoCarry && (launch.ProfileGiven || settings.CarryOn);
    }

    /// <summary>
    /// 设置页的显示数据。<paramref name="storagePath"/> 为 <c>null</c> 表示本次运行不读写设置文件（无人值守 / 截图 / 自检 / 预览）；
    /// <paramref name="profilePath"/> 为 <c>null</c> 表示本次运行不读写档案。<paramref name="difficultyUsage"/> 是难度名称的用法串（由入口取 Core 的 <c>AiDifficultyNames.Usage</c>：
    /// 表现层不调用 <c>Siege.Core.Ai</c> 的任何成员，UI层不含规则计算Tests 守门）。
    /// </summary>
    public static SettingsView View(GameSettings settings, LaunchOverrides launch, string? storagePath, string? profilePath, string version, string difficultyUsage)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(launch);
        string carryNote = launch.NoCarry ? "命令行 --no-carry：本次运行关闭，设置里的值不变"
            : launch.ProfileGiven ? "命令行 --profile=：本次运行开启，设置里的值不变"
            : "从下一次点「开始」起生效";
        string lastChoice = settings.LastMode is { } lm && settings.LastPlayers is { } lp && settings.LastTier is { } lt && settings.LastDifficulty is { } ld
            ? $"{Labels.GameModeName(lm)} · {lp} 人 · {(lt == MapTier.Large ? "大图" : "小图")} · 难度 {Labels.Difficulty(ld)}"
            : "尚未记录（首次开局将沿用默认配置）";
        string? profileDir = string.IsNullOrEmpty(profilePath) ? null : Path.GetDirectoryName(profilePath);
        return new SettingsView(
            SoundEffective(settings, launch),
            launch.Mute,
            launch.Mute ? "命令行 --mute：本次运行不发声，设置里的值不变" : string.Empty,
            settings.VolumePercent,
            settings.Fullscreen,
            CarryEffective(settings, launch),
            launch.NoCarry || launch.ProfileGiven,
            carryNote,
            profilePath ?? "本次运行不读写档案（自动化 / 预览模式）",
            storagePath is null ? "自动化 / 预览模式：设置只改内存，不读写设置文件" : $"设置保存在 {storagePath}",
            $"版本 {version}",
            KeyHelp.Lines,
            CommandLines(difficultyUsage),
            settings.Vsync,
            settings.HasWindowSize ? settings.WindowWidth : 0,
            settings.HasWindowSize ? settings.WindowHeight : 0,
            settings.CameraSpeedPercent,
            settings.EdgePan,
            lastChoice,
            profileDir,
            KeyHelp.Rows);
    }

    /// <summary>命令行用法（原首页的两条提示移到这里，home-settings 裁决 4）。</summary>
    public static ImmutableArray<string> CommandLines(string difficultyUsage) =>
    [
        "--map=link:<种子>:<人数>[:l]　跳过首页，直接用这张图开局（标识含人数，:l 为大图）",
        $"--difficulty=<{difficultyUsage}>　预选 AI 难度",
        "--mute　本次运行不发声（优先于设置）",
        "--no-carry　本次运行关闭带入带出（优先于设置）",
        "--profile=<路径>　用指定档案并开启带入带出（优先于设置）",
    ];
}
