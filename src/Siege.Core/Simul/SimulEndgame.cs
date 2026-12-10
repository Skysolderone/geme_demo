using System.Collections.Immutable;
using Siege.Core.Board;
using Siege.Core.PieceRelics;

namespace Siege.Core.Simul;

/// <summary>
/// 新玩法的终局清算（simul-c J1 / J3，v0.1 §12）：<b>纯函数</b>，输入终局的信物配置、名次与胜者名单、各方的选择，
/// 输出每人的保留件 / 带出件 / 挑选件、奖池与剩下消失的件，以及要写回档案的件。AI、Sim、Godot、测试都调这同一个函数；不消费任何随机。
/// </summary>
/// <remarks>
/// 顺序（§12.7）：
/// <list type="number">
/// <item>败者保留：认输者按认输那一刻的安全槽保留（与清算时仍持有的取交集——认输后失地的件已不属于他）；正常终局判负者从仍持有的信物里选至多 2 件，不调整即沿用当前安全槽。</item>
/// <item>公共奖池 = 每个败者清算时仍持有的全部信物 − 保留件（§12.4）。</item>
/// <item>胜者带出：从终局仍持有的信物里选至多 5 件；其余消失，不入池、不写回（§12.2 / M5）。</item>
/// <item>奖池挑选：胜者按名次，第一名按意愿取到额度（3 件）为止，再轮第二名（2 件）；奖池不够时取到空为止，没被选的消失（§12.5 / Q13 / M4）。与带出上限各算各的（§12.6）。</item>
/// </list>
/// 数值（2 / 5 / 3 / 2）沿用 v0.1 与段 C 裁决，"奖池额度"类信物效果暂不做（M7）。
/// </remarks>
public static class SimulEndgame
{
    /// <summary>败者至多保留的件数（= 安全槽数，§12.3）。</summary>
    public const int MaxRetained = SimulRelicRules.SafeSlots;

    /// <summary>胜者至多带出的件数（§12.2，与带入上限相同）。</summary>
    public const int MaxCarriedOut = RelicKinds.MaxCarried;

    /// <summary>第一名的奖池挑选基础件数（Q07）。</summary>
    public const int FirstPickQuota = 3;

    /// <summary>第二名的奖池挑选基础件数（Q07）。</summary>
    public const int SecondPickQuota = 2;

    /// <summary>第 <paramref name="winnerIndex"/> 名胜者（0 = 第一名）的基础挑选件数。新玩法至多 2 名胜者。</summary>
    public static int PickQuota(int winnerIndex) => winnerIndex switch
    {
        0 => FirstPickQuota,
        1 => SecondPickQuota,
        _ => throw new ArgumentOutOfRangeException(nameof(winnerIndex), winnerIndex, "新玩法至多 2 名胜者。"),
    };

    /// <summary>终局生效装槽的军旗为胜者增加的奖池挑选额度（v0.1 §12.5：允许第二名最终挑选件数反超第一名）。</summary>
    public static int BannerPickBonus(SimulEndgameSeat seat)
    {
        ArgumentNullException.ThrowIfNull(seat);
        return seat.Held.Count(h => h.Kind == RelicKind.Banner && h.EffectiveAtEnd && h.Slot is not null)
            * SimulRelicRules.UncalibratedBannerPickQuota;
    }

    /// <summary>第 <paramref name="winnerIndex"/> 名胜者（0 = 第一名）的最终奖池挑选额度（基础额度 + 终局生效军旗加成）。</summary>
    public static int PickQuota(int winnerIndex, SimulEndgameSeat seat) => PickQuota(winnerIndex) + BannerPickBonus(seat);

    /// <summary>
    /// 败者不调整时的保留件（编号，按槽位顺序）：认输者 = 认输那一刻安全槽里、清算时仍持有的件；正常终局判负者 = 终局时安全槽里的件。胜者没有保留。
    /// </summary>
    public static ImmutableArray<int> DefaultRetain(SimulEndgameSeat seat)
    {
        ArgumentNullException.ThrowIfNull(seat);
        return seat.Role switch
        {
            SimulEndgameRole.Resigned => [.. seat.SafeAtResign.Where(id => seat.Find(id) is not null)],
            SimulEndgameRole.Loser => [.. seat.Held.Where(h => h.InSafeSlot).OrderBy(h => h.Slot).Select(h => h.Id)],
            _ => throw new ArgumentException($"{seat.Player} 是胜者，没有保留。", nameof(seat)),
        };
    }

