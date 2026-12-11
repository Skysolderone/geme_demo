using System.Collections.Immutable;
using Siege.Core.Board;
using Siege.Presentation.Layers;
using Siege.Presentation.Preview;
using Siege.Presentation.Visibility;

namespace Siege.Presentation.Style;

/// <summary>8 位 RGBA 颜色。整数表示，不经过浮点；Godot 层自行换算为引擎颜色。</summary>
public readonly record struct Rgba(byte R, byte G, byte B, byte A = 255)
{
    /// <summary>整数亮度（Rec.601 权重 ×1000 后整除），0–255。只用于风格基准的数据断言。</summary>
    public int Luma => ((299 * R) + (587 * G) + (114 * B)) / 1000;

    /// <summary>十六进制 <c>#RRGGBBAA</c>。</summary>
    public string Hex => $"#{R:X2}{G:X2}{B:X2}{A:X2}";
}

/// <summary>
/// 棋盘台面与占位的颜色（board-link-mode D4 / 规格 visual-style-baseline「未展开区域的可视表现」）：Godot 层经 <c>Visuals.ToColor</c> 取用，不另抄一份。
/// 占位轮廓是低饱和的深灰蓝，在灰度下与已展开台面（公共棋盘的中性边框、出生棋盘的四方阵营色边框、锁定前的出生区提示色）亮度差不小于 <see cref="MinPlaceholderLumaGap"/>。
/// </summary>
public static class BoardPlatePalette
{
    /// <summary>公共棋盘的中性色边框（board-map「棋盘台面的可视表现」：出生棋盘用阵营色，公共棋盘用不属于任何阵营的中性色）。</summary>
    public static readonly Rgba PublicFrame = new(232, 228, 214);

    /// <summary>锁定前出生区 / 出生棋盘的统一提示色（与 Godot 的 <c>Visuals.BirthHint</c> 同值）。</summary>
    public static readonly Rgba BirthHint = new(232, 198, 96);

    /// <summary>未展开的出生棋盘占位：台面边框（低饱和、偏暗）。</summary>
    public static readonly Rgba PlaceholderFrame = new(40, 44, 52);

    /// <summary>占位编号文字（浅灰，与边框同样低饱和）。</summary>
    public static readonly Rgba PlaceholderLabel = new(200, 204, 212);

    /// <summary>
    /// 占位边框与任一已展开台面边框在灰度下的最小亮度差（Rec.601 整数亮度）。规格引用的"既有棋盘台面条款阈值"在既有规格与裁决里没有数值（见 D-b 报告 D21），本 change 取 40。
    /// </summary>
    public const int MinPlaceholderLumaGap = 40;

    /// <summary>占位边框需要区分的全部已展开台面边框色：公共棋盘中性色、四方阵营主色、锁定前的出生区提示色。</summary>
    public static IEnumerable<Rgba> ExpandedFrames => [PublicFrame, BirthHint, .. FactionTable.All.Select(f => f.Primary)];
}

/// <summary>四方主色（设计文档 §20）。</summary>
public enum FactionColor
{
    Red,
    Blue,
    Gold,
    Purple,
}

/// <summary>旗帜图案（tactical-ui 裁决 6）：去色条件下区分阵营的第二通道。</summary>
public enum BannerEmblem
{
    Triangle,
    Tower,
    Sun,
    Lotus,
}

/// <summary>一方阵营的视觉标识：主色 + 旗帜图案 + 名称。</summary>
public sealed record FactionStyle(PlayerId Player, FactionColor Color, Rgba Primary, BannerEmblem Emblem, string Name);

/// <summary>
/// PlayerId 0..3 → 阵营的<b>唯一</b>映射（tactical-ui 裁决 6）。阵营辨识不得只依赖颜色（§20）：每方同时有独立的旗帜图案。
/// </summary>
public static class FactionTable
{
    /// <summary>四方，下标即 PlayerId.Value。</summary>
    public static readonly ImmutableArray<FactionStyle> All =
    [
        new(new PlayerId(0), FactionColor.Red, new Rgba(196, 58, 48), BannerEmblem.Triangle, "红方"),
        new(new PlayerId(1), FactionColor.Blue, new Rgba(52, 104, 196), BannerEmblem.Tower, "蓝方"),
        new(new PlayerId(2), FactionColor.Gold, new Rgba(214, 170, 52), BannerEmblem.Sun, "金方"),
        new(new PlayerId(3), FactionColor.Purple, new Rgba(128, 72, 176), BannerEmblem.Lotus, "紫方"),
    ];

