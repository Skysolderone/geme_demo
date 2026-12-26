using Siege.Core.Ai;
using Siege.Presentation.Settings;

namespace Siege.Presentation.MapSelect;

/// <summary>
/// 一次新局选择（compact-map-redesign）：玩法、人数、AI 难度。已取消大小图两档。
/// </summary>
public sealed record NewGameChoice(GameMode Mode, int Players, AiDifficulty Difficulty)
{
    /// <summary>可选的大回合上限；未设置时使用标准局缺省值。</summary>
    public int? RoundCap { get; init; }
    /// <summary>首次启动的选择：同时部署 · 4 人 · 标准。</summary>
    public static NewGameChoice Default { get; } = new(GameMode.Simul, MapSelectModel.DefaultPlayers, AiDifficulty.Standard);

    /// <summary>一个首页模型此刻的选择（已确认的也可以读）。</summary>
    public static NewGameChoice Of(MapSelectModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return new NewGameChoice(model.Mode, model.Players, model.Difficulty) { RoundCap = model.RoundCap };
    }

    /// <summary>设置里记住的选择：统一归并为同时部署玩法；没记住的项取 <see cref="Default"/>。</summary>
    public static NewGameChoice Remembered(GameSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new NewGameChoice(
            GameMode.Simul,
            settings.LastPlayers ?? Default.Players,
            settings.LastDifficulty ?? Default.Difficulty);
    }

    /// <summary>
    /// 进首页时的初值，优先级：命令行 &gt; 记住的 &gt; 缺省。
    /// </summary>
    public static NewGameChoice Initial(GameSettings remembered, AiDifficulty? difficultyArg, bool explicitMap)
    {
        NewGameChoice saved = Remembered(remembered);
        NewGameChoice basis = explicitMap ? Default : saved;
        return basis with { Difficulty = difficultyArg ?? saved.Difficulty };
    }
}

