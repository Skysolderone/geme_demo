using Siege.Core.Ai;
using Siege.Core.Board;
using Siege.Presentation.MapSelect;
using Siege.Presentation.Settings;

namespace Siege.Core.Tests.MapSelection;

/// <summary>
/// 规格：openspec/specs/map-selection —— Requirement: 记住上次新局选择（home-settings 裁决 10）：设置文件里四项的往返与容错、首次启动缺省、
/// 命令行 &gt; 记住的 &gt; 缺省的优先级、首页模型按初值建模（新玩法锁小图、经典侧尺寸、回退）。期望文本在测试内手写，不调用被测的写出来造期望。
/// 图形版接线（点「开始」只在有设置存取时写、无人值守不读不写）由 <c>--map-select --auto-demo</c> 的设置步骤（设置文件存在性与修改时间不变）核对。
/// </summary>
/// <remarks>
/// 变异验证（home-settings 第二期实跑）：
/// M1 <c>Serialize</c> 漏写 <c>last_players</c> 一行 → 「记住选择往返」红 1；
/// M2 <c>NewGameChoice.Initial</c> 难度不看命令行（<c>difficultyArg ?? saved.Difficulty</c> 改为 <c>saved.Difficulty</c>）→ 「命令行优先于记住的选择」红 1；
/// M3 <c>Initial</c> 不看 <c>explicitMap</c>（<c>basis = saved</c>）→ 「命令行优先于记住的选择」红 1；
/// M4 <c>MapSelectModel(seed, NewGameChoice)</c> 里 <c>_tierBeforeSimul</c> 恒取缺省大 → 「记住选择往返」红 1；
/// M5 同一构造不设 <c>_acceptedMode</c> → 「记住选择往返」红 1（回退回到经典）；
/// M6 <c>GameSettings.LastPlayers</c> 赋值不查 2–4 → 「记住的坏值回到没记住」红 1。
/// </remarks>
public class 记住上次新局选择Tests
{
    [Fact]
    public void 首次启动用缺省()
    {
        // 裁决 10：没记住的选择 = 经典 · 4 人 · 大 · 标准；第一期的四行正文不变（没记住就不写 last_ 行）。
        GameSettings fresh = SettingsText.Parse(null);
        Assert.Null(fresh.LastMode);
        Assert.Null(fresh.LastPlayers);
        Assert.Null(fresh.LastTier);
        Assert.Null(fresh.LastDifficulty);
        Assert.Equal(fresh, SettingsText.Parse("sound_on=true\nvolume_percent=100\nfullscreen=false\ncarry_on=true\n"));

        NewGameChoice initial = NewGameChoice.Initial(fresh, difficultyArg: null, explicitMap: false);
        Assert.Equal(new NewGameChoice(GameMode.Classic, 4, MapTier.Large, AiDifficulty.Standard), initial);
        var model = new MapSelectModel(77UL, initial);
        Assert.Equal("link:77:4:l", model.CurrentId);
        Assert.Equal(GameMode.Classic, model.Mode);
        Assert.Equal(AiDifficulty.Standard, model.Difficulty);

        string body = string.Join("\n", SettingsText.Serialize(GameSettings.Default).Split('\n').Where(l => !l.StartsWith('#')));
        Assert.Equal("sound_on=true\nvolume_percent=100\nfullscreen=false\ncarry_on=true\n", body);
    }

