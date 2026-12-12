using System.Collections.Immutable;
using Siege.Core.Board;
using Siege.Core.Determinism;
using Siege.Core.Recruit;
using Siege.Core.Scoring;

namespace Siege.Core.Match;

/// <summary>对局选项。</summary>
public sealed record MatchOptions
{
    /// <summary>联网模式的默认插旗时限（设计文档 §4.1）。</summary>
    public static readonly TimeSpan DefaultFlagTimeLimit = TimeSpan.FromSeconds(15);

    /// <summary>默认选项：15 秒插旗时限。</summary>
    public static readonly MatchOptions Default = new();

    /// <summary>单机 / AI 路径：插旗时限为立即，批量跑局不被插旗阶段阻塞（裁决记录 1）。</summary>
    public static readonly MatchOptions Immediate = new() { FlagTimeLimit = TimeSpan.Zero };

    /// <summary>插旗时限。<see cref="TimeSpan.Zero"/> 表示立即：宿主无需等待即可锁定。规则内核不持有计时器，到时由宿主调用 <see cref="FlagPlanting.LockAll"/>。</summary>
    public TimeSpan FlagTimeLimit { get; init; } = DefaultFlagTimeLimit;

    // retire-legacy-rules：对局模式（原 Mode，board-link-mode 实现裁决 B1）删除——对局只有链接规则一套，建局恒要求链接图、恰 4 人。

    // restore-go-core-rules 裁决 #4 / #7 / #15：旧的"固定总轮数终局"、碾压起始大回合、落后者征募补偿开关三项配置整体删除。
    // 终局只剩「只剩一名参赛玩家 / 最后战场结算」两类（见 EndReason），对局 MUST NOT 以固定轮数作为正常终局，也 MUST NOT 因势力领先幅度提前结束。
    // 批量跑局的防死循环截断属 Siege.Sim 的技术设施，不是对局配置，MUST NOT 回到这里。
    // cycle-stop 裁决 C2 / C3 / D4：另有一道"大回合上限"安全网（RoundCap）——不是终局条件，而是战场结算判定链的第 (c) 条：到达上限时按势力强制结算，
    // 终局原因仍是"最后战场结算"。只在无人收尾（整轮 Pass / 填满都到不了）时生效，正常对局 SHOULD 在到达前收尾。

    /// <summary>大回合上限安全网缺省值（cycle-stop 裁决 D4 / compact-map-redesign D4：统一为 100）。</summary>
    public const int DefaultRoundCap = 100;

    /// <summary>统一返回 <see cref="DefaultRoundCap"/>（100）。</summary>
    public static int DefaultRoundCapFor(MapTier _) => DefaultRoundCap;

    /// <summary>
    /// 大回合上限安全网（cycle-stop D2，match-setup「大回合上限配置」；整数 ≥ 0，0 = 不启用）：第 R 大回合结束时若 R ≥ 上限、战场未结算且在局 ≥ 2，
    /// 按 battlefield「战场结算」同一判定链强制结算，原因记"上限"（<see cref="SettlementReason.RoundCap"/>）。
    /// 属于对局配置：开局固定、始终公开，入存档、日志首部与批次配置；负数建局报错；恢复缺该字段的旧存档按 <see cref="DefaultRoundCap"/>
    /// 回填（<see cref="MatchFlow.RoundCapBackfilled"/> 留痕——安全网默认开启，与 open-map 之前决赛倒计时 K 按 0 的做法相反）。
    /// big-map D6：<c>null</c>（缺省）= 建局时按地图档位取 <see cref="DefaultRoundCapFor"/>（小图 100、大图 60），显式给值优先；<see cref="MatchFlow.RoundCap"/> 给出解析后的值，
    /// 存档 / 日志 / 批次配置里存的仍是解析后的整数。不随难度自动变化。
    /// </summary>
    public int? RoundCap { get; init; }

    /// <summary>标准局的匠人征募权重初值（artisan-terrain-edit 裁决 T-1 / R-2：10，待扫档校准）。</summary>
    public const int DefaultArtisanWeight = RecruitWeights.DefaultArtisanWeight;

