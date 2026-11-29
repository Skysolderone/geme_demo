using System.Collections.Immutable;
using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Core.Simul;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>openspec/specs/simultaneous-round —— Requirement: 军旗调序（simul-b J3；v0.1 §6.3、§6.4；Q05、L5）。算例 F6 取自 design.md。</summary>
/// <remarks>变异记录（B1 实跑）：M4 同一人的军旗按编号而非槽位顺序 → 红 1（同一人的军旗按槽位顺序逐件应用）；M6 按玩家编号而非基础顺位逐人应用 → 红 1（两人的军旗按基础顺位逐件应用）。</remarks>
public sealed class 军旗调序Tests
{
    [Fact]
    public void 军旗前移一位()
    {
        // F6：基础顺位 P1 > P2 > P0，P0 装着 1 件生效的军旗 → 最终 P1 > P0 > P2；顺位形成过程列出这一步，并写进本回合报告。
        SimulFlow flow = Ranked();
        int banner = flow.Debug.GrantRelic(P0, "K10", RelicKind.Banner, 0);
        flow.Equip(P0, banner, 2);
        flow.Play(P1, "C5");

        SimulOrderFormation formation = Assert.IsType<SimulOrderFormation>(flow.Relics().OrderFormation);
        Assert.Equal([P1, P2, P0], formation.Base);
        SimulOrderStep step = Assert.Single(formation.Steps);
        Assert.Equal((P0, banner, 2, true), (step.Player, step.RelicId, step.Slot, step.Moved));
        Assert.Equal([P1, P0, P2], formation.Final);
        Assert.Equal(formation.Final, flow.Order);

        SimulRoundReport report = flow.Play(P1, "E5");
        Assert.Same(formation, report.OrderFormation);
        Assert.Equal(formation.Final, report.Order);
    }

    [Fact]
    public void 同一人的军旗按槽位顺序逐件应用()
    {
        // P0 两件军旗：后取得的 b 装在槽 0、先取得的 a 装在槽 3 → 过程先 b 后 a（槽位顺序，不是编号顺序）；P1 > P2 > P0 → P1 > P0 > P2 → P0 > P1 > P2。
        SimulFlow flow = Ranked();
        int a = flow.Debug.GrantRelic(P0, "K10", RelicKind.Banner, 0);
        int b = flow.Debug.GrantRelic(P0, "H10", RelicKind.Banner, 0);
        flow.Equip(P0, a, 3);
        flow.Equip(P0, b, 0);
        flow.Play(P1, "C5");

        SimulOrderFormation formation = flow.Relics().OrderFormation!;
        Assert.Equal([b, a], formation.Steps.Select(s => s.RelicId));
        Assert.Equal([0, 3], formation.Steps.Select(s => s.Slot));
        Assert.Equal([P1, P0, P2], formation.Steps[0].After);
        Assert.Equal([P0, P1, P2], formation.Final);
    }

    [Fact]
    public void 两人的军旗按基础顺位逐件应用()
    {
        // F6 后半：基础 B > C > A，C、A 各一件 → 先 C（C > B > A）再 A（C > A > B）。按玩家编号先 A 后 C 会得到 B > C > A，不同。
        PlayerId a = P0, b = P1, c = P2;
        ImmutableArray<PlayerId> @base = [b, c, a];
        SimulOrderFormation formation = SimulRelicRules.ApplyBanners(@base, p => p == a ? [(0, 7)] : p == c ? [(1, 3)] : []);

        Assert.Equal([c, a], formation.Steps.Select(s => s.Player));
        Assert.Equal([c, b, a], formation.Steps[0].After);
        Assert.Equal([c, a, b], formation.Final);
        Assert.Equal(@base, formation.Base);
    }

    [Fact]
    public void 已在第一位不动()
    {
        SimulOrderFormation formation = SimulRelicRules.ApplyBanners([P1, P0], p => p == P1 ? [(0, 1), (1, 2)] : []);
        Assert.All(formation.Steps, s => Assert.False(s.Moved));
        Assert.Equal([P1, P0], formation.Final);
        Assert.Equal(2, formation.Steps.Length);
    }

    [Fact]
    public void 回合中途换入军旗本回合不重排()
    {
        // L5：回合开始之后换入的军旗，本回合顺位不变；下回合开始才应用。
        SimulFlow flow = Ranked();
        int banner = flow.Debug.GrantRelic(P0, "K10", RelicKind.Banner, 0);
        flow.Play(P1, "C5");
        ImmutableArray<PlayerId> order = flow.Order;
        Assert.Equal([P1, P2, P0], order);

        flow.Equip(P0, banner, 0);
        Assert.Equal(order, flow.Order);
        Assert.Empty(flow.Relics().OrderFormation!.Steps);
        flow.Play(P1, "E5");
        Assert.Equal(P0, Assert.Single(flow.Relics().OrderFormation!.Steps).Player);
    }

    /// <summary>3 人局第 1 回合：P1 单位最多、P2 次之、P0 最少，第 1 回合结束后势力 P1 > P2 > P0（第 2 回合的基础顺位）。</summary>
    private static SimulFlow Ranked() => Started(3, f =>
    {
        f.Debug.Stones(P1, "C3", "D3", "E3", "F3", "G3", "H3");
        f.Debug.Stones(P2, "C8", "D8", "E8");
        f.Debug.Stones(P0, "K10", "H10");
    });
}
