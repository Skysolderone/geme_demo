using Siege.Core.Board;
using Siege.Core.Simul;

namespace Siege.Core.Tests.Simul;

/// <summary>新玩法信物（simul-b）测试的小工具。夹具图与建局沿用 <see cref="SimulFixtures"/>。</summary>
internal static class SimulRelicFixtures
{
    /// <summary>某玩家此刻的信物配置。</summary>
    internal static SimulLoadoutView Loadout(this SimulFlow flow, PlayerId player) => flow.LoadoutOf(player);

    /// <summary><paramref name="player"/> 部署 <paramref name="cells"/>（普通单位），其余参赛玩家提交 0 枚，结算本回合。</summary>
    internal static SimulRoundReport Play(this SimulFlow flow, PlayerId player, params string[] cells)
    {
        flow.Submit(player, cells);
        flow.SubmitRestEmpty();
        return flow.ResolveRound();
    }

    /// <summary>装槽（经本人准备句柄）。</summary>
    internal static void Equip(this SimulFlow flow, PlayerId player, int relicId, int slot) => flow.PrepFor(player).Equip(relicId, slot);

    /// <summary>某信物在报告里的变化记录（按记录先后）。</summary>
    internal static IEnumerable<SimulRelicChange> ChangesOf(this SimulRoundReport report, int relicId) => report.RelicChanges.Where(c => c.RelicId == relicId);
}