    /// <summary>某玩家的阵营标识；超出 0..3 抛出（原型地图最多 4 人）。</summary>
    public static FactionStyle For(PlayerId player) =>
        player.Value >= 0 && player.Value < All.Length
            ? All[player.Value]
            : throw new ArgumentOutOfRangeException(nameof(player), player, $"阵营表只定义 P0–P{All.Length - 1}。");
}

/// <summary>棋子的程序化几何轮廓标识（tactical-ui 裁决 6）。Godot 层按标识生成低多边形几何体。</summary>
public enum PieceSilhouette
{
    /// <summary>圆头兵。</summary>
    RoundPawn,

    /// <summary>塔楼。</summary>
    Tower,

    /// <summary>双球连杆。</summary>
    TwinOrbBar,

    /// <summary>金字塔。</summary>
    Pyramid,

    /// <summary>多瓣水晶。</summary>
    CrystalCluster,

    /// <summary>支架（匠人）。artisan-terrain-edit Open Question 3：正式轮廓由段 C 定稿并出截图，本段先占位以保证六种类型各有一条标识。</summary>
    Scaffold,

    /// <summary>竖杆方旗（旗手子，more-pieces-relics D11）：细高竖杆（竖直，不倾斜）+ 杆顶一侧的方旗，全组最高。</summary>
    Pennant,

    /// <summary>双环相扣（铁链子）：两枚竖立扁环互成直角相扣，中空。</summary>
    ChainLinks,

    /// <summary>交叉双矛（哨兵子）：两支长矛交叉成 X，矛尖朝上。</summary>
    CrossedSpears,

    /// <summary>矮宽石碑（界碑子）：矮宽直立的单块碑板，顶部圆弧。</summary>
    Stele,
}

/// <summary>规格要求的轮廓语言（visual-style-baseline：简洁圆润 / 塔楼体块 / 连接关系 / 放射状 / 多节点聚合）。</summary>
public enum SilhouetteLanguage
{
    Rounded,
    TowerMass,
    Connection,
    Radial,
    MultiNode,

    /// <summary>工具 / 支架感（匠人）。</summary>
    Tooling,

    /// <summary>旗帜 / 竖杆（旗手子，more-pieces-relics D11）。</summary>
    Banner,

    /// <summary>环扣相连（铁链子）。</summary>
    Interlock,

    /// <summary>交叉兵刃（哨兵子）。</summary>
    Crossed,

    /// <summary>低矮碑体（界碑子）。</summary>
    Slab,
}

/// <summary>一种棋子的视觉标识。</summary>
public sealed record PieceStyle(PieceType Type, PieceSilhouette Silhouette, SilhouetteLanguage Language);

/// <summary>十种棋子 → 轮廓的<b>唯一</b>映射（visual-style-baseline：覆盖全部 <see cref="PieceType"/>，两两不同）。</summary>
public static class PieceStyleTable
{
    public static readonly ImmutableArray<PieceStyle> All =
    [
        new(PieceType.Basic, PieceSilhouette.RoundPawn, SilhouetteLanguage.Rounded),
        new(PieceType.Fortress, PieceSilhouette.Tower, SilhouetteLanguage.TowerMass),
        new(PieceType.Line, PieceSilhouette.TwinOrbBar, SilhouetteLanguage.Connection),
        new(PieceType.Multiplier, PieceSilhouette.Pyramid, SilhouetteLanguage.Radial),
        new(PieceType.Synergy, PieceSilhouette.CrystalCluster, SilhouetteLanguage.MultiNode),
        new(PieceType.Artisan, PieceSilhouette.Scaffold, SilhouetteLanguage.Tooling),
        // more-pieces-relics D11 / 裁决 ⑩：易混对铁链 / 连珠（相扣环 vs 双球连杆）、界碑 / 堡垒（矮宽单板 vs 高塔体块）、旗手 / 匠人（竖直对称杆 + 旗面 vs 斜柄槌头）；灰度对照见 art/more-pieces/。
        new(PieceType.Bannerman, PieceSilhouette.Pennant, SilhouetteLanguage.Banner),
        new(PieceType.Chain, PieceSilhouette.ChainLinks, SilhouetteLanguage.Interlock),
        new(PieceType.Sentry, PieceSilhouette.CrossedSpears, SilhouetteLanguage.Crossed),
        new(PieceType.Boundary, PieceSilhouette.Stele, SilhouetteLanguage.Slab),
    ];

