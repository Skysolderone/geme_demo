using System.Globalization;

namespace Siege.Core.Board.Maps;

/// <summary>
/// <see cref="LinkMapId.ParseFull"/> 的完整解析结果：种子、人数、尺寸档、地图主题标识与战役规模。
/// </summary>
public sealed record ParsedLinkMapId(ulong Seed, int Players, MapTier Tier, string ThemeId, CampaignScale Scale);

/// <summary>
/// 链接档生成图的地图标识（board-link-mode D2；map-expand-25 D1 / 裁决 Q4；big-map D1；uiux-redesign-v3）：
/// <c>link:&lt;地图种子&gt;:&lt;人数&gt;</c>（中央圣域 + 2×2 缺省）或 <c>link:&lt;地图种子&gt;:&lt;人数&gt;:&lt;主题&gt;:&lt;规格&gt;</c>（如 <c>link:42:4:rivers:4x4</c>），
/// 也接受只带主题的四段写法 <c>link:42:4:snow</c>（= 2×2）与旧四段小图写法 <c>link:42:4:s</c>（= 中央圣域 + 2×2）；旧大图档 <c>:l</c> 继续报错。
/// 规范化规则：中央圣域 + 2×2 输出三段（与既有标识、存档、日志与黄金值逐字节一致）；其余输出五段（主题与规格都写全）。
/// 标识即地图初始状态的完整描述：凭它能重新生成同一张初始图。这里是解析与规范化的<b>唯一</b>实现。
/// </summary>
/// <remarks>
/// 旧的两段写法 <c>link:&lt;种子&gt;</c>（5 块紧贴布局时期）已作废：<see cref="Parse"/> 报错并给出新格式示例，旧存档 / 回放 / 日志不再能加载（裁决 Q4）。
/// 裸 <c>link</c>（"随机取一个种子"）不是完整标识，<see cref="Parse"/> 不接受——取种子只发生在入口的最外层（Core 不读时钟），
/// 入口用 <see cref="IsBareRequest"/> 识别它，取到种子、定下人数后用 <see cref="Format"/> 拼出完整标识再解析；入口取种子时先用 <see cref="FriendlySeed"/> 把时间戳折成短种子。
/// </remarks>
public static class LinkMapId
{
    /// <summary>标识前缀。</summary>
    public const string Prefix = "link";

    /// <summary>人数下限（含）。</summary>
    public const int MinPlayers = 2;

    /// <summary>人数上限（含）。</summary>
    public const int MaxPlayers = 4;

    private static readonly string FormatHelp =
        $"链接图标识的格式为 link:<地图种子>:<人数> 或 link:<地图种子>:<人数>:<主题>:<规格>：种子是十进制无符号 64 位整数，人数为 2–4，主题为 {MapThemes.LegalCodesSummary}，规格为 {CampaignScales.Compact2x2Code}/{CampaignScales.Large4x4Code}；例如 link:1:4、link:12345:2、link:42:4:rivers:4x4。（大图档 :l 已移除）";

    /// <summary>档位段的写法：小图 <c>s</c>、大图 <c>l</c>（big-map D1）。</summary>
    public const string SmallTierCode = "s";
    public const string LargeTierCode = "l";

    /// <summary>是否属于链接图标识一族（<c>link</c> 或以 <c>link:</c> 开头）。只看前缀，不保证能解析。</summary>
    public static bool IsLinkMap(string? mapId)
    {
        string id = mapId?.Trim() ?? string.Empty;
        return id == Prefix || id.StartsWith(Prefix + ":", StringComparison.Ordinal);
    }

    /// <summary>是否是裸 <c>link</c>：请求"随机取一个地图种子"，由入口最外层处理。</summary>
    public static bool IsBareRequest(string? mapId) => mapId?.Trim() == Prefix;

    /// <summary>规范化的小图标识 <c>link:&lt;种子&gt;:&lt;人数&gt;</c>（三段，中央圣域 + 2×2）。人数不在 2–4 抛 <see cref="ArgumentOutOfRangeException"/>。</summary>
    public static string Format(ulong mapSeed, int players) => Format(mapSeed, players, MapThemes.DefaultThemeId, CampaignScale.Compact2x2);

