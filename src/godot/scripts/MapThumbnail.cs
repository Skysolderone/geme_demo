using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Godot;
using Siege.Core.Board;
using Siege.Presentation.Visibility;

namespace Siege.Godot;

/// <summary>
/// 新局面板大图缩略上的叠层（relic-sites 裁决 1 / 2 / 10，relic-zones 裁决 1 / 2）：盖在整块大陆的像素图之上（<c>AspectRatioContainer</c> 的同一块矩形），先把不可插旗的格整层压暗，再画信物遗址标记（稀有只画区域）、
/// 悬停格的 13×13 构筑范围框（合规绿 / 不合规红）与已选格的常显框，并接鼠标：悬停 / 点击换算成格后交给主场景（<see cref="CellHovered"/> / <see cref="CellClicked"/>）。
/// 像素 ↔ 格只经 <see cref="BoardGeometry.MinimapPixelOf"/> / <see cref="BoardGeometry.MinimapCellAt"/> 那一份映射（coordinates.md「映射唯一」），本类不另写换算；
/// 合规与否、原因文案由主场景经表现层视图模型给出，这里只画、不判规则。全部内容在 <see cref="_Draw"/> 里画，不建节点（自检逐帧比节点数）。
/// </summary>
public sealed partial class MapThumbnail : Control
{
    private DefaultBoardView? _board;
    private HashSet<Coord>? _island;
    private bool _interactive;
    private Coord? _hover;
    private bool _hoverLegal;
    private Coord? _picked;
    private int _reach;
    private ImmutableArray<bool> _mask = [];
    private ImageTexture? _maskTexture;

    /// <summary>岛内不可插旗格的轻度羊皮纸褐纱柔暗色（海域虚空与合法插旗格全透明，保持地图明快可读）。</summary>
    private static readonly Color Blocked = new(0.24f, 0.18f, 0.12f, 0.28f);

    /// <summary>压暗层纹理的像素尺寸（自检探针：须等于地图画布尺寸；没有压暗层为 0）。</summary>
    public Vector2I MaskSize => _maskTexture is null ? Vector2I.Zero : new Vector2I(_maskTexture.GetWidth(), _maskTexture.GetHeight());

    /// <summary>指针悬停到某格；离开缩略为 <c>null</c>。</summary>
    public event Action<Coord?>? CellHovered;

    /// <summary>左键点了某格。</summary>
    public event Action<Coord>? CellClicked;

    public MapThumbnail()
    {
        MouseFilter = MouseFilterEnum.Stop;
        TextureFilter = TextureFilterEnum.Linear;
    }

    /// <summary>
    /// 刷新：<paramref name="board"/> 给尺寸与遗址清单（<c>null</c> 即不画）；<paramref name="interactive"/> 为假时只画遗址标记、不接鼠标（小图不启用面板插旗）；
    /// <paramref name="reach"/> 是旗心到构筑范围边的格数（Core 常量，由调用方经视图模型取）；
    /// <paramref name="mask"/> 是视图模型的可插旗遮罩（<paramref name="maskWidth"/> × <paramref name="maskHeight"/>，真 = 合规旗格），换了才重建压暗层纹理（relic-zones 裁决 1）。
    /// </summary>
    public void Refresh(DefaultBoardView? board, bool interactive, Coord? hover, bool hoverLegal, Coord? picked, int reach, ImmutableArray<bool> mask, int maskWidth, int maskHeight)
    {
        if (board != _board)
        {
            _island = board is null ? null : BoardView.IslandCells(board);
        }

        if (!interactive || board is null || mask.IsDefaultOrEmpty)
        {
            _mask = [];
            _maskTexture = null;
        }
        else if (mask != _mask || _board != board)
        {
            _mask = mask;
            _maskTexture = BuildMask(mask, _island, maskWidth, maskHeight);
        }

        _board = board;
        _interactive = interactive;
        _hover = hover;
        _hoverLegal = hoverLegal;
        _picked = picked;
        _reach = reach;
        MouseFilter = interactive ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore;
        QueueRedraw();
    }

    /// <summary>某格格心在本控件上的像素（自检用：反算一个已知格的像素再按点击路径送回去）。</summary>
    public Vector2 PixelOfCell(Coord cell) => PixelOf(cell.X + 0.5f, cell.Y + 0.5f);

    /// <summary>按控件像素点一下（与鼠标左键同一条路径）。</summary>
    public void Click(Vector2 pixel)
    {
        if (_interactive && CellAt(pixel) is { } cell)
        {
            CellClicked?.Invoke(cell);
        }
    }

