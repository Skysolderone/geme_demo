using System.Collections.Immutable;
using Siege.Core.Board;
using Siege.Core.Recruit;

namespace Siege.Core.Simul;

/// <summary>
/// 新玩法（simul-unit-redesign）八种专属单位类型：3 名作战单位 + 5 座战略/奇观建筑，对应四档盲盒品质 × 2。
/// 与经典模式的 <see cref="PieceType"/> 完全隔离。
/// </summary>
public enum SimulUnitType
{
    /// <summary>普通 · 单位：盾卫（稳健前排，双盾卫形成单向盾墙）。</summary>
    Shieldbearer = 0,

    /// <summary>普通 · 单位：筑工（工程基干，多子触发架桥/开土路/抬高地等永久改地）。</summary>
    Builder = 1,

    /// <summary>精良 · 建筑：哨塔（远距覆盖、额外支援，双哨塔形成交叉火廊）。</summary>
    Watchtower = 2,

    /// <summary>精良 · 单位：织地师（无视沼泽/岩石覆盖限制，多子展开生机林域）。</summary>
    Geomancer = 3,

    /// <summary>稀有 · 建筑：要塞（最高单体战力与军势，双要塞形成石城防线）。</summary>
    Bastion = 4,

    /// <summary>稀有 · 建筑：方尖碑（双碑跨地形气脉，三碑三角圣域）。</summary>
    Obelisk = 5,

    /// <summary>史诗 · 建筑：地脉熔炉（封锁邻敌支援，双熔炉焦土碎栅）。</summary>
    MagmaForge = 6,

    /// <summary>史诗 · 建筑：星穹仪（万能共鸣节点，集齐多类展开 5×5 星穹领域）。</summary>
    Astrolabe = 7,
}

/// <summary>新玩法单位类别。</summary>
public enum SimulUnitCategory
{
    Unit,
    Building,
}

/// <summary>新玩法单位盲盒品质档位。</summary>
public enum SimulUnitRarity
{
    Common = 0,
    Uncommon = 1,
    Rare = 2,
    Epic = 3,
}

/// <summary>
/// 新玩法 8 种专属单位目录、未校准数值常量、征募池与开局手牌配置。
/// 所有数值均标为 <c>Uncalibrated</c> 初值，严禁直接复用经典 <see cref="Scoring.PieceEffects"/>。
/// </summary>
public static class SimulUnitCatalog
{
    /// <summary>未校准征募权重（总和 100：普通 50% / 精良 28% / 稀有 16% / 史诗 6%）。</summary>
    public const int UncalibratedShieldbearerWeight = 26;
    public const int UncalibratedBuilderWeight = 24;
    public const int UncalibratedWatchtowerWeight = 14;
    public const int UncalibratedGeomancerWeight = 14;
    public const int UncalibratedBastionWeight = 8;
    public const int UncalibratedObeliskWeight = 8;
    public const int UncalibratedMagmaForgeWeight = 3;
    public const int UncalibratedAstrolabeWeight = 3;

    /// <summary>全部 8 种新玩法单位的固定顺序（枚举序 = 征募与并列打破序）。</summary>
    public static readonly ImmutableArray<SimulUnitType> Order =
    [
        SimulUnitType.Shieldbearer,
        SimulUnitType.Builder,
        SimulUnitType.Watchtower,
        SimulUnitType.Geomancer,
        SimulUnitType.Bastion,
        SimulUnitType.Obelisk,
        SimulUnitType.MagmaForge,
        SimulUnitType.Astrolabe,
    ];

    /// <summary>对应视觉载体 <see cref="PieceType"/> 的征募池顺序。</summary>
    public static readonly ImmutableArray<PieceType> SamplingPoolOrder =
        [.. Order.Select(SimulUnitCodec.ToCarrier)];

    /// <summary>新玩法开局手牌：盾卫 ×3 + 筑工 ×2（共 5 枚，以载体类型表达）。</summary>
    public static readonly ImmutableArray<(PieceType Type, int Count)> InitialHand =
    [
        (SimulUnitCodec.ToCarrier(SimulUnitType.Shieldbearer), 3),
        (SimulUnitCodec.ToCarrier(SimulUnitType.Builder), 2),
    ];

    /// <summary>新玩法征募加权抽样表（整数倍缩放沿用 <see cref="RecruitWeights.SamplingScale"/>）。</summary>
    public static int[] SamplingTable() =>
    [
        checked(UncalibratedShieldbearerWeight * RecruitWeights.SamplingScale),
        checked(UncalibratedBuilderWeight * RecruitWeights.SamplingScale),
        checked(UncalibratedWatchtowerWeight * RecruitWeights.SamplingScale),
        checked(UncalibratedGeomancerWeight * RecruitWeights.SamplingScale),
        checked(UncalibratedBastionWeight * RecruitWeights.SamplingScale),
        checked(UncalibratedObeliskWeight * RecruitWeights.SamplingScale),
        checked(UncalibratedMagmaForgeWeight * RecruitWeights.SamplingScale),
        checked(UncalibratedAstrolabeWeight * RecruitWeights.SamplingScale),
    ];

