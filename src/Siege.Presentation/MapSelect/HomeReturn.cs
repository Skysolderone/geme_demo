using Siege.Core.Ai;
using Siege.Core.Board;
using Siege.Core.Board.Maps;

namespace Siege.Presentation.MapSelect;

/// <summary>
/// 回到首页 / 再来一局（home-settings 裁决 12，零引擎依赖）：图形版重载场景之前记下的"去处"，新场景读到后无视 <c>--map=</c> 进首页并按它预选。
/// </summary>
/// <param name="Choice">预选的玩法、人数、尺寸、难度（与离开的那一局相同）。</param>
/// <param name="MapSeed">离开的那一局的地图种子。</param>
/// <param name="FreshSeed">是否换新种子：回到首页沿用原种子（同一张图，可再换），再来一局换新种子。</param>
/// <param name="DirectStart">重载后直接开局（不停在首页）：只有小图的再来一局；大图要在缩略上选格，停在首页。</param>
/// <param name="SeatZone">离开那一局本机所在的出生座位编号（0 起）；未锁定或未记录时为 <c>null</c>。</param>
public sealed record HomeReturn(NewGameChoice Choice, ulong MapSeed, bool FreshSeed, bool DirectStart, int? SeatZone = null)
{
    /// <summary>回到首页（对局内菜单 / 结果框）：同一张图、同一选择，停在首页。</summary>
    public static HomeReturn Home(NewGameChoice choice, ulong mapSeed, int? seatZone = null) =>
        new(choice ?? throw new ArgumentNullException(nameof(choice)), mapSeed, FreshSeed: false, DirectStart: false, seatZone);

    /// <summary>再来一局（结果框）：同一选择、新种子，直接开局。</summary>
    public static HomeReturn Replay(NewGameChoice choice, ulong previousSeed, int? seatZone = null)
    {
        ArgumentNullException.ThrowIfNull(choice);
        return new HomeReturn(choice, previousSeed, FreshSeed: true, DirectStart: true, seatZone);
    }

    /// <summary>重载后首页用的地图种子：回到首页沿用原种子；再来一局取调用方注入的新种子（恰与上一局相同则顺延 1，保证真的换了；表现层不读时钟）。</summary>
    public ulong SeedFor(ulong freshSeed) =>
        !FreshSeed ? MapSeed : freshSeed == MapSeed ? unchecked(freshSeed + 1UL) : freshSeed;

    /// <summary>重载后的首页模型：按 <see cref="Choice"/> 预选、种子见 <see cref="SeedFor"/>，已接受（预览按它搭）。</summary>
    public MapSelectModel Open(ulong freshSeed) => new(SeedFor(freshSeed), Choice);

    /// <summary>
    /// 离开的那一局的选择：种子、人数、主题与战役规模从地图标识经链接图标识的唯一实现解析，玩法与难度由调用方给出。
    /// </summary>
    public static (NewGameChoice Choice, ulong MapSeed) FromMatch(string mapId, GameMode mode, AiDifficulty difficulty, MapTier? _ = null)
    {
        ParsedLinkMapId parsed = LinkMapId.ParseFull(mapId);
        return (new NewGameChoice(GameMode.Simul, parsed.Players, difficulty)
        {
            ThemeId = parsed.ThemeId,
            Scale = parsed.Scale,
        }, parsed.Seed);
    }
}
