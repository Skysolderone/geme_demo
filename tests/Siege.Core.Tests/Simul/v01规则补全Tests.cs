using System.Collections.Immutable;
using Siege.Core.Batch;
using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Core.Recruit;
using Siege.Core.Simul;
using Siege.Presentation.Hand;
using Siege.Presentation.Hud;
using Siege.Presentation.Text;
using Siege.Presentation.Visibility;
using static Siege.Core.Tests.Simul.SimulCarryFixtures;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>
/// Stage 1 补全验收测试：v0.1 信物槽位顺序冲突链、军旗奖池额度反超、手牌全公开、活形锁定着色与 1 气威胁投影、局外 5 槽直配。
/// </summary>
public sealed class v01规则补全Tests
{
    [Fact]
    public void 信物按槽位顺序触发_先加后乘与先乘后加结果不同()
    {
        // P0: 槽 0 战鼓(+1)、槽 1 军旗(×2) → 基础 2 + 战鼓 1 = 3，再 ×2 = 6。
        // P1: 槽 0 军旗(×2)、槽 1 战鼓(+1) → 基础 2 × 2 = 4，再 +1 = 5。
        SimulFlow flow = Started(2, round: 5, order: [P0, P1]);
        int p0Drum = flow.Debug.GrantRelic(P0, "J9", RelicKind.WarDrum, 4);
        int p0Banner = flow.Debug.GrantRelic(P0, "J10", RelicKind.Banner, 4);
        flow.Equip(P0, p0Drum, 0);
        flow.Equip(P0, p0Banner, 1);

        int p1Banner = flow.Debug.GrantRelic(P1, "K9", RelicKind.Banner, 4);
        int p1Drum = flow.Debug.GrantRelic(P1, "K10", RelicKind.WarDrum, 4);
        flow.Equip(P1, p1Banner, 0);
        flow.Equip(P1, p1Drum, 1);

        flow.Submit(P0, "E5");
        flow.Submit(P1, "E5");
        SimulConflict conflict = Assert.Single(flow.ResolveRound().Conflicts);

        SimulConflictEntrant e0 = conflict.EntrantOf(P0);
        SimulConflictEntrant e1 = conflict.EntrantOf(P1);
        Assert.Equal(6, e0.Power);
        Assert.Equal(5, e1.Power);
        Assert.Equal(P0, conflict.Winner);
        Assert.Equal(["base", "add", "mul"], e0.Steps.Select(s => s.Op));
        Assert.Equal(["base", "mul", "add"], e1.Steps.Select(s => s.Op));
    }

    [Fact]
    public void 军旗提供奖池额度_第二名可反超第一名且不回溯整理()
    {
        // 4 人局：P0 第一名（无军旗，基础额度 3），P1 第二名（终局有 2 件生效装槽军旗，额度 2 + 2 = 4 > 3）。
        // 奖池 7 件：P0 先按名次挑 3 件，P1 后挑 4 件，最终 P1 挑选件数反超 P0。
        SimulEndgameSeat p0 = new(P0, SimulEndgameRole.Winner,
            [R(1, RelicKind.WarDrum, P0, 0), R(2, RelicKind.Banner, P0, null)], [], RelicPlayerOutcome.Finished(1)); // 列表中军旗不加额度
        SimulEndgameSeat p1 = new(P1, SimulEndgameRole.Winner,
            [
                new SimulEndgameRelic(3, RelicKind.Banner, P1, 0, true, true) { EffectiveAtEnd = true },
                new SimulEndgameRelic(4, RelicKind.Banner, P1, 1, true, true) { EffectiveAtEnd = true },
                new SimulEndgameRelic(5, RelicKind.Banner, P1, 2, false, false) { EffectiveAtEnd = false }, // 本回合才得，不生效
            ], [], RelicPlayerOutcome.Finished(2));
        SimulEndgameSeat p2 = Seat(P2, SimulEndgameRole.Loser,
            R(10, RelicKind.WarDrum, P2, 2), R(11, RelicKind.Command, P2, 3), R(12, RelicKind.Watchtower, P2, 4), R(13, RelicKind.Chameleon, P2, null));
        SimulEndgameSeat p3 = Seat(P3, SimulEndgameRole.Loser,
            R(14, RelicKind.WarDrum, P3, 2), R(15, RelicKind.Command, P3, 3), R(16, RelicKind.Watchtower, P3, 4));

        Assert.Equal(3, SimulEndgame.PickQuota(0, p0));
        Assert.Equal(4, SimulEndgame.PickQuota(1, p1));

        var input = new SimulEndgameInput([p0, p1, p2, p3], [P0, P1]);
        var choices = SimulEndgameChoices.Empty
            .WithCarryOut(P0, 1)
            .WithCarryOut(P1, 3) // 即使带出阶段不带走全部军旗，额度仍按终局有效配置
            .WithPicks(P0, 10, 11, 12, 13)
            .WithPicks(P1, 10, 13, 14, 15, 16);

        SimulEndgameReport report = SimulEndgame.Settle(input, choices);
        Assert.Equal(3, report.Of(P0).Picked.Length);
        Assert.Equal(4, report.Of(P1).Picked.Length);
        Assert.Empty(report.Vanished);
    }