    /// <summary>正常终局判负者的保留选择是否合法：至多 2 件、不重复、都是本人仍持有的。合法返回 <c>null</c>，否则返回可读原因。</summary>
    public static string? RetainRefusal(SimulEndgameSeat seat, IReadOnlyCollection<int> ids)
    {
        ArgumentNullException.ThrowIfNull(seat);
        ArgumentNullException.ThrowIfNull(ids);
        if (seat.Role != SimulEndgameRole.Loser)
        {
            return seat.Role == SimulEndgameRole.Resigned
                ? $"{seat.Player} 已认输，按认输时的安全槽保留，不能再选"
                : $"{seat.Player} 是胜者，不选保留";
        }

        return SubsetRefusal(seat.Held, ids, MaxRetained, "保留");
    }

    /// <summary>胜者的带出选择是否合法：至多 5 件、不重复、都是本人终局仍持有的。</summary>
    public static string? CarryOutRefusal(SimulEndgameSeat seat, IReadOnlyCollection<int> ids)
    {
        ArgumentNullException.ThrowIfNull(seat);
        ArgumentNullException.ThrowIfNull(ids);
        return seat.Role != SimulEndgameRole.Winner
            ? $"{seat.Player} 不是胜者，不能带出"
            : SubsetRefusal(seat.Held, ids, MaxCarriedOut, "带出");
    }

    /// <summary>胜者在挑选这一步的选择是否合法：至多 <paramref name="limit"/> 件、不重复、都在奖池尚未被挑走的件 <paramref name="remaining"/> 里。</summary>
    public static string? PickRefusal(ImmutableArray<SimulEndgameRelic> remaining, int limit, IReadOnlyCollection<int> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return SubsetRefusal(remaining, ids, limit, "挑选");
    }

