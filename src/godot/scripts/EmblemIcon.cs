using Godot;
using Siege.Presentation.Style;

namespace Siege.Godot;

/// <summary>
/// HUD 里的旗帜图案徽章（v2：深咖啡墨外圈 + 倒角黄铜八角托盘 + 深板岩木内芯 + 阵营色纹章）。
/// 多边形仍取自 <see cref="Emblems"/>——与棋子底座上的 3D 图案保持同一组几何（5.2）。
/// </summary>
public sealed partial class EmblemIcon : Control
{
    private static readonly Color BrassMid = new(0.768f, 0.596f, 0.290f, 1f);
    private static readonly Color BrassHi = new(0.922f, 0.792f, 0.470f, 1f);
    private static readonly Color BrassLo = new(0.490f, 0.365f, 0.165f, 1f);
    private static readonly Color SlateCore = new(0.188f, 0.165f, 0.180f, 0.98f);

    private BannerEmblem _emblem = BannerEmblem.Triangle;
    private Color _color = Colors.White;

    /// <summary>设置图案与颜色。</summary>
    public void Set(BannerEmblem emblem, Color color)
    {
        _emblem = emblem;
        _color = color;
        QueueRedraw();
    }

    /// <inheritdoc/>
    public override void _Draw()
    {
        float scale = Mathf.Min(Size.X, Size.Y);
        if (scale <= 0f)
        {
            return;
        }

        Vector2 center = Size * 0.5f;
        Vector2[] Octagon(float radius)
        {
            var pts = new Vector2[8];
            for (int i = 0; i < pts.Length; i++)
            {
                float angle = (Mathf.Pi / 8f) + (Mathf.Pi * 2f * i / pts.Length);
                pts[i] = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
            }

            return pts;
        }

        // 1. 外圈暖咖啡墨描边 + 黄铜托盘 + 深板岩木内芯
        Vector2[] inkRing = Octagon(scale * 0.485f);
        Vector2[] brassRim = Octagon(scale * 0.445f);
        Vector2[] innerCore = Octagon(scale * 0.365f);
        DrawColoredPolygon(inkRing, Ui.Ink);
        DrawColoredPolygon(brassRim, BrassMid);
        DrawColoredPolygon(innerCore, SlateCore);

        // 黄铜斜角高光（上半边）与暗部（下半边）
        float rimStroke = Mathf.Max(1f, scale * 0.036f);
        for (int i = 0; i < brassRim.Length; i++)
        {
            Vector2 a = brassRim[i];
            Vector2 b = brassRim[(i + 1) % brassRim.Length];
            Color edgeColor = ((a.Y + b.Y) * 0.5f) < center.Y ? BrassHi : BrassLo;
            DrawLine(a, b, edgeColor, rimStroke, true);
        }

        // 内圈阵营细框线
        float innerStroke = Mathf.Max(1f, scale * 0.028f);
        Color innerTint = new(_color, 0.85f);
        for (int i = 0; i < innerCore.Length; i++)
        {
            DrawLine(innerCore[i], innerCore[(i + 1) % innerCore.Length], innerTint, innerStroke, true);
        }

        // 2. 阵营纹章多边形（微下移投影增加立体浮雕感）
        float shadowOff = Mathf.Max(0.8f, scale * 0.035f);
        foreach (Vector2[] polygon in Emblems.Polygons(_emblem))
        {
            var shadowPts = new Vector2[polygon.Length];
            var points = new Vector2[polygon.Length];
            for (int i = 0; i < polygon.Length; i++)
            {
                Vector2 rel = polygon[i] * (scale * 0.54f);
                points[i] = center + rel;
                shadowPts[i] = center + rel + new Vector2(0f, shadowOff);
            }

            DrawColoredPolygon(shadowPts, Ui.Ink);
            DrawColoredPolygon(points, _color);
        }

        // 3. 大尺寸时顶部黄铜小高光点
        if (scale >= 24f)
        {
            DrawLine(
                center + new Vector2(-scale * 0.14f, -scale * 0.39f),
                center + new Vector2(scale * 0.14f, -scale * 0.39f),
                BrassHi,
                Mathf.Max(1f, scale * 0.03f),
                true);
        }
    }
}
