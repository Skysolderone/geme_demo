using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Godot;
using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Presentation.Camera;
using Siege.Presentation.Visibility;

namespace Siege.Godot;

/// <summary>
/// 右下角小地图（big-map 裁决 8 / D9，只在大图上显示）：建局时按地图数据一次绘出地形色底图（岛面地表 / 深水 / 障碍，虚空透明），每次刷新叠棋子点、出生区框、信物遗址（稀有只画区域）与相机视口框；
/// 点击 → 相机注视点跳到该格（<see cref="CellClicked"/>），M 键显隐（GameRoot）。格 ↔ 像素只做等比缩放（北在上），映射本体在 <see cref="BoardGeometry.MinimapPixelOf"/> / <see cref="BoardGeometry.MinimapCellAt"/>；
/// 世界 → 格经 <see cref="BoardGeometry.CellPositionOf"/> 那一份映射——本类不另写任何换算（coordinates.md「映射唯一」）。
/// 只读默认棋盘视图模型与相机位姿，不读地图、不判规则。
/// </summary>
public sealed partial class Minimap : Control
{
    /// <summary>边长（像素）。</summary>
    public const int SizePx = 180;

    private DefaultBoardView? _board;
    private (int Width, int Height, int Cells, int Boards, int Edits) _key;
    private ImageTexture? _terrain;
    private readonly List<(Vector2 At, Color Color)> _pieces = [];
    private readonly List<(Rect2 Rect, Color Color)> _zones = [];
    private ImmutableArray<RelicSite> _sites;
    private Rect2 _view;

    /// <summary>点了小地图上的某格。</summary>
    public event Action<Coord>? CellClicked;

    public Minimap()
    {
        CustomMinimumSize = new Vector2(SizePx, SizePx);
        MouseFilter = MouseFilterEnum.Stop;
        TextureFilter = TextureFilterEnum.Nearest;
    }

    /// <summary>按当前世界刷新：底图只在地图尺寸 / 格数 / 棋盘清单 / 改造数变了才重画；棋子点与出生区框每次重取。</summary>
    public void Refresh(DefaultBoardView board, IReadOnlyDictionary<int, PlayerId> zoneOwners, CameraPose pose, float visibleWidth, float visibleDepth)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(zoneOwners);
        _board = board;
        (int, int, int, int, int) key = (board.Width, board.Height, board.Cells.Length, board.Boards.IsDefault ? 0 : board.Boards.Length, board.Edits.IsDefault ? 0 : board.Edits.Length);
        if (_terrain is null || key != _key)
        {
            _key = key;
            _terrain = BuildTerrain(board);
        }

        _sites = board.RelicSites;
        _pieces.Clear();
        var zoneCells = new Dictionary<int, (int MinX, int MinY, int MaxX, int MaxY)>();
        foreach (BoardCellView cell in board.Cells)
        {
            if (cell.Occupant is { } occupant)
            {
                _pieces.Add((PixelOf(cell.Coord.X + 0.5f, cell.Coord.Y + 0.5f), Visuals.FactionColorOf(occupant.Owner)));
            }

            if (cell.BirthZone is { } zone)
            {
                (int minX, int minY, int maxX, int maxY) = zoneCells.TryGetValue(zone, out var box) ? box : (cell.Coord.X, cell.Coord.Y, cell.Coord.X, cell.Coord.Y);
                zoneCells[zone] = (Math.Min(minX, cell.Coord.X), Math.Min(minY, cell.Coord.Y), Math.Max(maxX, cell.Coord.X), Math.Max(maxY, cell.Coord.Y));
            }
        }

        _zones.Clear();
        foreach ((int zone, (int minX, int minY, int maxX, int maxY)) in zoneCells)
        {
            Color color = zoneOwners.TryGetValue(zone, out PlayerId owner) ? Visuals.FactionColorOf(owner) : Visuals.BirthHint;
            Vector2 a = PixelOf(minX, maxY + 1);
            Vector2 b = PixelOf(maxX + 1, minY);
            _zones.Add((new Rect2(a, b - a), color));
        }

