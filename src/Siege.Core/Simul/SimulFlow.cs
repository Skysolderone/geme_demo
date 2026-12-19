using System.Collections.Immutable;
using System.Numerics;
using Siege.Core.Batch;
using Siege.Core.Board;
using Siege.Core.Board.Maps;
using Siege.Core.Determinism;
using Siege.Core.Match;
using Siege.Core.PieceRelics;
using Siege.Core.Recruit;
using Siege.Core.Scoring;

namespace Siege.Core.Simul;

/// <summary>
/// 新玩法（同时决策 + 同格冲突 + 全灭不判负 + 占满终局，simul-a）的<b>唯一</b>阶段机：插旗 → 进行中（准备 / 结算）→ 已结束。
/// 与现有轮流决策的 <see cref="MatchFlow"/> 并列，复用方式只有调用（盘面、提子判定、活形、势力、名次、插旗、手牌账本），不改它们的任何现有路径。
/// </summary>
/// <remarks>
/// <para>一回合（design J2）：回合开始固定结算顺位、记下 S0、按顺位逐人开准备并一次预抽征召候选（K5）→ 全员各自准备并提交 →
/// <see cref="ResolveRound"/>：揭晓、扣牌、同格冲突（d6 子流 <see cref="SimulRules.DiceStream"/>）、整批落下与改造、按顺位围杀、孤立自绝、活形锁定与势力、终局判定 → 下一回合。</para>
/// <para>没有任何淘汰：全灭的玩家照常参赛；认输者单位留在场上、排名固定末位。只支持链接小图（K4），不做存档续局。</para>
/// <para>信物（simul-b / simul-c）：地图信物与开局直接入槽的带入件（<see cref="SimulOptions.CarryIn"/>，没有来源格、不会失地）。信物另存在 <see cref="SimulRelicLedger"/>（来源格 → 信物、每人的列表与插槽），
/// <b>不写进</b>正式盘面的信物层（J1），计分读不带信物的盘面。回合开始落位 / 预告、定顺位时应用军旗、预抽候选时读望台；准备阶段按当前配置读号令；
/// 冲突时读锁定配置里的战鼓；围杀之后、算势力之前统一处理失去与取得。对局结束时建立清算阶段（<see cref="Endgame"/>，simul-c J3 / J4）。</para>
/// <para>规格：openspec/specs/simultaneous-round。</para>
/// </remarks>
public sealed class SimulFlow
{
    private readonly bool _validated;
    private readonly bool _suppressRelics;
    private readonly ImmutableArray<PlayerId> _players;
    private readonly RandomStream _setup;
    private readonly RandomStream _dice;
    private readonly Dictionary<PlayerId, Seat> _seats = [];
    private readonly List<SimulRoundReport> _reports = [];
    private ImmutableArray<PlayerId> _order = [];
    private readonly SimulRelicLedger _relics;
    private GameBoard _s0;
    private LifeShapeReport _s0Life;
    private SimulFieldMap _s0Field;
    private SimulOrderFormation? _formation;
    private ImmutableArray<SimulMapRelic> _landedThisRound = [];
    private RelicForecast? _forecastThisRound;
    private ImmutableArray<SimulRelicChange> _startChanges = [];
    private ImmutableHashSet<int> _readAtStart = [];

    private SimulFlow(MapData map, GameBoard board, GameSeed seed, ImmutableArray<PlayerId> players, SimulOptions options, bool validated, bool suppressRelics = false)
    {
        _validated = validated;
        _suppressRelics = suppressRelics;
        Board = board;
        Seed = seed;
        Options = options;
        _players = players;
        Hands = new HandLedger(players, seed, SimulUnitCatalog.SamplingPoolOrder, SimulUnitCatalog.SamplingTable(), SimulUnitCatalog.InitialHand);
        Scoreboard = new PowerScoreboard();
        Flags = new FlagPlanting(map, players, TimeSpan.Zero, seed);
        _setup = seed.Stream(GameSeed.Setup);
        _dice = seed.Stream(SimulRules.DiceStream);
        foreach (PlayerId p in players)
        {
            _seats.Add(p, new Seat());
        }

        _relics = new SimulRelicLedger(players);
        foreach ((PlayerId p, RelicLoadout loadout) in options.CarryIn)
        {
            ImmutableArray<int?>? explicitSlots = options.CarrySlots.TryGetValue(p, out ImmutableArray<int?> specified) ? specified : null;
            _relics.Carry(p, loadout, explicitSlots);
        }

        _s0 = board.Clone();
        _s0Life = LifeShapeReport.Analyze(_s0);
        _s0Field = SimulFieldMap.Compute(_s0);
        Field = _s0Field;
        Debug = new SimulDebugAccess(this);
    }

    // ---------- 构造 ----------

    /// <summary>建一局新玩法：地图经静态校验；接受链接小图与链接大图，对局人数恰等于地图人数（2–4）。创建后处于插旗阶段。</summary>
    public static SimulFlow Create(MapData map, GameSeed seed, IEnumerable<PlayerId> players, SimulOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(map);
        return Build(map, GameBoard.Load(map), seed, players, options ?? SimulOptions.Default, validated: true);
    }

