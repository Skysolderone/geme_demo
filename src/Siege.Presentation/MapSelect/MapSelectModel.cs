using System.Globalization;
using Siege.Core.Ai;
using Siege.Core.Board;
using Siege.Core.Board.Maps;

namespace Siege.Presentation.MapSelect;

/// <summary>新局面板的玩法（simul-a G5）：经典（轮流决策）/ 新玩法（同时决策，只开小图）。</summary>
public enum GameMode
{
    Classic,
    Simul,
}

/// <summary>
/// 新局界面的视图模型（board-link-mode D8 / 实现裁决 D7，tasks 4.1；零引擎依赖）：整个游戏只剩链接模式一种地图 <c>link:&lt;地图种子&gt;:&lt;人数&gt;</c>，
/// 界面只有"当前地图种子 + 完整标识、种子输入、换一张、人数（map-expand-25 D1：2 / 3 / 4，缺省 4）、尺寸（big-map 裁决 11：大 / 小；large-default 裁决 1：缺省大，小图标"旧模式"）、AI 难度、开始"。
/// 旧地图清单与显示名对照表已删除（规格 map-selection「开局选图界面」）。
/// </summary>
/// <remarks>
/// <para><b>只产出地图标识</b>（<see cref="CurrentId"/>），不解析、不生成地图：调用方拿标识去走三个入口共用的那一份"标识 → 地图"解析（<c>MapCatalog.Resolve</c>），
/// 成功（预览也搭好）后调 <see cref="Accept"/>，失败调 <see cref="RollBack"/> 回到上一张成功的图并显示原因。改状态的操作返回"标识是否变了"——变了调用方才需要重新解析并重搭预览。</para>
/// <para><b>不读时钟</b>："换一张"的新种子由调用方注入（规则内核与表现层都不取随机种子，取种子只在入口最外层）。</para>
/// <para>批量 / 终端入口的缺省地图由目录决定（<c>MapCatalog.DefaultId</c> = <c>link:1:4</c>），本类不碰。</para>
/// <para>人数是标识的一部分（浮空岛按人数生成）：改人数与换种子一样是"标识变了"，调用方同样重新解析并重搭预览；回退（<see cref="RollBack"/>）把种子与人数一起退回上一张成功的图。</para>
/// <para>规格：openspec/changes/board-link-mode/specs/map-selection —— Requirement: 开局选图界面</para>
/// </remarks>
public sealed class MapSelectModel
{
    /// <summary>快速局最多结算的大回合数。</summary>
    public const int QuickGameRoundCap = 15;

    /// <summary>4×4 大型战役默认结算的大回合上限（uiux-redesign-v3）。</summary>
    public const int LargeCampaignRoundCap = 30;

    /// <summary>非法种子输入的提示。</summary>
    public const string SeedHelp = "地图种子须为非负整数（十进制数字，最大 18446744073709551615）。";

    /// <summary>人数的缺省（map-expand-25 D1：新局界面缺省 4 人）。</summary>
    public const int DefaultPlayers = 4;

    private ulong _current;
    private int _players;
    private string _themeId;
    private CampaignScale _scale;
    private ulong _accepted;
    private int _acceptedPlayers;
    private string _acceptedThemeId;
    private CampaignScale _acceptedScale;
    private AiDifficulty _difficulty;
    private GameMode _mode;
    private GameMode _acceptedMode;
    private int? _roundCap;
    private int? _acceptedRoundCap;

    /// <summary>以调用方注入的初始地图种子建模（"已取好一个地图种子"），人数为 <see cref="DefaultPlayers"/>。</summary>
    public MapSelectModel(ulong initialMapSeed, AiDifficulty difficulty = AiDifficulty.Standard)
        : this(initialMapSeed, NewGameChoice.Default with { Difficulty = Defined(difficulty) })
    {
    }