    [Fact]
    public void 记住选择往返()
    {
        // 四项全取非缺省值（新玩法、3 人、经典侧小、困难）：写出的正文逐字核对，读回相等，作初值后首页即这份选择。
        GameSettings saved = GameSettings.Default.Remember(new NewGameChoice(GameMode.Simul, 3, MapTier.Small, AiDifficulty.Hard));
        string text = SettingsText.Serialize(saved);
        string body = string.Join("\n", text.Split('\n').Where(l => !l.StartsWith('#')));
        Assert.Equal("sound_on=true\nvolume_percent=100\nfullscreen=false\ncarry_on=true\nlast_mode=simul\nlast_players=3\nlast_tier=small\nlast_difficulty=Hard\n", body);
        GameSettings back = SettingsText.Parse(text);
        Assert.Equal(saved, back);

        var model = new MapSelectModel(9UL, NewGameChoice.Initial(back, null, explicitMap: false));
        Assert.Equal("link:9:3", model.CurrentId);
        Assert.Equal(GameMode.Simul, model.Mode);
        Assert.True(model.TierLocked);
        Assert.Equal(AiDifficulty.Hard, model.Difficulty);
        model.RollBack("这张图没有生成出来");   // 回退退到初值（已接受），玩法不丢
        Assert.Equal(GameMode.Simul, model.Mode);
        Assert.False(model.SelectMode(GameMode.Classic));   // 经典侧也是小：标识不变
        Assert.Equal(MapTier.Small, model.Tier);

        // 新玩法记下经典侧为大：首页仍锁小图，切回经典恢复大；从首页取回的选择仍是经典侧大。
        var simul = new MapSelectModel(9UL, new NewGameChoice(GameMode.Simul, 4, MapTier.Large, AiDifficulty.Easy));
        Assert.Equal(MapTier.Small, simul.Tier);
        Assert.Equal(new NewGameChoice(GameMode.Simul, 4, MapTier.Large, AiDifficulty.Easy), NewGameChoice.Of(simul));
        Assert.True(simul.SelectMode(GameMode.Classic));
        Assert.Equal(MapTier.Large, simul.Tier);
    }

    [Fact]
    public void 命令行优先于记住的选择()
    {
        GameSettings saved = GameSettings.Default.Remember(new NewGameChoice(GameMode.Simul, 2, MapTier.Small, AiDifficulty.Hard));

        // --difficulty=Standard（与缺省同名也算给了）压过记住的困难；其余照记住的。
        Assert.Equal(new NewGameChoice(GameMode.Simul, 2, MapTier.Small, AiDifficulty.Standard), NewGameChoice.Initial(saved, AiDifficulty.Standard, explicitMap: false));
        Assert.Equal(new NewGameChoice(GameMode.Simul, 2, MapTier.Small, AiDifficulty.Hard), NewGameChoice.Initial(saved, null, explicitMap: false));

        // --map= 预选 / --simul：玩法、人数、尺寸取缺省，难度仍取记住的；随后命令行的大图标识能预选（记住的新玩法不挡）。
        NewGameChoice explicitMap = NewGameChoice.Initial(saved, null, explicitMap: true);
        Assert.Equal(new NewGameChoice(GameMode.Classic, 4, MapTier.Large, AiDifficulty.Hard), explicitMap);
        var model = new MapSelectModel(1UL, explicitMap);
        Assert.True(model.TrySelectId("link:12345:3:l"));
        Assert.Equal(GameMode.Classic, model.Mode);
    }

    [Fact]
    public void 记住的坏值回到没记住()
    {
        GameSettings bad = SettingsText.Parse("last_mode=coop\nlast_players=5\nlast_tier=huge\nlast_difficulty=3\n");
        Assert.Null(bad.LastMode);
        Assert.Null(bad.LastPlayers);
        Assert.Null(bad.LastTier);
        Assert.Null(bad.LastDifficulty);
        Assert.Equal(NewGameChoice.Default, NewGameChoice.Initial(bad, null, explicitMap: false));

        // 好的项照读（大小写不论），坏的项各自回到没记住；人数 1 同样越界。
        GameSettings mixed = SettingsText.Parse("last_mode=SIMUL\nlast_players=1\nlast_tier=Large\nlast_difficulty=expert\n");
        Assert.Equal(GameMode.Simul, mixed.LastMode);
        Assert.Null(mixed.LastPlayers);
        Assert.Equal(MapTier.Large, mixed.LastTier);
        Assert.Equal(AiDifficulty.Expert, mixed.LastDifficulty);
        Assert.Equal(new NewGameChoice(GameMode.Simul, 4, MapTier.Large, AiDifficulty.Expert), NewGameChoice.Remembered(mixed));
    }
}
