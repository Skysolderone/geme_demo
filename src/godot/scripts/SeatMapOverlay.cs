using System;
using System.Collections.Immutable;
using System.Globalization;
using Godot;
using Siege.Core.Board;
using Siege.Presentation.MapSelect;
using Siege.Presentation.Style;

namespace Siege.Godot;

/// <summary>
/// 选图页右侧手绘海图上的交互叠层：绘制中立平台轮廓与 1–N 号出生座位（编号圆形徽章 + 主题名 + 选中 / 悬停框），
/// 并把指针悬停 / 左键点击换算成格后交回主场景。格 ↔ 像素只经 <see cref="BoardGeometry.MinimapPixelOf"/> / <see cref="BoardGeometry.MinimapCellAt"/>。
/// 全部图形在 <see cref="_Draw"/> 里一次绘制，不新建子节点（保证节点数稳定不泄漏）。
/// </summary>
public sealed partial class SeatMapOverlay : Control
{
    private SeatPickModel? _model;
    private Coord? _hover;
    private int? _hoverZone;
    private int? _pickedZone;

    /// <summary>指针悬停到某格；离开海图为 <c>null</c>。</summary>
    public event Action<Coord?>? CellHovered;

    /// <summary>左键点击某格。</summary>
    public event Action<Coord>? CellClicked;

    public SeatMapOverlay()
    {
        MouseFilter = MouseFilterEnum.Stop;
        TextureFilter = TextureFilterEnum.Linear;
    }

    /// <summary>刷新叠层状态并触发重绘。</summary>
    public void Refresh(SeatPickModel? model)
    {
        _model = model;
        _hover = model?.HoverCell;
        _hoverZone = model?.HoverZone;
        _pickedZone = model?.PickedZone;
        MouseFilter = model is { Enabled: true } ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore;
        QueueRedraw();
    }

    /// <summary>某格格心在本控件上的像素（自检探针用）。</summary>
    public Vector2 PixelOfCell(Coord cell) => PixelOf(cell.X + 0.5f, cell.Y + 0.5f);

    /// <summary>按控件像素点击一下（与鼠标左键同一路径）。</summary>
    public void Click(Vector2 pixel)
    {
        if (_model is { Enabled: true } && CellAt(pixel) is { } cell)
        {
            CellClicked?.Invoke(cell);
        }
    }

    /// <inheritdoc/>
    public override void _GuiInput(InputEvent @event)
    {
        if (_model is not { Enabled: true })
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
        if (what == NotificationMouseExit && _model is { Enabled: true } && _hover is not null)
        {
            CellHovered?.Invoke(null);
        }
    }