    /// <summary>
    /// 以注入的地图种子与一份初始选择建模（compact-map-redesign / uiux-redesign-v3）：含主题与 2×2 / 4×4 战役规模；
    /// 4×4 规模且未显式指定回合上限时默认取 <see cref="LargeCampaignRoundCap"/>（30 回合）。
    /// </summary>
    public MapSelectModel(ulong initialMapSeed, NewGameChoice initial)
    {
        ArgumentNullException.ThrowIfNull(initial);
        if (!PlayerOptions.Contains(initial.Players))
        {
            throw new ArgumentOutOfRangeException(nameof(initial), initial.Players, $"人数须为 {LinkMapId.MinPlayers}–{LinkMapId.MaxPlayers}。");
        }

        if (!Enum.IsDefined(initial.Mode))
        {
            throw new ArgumentOutOfRangeException(nameof(initial), initial, "玩法未定义。");
        }

        string normalizedTheme = MapThemes.NormalizeId(initial.ThemeId);
        if (!Enum.IsDefined(initial.Scale))
        {
            throw new ArgumentOutOfRangeException(nameof(initial), initial.Scale, "战役规模未定义。");
        }

        int? initialRoundCap = initial.RoundCap ?? (initial.Scale == CampaignScale.Large4x4 ? LargeCampaignRoundCap : null);

        _difficulty = Defined(initial.Difficulty);
        _current = initialMapSeed;
        _accepted = initialMapSeed;
        _players = initial.Players;
        _acceptedPlayers = initial.Players;
        _themeId = normalizedTheme;
        _acceptedThemeId = normalizedTheme;
        _scale = initial.Scale;
        _acceptedScale = initial.Scale;
        _mode = GameMode.Simul;
        _acceptedMode = GameMode.Simul;
        _roundCap = initialRoundCap;
        _acceptedRoundCap = initialRoundCap;
        SeedText = Invariant(initialMapSeed);
    }

    /// <summary>当前地图种子。</summary>
    public ulong MapSeed => _current;

    /// <summary>当前人数（2–4；开局人数 = 地图人数 = 本值）。</summary>
    public int Players => _players;

    /// <summary>当前精选地图主题标识（uiux-redesign-v3）。</summary>
    public string ThemeId => _themeId;

    /// <summary>当前战役规模（uiux-redesign-v3：2×2 / 4×4）。</summary>
    public CampaignScale Scale => _scale;

    /// <summary>人数选择的选项：2 / 3 / 4（链接图标识人数段的全部取值）。</summary>
    public static IReadOnlyList<int> PlayerOptions { get; } = [.. Enumerable.Range(LinkMapId.MinPlayers, LinkMapId.MaxPlayers - LinkMapId.MinPlayers + 1)];

    /// <summary>战役规模选项：2×2 与 4×4。</summary>
    public static IReadOnlyList<CampaignScale> ScaleOptions { get; } = [CampaignScale.Compact2x2, CampaignScale.Large4x4];

    /// <summary>当前地图的规范化完整标识（经链接图标识的唯一实现拼出：缺省中央圣域+2×2 为三段，其余为五段）。</summary>
    public string CurrentId => LinkMapId.Format(_current, _players, _themeId, _scale);

    /// <summary>种子输入框该显示的文本：操作成功后是当前种子，非法输入后保留用户敲的原文。</summary>
    public string SeedText { get; private set; }

    /// <summary>面板上的提示（非法输入、生成失败）；没有则为空串。</summary>
    public string Notice { get; private set; } = string.Empty;

    /// <summary>是否已确认开局。确认之后不再接受任何操作。</summary>
    public bool IsConfirmed { get; private set; }

    /// <summary>难度选择的选项：四档，按枚举次序（显示名见 <c>Labels.Difficulty</c>）。</summary>
    public static IReadOnlyList<AiDifficulty> DifficultyOptions { get; } = Enum.GetValues<AiDifficulty>();

    /// <summary>当前玩法（唯一玩法：同时部署）。</summary>
    public GameMode Mode => _mode;

    /// <summary>玩法选项：仅保留同时部署。</summary>
    public static IReadOnlyList<GameMode> ModeOptions { get; } = [GameMode.Simul];

    /// <summary>
    /// 选择玩法：当前仅有同时部署一种玩法，传入任意已定义玩法均保持同时部署、返回 <c>false</c>。
    /// </summary>
    public bool SelectMode(GameMode mode)
    {
        EnsureOpen();
        if (!Enum.IsDefined(mode))
        {
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "未知玩法。");
        }