    /// <summary>
    /// 规范化标识（big-map D1）：小图输出三段 <c>link:&lt;种子&gt;:&lt;人数&gt;</c>（与引入档位之前逐字节相同）；大图档已移除并抛出异常。
    /// 人数不在 2–4、档位未定义抛 <see cref="ArgumentOutOfRangeException"/>。
    /// </summary>
    public static string Format(ulong mapSeed, int players, MapTier tier)
    {
        RequirePlayers(players);
        if (tier == MapTier.Large)
        {
            throw new ArgumentOutOfRangeException(nameof(tier), tier, "大图档（:l）已移除，现在统一为按人数自适应的紧凑浮空岛，请使用三段写法 link:<地图种子>:<人数>。");
        }

        if (tier != MapTier.Small)
        {
            throw new ArgumentOutOfRangeException(nameof(tier), tier, "链接图的档位已取消，只支持统一紧凑浮空岛。");
        }

        return Format(mapSeed, players, MapThemes.DefaultThemeId, CampaignScale.Compact2x2);
    }

    /// <summary>
    /// 规范化标识（uiux-redesign-v3）：中央圣域 + 2×2 输出三段 <c>link:&lt;种子&gt;:&lt;人数&gt;</c>（与旧标识逐字节一致）；
    /// 其余主题或 4×4 规格输出五段 <c>link:&lt;种子&gt;:&lt;人数&gt;:&lt;主题码&gt;:&lt;规格码&gt;</c>。
    /// 人数不在 2–4、主题未知或规格未定义抛 <see cref="ArgumentOutOfRangeException"/>。
    /// </summary>
    public static string Format(ulong mapSeed, int players, string themeId, CampaignScale scale)
    {
        RequirePlayers(players);
        MapThemeInfo theme = MapThemes.RequireById(themeId);
        string scaleCode = CampaignScales.Code(scale);
        string baseId = $"{Prefix}:{mapSeed.ToString(CultureInfo.InvariantCulture)}:{players.ToString(CultureInfo.InvariantCulture)}";
        return theme.ThemeId == MapThemes.DefaultThemeId && scale == CampaignScale.Compact2x2
            ? baseId
            : $"{baseId}:{theme.Code}:{scaleCode}";
    }

    /// <summary>档位段的写法（<see cref="SmallTierCode"/> / <see cref="LargeTierCode"/>）。</summary>
    public static string TierCode(MapTier tier) => tier switch
    {
        MapTier.Small => SmallTierCode,
        MapTier.Large => LargeTierCode,
        _ => throw new ArgumentOutOfRangeException(nameof(tier), tier, "链接图的档位只能是小图或大图。"),
    };

    /// <summary>人数不在 <see cref="MinPlayers"/>–<see cref="MaxPlayers"/> 即抛 <see cref="ArgumentOutOfRangeException"/>。</summary>
    internal static void RequirePlayers(int players)
    {
        if (players < MinPlayers || players > MaxPlayers)
        {
            throw new ArgumentOutOfRangeException(nameof(players), players, $"链接图的人数必须在 {MinPlayers}–{MaxPlayers} 之间。");
        }
    }

    /// <summary>
    /// 解析完整标识，返回地图种子、人数与档位（向后兼容三元组签名，内部转调 <see cref="ParseFull"/>）。
    /// </summary>
    public static (ulong Seed, int Players, MapTier Tier) Parse(string? mapId)
    {
        ParsedLinkMapId full = ParseFull(mapId);
        return (full.Seed, full.Players, full.Tier);
    }

