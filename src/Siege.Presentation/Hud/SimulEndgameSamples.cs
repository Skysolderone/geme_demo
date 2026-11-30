using System.Collections.Immutable;
using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Core.Simul;

namespace Siege.Presentation.Hud;

/// <summary>清算面板截图预览的四种画面（<c>--simul-endgame-preview=</c>，simul-c C3-S2）。</summary>
public enum SimulEndgamePreviewKind
{
    Retain,
    CarryOut,
    Pick,
    Summary,
}

/// <summary>
/// 清算面板截图预览用的示例清算（simul-c C3-S2）：4 人局，本机是 P0。手工构造清算输入与待做的选择，总结用 <see cref="SimulEndgame.Settle"/> 出报告——
/// 只用 Core 公开的记录与纯函数，不建对局、不读写档案。
/// </summary>
/// <remarks>
/// 败者版（保留）：P1 第 1 名、P2 第 2 名是胜者；本机持有 4 件（安全槽 1 带入战鼓·保、安全槽 2 号令、槽 3 望台、列表百变）。
/// 胜者版（带出 / 挑选 / 总结）：P1 第 1 名、本机第 2 名；本机持有 6 件（带出额度 5）；P2 败者、P3 认输共入池 6 件，第一名按 AI 规则先挑走 3 件，本机从剩下 3 件里挑 2 件。
/// </remarks>
public static class SimulEndgameSamples
{
    public static readonly PlayerId Me = new(0);

    private static readonly PlayerId P1 = new(1);
    private static readonly PlayerId P2 = new(2);
    private static readonly PlayerId P3 = new(3);

    /// <summary>解析 <c>--simul-endgame-preview=</c> 的值（retain / carryout / pick / summary）；不认识为 <c>null</c>。</summary>
    public static SimulEndgamePreviewKind? Parse(string? text) => text switch
    {
        "retain" => SimulEndgamePreviewKind.Retain,
        "carryout" => SimulEndgamePreviewKind.CarryOut,
        "pick" => SimulEndgamePreviewKind.Pick,
        "summary" => SimulEndgamePreviewKind.Summary,
        _ => null,
    };

    /// <summary>败者版的清算输入（本机正常终局判负）。</summary>
    public static SimulEndgameInput LoserInput() => new(
        [
            Seat(P1, SimulEndgameRole.Winner, 1, R(20, RelicKind.Banner, P1, 0)),
            Seat(P2, SimulEndgameRole.Winner, 2, R(21, RelicKind.Command, P2, 0)),
            Seat(Me, SimulEndgameRole.Loser, 3,
                R(3, RelicKind.WarDrum, Me, 0, carried: true, insured: true), R(5, RelicKind.Command, Me, 1),
                R(6, RelicKind.Watchtower, Me, 2), R(9, RelicKind.Chameleon, Me, null)),
            Seat(P3, SimulEndgameRole.Loser, 4, R(22, RelicKind.WarDrum, P3, 0)),
        ],
        [P1, P2]);

    /// <summary>胜者版的清算输入（本机第 2 名）。</summary>
    public static SimulEndgameInput WinnerInput() => new(
        [
            Seat(P1, SimulEndgameRole.Winner, 1, R(20, RelicKind.Banner, P1, 0), R(21, RelicKind.Command, P1, 1)),
            Seat(Me, SimulEndgameRole.Winner, 2,
                R(3, RelicKind.WarDrum, Me, 0, carried: true, insured: true), R(4, RelicKind.Watchtower, Me, 1, carried: true, insured: true),
                R(5, RelicKind.Command, Me, 2, carried: true), R(6, RelicKind.Chameleon, Me, 3), R(7, RelicKind.WarDrum, Me, 4), R(8, RelicKind.Watchtower, Me, null)),
            Seat(P2, SimulEndgameRole.Loser, 3,
                R(10, RelicKind.Banner, P2, 0), R(11, RelicKind.WarDrum, P2, 1), R(12, RelicKind.Command, P2, 2),
                R(13, RelicKind.Chameleon, P2, null), R(16, RelicKind.Watchtower, P2, 3), R(17, RelicKind.Command, P2, 5)),
            new SimulEndgameSeat(P3, SimulEndgameRole.Resigned,
                [R(14, RelicKind.Watchtower, P3, 0), R(15, RelicKind.WarDrum, P3, 2), R(18, RelicKind.Chameleon, P3, null)], [14], RelicPlayerOutcome.Resigned(4, 9)),
        ],
        [P1, Me]);