        return false;
    }

    /// <summary>所选难度（开局时交给建局）。</summary>
    public AiDifficulty Difficulty => _difficulty;

    /// <summary>新玩法大回合上限；<c>null</c> 表示使用标准局缺省值。</summary>
    public int? RoundCap => _roundCap;

    /// <summary>一键套用快速局：重置为 2×2 紧凑战役（2 人）与 15 大回合终局上限，保留当前地图主题与难度。</summary>
    public bool ApplyQuickGamePreset()
    {
        EnsureOpen();
        bool mapChanged = Move(_current, LinkMapId.MinPlayers, _themeId, CampaignScale.Compact2x2);
        _roundCap = QuickGameRoundCap;
        if (!mapChanged)
        {
            _acceptedRoundCap = _roundCap;
        }

        return mapChanged;
    }

    /// <summary>选择难度。不影响地图标识与预览；确认开局后不再接受。</summary>
    public void SelectDifficulty(AiDifficulty difficulty)
    {
        EnsureOpen();
        _difficulty = Defined(difficulty);
    }

    /// <summary>
    /// 选择精选地图主题（uiux-redesign-v3）：主题是标识的一部分，返回标识是否变了；未知主题抛 <see cref="ArgumentOutOfRangeException"/>，确认后抛 <see cref="InvalidOperationException"/>。
    /// </summary>
    public bool SelectTheme(string themeId)
    {
        EnsureOpen();
        string normalized = MapThemes.NormalizeId(themeId);
        return Move(_current, _players, normalized, _scale);
    }

    /// <summary>
    /// 选择战役规模（uiux-redesign-v3）：切到 4×4 时回合上限设为 <see cref="LargeCampaignRoundCap"/>（30），切回 2×2 时清空为标准局缺省（<c>null</c>）；
    /// 同值选择不改回合上限、返回 <c>false</c>。未定义规格抛 <see cref="ArgumentOutOfRangeException"/>，确认后抛 <see cref="InvalidOperationException"/>。
    /// </summary>
    public bool SelectScale(CampaignScale scale)
    {
        EnsureOpen();
        if (!Enum.IsDefined(scale))
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "未知战役规模。");
        }

        if (scale == _scale)
        {
            return Move(_current, _players, _themeId, _scale);
        }

        _roundCap = scale == CampaignScale.Large4x4 ? LargeCampaignRoundCap : null;
        return Move(_current, _players, _themeId, scale);
    }

    /// <summary>
    /// 选择人数（2 / 3 / 4）：人数是标识的一部分，返回"标识是否变了"——变了调用方重新解析并重搭预览（同 <see cref="SubmitSeed"/>）。
    /// 不在 2–4 抛 <see cref="ArgumentOutOfRangeException"/>；确认开局后不再接受。
    /// </summary>
    public bool SelectPlayers(int players)
    {
        EnsureOpen();
        if (!PlayerOptions.Contains(players))
        {
            throw new ArgumentOutOfRangeException(nameof(players), players, $"人数须为 {LinkMapId.MinPlayers}–{LinkMapId.MaxPlayers}。");
        }

        return Move(_current, players, _themeId, _scale);
    }

    /// <summary>
    /// 按地图标识预选（三段、带主题四段、旧 <c>:s</c> 四段与新五段均支持）：完整链接图标识带上其中的种子、人数、主题与规格，并按规格设置回合上限，返回 <c>true</c>。
    /// 其余一切（裸 <c>link</c>、旧大图 <c>:l</c>、写错的标识）返回 <c>false</c>、状态不变。
    /// </summary>
    public bool TrySelectId(string? mapId)
    {
        EnsureOpen();
        if (!LinkMapId.IsLinkMap(mapId))
        {
            return false;
        }

        try
        {
            ParsedLinkMapId parsed = LinkMapId.ParseFull(mapId);
            _roundCap = parsed.Scale == CampaignScale.Large4x4 ? LargeCampaignRoundCap : null;
            Move(parsed.Seed, parsed.Players, parsed.ThemeId, parsed.Scale);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>
    /// 输入种子并确认（保留当前人数、主题与规格）。非法输入（不是十进制非负整数，或超出 64 位）给出 <see cref="SeedHelp"/>、当前图不变、输入框保留原文。
    /// </summary>
    public bool SubmitSeed(string? text)
    {
        EnsureOpen();
        string typed = text ?? string.Empty;
        string digits = typed.Trim();
        ulong seed;
        try
        {
            if (digits.Length == 0 || !digits.All(char.IsAsciiDigit))
            {
                throw new FormatException();
            }

            seed = LinkMapId.Parse($"{LinkMapId.Prefix}:{digits}:{_players}").Seed;
        }
        catch (FormatException)
        {
            SeedText = typed;
            Notice = SeedHelp;
            return false;
        }

        return Move(seed, _players, _themeId, _scale);
    }

    /// <summary>换一张（人数、主题与规格不变）：种子取调用方注入的 <paramref name="newMapSeed"/>（恰与当前相同则顺延 1，保证真的换了）。</summary>
    public bool Reroll(ulong newMapSeed)
    {
        EnsureOpen();
        return Move(newMapSeed == _current ? unchecked(newMapSeed + 1UL) : newMapSeed, _players, _themeId, _scale);
    }

    /// <summary>调用方已按 <see cref="CurrentId"/> 解析出地图并搭好预览：当前状态成为"上一张成功的图"。</summary>
    public void Accept()
    {
        (_accepted, _acceptedPlayers, _acceptedMode, _acceptedThemeId, _acceptedScale) = (_current, _players, _mode, _themeId, _scale);
        _acceptedRoundCap = _roundCap;
    }

    /// <summary>调用方解析 / 搭预览失败：回到上一张成功的图（种子、人数、主题、规格与回合上限一起），面板显示 <paramref name="message"/>。</summary>
    public void RollBack(string message)
    {
        _current = _accepted;
        _players = _acceptedPlayers;
        _mode = _acceptedMode;
        _themeId = _acceptedThemeId;
        _scale = _acceptedScale;
        _roundCap = _acceptedRoundCap;
        SeedText = Invariant(_current);
        Notice = message ?? string.Empty;
    }

    /// <summary>确认开局：给出<b>已接受</b>的地图标识（尚未搭成预览的候选不会被带进对局）。此后本模型不再接受操作。</summary>
    public string Confirm()
    {
        EnsureOpen();
        _current = _accepted;
        _players = _acceptedPlayers;
        _mode = _acceptedMode;
        _themeId = _acceptedThemeId;
        _scale = _acceptedScale;
        _roundCap = _acceptedRoundCap;
        SeedText = Invariant(_current);
        IsConfirmed = true;
        return CurrentId;
    }

    /// <summary>
    /// 从带入面板返回首页：按一个已确认的模型重开一个可操作的新模型——种子、人数、主题、规格、玩法、难度与回合上限都与确认时相同，提示清空，已接受。
    /// </summary>
    public static MapSelectModel Reopen(MapSelectModel confirmed)
    {
        ArgumentNullException.ThrowIfNull(confirmed);
        if (!confirmed.IsConfirmed)
        {
            throw new InvalidOperationException("只有已确认开局的选择才需要重开。");
        }

        var choice = new NewGameChoice(confirmed.Mode, confirmed.Players, confirmed.Difficulty)
        {
            RoundCap = confirmed.RoundCap,
            ThemeId = confirmed.ThemeId,
            Scale = confirmed.Scale,
        };
        var model = new MapSelectModel(confirmed.MapSeed, choice);
        model.Accept();
        return model;
    }

    private static AiDifficulty Defined(AiDifficulty difficulty) =>
        Enum.IsDefined(difficulty) ? difficulty : throw new ArgumentOutOfRangeException(nameof(difficulty), difficulty, "未知难度。");

    private static string Invariant(ulong value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>状态迁移的唯一出口：清提示、同步输入框文本，返回标识是否变了（种子、人数、主题或规格）。</summary>
    private bool Move(ulong seed, int players, string themeId, CampaignScale scale)
    {
        bool changed = seed != _current
            || players != _players
            || !string.Equals(themeId, _themeId, StringComparison.Ordinal)
            || scale != _scale;
        _current = seed;
        _players = players;
        _themeId = themeId;
        _scale = scale;
        SeedText = Invariant(seed);
        Notice = string.Empty;
        return changed;
    }

    private void EnsureOpen()
    {
        if (IsConfirmed)
        {
            throw new InvalidOperationException("已确认开局，新局界面不再接受操作。");
        }
    }
}