    public static PieceStyle For(PieceType type) =>
        All.FirstOrDefault(s => s.Type == type) ?? throw new ArgumentOutOfRangeException(nameof(type), type, "未知棋子类型。");
}

/// <summary>
/// 渲染层级，枚举值即绘制顺序（小者先画、在下）。§20：树木、遗迹、水面与高低差只作装饰，
/// MUST NOT 遮挡合法落点、气与领地归属——凡承载判读信息的层都排在 <see cref="Decoration"/> 之上。
/// </summary>
public enum RenderLayer
{
    Terrain = 0,
    Decoration = 1,
    GridLines = 2,
    TerritoryTint = 3,
    LegalPlacementMarkers = 4,
    TacticalOverlay = 5,
    Pieces = 6,
    PreviewHighlights = 7,
    StagedPieces = 8,
}

/// <summary>预览高亮的视觉手法（§20：暂放 = 半透明发光；预计提子 = 清楚但克制的虚线 / 轮廓）。</summary>
public enum HighlightStyle
{
    TranslucentGlow,
    DashedOutline,
    WarningOutline,
    RevealBadge,
    FailureOutline,

    /// <summary>可改造目标：半透明虚线的短栏 / 轮廓，贴在目标格或目标边上，明显比已选目标弱。</summary>
    EditTargetHint,

    /// <summary>已选改造目标：实心亮色的短栏 / 轮廓，与候选在明度和实虚上都分得开。</summary>
    EditChosenMark,

    /// <summary>失败说明里涉及的已确定活形棋串（life-shape）：已活色实线环 + 悬浮"眼"徽记（与棋串读法的已活标记同形），与失败焦点的叉号、自杀手的双警示环在形状上都不同。</summary>
    LifeOutline,
}

/// <summary>视觉层级与高亮手法的数据基准（tactical-ui 裁决 7：可自动化的部分只断言数据层）。</summary>
public static class VisualLayering
{
    /// <summary>承载判读信息（落点 / 气 / 归属 / 棋子 / 预览）的层。</summary>
    public static readonly ImmutableArray<RenderLayer> ReadabilityLayers =
    [
        RenderLayer.GridLines,
        RenderLayer.TerritoryTint,
        RenderLayer.LegalPlacementMarkers,
        RenderLayer.TacticalOverlay,
        RenderLayer.Pieces,
        RenderLayer.PreviewHighlights,
        RenderLayer.StagedPieces,
    ];

    /// <summary>预览高亮类别 → 视觉手法。</summary>
    public static HighlightStyle StyleOf(HighlightKind kind) => kind switch
    {
        HighlightKind.Staged => HighlightStyle.TranslucentGlow,
        HighlightKind.PredictedCapture => HighlightStyle.DashedOutline,
        HighlightKind.SuicideRisk => HighlightStyle.WarningOutline,
        HighlightKind.WillPickUp => HighlightStyle.RevealBadge,
        HighlightKind.FailureFocus => HighlightStyle.FailureOutline,
        HighlightKind.EditTarget => HighlightStyle.EditTargetHint,
        HighlightKind.ChosenEdit => HighlightStyle.EditChosenMark,
        HighlightKind.LifeGroup => HighlightStyle.LifeOutline,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "未知高亮类别。"),
    };

    /// <summary>预览高亮类别 → 渲染层。暂放棋子单独一层，其余预览提示在棋子之上。</summary>
    public static RenderLayer LayerOf(HighlightKind kind) => kind switch
    {
        HighlightKind.Staged => RenderLayer.StagedPieces,
        // 可改造目标与已选目标同在预览层：tactical-layers 要求它们在<b>默认棋盘</b>上就能看到，MUST NOT 依赖打开任何信息层。
        HighlightKind.PredictedCapture or HighlightKind.SuicideRisk or HighlightKind.WillPickUp or HighlightKind.FailureFocus
            or HighlightKind.EditTarget or HighlightKind.ChosenEdit or HighlightKind.LifeGroup
            => RenderLayer.PreviewHighlights,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "未知高亮类别。"),
    };
}

