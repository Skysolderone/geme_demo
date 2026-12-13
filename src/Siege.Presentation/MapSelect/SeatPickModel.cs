using System.Collections.Immutable;
using Siege.Core.Board;
using Siege.Presentation.Visibility;

namespace Siege.Presentation.MapSelect;

/// <summary>
/// 选图海图上的单个可选出生座位（只读投影，零引擎依赖、无浮点）。
/// </summary>
public sealed record SeatOption(int Zone, Coord Origin, int Width, int Height, string? ThemeName)
{
    /// <summary>某格是否落在该出生座位矩形内。</summary>
    public bool Contains(Coord cell) =>
        cell.X >= Origin.X && cell.X < Origin.X + Width
        && cell.Y >= Origin.Y && cell.Y < Origin.Y + Height;

    /// <summary>座位中心格（用于测试点击探针定位）。</summary>
    public Coord Center => new(Origin.X + (Width / 2), Origin.Y + (Height / 2));
}

/// <summary>
/// 选图面板右侧海图选出生点的状态机（零引擎依赖、无浮点、不读地图与规则）：
/// 绑定默认视图里的出生占位与中立平台轮廓，默认预选 1 号出生点，支持点击海图格或直接按编号切换出生点。
/// </summary>
public sealed class SeatPickModel
{
    /// <summary>全部可选出生座位（按座位编号升序）。</summary>
    public ImmutableArray<SeatOption> Seats { get; private set; } = [];

    /// <summary>中立平台轮廓（不可选作出生点）。</summary>
    public ImmutableArray<BoardPlate> NeutralPlates { get; private set; } = [];

    /// <summary>当前画布宽（格）。</summary>
    public int Width { get; private set; }

    /// <summary>当前画布高（格）。</summary>
    public int Height { get; private set; }

    /// <summary>当前选中的出生座位编号（0 起）；未绑定或无座位时为 <c>null</c>。</summary>
    public int? PickedZone { get; private set; }

    /// <summary>当前鼠标悬停格。</summary>
    public Coord? HoverCell { get; private set; }

    /// <summary>当前鼠标悬停命中到的出生座位编号。</summary>
    public int? HoverZone { get; private set; }

    /// <summary>操作提示（如点击非出生座位格时）。</summary>
    public string Notice { get; private set; } = string.Empty;

    /// <summary>是否已绑定有效座位清单。</summary>
    public bool Enabled => !Seats.IsEmpty;

    /// <summary>选图面板底部「开始」按钮文案。</summary>
    public string StartText => PickedZone is { } z ? $"从 {BirthZoneLabel.Number(z)} 号出生点开始" : "开始";

    /// <summary>海图底部读数栏（单行，不含禁用词）。</summary>
    public string HoverReadout
    {
        get
        {
            if (HoverCell is { } cell)
            {
                if (SeatAt(cell) is { } hoverSeat)
                {
                    string theme = hoverSeat.ThemeName is { } name ? $" · {name}" : string.Empty;
                    string tag = hoverSeat.Zone == PickedZone ? "（当前已选）" : "（点击选择此出生点）";
                    return $"出生座位 {BirthZoneLabel.Number(hoverSeat.Zone)}{theme} {tag}";
                }

                if (IsNeutral(cell))
                {
                    return "中立平台（不可作为出生点，仅作公共争夺区域）";
                }

                return "浮空岛地形（请点击带编号的出生座位选择出生点）";
            }

            if (Notice.Length > 0)
            {
                return Notice;
            }

            if (PickedZone is { } z && Seats.FirstOrDefault(s => s.Zone == z) is { } picked)
            {
                string theme = picked.ThemeName is { } name ? $" · {name}" : string.Empty;
                return $"已选 {BirthZoneLabel.Number(z)} 号出生点{theme} — 点击右侧海图带编号区域或上方快捷按钮可切换";
            }

            return "点击右侧海图带编号的出生座位选择出生点";
        }
    }

    /// <summary>绑定预览视图模型：按座位号升序收集可选出生座位，并默认预选 1 号位。</summary>
    public void Bind(DefaultBoardView? seatBoard)
    {
        if (seatBoard is null || seatBoard.Placeholders.IsDefaultOrEmpty)
        {
            Seats = [];
            NeutralPlates = [];
            Width = 0;
            Height = 0;
            PickedZone = null;
            HoverCell = null;
            HoverZone = null;
            Notice = string.Empty;
            return;
        }

        Width = seatBoard.Width;
        Height = seatBoard.Height;
        Seats =
        [
            .. seatBoard.Placeholders
                .OrderBy(p => p.Zone)
                .Select(p => new SeatOption(p.Zone, p.Origin, p.Width, p.Height, p.ThemeName)),
        ];
        NeutralPlates = seatBoard.NeutralPlates.IsDefault ? [] : seatBoard.NeutralPlates;
        PickedZone = Seats.IsEmpty ? null : Seats[0].Zone;
        HoverCell = null;
        HoverZone = null;
        Notice = string.Empty;
    }

    /// <summary>某格所属的出生座位；不在任何出生座位内返回 <c>null</c>。</summary>
    public SeatOption? SeatAt(Coord cell) => Seats.FirstOrDefault(s => s.Contains(cell));

    /// <summary>某格是否落在中立平台内。</summary>
    public bool IsNeutral(Coord cell) => !NeutralPlates.IsDefaultOrEmpty && NeutralPlates.Any(p => p.Contains(cell));

    /// <summary>更新海图悬停格。</summary>
    public void SetHover(Coord? cell)
    {
        HoverCell = cell;
        HoverZone = cell is { } c ? SeatAt(c)?.Zone : null;
    }

    /// <summary>点击海图某格：命中出生座位即切换选中并返回 <c>true</c>；否则给出提示并返回 <c>false</c>。</summary>
    public bool PickCell(Coord cell)
    {
        if (SeatAt(cell) is { } seat)
        {
            PickedZone = seat.Zone;
            Notice = string.Empty;
            return true;
        }

        Notice = Seats.IsEmpty
            ? string.Empty
            : $"请点击地图上带编号的出生座位（1–{Seats.Length}）";
        return false;
    }

    /// <summary>按座位编号选择出生点；存在该编号时选中并返回 <c>true</c>。</summary>
    public bool PickZone(int zone)
    {
        if (!Seats.Any(s => s.Zone == zone))
        {
            return false;
        }

        PickedZone = zone;
        Notice = string.Empty;
        return true;
    }
}