    /// <summary>公共奖池（§12.4）：每个败者（含认输者）仍持有的全部信物减去保留件，按编号。<paramref name="retain"/> 里没有的败者按 <see cref="DefaultRetain"/>。</summary>
    public static ImmutableArray<SimulEndgameRelic> Pool(SimulEndgameInput input, IReadOnlyDictionary<PlayerId, ImmutableArray<int>> retain)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(retain);
        return [.. input.Seats.Where(s => s.Role != SimulEndgameRole.Winner).SelectMany(s => Pooled(s, RetainedIds(s, retain))).OrderBy(r => r.Id)];
    }

    /// <summary>
    /// 清算（J1 纯函数）：按 §12.7 的先后算出每人的保留 / 入池 / 带出 / 挑选 / 消失与奖池剩余。
    /// 每名胜者都要有带出选择与挑选意愿（可以为空）；选择不合法时抛 <see cref="ArgumentException"/>（原因与 <see cref="RetainRefusal"/> 等相同）。
    /// </summary>
    public static SimulEndgameReport Settle(SimulEndgameInput input, SimulEndgameChoices choices)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(choices);
        RequireConsistent(input, choices);

        // 败者保留与公共奖池。
        var retained = new Dictionary<PlayerId, ImmutableArray<int>>();
        foreach (SimulEndgameSeat seat in input.Seats.Where(s => s.Role != SimulEndgameRole.Winner))
        {
            retained[seat.Player] = RetainedIds(seat, choices.Retain);
        }

        ImmutableArray<SimulEndgameRelic> pool = Pool(input, retained);
        foreach ((PlayerId player, ImmutableArray<int> wish) in choices.Picks)
        {
            foreach (int id in wish.Where(id => !pool.Any(r => r.Id == id)))
            {
                throw new ArgumentException($"{player} 的挑选意愿里有不在奖池里的信物 #{id}。", nameof(choices));
            }
        }

        // 奖池挑选：第一名按意愿取到额度为止，再轮第二名；已被选走的跳过。
        List<SimulEndgameRelic> remaining = [.. pool];
        var picked = new Dictionary<PlayerId, ImmutableArray<SimulEndgameRelic>>();
        for (int i = 0; i < input.Winners.Length; i++)
        {
            PlayerId winner = input.Winners[i];
            int quota = PickQuota(i, input.Seat(winner));
            var got = new List<SimulEndgameRelic>();
            foreach (int id in choices.Picks[winner])
            {
                if (got.Count >= quota)
                {
                    break;
                }

                int at = remaining.FindIndex(r => r.Id == id);
                if (at >= 0)
                {
                    got.Add(remaining[at]);
                    remaining.RemoveAt(at);
                }
            }

            picked[winner] = [.. got];
        }

        var players = ImmutableArray.CreateBuilder<SimulEndgamePlayer>(input.Seats.Length);
        foreach (SimulEndgameSeat seat in input.Seats)
        {
            if (seat.Role == SimulEndgameRole.Winner)
            {
                ImmutableArray<int> outIds = choices.CarryOut[seat.Player];
                players.Add(new SimulEndgamePlayer(
                    seat.Player,
                    seat.Role,
                    input.Winners.IndexOf(seat.Player) + 1,
                    seat.Held,
                    [],
                    [],
                    [.. seat.Held.Where(h => outIds.Contains(h.Id))],
                    picked[seat.Player],
                    [.. seat.Held.Where(h => !outIds.Contains(h.Id))],
                    seat.Outcome));
            }
            else
            {
                ImmutableArray<int> keep = retained[seat.Player];
                players.Add(new SimulEndgamePlayer(
                    seat.Player,
                    seat.Role,
                    null,
                    seat.Held,
                    [.. keep.Select(id => seat.Find(id)!)],
                    Pooled(seat, keep),
                    [],
                    [],
                    [],
                    seat.Outcome));
            }
        }

        return new SimulEndgameReport(players.MoveToImmutable(), pool, [.. remaining]);
    }

    // ---------- 内部 ----------

    private static ImmutableArray<int> RetainedIds(SimulEndgameSeat seat, IReadOnlyDictionary<PlayerId, ImmutableArray<int>> retain) =>
        seat.Role == SimulEndgameRole.Loser && retain.TryGetValue(seat.Player, out ImmutableArray<int> chosen) ? chosen : DefaultRetain(seat);

    private static ImmutableArray<SimulEndgameRelic> Pooled(SimulEndgameSeat seat, ImmutableArray<int> retained) =>
        [.. seat.Held.Where(h => !retained.Contains(h.Id))];

    private static string? SubsetRefusal(ImmutableArray<SimulEndgameRelic> candidates, IReadOnlyCollection<int> ids, int limit, string what)
    {
        if (ids.Count > limit)
        {
            return $"至多{what} {limit} 件（选了 {ids.Count} 件）";
        }

        if (ids.Distinct().Count() != ids.Count)
        {
            return $"{what}的信物有重复";
        }

        foreach (int id in ids)
        {
            if (!candidates.Any(c => c.Id == id))
            {
                return $"信物 #{id} 不在可{what}的清单里";
            }
        }

        return null;
    }

    /// <summary>输入与选择的一致性：胜者名单与身份一致、至多 2 名；保留只给正常终局判负者、带出与挑选只给胜者；每名胜者都有带出与挑选；各项选择合法。</summary>
    private static void RequireConsistent(SimulEndgameInput input, SimulEndgameChoices choices)
    {
        ImmutableArray<PlayerId> winnerSeats = [.. input.Seats.Where(s => s.Role == SimulEndgameRole.Winner).Select(s => s.Player).Order()];
        if (!winnerSeats.SequenceEqual(input.Winners.Order()) || input.Winners.Distinct().Count() != input.Winners.Length)
        {
            throw new ArgumentException("胜者名单与玩家身份不一致。", nameof(input));
        }

        if (input.Winners.Length > 2)
        {
            throw new ArgumentException($"新玩法至多 2 名胜者，实际 {input.Winners.Length} 名。", nameof(input));
        }

        foreach ((PlayerId player, ImmutableArray<int> ids) in choices.Retain)
        {
            Fail(RetainRefusal(input.Seat(player), ids));
        }

        foreach ((PlayerId player, ImmutableArray<int> ids) in choices.CarryOut)
        {
            Fail(CarryOutRefusal(input.Seat(player), ids));
        }

        foreach ((PlayerId player, ImmutableArray<int> ids) in choices.Picks)
        {
            if (input.Seat(player).Role != SimulEndgameRole.Winner)
            {
                Fail($"{player} 不是胜者，不参与奖池挑选");
            }

            if (ids.Distinct().Count() != ids.Length)
            {
                Fail($"{player} 的挑选意愿有重复");
            }
        }

        foreach (PlayerId winner in input.Winners)
        {
            if (!choices.CarryOut.ContainsKey(winner) || !choices.Picks.ContainsKey(winner))
            {
                Fail($"缺少胜者 {winner} 的带出选择或挑选意愿");
            }
        }

        static void Fail(string? refusal)
        {
            if (refusal is not null)
            {
                throw new ArgumentException(refusal + "。");
            }
        }
    }
}