/// <summary>
/// 棋串读法里一条棋串的标记形状（tactical-layers「活形与禁入格的标示」：已活 MUST 与危险、普通可区分，且 MUST NOT 只依赖颜色）。
/// 形状是第一通道，颜色（阵营色 / 危险色 / 已活色）只是第二通道：去色之后三种标记仍各不相同。
/// </summary>
public enum GroupMarkShape
{
    /// <summary>普通棋串：阵营色虚线环。</summary>
    DashedRing,

    /// <summary>危险棋串：危险色实线环。</summary>
    SolidRing,

    /// <summary>已活棋串：已活色实线环 + 每枚子上方悬浮一枚环形"眼"徽记（危险棋串没有这个立体徽记，去色后仍可分）。</summary>
    SolidRingWithEyeBadge,
}

/// <summary>棋串读法标记 → 形状的<b>唯一</b>映射。Godot 按形状选图元，不自行按活形或气数分支。</summary>
public static class GroupMarks
{
    public static GroupMarkShape ShapeOf(GroupMark mark) => mark switch
    {
        GroupMark.Normal => GroupMarkShape.DashedRing,
        GroupMark.Danger => GroupMarkShape.SolidRing,
        GroupMark.Alive => GroupMarkShape.SolidRingWithEyeBadge,
        _ => throw new ArgumentOutOfRangeException(nameof(mark), mark, "未知棋串标记。"),
    };
}

/// <summary>
/// 默认棋盘上"落不下"的各类在外观上的手法（tactical-layers「活形与禁入格的标示」「单子禁手的标示」）。
/// 地形不可落子由地形本身（障碍格即虚空——没有地面；terrain-bonus 起岩石与深水都可落子）表达，不加标记；超出合法落子范围不加标记（合法落点另有标记，范围外即"没有合法标记"）；
/// 活棋禁入加一枚禁入印记（叉 + 所有者阵营色的方框）；单子禁手三类各有一种带叉的标记。各类的图元组成见 <see cref="PlacementBlocks.PartsOf"/>，两两不同。
/// </summary>
public enum PlacementMarkStyle
{
    /// <summary>地形本身即表达（障碍格是虚空，没有地面可点）。</summary>
    TerrainSurface,

    /// <summary>无标记（超出合法落子范围）。</summary>
    NoMarker,

    /// <summary>禁入印记：叉 + 所有者阵营色方框。</summary>
    LifeSeal,

    /// <summary>破坏活形：禁入印记（压暗底 + 所有者阵营色方框 + 叉）再加一枚角标。</summary>
    BreaksLifeSeal,

    /// <summary>自杀手：红色叉，无方框、不压暗。</summary>
    SuicideCross,

    /// <summary>同形：橙色叉 + 圆环。</summary>
    SuperkoCross,
}

/// <summary>落点标记由哪些图元组成（形状通道）。颜色是第二通道：去色之后各类标记仍靠图元组成区分。</summary>
[Flags]
public enum PlacementMarkParts
{
    /// <summary>没有图元。</summary>
    None = 0,

    /// <summary>压暗底。</summary>
    Shade = 1,

    /// <summary>沿格边的方框。</summary>
    Frame = 2,

    /// <summary>叉。</summary>
    Cross = 4,

    /// <summary>格子一角的角标。</summary>
    CornerBadge = 8,

    /// <summary>格心的圆环。</summary>
    Ring = 16,
}

/// <summary>落点标记的颜色来源。</summary>
public enum PlacementMarkTint
{
    /// <summary>不上色（没有标记）。</summary>
    None,

    /// <summary>活形所有者的阵营色。</summary>
    OwnerFaction,

    /// <summary>红。</summary>
    Red,

    /// <summary>橙。</summary>
    Orange,
}

/// <summary>
/// 落点标记的尺寸（visual-style-baseline「禁手标记的远近可辨」），单位是格心间距的千分数。
/// </summary>
/// <param name="CrossSpan">叉的每一划的长度。</param>
/// <param name="CrossStroke">叉的每一划的宽度。</param>
/// <param name="FrameStroke">方框的线宽。</param>
/// <param name="AccentSize">角标的边长 / 圆环的线宽。</param>
public sealed record PlacementMarkGeometry(int CrossSpan, int CrossStroke, int FrameStroke, int AccentSize)
{
    /// <summary>近景：叉与方框是引入本条之前的尺寸（叉 0.62 × 0.07、方框线宽 0.055），MUST NOT 改动。</summary>
    public static readonly PlacementMarkGeometry Near = new(CrossSpan: 620, CrossStroke: 70, FrameStroke: 55, AccentSize: 60);

