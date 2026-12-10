using System.Collections.Immutable;
using Siege.Core.Board;
using Siege.Core.Determinism;
using Siege.Core.PieceRelics;

namespace Siege.Core.Simul;

/// <summary>
/// 新玩法的信物规则常量与纯函数（simul-b J2 / J3）。沿用现有 5 种信物的名字、档位和外观（<see cref="RelicKind"/>），效果按 v0.1 举例改写：
/// <list type="table">
/// <item><term>战鼓</term><description>本人每个投入冲突的单位战力 +1（揭晓后、冲突时读锁定的配置）。</description></item>
/// <item><term>号令</term><description>每回合部署上限 +1（准备阶段按当前配置校验，提交时锁定）。</description></item>
/// <item><term>望台</term><description>征召展示数 +1、免费选取数 +1（回合开始预抽候选时读一次）。</description></item>
/// <item><term>百变</term><description>临时槽 +1（随生效状态变化）。</description></item>
/// <item><term>军旗</term><description>本人结算顺位前移 1 位（回合开始固定顺位时读一次）；冲突战力 ×2（按槽位顺序）；终局生效装槽提供奖池挑选额度 +1。</description></item>
/// </list>
/// 同种信物按件数叠加。数值名字带 <c>Uncalibrated</c> 的都是未校准初值。只有装在插槽里、且取得回合早于本回合的信物生效（<see cref="IsEffective"/>）。
/// 新玩法的信物<b>不写进</b> <see cref="GameBoard"/> 的信物层（J1）：现有势力算法会按信物层给"挂在单位上的信物"加军势，口径不同。
/// </summary>
public static class SimulRelicRules
{
    /// <summary>固定插槽数（下标 0–4）。</summary>
    public const int FixedSlots = 5;

    /// <summary>安全槽数：固定槽的前 2 个（下标 0、1）。带入的保险件开局放这里（simul-c J2）；终局时败者不调整即保留这里的件、认输者保留认输那一刻这里的件（J3）。</summary>
    public const int SafeSlots = 2;

    /// <summary>战鼓：每件给本人每个投入冲突的单位加的战力，<b>未校准的初值 1</b>。</summary>
    public const int UncalibratedWarDrumPower = 1;

    /// <summary>号令：每件加的部署上限，<b>未校准的初值 1</b>（Q07：部署上限 3，信物可以改）。</summary>
    public const int UncalibratedCommandDeploy = 1;

    /// <summary>望台：每件加的征召展示数，<b>未校准的初值 1</b>。</summary>
    public const int UncalibratedWatchtowerReveal = 1;

    /// <summary>望台：每件加的免费选取数，<b>未校准的初值 1</b>。</summary>
    public const int UncalibratedWatchtowerPick = 1;

    /// <summary>百变：每件加的临时槽数，<b>未校准的初值 1</b>。</summary>
    public const int UncalibratedChameleonSlots = 1;

    /// <summary>军旗：冲突中按槽位顺序给当前战力乘算的倍率，<b>未校准的初值 2</b>（v0.1 §5.3 / §11.3）。</summary>
    public const int UncalibratedBannerConflictMul = 2;

    /// <summary>军旗：终局时每件生效装槽的军旗为胜者增加的奖池挑选额度，<b>未校准的初值 1</b>（v0.1 §12.5）。</summary>
    public const int UncalibratedBannerPickQuota = 1;

    /// <summary>只在回合开始读一次的种类（L5）：望台、军旗。</summary>
    public static bool IsReadAtRoundStart(RelicKind kind) => kind is RelicKind.Watchtower or RelicKind.Banner;

    /// <summary>该下标是否安全槽。</summary>
    public static bool IsSafeSlot(int slot) => slot is >= 0 and < SafeSlots;

    /// <summary>生效判定（J2）：第 <paramref name="round"/> 回合生效，当且仅当装在某个槽里（<paramref name="slot"/> 非空）并且取得回合早于本回合。</summary>
    public static bool IsEffective(int? slot, int acquiredRound, int round) => slot is not null && acquiredRound < round;

