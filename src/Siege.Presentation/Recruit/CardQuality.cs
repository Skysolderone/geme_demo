using Siege.Core.Board;

namespace Siege.Presentation.Recruit;

/// <summary>
/// 盲盒征召卡面品质档位（2026-11-21-clash-recruit-reveal-design.md）：与具体玩法单位解耦、可替换的四档视觉表现。
/// 全程纯整数（毫秒与千分比），不包含任何浮点数。
/// </summary>
public enum CardQualityTier
{
    /// <summary>普通。</summary>
    Common = 0,

    /// <summary>精良。</summary>
    Uncommon = 1,

    /// <summary>稀有。</summary>
    Rare = 2,

    /// <summary>史诗。</summary>
    Epic = 3,
}

/// <summary>
/// 一种品质档位的翻牌节奏与视觉参数（单位全为毫秒、千分比与十六进制色号）。
/// </summary>
public sealed record CardQualityStyle(
    CardQualityTier Tier,
    string Name,
    int PreShakeMs,
    int FlipHalfMs,
    int EdgePauseMs,
    int RevealMs,
    int ScalePeakPermille,
    int ExtraRevealPauseMs,
    string BorderHex,
    string BadgeBgHex,
    string BadgeFgHex,
    string GlowHex,
    string FlashHex);

/// <summary>
/// 品质样式查表（零浮点）。
/// </summary>
public static class CardQualityStyles
{
    public static readonly CardQualityStyle Common = new(
        CardQualityTier.Common,
        "普通",
        PreShakeMs: 0,
        FlipHalfMs: 150,
        EdgePauseMs: 0,
        RevealMs: 180,
        ScalePeakPermille: 1000,
        ExtraRevealPauseMs: 0,
        BorderHex: "#7a8499",
        BadgeBgHex: "#2c3242",
        BadgeFgHex: "#c7d0e2",
        GlowHex: "#7a8499",
        FlashHex: "#ffffff");

    public static readonly CardQualityStyle Uncommon = new(
        CardQualityTier.Uncommon,
        "精良",
        PreShakeMs: 0,
        FlipHalfMs: 160,
        EdgePauseMs: 0,
        RevealMs: 200,
        ScalePeakPermille: 1050,
        ExtraRevealPauseMs: 0,
        BorderHex: "#52c47c",
        BadgeBgHex: "#1b3d2b",
        BadgeFgHex: "#9ef0be",
        GlowHex: "#52c47c",
        FlashHex: "#b6ffd2");

    public static readonly CardQualityStyle Rare = new(
        CardQualityTier.Rare,
        "稀有",
        PreShakeMs: 0,
        FlipHalfMs: 160,
        EdgePauseMs: 130,
        RevealMs: 220,
        ScalePeakPermille: 1110,
        ExtraRevealPauseMs: 180,
        BorderHex: "#4b9cff",
        BadgeBgHex: "#173259",
        BadgeFgHex: "#a8d4ff",
        GlowHex: "#4b9cff",
        FlashHex: "#cce6ff");

    public static readonly CardQualityStyle Epic = new(
        CardQualityTier.Epic,
        "史诗",
        PreShakeMs: 90,
        FlipHalfMs: 160,
        EdgePauseMs: 160,
        RevealMs: 240,
        ScalePeakPermille: 1150,
        ExtraRevealPauseMs: 240,
        BorderHex: "#f5b841",
        BadgeBgHex: "#4a3210",
        BadgeFgHex: "#ffe299",
        GlowHex: "#f5b841",
        FlashHex: "#fff2c2");

    /// <summary>按档位取样式表。</summary>
    public static CardQualityStyle For(CardQualityTier tier) => tier switch
    {
        CardQualityTier.Common => Common,
        CardQualityTier.Uncommon => Uncommon,
        CardQualityTier.Rare => Rare,
        CardQualityTier.Epic => Epic,
        _ => throw new ArgumentOutOfRangeException(nameof(tier), tier, "未知卡面品质档位。"),
    };

    /// <summary>单张卡完整翻开所需总毫秒数。</summary>
    public static int TotalFlipMs(CardQualityStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        return style.PreShakeMs + style.FlipHalfMs + style.EdgePauseMs + style.RevealMs;
    }
}

/// <summary>
/// 可替换的 4 级卡面品质解析链：
/// 1. 实例上下文 <c>instanceContext["quality_tier"]</c>（<c>common/uncommon/rare/epic</c> 或 <c>0..3</c>）；
/// 2. 可选外部回调 <see cref="CustomResolver"/>；
/// 3. 按兵种覆盖表 <see cref="SetTypeOverride"/>；
/// 4. 默认 10 兵种品质映射。
/// </summary>
public sealed class CardQualityResolver
{
    public const string ContextKey = "quality_tier";

    private readonly Dictionary<PieceType, CardQualityTier> _overrides = [];

    /// <summary>第 2 优先级：自定义品质解析回调（返回 <c>null</c> 即回落到下一级）。</summary>
    public Func<PieceType, IReadOnlyDictionary<string, string>?, CardQualityTier?>? CustomResolver { get; set; }

    /// <summary>设置第 3 优先级的兵种覆盖。</summary>
    public void SetTypeOverride(PieceType type, CardQualityTier tier) => _overrides[type] = tier;

    /// <summary>清除某个兵种的覆盖。</summary>
    public void ClearTypeOverride(PieceType type) => _overrides.Remove(type);

    /// <summary>清空全部兵种覆盖。</summary>
    public void ClearAllOverrides() => _overrides.Clear();

    /// <summary>按 4 级优先级解析一张征召卡的品质档位。</summary>
    public CardQualityTier Resolve(PieceType type, IReadOnlyDictionary<string, string>? instanceContext = null)
    {
        if (instanceContext is not null
            && instanceContext.TryGetValue(ContextKey, out string? raw)
            && TryParseTier(raw, out CardQualityTier fromContext))
        {
            return fromContext;
        }

        if (CustomResolver?.Invoke(type, instanceContext) is { } fromCustom)
        {
            return fromCustom;
        }

        if (_overrides.TryGetValue(type, out CardQualityTier fromOverride))
        {
            return fromOverride;
        }

        return DefaultFor(type);
    }

    /// <summary>第 4 优先级：覆盖全部 10 种单位的默认品质映射。</summary>
    public static CardQualityTier DefaultFor(PieceType type) => type switch
    {
        PieceType.Basic or PieceType.Boundary or PieceType.Artisan => CardQualityTier.Common,
        PieceType.Fortress or PieceType.Line or PieceType.Chain => CardQualityTier.Uncommon,
        PieceType.Synergy or PieceType.Sentry or PieceType.Bannerman => CardQualityTier.Rare,
        PieceType.Multiplier => CardQualityTier.Epic,
        _ => CardQualityTier.Common,
    };

    /// <summary>解析品质字符串或数字（<c>common/uncommon/rare/epic</c> 或 <c>0..3</c>）。</summary>
    public static bool TryParseTier(string? text, out CardQualityTier tier)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            tier = CardQualityTier.Common;
            return false;
        }

        string trimmed = text.Trim();
        switch (trimmed.ToLowerInvariant())
        {
            case "common":
            case "0":
                tier = CardQualityTier.Common;
                return true;
            case "uncommon":
            case "1":
                tier = CardQualityTier.Uncommon;
                return true;
            case "rare":
            case "2":
                tier = CardQualityTier.Rare;
                return true;
            case "epic":
            case "3":
                tier = CardQualityTier.Epic;
                return true;
            default:
                tier = CardQualityTier.Common;
                return false;
        }
    }
}
