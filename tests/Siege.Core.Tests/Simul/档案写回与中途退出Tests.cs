using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Core.Simul;
using Siege.Core.Tests.PieceRelics;
using static Siege.Core.Tests.Simul.SimulCarryFixtures;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>
/// Requirement：档案写回与中途退出（simul-c J2 / J3 第 6–7 步；M1、M3、M6、M8）。算例 G9、G10 取自 design.md。
/// 档案一律用临时文件（<see cref="TempRelicProfile"/>），只经 <see cref="RelicProfileStore"/> 现有的 Load / Begin / Settle / SettleAbandoned；期望 JSON 在测试内手写。
/// </summary>
public sealed class 档案写回与中途退出Tests
{
    [Fact]
    public void 开局扣库存并写在途记录()
    {
        // M1：本机清单经 Begin 校验并扣库存、写在途记录；进入对局后保险件在安全槽，AI 按本机件数带入。
        using var temp = new TempRelicProfile();
        temp.Write(TempRelicProfile.JsonV2(5, drum: 2, command: 1, watchtower: 1, banner: 1));
        RelicProfileStore store = temp.Store();
        store.Load();
        RelicLoadout mine = CarryList(Insured(RelicKind.WarDrum), Insured(RelicKind.Banner), Plain(RelicKind.Command));

        store.Begin("simul-1", mine);
        Assert.Equal((1, 0, 0, 1), (store.Current.StockOf(RelicKind.WarDrum), store.Current.StockOf(RelicKind.Command),
            store.Current.StockOf(RelicKind.Banner), store.Current.StockOf(RelicKind.Watchtower)));
        Assert.Equal("simul-1", store.Current.InFlight!.MatchId);
        Assert.Equal(mine.Items, store.Current.InFlight.Carried);

        SimulFlow flow = Started(2, options: new SimulOptions { CarryIn = RelicCarryAi.ForHumanMatch(Seed, PlayersOf(2), P0, mine) });
        Assert.Equal([RelicKind.WarDrum, RelicKind.Banner], flow.LoadoutOf(P0).Slots.Take(2).Select(s => flow.LoadoutOf(P0).Relic(s.RelicId!.Value).Kind));
        Assert.Equal(3, flow.LoadoutOf(P1).HeldCount);
        Assert.Throws<InvalidOperationException>(() => store.Begin("simul-2", RelicLoadout.Empty));   // 在途记录未结算不能再开局
    }

    [Fact]
    public void 本机胜者写回带出与挑选()
    {
        // G9 前半：本机 P0 胜，带入 [战鼓(保), 号令]；只带出战鼓（号令消失，M5）；从奖池（P1 的望台、百变）挑望台，百变消失。
        // 库存 += 带出 + 挑选 = 战鼓、望台；补给点 +0（M3）；在途记录清掉。
        using var temp = new TempRelicProfile();
        temp.Write(TempRelicProfile.JsonV2(5, drum: 1, command: 1));
        RelicProfileStore store = temp.Store();
        store.Load();
        RelicLoadout mine = CarryList(Insured(RelicKind.WarDrum), Plain(RelicKind.Command));
        store.Begin("simul-win", mine);

        SimulFlow flow = Started(2, f => f.Debug.Stones(P0, "E5"), options: Carry(
            (P0, mine),
            (P1, CarryList(Plain(RelicKind.Watchtower), Plain(RelicKind.Chameleon)))));
        flow.EndByNoDeploy();
        SimulEndgameSession endgame = flow.Endgame!;
        endgame.Submit(P1, []);
        endgame.Submit(P0, [flow.IdOf(P0, RelicKind.WarDrum)]);
        endgame.Submit(P0, [flow.IdOf(P1, RelicKind.Watchtower)]);

        Assert.True(SimulCarry.WriteBack(store, "simul-win", endgame.Report!, P0));
        Assert.Equal(TempRelicProfile.JsonV2(5, drum: 1, watchtower: 1), temp.Read());
        Assert.Null(store.Current.InFlight);
    }

