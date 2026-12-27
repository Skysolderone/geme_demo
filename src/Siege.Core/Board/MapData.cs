using System.Collections.Immutable;

namespace Siege.Core.Board;

/// <summary>
/// 地图静态数据。地形、障碍与出生区由地图固定，MUST NOT 参与对局随机；地图上没有静态信物格
/// （relic-redesign D4：信物改由对局中途按对局种子刷新，见 <c>PieceRelics.RelicSpawner</c>）。
/// relic-sites 裁决 6 起大图另带<b>信物遗址</b>清单（<see cref="RelicSites"/>：固定的格 + 档位，不是信物本身）——信物仍由对局中途刷新，只是大图上只落在空着的遗址格。
/// </summary>
/// <remarks>规格：openspec/changes/add-board-core/specs/map-definition；地形字段见 openspec/changes/terrain-model/specs/terrain</remarks>
public sealed record MapData
{
    /// <summary>地图标识，写入对局日志。</summary>
    public required string Id { get; init; }

    /// <summary>外接宽度（列数）。</summary>
    public required int Width { get; init; }

    /// <summary>外接高度（行数）。</summary>
    public required int Height { get; init; }

    /// <summary>该地图的人数（链接档即标识 <c>link:&lt;种子&gt;:&lt;人数&gt;</c> 的人数段，对局人数须恰等于它）。链接档出生区（出生座位）数 MUST 恰等于它（seat-gap-25 S2：每名玩家一个出生座位，其余平台是不可出生的中立平台）。</summary>
    public required int MaxPlayers { get; init; }

    /// <summary>
    /// 规格档，缺省 <see cref="MapProfile.Link"/>（retire-legacy-maps 4.1：原缺省标准档随旧档删除）。只供 <see cref="MapValidator"/> 选预算表与校验处理方式，
    /// 对局规则不读它（frontier-map D1）。
    /// </summary>
    public MapProfile Profile { get; init; } = MapProfile.Link;

    /// <summary>
    /// 尺寸档（big-map D1），缺省 <see cref="MapTier.Small"/>（三段标识的浮空岛），由生成器写入。校验器按它选预算行，插旗与对局时长缺省按它分流；
    /// 气、提子、覆盖、势力等规则内核不读它。小图的地图导出文件不写出它。
    /// </summary>
    public MapTier Tier { get; init; } = MapTier.Small;

    /// <summary>
    /// 精选战场地图主题标识（uiux-redesign-v3），缺省 <see cref="Maps.MapThemes.DefaultThemeId"/>（中央圣域）。
    /// 仅用于地貌布局区分与表现层主题色板，规则内核不读它。
    /// </summary>
    public string ThemeId { get; init; } = Maps.MapThemes.DefaultThemeId;

    /// <summary>
    /// 战役分区列数（东西向，uiux-redesign-v3），缺省 2（2×2 紧凑战役）；4×4 大型战役为 4。
    /// 仅用于表现层分区标识与海图叠层，不改变逻辑格网，规则内核不读它。
    /// </summary>
    public int SectorCols { get; init; } = 2;

    /// <summary>
    /// 战役分区行数（南北向，uiux-redesign-v3），缺省 2（2×2 紧凑战役）；4×4 大型战役为 4。
    /// 仅用于表现层分区标识与海图叠层，不改变逻辑格网，规则内核不读它。
    /// </summary>
    public int SectorRows { get; init; } = 2;

    /// <summary>障碍格：虚空（不可落子、不可通行）。terrain-bonus 段 B 起岩石是可落子的地表（<see cref="Surface"/> 的岩石），不再写进这里；地图文件的地表行在障碍格写虚空码 V（<see cref="MapFile.VoidCode"/>）。</summary>
    public required ImmutableHashSet<Coord> Obstacles { get; init; }