    /// <summary>全局预览：放大加粗。叉占到格边长的八成多，线宽约为近景的三倍。</summary>
    public static readonly PlacementMarkGeometry Overview = new(CrossSpan: 860, CrossStroke: 210, FrameStroke: 150, AccentSize: 170);

    /// <summary>按相机是否处于全局预览取尺寸。</summary>
    public static PlacementMarkGeometry For(bool overview) => overview ? Overview : Near;
}

/// <summary>落点阻断类别的呈现：手法与指向时的原因文案。</summary>
public static class PlacementBlocks
{
    /// <summary>超出合法落子范围（不在 <see cref="PlacementBlock"/> 里：范围来自合法落子范围契约，不由默认棋盘推断）的手法。</summary>
    public const PlacementMarkStyle OutOfRangeStyle = PlacementMarkStyle.NoMarker;

    public static PlacementMarkStyle StyleOf(PlacementBlock block) => block switch
    {
        PlacementBlock.None => PlacementMarkStyle.NoMarker,
        PlacementBlock.Terrain => PlacementMarkStyle.TerrainSurface,
        PlacementBlock.LifeForbidden => PlacementMarkStyle.LifeSeal,
        PlacementBlock.BreaksLife => PlacementMarkStyle.BreaksLifeSeal,
        PlacementBlock.Suicide => PlacementMarkStyle.SuicideCross,
        PlacementBlock.Superko => PlacementMarkStyle.SuperkoCross,
        _ => throw new ArgumentOutOfRangeException(nameof(block), block, "未知阻断类别。"),
    };

    /// <summary>单子禁手类别 → 默认棋盘阻断类别的<b>唯一</b>映射。</summary>
    public static PlacementBlock Of(Siege.Core.Batch.ForbiddenMoveKind kind) => kind switch
    {
        Siege.Core.Batch.ForbiddenMoveKind.BreaksLife => PlacementBlock.BreaksLife,
        Siege.Core.Batch.ForbiddenMoveKind.Suicide => PlacementBlock.Suicide,
        Siege.Core.Batch.ForbiddenMoveKind.Superko => PlacementBlock.Superko,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "未知禁手类别。"),
    };

    /// <summary>某种手法由哪些图元组成（forbidden-marks D4）。带叉的四种两两不同；渲染层按它取图元，不按类别分支。</summary>
    public static PlacementMarkParts PartsOf(PlacementMarkStyle style) => style switch
    {
        PlacementMarkStyle.TerrainSurface or PlacementMarkStyle.NoMarker => PlacementMarkParts.None,
        PlacementMarkStyle.LifeSeal => PlacementMarkParts.Shade | PlacementMarkParts.Frame | PlacementMarkParts.Cross,
        PlacementMarkStyle.BreaksLifeSeal => PlacementMarkParts.Shade | PlacementMarkParts.Frame | PlacementMarkParts.Cross | PlacementMarkParts.CornerBadge,
        PlacementMarkStyle.SuicideCross => PlacementMarkParts.Cross,
        PlacementMarkStyle.SuperkoCross => PlacementMarkParts.Cross | PlacementMarkParts.Ring,
        _ => throw new ArgumentOutOfRangeException(nameof(style), style, "未知落点标记手法。"),
    };

    /// <summary>某种手法的颜色来源。</summary>
    public static PlacementMarkTint TintOf(PlacementMarkStyle style) => style switch
    {
        PlacementMarkStyle.TerrainSurface or PlacementMarkStyle.NoMarker => PlacementMarkTint.None,
        PlacementMarkStyle.LifeSeal or PlacementMarkStyle.BreaksLifeSeal => PlacementMarkTint.OwnerFaction,
        PlacementMarkStyle.SuicideCross => PlacementMarkTint.Red,
        PlacementMarkStyle.SuperkoCross => PlacementMarkTint.Orange,
        _ => throw new ArgumentOutOfRangeException(nameof(style), style, "未知落点标记手法。"),
    };

    /// <summary>指向该格时的原因类别名（不含所有者与序号；完整文案见 <see cref="ReasonOf"/>）。</summary>
    public static string ReasonText(PlacementBlock block) => block switch
    {
        PlacementBlock.None => string.Empty,
        PlacementBlock.Terrain => "地形不可落子",
        PlacementBlock.LifeForbidden => "活棋禁入",
        PlacementBlock.BreaksLife => "破坏活形",
        PlacementBlock.Suicide => "自杀手",
        PlacementBlock.Superko => "同形",
        _ => throw new ArgumentOutOfRangeException(nameof(block), block, "未知阻断类别。"),
    };

    /// <summary>
    /// 指向某格时的完整原因文案（forbidden-marks D4）；无阻断为空串。活棋禁入 / 破坏活形带所有者，同形带重复的提交序号，
    /// 自杀手写明"落下后"（整批判定：暂放变了结论会变）。所有者取该格的禁手 / 禁入数据，本方法不判规则。
    /// </summary>
    public static string ReasonOf(BoardCellView cell)
    {
        ArgumentNullException.ThrowIfNull(cell);
        PlacementBlock block = cell.Block;
        string name = ReasonText(block);
        return block switch
        {
            PlacementBlock.LifeForbidden => $"{name}（{Text.Labels.Player(cell.LifeForbiddenBy!.Value)}）",
            PlacementBlock.BreaksLife => $"{name}（{Text.Labels.Player(cell.Forbidden!.LifeOwner!.Value)}）",
            PlacementBlock.Suicide => $"{name}：落下后无气",
            PlacementBlock.Superko => $"{name}：与第 {cell.Forbidden!.DuplicateOfSequence!.Value} 次提交的盘面重复",
            _ => name,
        };
    }

    /// <summary>该格标记的所有者（阵营色来源）：活棋禁入 / 破坏活形为活形所有者，其余为 <c>null</c>。</summary>
    public static Siege.Core.Board.PlayerId? OwnerOf(BoardCellView cell)
    {
        ArgumentNullException.ThrowIfNull(cell);
        return cell.Block switch
        {
            PlacementBlock.LifeForbidden => cell.LifeForbiddenBy,
            PlacementBlock.BreaksLife => cell.Forbidden!.LifeOwner,
            _ => null,
        };
    }
}