/// <summary>
/// 清算阶段的状态机（simul-c J4）：对局结束时由 <see cref="SimulFlow"/> 建立（<see cref="SimulFlow.Endgame"/>），只攒各方的选择，算结果一律调 <see cref="SimulEndgame.Settle"/>。
/// 步骤按 §12.7：<see cref="SimulEndgameStep.Retain"/>（正常终局判负者各交一次，交齐后奖池名单固定）→ <see cref="SimulEndgameStep.CarryOut"/>（胜者各交一次）→
/// <see cref="SimulEndgameStep.Pick"/>（胜者按名次逐人交）→ <see cref="SimulEndgameStep.Done"/>。没有人要做选择的步骤直接跳过。
/// </summary>
/// <remarks>每名玩家的选择都经同一入口 <see cref="Submit"/> 交上来；对局本身不知道谁是本机、谁是 AI。不消费任何随机。</remarks>
public sealed class SimulEndgameSession
{
    private readonly Dictionary<PlayerId, ImmutableArray<int>> _retain = [];
    private readonly Dictionary<PlayerId, ImmutableArray<int>> _carryOut = [];
    private readonly Dictionary<PlayerId, ImmutableArray<int>> _picks = [];

    internal SimulEndgameSession(SimulEndgameInput input)
    {
        Input = input;
        Advance();
    }

    /// <summary>清算输入（终局配置、名次与胜者）。</summary>
    public SimulEndgameInput Input { get; }

    /// <summary>当前步骤。</summary>
    public SimulEndgameStep Step { get; private set; } = SimulEndgameStep.Retain;

    /// <summary>公共奖池：败者保留交齐后固定（§12.7）；之前为 <c>null</c>。</summary>
    public ImmutableArray<SimulEndgameRelic>? Pool { get; private set; }

    /// <summary>清算报告：完成后给出；之前为 <c>null</c>。</summary>
    public SimulEndgameReport? Report { get; private set; }

    /// <summary>奖池里尚未被挑走的件（奖池未固定时为空）。</summary>
    public ImmutableArray<SimulEndgameRelic> Remaining
    {
        get
        {
            if (Pool is not { } pool)
            {
                return [];
            }

            HashSet<int> taken = [.. _picks.Values.SelectMany(p => p)];
            return [.. pool.Where(r => !taken.Contains(r.Id))];
        }
    }

    /// <summary>此刻待做的选择：保留与带出这两步是所有还没交的人；挑选这一步只有名次最前、还没交的那名胜者。</summary>
    public ImmutableArray<SimulEndgamePending> Pending => Step switch
    {
        SimulEndgameStep.Retain =>
        [
            .. Losers().Where(s => !_retain.ContainsKey(s.Player))
                .Select(s => new SimulEndgamePending(s.Player, Step, SimulEndgame.MaxRetained, s.Held, SimulEndgame.DefaultRetain(s))),
        ],
        SimulEndgameStep.CarryOut =>
        [
            .. Input.Winners.Where(w => !_carryOut.ContainsKey(w)).Select(Input.Seat)
                .Select(s => new SimulEndgamePending(s.Player, Step, Math.Min(SimulEndgame.MaxCarriedOut, s.Held.Length), s.Held, [])),
        ],
        SimulEndgameStep.Pick => [PickPending()],
        _ => [],
    };