    /// <summary>
    /// 军旗调序（J3 / Q05）：基础顺位定下后，按"玩家基础顺位 → 该玩家的槽位顺序"逐件应用，每件把持有者与前一名对调；已在第 1 位时不动（仍记一步）。
    /// </summary>
    /// <param name="baseOrder">基础顺位。</param>
    /// <param name="banners">某玩家本回合生效的军旗（插槽下标、信物编号），按槽位顺序。</param>
    public static SimulOrderFormation ApplyBanners(ImmutableArray<PlayerId> baseOrder, Func<PlayerId, IEnumerable<(int Slot, int RelicId)>> banners)
    {
        ArgumentNullException.ThrowIfNull(banners);
        List<PlayerId> order = [.. baseOrder];
        var steps = ImmutableArray.CreateBuilder<SimulOrderStep>();
        foreach (PlayerId player in baseOrder)
        {
            foreach ((int slot, int id) in banners(player))
            {
                int at = order.IndexOf(player);
                bool moved = at > 0;
                if (moved)
                {
                    (order[at - 1], order[at]) = (order[at], order[at - 1]);
                }

                steps.Add(new SimulOrderStep(player, id, slot, moved, [.. order]));
            }
        }

        return new SimulOrderFormation(baseOrder, steps.ToImmutable(), [.. order]);
    }
}

/// <summary>
/// 新玩法一局的信物账（simul-b J2 / J4）：地图信物表（来源格 → 信物）、每名玩家的信物配置（持有列表 + 5 个固定槽 + 临时槽）、刷新预告。
/// 由 <see cref="SimulFlow"/> 独占持有；换装操作不消费任何随机，刷新只消费 <c>relic-spawn:&lt;落位回合&gt;</c>（经 <see cref="RelicSpawner"/>）。
/// 带入件（simul-c J2）也记在这里：没有来源格、不在地图上、不参与刷新与失地，编号在开局时先于一切地图信物分配；不带入时编号分配与段 B 逐位相同。
/// </summary>
internal sealed class SimulRelicLedger
{
    private readonly SortedDictionary<int, Relic> _relics = [];
    private readonly SortedDictionary<PlayerId, Loadout> _loadouts = [];
    private int _nextId;

    internal SimulRelicLedger(IEnumerable<PlayerId> players)
    {
        foreach (PlayerId p in players)
        {
            _loadouts.Add(p, new Loadout());
        }
    }

    /// <summary>尚未落位的刷新预告；没有为 <c>null</c>。</summary>
    internal RelicForecast? Pending { get; private set; }

    /// <summary>地图上的信物件数（中立与有主；不含带入件）。</summary>
    internal int Count => _relics.Values.Count(r => r.Cell is not null);

    // ---------- 带入（simul-c J2）----------

    /// <summary>
    /// 开局带入：按清单顺序逐件分配编号，归 <paramref name="player"/>、取得回合 0（第 1 回合起在槽里即生效），按 <see cref="SimulCarry.TargetSlots"/> 入槽
    /// （保险件依次进安全槽、其余依次进风险槽，放不下的进持有列表末尾）。不消费任何随机。
    /// </summary>
    internal void Carry(PlayerId player, RelicLoadout loadout, ImmutableArray<int?>? explicitSlots = null)
    {
        Loadout l = _loadouts[player];
        ImmutableArray<int?> targets = explicitSlots is { IsDefault: false } explicitTarget
            ? SimulCarry.ValidateSlots(loadout, explicitTarget)
            : SimulCarry.TargetSlots(loadout);
        for (int i = 0; i < loadout.Count; i++)
        {
            CarriedRelic item = loadout.Items[i];
            int id = _nextId++;
            _relics.Add(id, new Relic(id, item.Kind, cell: null) { Holder = player, AcquiredRound = 0, Insured = item.Insured });
            if (targets[i] is { } slot)
            {
                l[slot] = id;
            }
            else
            {
                l.List.Add(id);
            }
        }
    }

    /// <summary>此刻安全槽（下标 0、1）里的信物编号，按槽位顺序（空槽跳过）。认输时记下（simul-c J3）。</summary>
    internal ImmutableArray<int> SafeSlotIds(PlayerId player)
    {
        Loadout l = _loadouts[player];
        return [.. Enumerable.Range(0, SimulRelicRules.SafeSlots).Select(i => l[i]).OfType<int>()];
    }

