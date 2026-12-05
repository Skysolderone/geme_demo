using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Presentation.Text;
using Siege.Presentation.Visibility;

namespace Siege.Presentation.MapSelect;

/// <summary>首页档案条的来源（home-settings 裁决 5）：决定读不读档案、读了怎么说。</summary>
public enum HomeProfileSource
{
    /// <summary>有人值守、带入带出开：按只读预览（<see cref="RelicProfileStore.Peek"/>）的结果说。</summary>
    Peek,

    /// <summary>设置里关了带入带出（未给 <c>--profile=</c>）：不读文件。</summary>
    SettingsOff,

    /// <summary>命令行 <c>--no-carry</c>：不读文件。</summary>
    CommandLineOff,

    /// <summary>无人值守 / 截图 / 自检：不读文件。</summary>
    Unattended,

    /// <summary><c>--carry-preview=home</c>：内存示例档案，文案带"预览"后缀。</summary>
    Preview,
}

/// <summary>
/// 首页（新局面板）自己的文案（home-settings 裁决 3 / 4 / 5 / 13，零引擎依赖）：玩法卡片的一行说明、随玩法变的顶部一行、地图一行摘要与悬停全文、档案条。
/// 文案不写"棋盘 / 棋子 / 大回合"（共享文案 <see cref="Labels"/> 等不动，首页不再显示其中的长说明）。规则数字只取 Core 常量，经 <see cref="Labels"/> 的布局句取。
/// </summary>
public static class HomePanelText
{
    /// <summary>面板标题。</summary>
    public const string Title = "开始新局";

    /// <summary>玩法卡片的一行说明。</summary>
    public static string ModeLine(GameMode mode) => mode switch
    {
        GameMode.Classic => "轮流部署，看清对手的每一步再行动",
        GameMode.Simul => "全员同时部署、同时揭晓；只开小图",
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "未知玩法。"),
    };

    /// <summary>顶部一行（随玩法变；经典再按尺寸说明怎么开局）。</summary>
    public static string Intro(GameMode mode, MapTier tier) => mode switch
    {
        GameMode.Simul => "新玩法：同一格多人部署时比战力；地图上的信物占住即取得。",
        _ => tier == MapTier.Large ? "经典 · 大图：先在右侧地图上点一格插旗，再点「插旗并开始」。" : "经典 · 小图：开局后各自盲选一个出生座位。",
    };

    /// <summary>选新玩法时尺寸行下的注明（「大」置灰，K4）。</summary>
    public static string TierLockNote => Labels.SimulTierLocked;

    /// <summary>完整标识一行。</summary>
    public static string IdLine(string id) => $"标识 {id}";

    /// <summary>当前预览地图的一行摘要（读默认视图模型，不读地图、不判规则）。</summary>
    public static string MapLine(DefaultBoardView board)
    {
        ArgumentNullException.ThrowIfNull(board);
        int neutral = NeutralCount(board);
        if (!board.Placeholders.IsDefaultOrEmpty)
        {
            return $"{board.Width}×{board.Height} 浮空岛 · {board.Placeholders.Length} 个出生座位 · {neutral} 块中立平台";
        }

        return $"{board.Width}×{board.Height} 大陆 · 可部署 {Playable(board)} 格 · {neutral} 块中立平台";
    }

    /// <summary>悬停摘要时显示的全文。</summary>
    public static string MapDetail(DefaultBoardView board)
    {
        ArgumentNullException.ThrowIfNull(board);
        if (!board.Placeholders.IsDefaultOrEmpty)
        {
            return $"{MapLine(board)}。\n{Labels.SeatLayout}（不可出生）。\n各自盲选一个座位（撞座位按插旗先后改派到空座位）；前 3 轮只在自己座位构筑，第 4 轮起全岛开战。\n地图由地图种子与人数决定。";
        }

        return $"{MapLine(board)}。\n{Labels.FlagLayout}。\n前 3 轮只在旗帜周围构筑，第 4 轮起全图开战。\n地图由地图种子、人数与尺寸决定。";
    }

    /// <summary>
    /// 首页档案条（「开始」上方，只读）。<paramref name="peek"/> 只在 <see cref="HomeProfileSource.Peek"/> / <see cref="HomeProfileSource.Preview"/> 时读取（其余来源不读文件，传 <c>null</c>）。
    /// </summary>
    public static string ProfileStrip(HomeProfileSource source, RelicProfilePeek? peek) => source switch
    {
        HomeProfileSource.SettingsOff => "带入带出已关闭（设置）",
        HomeProfileSource.CommandLineOff => "带入带出已关闭（命令行）",
        HomeProfileSource.Unattended => "自动化模式不读档案",
        HomeProfileSource.Preview => Peeked(peek ?? throw new ArgumentNullException(nameof(peek))) + " · 预览",
        HomeProfileSource.Peek => Peeked(peek ?? throw new ArgumentNullException(nameof(peek))),
        _ => throw new ArgumentOutOfRangeException(nameof(source), source, "未知档案来源。"),
    };

    private static string Peeked(RelicProfilePeek peek) => peek.Status switch
    {
        RelicProfilePeekStatus.Loaded => $"补给点 {peek.Points} · 信物库存 {peek.StockCount} 件 · 开局前可带入",
        RelicProfilePeekStatus.Missing => $"首次开局时新建档案（赠送 {RelicKinds.UncalibratedStarterGift.Length} 件信物）",
        RelicProfilePeekStatus.NeedsMigration => "旧版档案，开局时自动升级",
        RelicProfilePeekStatus.Corrupt => "档案无法读取，开局时备份并重置",
        RelicProfilePeekStatus.NewerVersion => "档案来自更新版本，本局不提供带入",
        _ => throw new ArgumentOutOfRangeException(nameof(peek), peek.Status, "未知预览结果。"),
    };

    private static int Playable(DefaultBoardView board) => board.Cells.Count(c => c.Terrain == Terrain.Playable);

    private static int NeutralCount(DefaultBoardView board) => !board.Placeholders.IsDefaultOrEmpty
        ? (board.NeutralPlates.IsDefault ? 0 : board.NeutralPlates.Length)
        : board.Boards.IsDefaultOrEmpty ? 0 : board.Boards.Count(b => b.Kind == BoardPlateKind.Public);
}