    /// <summary>
    /// 匠人的征募权重（artisan-terrain-edit R-2；非负整数，0 = 匠人不进池）。其余五种类型的基础权重固定，不随它变化。
    /// 属于对局配置：开局固定、公开、入存档；对局进行中不可改。
    /// </summary>
    public int ArtisanWeight { get; init; } = DefaultArtisanWeight;

    // retire-legacy-maps 3.1（裁决 L1）：原型插旗的冒险概率（FlagRisk / DefaultFlagRisk，flag-contest）整体删除——
    // 原型路径恒为盲选（PrototypeZoneAssignment.AssignBlind），不看已插的旗。

    /// <summary>
    /// 对局内容集（more-pieces-relics D8，match-setup「对局内容集」）：v1 = 原六种棋子 + 原六类信物，v2 = 十 + 十。新局缺省 v2（<see cref="ContentSets.Default"/>）。
    /// 属于对局配置：开局固定、始终公开，入存档、日志首部与批次配置；恢复缺该字段的旧存档按 v1（<see cref="MatchFlow.ContentSetBackfilled"/> 留痕）。
    /// </summary>
    public ContentSet ContentSet { get; init; } = ContentSets.Default;

    /// <summary>本局计分规则；新局默认采用阵型阶数。</summary>
    public ScoringVersion ScoringVersion { get; init; } = ScoringVersions.Default;

    /// <summary>
    /// 带入带出开关（carry-in-out，match-setup「带入带出配置」）：是否对本局进行带出结算。缺省关闭。
    /// 属于对局配置：开局固定、始终公开，入存档；恢复缺该字段的旧存档按关闭（<see cref="MatchFlow.CarryInOutBackfilled"/> 留痕）。
    /// </summary>
    public bool CarryInOut { get; init; }

    /// <summary>
    /// 各玩家的带入清单（relic-redesign R14 / R15，D5：每人至多 5 件、其中至多 2 件保险；缺省全员不带入）。关闭时 MUST 为空，空清单不列出。
    /// 清单是私有信息（R22）：挂出之前只有本人可见，不进任何公开视图；存档与跑局日志记录它（二者不是对局内的公开信息）。
    /// 关闭时，或开启但全员不带入时，对局与引入带入之前逐步相同。
    /// </summary>
    public ImmutableSortedDictionary<PlayerId, PieceRelics.RelicLoadout> CarryIns { get; init; } = ImmutableSortedDictionary<PlayerId, PieceRelics.RelicLoadout>.Empty;
}

/// <summary>
/// 插旗阶段的公开视图：只有是否已锁定，<b>没有</b>任何旗数与身份字段——盲选下旗帜互不可见，公开视图 MUST NOT 暴露任何旗数（match-setup「匿名同时插旗」）；
/// 本座位能看到的只有自己的那面旗，见 <see cref="FlagPlanting.ViewFor"/>。retire-legacy-rules：旧模式的每区旗数（<c>FlagCountByZone</c>）随旧模式删除。
/// </summary>
public sealed record FlagPublicView(bool IsLocked);

/// <summary>
/// 某一座位在插旗阶段看到的旗帜（board-link-mode 实现裁决 B2，match-setup「匿名同时插旗」）：出生棋盘数、本座位自己选的那块（未选为 <c>null</c>；
/// 锁定后为改派后的座位）；全部锁定后另含"与自己同一块棋盘的玩家"（含本人，升序），锁定前为空。MUST NOT 含任何其他棋盘上的旗与旗数。
/// seat-gap-25 E4 起座位互斥，锁定后这一项只有本人（测试夹具经调试入口直接写入同座位的局面除外）。
/// </summary>
public sealed record SeatFlagView(PlayerId Seat, int ZoneCount, int? OwnZone, bool IsLocked, ImmutableArray<PlayerId> SameBoard);

