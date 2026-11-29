using Siege.Core.Board;
using Siege.Core.Determinism;
using Siege.Core.PieceRelics;
using Siege.Core.Simul;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>openspec/specs/simultaneous-round —— Requirement: 地图信物与来源格（simul-b J1 / J2；v0.1 §11.2；Q04、L3、L4、L7）。算例 F1、F3 取自 design.md。</summary>
/// <remarks>变异记录（B1 实跑，只跑 Simul 测试）：M2 失地不移除 → 红 3（失地立即移除并变成中立、重新占领算新的取得、临时槽的百变失地）；M10 取得回合记成上一回合 → 红 3（占据来源格即取得、重新占领算新的取得、本回合新取得不加成）。</remarks>
public sealed class 地图信物与来源格Tests
{
    [Fact]
    public void 沿用小图节奏预告与落位()
    {
        // 第 3 回合开始预告、第 4 回合开始落位；预告与现有 RelicSpawner 在同一时刻盘面上的结果相同（子流 relic-spawn:4）；正式盘面不写信物层。
        SimulFlow flow = Started(2);
        flow.Play(P0, "C3");
        flow.Play(P1, "K10");
        Assert.Equal(3, flow.Round);

        SimulRelicsView atThree = flow.Relics();
        RelicForecast forecast = Assert.IsType<RelicForecast>(atThree.Forecast);
        RelicForecast? expected = RelicSpawner.Forecast(flow.RoundStartBoard, new BirthBoardArea(flow.Map), flow.Seed, 3, 2, unclaimedOnBoard: 0);
        Assert.Equal(expected, forecast);
        Assert.Equal(4, forecast.LandingRound);
        Assert.Equal(RelicSpawner.BatchSize(2, 0), forecast.Slots.Length);
        Assert.Empty(atThree.OnMap);

        flow.Play(P0, "E3");
        Assert.Equal(4, flow.Round);
        SimulRelicsView atFour = flow.Relics();
        Assert.Null(atFour.Forecast);
        Assert.Equal(forecast.Slots.Select(s => (s.Cell, s.Kind)), atFour.OnMap.Select(r => (r.Cell, r.Kind)));
        Assert.All(atFour.OnMap, r => Assert.Null(r.Holder));
        Assert.False(flow.Board.HasRelics);
        Assert.False(flow.PublicView().Board.HasRelics);

        // 不经测试接缝：第 4 回合起全图可部署，P0 部署到落位的那一格即取得。
        SimulMapRelic landed = Assert.Single(atFour.OnMap);
        SimulRoundReport four = flow.Play(P0, landed.Cell.ToNotation());
        Assert.Equal(atFour.OnMap, four.RelicsLanded);
        SimulRelicChange acquired = Assert.Single(four.ChangesOf(landed.Id));
        Assert.Equal((SimulRelicChangeKind.Acquired, P0), (acquired.Change, acquired.Player));
        Assert.Equal((P0, 4), (flow.Relics().OnMap.Single().Holder, flow.Relics().OnMap.Single().AcquiredRound));
    }

    [Fact]
    public void 占据来源格即取得()
    {
        // F1 前半：第 4 回合信物落在 X = E5；P0 第 5 回合部署到 X → 取得回合 5，放进持有列表末尾，不自动装槽。
        SimulFlow flow = Started(2, round: 5, order: [P0, P1]);
        int id = flow.Debug.LandRelic("E5", RelicKind.Command);
        SimulRoundReport report = flow.Play(P0, "E5");

        SimulRelicChange change = Assert.Single(report.ChangesOf(id));
        Assert.Equal((SimulRelicChangeKind.Acquired, P0), (change.Change, change.Player));
        SimulMapRelic relic = Assert.Single(flow.Relics().OnMap);
        Assert.Equal((P0, 5), (relic.Holder, relic.AcquiredRound));
        Assert.Equal([id], flow.Loadout(P0).List);
        Assert.Null(flow.Loadout(P0).Relic(id).Slot);
        Assert.Equal(1, flow.Loadout(P0).HeldCount);
        Assert.Equal(0, flow.Loadout(P1).HeldCount);
    }

