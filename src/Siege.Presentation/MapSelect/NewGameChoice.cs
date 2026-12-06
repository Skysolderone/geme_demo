using Siege.Core.Ai;
using Siege.Core.Board;
using Siege.Presentation.Settings;

namespace Siege.Presentation.MapSelect;

/// <summary>
/// 一次新局选择（home-settings 裁决 10 / 12，零引擎依赖）：玩法、人数、尺寸、AI 难度。首页的初值、点「开始」时记住的值、回到首页 / 再来一局带过场景重载的值都是它。
/// </summary>
/// <param name="Mode">玩法。</param>
/// <param name="Players">人数（2–4）。</param>
/// <param name="Tier">
/// <b>经典玩法下的尺寸</b>：新玩法只开小图（K4），实际开的尺寸见 <see cref="PlayTier"/>；新玩法下记的是切到新玩法之前的尺寸，切回经典时恢复它（与首页上直接切换同口径）。
/// </param>
/// <param name="Difficulty">AI 难度。</param>
public sealed record NewGameChoice(GameMode Mode, int Players, MapTier Tier, AiDifficulty Difficulty)
{
    /// <summary>首次启动的选择：经典 · 4 人 · 大 · 标准（裁决 10：缺省值不变）。</summary>
    public static NewGameChoice Default { get; } = new(GameMode.Classic, MapSelectModel.DefaultPlayers, MapSelectModel.DefaultTier, AiDifficulty.Standard);

    /// <summary>实际开的尺寸：新玩法恒为小图，经典即 <see cref="Tier"/>。</summary>
    public MapTier PlayTier => Mode == GameMode.Simul ? MapTier.Small : Tier;

    /// <summary>一个首页模型此刻的选择（已确认的也可以读）。</summary>
    public static NewGameChoice Of(MapSelectModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return new NewGameChoice(model.Mode, model.Players, model.ClassicTier, model.Difficulty);
    }

    /// <summary>设置里记住的选择：没记住的项取 <see cref="Default"/>（四项各自独立）。</summary>
    public static NewGameChoice Remembered(GameSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new NewGameChoice(
            settings.LastMode ?? Default.Mode,
            settings.LastPlayers ?? Default.Players,
            settings.LastTier ?? Default.Tier,
            settings.LastDifficulty ?? Default.Difficulty);
    }

    /// <summary>
    /// 进首页时的初值（裁决 10），优先级：命令行 &gt; 记住的 &gt; 缺省。
    /// <paramref name="explicitMap"/> 为真（给了 <c>--map=</c> 预选，或 <c>--simul</c> 预选新玩法）时玩法、人数、尺寸一律不用记住的值——随后由调用方按命令行预选，
    /// 不会出现"记住的新玩法 + 命令行的大图"互相打架；难度取 <c>--difficulty=</c>，没给才取记住的。无人值守时 <paramref name="remembered"/> 恒为缺省设置，结果即 <see cref="Default"/>。
    /// </summary>
    public static NewGameChoice Initial(GameSettings remembered, AiDifficulty? difficultyArg, bool explicitMap)
    {
        NewGameChoice saved = Remembered(remembered);
        NewGameChoice basis = explicitMap ? Default : saved;
        return basis with { Difficulty = difficultyArg ?? saved.Difficulty };
    }
}