    [Fact]
    public void 真实对局终局军旗额度按生效装槽计数()
    {
        SimulFlow flow = Started(2, options: Carry((P1, CarryList(Insured(RelicKind.Banner), Insured(RelicKind.Banner)))));
        // P0 落一子取得更高势力，P1 带入 2 件生效军旗（取得回合 0）但第 2 回合零部署输掉
        flow.Play(P0, "C3");
        flow.EndByNoDeploy();

        // P0 为胜者（第 1 名），P1 为败者；换一个局面让 P0 带 2 军旗获胜看 Pending 额度
        SimulFlow flowWin = Started(2, options: Carry((P0, CarryList(Insured(RelicKind.Banner), Insured(RelicKind.Banner)))));
        flowWin.Debug.Stones(P1, "K10");
        int b1 = flowWin.LoadoutOf(P0).Held.First(h => h.Kind == RelicKind.Banner).Id;
        Assert.True(b1 >= 0);
        flowWin.Play(P0, "C3", "C5", "E3");
        flowWin.EndByNoDeploy();

        SimulEndgamePending? mine = SimulEndgameAi.Advance(flowWin.Endgame!, new HashSet<PlayerId> { P1 });
        Assert.NotNull(mine);
        Assert.Equal(SimulEndgameStep.CarryOut, mine!.Step);
        flowWin.Endgame!.Submit(P0, [b1]);
        // P1 没有任何入池件，所以奖池为空；若 P1 有 5 件，额度应为 3 + 2 = 5
        Assert.Equal(5, SimulEndgame.PickQuota(0, flowWin.Endgame.Input.Seat(P0)));
    }

    [Fact]
    public void 对手手牌数量全公开且不含本回合暂放()
    {
        SimulFlow flow = Started(2);
        SimulPrep prep0 = flow.PrepFor(P0);
        RecruitPanelView panel0 = prep0.EnterRecruit();
        PieceType picked = panel0.Candidates[0].Type;
        prep0.Pick(0);
        prep0.Stage(new Placement(Coord.Parse("C3"), picked));

        SimulPublicView pub = flow.PublicView();
        SimulSeatView seat0 = pub.Seats.First(s => s.Player == P0);
        Assert.True(seat0.HandCounts.TryGetValue(picked, out int count) && count >= 1);

        SimulViewerPayload payloadP1 = flow.PublishFor(P1);
        var worldP1 = ViewerWorld.Build(P1, payloadP1.View, payloadP1.Supplement, payloadP1.OwnHand, payloadP1.OwnPreview);
        SimulHandInfoPanelView view = SimulHandInfoPanelView.Build(worldP1, payloadP1.PublicHandCounts);
        SimulOpponentHandAreaView p0InP1 = Assert.Single(view.Opponents);
        Assert.Equal(seat0.HandCounts.Values.Sum(), p0InP1.TotalCount);
        Assert.Contains(p0InP1.Rows, r => r.Type == picked && r.Count == count);
    }

    [Fact]
    public void 活形锁定格着色与一气威胁在投影中直接给出()
    {
        SimulFlow flow = Started(2, f =>
        {
            // P1 在角上形成一气孤子（非活形）；在另一角给 P0 形成 2 眼活形
            f.Debug.Stones(P0, "C4", "C5", "D3", "D5", "E3", "E4", "E5");
            f.Debug.Stones(P1, "K10");
            f.Debug.Stones(P0, "J10", "K9");
        }, round: 4);

        SimulViewerPayload payload = flow.PublishFor(P0);
        Assert.Contains(payload.UrgentThreatCells, t => t.Owner == P1 && t.Cell == Coord.Parse("K10"));
        // 若有活形锁定格，LockedTerritory 的所有者全部为对应玩家
        foreach (KeyValuePair<Coord, PlayerId> kv in payload.LockedTerritory)
        {
            Assert.Equal(P0, kv.Value);
        }
    }

    [Fact]
    public void 局外五槽直接配置可指定槽号与顺序()
    {
        var picker = new SimulCarrySlotPicker();
        picker.PlaceInSlot(1, RelicKind.Banner);     // 安全槽 2（下标 1）
        picker.PlaceInSlot(4, RelicKind.WarDrum);    // 槽 5（下标 4）
        picker.PlaceInSlot(2, RelicKind.Command);    // 槽 3（下标 2）

        RelicLoadout loadout = picker.Loadout;
        ImmutableArray<int?> slots = picker.ExplicitSlots;
        Assert.Equal([1, 2, 4], slots.Select(s => s!.Value));
        Assert.True(loadout.Items[0].Insured);
        Assert.False(loadout.Items[1].Insured);

        var options = new SimulOptions
        {
            CarryIn = ImmutableSortedDictionary<PlayerId, RelicLoadout>.Empty.Add(P0, loadout),
            CarrySlots = ImmutableSortedDictionary<PlayerId, ImmutableArray<int?>>.Empty.Add(P0, slots),
        };
        SimulFlow flow = Started(2, options: options);
        SimulLoadoutView view = flow.LoadoutOf(P0);
        Assert.Null(view.Slots[0].RelicId);
        Assert.Equal(RelicKind.Banner, view.Relic(view.Slots[1].RelicId!.Value).Kind);
        Assert.Equal(RelicKind.Command, view.Relic(view.Slots[2].RelicId!.Value).Kind);
        Assert.Null(view.Slots[3].RelicId);
        Assert.Equal(RelicKind.WarDrum, view.Relic(view.Slots[4].RelicId!.Value).Kind);
    }

    [Fact]
    public void 新玩法文案不含禁用词()
    {
        string[] texts =
        [
            SimulTexts.HandInfoTitle,
            SimulTexts.HandInfoNote,
            SimulTexts.HandCountSummary(3),
            SimulTexts.RelicHint,
            SimulTexts.SupplyRules,
            .. RelicKinds.Order.Select(SimulTexts.RelicEffect),
        ];
        foreach (string word in new[] { "棋盘", "棋子", "大回合" })
        {
            Assert.All(texts, t => Assert.DoesNotContain(word, t, StringComparison.Ordinal));
        }
    }
}