    /// <summary>未校准基础权重。</summary>
    public static int WeightOf(SimulUnitType unit) => unit switch
    {
        SimulUnitType.Shieldbearer => UncalibratedShieldbearerWeight,
        SimulUnitType.Builder => UncalibratedBuilderWeight,
        SimulUnitType.Watchtower => UncalibratedWatchtowerWeight,
        SimulUnitType.Geomancer => UncalibratedGeomancerWeight,
        SimulUnitType.Bastion => UncalibratedBastionWeight,
        SimulUnitType.Obelisk => UncalibratedObeliskWeight,
        SimulUnitType.MagmaForge => UncalibratedMagmaForgeWeight,
        SimulUnitType.Astrolabe => UncalibratedAstrolabeWeight,
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "未知新玩法单位。"),
    };

    /// <summary>同格冲突基础战力（未校准初值）。</summary>
    public static int BaseConflictPower(SimulUnitType unit) => unit switch
    {
        SimulUnitType.Shieldbearer => 2,
        SimulUnitType.Builder => 1,
        SimulUnitType.Watchtower => 2,
        SimulUnitType.Geomancer => 1,
        SimulUnitType.Bastion => 4,
        SimulUnitType.Obelisk => 1,
        SimulUnitType.MagmaForge => 3,
        SimulUnitType.Astrolabe => 2,
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "未知新玩法单位。"),
    };

    /// <summary>同格冲突基础战力（经载体强校验解码）。</summary>
    public static int BaseConflictPower(PieceType carrier) =>
        BaseConflictPower(SimulUnitCodec.FromCarrier(carrier));

    /// <summary>势力计分基础军势（未校准初值）。</summary>
    public static int BaseScorePower(SimulUnitType unit) => unit switch
    {
        SimulUnitType.Shieldbearer => 1,
        SimulUnitType.Builder => 1,
        SimulUnitType.Watchtower => 1,
        SimulUnitType.Geomancer => 1,
        SimulUnitType.Bastion => 4,
        SimulUnitType.Obelisk => 1,
        SimulUnitType.MagmaForge => 2,
        SimulUnitType.Astrolabe => 2,
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "未知新玩法单位。"),
    };

    /// <summary>势力计分基础军势（经载体强校验解码）。</summary>
    public static int BaseScorePower(PieceType carrier) =>
        BaseScorePower(SimulUnitCodec.FromCarrier(carrier));

    /// <summary>单位或建筑类别。</summary>
    public static SimulUnitCategory CategoryOf(SimulUnitType unit) => unit switch
    {
        SimulUnitType.Shieldbearer or SimulUnitType.Builder or SimulUnitType.Geomancer => SimulUnitCategory.Unit,
        SimulUnitType.Watchtower or SimulUnitType.Bastion or SimulUnitType.Obelisk
            or SimulUnitType.MagmaForge or SimulUnitType.Astrolabe => SimulUnitCategory.Building,
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "未知新玩法单位。"),
    };

    /// <summary>盲盒品质档位。</summary>
    public static SimulUnitRarity RarityOf(SimulUnitType unit) => unit switch
    {
        SimulUnitType.Shieldbearer or SimulUnitType.Builder => SimulUnitRarity.Common,
        SimulUnitType.Watchtower or SimulUnitType.Geomancer => SimulUnitRarity.Uncommon,
        SimulUnitType.Bastion or SimulUnitType.Obelisk => SimulUnitRarity.Rare,
        SimulUnitType.MagmaForge or SimulUnitType.Astrolabe => SimulUnitRarity.Epic,
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "未知新玩法单位。"),
    };

    /// <summary>是否为非史诗单位（星穹仪可顶替这 6 种）。</summary>
    public static bool IsNonEpic(SimulUnitType unit) => RarityOf(unit) != SimulUnitRarity.Epic;

    /// <summary>中文显示名。</summary>
    public static string DisplayName(SimulUnitType unit) => unit switch
    {
        SimulUnitType.Shieldbearer => "盾卫",
        SimulUnitType.Builder => "筑工",
        SimulUnitType.Watchtower => "哨塔",
        SimulUnitType.Geomancer => "织地师",
        SimulUnitType.Bastion => "要塞",
        SimulUnitType.Obelisk => "方尖碑",
        SimulUnitType.MagmaForge => "地脉熔炉",
        SimulUnitType.Astrolabe => "星穹仪",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "未知新玩法单位。"),
    };

    /// <summary>经载体类型获取新玩法单位中文名。</summary>
    public static string DisplayName(PieceType carrier) =>
        DisplayName(SimulUnitCodec.FromCarrier(carrier));
}
