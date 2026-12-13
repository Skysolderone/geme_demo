using Siege.Core.Ai;
using Siege.Core.Board;
using Siege.Presentation.MapSelect;

namespace Siege.Core.Tests.MapSelection;

/// <summary>
/// 规格：openspec/specs/map-selection —— Requirement: 回到首页与再来一局（home-settings 裁决 12，表现层的去处 <see cref="HomeReturn"/>）：
/// 回到首页沿用种子与选择、再来一局换新种子（小图直接开局、大图回首页）、从对局标识还原选择。
/// 图形版接线（静态去处 + 重载场景、无视 <c>--map=</c>、菜单经设置回到首页）由 <c>--auto-demo --home-check</c> 核对。
/// </summary>
/// <remarks>
/// 变异验证（home-settings 第二期实跑）：
/// H1 <c>Replay</c> 的直接开局按 <c>choice.Tier</c>（经典侧尺寸）而不是 <c>PlayTier</c> 判 → 「再来一局小图直接开局_大图回首页」红 1（新玩法经典侧为大那一行）；
/// H2 <c>SeedFor</c> 去掉"恰与上一局相同则顺延 1" → 同一测试红 1；
/// H3 <c>Home</c> 的 <c>FreshSeed</c> 改为 true → 「回到首页沿用种子与选择」红 1；
/// H4 <c>FromMatch</c> 新玩法也取标识里的尺寸（小）→ 「从对局标识还原选择」红 1。
/// </remarks>
public class 回到首页与再来一局Tests
{
    [Fact]
    public void 回到首页沿用种子与选择()
    {
        (NewGameChoice choice, ulong seed) = HomeReturn.FromMatch("link:424242:3", GameMode.Simul, AiDifficulty.Hard);
        HomeReturn home = HomeReturn.Home(choice, seed);

        Assert.False(home.DirectStart);
        Assert.Equal(424242UL, home.SeedFor(1UL));
        MapSelectModel model = home.Open(1UL);
        Assert.Equal("link:424242:3", model.CurrentId);
        Assert.Equal(GameMode.Simul, model.Mode);
        Assert.Equal(AiDifficulty.Hard, model.Difficulty);
        Assert.False(model.IsConfirmed);
        Assert.Equal("link:424242:3", model.Confirm());   // 已接受：可直接再开局
    }

    [Fact]
    public void 再来一局换新种子并直接开局()
    {
        HomeReturn replay = HomeReturn.Replay(new NewGameChoice(GameMode.Simul, 2, AiDifficulty.Easy), previousSeed: 777UL);

        Assert.True(replay.DirectStart);

        // 新种子由调用方注入；恰与上一局相同则顺延 1。
        Assert.Equal(123UL, replay.SeedFor(123UL));
        Assert.Equal(778UL, replay.SeedFor(777UL));
        Assert.Equal("link:31:2", replay.Open(31UL).CurrentId);
        Assert.Null(replay.SeatZone);

        HomeReturn seatedHome = HomeReturn.Home(new NewGameChoice(GameMode.Simul, 4, AiDifficulty.Standard), 555UL, seatZone: 2);
        HomeReturn seatedReplay = HomeReturn.Replay(new NewGameChoice(GameMode.Simul, 4, AiDifficulty.Standard), 555UL, seatZone: 2);
        Assert.Equal(2, seatedHome.SeatZone);
        Assert.Equal(2, seatedReplay.SeatZone);
    }

    [Fact]
    public void 从对局标识还原选择()
    {
        Assert.Equal((new NewGameChoice(GameMode.Simul, 2, AiDifficulty.Easy), 777UL),
            HomeReturn.FromMatch("link:777:2", GameMode.Simul, AiDifficulty.Easy));
        Assert.Equal((new NewGameChoice(GameMode.Simul, 4, AiDifficulty.Expert), 9001UL),
            HomeReturn.FromMatch("link:9001:4:s", GameMode.Simul, AiDifficulty.Expert));
        Assert.Equal((new NewGameChoice(GameMode.Simul, 3, AiDifficulty.Hard), 8UL),
            HomeReturn.FromMatch("link:8:3", GameMode.Classic, AiDifficulty.Hard));
        Assert.Throws<FormatException>(() => HomeReturn.FromMatch("link:9001:4:l", GameMode.Simul, AiDifficulty.Expert));
        Assert.Throws<FormatException>(() => HomeReturn.FromMatch("board:12345", GameMode.Simul, AiDifficulty.Standard));
    }
}
