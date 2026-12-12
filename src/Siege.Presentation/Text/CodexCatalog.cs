using System.Collections.Immutable;
using Siege.Core.Board;
using Siege.Core.PieceRelics;

namespace Siege.Presentation.Text;

/// <summary>玩法图鉴「核心规则」页的一段条目。</summary>
public sealed record CodexSection(string Title, string Badge, string Summary, ImmutableArray<string> Bullets);

/// <summary>玩法图鉴「单位图鉴」页的一个兵种条目。</summary>
public sealed record CodexUnitEntry(PieceType Type, string Name, string RoleTag, string Effect);

/// <summary>玩法图鉴「信物图鉴」页的一个信物条目。</summary>
public sealed record CodexRelicEntry(RelicKind Kind, string Name, bool IsRare, string Effect);

/// <summary>玩法图鉴「地形与高度」页的一种地表条目。</summary>
public sealed record CodexSurfaceEntry(Surface Surface, string Name, string Modifier, string Rule);

/// <summary>玩法图鉴「地形与高度」页的一档高程条目。</summary>
public sealed record CodexHeightEntry(int Height, string Summary);

/// <summary>
/// 玩法说明与图鉴的只读数据目录（零引擎依赖、无浮点、不直接调用规则计算入口）：
/// 所有名称与效果文案均复用 <see cref="Labels"/> 与 <see cref="CarryTexts"/>，保证与对局内显示同源一致。
/// </summary>
public static class CodexCatalog
{
    /// <summary>核心规则章节。</summary>
    public static ImmutableArray<CodexSection> CoreRules { get; } =
    [
        new(
            "同时部署 · 回合流转",
            "核心玩法",
            "全员背对背选卡与部署，所有玩家部署提交完成后统一揭晓并结束本回合。",
            [
                "选图与选出生点：按人数生成紧凑浮空岛，开局后各自盲选出生座位。",
                "构筑与开放期：前 3 回合仅限在本方出生区 / 出生座内构筑，第 4 回合起全图开放。",
                "盲盒征召与同时部署：每回合按先手固定结算顺位并抽取盲盒，各玩家同时配置信物槽并暂放单位（基础上限 3 个，同区不相邻）。",
                "全部提交即结算：所有参赛玩家提交部署后立即揭晓，冲突拼点、按顺位围杀并重算活形势力，随即结束本回合。",
            ]),
        new(
            "领地覆盖与胜负计分",
            "核心算力",
            "总势力 = 独占领地格分 + 连通单位军势，全灭不判负。",
            [
                "相连成串：四方向有气边相邻的同阵营单位连为一体，共同计算气与军势。",
                "合围提子：棋串在气边彻底归零时被全数提掉，释放空间并重算覆盖。",
                "活形锁地：已确定的活形内部格双方均禁止落入，且直接算作所有者领地。",
                "终局判定：仅剩 1 名未认输玩家、非活形空地占满、全员零部署或达到 100 回合上限时按势力名次结算。",
            ]),
        new(
            "信物插槽与带入带出",
            "长期档案",
            "地图信物占格即得、失地即失；档案可带入并在终局奖池清算带出。",
            [
                "地图信物：占住来源格即取得，下回合起装入 5 个固定槽（前 2 个为安全槽）方才生效。",
                "安全格位：开局可从档案配置带入信物与投保，终局时胜者可从奖池挑选战利品带回库中。",
                "信息提示条：对局内快捷键 1–4 可切换盘面 / 势力 / 信物 / 顺序四层视图。",
                "反手撤回：提交前随时右键撤回暂放或 C 清空，提交后在全员揭晓前可按 Backspace 撤回修改。",
            ]),
    ];

    /// <summary>全部十种可部署单位的图鉴条目。</summary>
    public static ImmutableArray<CodexUnitEntry> Units { get; } =
    [
        new(PieceType.Basic, Labels.Piece(PieceType.Basic), "基础填充", Labels.PieceEffect(PieceType.Basic)),
        new(PieceType.Fortress, Labels.Piece(PieceType.Fortress), "高甲核心", Labels.PieceEffect(PieceType.Fortress)),
        new(PieceType.Line, Labels.Piece(PieceType.Line), "直线连阵", Labels.PieceEffect(PieceType.Line)),
        new(PieceType.Multiplier, Labels.Piece(PieceType.Multiplier), "全串倍增", Labels.PieceEffect(PieceType.Multiplier)),
        new(PieceType.Synergy, Labels.Piece(PieceType.Synergy), "多类协同", Labels.PieceEffect(PieceType.Synergy)),
        new(PieceType.Artisan, Labels.Piece(PieceType.Artisan), "地形改造", Labels.PieceEffect(PieceType.Artisan)),
        new(PieceType.Bannerman, Labels.Piece(PieceType.Bannerman), "信物联动", Labels.PieceEffect(PieceType.Bannerman)),
        new(PieceType.Chain, Labels.Piece(PieceType.Chain), "长串连结", Labels.PieceEffect(PieceType.Chain)),
        new(PieceType.Sentry, Labels.Piece(PieceType.Sentry), "贴敌压制", Labels.PieceEffect(PieceType.Sentry)),
        new(PieceType.Boundary, Labels.Piece(PieceType.Boundary), "守土防线", Labels.PieceEffect(PieceType.Boundary)),
    ];

    /// <summary>新玩法（同时部署）八种单位的图鉴条目，名称与效果取自 <see cref="SimulTexts"/>。</summary>
    public static ImmutableArray<CodexUnitEntry> SimulUnits { get; } =
    [
        .. Core.Simul.SimulUnitCatalog.Order.Select(u =>
        {
            PieceType carrier = Core.Simul.SimulUnitCodec.ToCarrier(u);
            return new CodexUnitEntry(
                carrier,
                SimulTexts.UnitName(carrier),
                SimulTexts.UnitRoleTag(carrier),
                SimulTexts.UnitEffect(carrier));
        }),
    ];

    /// <summary>全部五种信物的图鉴条目。</summary>
    public static ImmutableArray<CodexRelicEntry> Relics { get; } =
    [
        .. RelicKinds.Order.Select(kind => new CodexRelicEntry(
            kind,
            CarryTexts.Relic(kind),
            RelicKinds.TierOf(kind) == RelicTier.Rare,
            CarryTexts.Effect(kind))),
    ];

    /// <summary>全部九种地表的图鉴条目（按枚举顺序遍历，不直接比较新地表）。</summary>
    public static ImmutableArray<CodexSurfaceEntry> Surfaces { get; } =
    [
        .. Enum.GetValues<Surface>().Select(surface => new CodexSurfaceEntry(
            surface,
            surface.DisplayName(),
            Labels.TerrainModifier(surface),
            Labels.SurfaceRule(surface) ?? "常规可行地表，无额外覆盖或气边限制")),
    ];

    /// <summary>三档高程的图鉴条目。</summary>
    public static ImmutableArray<CodexHeightEntry> Heights { get; } =
    [
        new(0, Labels.HeightModifier(0)),
        new(1, Labels.HeightModifier(1)),
        new(2, Labels.HeightModifier(2)),
    ];
}