/// <summary>信息层打开时对场景的临时处理（§20：压低饱和度与装饰对比，只突出当前层）。百分比整数，100 = 原样。</summary>
public sealed record SceneTreatment(int SaturationPercent, int DecorationContrastPercent, int PieceEmphasisPercent)
{
    /// <summary>默认棋盘：不做任何处理。</summary>
    public static readonly SceneTreatment Default = new(100, 100, 100);
}

/// <summary>各信息层的场景处理基准。领地层额外弱化棋子（设计文档 §14.2「弱化棋子效果和演出」）。</summary>
public static class LayerVisuals
{
    /// <summary>
    /// 某层（及盘面层的读法）对应的场景处理。两种读法的处理值不同，不能合并：归属读法弱化棋子演出以便看清格子归属，
    /// 棋串读法必须保持棋子清晰（棋串轮廓就画在棋子上），所以棋子强调是 45% 对 100%。
    /// </summary>
    public static SceneTreatment For(TacticalLayer? layer, BoardReading reading = BoardReading.Ownership) => layer switch
    {
        null => SceneTreatment.Default,
        TacticalLayer.Board when reading == BoardReading.Ownership => new SceneTreatment(40, 45, 45),
        TacticalLayer.Board => new SceneTreatment(45, 45, 100),
        TacticalLayer.Power => new SceneTreatment(45, 45, 100),
        TacticalLayer.Relics => new SceneTreatment(45, 45, 80),
        TacticalLayer.Order => new SceneTreatment(45, 45, 80),
        _ => throw new ArgumentOutOfRangeException(nameof(layer), layer, "未知信息层。"),
    };
}

/// <summary>
/// 默认 UI 的风格基准（v2：暖色手绘羊皮纸主面板、深色板岩木次面板/顶条、胡桃木与黄铜边框、高对比深墨/暖白信息色、PC 策略游戏信息密度）。
/// 尺寸以 1080p 参考分辨率计，Godot 层按实际分辨率缩放。
/// </summary>
public static partial class UiTheme
{
    public static readonly Rgba PanelFill = new(242, 232, 208, 245);

    public static readonly Rgba PanelBorder = new(124, 92, 54);

    public static readonly Rgba PanelTop = new(196, 152, 74);

    public static readonly Rgba PanelInset = new(154, 126, 88);

    public static readonly Rgba ButtonFill = new(226, 212, 182, 248);