    /// <summary>败者版：本机的保留（缺省 = 当前安全槽）。</summary>
    public static SimulEndgamePending RetainPending()
    {
        SimulEndgameSeat me = LoserInput().Seat(Me);
        return new SimulEndgamePending(Me, SimulEndgameStep.Retain, SimulEndgame.MaxRetained, me.Held, SimulEndgame.DefaultRetain(me));
    }

    /// <summary>胜者版：本机的带出。</summary>
    public static SimulEndgamePending CarryOutPending()
    {
        SimulEndgameSeat me = WinnerInput().Seat(Me);
        return new SimulEndgamePending(Me, SimulEndgameStep.CarryOut, Math.Min(SimulEndgame.MaxCarriedOut, me.Held.Length), me.Held, []);
    }

    /// <summary>胜者版的公共奖池（败者按缺省保留）。</summary>
    public static ImmutableArray<SimulEndgameRelic> Pool() =>
        SimulEndgame.Pool(WinnerInput(), ImmutableDictionary<PlayerId, ImmutableArray<int>>.Empty);

    /// <summary>第一名（AI）的挑选：按 AI 规则从奖池取满 3 件。</summary>
    public static ImmutableArray<int> FirstPicks() => SimulEndgameAi.Picks(Pool(), SimulEndgame.PickQuota(0));

    /// <summary>胜者版：本机的挑选（第一名挑完之后剩下的件）。</summary>
    public static SimulEndgamePending PickPending()
    {
        ImmutableArray<int> taken = FirstPicks();
        ImmutableArray<SimulEndgameRelic> remaining = [.. Pool().Where(r => !taken.Contains(r.Id))];
        return new SimulEndgamePending(Me, SimulEndgameStep.Pick, Math.Min(SimulEndgame.PickQuota(1), remaining.Length), remaining, []);
    }

    /// <summary>胜者版的清算报告：本机按预选带出与挑选，其余按 AI 规则。</summary>
    public static SimulEndgameReport Report()
    {
        SimulEndgameInput input = WinnerInput();
        var choices = new SimulEndgameChoices(
            ImmutableSortedDictionary<PlayerId, ImmutableArray<int>>.Empty,
            ImmutableSortedDictionary<PlayerId, ImmutableArray<int>>.Empty
                .Add(P1, SimulEndgameAi.CarryOut(input.Seat(P1).Held))
                .Add(Me, SimulEndgamePanel.Preselect(CarryOutPending())),
            ImmutableSortedDictionary<PlayerId, ImmutableArray<int>>.Empty
                .Add(P1, FirstPicks())
                .Add(Me, SimulEndgamePanel.Preselect(PickPending())));
        return SimulEndgame.Settle(input, choices);
    }

    /// <summary>示例总结里"结算后"的档案（只在内存里）。</summary>
    public static RelicProfile ProfileAfter() => new()
    {
        Points = 9,
        Inventory = ImmutableSortedDictionary<RelicKind, int>.Empty
            .Add(RelicKind.WarDrum, 3).Add(RelicKind.Command, 2).Add(RelicKind.Watchtower, 2).Add(RelicKind.Chameleon, 1),
    };

    private static SimulEndgameRelic R(int id, RelicKind kind, PlayerId holder, int? slot, bool carried = false, bool insured = false) =>
        new(id, kind, holder, slot, carried, insured);

    private static SimulEndgameSeat Seat(PlayerId player, SimulEndgameRole role, int rank, params SimulEndgameRelic[] held) =>
        new(player, role, [.. held], [], RelicPlayerOutcome.Finished(rank));
}