    /// <inheritdoc/>
    public override void _GuiInput(InputEvent @event)
    {
        if (!_interactive)
        {
            return;
        }

        if (@event is InputEventMouseMotion motion)
        {
            Coord? cell = CellAt(motion.Position);
            if (cell != _hover)
            {
                CellHovered?.Invoke(cell);
            }
        }
        else if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click)
        {
            Click(click.Position);
            AcceptEvent();
        }
    }

    /// <inheritdoc/>
    public override void _Notification(int what)
    {
        if (what == NotificationMouseExit && _interactive && _hover is not null)
        {
            CellHovered?.Invoke(null);
        }
    }

    /// <inheritdoc/>
    public override void _Draw()
    {
        if (_board is null)
        {
            return;
        }

        // 先给岛内不可插旗格蒙上轻度褐纱，再描出可插旗区的暖金手绘界线，最后画信物遗址与交互框。
        if (_interactive && _maskTexture is not null)
        {
            DrawTextureRect(_maskTexture, new Rect2(Vector2.Zero, Size), false);
            DrawLegalZoneContours();
        }

        Minimap.DrawRelicSites(this, _board.RelicSites, PixelOf, Size.X / Math.Max(1, _board.Width), _board.Width, _board.Height);

        var outer = new Rect2(Vector2.Zero, Size);
        DrawRect(outer.Grow(-1f), Ui.PanelBorder, false, 3f);
        DrawRect(outer, Ui.Ink, false, 2f);

        if (!_interactive)
        {
            return;
        }

        if (_picked is { } picked)
        {
            Frame(picked, Visuals.BirthHint, 2.5f, fill: true);
        }

        if (_hover is { } hover && hover != _picked)
        {
            Frame(hover, _hoverLegal ? Visuals.BirthHint : Visuals.Urgent, 1.5f, fill: false);
        }
    }

    /// <summary>旗心 ± reach 的方框（13×13 构筑范围）与旗心那一格的小框；格角 → 像素经唯一映射，画布外的部分照画（不夹取——越界本身就是不合规的原因之一）。</summary>
    private void Frame(Coord center, Color color, float width, bool fill)
    {
        Vector2 a = PixelOf(center.X - _reach, center.Y + _reach + 1);
        Vector2 b = PixelOf(center.X + _reach + 1, center.Y - _reach);
        var plate = new Rect2(a, b - a);
        if (fill)
        {
            DrawRect(plate, new Color(color, 0.18f));
        }

        DrawRect(plate, color, false, width);
        Vector2 c = PixelOf(center.X, center.Y + 1);
        Vector2 d = PixelOf(center.X + 1, center.Y);
        DrawRect(new Rect2(c, d - c), color, false, width);
    }

    private void DrawLegalZoneContours()
    {
        if (_board is null || _mask.IsDefaultOrEmpty)
        {
            return;
        }

        int cols = _board.Width;
        int rows = _board.Height;
        if (_mask.Length != cols * rows)
        {
            return;
        }

        bool Legal(int x, int y) => x >= 0 && x < cols && y >= 0 && y < rows && _mask[(y * cols) + x];

        var segments = new List<(Vector2 A, Vector2 B)>();
        for (int y = 0; y < rows; y++)
        {
            for (int x = 0; x < cols; x++)
            {
                if (!Legal(x, y))
                {
                    continue;
                }

                if (!Legal(x, y + 1))
                {
                    segments.Add((PixelOf(x, y + 1), PixelOf(x + 1, y + 1)));
                }

                if (!Legal(x, y - 1))
                {
                    segments.Add((PixelOf(x, y), PixelOf(x + 1, y)));
                }

                if (!Legal(x - 1, y))
                {
                    segments.Add((PixelOf(x, y), PixelOf(x, y + 1)));
                }

                if (!Legal(x + 1, y))
                {
                    segments.Add((PixelOf(x + 1, y), PixelOf(x + 1, y + 1)));
                }
            }
        }

        foreach ((Vector2 a, Vector2 b) in segments)
        {
            DrawLine(a, b, Ui.Ink, 3.6f);
        }

        foreach ((Vector2 a, Vector2 b) in segments)
        {
            DrawLine(a, b, Ui.PanelTop, 1.8f);
        }
    }

    /// <summary>柔暗遮罩：仍严格保持画布像素尺寸，海域与可插格透明，只对岛内不可插旗格叠 <see cref="Blocked"/>。</summary>
    private static ImageTexture BuildMask(ImmutableArray<bool> mask, HashSet<Coord>? island, int cols, int rows)
    {
        var image = Image.CreateEmpty(cols, rows, false, Image.Format.Rgba8);
        image.Fill(Colors.Transparent);
        for (int y = 0; y < rows; y++)
        {
            for (int x = 0; x < cols; x++)
            {
                bool inIsland = island is null || island.Contains(new Coord(x, y));
                if (inIsland && !mask[(y * cols) + x])
                {
                    image.SetPixel(x, BoardGeometry.MinimapImageRow(y, rows), Blocked);
                }
            }
        }

        return ImageTexture.CreateFromImage(image);
    }

    private Vector2 PixelOf(float x, float y) => BoardGeometry.MinimapPixelOf(x, y, _board?.Width ?? 1, _board?.Height ?? 1, Size);

    private Coord? CellAt(Vector2 pixel) => _board is null || Size.X <= 0f || Size.Y <= 0f ? null : BoardGeometry.MinimapCellAt(pixel, _board.Width, _board.Height, Size);
}