    /// <summary>
    /// 解析完整标识，返回种子、人数、尺寸档、地图主题与战役规模（uiux-redesign-v3）：
    /// 三段 <c>link:&lt;种子&gt;:&lt;人数&gt;</c> = 中央圣域 + 2×2；旧四段 <c>:s</c> 同义；旧四段 <c>:l</c> 报错；
    /// 四段带主题码 <c>link:&lt;种子&gt;:&lt;人数&gt;:&lt;主题&gt;</c> = 该主题 + 2×2；五段 <c>link:&lt;种子&gt;:&lt;人数&gt;:&lt;主题&gt;:&lt;规格&gt;</c> 带完整主题与规格。
    /// 未知主题或规格段抛 <see cref="FormatException"/> 并说明合法取值。
    /// </summary>
    public static ParsedLinkMapId ParseFull(string? mapId)
    {
        string id = mapId?.Trim() ?? string.Empty;
        string[] parts = id.Split(':');
        if (parts[0] == Prefix && parts.Length == 2 && IsDigits(parts[1]))
        {
            throw new FormatException(
                $"链接图标识 \"{id}\" 是已作废的旧格式（只有地图种子，没有人数）：地图已改为按人数生成的浮空岛，旧标识不再能加载。"
                + $"请写成 {id}:<人数>，例如 {id}:4。{FormatHelp}");
        }

        if (parts[0] != Prefix || parts.Length is not (3 or 4 or 5))
        {
            throw new FormatException($"无法解析链接图标识 \"{id}\"。{FormatHelp}");
        }

        string themeId = MapThemes.DefaultThemeId;
        CampaignScale scale = CampaignScale.Compact2x2;
        if (parts.Length == 4)
        {
            string fourth = parts[3];
            if (fourth.Equals(SmallTierCode, StringComparison.OrdinalIgnoreCase))
            {
                themeId = MapThemes.DefaultThemeId;
                scale = CampaignScale.Compact2x2;
            }
            else if (fourth.Equals(LargeTierCode, StringComparison.OrdinalIgnoreCase))
            {
                throw new FormatException($"链接图标识 \"{id}\" 使用的大图档（:{LargeTierCode}）已移除，现在统一为按人数自适应的紧凑浮空岛，请使用三段写法 {Prefix}:{parts[1]}:{parts[2]} 或五段写法 {Prefix}:{parts[1]}:{parts[2]}:sanctuary:4x4。");
            }
            else if (MapThemes.FindByCode(fourth) is { } theme)
            {
                themeId = theme.ThemeId;
                scale = CampaignScale.Compact2x2;
            }
            else
            {
                throw new FormatException(
                    $"链接图标识 \"{id}\" 的第四段 \"{fourth}\" 无法识别：合法主题为 {MapThemes.LegalCodesSummary}（兼容旧小图后缀 s）。{FormatHelp}");
            }
        }
        else if (parts.Length == 5)
        {
            if (MapThemes.FindByCode(parts[3]) is not { } theme)
            {
                throw new FormatException(
                    $"链接图标识 \"{id}\" 的主题段 \"{parts[3]}\" 无法识别：合法主题为 {MapThemes.LegalCodesSummary}。{FormatHelp}");
            }

            if (!CampaignScales.TryParseCode(parts[4], out scale))
            {
                throw new FormatException(
                    $"链接图标识 \"{id}\" 的规格段 \"{parts[4]}\" 无法识别：合法规格为 {CampaignScales.Compact2x2Code}/{CampaignScales.Large4x4Code}。{FormatHelp}");
            }

            themeId = theme.ThemeId;
        }

        if (!IsDigits(parts[1]) || !ulong.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out ulong seed))
        {
            throw new FormatException($"链接图标识 \"{id}\" 的地图种子 \"{parts[1]}\" 不是十进制无符号 64 位整数。{FormatHelp}");
        }

        if (!IsDigits(parts[2]) || !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int players)
            || players < MinPlayers || players > MaxPlayers)
        {
            throw new FormatException($"链接图标识 \"{id}\" 的人数 \"{parts[2]}\" 不在 {MinPlayers}–{MaxPlayers} 之间。{FormatHelp}");
        }

        return new ParsedLinkMapId(seed, players, MapTier.Small, themeId, scale);
    }

    /// <summary>把任一合法写法规范化（去空白、去前导零；中央圣域 + 2×2 回到三段，其余输出五段）。</summary>
    public static string Normalize(string? mapId)
    {
        ParsedLinkMapId full = ParseFull(mapId);
        return Format(full.Seed, full.Players, full.ThemeId, full.Scale);
    }

    /// <summary><see cref="FriendlySeed"/> 的取值上界（不含）：九位十进制数以内，便于读写与口头交流。</summary>
    public const ulong FriendlySeedLimit = 1_000_000_000UL;

    /// <summary>
    /// 把一个原始计数（入口取的时间戳）折成便于人读写的地图种子：乘大奇数、异或移位两轮后取九位以内的十进制数。
    /// 纯函数——时间戳由入口最外层取（Core 不读时钟）；三个入口"随机取一个地图种子"都经这里折一次，
    /// 相邻两次取到的种子不挨着，也不和对局种子长得几乎一样。
    /// retire-legacy-maps 2.1：自已删除的 <c>GeneratedMapId.FriendlySeed</c>（边疆档生成图标识）原样迁入，输出逐位相同。
    /// </summary>
    public static ulong FriendlySeed(ulong raw)
    {
        ulong z = unchecked(raw * 0x9E3779B97F4A7C15UL);
        z ^= z >> 32;
        z = unchecked(z * 0xD6E8FEB86659FD93UL);
        z ^= z >> 32;
        return z % FriendlySeedLimit;
    }

    private static bool IsDigits(string text) => text.Length > 0 && text.All(char.IsAsciiDigit);
}