/// <summary>
/// 盲选插旗（设计文档 §4.1，board-link-mode 实现裁决 B2，match-setup「匿名同时插旗」）：选中即锁定、旗帜互不可见、公开视图不含旗数；
/// 身份只在锁定后进入对局状态。插旗时仍允许选别人已选的座位（盲选不泄露信息），锁定时座位互斥（seat-gap-25 E4）；时限可配置，单机与 AI 路径配置为立即。
/// </summary>
public sealed class FlagPlanting
{
    private readonly SortedDictionary<PlayerId, int> _flags = [];
    private readonly List<PlayerId> _plantOrder = [];
    private readonly ImmutableArray<PlayerId> _players;
    private readonly GameSeed _seed;

    internal FlagPlanting(MapData map, ImmutableArray<PlayerId> players, TimeSpan timeLimit, GameSeed seed = default)
    {
        Map = map;
        _players = players;
        TimeLimit = timeLimit;
        _seed = seed;
    }

    public MapData Map { get; }
    public TimeSpan TimeLimit { get; }
    public bool IsImmediate => TimeLimit == TimeSpan.Zero;
    public bool IsLocked { get; private set; }
    public int ZoneCount => Map.BirthZones.Length;

    public FlagPublicView PublicView() => new(IsLocked);

    public void Plant(PlayerId player, int zone)
    {
        RequireCanPlant(player);
        if (zone < 0 || zone >= ZoneCount)
        {
            throw new ArgumentOutOfRangeException(nameof(zone), zone, $"出生区编号须在 0..{ZoneCount - 1}。");
        }

        if (_flags.TryGetValue(player, out int locked))
        {
            throw new SiegeRuleException($"盲选插旗选中即锁定：玩家 {player} 已锁定出生棋盘 {BirthZoneLabel.Of(locked)}，不能改选 {BirthZoneLabel.Of(zone)}。");
        }

        _flags[player] = zone;
        _plantOrder.Add(player);
    }

    private void RequireCanPlant(PlayerId player)
    {
        if (IsLocked)
        {
            throw new SiegeRuleException("插旗已锁定，不能再更换位置。");
        }

        if (!_players.Contains(player))
        {
            throw new SiegeRuleException($"玩家 {player} 不在本局名单中。");
        }
    }

    public SeatFlagView ViewFor(PlayerId seat)
    {
        if (!_players.Contains(seat))
        {
            throw new SiegeRuleException($"玩家 {seat} 不在本局名单中。");
        }

        int? own = FlagOf(seat);
        ImmutableArray<PlayerId> same = IsLocked && own is { } zone
            ? [.. _flags.Where(kv => kv.Value == zone).Select(kv => kv.Key)]
            : [];
        return new SeatFlagView(seat, ZoneCount, own, IsLocked, same);
    }

    public int? FlagOf(PlayerId player) => _flags.TryGetValue(player, out int zone) ? zone : null;

    public ImmutableSortedDictionary<PlayerId, int> LockAll()
    {
        if (IsLocked)
        {
            throw new SiegeRuleException("插旗已锁定。");
        }

        ImmutableArray<int> seats = PrototypeZoneAssignment.BlindPicks(_seed, _players, ZoneCount, [.. _plantOrder.Select(p => (p, _flags[p]))]);
        for (int i = 0; i < _players.Length; i++)
        {
            _flags[_players[i]] = seats[i];
        }

        IsLocked = true;
        return _flags.ToImmutableSortedDictionary();
    }

    public ImmutableSortedDictionary<PlayerId, int> PlantSequentially(IEnumerable<(PlayerId Player, int Zone)> choices)
    {
        ArgumentNullException.ThrowIfNull(choices);
        foreach ((PlayerId player, int zone) in choices)
        {
            Plant(player, zone);
        }

        return LockAll();
    }

    internal void RestoreLocked(IEnumerable<KeyValuePair<PlayerId, int>> flags)
    {
        foreach ((PlayerId player, int zone) in flags)
        {
            _flags[player] = zone;
        }

        IsLocked = true;
    }
}
