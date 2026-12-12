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
        TextureFilter = TextureFilterEnum.Linear;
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

    /// <summary>小地图与新局面板大图缩略共用的暖海图卷羊皮纸底色（与手绘海图、羊皮纸界面协调）。</summary>
    public static readonly Color Backdrop = Color.Color8(224, 218, 200, 255);

    private const int CartographyCellPx = 8;

    /// <summary>
    /// 连续双线性水彩手绘海图底图（每格 <see cref="CartographyCellPx"/>×<see cref="CartographyCellPx"/> 像素，含圆润海湾墨线、浅水外晕、自然流动的河道与生态区以及阶梯等高线）：
    /// 小地图与新局面板大图共用同一张位图（行朝向由 <see cref="BoardGeometry.MinimapImageRow"/> 唯一决定）。
    /// </summary>
    public static ImageTexture BuildTerrain(DefaultBoardView board)
    {
        ArgumentNullException.ThrowIfNull(board);
        int cols = board.Width;
        int rows = board.Height;
        int imgW = cols * CartographyCellPx;
        int imgH = rows * CartographyCellPx;
        var image = Image.CreateEmpty(imgW, imgH, false, Image.Format.Rgba8);

        var inIsland = new bool[cols, rows];
        var bridged = new bool[cols, rows];
        var playable = new bool[cols, rows];
        var heightAt = new int[cols, rows];
        var surfaceAt = new Surface[cols, rows];
        var cellColors = new Color[cols, rows];

        Color parchment = Color.Color8(226, 220, 202);
        Color bridgeColor = Color.Color8(204, 148, 92);
        Color sceneryColor = TerrainPalette.Current.Obstacle.Lerp(parchment, 0.22f);

        HashSet<Coord> island = BoardView.IslandCells(board);
        foreach (BoardCellView cell in board.Cells)
        {
            int cx = cell.Coord.X;
            int cy = cell.Coord.Y;
            if (cx < 0 || cx >= cols || cy < 0 || cy >= rows || !island.Contains(cell.Coord))
            {
                continue;
            }

            inIsland[cx, cy] = true;
            bridged[cx, cy] = cell.HasBridge;
            playable[cx, cy] = cell.Terrain == Terrain.Playable;
            heightAt[cx, cy] = cell.Height;
            surfaceAt[cx, cy] = cell.Surface;
            cellColors[cx, cy] = cell.HasBridge ? bridgeColor
                : cell.Terrain != Terrain.Playable ? sceneryColor
                : BoardView.CartographyColorOf(cell.Surface);
        }

        Color seaParchment = Color.Color8(224, 218, 198);
        Color seaHalo = Color.Color8(176, 214, 212);
        Color coastInk = Color.Color8(78, 62, 48);
        Color beachSand = Color.Color8(236, 224, 186);
        Color riverWater = BoardView.CartographyColorOf(Surface.DeepWater);
        Color riverRipple = Color.Color8(152, 214, 238);
        Color riverBankInk = Color.Color8(66, 122, 148);
        Color bridgeSeam = Color.Color8(142, 92, 52);
        Color contourLow = Color.Color8(112, 88, 66);
        Color contourHigh = Color.Color8(72, 54, 40);
        Color vignettePaper = Color.Color8(202, 190, 166);

        // 预先统计岛外近海 halo（距离 1..2），让湾口外缘带一层轻盈浅海晕染。
        var coastDist = new int[cols, rows];
        for (int cy = 0; cy < rows; cy++)
        {
            for (int cx = 0; cx < cols; cx++)
            {
                if (inIsland[cx, cy])
                {
                    continue;
                }

                int best = 3;
                for (int dy = -2; dy <= 2; dy++)
                {
                    int ny = cy + dy;
                    if (ny < 0 || ny >= rows)
                    {
                        continue;
                    }

                    for (int dx = -2; dx <= 2; dx++)
                    {
                        int nx = cx + dx;
                        if (nx >= 0 && nx < cols && inIsland[nx, ny])
                        {
                            best = Math.Min(best, Math.Max(Math.Abs(dx), Math.Abs(dy)));
                        }
                    }
                }

                coastDist[cx, cy] = best;
            }
        }

        bool IsLandAt(int x, int y) => x >= 0 && x < cols && y >= 0 && y < rows && inIsland[x, y];
        bool IsRiverAt(int x, int y) => IsLandAt(x, y) && surfaceAt[x, y] == Surface.DeepWater && !bridged[x, y];
        int ClampX(int x) => Math.Clamp(x, 0, cols - 1);
        int ClampY(int y) => Math.Clamp(y, 0, rows - 1);

        for (int cy = 0; cy < rows; cy++)
        {
            int imgRow = BoardGeometry.MinimapImageRow(cy, rows);
            int y0 = imgRow * CartographyCellPx;
            for (int cx = 0; cx < cols; cx++)
            {
                int x0 = cx * CartographyCellPx;
                bool hasBridge = bridged[cx, cy];
                bool isForest = inIsland[cx, cy] && playable[cx, cy] && surfaceAt[cx, cy] == Surface.Forest;
                float edgeBorderX = Math.Min(cx, cols - 1 - cx);
                float edgeBorderY = Math.Min(cy, rows - 1 - cy);
                float edgeBorder = Math.Min(edgeBorderX, edgeBorderY);

                for (int py = 0; py < CartographyCellPx; py++)
                {
                    int gy = y0 + py;
                    float fy = 0.5f - ((py + 0.5f) / CartographyCellPx);
                    int sy = fy >= 0f ? 1 : -1;
                    float ty = Math.Abs(fy);

                    for (int px = 0; px < CartographyCellPx; px++)
                    {
                        int gx = x0 + px;
                        float fx = ((px + 0.5f) / CartographyCellPx) - 0.5f;
                        int sx = fx >= 0f ? 1 : -1;
                        float tx = Math.Abs(fx);

                        float w00 = (1f - tx) * (1f - ty);
                        float w10 = tx * (1f - ty);
                        float w01 = (1f - tx) * ty;
                        float w11 = tx * ty;

                        int x1 = cx + sx;
                        int y1 = cy + sy;

                        float land00 = IsLandAt(cx, cy) ? 1f : 0f;
                        float land10 = IsLandAt(x1, cy) ? 1f : 0f;
                        float land01 = IsLandAt(cx, y1) ? 1f : 0f;
                        float land11 = IsLandAt(x1, y1) ? 1f : 0f;
                        float landField = (w00 * land00) + (w10 * land10) + (w01 * land01) + (w11 * land11);

                        float river00 = IsRiverAt(cx, cy) ? 1f : 0f;
                        float river10 = IsRiverAt(x1, cy) ? 1f : 0f;
                        float river01 = IsRiverAt(cx, y1) ? 1f : 0f;
                        float river11 = IsRiverAt(x1, y1) ? 1f : 0f;
                        float riverField = (w00 * river00) + (w10 * river10) + (w01 * river01) + (w11 * river11);

                        float e00 = IsLandAt(cx, cy) ? heightAt[cx, cy] : 0f;
                        float e10 = IsLandAt(x1, cy) ? heightAt[x1, cy] : 0f;
                        float e01 = IsLandAt(cx, y1) ? heightAt[cx, y1] : 0f;
                        float e11 = IsLandAt(x1, y1) ? heightAt[x1, y1] : 0f;
                        float elevField = (w00 * e00) + (w10 * e10) + (w01 * e01) + (w11 * e11);

                        uint hash = unchecked((uint)((gx * 2654435761u) ^ (gy * 1597334677u)));
                        float paperGrain = ((int)(hash & 7) - 3.5f) * 0.0045f;

                        Color outColor;
                        if (landField < 0.44f)
                        {
                            float halo = Math.Clamp((landField - 0.04f) / 0.40f, 0f, 1f);
                            float distBoost = !inIsland[cx, cy] && coastDist[cx, cy] == 1 ? 0.35f
                                : !inIsland[cx, cy] && coastDist[cx, cy] == 2 ? 0.14f
                                : 0f;
                            outColor = seaParchment.Lerp(seaHalo, Math.Clamp(Math.Max(halo * 0.72f, distBoost), 0f, 1f));
                            if (py == 3 && px is >= 2 and <= 5 && ((cx * 3 + cy * 5) & 7) == 0 && coastDist[cx, cy] >= 2)
                            {
                                outColor = outColor.Lightened(0.03f);
                            }
                        }
                        else if (landField < 0.53f)
                        {
                            outColor = coastInk;
                        }
                        else
                        {
                            // 水彩地表色在非河流陆地间柔滑过渡，避开河道蓝染进草地。
                            Color sumCol = Colors.Black;
                            float sumW = 0f;
                            Accum(cx, cy, w00);
                            Accum(x1, cy, w10);
                            Accum(cx, y1, w01);
                            Accum(x1, y1, w11);
                            Color landColor = sumW > 0.001f ? new Color(sumCol.R / sumW, sumCol.G / sumW, sumCol.B / sumW, 1f) : cellColors[cx, cy];

                            void Accum(int bx, int by, float bw)
                            {
                                if (IsLandAt(bx, by) && !IsRiverAt(bx, by))
                                {
                                    sumCol += cellColors[bx, by] * bw;
                                    sumW += bw;
                                }
                            }

                            if (landField < 0.63f)
                            {
                                float beachT = 1f - ((landField - 0.53f) / 0.10f);
                                landColor = landColor.Lerp(beachSand, beachT * 0.48f);
                            }

                            if (isForest && !hasBridge && px is >= 2 and <= 5 && py is >= 2 and <= 5)
                            {
                                int d2 = ((px - 3) * (px - 3)) + ((py - 3) * (py - 3));
                                if (d2 <= 3)
                                {
                                    landColor = px <= 3 && py <= 3 ? landColor.Lightened(0.08f) : landColor.Darkened(0.16f);
                                }
                            }

                            // 地形坡度受光 + 海拔微提亮 + 手绘等高线
                            int eW = heightAt[ClampX(cx - 1), cy];
                            int eE = heightAt[ClampX(cx + 1), cy];
                            int eS = heightAt[cx, ClampY(cy - 1)];
                            int eN = heightAt[cx, ClampY(cy + 1)];
                            float hillShade = ((eE - eW) + (eS - eN)) * 0.022f;
                            landColor = AdjustColor(landColor, (elevField * 0.048f) + hillShade);

                            if (MathF.Abs(elevField - 1.48f) < 0.065f)
                            {
                                landColor = landColor.Lerp(contourHigh, 0.72f);
                            }
                            else if (MathF.Abs(elevField - 0.52f) < 0.055f)
                            {
                                landColor = landColor.Lerp(contourLow, 0.55f);
                            }

                            // 河流与木桥：平滑曲线河道，桥梁带暖木板纹理。
                            if (hasBridge)
                            {
                                outColor = (py is 2 or 5 || px == 0 || px == CartographyCellPx - 1) ? bridgeSeam : bridgeColor;
                            }
                            else if (riverField >= 0.48f)
                            {
                                outColor = riverWater;
                                if (py == 3 && px is >= 2 and <= 5)
                                {
                                    outColor = outColor.Lerp(riverRipple, 0.35f);
                                }
                            }
                            else if (riverField >= 0.40f)
                            {
                                outColor = landColor.Lerp(riverBankInk, 0.58f);
                            }
                            else
                            {
                                outColor = landColor;
                            }
                        }

                        outColor = AdjustColor(outColor, paperGrain);
                        if (edgeBorder < 2.5f)
                        {
                            outColor = outColor.Lerp(vignettePaper, (2.5f - edgeBorder) / 2.5f * 0.16f);
                        }

                        image.SetPixel(gx, gy, outColor);
                    }
                }
            }
        }

        return ImageTexture.CreateFromImage(image);

        static Color AdjustColor(Color baseColor, float delta) => delta >= 0f ? baseColor.Lightened(delta) : baseColor.Darkened(-delta);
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
