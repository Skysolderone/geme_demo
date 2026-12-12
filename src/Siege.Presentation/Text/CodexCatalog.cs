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
            "经典模式 · 轮流部署",
            "轮流行动",
            "看清对手每一步布局，逐轮扩张领地并合围吃子。",
            [
                "开局阶段：大图先在海图上自由点选旗格插旗锁定，小图各玩家盲选出生座位。",
                "前 3 轮为构筑期：只能在本方旗周 / 出生座位内构筑与改造。",
                "第 4 轮起全图开放：每轮按先手顺序依次征募、部署或 Pass。",
                "终局判定：全员连续 Pass、仅余一人存活，或大图达到第 60 轮上限时按总势力结算名次。",
            ]),
        new(
            "新玩法 · 同时部署",
            "盲盒博弈",
            "全员背对背选卡并同时部署，同格碰撞即触发战力比拼与反超。",
            [
                "当前仅限浮空岛小图：盲选出生座位后同时进入回合循环。",
                "盲盒征募：每轮抽取待揭晓卡牌，依次翻牌定阵型后再同时落子。",
                "冲突格掷骰加权拼点：胜者落子站场，败者返还并触发逆风追赶补偿。",
                "信物联动：地图上的信物占住即生效，信物槽可按策略调整触发顺序。",
            ]),
        new(
            "领地覆盖与胜负计分",
            "核心算力",
            "总势力 = 独占领地格分 + 连通单位军势，靠气边与地形拉满优势。",
            [
                "相连成串：四方向有气边相邻的同阵营单位连为一体，共同计算气与军势。",
                "合围提子：棋串在气边彻底归零时被全数提掉，释放空间并重算覆盖。",
                "覆盖争夺：我方单独覆盖的空地算作独占领地；双方同时覆盖则为争夺空地。",
                "高地与地表：站上高台（h=2）与特殊地形会直接影响覆盖范围和军势修正。",
            ]),
        new(
            "开局插旗与带入带出",
            "长期档案",
            "胜利或保本退场带回补给点与信物，下一局自由携带入场。",
            [
                "安全格位：档案可配置开局带入信物，部分珍贵信物可投保防止战败遗失。",
                "完赛结算：名次越高带出越多补给点，地图拾取的新信物也可收入库中。",
                "信息提示条：对局内快捷键 1–4 可切换盘面 / 势力 / 信物 / 顺序四层视图。",
                "反手撤回：部署确认前随时右键撤回暂放，匠人可按 E 切换桥梁、栅栏与烧林。",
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
