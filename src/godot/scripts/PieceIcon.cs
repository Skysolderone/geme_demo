using System;
using System.Collections.Generic;
using Godot;
using Siege.Core.Board;
using Siege.Presentation.Style;

namespace Siege.Godot;

/// <summary>
/// 棋子图标与立绘控件：
/// <list type="bullet">
/// <item>大尺寸与卡牌立绘（<see cref="Portrait"/> 或 <c>sizePx ≥ 30</c>）优先显示 C1 烘焙的高精 3D 透明 PNG（<c>res://art/icons/pieces/*.png</c>）；</item>
/// <item>紧凑列表尺寸或找不到贴图时回退为十种廓形双层手绘矢量徽记（<see cref="PieceStyleTable"/>）。</item>
/// </list>
/// </summary>
public sealed partial class PieceIcon : Control
{
    private static readonly Dictionary<PieceType, Texture2D?> PortraitCache = [];
    private static readonly Color FramePaperFill = new(0.955f, 0.918f, 0.824f, 0.98f);
    private static readonly Color FrameWalnut = new(0.486f, 0.361f, 0.212f, 1f);
    private static readonly Color FrameShadow = new(0.141f, 0.102f, 0.110f, 0.22f);

    private PieceType _type;
    private PieceSilhouette _silhouette;
    private Color _ink = Ui.InfoText;
    private bool _preferPortrait;
    private bool _framed;

    /// <summary>创建棋子图标（大尺寸自动使用 C1 烘焙 3D 立绘，紧凑尺寸使用双层手绘矢量轮廓）。</summary>
    public static PieceIcon Create(PieceType type, Color ink, float sizePx = 22f) => new()
    {
        _type = type,
        _silhouette = PieceStyleTable.For(type).Silhouette,
        _ink = ink,
        _preferPortrait = sizePx >= 30f,
        _framed = false,
        MouseFilter = MouseFilterEnum.Ignore,
        CustomMinimumSize = new Vector2(sizePx, sizePx),
        SizeFlagsVertical = SizeFlags.ShrinkCenter,
    };

    /// <summary>强制使用手绘双层描边矢量图标（适合极小列表、标签内联或单色墨水着色）。</summary>
    public static PieceIcon CreateVector(PieceType type, Color ink, float sizePx = 22f) => new()
    {
        _type = type,
        _silhouette = PieceStyleTable.For(type).Silhouette,
        _ink = ink,
        _preferPortrait = false,
        _framed = false,
        MouseFilter = MouseFilterEnum.Ignore,
        CustomMinimumSize = new Vector2(sizePx, sizePx),
        SizeFlagsVertical = SizeFlags.ShrinkCenter,
    };

    /// <summary>创建用于手牌卡 / 征召卡 / 兵种图鉴的 3D 棋子立绘框。</summary>
    public static PieceIcon Portrait(PieceType type, float sizePx = 56f, bool framed = true, Color? modulate = null) => new()
    {
        _type = type,
        _silhouette = PieceStyleTable.For(type).Silhouette,
        _ink = modulate ?? Colors.White,
        _preferPortrait = true,
        _framed = framed,
        MouseFilter = MouseFilterEnum.Ignore,
        CustomMinimumSize = new Vector2(sizePx, sizePx),
        SizeFlagsVertical = SizeFlags.ShrinkCenter,
    };

    /// <summary>读取并缓存 <c>res://art/icons/pieces/&lt;key&gt;.png</c>（兼容未导入运行环境）。</summary>
    internal static Texture2D? LoadPortrait(PieceType type)
    {
        if (PortraitCache.TryGetValue(type, out Texture2D? cached))
        {
            return cached;
        }

        string resPath = $"res://art/icons/pieces/{PortraitKey(type)}.png";
        Texture2D? loaded = ResourceLoader.Exists(resPath) ? ResourceLoader.Load<Texture2D>(resPath) : null;
        if (loaded is null)
        {
            string absPath = ProjectSettings.GlobalizePath(resPath);
            if (global::System.IO.File.Exists(absPath))
            {
                var image = new Image();
                if (image.Load(absPath) == Error.Ok)
                {
                    loaded = ImageTexture.CreateFromImage(image);
                }
            }
        }

        PortraitCache[type] = loaded;
        return loaded;
    }

