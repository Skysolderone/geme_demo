using System.Collections.Immutable;
using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Core.Simul;

namespace Siege.Core.Tests.Simul;

/// <summary>新玩法段 C（simul-c：局外带入、终局清算、奖池、档案写回）测试的小工具。夹具图与建局沿用 <see cref="SimulFixtures"/>。</summary>
internal static class SimulCarryFixtures
{
    internal static CarriedRelic Insured(RelicKind kind) => new(kind, Insured: true);

    internal static CarriedRelic Plain(RelicKind kind) => new(kind, Insured: false);

    internal static RelicLoadout CarryList(params CarriedRelic[] items) => new([.. items]);

    /// <summary>只有给定玩家带入的对局配置。</summary>
    internal static SimulOptions Carry(params (PlayerId Player, RelicLoadout Loadout)[] carry) =>
        new() { CarryIn = carry.ToImmutableSortedDictionary(c => c.Player, c => c.Loadout) };

    /// <summary>某玩家 <paramref name="slot"/> 号插槽里的信物编号。</summary>
    internal static int? SlotOf(this SimulFlow flow, PlayerId player, int slot) => flow.LoadoutOf(player).Slots[slot].RelicId;

    /// <summary>某玩家持有的某种信物的编号（唯一一件）。</summary>
    internal static int IdOf(this SimulFlow flow, PlayerId player, RelicKind kind) => flow.LoadoutOf(player).Held.Single(h => h.Kind == kind).Id;

    /// <summary>全员提交 0 枚并结算（触发"无人部署"终局）。</summary>
    internal static SimulRoundReport EndByNoDeploy(this SimulFlow flow)
    {
        flow.SubmitRestEmpty();
        SimulRoundReport report = flow.ResolveRound();
        Assert.Equal(SimulPhase.Ended, flow.Phase);
        return report;
    }

    // ---------- 纯函数输入 ----------

    internal static SimulEndgameRelic R(int id, RelicKind kind, PlayerId holder, int? slot = null, bool carried = false, bool insured = false) =>
        new(id, kind, holder, slot, carried, insured);

    internal static SimulEndgameSeat Seat(PlayerId player, SimulEndgameRole role, params SimulEndgameRelic[] held) =>
        new(player, role, [.. held], [], RelicPlayerOutcome.Finished(1));

    internal static SimulEndgameSeat Resigned(PlayerId player, int[] safeAtResign, params SimulEndgameRelic[] held) =>
        new(player, SimulEndgameRole.Resigned, [.. held], [.. safeAtResign], RelicPlayerOutcome.Resigned(1, 5));

    internal static ImmutableArray<int> Ids(this IEnumerable<SimulEndgameRelic> relics) => [.. relics.Select(r => r.Id)];
}
