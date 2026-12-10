using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Core.Simul;
using Siege.Presentation.Hud;
using Siege.Presentation.Text;
using static Siege.Core.Tests.Simul.SimulCarryFixtures;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>
/// Requirement：新玩法带入与关窗提示（simul-c C3-S1；N1、M3、M6）。带入面板的新玩法说明、带入件在信物面板里的"带入"标记、关窗提示按阶段给出的文案。
/// 面板本身复用经典的带入面板（Godot 侧，经典说明逐字不变由经典截图逐字节对比守住）。
/// </summary>
public sealed class 新玩法带入与关窗提示Tests
{
    [Fact]
    public void 带入面板说明换成新玩法版()
    {
        string rules = SimulTexts.SupplyRules;
        Assert.Contains("至多带入 5 件", rules, StringComparison.Ordinal);
        Assert.Contains("至多 2 件勾为保险", rules, StringComparison.Ordinal);
        Assert.Contains("保险件放进安全槽 1、2，其余依次放进槽 3–5", rules, StringComparison.Ordinal);
        Assert.Contains("第一名 3 件、第二名 2 件", rules, StringComparison.Ordinal);
        Assert.Contains("中途退出只归还带入时勾了保险的件", rules, StringComparison.Ordinal);
        Assert.Contains("新玩法不发补给点", rules, StringComparison.Ordinal);

        // 经典说明里对新玩法不成立的两句不出现。
        Assert.DoesNotContain("挂到", rules, StringComparison.Ordinal);
        Assert.DoesNotContain("按名次带出补给点", rules, StringComparison.Ordinal);
    }

    [Fact]
    public void 带入面板信物说明换成新玩法版()
    {
        // 新玩法的信物效果是插槽式的（SimulRelicRules 的未校准初值）；经典说明（CarryTexts.Effect）逐字不变，两者每种都不同。
        Assert.Equal("装在插槽里生效：冲突时本人每个投入的单位战力 +1（按槽位顺序触发）", SimulTexts.RelicEffect(RelicKind.WarDrum));
        Assert.Equal("装在插槽里生效：每回合部署上限 +1", SimulTexts.RelicEffect(RelicKind.Command));
        Assert.Equal("装在插槽里生效：征召展示 +1、可选 +1（回合开始时读）", SimulTexts.RelicEffect(RelicKind.Watchtower));
        Assert.Equal("装在插槽里生效：临时槽 +1", SimulTexts.RelicEffect(RelicKind.Chameleon));
        Assert.Equal("装在插槽里生效：本人结算顺位前移 1 位（回合开始时读），冲突战力 ×2（按槽位顺序），终局奖池额度 +1，稀有", SimulTexts.RelicEffect(RelicKind.Banner));
        foreach (RelicKind kind in RelicKinds.Order)
        {
            string text = SimulTexts.RelicEffect(kind);
            Assert.NotEqual(CarryTexts.Effect(kind), text);
            foreach (string word in new[] { "棋盘", "棋子", "大回合", "棋串", "军势" })
            {
                Assert.DoesNotContain(word, text, StringComparison.Ordinal);
            }
        }

        Assert.Equal(
            ["持物棋子基础军势 +3", "所在棋串位置加值 + 棋串棋子数 / 2", "持物棋子按岩台覆盖（四方向直线距离 2）", "协同计数多算 1 种类型，所在棋串位置加值 +2", "所在棋串倍率指数 +1（×1.5），稀有"],
            new[] { RelicKind.WarDrum, RelicKind.Command, RelicKind.Watchtower, RelicKind.Chameleon, RelicKind.Banner }.Select(CarryTexts.Effect));
        Assert.Throws<ArgumentOutOfRangeException>(() => SimulTexts.RelicEffect((RelicKind)99));
    }

    [Fact]
    public void 带入件名字加带入标记()
    {
        // G1 的入槽：保险件在安全槽 1，非保险件在槽 3；面板里分别标"带入·保"与"带入"。地图信物不加标记。
        SimulFlow flow = Started(2, options: Carry((P0, CarryList(Insured(RelicKind.WarDrum), Plain(RelicKind.Command)))));
        SimulRelicPanelView panel = SimulRelicPanel.Build(flow.Relics(), P0, P0, editable: true);
        int drum = flow.IdOf(P0, RelicKind.WarDrum);
        int command = flow.IdOf(P0, RelicKind.Command);
        Assert.Equal($"#{drum} 战鼓（带入·保）", panel.Slots[0].Relic!.NameText);
        Assert.Equal($"#{command} 号令（带入）", panel.Slots[2].Relic!.NameText);

        var mapRelic = new SimulHeldRelic(9, RelicKind.Watchtower, Coord.Parse("C5"), 3, null, false, false);
        Assert.Equal("#9 望台", SimulTexts.HeldRelicName(mapRelic));
        Assert.Equal("#4 军旗（带入）", SimulTexts.EndgameRelicName(R(4, RelicKind.Banner, P0, carried: true)));
    }

    [Fact]
    public void 关窗提示按阶段给出()
    {
        Assert.Equal(SimulQuitStage.InMatch, SimulEndgamePanel.QuitStage(over: false, active: true));
        Assert.Equal(SimulQuitStage.Resigned, SimulEndgamePanel.QuitStage(over: false, active: false));
        Assert.Equal(SimulQuitStage.Settling, SimulEndgamePanel.QuitStage(over: true, active: false));
        Assert.Equal(SimulQuitStage.Settling, SimulEndgamePanel.QuitStage(over: true, active: true));

        Assert.Equal("现在退出按中途退出处理：只归还带入时勾了保险的 1 件（战鼓），其余带入件和局内取得的信物都不计。确认退出？",
            SimulTexts.QuitWarning(SimulQuitStage.InMatch, [RelicKind.WarDrum]));
        Assert.Equal("现在退出按中途退出处理：带入件和局内取得的信物都不计（本局没有勾保险的带入件）。确认退出？",
            SimulTexts.QuitWarning(SimulQuitStage.InMatch, []));
        Assert.StartsWith("你已认输，要等对局结束才按认输时的安全槽结算；现在退出按中途退出处理，只归还带入时勾了保险的 2 件（战鼓、军旗）",
            SimulTexts.QuitWarning(SimulQuitStage.Resigned, [RelicKind.WarDrum, RelicKind.Banner]), StringComparison.Ordinal);
        Assert.StartsWith("信物清算还没完成；现在退出按中途退出处理，", SimulTexts.QuitWarning(SimulQuitStage.Settling, []), StringComparison.Ordinal);
    }

    [Fact]
    public void 带入与关窗文案不含禁用词()
    {
        string[] texts =
        [
            SimulTexts.SupplyRules,
            .. Enum.GetValues<SimulQuitStage>().SelectMany(s => new[] { SimulTexts.QuitWarning(s, []), SimulTexts.QuitWarning(s, [RelicKind.Command]) }),
        ];
        Assert.All(texts, t => Assert.DoesNotContain("棋盘", t, StringComparison.Ordinal));
        Assert.All(texts, t => Assert.DoesNotContain("棋子", t, StringComparison.Ordinal));
        Assert.All(texts, t => Assert.DoesNotContain("大回合", t, StringComparison.Ordinal));
    }
}