    /// <inheritdoc/>
    public override void _Draw()
    {
        if (_model is not { Enabled: true } model)
        {
            return;
        }

        // 0. 战役分区边界线与分区标签（uiux-redesign-v3）：先于平台与出生座位绘制；2×2 画 1–4 大号，4×4 画 A1–D4 小胶囊并在中央 B2/B3/C2/C3 叠金色核心框。
        DrawSectors(model);

        // 1. 中立平台：浅石半透明框 + 细边 + “中立”标签，与出生座位清晰区分。
        foreach (BoardPlate plate in model.NeutralPlates)
        {
            Rect2 rect = PlateRect(plate.Origin, plate.Width, plate.Height);
            DrawRect(rect, new Color(Visuals.PublicBoardFrame, 0.16f));
            DrawRect(rect, new Color(Ui.Ink, 0.55f), false, 2.2f);
            DrawRect(rect.Grow(-1.2f), Visuals.PublicBoardFrame, false, 1.2f);
            DrawTag(rect.GetCenter(), "中立", Ui.SecondaryText, new Color(0.16f, 0.14f, 0.12f, 0.72f), fontSize: 12);
        }

        // 2. 可选出生座位：边框 + 醒目圆形编号徽章 + 主题名标签。
        foreach (SeatOption seat in model.Seats)
        {
            bool picked = seat.Zone == _pickedZone;
            bool hovered = seat.Zone == _hoverZone;
            Rect2 rect = PlateRect(seat.Origin, seat.Width, seat.Height);

            if (picked)
            {
                DrawRect(rect, new Color(Ui.PanelTop, 0.24f));
                DrawRect(rect.Grow(1f), Ui.Ink, false, 4.5f);
                DrawRect(rect, Ui.PanelTop, false, 2.5f);
            }
            else if (hovered)
            {
                DrawRect(rect, new Color(Visuals.BirthHint, 0.16f));
                DrawRect(rect.Grow(0.5f), Ui.Ink, false, 3.6f);
                DrawRect(rect, Visuals.BirthHint, false, 2f);
            }
            else
            {
                DrawRect(rect, new Color(0.98f, 0.94f, 0.84f, 0.08f));
                DrawRect(rect, new Color(Ui.Ink, 0.88f), false, 3f);
                DrawRect(rect.Grow(-1.5f), new Color(Ui.PanelTop, 0.85f), false, 1.4f);
            }

            Vector2 center = rect.GetCenter();
            string num = BirthZoneLabel.Number(seat.Zone).ToString(CultureInfo.InvariantCulture);
            float badgeOffsetY = seat.ThemeName is null ? 0f : -13f;
            Vector2 badgeCenter = center + new Vector2(0f, badgeOffsetY);
            float radius = picked ? 17f : 15f;

            DrawCircle(badgeCenter, radius + 2f, Ui.Ink);
            DrawCircle(badgeCenter, radius, picked ? Ui.PanelTop : hovered ? Visuals.BirthHint : new Color(0.24f, 0.20f, 0.16f, 0.95f));
            DrawArc(badgeCenter, radius - 1.5f, 0f, Mathf.Tau, 24, picked ? Ui.Ink : new Color(Ui.PanelTop, 0.75f), 1.4f);

            Color numColor = picked || hovered ? Ui.Ink : Ui.PanelTop;
            DrawCenteredText(Ui.ChineseBoldFont, badgeCenter, num, picked ? 18 : 16, numColor);

            if (seat.ThemeName is { } theme)
            {
                Color textColor = picked ? Ui.PanelTop : Ui.SecondaryText;
                Color bgColor = picked ? new Color(0.14f, 0.11f, 0.08f, 0.92f) : new Color(0.16f, 0.14f, 0.12f, 0.84f);
                DrawTag(center + new Vector2(0f, 16f), theme, textColor, bgColor, fontSize: 13, border: picked ? Ui.PanelTop : new Color(Ui.PanelTop, 0.45f));
            }
        }

        // 3. 外框描边，与羊皮纸海图卷协调。
        var outer = new Rect2(Vector2.Zero, Size);
        DrawRect(outer.Grow(-1f), Ui.PanelBorder, false, 3f);
        DrawRect(outer, Ui.Ink, false, 2f);
    }