    /// <summary>终局清算的输入（simul-c J3）：<paramref name="player"/> 此刻仍持有的全部信物（列表、固定槽、临时槽都算），按编号升序。</summary>
    internal ImmutableArray<SimulEndgameRelic> Holdings(PlayerId player, int? round = null)
    {
        Loadout l = _loadouts[player];
        IEnumerable<(int Id, int? Slot)> all = l.List.Select(id => (id, (int?)null)).Concat(l.Equipped().Select(e => (e.Id, (int?)e.Slot)));
        return
        [
            .. all.OrderBy(e => e.Id).Select(e =>
            {
                Relic r = _relics[e.Id];
                bool effective = round is { } current && SimulRelicRules.IsEffective(e.Slot, r.AcquiredRound!.Value, current);
                return new SimulEndgameRelic(r.Id, r.Kind, player, e.Slot, r.Carried, r.Insured)
                {
                    EffectiveAtEnd = effective,
                };
            }),
        ];
    }

    // ---------- 刷新 ----------

    /// <summary>
    /// 回合开始（J2 刷新 / L4）：有到期的预告即落位（沿用 <see cref="RelicSpawner.Land"/>：按预告次序跳过有单位或已有信物的格），
    /// 本回合是预告轮即预告下一批（<see cref="RelicSpawner.Forecast"/>，场上未拾取件数 = 中立信物件数，n = 开局人数）。
    /// 两个纯函数都读一份临时盘面副本：正式盘面副本 + 本账的全部信物挂进副本的信物层（只为让它们看见已有信物）；正式盘面不写信物。
    /// </summary>
    internal (ImmutableArray<SimulMapRelic> Landed, RelicForecast? Forecast) StartRound(GameBoard board, GameSeed seed, int round, int playerCount)
    {
        ImmutableArray<SimulMapRelic> landed = [];
        if (Pending is { } pending && pending.LandingRound <= round)
        {
            Pending = null;
            if (pending.LandingRound == round)
            {
                var builder = ImmutableArray.CreateBuilder<SimulMapRelic>();
                foreach (BoardRelic relic in RelicSpawner.Land(RelicBoard(board), pending, _nextId))
                {
                    _relics.Add(relic.Token.Id, new Relic(relic.Token.Id, relic.Token.Kind, relic.Cell));
                    _nextId = relic.Token.Id + 1;
                    builder.Add(_relics[relic.Token.Id].View());
                }

                landed = builder.ToImmutable();
            }
        }

        RelicForecast? forecast = null;
        if (RelicSpawner.IsForecastRound(round))
        {
            GameBoard view = RelicBoard(board);
            forecast = RelicSpawner.Forecast(view, new BirthBoardArea(board.Map), seed, round, playerCount, RelicSpawner.UnclaimedMapRelics(view));
            Pending = forecast;
        }

        return (landed, forecast);
    }

    /// <summary>临时盘面：<paramref name="board"/> 的副本，挂上本账的全部信物（地图刷出件）。只供刷新纯函数读取。</summary>
    private GameBoard RelicBoard(GameBoard board)
    {
        GameBoard copy = board.Clone();
        foreach (Relic r in _relics.Values)
        {
            if (r.Cell is { } cell && copy.Map.IsPlayable(cell) && copy.RelicAt(cell) is null)
            {
                copy.AttachRelic(cell, RelicToken.Spawned(r.Id, r.Kind));
            }
        }

        return copy;
    }

    // ---------- 取得与失去 ----------

    /// <summary>
    /// 结算中"围杀完成之后、算势力之前"（J2 / L4），按信物编号升序：① 失去——来源格上已没有持有者的单位，从持有者的列表或槽里移除、变成中立；
    /// ② 取得——来源格上有某名玩家的单位、信物不在他手里，归他（取得回合 = 本回合，放进持有列表末尾，不自动装槽）；
    /// ③ 有人失去信物后重算其临时槽，多出的从末槽往前退回列表（L6，只退一次）。
    /// 带入件没有来源格，不参与失去与取得（simul-c J2：不会因失地被移除）。
    /// </summary>
    internal ImmutableArray<SimulRelicChange> Settle(GameBoard board, int round)
    {
        var changes = ImmutableArray.CreateBuilder<SimulRelicChange>();
        var losers = new SortedSet<PlayerId>();
        foreach (Relic r in _relics.Values)
        {
            if (r.Cell is not { } cell)
            {
                continue;
            }

            Occupant? occupant = board[cell].Occupant;
            if (r.Holder is { } holder && occupant?.Owner != holder)
            {
                _loadouts[holder].Remove(r.Id);
                r.Holder = null;
                r.AcquiredRound = null;
                losers.Add(holder);
                changes.Add(new SimulRelicChange(SimulRelicChangeKind.Lost, r.Id, r.Kind, cell, holder));
            }

            if (r.Holder is null && occupant is { } o && _loadouts.ContainsKey(o.Owner))
            {
                r.Holder = o.Owner;
                r.AcquiredRound = round;
                _loadouts[o.Owner].List.Add(r.Id);
                changes.Add(new SimulRelicChange(SimulRelicChangeKind.Acquired, r.Id, r.Kind, cell, o.Owner));
            }
        }

        foreach (PlayerId p in losers)
        {
            changes.AddRange(RefreshTemporarySlots(p, round));
        }

        return changes.ToImmutable();
    }

