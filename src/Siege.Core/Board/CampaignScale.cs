using System.Globalization;

namespace Siege.Core.Board;

/// <summary>
/// 战役规模（uiux-redesign-v3）：表示地图的战术分区划分与对局时长口径，不改变紧凑浮空岛的底层逻辑格网。
/// 规则内核（气、提子、覆盖、势力、活形）不读取本枚举。
/// </summary>
public enum CampaignScale
{
    /// <summary>2×2 紧凑战役：4 大分区（1–4），标准局缺省回合口径（快速局 15 回合）。</summary>
    Compact2x2 = 0,

    /// <summary>4×4 大型战役：16 分区（A1–D4），2–4 人大地图长局（回合上限 30）。</summary>
    Large4x4 = 1,
}

/// <summary>
/// <see cref="CampaignScale"/> 的唯一元数据与分区标签辅助：列数、行数、标识码（<c>2x2</c> / <c>4x4</c>）与分区坐标名。
/// </summary>
public static class CampaignScales
{
    /// <summary>2×2 规格在地图标识与设置中的规范码。</summary>
    public const string Compact2x2Code = "2x2";

    /// <summary>4×4 规格在地图标识与设置中的规范码。</summary>
    public const string Large4x4Code = "4x4";

    /// <summary>某规格的分区列数（东西向）：2×2 为 2，4×4 为 4。</summary>
    public static int SectorCols(CampaignScale scale) => scale switch
    {
        CampaignScale.Compact2x2 => 2,
        CampaignScale.Large4x4 => 4,
        _ => throw new ArgumentOutOfRangeException(nameof(scale), scale, "未知战役规模。"),
    };

    /// <summary>某规格的分区行数（南北向）：2×2 为 2，4×4 为 4。</summary>
    public static int SectorRows(CampaignScale scale) => scale switch
    {
        CampaignScale.Compact2x2 => 2,
        CampaignScale.Large4x4 => 4,
        _ => throw new ArgumentOutOfRangeException(nameof(scale), scale, "未知战役规模。"),
    };

    /// <summary>某规格在地图标识与设置中的规范码（<c>2x2</c> / <c>4x4</c>）。</summary>
    public static string Code(CampaignScale scale) => scale switch
    {
        CampaignScale.Compact2x2 => Compact2x2Code,
        CampaignScale.Large4x4 => Large4x4Code,
        _ => throw new ArgumentOutOfRangeException(nameof(scale), scale, "未知战役规模。"),
    };

    /// <summary>按规范码（不区分大小写）解析战役规模。</summary>
    public static bool TryParseCode(string? code, out CampaignScale scale)
    {
        string trimmed = code?.Trim() ?? string.Empty;
        if (trimmed.Equals(Compact2x2Code, StringComparison.OrdinalIgnoreCase))
        {
            scale = CampaignScale.Compact2x2;
            return true;
        }

        if (trimmed.Equals(Large4x4Code, StringComparison.OrdinalIgnoreCase))
        {
            scale = CampaignScale.Large4x4;
            return true;
        }

        scale = CampaignScale.Compact2x2;
        return false;
    }

    /// <summary>
    /// 分区标签：
    /// <list type="bullet">
    /// <item>2×2：左下=1、右下=2、左上=3、右上=4（<paramref name="col"/> 自西向东 0–1，<paramref name="rowFromBottom"/> 自南向北 0–1）。</item>
    /// <item>4×4：左上=A1、右上=A4、左下=D1、右下=D4（字母行自北向南 A–D，数字列自西向东 1–4）。</item>
    /// </list>
    /// </summary>
    public static string SectorLabel(CampaignScale scale, int col, int rowFromBottom)
    {
        int cols = SectorCols(scale);
        int rows = SectorRows(scale);
        if (col < 0 || col >= cols)
        {
            throw new ArgumentOutOfRangeException(nameof(col), col, $"分区列下标须在 0–{cols - 1} 之间。");
        }

        if (rowFromBottom < 0 || rowFromBottom >= rows)
        {
            throw new ArgumentOutOfRangeException(nameof(rowFromBottom), rowFromBottom, $"分区行下标须在 0–{rows - 1} 之间。");
        }

        if (scale == CampaignScale.Compact2x2)
        {
            return ((rowFromBottom * cols) + col + 1).ToString(CultureInfo.InvariantCulture);
        }

        char rowLetter = (char)('A' + (rows - 1 - rowFromBottom));
        return string.Concat(rowLetter, (col + 1).ToString(CultureInfo.InvariantCulture));
    }
}