        SetView(pose, visibleWidth, visibleDepth);
        QueueRedraw();
    }

    /// <summary>只更新视口框（相机每帧平移时调用，便宜）：注视点 ± 所见范围之半（视图模型的线性近似）。</summary>
    public void SetView(CameraPose pose, float visibleWidth, float visibleDepth)
    {
        if (_board is null)
        {
            return;
        }

        Vector2 focus = BoardGeometry.CellPositionOf(new Vector3(pose.FocusX, 0f, pose.FocusZ), _board.Width, _board.Height);
        Vector2 a = PixelOf(focus.X + 0.5f - (visibleWidth * 0.5f), focus.Y + 0.5f + (visibleDepth * 0.5f));
        Vector2 b = PixelOf(focus.X + 0.5f + (visibleWidth * 0.5f), focus.Y + 0.5f - (visibleDepth * 0.5f));
        var view = new Rect2(a, b - a);
        if (view != _view)
        {
            _view = view;
            QueueRedraw();
        }
    }

    /// <summary>格坐标系里的点（x 向东、y 向北，格左下角为整数）→ 控件像素（北在上）。</summary>
    private Vector2 PixelOf(float x, float y) => BoardGeometry.MinimapPixelOf(x, y, _board?.Width ?? 1, _board?.Height ?? 1, Size);

    private Coord? CellAt(Vector2 pixel) => _board is null ? null : BoardGeometry.MinimapCellAt(pixel, _board.Width, _board.Height, Size);

    /// <summary>小地图与新局面板大图缩略共用的暖海图卷羊皮纸底色（large-default 裁决 4：缩略复用本类的像素图与底色）。</summary>
    public static readonly Color Backdrop = new(0.75f, 0.81f, 0.78f, 0.92f);

    /// <summary>
    /// 地形色底图：每格一个像素，岛面按地表取地砖色（与 3D 地砖同一份 <see cref="BoardView.SurfaceTileColorOf"/>）、深水取水色、岛内障碍取障碍色、虚空透明（岛面判定与 3D 场景同一份 <see cref="BoardView.IslandCells"/>）。
    /// 新局面板选大图时把同一张位图放大居中当整块大陆的缩略（large-default 裁决 4），不另写第二份绘制。
    /// </summary>
    public static ImageTexture BuildTerrain(DefaultBoardView board)
    {
        var image = Image.CreateEmpty(board.Width, board.Height, false, Image.Format.Rgba8);
        image.Fill(Colors.Transparent);
        HashSet<Coord> island = BoardView.IslandCells(board);
        foreach (BoardCellView cell in board.Cells)
        {
            if (!island.Contains(cell.Coord))
            {
                continue;
            }

            Color color = cell.Surface == Surface.DeepWater ? (cell.HasBridge ? Visuals.BridgeDeck : Visuals.DeepWater)
                : cell.Terrain != Terrain.Playable ? Visuals.TileObstacle
                : BoardView.SurfaceTileColorOf(cell.Surface) ?? Visuals.TilePlayableGreen;
            if (cell.Terrain == Terrain.Playable && cell.Height > 0)
            {
                color = color.Lightened(cell.Height == 1 ? 0.12f : 0.26f);
            }

            image.SetPixel(cell.Coord.X, BoardGeometry.MinimapImageRow(cell.Coord.Y, board.Height), color);
        }

        return ImageTexture.CreateFromImage(image);
    }

    /// <inheritdoc/>
    public override void _Draw()
    {
        var full = new Rect2(Vector2.Zero, Size);
        DrawRect(full, Backdrop);
        if (_terrain is not null)
        {
            DrawTextureRect(_terrain, full, false);
        }

        DrawRelicSites(this, _sites, PixelOf, _board is null ? 1f : Size.X / Math.Max(1, _board.Width), _board?.Width ?? 1, _board?.Height ?? 1);

        // chibi-world 段 ③：出生区框、棋子点、视野框都先垫一层墨色（每边宽出 1 像素），再画原色；外框在金边外侧再描一圈 2 像素墨线（同 InkRimBox）。
        foreach ((Rect2 rect, Color color) in _zones)
        {
            DrawRect(rect, Ui.Ink, false, 3.5f);
            DrawRect(rect, color, false, 1.5f);
        }

        foreach ((Vector2 at, Color color) in _pieces)
        {
            DrawRect(new Rect2(at - new Vector2(2.5f, 2.5f), new Vector2(5f, 5f)), Ui.Ink);
            DrawRect(new Rect2(at - new Vector2(1.5f, 1.5f), new Vector2(3f, 3f)), color);
        }

        if (_view.Size.X > 0f && _view.Size.Y > 0f)
        {
            DrawRect(_view.Intersection(full), Ui.Ink, false, 3.5f);
            DrawRect(_view.Intersection(full), Colors.White, false, 1.5f);
        }

        DrawRect(full.Grow(-1.5f), Ui.PanelBorder, false, 3f);
        DrawRect(full.Grow(-0.5f), Ui.PanelTop, false, 1f);
        DrawRect(full.Grow(InkRimBox.RimPx * 0.5f + 0.5f), Ui.Ink, false, InkRimBox.RimPx);
        foreach (Vector2 corner in new[] { new Vector2(3f, 3f), new Vector2(Size.X - 3f, 3f), new Vector2(3f, Size.Y - 3f), new Vector2(Size.X - 3f, Size.Y - 3f) })
        {
            DrawCircle(corner, 2.2f, Ui.Ink);
            DrawCircle(corner, 1.3f, Ui.PanelTop);
        }
    }

    /// <summary>
    /// 信物遗址标记（relic-sites 裁决 10 / relic-zones 裁决 2 / 5）：稀有遗址只画所在<b>区域</b>（Core <see cref="RelicSites.RareZoneOf"/> 的网格块：金色淡填充 + 金色描边，不画精确格，让玩家进图自己找）；
    /// 普通遗址仍是白色点（带墨色描边，浅色地砖上才看得见）。小地图与新局面板缩略共用这一份画法，在叠层画、不进底图。
    /// 只按视图模型的遗址清单画；格 → 像素经调用方给的那一份映射（<see cref="BoardGeometry.MinimapPixelOf"/>），这里不另算；区域几何只取 Core，这里不另写。
    /// </summary>
    public static void DrawRelicSites(CanvasItem canvas, ImmutableArray<RelicSite> sites, Func<float, float, Vector2> pixelOf, float pixelsPerCell, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(pixelOf);
        if (sites.IsDefaultOrEmpty)
        {
            return;
        }

        foreach (RareSiteZone zone in RelicSites.RareZones(sites, width, height))
        {
            Vector2 a = pixelOf(zone.Origin.X, zone.Origin.Y + zone.Height);
            Vector2 b = pixelOf(zone.Origin.X + zone.Width, zone.Origin.Y);
            var rect = new Rect2(a, b - a);
            canvas.DrawRect(rect, new Color(Visuals.RelicForecast, 0.22f));
            canvas.DrawRect(rect, Visuals.OutlineInk, false, 3f);   // chibi-world 段 ③：底座墨 → 卡通墨色
            canvas.DrawRect(rect, Visuals.RelicForecast, false, 1.5f);
        }

        float dot = Math.Max(1.6f, pixelsPerCell * 0.55f);
        foreach (RelicSite site in sites)
        {
            if (site.Tier == RelicTier.Rare)
            {
                continue;
            }

            Vector2 at = pixelOf(site.Cell.X + 0.5f, site.Cell.Y + 0.5f);
            canvas.DrawCircle(at, dot + 1f, Visuals.OutlineInk);
            canvas.DrawCircle(at, dot, Colors.White);
        }
    }

    /// <inheritdoc/>
    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click && CellAt(click.Position) is { } cell)
        {
            CellClicked?.Invoke(cell);
            AcceptEvent();
        }
    }
}