    // ---------- 生效 ----------

    /// <summary><paramref name="player"/> 在第 <paramref name="round"/> 回合生效的 <paramref name="kind"/> 件数。</summary>
    internal int EffectiveCount(PlayerId player, RelicKind kind, int round) =>
        _loadouts[player].Equipped().Count(e => _relics[e.Id].Kind == kind && SimulRelicRules.IsEffective(e.Slot, _relics[e.Id].AcquiredRound!.Value, round));

    /// <summary><paramref name="player"/> 本回合生效的军旗（插槽下标、编号），按槽位顺序（固定槽 0–4，再临时槽）。</summary>
    /// <summary><paramref name="player"/> 在第 <paramref name="round"/> 回合生效的 <paramref name="kind"/> 的编号，按槽位顺序。</summary>
    internal IEnumerable<int> EffectiveIds(PlayerId player, RelicKind kind, int round) =>
        _loadouts[player].Equipped().Where(e => _relics[e.Id].Kind == kind && SimulRelicRules.IsEffective(e.Slot, _relics[e.Id].AcquiredRound!.Value, round)).Select(e => e.Id);

    internal IEnumerable<(int Slot, int RelicId)> EffectiveBanners(PlayerId player, int round) =>
        _loadouts[player].Equipped().Where(e => _relics[e.Id].Kind == RelicKind.Banner && SimulRelicRules.IsEffective(e.Slot, _relics[e.Id].AcquiredRound!.Value, round));

    /// <summary><paramref name="player"/> 在第 <paramref name="round"/> 回合生效的全部已装槽信物（槽位下标、编号、种类），按槽位顺序（固定槽 0–4，再临时槽）。</summary>
    internal ImmutableArray<(int Slot, int RelicId, RelicKind Kind)> EffectiveOrdered(PlayerId player, int round) =>
    [
        .. _loadouts[player].Equipped()
            .Where(e => SimulRelicRules.IsEffective(e.Slot, _relics[e.Id].AcquiredRound!.Value, round))
            .Select(e => (e.Slot, e.Id, _relics[e.Id].Kind)),
    ];

    /// <summary>持有件数（列表 + 插槽，L7）。</summary>
    internal int HeldCount(PlayerId player) => _loadouts[player].List.Count + _loadouts[player].Equipped().Count();

    /// <summary>
    /// 按生效的百变件数重算临时槽（J3 / Q12 / L6）：件数增加即在末尾补空临时槽；件数减少即从末尾的临时槽往前取消，把里面的信物退回持有列表末尾。
    /// 件数在这一次调整之前算定（装在被取消的临时槽里的百变照样计入本次件数），调整后不再重算——每次调整只退一次，不连锁反复（L6）。
    /// 每次换装、失地结算与回合开始各调整一次：因本次退回了临时槽里的百变而多出的临时槽，留到下一次调整再退（回合开始的退回记在回合报告里）。
    /// </summary>
    internal ImmutableArray<SimulRelicChange> RefreshTemporarySlots(PlayerId player, int round)
    {
        Loadout l = _loadouts[player];
        int want = EffectiveCount(player, RelicKind.Chameleon, round) * SimulRelicRules.UncalibratedChameleonSlots;
        var returned = ImmutableArray.CreateBuilder<SimulRelicChange>();
        while (l.Temp.Count < want)
        {
            l.Temp.Add(null);
        }

        while (l.Temp.Count > want)
        {
            if (l.Temp[^1] is { } id)
            {
                l.List.Add(id);
                Relic r = _relics[id];
                returned.Add(new SimulRelicChange(SimulRelicChangeKind.ReturnedToList, id, r.Kind, r.Cell, player));
            }

            l.Temp.RemoveAt(l.Temp.Count - 1);
        }

        return returned.ToImmutable();
    }