    private void DrawSectors(SeatPickModel model)
    {
        CampaignScale scale = model.Scale;
        int cols = CampaignScales.SectorCols(scale);
        int rows = CampaignScales.SectorRows(scale);
        Color lineDark = new Color(0.11f, 0.14f, 0.19f, 0.50f);
        Color lineGold = new Color(Ui.PanelTop, 0.62f);

        for (int c = 1; c < cols; c++)
        {
            float gx = (model.Width * (float)c) / cols;
            Vector2 top = PixelOf(gx, model.Height);
            Vector2 bottom = PixelOf(gx, 0f);
            DrawLine(top, bottom, lineDark, 3.0f);
            DrawLine(top, bottom, lineGold, 1.2f);
        }

        for (int r = 1; r < rows; r++)
        {
            float gy = (model.Height * (float)r) / rows;
            Vector2 left = PixelOf(0f, gy);
            Vector2 right = PixelOf(model.Width, gy);
            DrawLine(left, right, lineDark, 3.0f);
            DrawLine(left, right, lineGold, 1.2f);
        }

        if (scale == CampaignScale.Large4x4)
        {
            Vector2 coreTopLeft = PixelOf(model.Width * 0.25f, model.Height * 0.75f);
            Vector2 coreBotRight = PixelOf(model.Width * 0.75f, model.Height * 0.25f);
            var coreRect = new Rect2(coreTopLeft, coreBotRight - coreTopLeft);
            DrawRect(coreRect, new Color(Ui.PanelTop, 0.08f));
            DrawRect(coreRect, new Color(Ui.PanelTop, 0.72f), false, 2.0f);
        }

        var seatRects = new Rect2[model.Seats.Length];
        for (int i = 0; i < model.Seats.Length; i++)
        {
            SeatOption seat = model.Seats[i];
            seatRects[i] = PlateRect(seat.Origin, seat.Width, seat.Height);
        }

        bool large = scale == CampaignScale.Large4x4;
        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                string label = CampaignScales.SectorLabel(scale, c, r);
                Vector2 topLeft = PixelOf((model.Width * (float)c) / cols, (model.Height * (float)(r + 1)) / rows);
                Vector2 botRight = PixelOf((model.Width * (float)(c + 1)) / cols, (model.Height * (float)r) / rows);
                var sectorRect = new Rect2(topLeft, botRight - topLeft);
                Vector2 at = sectorRect.GetCenter();

                // 若分区中心与任一出生座位重叠，把标签移到分区左上内侧角，避免与座位圆形徽章叠在一起。
                bool overlapsSeat = false;
                for (int i = 0; i < seatRects.Length; i++)
                {
                    if (seatRects[i].Grow(12f).HasPoint(at))
                    {
                        overlapsSeat = true;
                        break;
                    }
                }

                if (overlapsSeat)
                {
                    at = topLeft + new Vector2(large ? 20f : 24f, large ? 14f : 18f);
                }

                bool centralCore = large && c is 1 or 2 && r is 1 or 2;
                Color bg = centralCore ? new Color(0.16f, 0.14f, 0.10f, 0.80f) : new Color(0.10f, 0.13f, 0.18f, 0.68f);
                Color border = centralCore ? Ui.PanelTop : new Color(Ui.PanelTop, 0.55f);
                Color textCol = centralCore ? Ui.PanelTop : Ui.SecondaryText;
                DrawTag(at, label, textCol, bg, fontSize: large ? 11 : 17, border: border);
            }
        }
    }

    private Rect2 PlateRect(Coord origin, int width, int height)
    {
        Vector2 topLeft = PixelOf(origin.X, origin.Y + height);
        Vector2 bottomRight = PixelOf(origin.X + width, origin.Y);
        return new Rect2(topLeft, bottomRight - topLeft);
    }

    private void DrawTag(Vector2 center, string text, Color textColor, Color bgColor, int fontSize, Color? border = null)
    {
        Font font = Ui.ChineseBoldFont;
        Vector2 size = font.GetStringSize(text, HorizontalAlignment.Left, -1, fontSize);
        var box = new Rect2(center - new Vector2((size.X * 0.5f) + 7f, (size.Y * 0.5f) + 2f), new Vector2(size.X + 14f, size.Y + 4f));
        DrawRect(box, bgColor);
        DrawRect(box, border ?? new Color(Ui.Ink, 0.85f), false, 1.2f);
        DrawCenteredText(font, center, text, fontSize, textColor);
    }

    private void DrawCenteredText(Font font, Vector2 center, string text, int fontSize, Color color)
    {
        Vector2 size = font.GetStringSize(text, HorizontalAlignment.Left, -1, fontSize);
        float ascent = font.GetAscent(fontSize);
        float descent = font.GetDescent(fontSize);
        float baselineY = center.Y + ((ascent - descent) * 0.5f);
        DrawString(font, new Vector2(center.X - (size.X * 0.5f), baselineY), text, HorizontalAlignment.Left, -1, fontSize, color);
    }

    private Vector2 PixelOf(float x, float y) =>
        _model is null || _model.Width <= 0 || _model.Height <= 0
            ? Vector2.Zero
            : BoardGeometry.MinimapPixelOf(x, y, _model.Width, _model.Height, Size);

    private Coord? CellAt(Vector2 pixel) =>
        _model is null || _model.Width <= 0 || _model.Height <= 0 || Size.X <= 0f || Size.Y <= 0f
            ? null
            : BoardGeometry.MinimapCellAt(pixel, _model.Width, _model.Height, Size);
}