    /// <summary>
    /// 创建教学沙盘（新手引导）对局：地图走正常 <see cref="GameBoard.Load"/> 静态校验，
    /// 随后固定座位、初始手牌、预置棋子、起始回合与固定盲盒候选，不消费 <c>flag-pick</c>/<c>setup</c>/<c>recruit</c> 随机且不暴露调试接缝。
    /// </summary>
    public static SimulFlow CreateTutorial(MapData map, SimulTutorialSetup setup)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(setup);
        if (setup.StartRound < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(setup), setup.StartRound, "教学沙盘起始回合须 >= 1。");
        }

        if (setup.Seats.IsDefaultOrEmpty || setup.Seats.Length < LinkMapId.MinPlayers || setup.Seats.Length > LinkMapId.MaxPlayers)
        {
            throw new ArgumentException($"教学沙盘人数须在 {LinkMapId.MinPlayers}–{LinkMapId.MaxPlayers} 之间。", nameof(setup));
        }

        if (setup.Seats.Length != map.MaxPlayers)
        {
            throw new ArgumentException($"地图 {map.Id} 是 {map.MaxPlayers} 人局，教学座位配置为 {setup.Seats.Length} 人。", nameof(setup));
        }

        PlayerId[] seatPlayers = [.. setup.Seats.Select(s => s.Player)];
        if (seatPlayers.Distinct().Count() != seatPlayers.Length)
        {
            throw new ArgumentException("教学沙盘座位玩家重复。", nameof(setup));
        }

        if (setup.StartOrder.IsDefaultOrEmpty
            || setup.StartOrder.Length != seatPlayers.Length
            || setup.StartOrder.Distinct().Count() != seatPlayers.Length
            || !setup.StartOrder.All(p => seatPlayers.Contains(p)))
        {
            throw new ArgumentException("教学沙盘起始顺位须恰含全部座位玩家且不重复。", nameof(setup));
        }

        SimulFlow flow = Build(
            map,
            GameBoard.Load(map),
            new GameSeed(setup.Seed),
            seatPlayers,
            SimulOptions.Default,
            validated: true,
            suppressRelics: setup.SuppressRelics);

        flow.Flags.RestoreLocked(setup.Seats.Select(s => KeyValuePair.Create(s.Player, s.Zone)));
        foreach ((PlayerId player, int zone) in setup.Seats)
        {
            flow.Require(player).BirthZone = zone;
        }

        for (int i = 0; i < setup.StartOrder.Length; i++)
        {
            flow.Require(setup.StartOrder[i]).SeedRank = i;
        }

        if (!setup.InitialHands.IsDefaultOrEmpty)
        {
            foreach (SimulTutorialHand hand in setup.InitialHands)
            {
                flow.Require(hand.Player);
                flow.Hands.SeedHand(hand.Player, hand.Entries);
            }
        }

        if (!setup.InitialStones.IsDefaultOrEmpty)
        {
            foreach (SimulTutorialStone stone in setup.InitialStones)
            {
                flow.Require(stone.Owner);
                if (!SimulUnitCodec.IsValidCarrier(stone.Type))
                {
                    throw new ArgumentException($"教学预置棋子类型 {stone.Type} 不属于新玩法 8 种专属单位。", nameof(setup));
                }

                if (!flow.Board.Map.IsPlayable(stone.Coord))
                {
                    throw new ArgumentException($"教学预置格 {stone.Coord.ToNotation()} 不可落子。", nameof(setup));
                }

                flow.Board.Place(stone.Coord, stone.Owner, stone.Type);
            }
        }

        flow.Phase = SimulPhase.InProgress;
        flow.Round = setup.StartRound - 1;
        flow.Recalculate();
        flow.StartRound(setup.StartOrder);

        if (!setup.RecruitOffers.IsDefaultOrEmpty)
        {
            foreach (SimulTutorialRecruitOffer offer in setup.RecruitOffers)
            {
                flow.Require(offer.Player);
                flow.Hands.SetPredrawnCandidates(offer.Player, offer.Candidates);
            }
        }

        return flow;
    }

    /// <summary>测试专用：跳过地图校验（建局约束照常）。</summary>
    internal static SimulFlow CreateUnvalidated(MapData map, GameSeed seed, IEnumerable<PlayerId> players, SimulOptions? options = null) =>
        Build(map, GameBoard.LoadUnvalidated(map), seed, players, options ?? SimulOptions.Default, validated: false);

    private static SimulFlow Build(MapData map, GameBoard board, GameSeed seed, IEnumerable<PlayerId> players, SimulOptions options, bool validated, bool suppressRelics = false)
    {
        ArgumentNullException.ThrowIfNull(players);
        ImmutableArray<PlayerId> list = [.. players.Order()];
        if (list.Distinct().Count() != list.Length)
        {
            throw new ArgumentException("玩家重复。", nameof(players));
        }

        if (list.Length < LinkMapId.MinPlayers || list.Length > LinkMapId.MaxPlayers)
        {
            throw new ArgumentException($"新玩法只支持 {LinkMapId.MinPlayers}–{LinkMapId.MaxPlayers} 人局，实际 {list.Length} 人。", nameof(players));
        }

        if (!LinkMapId.IsLinkMap(map.Id))
        {
            throw new ArgumentException($"新玩法只能配链接图（link:<地图种子>:<人数>），地图 {map.Id} 不是。", nameof(map));
        }

        if (list.Length != map.MaxPlayers)
        {
            throw new ArgumentException($"链接图 {map.Id} 是 {map.MaxPlayers} 人局，实际 {list.Length} 人。", nameof(players));
        }

        RecruitWeights.RequireValidArtisanWeight(options.ArtisanWeight);
        ContentSets.RequireValid(options.ContentSet);
        foreach ((PlayerId p, RelicLoadout loadout) in options.CarryIn)
        {
            if (!list.Contains(p))
            {
                throw new ArgumentException($"带入清单里的玩家 {p} 不在本局名单中。", nameof(options));
            }

            if (loadout.ShapeRefusal() is { } refusal)
            {
                throw new ArgumentException($"{p} 的带入清单不合规：{refusal}。", nameof(options));
            }
        }

        foreach ((PlayerId p, ImmutableArray<int?> slots) in options.CarrySlots)
        {
            if (!options.CarryIn.TryGetValue(p, out RelicLoadout? loadout))
            {
                throw new ArgumentException($"指定了 {p} 的带入槽位，但未提供带入清单。", nameof(options));
            }

            SimulCarry.ValidateSlots(loadout, slots);
        }

        ScoringVersions.RequireValid(options.ScoringVersion);
        options = options with { RoundCap = options.RoundCap ?? MatchOptions.DefaultRoundCapFor(map.Tier) };
        if (options.RoundCap < 0)
        {
            throw new ArgumentException($"大回合上限须为非负整数（0 = 不启用），实际为 {options.RoundCap}。", nameof(options));
        }

        return new SimulFlow(map, board, seed, list, options, validated, suppressRelics);
    }

    // ---------- 组成部分与状态 ----------

    /// <summary>正式盘面（权威）。界面与 AI 请读 <see cref="PublicView"/>。</summary>
    public GameBoard Board { get; }

    /// <summary>当前地图（地形可被改造，直接读盘面那一份）。</summary>
    public MapData Map => Board.Map;

    public GameSeed Seed { get; }

    /// <summary>对局配置；<see cref="SimulOptions.RoundCap"/> 建局时已解析成整数。</summary>
    public SimulOptions Options { get; }

    /// <summary>大回合上限（0 = 不启用）。</summary>
    public int RoundCap => Options.RoundCap ?? MatchOptions.DefaultRoundCap;

    /// <summary>
    /// 手牌账本（征召与手牌两段账，沿用现有实现）。<c>internal</c>：玩家只经 <see cref="SimulPrep"/> 操作手牌——
    /// 直接拿账本的 <see cref="HandLedger.AccessFor"/> 会绕过提交锁定，并以现有的"打开面板时才抽"改写预抽好的候选（K5）。
    /// </summary>
    internal HandLedger Hands { get; }

    /// <summary>势力榜（现有实现，按对局计分版本全量重算；新玩法的修正见 <see cref="Power"/>）。</summary>
    public PowerScoreboard Scoreboard { get; }

    /// <summary>插旗（沿用现有实现）。</summary>
    public FlagPlanting Flags { get; }

    /// <summary>测试专用接缝。</summary>
    internal SimulDebugAccess Debug { get; }

    public SimulPhase Phase { get; private set; } = SimulPhase.FlagPlanting;

    public SimulStage Stage { get; private set; } = SimulStage.Prep;

    /// <summary>当前回合（大回合）序号，从 1 起；插旗阶段为 0。</summary>
    public int Round { get; private set; }

    /// <summary>全部玩家，按编号升序。</summary>
    public ImmutableArray<PlayerId> Players => _players;

    /// <summary>本回合的结算顺位（只含参赛中玩家）。</summary>
    public ImmutableArray<PlayerId> Order => _order;

    /// <summary>回合开始盘面 S0 的副本（本回合的校验与战力只读它）。</summary>
    public GameBoard RoundStartBoard => _s0.Clone();

    /// <summary>最近一次的新玩法势力；插旗阶段为 <c>null</c>。</summary>
    public SimulPowerSnapshot? Power { get; private set; }

    /// <summary>当前正式盘面的动态地图场域层。</summary>
    public SimulFieldMap Field { get; private set; }

    /// <summary>回合开始时刻的动态地图场域层（同格冲突仅读它）。</summary>
    public SimulFieldMap RoundStartField => _s0Field;

    /// <summary>已结算回合的报告，按回合先后。</summary>
    public IReadOnlyList<SimulRoundReport> Reports => _reports;

    public SimulResult? Result { get; private set; }

    /// <summary>终局清算阶段（simul-c J3 / J4）：对局结束时建立，各方经 <see cref="SimulEndgameSession.Submit"/> 交选择；对局未结束为 <c>null</c>。</summary>
    public SimulEndgameSession? Endgame { get; private set; }

    /// <summary><see cref="SimulRules.DiceStream"/> 子流已消费的次数（确定性守门用）。</summary>
    public long DiceConsumed => _dice.Consumed;

    /// <summary>名册：每名玩家的参赛状态（参赛中 / 已认输）。</summary>
    public IReadOnlyDictionary<PlayerId, PlayerStatus> Roster => _seats.ToImmutableSortedDictionary(kv => kv.Key, kv => kv.Value.Status);

    /// <summary>参赛中（未认输）的玩家，按编号升序。</summary>
    public ImmutableArray<PlayerId> ActivePlayers => [.. _players.Where(p => _seats[p].Status == PlayerStatus.Active)];

    public PlayerStatus StatusOf(PlayerId player) => Require(player).Status;

    /// <summary>锁定的出生区（出生座位）编号；未锁定为 <c>null</c>。</summary>
    public int? BirthZoneOf(PlayerId player) => Require(player).BirthZone;

    /// <summary>某玩家本回合是否已提交。</summary>
    public bool IsSubmitted(PlayerId player) => Require(player).Submitted;

    /// <summary>全部参赛中玩家都已提交（认输者不计）。</summary>
    public bool AllSubmitted => Phase == SimulPhase.InProgress && ActivePlayers.All(p => _seats[p].Submitted);

    // ---------- 插旗 ----------

    /// <summary>原型插旗：<paramref name="manual"/> 是人工指定的那一名玩家及其出生座位，其余玩家经 <see cref="PrototypeZoneAssignment.AssignBlind"/> 盲选（flag-pick 子流），随后锁定并开始第 1 回合。</summary>
    public ImmutableArray<(PlayerId Player, int Zone)> PlantPrototype((PlayerId Player, int Zone)? manual = null)
    {
        RequirePhase(SimulPhase.FlagPlanting);
        ImmutableArray<(PlayerId Player, int Zone)> choices = PrototypeZoneAssignment.AssignBlind(Board.BaseMap, Seed, _players, manual);
        PlantSequentially(choices);
        return choices;
    }

    /// <summary>依次插旗并锁定，开始第 1 回合。</summary>
    public void PlantSequentially(IEnumerable<(PlayerId Player, int Zone)> choices)
    {
        RequirePhase(SimulPhase.FlagPlanting);
        Flags.PlantSequentially(choices);
        LockFlags();
    }

    /// <summary>锁定插旗结果并开始第 1 回合：首回合顺位与种子兜底顺序均由 <c>setup</c> 子流洗出（与现有 <see cref="MatchFlow.LockFlags"/> 同一做法）。</summary>
    public void LockFlags()
    {
        RequirePhase(SimulPhase.FlagPlanting);
        ImmutableSortedDictionary<PlayerId, int> zones = Flags.IsLocked
            ? _players.ToImmutableSortedDictionary(p => p, p => Flags.FlagOf(p)!.Value)
            : Flags.LockAll();
        foreach ((PlayerId player, int zone) in zones)
        {
            Require(player).BirthZone = zone;
        }

        _order = Shuffle(_players);
        ImmutableArray<PlayerId> tiebreak = Shuffle(_players);
        for (int i = 0; i < tiebreak.Length; i++)
        {
            Require(tiebreak[i]).SeedRank = i;
        }

        Phase = SimulPhase.InProgress;
        Recalculate();
        StartRound(_order);
    }

    // ---------- 准备 ----------

    /// <summary>某名参赛玩家本回合的私有准备句柄（整理手牌、征召、暂放、预检、提交、撤回）。只交给该玩家的控制者。</summary>
    public SimulPrep PrepFor(PlayerId player)
    {
        RequirePhase(SimulPhase.InProgress);
        Seat seat = Require(player);
        if (seat.Status != PlayerStatus.Active)
        {
            throw new SiegeRuleException($"玩家 {player} 已认输，没有准备阶段。");
        }

        return new SimulPrep(this, player);
    }

    internal Seat SeatOf(PlayerId player) => Require(player);

    /// <summary>按 S0 与本人此刻的暂放、手牌校验（J2-3）。</summary>
    internal SimulBatchCheck Check(PlayerId player)
    {
        RequirePrep(player);
        Seat seat = _seats[player];
        HandPrivateView hand = Hands.PrivateViewOf(player);
        Dictionary<PieceType, int> stock = hand.Entries.ToDictionary(kv => kv.Key, kv => kv.Value.Total);
        return SimulRules.Validate(_s0, _s0Life, player, seat.BirthZone!.Value, Round, stock, seat.Staged, DeployLimitOf(player));
    }

    /// <summary>
    /// 暂放前置拦截（界面点格用）：把 <paramref name="candidate"/> 追加到本人当前暂放后按 <see cref="SimulRules.Validate"/> 校验，
    /// 只看因这一枚新增而违反的几条——超部署上限、该类手牌不够、该格本身不可部署（不在图上 / 活形内部 / 不在范围 / 已有单位 / 已有暂放）、
    /// 与本人已暂放的落点同岛相邻。返回第一条原因；可以暂放时为 <c>null</c>。不改任何状态；提交时仍按 <see cref="Check"/> 全量校验。
    /// </summary>
    internal SimulBatchIssue? StageRejection(PlayerId player, Placement candidate)
    {
        RequirePrep(player);
        Seat seat = _seats[player];
        HandPrivateView hand = Hands.PrivateViewOf(player);
        Dictionary<PieceType, int> stock = hand.Entries.ToDictionary(kv => kv.Key, kv => kv.Value.Total);
        List<Placement> next = [.. seat.Staged, candidate];
        int limit = DeployLimitOf(player);
        SimulBatchCheck check = SimulRules.Validate(_s0, _s0Life, player, seat.BirthZone!.Value, Round, stock, next, limit);
        Coord cell = candidate.Coord;
        SimulBatchIssue? atCell = check.Issues.FirstOrDefault(i => i.Cell == cell && i.Kind is
            SimulRejectKind.OutOfRange or SimulRejectKind.Locked or SimulRejectKind.Occupied or SimulRejectKind.DuplicateCell or SimulRejectKind.Crowded);
        if (atCell is not null)
        {
            return atCell;
        }

        if (next.Count > limit)
        {
            return new SimulBatchIssue(SimulRejectKind.OverLimit, null, $"本回合最多部署 {limit} 个单位，已经暂放了 {seat.Staged.Count} 个。");
        }

        int have = stock.TryGetValue(candidate.Type, out int n) ? n : 0;
        if (next.Count(p => p.Type == candidate.Type) > have)
        {
            return new SimulBatchIssue(SimulRejectKind.OverStock, null, $"手牌里{BatchFailure.DisplayName(candidate.Type)}只有 {have} 个，都已暂放。");
        }

        return null;
    }

    /// <summary>
    /// 本人此刻的部署上限：<see cref="SimulRules.DeployLimit"/> + 生效号令件数 × <see cref="SimulRelicRules.UncalibratedCommandDeploy"/>（J3：准备阶段按当前配置校验，提交时锁定）。
    /// </summary>
    public int DeployLimitOf(PlayerId player)
    {
        Require(player);
        return SimulRules.DeployLimit + (_relics.EffectiveCount(player, RelicKind.Command, Round) * SimulRelicRules.UncalibratedCommandDeploy);
    }

    // ---------- 信物配置（J4；本人提交后不能改，见 SimulPrep）----------

    internal ImmutableArray<SimulRelicChange> EquipRelic(PlayerId player, int relicId, int slot)
    {
        RequirePrep(player);
        return _relics.Equip(player, relicId, slot, Round);
    }

    internal ImmutableArray<SimulRelicChange> UnequipRelic(PlayerId player, int slot)
    {
        RequirePrep(player);
        return _relics.Unequip(player, slot, Round);
    }

    internal ImmutableArray<SimulRelicChange> SwapRelicSlots(PlayerId player, int a, int b)
    {
        RequirePrep(player);
        return _relics.Swap(player, a, b, Round);
    }

    /// <summary>某玩家此刻的信物配置（公开，v0.1 §6.2）。</summary>
    public SimulLoadoutView LoadoutOf(PlayerId player)
    {
        Require(player);
        return _relics.LoadoutView(player, Round, _readAtStart);
    }

    /// <summary>信物的公开视图：地图上的信物、全员配置、待落位的预告、本回合的顺位形成过程。</summary>
    public SimulRelicsView Relics() => new(_relics.OnMap(), _relics.Loadouts(Round, _readAtStart), _relics.Pending, _formation);

    /// <summary>本回合开始时实际读到的望台与军旗编号（B3 E7：区分"生效但本回合不起作用"）。</summary>
    public ImmutableHashSet<int> RelicsReadAtRoundStart => _readAtStart;

    /// <summary>本回合开始时为该玩家读到的生效望台件数（展示数 / 选取数的加成只按它算，L5；回合中途换入的不计）。</summary>
    public int RoundStartWatchtowersOf(PlayerId player) => Require(player).RoundStartWatchtowers;

    /// <summary>本人此刻可部署的格（单枚口径，见 <see cref="SimulRules.DeployableCells"/>）。</summary>
    internal ImmutableArray<Coord> DeployableCells(PlayerId player)
    {
        RequirePrep(player);
        return SimulRules.DeployableCells(_s0, _s0Life, player, _seats[player].BirthZone!.Value, Round);
    }

    internal void RequirePrep(PlayerId player)
    {
        RequirePhase(SimulPhase.InProgress);
        if (Stage != SimulStage.Prep)
        {
            throw new SiegeRuleException("本回合正在结算，不能操作准备阶段。");
        }

        if (Require(player).Status != PlayerStatus.Active)
        {
            throw new SiegeRuleException($"玩家 {player} 已认输。");
        }
    }

    // ---------- 认输 ----------

    /// <summary>
    /// 认输（Q11）：任意时刻都可以。本回合未揭晓的暂放直接作废、不扣牌（手牌账本按现有弃赛语义结束本小回合）；单位留在场上，可以被围杀；
    /// 不再有顺位、不再征召；终局排名固定末位。认输后参赛中玩家不超过 1 人即直接终局。
    /// </summary>
    public void Resign(PlayerId player)
    {
        RequirePhase(SimulPhase.InProgress);
        Seat seat = Require(player);
        if (seat.Status != PlayerStatus.Active)
        {
            throw new SiegeRuleException($"玩家 {player} 已认输，不能重复认输。");
        }

        seat.PowerAtResign = Power?.Of(player).Total ?? BigInteger.Zero;
        seat.RankAtResign = Power?.RankOf(player) ?? 1;
        seat.ResignedInRound = Round;
        seat.SafeAtResign = _relics.SafeSlotIds(player);
        Hands.Resign(player);
        seat.Status = PlayerStatus.Resigned;
        seat.Staged.Clear();
        seat.Submitted = false;
        _order = [.. _order.Where(p => p != player)];
        Recalculate();

        if (ActivePlayers.Length <= 1)
        {
            foreach (PlayerId p in ActivePlayers)
            {
                CloseHandTurn(p, deployed: null);
            }

            Finish(SimulEndReason.LastPlayerStanding);
        }
    }

    // ---------- 结算 ----------

    /// <summary>
    /// 全员提交后统一揭晓并结算本回合（J2 第 4–10 步），返回本回合报告；未终局即开始下一回合（新顺位、新 S0、新一轮准备）。
    /// </summary>
    public SimulRoundReport ResolveRound()
    {
        RequirePhase(SimulPhase.InProgress);
        if (Stage != SimulStage.Prep)
        {
            throw new SiegeRuleException("本回合已在结算。");
        }

        ImmutableArray<PlayerId> pending = [.. ActivePlayers.Where(p => !_seats[p].Submitted)];
        if (!pending.IsEmpty)
        {
            throw new SiegeRuleException($"还有玩家未提交：{string.Join("、", pending)}。");
        }

        Stage = SimulStage.Resolving;
        ImmutableArray<PlayerId> order = _order;
        SimulFieldMap fieldBefore = _s0Field;
        SimulOrderFormation? currentFormation = _formation;
        ImmutableArray<SimulMapRelic> currentLanded = _landedThisRound;
        RelicForecast? currentForecast = _forecastThisRound;
        ImmutableArray<SimulRelicChange> currentStartChanges = _startChanges;
        SimulPowerSnapshot prevPower = Power!;
        ImmutableArray<PlayerId> prevRanking = RankPlayers(prevPower, order);
        Dictionary<Coord, PlayerId> prevLocked = prevPower.Players
            .SelectMany(p => p.LockedCells.Select(c => (c, p.Player)))
            .ToDictionary(x => x.c, x => x.Player);

        // 全员提交（统一揭晓）起信物配置锁定到本回合结算完成（Q01）：结算期间没有任何换装入口；记下锁定时的配置供报告与日志。
        ImmutableArray<SimulLoadoutView> locked = _relics.Loadouts(Round, _readAtStart);

        // 4. 揭晓：按顺位公开全部批次；提交的单位一律从手牌扣除（冲突落败的也扣）。
        // 顺位外的参赛玩家只可能来自测试接缝改写的顺位，排在最后揭晓、不执行围杀步骤。
        ImmutableArray<PlayerId> reveal = [.. order, .. ActivePlayers.Where(p => !order.Contains(p))];
        ImmutableArray<SimulRevealedBatch> batches = [.. reveal.Select(p => new SimulRevealedBatch(p, [.. _seats[p].Staged]))];
        foreach (SimulRevealedBatch batch in batches)
        {
            CloseHandTurn(batch.Player, batch.Placements);
        }

        // 5. 冲突：只读 S0 盘面与 S0 动态场域。
        // 读锁定的信物配置，按槽位顺序应用（战鼓 +1、军旗 ×2）。
        ImmutableArray<SimulConflict> conflicts = SimulRules.ResolveConflicts(_s0, batches, _dice,
            p => _relics.EffectiveOrdered(p, Round), _s0Field);
        Dictionary<Coord, PlayerId> winnerAt = conflicts.ToDictionary(c => c.Cell, c => c.Winner);

        // 6. 落下与多子协同永久改地（先于按顺位围杀，D3 / D5）。
        var landed = ImmutableArray.CreateBuilder<SimulLanded>();
        var editOutcomes = ImmutableArray.CreateBuilder<SimulEditOutcome>();
        foreach (SimulRevealedBatch batch in batches)
        {
            foreach (Placement p in batch.Placements)
            {
                bool survives = !winnerAt.TryGetValue(p.Coord, out PlayerId winner) || winner == batch.Player;
                if (survives)
                {
                    landed.Add(new SimulLanded(batch.Player, p));
                }
            }
        }

        ImmutableArray<SimulLanded> landedArr = landed.ToImmutable();
        foreach (SimulLanded l in landedArr)
        {
            Board.Place(l.Placement.Coord, l.Player, l.Placement.Type);
        }

        (ImmutableArray<SimulTerraformOp> appliedTerraforms, ImmutableArray<SimulTerraformOutcome> terraformOutcomes) =
            SimulTerraformResolver.Resolve(Board, order, landedArr, p => _seats[p].BirthZone!.Value, Round);
        Board.ApplySimulTerraforms(appliedTerraforms);

        // 7. 动态链式围杀：每次顺位或孤立自绝移除单位后立刻重算动态场域层。
        (ImmutableArray<SimulCaptureStep> captures, SimulFieldMap fieldPreCapture, SimulFieldMap fieldAfterCapture) =
            SimulCaptureResolver.ResolveWithInitialField(Board, order);

        // 信物的失去与取得（J2 / L4）：围杀完成之后、算势力之前。
        ImmutableArray<SimulRelicChange> relicChanges = _relics.Settle(Board, Round);

        // 8. 活形锁定与势力（基于终算场域）。
        Field = fieldAfterCapture;
        Recalculate(fieldAfterCapture);
        LifeShapeReport life = LifeShapeReport.Analyze(Board);

        // 9. 终局判定（先命中的为准）。
        SimulEndReason? end = ActivePlayers.Length <= 1 ? SimulEndReason.LastPlayerStanding
            : SimulRules.IsFull(Board, life) ? SimulEndReason.BoardFull
            : batches.All(b => b.Placements.IsEmpty) ? SimulEndReason.NoDeployRound
            : RoundCap > 0 && Round >= RoundCap ? SimulEndReason.RoundCap
            : null;

        int settledRound = Round;
        ImmutableArray<PlayerId> nextOrder = [];
        SimulOrderFormation? nextFormation = null;
        if (end is { } reason)
        {
            Finish(reason);
        }
        else
        {
            // 10. 回合结束：按本回合势力生成下一回合顺位（没有任何淘汰）。
            StartRound(NextOrder());
            nextOrder = _order;
            nextFormation = _formation;
        }

        SimulPowerSnapshot finalPower = Power!;
        ImmutableArray<PlayerId> newRanking = RankPlayers(finalPower, order);
        Dictionary<Coord, PlayerId> nextLocked = finalPower.Players
            .SelectMany(p => p.LockedCells.Select(c => (c, p.Player)))
            .ToDictionary(x => x.c, x => x.Player);
        ImmutableArray<(Coord Coord, PlayerId Owner)> lockedAdded =
        [
            .. nextLocked
                .Where(kv => !prevLocked.TryGetValue(kv.Key, out PlayerId oldOwner) || oldOwner != kv.Value)
                .OrderBy(kv => kv.Key)
                .Select(kv => (kv.Key, kv.Value)),
        ];
        ImmutableArray<Coord> lockedRemoved =
        [
            .. prevLocked.Keys
                .Where(c => !nextLocked.ContainsKey(c))
                .OrderBy(c => c),
        ];

        var report = new SimulRoundReport(settledRound, order, batches, conflicts, landedArr, editOutcomes.ToImmutable(),
            captures, finalPower, end)
        {
            OrderFormation = currentFormation,
            RelicsLanded = currentLanded,
            RelicForecast = currentForecast,
            RoundStartRelicChanges = currentStartChanges,
            Loadouts = locked,
            RelicChanges = relicChanges,
            PrevPower = prevPower,
            PrevRanking = prevRanking,
            NewRanking = newRanking,
            LockedAdded = lockedAdded,
            LockedRemoved = lockedRemoved,
            NextOrder = nextOrder,
            NextOrderFormation = nextFormation,
            Terraforms = terraformOutcomes,
            FieldBefore = fieldBefore,
            FieldPreCapture = fieldPreCapture,
            FieldAfter = fieldAfterCapture,
        };
        _reports.Add(report);

        return report;
    }

    // ---------- 公开视图 ----------

    /// <summary>公开视图：盘面副本、活形、势力、顺位、每人提交状态与手牌全公开数量（v0.1 §6.2）。不含任何人的暂放内容。</summary>
    public SimulPublicView PublicView()
    {
        GameBoard board = Board.Clone();
        ImmutableArray<SimulSeatView> seats =
        [
            .. _players.Select(p => new SimulSeatView(p, _seats[p].Status, _seats[p].Submitted, Hands.PublicView(p).Types)
            {
                HandCounts = PublicHandCountsOf(p),
            }),
        ];
        return new SimulPublicView(Round, Phase, _order, board, LifeShapeReport.Analyze(board), Power, seats,
            _reports.Count > 0 ? _reports[^1] : null, Result)
        {
            ScoringVersion = Options.ScoringVersion,
            Relics = Relics(),
            Endgame = Endgame?.View(),
            Field = Field,
        };
    }

    /// <summary>准备阶段按观察者当前暂放（+ 可选悬停格）即时推演蓝图差异，零副作用。</summary>
    public SimulBlueprintDiff PreviewBlueprint(PlayerId viewer, Placement? hover = null)
    {
        Require(viewer);
        if (Phase != SimulPhase.InProgress || Stage != SimulStage.Prep)
        {
            return SimulBlueprintDiff.Empty;
        }

        Seat seat = _seats[viewer];
        if (seat.Status != PlayerStatus.Active || seat.BirthZone is not { } zone)
        {
            return SimulBlueprintDiff.Empty;
        }

        return SimulBlueprintPreview.Compute(_s0, _s0Field, viewer, zone, Round, seat.Staged, hover);
    }

    /// <summary>v0.1 §6.2 公开手牌（类型与数量，不含暂放与征召候选）。</summary>
    internal ImmutableSortedDictionary<PieceType, int> PublicHandCountsOf(PlayerId player) =>
        Hands.PrivateViewOf(player).Entries.ToImmutableSortedDictionary(kv => kv.Key, kv => kv.Value.Total);

    /// <summary>按观察者投影出现有表现层能吃的公开快照、补充载荷、本人手牌与本人暂放预演（<see cref="SimulProjection.For"/>）。零副作用。</summary>
    public SimulViewerPayload PublishFor(PlayerId viewer) => SimulProjection.For(this, viewer);

    // ---------- 内部 ----------

    /// <summary>
    /// 回合开始（J2-1）：信物落位与预告（simul-b J2）→ 重算临时槽（L6-b：先于一切读取，即将被清掉的临时槽里的信物本回合不生效）→
    /// 在基础顺位上应用生效的军旗（J3）→ 记 S0 → 按最终顺位逐人开准备（部署上限 <see cref="SimulRules.DeployLimit"/>，展示数 / 选取数加生效望台）并预抽征召候选（K5）。
    /// 望台与军旗只在这里读一次，本回合之后再换入不回溯（L5）。
    /// </summary>
    private void StartRound(ImmutableArray<PlayerId> order)
    {
        Round++;
        Stage = SimulStage.Prep;
        if (_suppressRelics)
        {
            _landedThisRound = [];
            _forecastThisRound = null;
        }
        else
        {
            (_landedThisRound, _forecastThisRound) = _relics.StartRound(Board, Seed, Round, _players.Length);
        }

        var returned = ImmutableArray.CreateBuilder<SimulRelicChange>();
        foreach (PlayerId p in _players)
        {
            returned.AddRange(_relics.RefreshTemporarySlots(p, Round));
        }

        _startChanges = returned.ToImmutable();
        _formation = SimulRelicRules.ApplyBanners(order, p => _relics.EffectiveBanners(p, Round));
        _order = _formation.Final;
        var read = ImmutableHashSet.CreateBuilder<int>();
        read.UnionWith(_formation.Steps.Select(s => s.RelicId));
        foreach (PlayerId p in _order)
        {
            read.UnionWith(_relics.EffectiveIds(p, RelicKind.Watchtower, Round));
        }

        _readAtStart = read.ToImmutable();
        _s0 = Board.Clone();
        _s0Life = LifeShapeReport.Analyze(_s0);
        _s0Field = SimulFieldMap.Compute(_s0);
        Field = _s0Field;
        foreach (PlayerId p in _order)
        {
            Seat seat = _seats[p];
            seat.Staged.Clear();
            seat.Submitted = false;
            EffectSnapshot defaults = EffectSnapshot.Defaults(p, Round, Hands.HeldTypeCount(p));
            int watch = _relics.EffectiveCount(p, RelicKind.Watchtower, Round);
            seat.RoundStartWatchtowers = watch;
            var snapshot = new EffectSnapshot(p, Round, defaults.RevealCount + (watch * SimulRelicRules.UncalibratedWatchtowerReveal),
                defaults.FreePickCount + (watch * SimulRelicRules.UncalibratedWatchtowerPick), defaults.TypeSlots,
                SimulRules.DeployLimit, defaults.HeldTypeCount);
            Hands.BeginTurn(p, snapshot);
            Hands.PredrawCandidates(p);
        }
    }

    /// <summary>结束某玩家本回合的手牌小回合：提交了单位即按类型扣牌；0 枚（或 <c>null</c>：被动收尾）不撤销本回合征召（G2）。</summary>
    private void CloseHandTurn(PlayerId player, ImmutableArray<Placement>? deployed)
    {
        if (Hands.PhaseOf(player) == TurnPhase.Organize)
        {
            Hands.EnterRecruitPredrawn(player);
        }

        if (deployed is { Length: > 0 } list)
        {
            Hands.DeductHand(player, list.GroupBy(p => p.Type).ToDictionary(g => g.Key, g => g.Count()));
        }
        else
        {
            Hands.SettleWithoutDeploy(player);
        }

        Hands.EndTurn(player);
    }

    /// <summary>下一回合顺位（Q05）：沿用现有先手值与同值链（<see cref="InitiativeOrder.Generate"/>），输入是本回合结束时的新玩法势力名次。</summary>
    private ImmutableArray<PlayerId> NextOrder()
    {
        SimulPowerSnapshot power = Power!;
        ImmutableArray<PlayerId> active = ActivePlayers;
        ImmutableArray<InitiativeEntry> entries =
        [
            .. active.Select(p =>
            {
                int rank = power.RankOf(p) ?? throw new SiegeRuleException($"参赛玩家 {p} 没有势力名次。");
                int? previous = Round >= 2 ? _order.IndexOf(p) : null;
                return new InitiativeEntry(p, rank, power.Of(p).Total, InitiativeOrder.ValueOf(active.Length, rank), previous, _seats[p].SeedRank);
            }),
        ];
        return InitiativeOrder.Generate(Round, entries).NextOrder;
    }

    private static ImmutableArray<PlayerId> RankPlayers(SimulPowerSnapshot power, ImmutableArray<PlayerId> order) =>
    [
        .. power.Players
            .OrderBy(p => p.Status != PlayerStatus.Active ? 1 : 0)
            .ThenByDescending(p => p.Total)
            .ThenByDescending(p => p.ScoredTerritory.Length)
            .ThenBy(p => order.IndexOf(p.Player) is int idx && idx >= 0 ? idx : int.MaxValue)
            .ThenBy(p => p.Player.Value)
            .Select(p => p.Player),
    ];

    /// <summary>孤立自绝：盘面上仍然无气的整体的全部单位，不论属于谁，按坐标序。</summary>
    private static ImmutableArray<CapturedStone> Isolated(GameBoard board)
    {
        var removed = new SortedDictionary<Coord, CapturedStone>();
        foreach (Group group in board.AllGroups())
        {
            if (!board.IsCaptured(group))
            {
                continue;
            }

            foreach (Coord c in group.Stones)
            {
                Occupant o = board[c].Occupant ?? throw new SiegeRuleException($"整体与盘面不一致：{c.ToNotation()} 已为空。");
                removed[c] = new CapturedStone(c, o.Owner, o.Type);
            }
        }

        return [.. removed.Values];
    }

    private void Recalculate(SimulFieldMap? field = null)
    {
        SimulFieldMap resolved = field ?? SimulFieldMap.Compute(Board);
        Field = resolved;
        Power = SimulPowerCalculator.Compute(Board, LifeShapeReport.Analyze(Board), Roster, Options.ScoringVersion, resolved);
    }

    private void Finish(SimulEndReason reason)
    {
        Recalculate();
        SimulPowerSnapshot power = Power!;
        var inputs = new List<StandingInput>(_players.Length);
        foreach (PlayerId p in _players)
        {
            Seat seat = _seats[p];
            SimulPlayerPower detail = power.Of(p);
            inputs.Add(new StandingInput(
                p,
                seat.Status,
                seat.Status == PlayerStatus.Resigned ? seat.PowerAtResign : detail.Total,
                _relics.HeldCount(p),
                detail.Territory.Length,
                Board.GroupsOf(p).Sum(g => g.Size),
                EliminationOrder: null));
        }

        ImmutableArray<Standing> standings = FinalStandings.Compute(inputs);
        ImmutableArray<PlayerId> placing =
        [
            .. standings
                .OrderBy(s => s.Group == StandingGroup.Finisher ? 0 : 1)
                .ThenBy(s => s.Rank)
                .ThenBy(s => _seats[s.Player].SeedRank)
                .Select(s => s.Player),
        ];
        ImmutableArray<PlayerId> winners =
        [
            .. placing.Where(p => _seats[p].Status == PlayerStatus.Active).Take(SimulRules.WinnerSlots(_players.Length)),
        ];
        Result = new SimulResult(reason, Round, standings, placing, winners);
        Phase = SimulPhase.Ended;
        Stage = SimulStage.Prep;
        Endgame = new SimulEndgameSession(EndgameInput(placing, winners, standings));
    }

    /// <summary>清算输入（simul-c J3）：按严格名次列出每人的身份、终局仍持有的信物、认输时的安全槽与档案写回用的结局。</summary>
    private SimulEndgameInput EndgameInput(ImmutableArray<PlayerId> placing, ImmutableArray<PlayerId> winners, ImmutableArray<Standing> standings)
    {
        ImmutableArray<SimulEndgameSeat> seats =
        [
            .. placing.Select(p =>
            {
                Seat seat = _seats[p];
                bool resigned = seat.Status == PlayerStatus.Resigned;
                SimulEndgameRole role = resigned ? SimulEndgameRole.Resigned
                    : winners.Contains(p) ? SimulEndgameRole.Winner
                    : SimulEndgameRole.Loser;
                RelicPlayerOutcome outcome = resigned
                    ? RelicPlayerOutcome.Resigned(seat.RankAtResign, seat.ResignedInRound ?? Round)
                    : RelicPlayerOutcome.Finished(standings.First(s => s.Player == p).Rank);
                return new SimulEndgameSeat(p, role, _relics.Holdings(p, Round), resigned ? seat.SafeAtResign : [], outcome);
            }),
        ];
        return new SimulEndgameInput(seats, winners);
    }

    private ImmutableArray<PlayerId> Shuffle(ImmutableArray<PlayerId> players)
    {
        PlayerId[] list = [.. players];
        for (int i = list.Length - 1; i > 0; i--)
        {
            int j = _setup.NextInt(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }

        return [.. list];
    }

    private void RequirePhase(SimulPhase expected)
    {
        if (Phase != expected)
        {
            throw new SiegeRuleException($"对局阶段为 {Phase}，该操作须在 {expected} 阶段。");
        }
    }

    private Seat Require(PlayerId player) =>
        _seats.TryGetValue(player, out Seat? seat) ? seat : throw new SiegeRuleException($"玩家 {player} 不在本局名单中。");

    // ---------- 测试接缝 ----------

    /// <summary>测试专用：插旗阶段直接锁定给定座位（不改派、不消费 flag-pick），随后开始第 1 回合。</summary>
    internal void DebugLockAs(IEnumerable<(PlayerId Player, int Zone)> seats)
    {
        RequirePhase(SimulPhase.FlagPlanting);
        Flags.RestoreLocked(seats.Select(s => KeyValuePair.Create(s.Player, s.Zone)));
        LockFlags();
    }

    /// <summary>测试专用：把当前回合（准备阶段、无人提交）改成指定回合号与顺位，S0 与准备照旧。</summary>
    internal void DebugSetRound(int round, IEnumerable<PlayerId>? order)
    {
        RequirePhase(SimulPhase.InProgress);
        Round = round;
        if (order is not null)
        {
            _order = [.. order];
        }
    }

    /// <summary>测试专用：在正式盘面直接摆单位（绕过规则，只为构造局面）；进行中时同步刷新 S0 与势力。</summary>
    internal void DebugPlace(PlayerId owner, PieceType type, IEnumerable<Coord> cells)
    {
        foreach (Coord c in cells)
        {
            Board.Place(c, owner, type);
        }

        _s0 = Board.Clone();
        _s0Life = LifeShapeReport.Analyze(_s0);
        _s0Field = SimulFieldMap.Compute(_s0);
        Field = _s0Field;
        if (Phase != SimulPhase.FlagPlanting)
        {
            Recalculate(_s0Field);
        }
    }

    /// <summary>测试专用：在 <paramref name="cell"/> 直接放一件中立信物，返回编号。</summary>
    internal int DebugLandRelic(Coord cell, RelicKind kind) => _relics.DebugLand(cell, kind);

    /// <summary>测试专用：把来源格 <paramref name="cell"/> 上的一件新信物直接交给 <paramref name="player"/>（持有列表末尾），取得回合为 <paramref name="acquiredRound"/>，返回编号。</summary>
    internal int DebugGrantRelic(PlayerId player, Coord cell, RelicKind kind, int acquiredRound)
    {
        Require(player);
        return _relics.DebugGrant(player, cell, kind, acquiredRound);
    }

    /// <summary>一名玩家的流程层状态。</summary>
    internal sealed class Seat
    {
        internal PlayerStatus Status { get; set; } = PlayerStatus.Active;

        internal int? BirthZone { get; set; }

        internal int SeedRank { get; set; }

        internal List<Placement> Staged { get; } = [];

        internal bool Submitted { get; set; }

        internal BigInteger PowerAtResign { get; set; }

        internal int? ResignedInRound { get; set; }

        /// <summary>认输时的势力名次（档案写回的结局用）。</summary>
        internal int RankAtResign { get; set; }

        /// <summary>认输那一刻安全槽里的信物编号（simul-c J3：认输者按它保留）。</summary>
        internal ImmutableArray<int> SafeAtResign { get; set; } = [];

        /// <summary>本回合开始时读到的生效望台件数（simul-b：展示数 / 选取数只在回合开始读一次，L5）。</summary>
        internal int RoundStartWatchtowers { get; set; }
    }
}