    // ---------- 换装（J4；锁定由调用方检查）----------

    /// <summary>把持有列表里的信物 <paramref name="relicId"/> 装进插槽 <paramref name="slot"/>；槽里原有的信物回到列表末尾（Q12）。返回因临时槽缩减而退回列表的记录。</summary>
    internal ImmutableArray<SimulRelicChange> Equip(PlayerId player, int relicId, int slot, int round)
    {
        Loadout l = _loadouts[player];
        RequireSlot(l, slot);
        if (!l.List.Contains(relicId))
        {
            throw new SiegeRuleException(l.SlotOf(relicId) is { } at
                ? $"信物 #{relicId} 已装在插槽 {at + 1}；在插槽之间换位请用交换。"
                : $"信物 #{relicId} 不在你的持有列表里。");
        }

        l.List.Remove(relicId);
        if (l[slot] is { } old)
        {
            l.List.Add(old);
        }

        l[slot] = relicId;
        return RefreshTemporarySlots(player, round);
    }

    /// <summary>把插槽 <paramref name="slot"/> 里的信物卸回持有列表末尾。</summary>
    internal ImmutableArray<SimulRelicChange> Unequip(PlayerId player, int slot, int round)
    {
        Loadout l = _loadouts[player];
        RequireSlot(l, slot);
        int id = l[slot] ?? throw new SiegeRuleException($"插槽 {slot + 1} 是空的。");
        l[slot] = null;
        l.List.Add(id);
        return RefreshTemporarySlots(player, round);
    }

    /// <summary>交换两个插槽的内容（调整槽位顺序；任一可为空，不能同为空）。</summary>
    internal ImmutableArray<SimulRelicChange> Swap(PlayerId player, int a, int b, int round)
    {
        Loadout l = _loadouts[player];
        RequireSlot(l, a);
        RequireSlot(l, b);
        if (a == b)
        {
            throw new SiegeRuleException("交换的两个插槽是同一个。");
        }

        if (l[a] is null && l[b] is null)
        {
            throw new SiegeRuleException($"插槽 {a + 1} 与插槽 {b + 1} 都是空的。");
        }

        (l[a], l[b]) = (l[b], l[a]);
        return RefreshTemporarySlots(player, round);
    }

    private static void RequireSlot(Loadout l, int slot)
    {
        if (slot < 0 || slot >= l.SlotCount)
        {
            throw new SiegeRuleException($"没有插槽 {slot + 1}：现有 {SimulRelicRules.FixedSlots} 个固定槽、{l.Temp.Count} 个临时槽。");
        }
    }

    // ---------- 视图 ----------

    /// <summary>地图上的全部信物（按编号；带入件不在地图上，不列）。</summary>
    internal ImmutableArray<SimulMapRelic> OnMap() => [.. _relics.Values.Where(r => r.Cell is not null).Select(r => r.View())];

    /// <summary>某玩家在第 <paramref name="round"/> 回合的信物配置视图。</summary>
    /// <param name="player">玩家。</param>
    /// <param name="round">当前回合。</param>
    /// <param name="readAtStart">本回合开始时实际读到的望台 / 军旗编号（E7）；生效的望台 / 军旗不在其中即标"本回合不起作用"。<c>null</c> 即不标。</param>
    internal SimulLoadoutView LoadoutView(PlayerId player, int round, IReadOnlySet<int>? readAtStart = null)
    {
        Loadout l = _loadouts[player];
        ImmutableArray<SimulSlotView> slots =
        [
            .. Enumerable.Range(0, l.SlotCount).Select(i => new SimulSlotView(i, SimulRelicRules.IsSafeSlot(i), i >= SimulRelicRules.FixedSlots, l[i])),
        ];
        var held = new List<SimulHeldRelic>();
        foreach (int id in l.List)
        {
            Relic r = _relics[id];
            held.Add(new SimulHeldRelic(id, r.Kind, r.Cell, r.AcquiredRound!.Value, null, Effective: false, EffectiveNextRound: false)
            {
                Carried = r.Carried,
                Insured = r.Insured,
            });
        }

        foreach ((int slot, int id) in l.Equipped())
        {
            Relic r = _relics[id];
            int acquired = r.AcquiredRound!.Value;
            bool effective = SimulRelicRules.IsEffective(slot, acquired, round);
            held.Add(new SimulHeldRelic(id, r.Kind, r.Cell, acquired, slot, effective, EffectiveNextRound: !effective)
            {
                NotAppliedThisRound = effective && readAtStart is not null && SimulRelicRules.IsReadAtRoundStart(r.Kind) && !readAtStart.Contains(id),
                Carried = r.Carried,
                Insured = r.Insured,
            });
        }

        return new SimulLoadoutView(player, [.. l.List], slots, [.. held]);
    }