    private static string PortraitKey(PieceType type) => type switch
    {
        PieceType.Basic => "basic",
        PieceType.Fortress => "fortress",
        PieceType.Line => "line",
        PieceType.Multiplier => "multiplier",
        PieceType.Synergy => "synergy",
        PieceType.Artisan => "artisan",
        PieceType.Bannerman => "bannerman",
        PieceType.Chain => "chain",
        PieceType.Sentry => "sentry",
        PieceType.Boundary => "boundary",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "未知兵种。"),
    };

    /// <inheritdoc/>
    public override void _Draw()
    {
        float unit = Mathf.Min(Size.X, Size.Y);
        if (unit <= 0f)
        {
            return;
        }

        if (_framed)
        {
            DrawPortraitFrame(unit);
        }

        if (_preferPortrait && LoadPortrait(_type) is { } portrait)
        {
            float inset = _framed ? Mathf.Max(3f, unit * 0.08f) : 0f;
            float drawSpan = Mathf.Max(4f, unit - (inset * 2f));
            Vector2 topLeft = new((Size.X - drawSpan) * 0.5f, (Size.Y - drawSpan) * 0.5f);
            Color tint = _ink.A < 0.99f ? new Color(1f, 1f, 1f, _ink.A) : Colors.White;
            DrawTextureRect(portrait, new Rect2(topLeft, new Vector2(drawSpan, drawSpan)), false, tint);
            return;
        }

        DrawVectorSilhouette(unit);
    }

    private void DrawPortraitFrame(float unit)
    {
        Vector2 origin = new((Size.X - unit) * 0.5f, (Size.Y - unit) * 0.5f);
        var outerRect = new Rect2(origin, new Vector2(unit, unit));
        var innerRect = outerRect.Grow(-Mathf.Max(2f, unit * 0.06f));
        DrawRect(outerRect, Ui.Ink);
        DrawRect(outerRect.Grow(-1.5f), FrameWalnut);
        DrawRect(innerRect, FramePaperFill);
        // 底部微弱地影
        DrawCircle(new Vector2(Size.X * 0.5f, Size.Y * 0.72f), unit * 0.24f, FrameShadow);
    }

    private void DrawVectorSilhouette(float unit)
    {
        Color shadow = (_ink.Luminance < 0.42f ? Colors.White : Ui.Ink) with { A = _ink.A * 0.55f };
        Vector2 off = new(Mathf.Max(0.8f, unit * 0.04f), Mathf.Max(0.8f, unit * 0.04f));
        DrawSilhouetteLayer(unit, shadow, off);
        DrawSilhouetteLayer(unit, _ink, Vector2.Zero);
    }

    private void DrawSilhouetteLayer(float unit, Color color, Vector2 offset)
    {
        Vector2 P(float x, float y) => new Vector2((Size.X * 0.5f) + (x * unit), (Size.Y * 0.5f) + (y * unit)) + offset;
        void Line(float ax, float ay, float bx, float by, float width = 0.095f) =>
            DrawLine(P(ax, ay), P(bx, by), color, Mathf.Max(1f, width * unit), true);
        void Fill(params Vector2[] shape)
        {
            var points = new Vector2[shape.Length];
            for (int i = 0; i < shape.Length; i++)
            {
                points[i] = P(shape[i].X, shape[i].Y);
            }

            DrawColoredPolygon(points, color);
        }

        switch (_silhouette)
        {
            case PieceSilhouette.RoundPawn:
                DrawCircle(P(0f, -0.22f), unit * 0.15f, color);
                Fill(new(-0.16f, -0.03f), new(0.16f, -0.03f), new(0.23f, 0.31f), new(-0.23f, 0.31f));
                Line(-0.30f, 0.34f, 0.30f, 0.34f);
                break;
            case PieceSilhouette.Tower:
                Fill(new(-0.23f, -0.22f), new(0.23f, -0.22f), new(0.23f, 0.34f), new(-0.23f, 0.34f));
                Fill(new(-0.30f, -0.38f), new(-0.15f, -0.38f), new(-0.15f, -0.17f), new(-0.30f, -0.17f));
                Fill(new(-0.07f, -0.38f), new(0.07f, -0.38f), new(0.07f, -0.17f), new(-0.07f, -0.17f));
                Fill(new(0.15f, -0.38f), new(0.30f, -0.38f), new(0.30f, -0.17f), new(0.15f, -0.17f));
                break;
            case PieceSilhouette.TwinOrbBar:
                Line(-0.27f, 0.02f, 0.27f, 0.02f, 0.12f);
                DrawCircle(P(-0.27f, 0.02f), unit * 0.13f, color);
                DrawCircle(P(0.27f, 0.02f), unit * 0.13f, color);
                Line(0f, 0.02f, 0f, 0.33f, 0.10f);
                break;
            case PieceSilhouette.Pyramid:
                Fill(new(0f, -0.39f), new(0.33f, 0.32f), new(-0.33f, 0.32f));
                Line(-0.36f, 0.35f, 0.36f, 0.35f);
                break;
            case PieceSilhouette.CrystalCluster:
                Fill(new(0f, -0.43f), new(0.17f, -0.05f), new(0f, 0.36f), new(-0.17f, -0.05f));
                Fill(new(-0.29f, -0.16f), new(-0.13f, 0.06f), new(-0.22f, 0.31f), new(-0.36f, 0.08f));
                Fill(new(0.29f, -0.16f), new(0.36f, 0.08f), new(0.22f, 0.31f), new(0.13f, 0.06f));
                break;
            case PieceSilhouette.Scaffold:
                Line(-0.22f, 0.36f, 0.10f, -0.28f, 0.13f);
                Line(-0.09f, -0.29f, 0.32f, -0.29f, 0.17f);
                Line(-0.31f, 0.36f, 0.16f, 0.36f);
                break;
            case PieceSilhouette.Pennant:
                Line(-0.18f, -0.42f, -0.18f, 0.36f, 0.10f);
                Fill(new(-0.14f, -0.37f), new(0.32f, -0.27f), new(0.23f, -0.04f), new(-0.14f, -0.13f));
                Line(-0.29f, 0.37f, 0.01f, 0.37f);
                break;
            case PieceSilhouette.ChainLinks:
                Loop([new(-0.31f, -0.16f), new(-0.17f, -0.33f), new(0.02f, -0.18f), new(0.04f, 0.14f), new(-0.12f, 0.31f), new(-0.30f, 0.13f)]);
                Loop([new(-0.03f, -0.18f), new(0.14f, -0.32f), new(0.31f, -0.14f), new(0.31f, 0.17f), new(0.14f, 0.31f), new(-0.02f, 0.13f)]);
                break;
            case PieceSilhouette.CrossedSpears:
                Line(-0.29f, 0.34f, 0.25f, -0.29f, 0.09f);
                Line(0.29f, 0.34f, -0.25f, -0.29f, 0.09f);
                Fill(new(0.25f, -0.45f), new(0.35f, -0.21f), new(0.13f, -0.31f));
                Fill(new(-0.25f, -0.45f), new(-0.13f, -0.31f), new(-0.35f, -0.21f));
                break;
            case PieceSilhouette.Stele:
                Fill(new(-0.33f, -0.18f), new(-0.22f, -0.30f), new(0.22f, -0.30f), new(0.33f, -0.18f), new(0.33f, 0.34f), new(-0.33f, 0.34f));
                Line(-0.22f, 0.03f, 0.22f, 0.03f, 0.055f);
                Line(-0.22f, 0.18f, 0.22f, 0.18f, 0.055f);
                break;
        }

        void Loop(Vector2[] points)
        {
            for (int i = 0; i < points.Length; i++)
            {
                Vector2 a = points[i], b = points[(i + 1) % points.Length];
                Line(a.X, a.Y, b.X, b.Y, 0.085f);
            }
        }
    }
}