    [Fact]
    public void 本机败者只写回保留件()
    {
        // G9 后半：本机 P0 判负，带入 [战鼓(保), 号令(保), 望台]；选择保留号令与望台 → 库存只增加这 2 件，战鼓入池。
        using var temp = new TempRelicProfile();
        temp.Write(TempRelicProfile.JsonV2(0, drum: 1, command: 1, watchtower: 1));
        RelicProfileStore store = temp.Store();
        store.Load();
        RelicLoadout mine = CarryList(Insured(RelicKind.WarDrum), Insured(RelicKind.Command), Plain(RelicKind.Watchtower));
        store.Begin("simul-lose", mine);

        SimulFlow flow = Started(2, f => f.Debug.Stones(P1, "E5"), options: Carry((P0, mine)));
        flow.EndByNoDeploy();
        SimulEndgameSession endgame = flow.Endgame!;
        endgame.Submit(P0, [flow.IdOf(P0, RelicKind.Command), flow.IdOf(P0, RelicKind.Watchtower)]);
        endgame.Submit(P1, []);
        endgame.Submit(P1, []);

        Assert.True(SimulCarry.WriteBack(store, "simul-lose", endgame.Report!, P0));
        Assert.Equal(TempRelicProfile.JsonV2(0, command: 1, watchtower: 1), temp.Read());
        Assert.Equal([RelicKind.WarDrum], endgame.Report!.Pool.Select(r => r.Kind));
    }

    [Fact]
    public void 同一局只结算一次()
    {
        // G9：用同一局标识再结算一次被忽略，档案逐字节不变；标识不符也被忽略。
        using var temp = new TempRelicProfile();
        temp.Write(TempRelicProfile.JsonV2(3, drum: 1));
        RelicProfileStore store = temp.Store();
        store.Load();
        RelicLoadout mine = CarryList(Insured(RelicKind.WarDrum));
        store.Begin("simul-once", mine);

        SimulFlow flow = Started(2, f => f.Debug.Stones(P0, "E5"), options: Carry((P0, mine)));
        flow.EndByNoDeploy();
        SimulEndgameReport report = 终局清算Tests.Finish(flow.Endgame!);   // 胜者一件不带出
        Assert.False(SimulCarry.WriteBack(store, "other-match", report, P0));
        Assert.Equal(TempRelicProfile.JsonV2(3, inFlight: "{\"matchId\":\"simul-once\",\"carried\":[{\"kind\":\"WarDrum\",\"insured\":true}]}"), temp.Read());

        Assert.True(SimulCarry.WriteBack(store, "simul-once", report, P0));
        string settled = temp.Read();
        Assert.Equal(TempRelicProfile.JsonV2(3), settled);
        Assert.False(SimulCarry.WriteBack(store, "simul-once", report, P0));
        Assert.Equal(settled, temp.Read());
    }

    [Fact]
    public void 中途退出只回带入时的保险件()
    {
        // G10：带入时勾了保险的 2 件（战鼓、号令）归还，其余（望台）丢失；对局中途换进安全槽的地图信物（军旗）不归还（M6）。
        using var temp = new TempRelicProfile();
        temp.Write(TempRelicProfile.JsonV2(4, drum: 1, command: 1, watchtower: 1));
        RelicProfileStore store = temp.Store();
        store.Load();
        RelicLoadout mine = CarryList(Insured(RelicKind.WarDrum), Insured(RelicKind.Command), Plain(RelicKind.Watchtower));
        store.Begin("simul-quit", mine);

        SimulFlow flow = Started(2, f => f.Debug.Stones(P0, "E5"), round: 5, options: Carry((P0, mine)));
        int banner = flow.Debug.GrantRelic(P0, "E5", RelicKind.Banner, 3);
        flow.PrepFor(P0).Unequip(0);
        flow.Equip(P0, banner, 0);
        Assert.Equal(banner, flow.SlotOf(P0, 0));

        // 关窗 / 崩溃：下次启动读到残留的在途记录，按中途退出结算。
        RelicProfileStore restarted = temp.Store();
        Assert.Equal(RelicProfileLoadStatus.Loaded, restarted.Load().Status);
        RelicInFlight abandoned = restarted.SettleAbandoned()!;
        Assert.Equal("simul-quit", abandoned.MatchId);
        Assert.Equal(TempRelicProfile.JsonV2(4, drum: 1, command: 1), temp.Read());
        Assert.Null(restarted.SettleAbandoned());
    }
}
