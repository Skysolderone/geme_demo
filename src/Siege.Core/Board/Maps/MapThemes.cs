using System.Collections.Immutable;

namespace Siege.Core.Board.Maps;

/// <summary>
/// 精选战场地图主题的只读元数据（uiux-redesign-v3）：唯一定义 5 张精选地貌图的标识、短码、中文名、特性短句与核心争夺点。
/// 地貌差异通过生成器的主题盐与表现层的地貌色板体现，不新增地表规则枚举。
/// </summary>
/// <param name="ThemeId">主题唯一标识（用于 <see cref="MapData.ThemeId"/> 与设置持久化）。</param>
/// <param name="Code">用于地图标识 <c>link:&lt;种子&gt;:&lt;人数&gt;:&lt;主题&gt;:&lt;规格&gt;</c> 的短码。</param>
/// <param name="DisplayName">面向玩家的中文图名。</param>
/// <param name="Trait">战略特性短句。</param>
/// <param name="ContestPoint">核心争夺点名称。</param>
public sealed record MapThemeInfo(
    string ThemeId,
    string Code,
    string DisplayName,
    string Trait,
    string ContestPoint);

/// <summary>
/// 五张精选战场地图主题的唯一注册表（uiux-redesign-v3）：供目录、标识解析、生成器混盐与选图界面共用，其他层不得另写一份主题清单。
/// </summary>
public static class MapThemes
{
    /// <summary>中央圣域标识（缺省主题；盐为 0，保证与改动前同种子同人数逐格一致）。</summary>
    public const string CentralSanctuaryId = "central_sanctuary";

    /// <summary>双河夹洲标识。</summary>
    public const string TwinRiversId = "twin_rivers";

    /// <summary>雪山隘口标识。</summary>
    public const string SnowyPassId = "snowy_pass";

    /// <summary>沙海绿洲标识。</summary>
    public const string DesertOasisId = "desert_oasis";

    /// <summary>熔火裂谷标识。</summary>
    public const string MoltenRiftId = "molten_rift";

    /// <summary>缺省地图主题标识。</summary>
    public const string DefaultThemeId = CentralSanctuaryId;

    /// <summary>中央圣域。</summary>
    public static MapThemeInfo CentralSanctuary { get; } = new(
        CentralSanctuaryId,
        "sanctuary",
        "中央圣域",
        "四角均衡 · 中央高地兵家必争",
        "中央高地 · 圣域");

    /// <summary>双河夹洲。</summary>
    public static MapThemeInfo TwinRivers { get; } = new(
        TwinRiversId,
        "rivers",
        "双河夹洲",
        "双河分割 · 桥头易守难攻",
        "江心高洲 · 渡口战堡");

    /// <summary>雪山隘口。</summary>
    public static MapThemeInfo SnowyPass { get; } = new(
        SnowyPassId,
        "snow",
        "雪山隘口",
        "雪峰夹道 · 隘口一夫当关",
        "寒峰隘关 · 烽火哨台");

    /// <summary>沙海绿洲。</summary>
    public static MapThemeInfo DesertOasis { get; } = new(
        DesertOasisId,
        "desert",
        "沙海绿洲",
        "大漠环沙 · 绿洲水源决胜",
        "月牙绿洲 · 圣泉神坛");

    /// <summary>熔火裂谷。</summary>
    public static MapThemeInfo MoltenRift { get; } = new(
        MoltenRiftId,
        "magma",
        "熔火裂谷",
        "熔岩横流 · 熔核祭坛必争",
        "熔核祭坛 · 裂谷隘口");

    /// <summary>全部 5 张精选主题（固定展示次序）。</summary>
    public static ImmutableArray<MapThemeInfo> All { get; } =
    [
        CentralSanctuary,
        TwinRivers,
        SnowyPass,
        DesertOasis,
        MoltenRift,
    ];

    /// <summary>全部合法短码的说明串（用于报错提示）。</summary>
    public static string LegalCodesSummary { get; } = string.Join("/", All.Select(t => t.Code));

    /// <summary>按 <see cref="MapThemeInfo.ThemeId"/> 查找（大小写不敏感、忽略首尾空白）；未找到返回 <c>null</c>。</summary>
    public static MapThemeInfo? FindById(string? themeId)
    {
        if (string.IsNullOrWhiteSpace(themeId))
        {
            return null;
        }

        string trimmed = themeId.Trim();
        foreach (MapThemeInfo theme in All)
        {
            if (theme.ThemeId.Equals(trimmed, StringComparison.OrdinalIgnoreCase))
            {
                return theme;
            }
        }

        return null;
    }

    /// <summary>按 <see cref="MapThemeInfo.Code"/> 查找（大小写不敏感、忽略首尾空白）；未找到返回 <c>null</c>。</summary>
    public static MapThemeInfo? FindByCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return null;
        }

        string trimmed = code.Trim();
        foreach (MapThemeInfo theme in All)
        {
            if (theme.Code.Equals(trimmed, StringComparison.OrdinalIgnoreCase))
            {
                return theme;
            }
        }

        return null;
    }

    /// <summary>校验并取得指定 <paramref name="themeId"/> 的元数据；未知值抛 <see cref="ArgumentOutOfRangeException"/>。</summary>
    public static MapThemeInfo RequireById(string? themeId) =>
        FindById(themeId) ?? throw new ArgumentOutOfRangeException(
            nameof(themeId),
            themeId,
            $"未知地图主题 \"{themeId}\"：合法取值为 {string.Join(" / ", All.Select(t => t.ThemeId))}。");

    /// <summary>校验并规范化主题标识（返回小写规范 <see cref="MapThemeInfo.ThemeId"/>）；未知值抛 <see cref="ArgumentOutOfRangeException"/>。</summary>
    public static string NormalizeId(string? themeId) => RequireById(themeId).ThemeId;

    /// <summary>
    /// 主题生成盐：中央圣域恒为 0（保证同种子同人数与改动前逐格一致）；其余四张图取互异的非零 64 位常量，
    /// 混入生成器四条随机子流的种子使五张图在同种子下呈现不同地貌布局。
    /// </summary>
    internal static ulong SeedSaltOf(string themeId) => RequireById(themeId).ThemeId switch
    {
        CentralSanctuaryId => 0UL,
        TwinRiversId => 0x2B94_5E71_A3C8_1D4FUL,
        SnowyPassId => 0x5F18_C2A9_7E34_6B0DUL,
        DesertOasisId => 0x8A73_1D6E_49F2_B5C1UL,
        MoltenRiftId => 0xC41D_9B27_5E83_F60AUL,
        _ => throw new ArgumentOutOfRangeException(nameof(themeId), themeId, "未知地图主题。"),
    };
}