    /// <summary>
    /// 地形：每格高度 / 地表、预置桥与栅栏边。缺省为全平地（h=0、草地、无桥无栅），
    /// 因此旧地图与既有测试不必显式给出。桥在深水上、栅栏在相邻格间由 <see cref="Board.TerrainData"/> 构造期校验。
    /// </summary>
    public TerrainData TerrainData { get; init; } = TerrainData.Flat;

    /// <summary>出生区，下标即出生区编号。</summary>
    public required ImmutableArray<ImmutableHashSet<Coord>> BirthZones { get; init; }

    /// <summary>
    /// 棋盘清单（board-map D2），缺省为空（旧地图与既有测试不必显式给出）。出生棋盘与出生区一一对应、次序一致；链接档另有公共棋盘（中立平台，seat-gap-25 E2），排在出生棋盘之后。
    /// 只用于静态校验与呈现，对局规则不读它；标准档与边疆档地图的清单必须为空。
    /// </summary>
    public ImmutableArray<BoardPlate> Boards { get; init; } = [];

    /// <summary>
    /// 信物遗址清单（relic-sites 裁决 6 / 7），缺省为空。大图由生成器用独立子流 <c>map-link-relic-sites</c> 写入稀有 1 + 普通 3 处（large-60；两两切比雪夫距离 ≥ 10，只在可落子格、不贴岸线与障碍）；
    /// 小图 MUST 为空（导出文件不写该段，逐字节不变）。消费方：大图信物刷新 / 掉落只落空着的遗址格（<c>PieceRelics.RelicSpawner</c>）、旗心与任一遗址 ≥ 7（<c>Match.FlagRules</c>）、
    /// 校验器查数量 / 档位 / 距离 / 位置；气、提子、覆盖、势力与 AI 不读它（裁决 11）。落座图经 <c>with</c> 原样保留。
    /// </summary>
    public ImmutableArray<RelicSite> RelicSites { get; init; } = [];

    /// <summary>
    /// 地图版本号：恒为 0（open-map 裁决 O3：地图在对局中不再变化；对局中增长的路径已随拼接规则删除）。
    /// 不参与任何规则计算，只供存档、日志与校验核对。
    /// </summary>
    public int MapVersion { get; init; }

    /// <summary>设计师显式标注的主要咽喉格。不做自动识别——自动识别的错误会静默污染距离均衡校验。</summary>
    public required ImmutableHashSet<Coord> ChokePoints { get; init; }

    /// <summary>中央入口。</summary>
    public required Coord CentralEntrance { get; init; }

    /// <summary>出生区距离均衡容差，默认 1。仅作地图数据记录与往返，校验器不再检查（retire-legacy-rules L18）。</summary>
    public int DistanceTolerance { get; init; } = 1;

    /// <summary>放宽距离容差的理由。仅作记录，校验器不再要求必填（retire-legacy-rules L18）。</summary>
    public string? ToleranceRelaxReason { get; init; }

    /// <summary>形成两眼所需的最小格数，默认 8（保守取值）。</summary>
    public int MinTwoEyeArea { get; init; } = 8;

    /// <summary>必死口袋校验的显式豁免格。</summary>
    public ImmutableHashSet<Coord> PocketExemptions { get; init; } = ImmutableHashSet<Coord>.Empty;

    /// <summary>每条豁免的理由，按豁免格记录。</summary>
    public ImmutableDictionary<Coord, string> PocketExemptionReasons { get; init; }
        = ImmutableDictionary<Coord, string>.Empty;

    /// <summary>该格是否在棋盘范围内。</summary>
    public bool Contains(Coord c) => c.X >= 0 && c.X < Width && c.Y >= 0 && c.Y < Height;

    /// <summary>该格高度（0/1/2），缺省 0。</summary>
    public int HeightAt(Coord c) => TerrainData.HeightAt(c);

    /// <summary>该格地表，缺省草地。</summary>
    public Surface SurfaceAt(Coord c) => TerrainData.SurfaceAt(c);

    /// <summary>该格是否架有预置桥。</summary>
    public bool HasBridge(Coord c) => TerrainData.HasBridge(c);

