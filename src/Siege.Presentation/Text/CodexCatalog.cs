using System.Collections.Immutable;
using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Core.Simul;
using Siege.Presentation.Recruit;

namespace Siege.Presentation.Text;

/// <summary>玩法图鉴「核心规则」页的一段条目。</summary>
public sealed record CodexSection(string Title, string Badge, string Summary, ImmutableArray<string> Bullets);

/// <summary>玩法图鉴「经典单位」页的只读条目（供设置与图鉴完整性契约校验）。</summary>
public sealed record CodexUnitEntry(PieceType Type, string Name, string RoleTag, string Effect);

/// <summary>玩法图鉴「单位图鉴」页的一个专属单位/建筑条目。</summary>
public sealed record CodexSimulUnitEntry(
    SimulUnitType Unit,
    PieceType CarrierType,
    CardQualityTier Quality,
    string Name,
    string KindTag,
    string RoleTag,
    string StatsTag,
    string Effect);

/// <summary>玩法图鉴「多子协同」页的一条多子地图协同/改地条目。</summary>
public sealed record CodexSimulSynergyEntry(string Category, string Name, string Trigger, string Effect);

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
            "多子共鸣",
            "全员背对背选卡并同时部署，8 种专属单位在紧凑浮空岛上即时织就连线、圣域、光环与永久改地。",
            [
                "选图与选出生点：按人数生成紧凑浮空岛，开局后各自盲选出生座位并进入悬停蓝图预览。",
                "盲盒征召与同时部署：8 种专属单位分属四档品质（含万能星穹仪）；按顺位抽卡与同区隔一格部署（基础上限 3 个）。",
                "冲突与动态重算：同格冲突只读回合初盘面与场域；围杀提子后即时重算场域，支撑节点失守将触发连锁崩解。",
                "自动永久改地：筑工、盾卫、熔炉成阵直接改变桥梁、土路、高程、浅滩与石栅，无手动改造指令。",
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

    /// <summary>全部十种可部署单位的图鉴条目（保留完整目录供基础覆盖测试核对）。</summary>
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

    /// <summary>同时部署 8 种专属单位与建筑图鉴（只读目录，品质与文案均与对局同步）。</summary>
    public static ImmutableArray<CodexSimulUnitEntry> SimulUnits { get; } = BuildSimulUnits();

    private static ImmutableArray<CodexSimulUnitEntry> BuildSimulUnits()
    {
        CardQualityResolver resolver = CardQualityResolver.ForSimul();
        return
        [
            .. SimulUnitCatalog.Order.Select(unit =>
            {
                PieceType carrier = SimulUnitCodec.ToCarrier(unit);
                return new CodexSimulUnitEntry(
                    unit,
                    carrier,
                    resolver.Resolve(carrier),
                    SimulTexts.UnitName(unit),
                    SimulTexts.UnitKindTag(unit),
                    SimulTexts.UnitRoleTag(unit),
                    SimulTexts.UnitStatsTag(unit),
                    SimulTexts.UnitEffect(unit));
            }),
        ];
    }

    /// <summary>四大类多子地图联动总览（几何连线/圣域、跨兵种组合、实时光环、自动永久改地）。</summary>
    public static ImmutableArray<CodexSimulSynergyEntry> SimulSynergies { get; } =
    [
        new("空间几何", "盾墙连线", "同阵营双盾卫同列/行间隔 2–3 格（无障碍且高差 < 2）", "单向切断非己方跨越该线的气边；己方通行无阻"),
        new("空间几何", "交叉火廊", "双哨塔同列/行间隔 2–4 格（无遮挡高峰）", "整廊纳入己方覆盖，廊内敌方冲突战力 −2 且禁覆"),
        new("空间几何", "石城防线", "双要塞同列/行间隔 2–4 格（无障碍且高差 < 2）", "线内空格己方独占，整线免疫敌方高地压制与远距覆盖"),
        new("空间几何", "双碑气脉", "双方尖碑同列/行间隔 2–5 格（无视障碍深水）", "跨地形合为同一整体共享退路与军势"),
        new("空间几何", "三角圣域", "三座不共线方尖碑两两切比雪夫 ≤ 5", "纯整数叉积域内空格独占，内部整体 ×1.5（不叠乘）"),
        new("实时组合", "烽火要塞", "要塞与哨塔气边相邻", "要塞获直线距离 2 远距覆盖，四邻敌方冲突 −1"),
        new("实时组合", "铁壁阵线", "盾卫与要塞气边相邻", "自身及共有邻接空格免疫敌方高地压制与火廊减益"),
        new("实时组合", "穿林伏击", "哨塔与织地师气边相邻", "产生覆盖穿透林地阻挡，可将林地纳入覆盖目标"),
        new("实时组合", "灵脉林阵", "织地师与方尖碑同整体或切比雪夫 ≤ 2", "气脉连线覆灵林，敌方禁覆且线内友军基础军势 +2"),
        new("实时光环", "生机林域", "同整体 ≥ 2 枚或两枚织地师切比雪夫 ≤ 2", "域内荒漠计分、空浅滩算气、友军军势 +1、敌方禁支援"),
        new("实时光环", "星穹领域", "星穹仪同整体或切比雪夫 ≤ 2 集齐 3 类友军", "5×5 域内己方冲突 +2；域内每 1 个激活效果令己方领地 +1"),
        new("永久改地", "双筑工直连", "双筑工 2–4 格（含至少 1 枚新落盘，d5 构筑期限本岛）", "全未架桥深水永久架桥，否则将沿线林地/沼泽开为土路"),
        new("永久改地", "三筑工抬高地", "3 枚筑工构成 2×2 L 形", "优先抬高空缺第 4 格（否则抬高拐角格）高程 +1，上限 2"),
        new("永久改地", "磐石工程", "筑工与盾卫气边相邻", "沿共有物理四邻尚未立栅的气边按优先级永久筑起石栅栏"),
        new("永久改地", "破壁工坊", "筑工与地脉熔炉气边相邻", "优先拆毁邻敌木桥还原深水，无桥则抬升邻敌空格为陡崖"),
        new("永久改地", "双熔炉裂变", "双地脉熔炉同列/行间隔 2–4 格", "林沼焦化为岩台、深水蒸发为浅滩，并永久震碎沿线石栅"),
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