    /// <summary>公开视图。</summary>
    public SimulEndgameView View() => new(Step, Pending, Pool, Remaining, Report);

    /// <summary>
    /// <paramref name="player"/> 这一步的选择是否能交：不在待选名单、或选择不合法时返回可读原因；能交返回 <c>null</c>。
    /// <paramref name="ids"/> 为 <c>null</c> 只对保留这一步有意义（不调整，沿用当前安全槽）。
    /// </summary>
    public string? Refusal(PlayerId player, IReadOnlyCollection<int>? ids)
    {
        SimulEndgamePending? pending = Pending.FirstOrDefault(p => p.Player == player);
        if (pending is null)
        {
            return Step == SimulEndgameStep.Done ? "清算已经完成" : $"{player} 现在没有要做的选择（当前步骤：{StepName(Step)}）";
        }

        if (ids is null)
        {
            return Step == SimulEndgameStep.Retain ? null : $"{StepName(Step)}要给出所选的信物（可以一件不选）";
        }

        SimulEndgameSeat seat = Input.Seat(player);
        return Step switch
        {
            SimulEndgameStep.Retain => SimulEndgame.RetainRefusal(seat, ids),
            SimulEndgameStep.CarryOut => SimulEndgame.CarryOutRefusal(seat, ids),
            _ => SimulEndgame.PickRefusal(Remaining, pending.Limit, ids),
        };
    }

    /// <summary>交上 <paramref name="player"/> 这一步的选择（不能交时抛 <see cref="SiegeRuleException"/>，状态不变）；交齐即进入下一步，最后一步交完即出报告。</summary>
    public void Submit(PlayerId player, IEnumerable<int>? ids)
    {
        ImmutableArray<int>? chosen = ids?.ToImmutableArray();
        if (Refusal(player, chosen is { } list ? list : null) is { } refusal)
        {
            throw new SiegeRuleException(refusal + "。");
        }

        switch (Step)
        {
            case SimulEndgameStep.Retain:
                _retain[player] = chosen ?? SimulEndgame.DefaultRetain(Input.Seat(player));
                break;
            case SimulEndgameStep.CarryOut:
                _carryOut[player] = chosen!.Value;
                break;
            default:
                _picks[player] = chosen!.Value;
                break;
        }

        Advance();
    }

    private IEnumerable<SimulEndgameSeat> Losers() => Input.Seats.Where(s => s.Role == SimulEndgameRole.Loser);

    private SimulEndgamePending PickPending()
    {
        int index = Input.Winners.IndexOf(Input.Winners.First(w => !_picks.ContainsKey(w)));
        PlayerId winner = Input.Winners[index];
        ImmutableArray<SimulEndgameRelic> remaining = Remaining;
        return new SimulEndgamePending(winner, SimulEndgameStep.Pick, Math.Min(SimulEndgame.PickQuota(index, Input.Seat(winner)), remaining.Length), remaining, []);
    }

    private void Advance()
    {
        if (Step == SimulEndgameStep.Retain && Losers().All(s => _retain.ContainsKey(s.Player)))
        {
            Pool = SimulEndgame.Pool(Input, _retain);
            Step = SimulEndgameStep.CarryOut;
        }

        if (Step == SimulEndgameStep.CarryOut && Input.Winners.All(_carryOut.ContainsKey))
        {
            Step = SimulEndgameStep.Pick;
        }

        if (Step == SimulEndgameStep.Pick && Input.Winners.All(_picks.ContainsKey))
        {
            var choices = new SimulEndgameChoices(
                _retain.ToImmutableSortedDictionary(),
                _carryOut.ToImmutableSortedDictionary(),
                _picks.ToImmutableSortedDictionary());
            Report = SimulEndgame.Settle(Input, choices);
            Step = SimulEndgameStep.Done;
        }
    }

    private static string StepName(SimulEndgameStep step) => step switch
    {
        SimulEndgameStep.Retain => "败者保留",
        SimulEndgameStep.CarryOut => "胜者带出",
        SimulEndgameStep.Pick => "奖池挑选",
        _ => "完成",
    };
}
