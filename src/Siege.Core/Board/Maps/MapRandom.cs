using Siege.Core.Determinism;

namespace Siege.Core.Board.Maps;

/// <summary>
/// 地图随机源（map-generator D2）：一条只由地图种子决定的整数随机序列。
/// 与对局随机共用同一份 PRNG 实现（SplitMix64 展开 + <see cref="RandomStream"/> 的 xoshiro256**），但<b>不是</b>对局种子的子流——
/// 生成器拿不到对局种子，对局流程拿不到地图种子。
/// </summary>
internal static class MapRandom
{
    internal static RandomStream ForLinkLayout(ulong mapSeed, int players) => ForLinkLayout(mapSeed, players, MapTier.Small);

    internal static RandomStream ForLinkLayout(ulong mapSeed, int players, MapTier tier) => Create("map-link", mapSeed, players, tier, LinkLayoutDomain);

    internal static RandomStream ForLinkSurfaces(ulong mapSeed, int players) => ForLinkSurfaces(mapSeed, players, MapTier.Small);

    internal static RandomStream ForLinkSurfaces(ulong mapSeed, int players, MapTier tier) => Create("map-link-surfaces", mapSeed, players, tier, LinkSurfacesDomain);

    internal static RandomStream ForLinkCoast(ulong mapSeed, int players) => ForLinkCoast(mapSeed, players, MapTier.Small);

    internal static RandomStream ForLinkCoast(ulong mapSeed, int players, MapTier tier) => Create("map-link-coast", mapSeed, players, tier, LinkCoastDomain);

    internal static RandomStream ForLinkLandscape(ulong mapSeed, int players) => ForLinkLandscape(mapSeed, players, MapTier.Small);

    internal static RandomStream ForLinkLandscape(ulong mapSeed, int players, MapTier tier) => Create("map-link-landscape", mapSeed, players, tier, LinkLandscapeDomain);

    private static RandomStream Create(string name, ulong mapSeed, int players, MapTier tier, ulong domain)
    {
        if (tier == MapTier.Large)
        {
            throw new ArgumentOutOfRangeException(nameof(tier), tier, "大图档已移除。");
        }

        ulong side = SplitMix64.Mix(SplitMix64.Mix(mapSeed ^ LinkDomain) ^ SplitMix64.Mix((ulong)players ^ PlayersDomain));
        ulong root = side ^ SplitMix64.Mix(domain);
        ulong s0 = SplitMix64.Next(ref root);
        ulong s1 = SplitMix64.Next(ref root);
        ulong s2 = SplitMix64.Next(ref root);
        ulong s3 = SplitMix64.Next(ref root);
        return new RandomStream(name, s0, s1, s2, s3);
    }

    private const ulong LinkDomain = 0x17E3_B9A4_6C2D_F581UL;
    private const ulong LinkLayoutDomain = 0x8C4F_2A97_D5E6_031BUL;
    private const ulong LinkSurfacesDomain = 0x3B6D_E1F0_92A7_C458UL;
    private const ulong LinkCoastDomain = 0x6D91_4C2E_A7B3_58F0UL;
    private const ulong LinkLandscapeDomain = 0x7E25_A813_C64B_9D0EUL;
    private const ulong PlayersDomain = 0x5A1C_7E93_B04D_26F7UL;
}
