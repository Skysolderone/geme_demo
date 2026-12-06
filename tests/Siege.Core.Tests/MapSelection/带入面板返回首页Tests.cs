using Siege.Core.Ai;
using Siege.Core.Board;
using Siege.Presentation.MapSelect;
using Siege.Presentation.Text;

namespace Siege.Core.Tests.MapSelection;

/// <summary>
/// 规格：openspec/specs/map-selection —— Requirement: 带入面板返回首页（home-settings 裁决 6 / R3，视图模型部分）：按点「开始」时确认的选择重开一个可操作的模型，
/// 种子、人数、尺寸、玩法、难度不变。图形版接线（撤带入面板、不调用 Begin、选格清空）由 <c>--map-select --auto-demo</c> 的"开始进带入面板再返回首页"一步核对。
/// </summary>
/// <remarks>
/// 变异验证（home-settings 实跑）：R1 <c>Reopen</c> 不选玩法 → 「返回首页选择不变」新玩法一行与「返回首页后仍可改选」红 2；R2 <c>Reopen</c> 用缺省难度新建 → 「返回首页选择不变」3 行全红；
/// R3 <c>Reopen</c> 不检查 IsConfirmed → 「未确认的选择不能重开」红 1。
/// </remarks>
public class 带入面板返回首页Tests
{
    [Theory]
    [InlineData("link:424242:3:l", GameMode.Classic, AiDifficulty.Hard)]
    [InlineData("link:777:2", GameMode.Classic, AiDifficulty.Easy)]
    [InlineData("link:9001:4", GameMode.Simul, AiDifficulty.Expert)]
    public void 返回首页选择不变(string id, GameMode mode, AiDifficulty difficulty)
    {
        var chosen = new MapSelectModel(1UL);
        chosen.SelectDifficulty(difficulty);
        chosen.SelectMode(mode);
        Assert.True(chosen.TrySelectId(id));
        chosen.Accept();
        Assert.Equal(id, chosen.Confirm());

        MapSelectModel back = MapSelectModel.Reopen(chosen);

        Assert.False(back.IsConfirmed);
        Assert.Equal(id, back.CurrentId);
        Assert.Equal(mode, back.Mode);
        Assert.Equal(difficulty, back.Difficulty);
        Assert.Equal(mode == GameMode.Simul, back.TierLocked);
        Assert.Equal(string.Empty, back.Notice);
        Assert.Equal(id, back.Confirm());   // 重开的模型已接受，可直接再开局
    }

    [Fact]
    public void 返回首页后仍可改选()
    {
        // 新玩法重开后切回经典：尺寸回到切新玩法之前的缺省大图（与首页上直接切换同口径）；人数照常可改。
        var chosen = new MapSelectModel(5UL);
        chosen.SelectMode(GameMode.Simul);
        chosen.Accept();
        chosen.Confirm();

        MapSelectModel back = MapSelectModel.Reopen(chosen);
        Assert.True(back.SelectMode(GameMode.Classic));
        Assert.Equal(MapTier.Large, back.Tier);
        Assert.True(back.SelectPlayers(2));

        MapSelectModel again = MapSelectModel.Reopen(chosen);   // 新玩法重开后仍锁小图：点「大」只给提示
        Assert.False(again.SelectTier(MapTier.Large));
        Assert.Equal(Labels.SimulTierLocked, again.Notice);
    }

    [Fact]
    public void 未确认的选择不能重开()
    {
        var open = new MapSelectModel(5UL);
        Assert.Throws<InvalidOperationException>(() => MapSelectModel.Reopen(open));
    }
}
