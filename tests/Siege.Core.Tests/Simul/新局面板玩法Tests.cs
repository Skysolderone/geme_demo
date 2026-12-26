using Siege.Core.Board;
using Siege.Core.Board.Maps;
using Siege.Core.Ai;
using Siege.Presentation.MapSelect;
using Siege.Presentation.Text;

namespace Siege.Core.Tests.Simul;

/// <summary>openspec/specs/simultaneous-round —— Requirement: 新局面板玩法（G5 / K4；A3 裁决 D1）。</summary>
/// <remarks>变异记录（A3-S1 实跑）：M23 切回经典不恢复尺寸 → 红 1（切回经典恢复原尺寸）。</remarks>
public sealed class 新局面板玩法Tests
{
    [Fact]
    public void 唯一玩法为同时部署且统一紧凑三段标识()
    {
        var model = new MapSelectModel(12345UL);
        Assert.Equal(GameMode.Simul, model.Mode);
        Assert.Equal([GameMode.Simul], MapSelectModel.ModeOptions);
        Assert.Equal(LinkMapId.Format(12345UL, model.Players), model.CurrentId);

        Assert.False(model.SelectMode(GameMode.Classic));   // 已移除经典模式：保持同时部署且标识不变
        Assert.Equal(GameMode.Simul, model.Mode);
        Assert.False(model.SelectMode(GameMode.Simul));
    }

    [Fact]
    public void 同时部署下人数种子均可自由切换()
    {
        var model = new MapSelectModel(7UL);
        Assert.True(model.SelectPlayers(2));
        Assert.True(model.Reroll(99UL));
        Assert.Equal(LinkMapId.Format(99UL, 2), model.CurrentId);
    }

    [Fact]
    public void 快速局预设套用最小地图与十五回合上限并保留难度()
    {
        var model = new MapSelectModel(7UL, NewGameChoice.Default with { Difficulty = AiDifficulty.Hard });

        Assert.True(model.ApplyQuickGamePreset());
        Assert.Equal(LinkMapId.MinPlayers, model.Players);
        Assert.Equal(AiDifficulty.Hard, model.Difficulty);
        Assert.Equal(MapSelectModel.QuickGameRoundCap, model.RoundCap);
        Assert.Equal(LinkMapId.Format(7UL, LinkMapId.MinPlayers), model.CurrentId);

        Assert.False(model.ApplyQuickGamePreset());
        Assert.Equal(MapSelectModel.QuickGameRoundCap, model.RoundCap);

        var smallest = new MapSelectModel(8UL, new NewGameChoice(GameMode.Simul, LinkMapId.MinPlayers, AiDifficulty.Standard));
        Assert.False(smallest.ApplyQuickGamePreset());
        smallest.Confirm();
        Assert.Equal(MapSelectModel.QuickGameRoundCap, smallest.RoundCap);
    }

    [Fact]
    public void 快速局回合上限随确认与回退状态保存()
    {
        var model = new MapSelectModel(7UL);
        model.Accept();
        model.ApplyQuickGamePreset();
        model.RollBack("预览失败");
        Assert.Null(model.RoundCap);
        Assert.Equal(4, model.Players);

        model.ApplyQuickGamePreset();
        model.Accept();
        model.SelectPlayers(3);
        Assert.Equal(LinkMapId.Format(7UL, LinkMapId.MinPlayers), model.Confirm());
        Assert.Equal(MapSelectModel.QuickGameRoundCap, model.RoundCap);
    }

    [Fact]
    public void 回退与确认带上选择()
    {
        var model = new MapSelectModel(5UL);
        model.Accept();
        model.SelectPlayers(2);
        model.RollBack("这张图没有生成出来");
        Assert.Equal(GameMode.Simul, model.Mode);
        Assert.Equal(4, model.Players);

        model.SelectPlayers(3);
        model.Accept();
        model.SelectPlayers(2);
        Assert.Equal(LinkMapId.Format(5UL, 3), model.Confirm());
        Assert.Equal(GameMode.Simul, model.Mode);
        Assert.Throws<InvalidOperationException>(() => model.SelectPlayers(4));
    }

    [Fact]
    public void 紧凑三段与旧小图规范化可预选_旧大图拒绝()
    {
        var model = new MapSelectModel(5UL);
        Assert.True(model.TrySelectId("link:6:3"));
        Assert.Equal("link:6:3", model.CurrentId);
        Assert.True(model.TrySelectId("link:5:4:s"));
        Assert.Equal("link:5:4", model.CurrentId);
        Assert.False(model.TrySelectId("link:5:4:l"));
    }

    [Fact]
    public void 新玩法文案不写棋盘棋子()
    {
        string[] texts =
        [
            Labels.GameModeName(GameMode.Classic), Labels.GameModeName(GameMode.Simul), Labels.SimulIntro,
            Labels.SimulRoundTitle(3), Labels.SimulSubmitted(true), Labels.SimulSubmitted(false), Labels.SimulAiThinking,
            .. Enum.GetValues<Core.Simul.SimulEndReason>().Select(Labels.SimulEndReason),
            // 图形版新玩法界面文案（A3-S2）：常量全部 + 拼句函数各取一例。
            .. typeof(SimulTexts).GetFields().Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!),
            SimulTexts.HandRow("普通", 3), SimulTexts.SeatLine(new Core.Board.PlayerId(0), Core.Scoring.PlayerStatus.Active, true),
            SimulTexts.SeatLine(new Core.Board.PlayerId(1), Core.Scoring.PlayerStatus.Resigned, false), SimulTexts.RoundResolved(2, 1, 5, 0),
            SimulTexts.PlacingRow(1, new Core.Board.PlayerId(0), true), SimulTexts.ResultReason(Core.Simul.SimulEndReason.BoardFull, 9),
            SimulTexts.HandHeader(2, 5, 1), SimulTexts.SeatState(Core.Scoring.PlayerStatus.Active, false), SimulTexts.SeatState(Core.Scoring.PlayerStatus.Resigned, true),
            SimulTexts.WinnerSlots(2, [new Core.Board.PlayerId(0), new Core.Board.PlayerId(2)]), SimulTexts.PlacingRow(2, new Core.Board.PlayerId(1), false, 42),
        ];
        Assert.True(texts.Length >= 30, "样本口径：新玩法文案条数过少");
        Assert.All(texts, t =>
        {
            Assert.False(string.IsNullOrWhiteSpace(t));
            Assert.DoesNotContain("棋盘", t, StringComparison.Ordinal);
            Assert.DoesNotContain("棋子", t, StringComparison.Ordinal);
        });
        Assert.Contains("3", Labels.SimulIntro, StringComparison.Ordinal);   // 部署上限取规则常量
    }
}