    public static readonly Rgba ButtonHover = new(238, 226, 198, 252);

    public static readonly Rgba ButtonPressed = new(198, 180, 146, 252);

    public static readonly Rgba ButtonDisabled = new(196, 188, 172, 210);

    public static readonly Rgba ActiveFill = new(244, 224, 162, 252);

    public static readonly Rgba Accent = new(52, 114, 136);

    public static readonly Rgba InfoText = new(44, 32, 26);

    public static readonly Rgba DangerText = new(178, 48, 36);

    /// <summary>浅羊皮纸底上的高对比阵营墨色（红/蓝/金/紫），纯整数映射。</summary>
    public static Rgba FactionInkOnPaper(PlayerId player) => player.Value switch
    {
        0 => new Rgba(168, 46, 38),
        1 => new Rgba(36, 84, 158),
        2 => new Rgba(140, 96, 8),
        3 => new Rgba(104, 52, 150),
        _ => throw new ArgumentOutOfRangeException(nameof(player), player, "阵营墨色只定义 P0–P3。"),
    };

    /// <summary>边框线宽（px）。</summary>
    public const int BorderWidthPx = 1;

    /// <summary>标准按钮高度（px）。</summary>
    public const int ButtonHeightPx = 30;

    /// <summary>正文字号（px）。</summary>
    public const int BodyFontPx = 15;

    /// <summary>手游式大按钮的下限：任何按钮高度 MUST 低于它。</summary>
    public const int MobileStyleButtonHeightPx = 56;
}

/// <summary>
/// 棋盘四边坐标标注的字号（visual-style-baseline「棋盘坐标标注」「双字母列标不重叠」）。标注在屏幕上大小恒定，相邻列标的间距却随镜头拉远而变小：
/// 双字母列标（第 26 列起 <c>AA</c>、<c>AB</c>……）用较小字号，使它的宽度不超过一个单字母列标，相邻两个之间留有空隙。
/// 单字母列标与行号的字号、描边 MUST 与引入双字母列标之前相同。
/// </summary>
public static class CoordinateLabelStyle
{
    /// <summary>单字母列标与行号的字号（引入本条之前的值）。</summary>
    public const int FontSize = 96;

    /// <summary>单字母列标与行号的描边宽度（引入本条之前的值）。</summary>
    public const int OutlineSize = 10;

    /// <summary>双字母列标的字号：两个字的总宽不超过一个 <see cref="FontSize"/> 字号的宽字母。</summary>
    public const int WideColumnFontSize = 50;

    /// <summary>双字母列标的描边宽度（随字号缩小，否则描边会把两个字糊在一起）。</summary>
    public const int WideColumnOutlineSize = 6;

    /// <summary>某个列标的字号。<paramref name="column"/> 取自坐标类型的列字母，本类不拼字母表。</summary>
    public static int ColumnFontSizeOf(string column)
    {
        ArgumentException.ThrowIfNullOrEmpty(column);
        return column.Length > 1 ? WideColumnFontSize : FontSize;
    }

    /// <summary>某个列标的描边宽度。</summary>
    public static int ColumnOutlineSizeOf(string column)
    {
        ArgumentException.ThrowIfNullOrEmpty(column);
        return column.Length > 1 ? WideColumnOutlineSize : OutlineSize;
    }
}

/// <summary>
/// 结算演出飘字（settlement-show-callouts D6）的字号与描边：与坐标标注同一画法（平铺、不用 billboard），按相机远近两档——
/// 全局预览下放大（沿用禁手标记 <see cref="PlacementMarkGeometry"/> 的远近两档思路），近景取小（相邻落子的算式互相错开）。整数，不进浮点。
/// </summary>
public sealed record CalloutLabelStyle(int FontSize, int OutlineSize)
{
    /// <summary>近景：与全局预览档原先同大（试玩裁决：首版 48 / 6 看不清，整体放大 1.5 倍）。</summary>
    public static readonly CalloutLabelStyle Near = new(FontSize: 72, OutlineSize: 9);

    /// <summary>全局预览：首版 72 / 8 放大 1.5 倍。</summary>
    public static readonly CalloutLabelStyle Overview = new(FontSize: 108, OutlineSize: 12);

    /// <summary>按相机是否处于全局预览取尺寸。</summary>
    public static CalloutLabelStyle For(bool overview) => overview ? Overview : Near;
}
