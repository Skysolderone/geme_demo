using System.IO;
using System.Text;
using Godot;
using Siege.Presentation.Settings;

namespace Siege.Godot;

/// <summary>
/// 设置文件存取（home-settings 裁决 9）：<c>user://settings.cfg</c>，与档案 profile.json 分开；格式与容错全在 <see cref="SettingsText"/>，这里只读写文本。
/// 只在有人值守的正常运行里由主场景创建；无人值守 / 截图 / 自检 / 预览不创建，于是不读不写（主场景持 <c>null</c>）。
/// </summary>
/// <remarks>写入先写同目录 <c>.tmp</c> 再覆盖原文件；内容与上次写出的相同时不写。读写失败只打一行，不打断游戏（设置回到缺省 / 本次不保存）。</remarks>
public sealed class SettingsStore
{
    /// <summary>设置文件的 Godot 路径。</summary>
    public const string UserPath = "user://settings.cfg";

    private string? _written;

    /// <param name="filePath">设置文件的操作系统路径（由 <see cref="UserPath"/> 换算）。</param>
    public SettingsStore(string filePath)
    {
        FilePath = filePath;
    }

    /// <summary>设置文件的操作系统路径。</summary>
    public string FilePath { get; }

    /// <summary><see cref="UserPath"/> 换算成的操作系统路径（只换算，不读写）。</summary>
    public static string GlobalPath() => ProjectSettings.GlobalizePath(UserPath);

    /// <summary>读取：文件不存在即缺省值；坏行由 <see cref="SettingsText.Parse"/> 容错。</summary>
    public GameSettings Load()
    {
        try
        {
            string? text = File.Exists(FilePath) ? File.ReadAllText(FilePath, Encoding.UTF8) : null;
            _written = text;
            return SettingsText.Parse(text);
        }
        catch (System.Exception ex) when (ex is IOException or System.UnauthorizedAccessException or System.Security.SecurityException)
        {
            GD.PrintErr($"[settings] 读不了设置文件 {FilePath}：{ex.Message}；本次用缺省设置。");
            return GameSettings.Default;
        }
    }

    /// <summary>保存（内容没变不写）。</summary>
    public void Save(GameSettings settings)
    {
        string text = SettingsText.Serialize(settings);
        if (text == _written)
        {
            return;
        }

        try
        {
            string? directory = Path.GetDirectoryName(Path.GetFullPath(FilePath));
            if (directory is not null)
            {
                Directory.CreateDirectory(directory);
            }

            string temporary = FilePath + ".tmp";
            File.WriteAllText(temporary, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(temporary, FilePath, overwrite: true);
            _written = text;
        }
        catch (System.Exception ex) when (ex is IOException or System.UnauthorizedAccessException or System.Security.SecurityException)
        {
            GD.PrintErr($"[settings] 写不了设置文件 {FilePath}：{ex.Message}；本次设置只在内存里生效。");
        }
    }
}