    /// <summary>两格之间是否有栅栏（不分方向）。</summary>
    public bool HasFence(Coord a, Coord b) => TerrainData.HasFence(a, b);

    /// <summary>该格是否可落子：在盘内、非障碍（虚空）。terrain-bonus 裁决 1 起未架桥深水与岩石地表都可落子。</summary>
    public bool IsPlayable(Coord c) => Contains(c) && !Obstacles.Contains(c);

    /// <summary>
    /// 该格是否是陆地：可落子且不是未架桥深水（即 terrain-bonus 之前的"可落子"口径）。地图生成、地图校验、插旗与信物遗址按它取格，
    /// 使深水可落之后既有地图与旗位逐格不变（terrain-bonus 实现决策 I7）；对局规则（气、覆盖、落子）MUST NOT 读它。
    /// </summary>
    public bool IsLand(Coord c) => IsPlayable(c) && !TerrainData.IsUnbridgedDeepWater(c);

    /// <summary>
    /// 该格的可落子性。越界与障碍为 <see cref="Terrain.Obstacle"/>（共享"不可落子、不可控制、不计分、封堵"的语义）；terrain-bonus 起未架桥深水可落子，为 <see cref="Terrain.Playable"/>；
    /// 要区分岩石与深水读 <see cref="SurfaceAt"/>。
    /// </summary>
    public Terrain TerrainAt(Coord c) => IsPlayable(c) ? Terrain.Playable : Terrain.Obstacle;

    /// <summary>该格所属出生区编号；不属于任何出生区时为 <c>null</c>。</summary>
    public int? BirthZoneOf(Coord c)
    {
        for (int i = 0; i < BirthZones.Length; i++)
        {
            if (BirthZones[i].Contains(c))
            {
                return i;
            }
        }

        return null;
    }

    /// <summary>
    /// 棋盘清单里的出生棋盘，按清单次序；第 z 项即出生棋盘 z（与出生区 z 一一对应、次序一致）。
    /// 需要"整块棋盘"的使用者（插旗占位、锁定后的可见范围、取景、拾取）读它，不读 <see cref="BirthZones"/>——
    /// 链接档的出生区是出生棋盘的核心区，不等于整块棋盘（link-map-terrain D1）。
    /// </summary>
    public IEnumerable<BoardPlate> BirthBoards() => Boards.Where(b => b.Kind == BoardPlateKind.Birth);

    /// <summary>出生棋盘 <paramref name="zone"/>（<see cref="BirthBoards"/> 的第 <paramref name="zone"/> 项）；清单里没有这一块即抛 <see cref="ArgumentOutOfRangeException"/>。</summary>
    public BoardPlate BirthBoard(int zone)
    {
        int index = 0;
        foreach (BoardPlate plate in BirthBoards())
        {
            if (index++ == zone)
            {
                return plate;
            }
        }

        throw new ArgumentOutOfRangeException(nameof(zone), zone, $"地图 {Id} 的棋盘清单里没有出生棋盘 {BirthZoneLabel.Of(zone)}（共 {index} 块）。");
    }

    /// <summary>外接矩形含该格的出生棋盘编号；不在任何出生棋盘内为 <c>null</c>。</summary>
    public int? BirthBoardAt(Coord c)
    {
        int index = 0;
        foreach (BoardPlate plate in BirthBoards())
        {
            if (plate.Contains(c))
            {
                return index;
            }

            index++;
        }

        return null;
    }

    /// <summary>按确定性顺序（先行后列，自下而上）枚举全部格子。</summary>
    public IEnumerable<Coord> AllCoords()
    {
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                yield return new Coord(x, y);
            }
        }
    }

    /// <summary>可落子格总数（不含障碍，含深水与桥格）。</summary>
    public int PlayableCount => AllCoords().Count(IsPlayable);

    /// <summary>陆地格总数（<see cref="IsLand"/>：不含障碍与未架桥的深水，含桥格）。地图校验的可落子预算按它计。</summary>
    public int LandCount => AllCoords().Count(IsLand);
}
