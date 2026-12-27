using Siege.Core.Ai;
using Siege.Core.Board;
using Siege.Core.Board.Maps;
using Siege.Presentation.Settings;

namespace Siege.Presentation.MapSelect;

/// <summary>
/// 一次新局选择（compact-map-redesign / uiux-redesign-v3）：玩法、人数、AI 难度、地图主题与战役规模。
/// </summary>
public sealed record NewGameChoice(GameMode Mode, int Players, AiDifficulty Difficulty)
{
    /// <summary>可选的大回合上限；未设置时使用标准局缺省值。</summary>
    public int? RoundCap { get; init; }

    /// <summary>精选地图主题标识（uiux-redesign-v3）；缺省中央圣域。</summary>
    public string ThemeId { get; init; } = MapThemes.DefaultThemeId;

    /// <summary>战役规模（uiux-redesign-v3）；缺省 2×2 紧凑战役。</summary>
    public CampaignScale Scale { get; init; } = CampaignScale.Compact2x2;

    /// <summary>首次启动的选择：同时部署 · 4 人 · 标准 · 中央圣域 · 2×2。</summary>
    public static NewGameChoice Default { get; } = new(GameMode.Simul, MapSelectModel.DefaultPlayers, AiDifficulty.Standard);

    /// <summary>一个首页模型此刻的选择（已确认的也可以读）。</summary>
    public static NewGameChoice Of(MapSelectModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return new NewGameChoice(model.Mode, model.Players, model.Difficulty)
        {
            RoundCap = model.RoundCap,
            ThemeId = model.ThemeId,
            Scale = model.Scale,
        };
    }

    /// <summary>设置里记住的选择：统一归并为同时部署玩法；没记住的项取 <see cref="Default"/>。</summary>
    public static NewGameChoice Remembered(GameSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new NewGameChoice(
            GameMode.Simul,
            settings.LastPlayers ?? Default.Players,
            settings.LastDifficulty ?? Default.Difficulty)
        {
            ThemeId = settings.LastThemeId ?? Default.ThemeId,
            Scale = settings.LastScale ?? Default.Scale,
        };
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

