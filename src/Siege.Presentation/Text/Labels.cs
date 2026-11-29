using System.Collections.Immutable;
using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Core.Scoring;
using Siege.Presentation.Style;

namespace Siege.Presentation.Text;

/// <summary>
/// 面向玩家的名称与文案片段。只做"值 → 文字"的映射，不做任何规则判断。
/// 坐标一律经 <see cref="Coord.ToNotation"/> 输出围棋记法，本类不含第二套坐标映射。
/// </summary>
public static class Labels
{
    /// <summary>两种读法差集的地形原因（tactical-layers「差集可由地形解释」）。</summary>
    public static string TerrainReason(Layers.TerrainReason reason) => reason switch
    {
        Layers.TerrainReason.Cliff => "崖壁",
        Layers.TerrainReason.Fence => "栅栏",
        Layers.TerrainReason.AcrossWater => "隔岸",
        Layers.TerrainReason.Forest => "林地",
        Layers.TerrainReason.Marsh => "沼泽",
        Layers.TerrainReason.Crag => "岩台",
        Layers.TerrainReason.Shallows => "浅滩",
        Layers.TerrainReason.Rock => "岩石",
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "未知地形原因。"),
    };

    /// <summary>
    /// 新地表的一句规则说明（盘面层图例；与 terrain「格属性」表的"规则差别"一致）。草地 / 土路 / 林地 / 深水不在图例里，返回 <c>null</c>。
    /// </summary>
    public static string? SurfaceRule(Surface surface) => surface switch
    {
        Surface.Grass or Surface.Road or Surface.Forest => null,
        Surface.DeepWater => "深水：可落子，空着时不算气、不被覆盖",
        Surface.Rock => "岩石：其上的棋子不产生覆盖",
        Surface.Desert => "荒漠：独占也不计领地分",
        Surface.Marsh => "沼泽：其上的棋子不产生覆盖",
        Surface.Crag => "岩台：其上的棋子多覆盖直线远一格",
        Surface.Shallows => "浅滩：空着时不算气",
        _ => throw new ArgumentOutOfRangeException(nameof(surface), surface, "未知地表。"),
    };

    /// <summary>棋子类型名称。</summary>
    public static string Piece(PieceType type) => type switch
    {
        PieceType.Basic => "普通子",
        PieceType.Fortress => "堡垒子",
        PieceType.Line => "连珠子",
        PieceType.Multiplier => "倍增子",
        PieceType.Synergy => "协同子",
        PieceType.Artisan => "匠人",
        // more-pieces-relics：新四种棋子（全名带"子"，同既有六种；终端短名"旗手 / 铁链 / 哨兵 / 界碑"见 Siege.Sim BoardRenderer）。
        PieceType.Bannerman => "旗手子",
        PieceType.Chain => "铁链子",
        PieceType.Sentry => "哨兵子",
        PieceType.Boundary => "界碑子",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "未知棋子类型。"),
    };

    /// <summary>
    /// 棋子效果的一句话（征募面板每行第二行、recruit-panel-redesign 裁决 1 / 7）：口径与 <see cref="PieceEffects"/> 的实现逐条对应，
    /// 每项加值取 Core 的 <c>const</c>（编译期内联，不是对规则入口的调用）；倍率与连珠公式按 <see cref="PowerCalculator"/> 的注释口径写。
    /// 基础军势的 1 / 4 写死在文案里：<c>PieceEffects.BasePower</c> 是规则计算入口，表现层不得调用（守门：<c>UI层不含规则计算Tests</c>），
    /// 数字与 Core 一致由 <c>征募面板行文案Tests</c> 断言。这里只写"选它有什么用"，不复述计分全貌。
    /// </summary>
    public static string PieceEffect(PieceType type) => type switch
    {
        PieceType.Basic => "军势 1，没有特殊效果；最省槽位的填充",
        PieceType.Fortress => "军势 4，单枚最硬",
        PieceType.Line => "横或纵连成 L 枚（L≥2）的线 +L×(L−1)；隔崖、栅栏不成线",
        PieceType.Multiplier => "所在棋串军势整体 ×1.5，每枚叠乘、不封顶，向下取整",
        PieceType.Synergy => $"每枚 +{PieceEffects.SynergyPerType} × 本串其他类型的种数",
        PieceType.Artisan => $"军势 1；落下时可改造一次地形（{Core.Board.TerrainEdit.DisplayName(TerrainEditKind.Bridge)} / {Core.Board.TerrainEdit.DisplayName(TerrainEditKind.Fence)} / {Core.Board.TerrainEdit.DisplayName(TerrainEditKind.Burn)}），之后同普通子",
        PieceType.Bannerman => $"本串每挂 1 件信物 +{PieceEffects.BannerPerRelic}",
        PieceType.Chain => "每枚 +（本串棋子数 − 1），串越大越值",
        PieceType.Sentry => $"每个有气边相邻的非己方棋子 +{PieceEffects.SentryPerForeignStone}，贴着敌人放",
        PieceType.Boundary => $"每个有气边相邻的己方独占空格 +{PieceEffects.BoundaryPerExclusiveCell}，守自家地块",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "未知棋子类型。"),
    };

    /// <summary>
    /// 地形军势修正的一句话（terrain-bonus 裁决 3–7）：如「沼泽 +2」「深水 −1」「草地 ±0」；数值取 Core 的 <see cref="TerrainEffects"/>（唯一一份）。
    /// </summary>
    public static string TerrainModifier(Surface surface) => $"{surface.DisplayName()} {Signed(TerrainEffects.UncalibratedSurfaceModifier(surface))}";

    /// <summary>高度军势修正的一句话：如「高台（h=2）+2」。</summary>
    public static string HeightModifier(int height) =>
        $"{(height switch { 0 => "低地", 1 => "平台", _ => "高台" })}（h={height}）{Signed(TerrainEffects.UncalibratedHeightModifier(height))}";

    private static string Signed(int v) => v > 0 ? $"+{v}" : v < 0 ? $"−{-v}" : "±0";

    /// <summary>
    /// 一次地形改造的文案，如「搭桥 D4」「立栅 E5–E6」「烧林 F4」。动作名取 <see cref="Core.Board.TerrainEdit.DisplayName"/>（唯一一份），
    /// 目标用围棋记法；本方法不判断该改造是否合法。
    /// </summary>
    public static string TerrainEdit(TerrainEdit edit) =>
        $"{Core.Board.TerrainEdit.DisplayName(edit.Kind)} {(edit.Kind == TerrainEditKind.Fence ? Edge(edit.Edge) : edit.Cell.ToNotation())}";

    /// <summary>一条边的文案，如「E5–E6」。两端顺序取 <see cref="FenceEdge"/> 归一后的顺序。</summary>
    public static string Edge(FenceEdge edge) => $"{edge.A.ToNotation()}–{edge.B.ToNotation()}";

    /// <summary>信物种类名称（relic-redesign：挂在棋子上的五种信物；取 <see cref="RelicKinds.DisplayName"/>，不另写一份）。</summary>
    public static string Relic(RelicKind kind) => kind.DisplayName();

    /// <summary>一件信物的文案，如「#3 战鼓」「#5 军旗（P1 带入·保险）」。</summary>
    public static string Relic(RelicToken token) =>
        $"#{token.Id} {Relic(token.Kind)}{(token.Origin is { } o ? $"（{Player(o)} 带入{(token.Insured ? "·保险" : string.Empty)}）" : string.Empty)}";

    /// <summary>AI 难度的显示名（expert-lookahead：图形版选图界面的难度选择）。</summary>
    public static string Difficulty(Siege.Core.Ai.AiDifficulty difficulty) => difficulty switch
    {
        Siege.Core.Ai.AiDifficulty.Easy => "简单",
        Siege.Core.Ai.AiDifficulty.Standard => "标准",
        Siege.Core.Ai.AiDifficulty.Hard => "高难",
        Siege.Core.Ai.AiDifficulty.Expert => "专家",
        _ => throw new ArgumentOutOfRangeException(nameof(difficulty), difficulty, "未知难度。"),
    };

    /// <summary>玩家显示名：阵营名 + 编号，如「红方(P0)」。阵营映射只在 <see cref="FactionTable"/> 一处。</summary>
    public static string Player(PlayerId player) => $"{FactionTable.For(player).Name}({player})";

    /// <summary>战场结算原因文案（battlefield「战场结算」：整轮 Pass / 填满 / 减员 / 上限）。终端与图形版共用这一份。</summary>
    public static string Settlement(Siege.Core.Match.SettlementReason reason) => reason switch
    {
        Siege.Core.Match.SettlementReason.AllPassed => "整轮 Pass",
        Siege.Core.Match.SettlementReason.BoardFull => "填满",
        Siege.Core.Match.SettlementReason.Attrition => "减员",
        Siege.Core.Match.SettlementReason.RoundCap => "上限",
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "未知结算原因。"),
    };

    /// <summary>
    /// 大回合上限提示条（cycle-stop S3）：上限启用且 <c>上限 − 当前大回合 ≤ 5</c> 时给出"第 X 大回合结束时按势力结算"的一句话，否则 <c>null</c>。
    /// 每个大回合开始时由宿主调用一次；条件与文案只在这里，图形版与终端版共用。
    /// </summary>
    public static string? RoundCapNotice(int roundCap, int majorRound)
    {
        if (roundCap <= 0 || roundCap - majorRound > RoundCapNoticeWindow)
        {
            return null;
        }

        int left = roundCap - majorRound;
        return left <= 0
            ? $"第 {roundCap} 大回合结束时按势力结算（本大回合即上限）"
            : $"第 {roundCap} 大回合结束时按势力结算（还剩 {left} 个大回合）";
    }

    /// <summary>提示条出现的窗口：还剩 ≤ 5 个大回合（cycle-stop 裁决 S3）。</summary>
    public const int RoundCapNoticeWindow = 5;

    /// <summary>
    /// 链接图座位布局的一句话（seat-gap-25 E6）：选图说明、插旗面板与新局面板共用，间距只取生成器常量 <see cref="Core.Board.Maps.LinkMapGenerator.SeatGap"/>，不另写数字。
    /// 选图界面的源码不直接引用生成器（选图界面守门），经这里取文案。
    /// </summary>
    public static string SeatLayout => $"玩家各占一个出生座位，座位之间至少隔 {Core.Board.Maps.LinkMapGenerator.SeatGap} 格战场，其余为中立平台";
    /// <summary>
    /// 大图自由插旗的一句话（big-map 裁决 2 / 4 / 5）：插旗面板与新局面板共用，间距与出生范围只取 <see cref="Core.Match.FlagRules"/> 的常量，不另写数字。
    /// </summary>
    public static string FlagLayout =>
        $"全图任一合规格都可插旗，旗与旗之间至少隔 {Core.Match.FlagRules.FlagGap} 格；锁定后旗帜周围 {Core.Match.FlagRules.BirthPlateSide}×{Core.Match.FlagRules.BirthPlateSide} 是构筑范围、{Core.Match.FlagRules.BirthRingSide}×{Core.Match.FlagRules.BirthRingSide} 是出生圈";

    /// <summary>新局界面尺寸选项的显示名（big-map 裁决 11 / large-default 裁决 2）：大 = 150×150 大陆、小 = 浮空岛（标"旧模式"）；边长只取生成器常量。</summary>
    public static string TierName(Core.Board.MapTier tier) =>
        tier == Core.Board.MapTier.Large ? $"大（{Core.Board.Maps.LinkMapGenerator.LargeIslandSide}×{Core.Board.Maps.LinkMapGenerator.LargeIslandSide}）" : "小（浮空岛，旧模式）";

    /// <summary>新局界面的尺寸说明一行（选图界面不直接引用生成器与规则常量，经这里取）；先写大图、后写小图（large-default 裁决 3）。</summary>
    public static string TierHint =>
        $"大：{Core.Board.Maps.LinkMapGenerator.LargeIslandSide}×{Core.Board.Maps.LinkMapGenerator.LargeIslandSide} 大陆、全图自由插旗、第 {Core.Match.MatchOptions.DefaultRoundCapLarge} 大回合到点按势力结算；小：浮空岛、座位盲选（旧模式）。";

    /// <summary>新局界面选小图（旧模式）时的开头说明：座位盲选口径（原 Hud 内联文案逐字搬入，large-default 裁决 3）。</summary>
    public static string SmallMapIntro =>
        $"{SeatLayout}（不可出生）；每名玩家盲选一个座位，前 3 个大回合在自己座位构筑，第 4 大回合起全岛开战。地图由地图种子与人数决定。";

    /// <summary>新局界面选大图时的开头说明。</summary>
    public static string LargeMapIntro =>
        $"大图：{Core.Board.Maps.LinkMapGenerator.LargeIslandSide}×{Core.Board.Maps.LinkMapGenerator.LargeIslandSide} 大陆，{FlagLayout}；第 4 大回合起全图开战，第 {Core.Match.MatchOptions.DefaultRoundCapLarge} 大回合到点按势力结算。地图由地图种子、人数与尺寸决定。";

    /// <summary>信物遗址的档位名（relic-sites 裁决 10）：缩略 / 小地图悬停与 3D 标注共用。</summary>
    public static string RelicSite(RelicTier tier) => tier == RelicTier.Rare ? "稀有信物遗址" : "普通信物遗址";

    /// <summary>稀有遗址区域的悬停读数（relic-zones 裁决 7）：只说区域、不给遗址坐标。</summary>
    public static string RareZone => "稀有信物遗址区域，具体位置需进图探索";

    /// <summary>新局面板大图未选格时"开始"旁的提示（relic-sites 裁决 3）。</summary>
    public static string PickFlagHint => "先在地图上点一格插旗";

    /// <summary>新局面板大图选中格之后"开始"按钮的文案（relic-sites 裁决 3）。</summary>
    public static string PlantAndStart => "插旗并开始";

    /// <summary>大图插旗阶段的构筑期说明（big-map 裁决 5）：前三个大回合限在旗帜周围 13×13 落子、改造。</summary>
    public static string FlagBuildHint =>
        $"前三个大回合限在旗帜周围 {Core.Match.FlagRules.BirthPlateSide}×{Core.Match.FlagRules.BirthPlateSide} 落子、改造；\n第四回合起可在全图行动（含中立平台）。\n全员整轮 Pass、只剩一人，\n或到第 {Core.Match.MatchOptions.DefaultRoundCapLarge} 大回合按势力结算时终局。";

    /// <summary>
    /// 回合横幅的大回合标题（big-map 裁决 6：大图界面明示"第 X / 60 大回合"，分母取对局的大回合上限；小图照旧不带分母）。
    /// </summary>
    public static string MajorRoundTitle(int majorRound, int roundCap, Core.Board.MapTier tier) =>
        tier == Core.Board.MapTier.Large && roundCap > 0 ? $"第 {majorRound} / {roundCap} 大回合" : $"第 {majorRound} 大回合";

    /// <summary>终端大回合开始行的上限段：<c>上限 100（还剩 97）</c>；不启用时 <c>上限 不启用</c>。</summary>
    public static string RoundCapStatus(int roundCap, int majorRound) =>
        roundCap <= 0 ? "上限 不启用" : $"上限 {roundCap}（还剩 {Math.Max(roundCap - majorRound, 0)}）";

    /// <summary>参赛状态文案；参赛中为 <c>null</c>。</summary>
    public static string? Status(PlayerStatus status) => status switch
    {
        PlayerStatus.Active => null,
        PlayerStatus.Resigned => "已弃赛 · 不再行动",
        PlayerStatus.Eliminated => "已出局 · 不再行动",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "未知状态。"),
    };

    /// <summary>势力 / 军势的短写法（≥ 10^6 缩写）。规则与终端版共用 <see cref="PowerNotation.Compact"/> 这唯一一份；只用于显示，比较与排序始终用精确值。</summary>
    public static string CompactPower(System.Numerics.BigInteger value) => PowerNotation.Compact(value);

    /// <summary>势力拆成"领地 + 棋串"的文案，如「势力 39（领地 12 + 棋串 27）」；<paramref name="compact"/> 为真时两处大数用短写法。</summary>
    public static string PowerBreakdown(System.Numerics.BigInteger total, int territory, System.Numerics.BigInteger groups, bool compact) =>
        compact
            ? $"势力 {CompactPower(total)}（领地 {territory} + 棋串 {CompactPower(groups)}）"
            : $"势力 {total}（领地 {territory} + 棋串 {groups}）";

    /// <summary>棋串读法标记的文案（tactical-layers「活形与禁入格的标示」）：已活 / 危险；普通棋串不加文字。</summary>
    public static string GroupMark(Layers.GroupMark mark) => mark switch
    {
        Layers.GroupMark.Normal => string.Empty,
        Layers.GroupMark.Danger => "危险",
        Layers.GroupMark.Alive => "已活",
        _ => throw new ArgumentOutOfRangeException(nameof(mark), mark, "未知棋串标记。"),
    };

    // ---------- 新玩法（simul-a，同时决策）：文案用"单位 / 整体 / 岛 / 部署"，不写"棋盘 / 棋子" ----------

    /// <summary>新局面板玩法选项的显示名。</summary>
    public static string GameModeName(MapSelect.GameMode mode) => mode switch
    {
        MapSelect.GameMode.Classic => "经典（轮流部署）",
        MapSelect.GameMode.Simul => "新玩法（同时部署）",
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "未知玩法。"),
    };

    /// <summary>新局面板选新玩法时的开头说明。</summary>
    public static string SimulIntro =>
        $"新玩法：全员同时准备、同时揭晓；同一格有多人部署时比战力（基础战力 + 回合开始时相接的己方单位数），并列掷骰。"
        + $"每回合部署上限基础 {Core.Simul.SimulRules.DeployLimit} 个单位，插槽里生效的号令信物每件 +1；同一座岛上自己的落点之间至少隔一格；活形内部格双方都不能部署。"
        + "地图上会刷出信物：单位占住信物所在格即取得；取得后的下一回合起，装在插槽里的信物才生效；失去那一格就失去信物。"
        + "全灭不判负；可部署格占满、全员一回合不部署或到回合上限即终局。只开小图（浮空岛）。";

    /// <summary>新玩法下点了大图尺寸时的提示（K4）。</summary>
    public static string SimulTierLocked => "新玩法只开小图（浮空岛）。";

    /// <summary>新玩法的回合标题。</summary>
    public static string SimulRoundTitle(int round) => $"第 {round} 回合";

    /// <summary>新玩法里一名玩家本回合的提交状态（对手只显示这一项，Q09）。</summary>
    public static string SimulSubmitted(bool submitted) => submitted ? "已提交" : "准备中";

    /// <summary>新玩法 AI 决策中的提示（D7）。</summary>
    public static string SimulAiThinking => "AI 思考中…";

    /// <summary>新玩法的终局原因。</summary>
    public static string SimulEndReason(Core.Simul.SimulEndReason reason) => reason switch
    {
        Core.Simul.SimulEndReason.LastPlayerStanding => "只剩一名参赛玩家",
        Core.Simul.SimulEndReason.BoardFull => "可部署格已占满",
        Core.Simul.SimulEndReason.NoDeployRound => "全员一回合未部署",
        Core.Simul.SimulEndReason.RoundCap => "到达回合上限",
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "未知终局原因。"),
    };

    /// <summary>
    /// 冲突的横幅文字：<c>E5 冲突：金方(P0) 3 : 银方(P1) 2，金方(P0) 胜</c>；有掷骰时在胜者前加 <c>掷骰 3 : 3 → 5 : 2，</c>。
    /// 战力含信物加成的投入者在战力后加 <c>（信物 +n）</c>（simul-b B3 E10），如 <c>金方(P0) 3（信物 +1） : 银方(P1) 2</c>；没有加成时文字与段 A 相同。
    /// 战力与骰点原样取自 Core 的冲突记录，本层不重算。
    /// </summary>
    public static string SimulConflictBanner(Core.Simul.SimulConflict conflict)
    {
        ArgumentNullException.ThrowIfNull(conflict);
        string powers = string.Join(" : ", conflict.Entrants.Select(e => $"{Player(e.Player)} {e.Power}{(e.RelicBonus != 0 ? $"（信物 +{e.RelicBonus}）" : string.Empty)}"));
        string dice = conflict.Rolls.IsEmpty ? string.Empty : "掷骰 " + string.Join(" → ", conflict.Rolls.Select(r => string.Join(" : ", r.Select(d => d.Value)))) + "，";
        return $"{conflict.Cell.ToNotation()} 冲突：{powers}，{dice}{Player(conflict.Winner)} 胜";
    }

    /// <summary>冲突格上的飘字：只写战力比与胜方，如 <c>3 : 2 金方胜</c>；有掷骰时写 <c>掷骰 5 : 2 金方胜</c>（末轮骰点）。</summary>
    public static string SimulConflictCallout(Core.Simul.SimulConflict conflict)
    {
        ArgumentNullException.ThrowIfNull(conflict);
        string winner = FactionTable.For(conflict.Winner).Name;
        return conflict.Rolls.IsEmpty
            ? $"{string.Join(" : ", conflict.Entrants.Select(e => e.Power))} {winner}胜"
            : $"掷骰 {string.Join(" : ", conflict.Rolls[^1].Select(d => d.Value))} {winner}胜";
    }

    /// <summary>坐标列表，围棋记法，顿号分隔。</summary>
    public static string Coords(IEnumerable<Coord> coords) => string.Join("、", coords.Select(c => c.ToNotation()));

    /// <summary>同 <see cref="Coords(IEnumerable{Coord})"/>，便于直接传 <see cref="ImmutableArray{T}"/>。</summary>
    public static string Coords(ImmutableArray<Coord> coords) => Coords(coords.AsEnumerable());
}