    /// <summary>全员的信物配置视图（按玩家编号）。</summary>
    internal ImmutableArray<SimulLoadoutView> Loadouts(int round, IReadOnlySet<int>? readAtStart = null) =>
        [.. _loadouts.Keys.Select(p => LoadoutView(p, round, readAtStart))];

    // ---------- 测试接缝 ----------

    /// <summary>测试专用：在 <paramref name="cell"/> 直接放一件中立信物（相当于一次落位），返回编号。</summary>
    internal int DebugLand(Coord cell, RelicKind kind)
    {
        int id = _nextId++;
        _relics.Add(id, new Relic(id, kind, cell));
        return id;
    }

    /// <summary>测试专用：直接把来源格 <paramref name="cell"/> 上的一件新信物交给 <paramref name="player"/>（放进持有列表末尾），取得回合为 <paramref name="acquiredRound"/>，返回编号。</summary>
    internal int DebugGrant(PlayerId player, Coord cell, RelicKind kind, int acquiredRound)
    {
        int id = DebugLand(cell, kind);
        _relics[id].Holder = player;
        _relics[id].AcquiredRound = acquiredRound;
        _loadouts[player].List.Add(id);
        return id;
    }

    /// <summary>一件信物的可变状态。来源格为 <c>null</c> 即带入件（simul-c J2）。</summary>
    private sealed class Relic(int id, RelicKind kind, Coord? cell)
    {
        internal int Id { get; } = id;

        internal RelicKind Kind { get; } = kind;

        internal Coord? Cell { get; } = cell;

        /// <summary>带入件：没有来源格。</summary>
        internal bool Carried => Cell is null;

        /// <summary>带入时勾了保险。</summary>
        internal bool Insured { get; init; }

        internal PlayerId? Holder { get; set; }

        internal int? AcquiredRound { get; set; }

        internal SimulMapRelic View() => new(Id, Kind, Cell ?? throw new InvalidOperationException($"带入件 #{Id} 不在地图上。"), Holder, AcquiredRound);
    }

    /// <summary>一名玩家的信物配置：持有列表、5 个固定槽、临时槽。每件持有的信物只在列表或某一个槽里出现一次。</summary>
    private sealed class Loadout
    {
        private readonly int?[] _fixed = new int?[SimulRelicRules.FixedSlots];

        internal List<int> List { get; } = [];

        internal List<int?> Temp { get; } = [];

        internal int SlotCount => SimulRelicRules.FixedSlots + Temp.Count;

        internal int? this[int slot]
        {
            get => slot < SimulRelicRules.FixedSlots ? _fixed[slot] : Temp[slot - SimulRelicRules.FixedSlots];
            set
            {
                if (slot < SimulRelicRules.FixedSlots)
                {
                    _fixed[slot] = value;
                }
                else
                {
                    Temp[slot - SimulRelicRules.FixedSlots] = value;
                }
            }
        }

        /// <summary>装着信物的插槽（下标、编号），按槽位顺序。</summary>
        internal IEnumerable<(int Slot, int Id)> Equipped()
        {
            for (int i = 0; i < SlotCount; i++)
            {
                if (this[i] is { } id)
                {
                    yield return (i, id);
                }
            }
        }

        internal int? SlotOf(int id)
        {
            foreach ((int slot, int held) in Equipped())
            {
                if (held == id)
                {
                    return slot;
                }
            }

            return null;
        }

        /// <summary>从列表或槽里移除（槽变空）。</summary>
        internal void Remove(int id)
        {
            if (List.Remove(id))
            {
                return;
            }

            if (SlotOf(id) is { } slot)
            {
                this[slot] = null;
            }
        }
    }
}
