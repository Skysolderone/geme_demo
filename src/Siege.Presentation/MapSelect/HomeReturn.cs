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
public sealed record HomeReturn(NewGameChoice Choice, ulong MapSeed, bool FreshSeed, bool DirectStart)
{
    /// <summary>回到首页（对局内菜单 / 结果框）：同一张图、同一选择，停在首页。</summary>
    public static HomeReturn Home(NewGameChoice choice, ulong mapSeed) => new(choice ?? throw new ArgumentNullException(nameof(choice)), mapSeed, FreshSeed: false, DirectStart: false);

    /// <summary>再来一局（结果框）：同一选择、新种子；小图直接开局，大图回首页保留选择（要重新在缩略上选格）。</summary>
    public static HomeReturn Replay(NewGameChoice choice, ulong previousSeed)
    {
        ArgumentNullException.ThrowIfNull(choice);
        return new HomeReturn(choice, previousSeed, FreshSeed: true, DirectStart: choice.PlayTier == MapTier.Small);
    }

    /// <summary>重载后首页用的地图种子：回到首页沿用原种子；再来一局取调用方注入的新种子（恰与上一局相同则顺延 1，保证真的换了；表现层不读时钟）。</summary>
    public ulong SeedFor(ulong freshSeed) =>
        !FreshSeed ? MapSeed : freshSeed == MapSeed ? unchecked(freshSeed + 1UL) : freshSeed;

    /// <summary>重载后的首页模型：按 <see cref="Choice"/> 预选、种子见 <see cref="SeedFor"/>，已接受（预览按它搭）。</summary>
    public MapSelectModel Open(ulong freshSeed) => new(SeedFor(freshSeed), Choice);

    /// <summary>
    /// 离开的那一局的选择：种子、人数、尺寸从地图标识经链接图标识的唯一实现解析，玩法与难度由调用方给出。
    /// 新玩法下 <see cref="NewGameChoice.Tier"/> 取 <paramref name="classicTier"/>（从首页开的局即点「开始」时经典那一侧的尺寸），没有就取缺省；经典即标识里的尺寸。
    /// 不是链接图标识时抛 <see cref="FormatException"/>（图形版只有链接图）。
    /// </summary>
    public static (NewGameChoice Choice, ulong MapSeed) FromMatch(string mapId, GameMode mode, AiDifficulty difficulty, MapTier? classicTier)
    {
        (ulong seed, int players, MapTier tier) = LinkMapId.Parse(mapId);
        MapTier remembered = mode == GameMode.Simul ? classicTier ?? MapSelectModel.DefaultTier : tier;
        return (new NewGameChoice(mode, players, remembered, difficulty), seed);
    }
}