    [Fact]
    public void 失地立即移除并变成中立()
    {
        // F3：P0 持有 X = E5 的战鼓并装在安全槽 0；第 7 回合 E5 被 P1 围杀 → 战鼓从安全槽移除、变成中立。
        SimulFlow flow = F3();
        Assert.True(flow.Loadout(P0).Slots[0].IsSafe);
        int id = flow.Loadout(P0).Slots[0].RelicId!.Value;

        SimulRoundReport seven = flow.Play(P1, "E6");
        Assert.Null(flow.OwnerAt("E5"));
        SimulRelicChange lost = Assert.Single(seven.ChangesOf(id));
        Assert.Equal((SimulRelicChangeKind.Lost, P0), (lost.Change, lost.Player));
        Assert.Null(flow.Loadout(P0).Slots[0].RelicId);
        Assert.Equal(0, flow.Loadout(P0).HeldCount);
        SimulMapRelic relic = Assert.Single(flow.Relics().OnMap);
        Assert.Null(relic.Holder);
        Assert.Null(relic.AcquiredRound);
    }

    [Fact]
    public void 重新占领算新的取得()
    {
        // F3 后半 / L3：第 8 回合 P1 部署到 E5 → 归 P1，取得回合 8；第 9 回合起装槽才对 P1 生效。
        SimulFlow flow = F3();
        int id = flow.Loadout(P0).Slots[0].RelicId!.Value;
        flow.Play(P1, "E6");
        SimulRoundReport eight = flow.Play(P1, "E5");

        Assert.Equal((SimulRelicChangeKind.Acquired, P1), (Assert.Single(eight.ChangesOf(id)).Change, Assert.Single(eight.ChangesOf(id)).Player));
        Assert.Equal(9, flow.Round);
        Assert.Equal(8, flow.Loadout(P1).Relic(id).AcquiredRound);
        flow.Equip(P1, id, 0);
        Assert.True(flow.Loadout(P1).Relic(id).Effective);
    }

    [Fact]
    public void 排名信物数取持有件数()
    {
        // L7：终局排名的"信物数"取持有件数（列表 + 插槽），不读盘面信物层。
        SimulFlow flow = Started(2, f =>
        {
            f.Debug.Stones(P0, "C3", "E3");
        });
        flow.Debug.GrantRelic(P0, "C3", RelicKind.WarDrum, 0);
        int equipped = flow.Debug.GrantRelic(P0, "E3", RelicKind.Command, 0);
        flow.Equip(P0, equipped, 2);
        flow.SubmitRestEmpty();
        flow.ResolveRound();

        SimulResult result = Assert.IsType<SimulResult>(flow.Result);
        Assert.Equal(SimulEndReason.NoDeployRound, result.Reason);
        Assert.Equal(2, result.Of(P0).Input.HeldRelics);
        Assert.Equal(0, result.Of(P1).Input.HeldRelics);
    }

    [Fact]
    public void 同种子同决策信物逐回合相同()
    {
        // 刷新只消费 relic-spawn:<落位回合>；两局同种子同决策，信物视图逐回合相同，且与掷骰 / 征召子流互不扰动。
        static string Run(GameSeed seed)
        {
            SimulFlow flow = Started(2, seed: seed);
            var log = new List<string>();
            foreach (string cell in new[] { "C3", "E3", "G3", "J3", "C5" })
            {
                flow.Play(P0, cell);
                SimulRelicsView v = flow.Relics();
                log.Add($"{flow.Round}:{string.Join(",", v.OnMap)}|{v.Forecast?.LandingRound}:{string.Join(",", v.Forecast?.Slots ?? [])}|r{flow.Hands.RecruitStreamConsumed}");
            }

            return string.Join("\n", log);
        }

        Assert.Equal(Run(Seed), Run(Seed));
    }

    /// <summary>F3 局面（2 人局，第 7 回合，顺位 P0、P1）：P0 在 E5 有一个单位、持有它的战鼓（第 6 回合取得）并装在安全槽 0；P1 在 D5、F5、E4 围住 E5，只差 E6。</summary>
    private static SimulFlow F3()
    {
        SimulFlow flow = Started(2, f =>
        {
            f.Debug.Stones(P0, "E5");
            f.Debug.Stones(P1, "D5", "F5", "E4");
        }, round: 7, order: [P0, P1]);
        int id = flow.Debug.GrantRelic(P0, "E5", RelicKind.WarDrum, 6);
        flow.Equip(P0, id, 0);
        return flow;
    }
}
