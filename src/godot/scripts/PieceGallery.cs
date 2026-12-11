using System;
using System.IO;
using System.Linq;
using Godot;
using Siege.Core.Board;
using Siege.Presentation.Camera;
using Siege.Presentation.Text;

namespace Siege.Godot;

/// <summary>
/// 十种棋子轮廓对照图（more-pieces-relics 段 D，tasks 4.2 / visual-style-baseline「轮廓可辨」「易混对可辨」的人工检查清单用）：
/// <c>--piece-gallery=&lt;PNG 路径&gt;</c> 时不建局，只把十种棋子排成两行、同光照同阵营色拍一张图后退出。
/// </summary>
/// <remarks>
/// 纯渲染：棋子节点取 <see cref="BoardView.BuildPiece"/>（与对局盘面同一份画法，类型 → 轮廓只经 PieceStyleTable），不读任何对局状态、不做规则判断。
/// 三组易混对左右相邻排列（连珠 | 铁链、堡垒 | 界碑、匠人 | 旗手），灰度缩略图由 art/more-pieces/README.md 里的 PIL 命令从本图生成。
/// 光照与环境取对局棋盘的主光 / 补光 / 环境光参数；相机俯角 60°、视场角与对局相机相同。
/// </remarks>
public sealed partial class PieceGallery : Node3D
{
    /// <summary>排列：两行各五枚，易混对相邻；最高的哨兵子放在下行正中，免得画面边缘的透视把交叉长矛拉歪。</summary>
    private static readonly PieceType[][] Rows =
    [
        [PieceType.Line, PieceType.Chain, PieceType.Fortress, PieceType.Boundary, PieceType.Basic],
        [PieceType.Artisan, PieceType.Bannerman, PieceType.Sentry, PieceType.Multiplier, PieceType.Synergy],
    ];

    private const float Spacing = 1.15f;
    private const float RowGap = 1.7f;
    /// <summary>四阵营对照图的排列：十种一行（易混对相邻），四个阵营各一行。</summary>
    private static readonly PieceType[] FactionRow =
    [
        PieceType.Line, PieceType.Chain, PieceType.Fortress, PieceType.Boundary, PieceType.Basic,
        PieceType.Artisan, PieceType.Bannerman, PieceType.Sentry, PieceType.Multiplier, PieceType.Synergy,
    ];

    private const float FactionRowGap = 1.25f;
    private readonly string _path;
    private readonly bool _factions;
    private int _frame;
    private bool _pending;

    /// <param name="path">PNG 输出路径。</param>
    /// <param name="factions">true 时拍四阵营并排（<c>--piece-gallery-factions</c>）：四行 × 十种，不带名称标签。</param>
    public PieceGallery(string path, bool factions = false)
    {
        _path = path;
        _factions = factions;
    }

    /// <inheritdoc/>
    public override void _Ready()
    {
        AddChild(new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-52f, -38f, 0f),
            LightColor = Color.Color8(255, 240, 208),
            LightEnergy = 1.25f,
            ShadowEnabled = true,
            ShadowBlur = 1.6f,
            ShadowOpacity = 0.55f,
        });
        AddChild(new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-20f, 140f, 0f),
            LightColor = Color.Color8(168, 190, 226),
            LightEnergy = 0.35f,
        });
        AddChild(new WorldEnvironment
        {
            Environment = new global::Godot.Environment
            {
                BackgroundMode = global::Godot.Environment.BGMode.Color,
                BackgroundColor = Color.Color8(206, 228, 246),
                AmbientLightSource = global::Godot.Environment.AmbientSource.Color,
                AmbientLightColor = Color.Color8(182, 214, 236),
                AmbientLightEnergy = 0.64f,
                TonemapMode = global::Godot.Environment.ToneMapper.Filmic,
                TonemapWhite = 1.4f,
            },
        });

        // 地面：一块草地色平板，与对局可落子地砖同色。
        AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = _factions ? new Vector2(Spacing * 12f, FactionRowGap * 6f) : new Vector2(Spacing * 6f, RowGap * 2.4f) },
            MaterialOverride = Visuals.Matte(Visuals.TilePlayable),
        });

        if (_factions)
        {
            BuildFactionRows();
            return;
        }

        var owner = new PlayerId(0);
        for (int r = 0; r < Rows.Length; r++)
        {
            float z = (r - 0.5f) * RowGap;
            for (int i = 0; i < Rows[r].Length; i++)
            {
                PieceType type = Rows[r][i];
                float x = (i - 2) * Spacing;
                Node3D piece = BoardView.BuildPiece(new Occupant(owner, type), 100);
                piece.Position = new Vector3(x, 0f, z);
                AddChild(piece);
                AddChild(new Label3D
                {
                    Text = Labels.Piece(type),
                    Position = new Vector3(x, 0.01f, z + 0.55f),
                    RotationDegrees = new Vector3(-90f, 0f, 0f),
                    FontSize = 64,
                    PixelSize = 0.004f,
                    Modulate = Visuals.CoordinateLabel,
                    OutlineModulate = Visuals.CoordinateLabelOutline,
                    OutlineSize = 10,
                });
            }
        }

        // 俯角 60°，与对局相机一致；注视两行中心。
        const float distance = 5.4f;
        var focus = new Vector3(0f, 0.3f, 0.1f);
        float pitch = Mathf.DegToRad(60f);
        AddChild(new Camera3D
        {
            Fov = CameraPose.FovDegrees,
            Position = focus + new Vector3(0f, distance * Mathf.Sin(pitch), distance * Mathf.Cos(pitch)),
            RotationDegrees = new Vector3(-60f, 0f, 0f),
            Current = true,
        });

        GD.Print("[piece-gallery] 十种棋子（两行，易混对相邻）：" + string.Join(" / ", Rows.Select(row => string.Join("、", row.Select(Labels.Piece)))));
    }

    private void BuildFactionRows()
    {
        for (int f = 0; f < 4; f++)
        {
            float z = (f - 1.5f) * FactionRowGap;
            for (int i = 0; i < FactionRow.Length; i++)
            {
                float x = (i - 4.5f) * Spacing;
                Node3D piece = BoardView.BuildPiece(new Occupant(new PlayerId(f), FactionRow[i]), 100);
                piece.Position = new Vector3(x, 0f, z);
                AddChild(piece);
            }
        }

        const float distance = 9.6f;
        var focus = new Vector3(0f, 0.3f, 0.2f);
        float pitch = Mathf.DegToRad(60f);
        AddChild(new Camera3D
        {
            Fov = CameraPose.FovDegrees,
            Position = focus + new Vector3(0f, distance * Mathf.Sin(pitch), distance * Mathf.Cos(pitch)),
            RotationDegrees = new Vector3(-60f, 0f, 0f),
            Current = true,
        });

        GD.Print("[piece-gallery] 四阵营并排（自上而下 红 / 蓝 / 金 / 紫，每行 " + string.Join("、", FactionRow.Select(Labels.Piece)) + "）");
    }

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        if (_pending || ++_frame < 5)
        {
            return;
        }

        _pending = true;
        if (DisplayServer.GetName() == "headless")
        {
            GD.Print("[piece-gallery] 无头模式没有可截取的画面，已跳过截图。");
            GetTree().Quit(0);
            return;
        }

        CaptureWhenDrawn();
    }

    private async void CaptureWhenDrawn()
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        Image image = GetViewport().GetTexture().GetImage();
        Error error = image.SavePng(_path);
        GD.Print($"[piece-gallery] 截图 {_path}：{error}（{image.GetWidth()}×{image.GetHeight()}，第 {_frame} 帧）");
        GetTree().Quit(error == Error.Ok ? 0 : 1);
    }
}

/// <summary>
/// 棋子立绘烘焙入口（<c>--piece-portraits=&lt;目录&gt;</c>，不建局）：用 256×256 透明背景 SubViewport
/// 逐颗拍摄十种棋子高角度英雄特写 PNG，供 UI 卡牌使用。
/// </summary>
public sealed partial class PiecePortraits : Node
{
    private static readonly (PieceType Type, string Key)[] Targets =
    [
        (PieceType.Basic, "basic"),
        (PieceType.Fortress, "fortress"),
        (PieceType.Line, "line"),
        (PieceType.Multiplier, "multiplier"),
        (PieceType.Synergy, "synergy"),
        (PieceType.Artisan, "artisan"),
        (PieceType.Bannerman, "bannerman"),
        (PieceType.Chain, "chain"),
        (PieceType.Sentry, "sentry"),
        (PieceType.Boundary, "boundary"),
    ];

    private const float PitchDeg = 38f;
    private const float YawDeg = 14f;
    private const float FovDeg = 36f;
    private readonly string _dir;
    private SubViewport _viewport = null!;
    private Node3D _stage = null!;
    private int _index;
    private int _waitFrames;
    private bool _running;

    public PiecePortraits(string dir) => _dir = dir;

    public override void _Ready()
    {
        if (DisplayServer.GetName() == "headless")
        {
            GD.Print("[piece-portraits] 无头模式无法渲染 SubViewport，已跳过导出。");
            GetTree().Quit(0);
            return;
        }

        Directory.CreateDirectory(_dir);
        _viewport = new SubViewport
        {
            Size = new Vector2I(256, 256),
            TransparentBg = true,
            OwnWorld3D = true,
            Msaa3D = Viewport.Msaa.Msaa4X,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
        };
        _viewport.AddChild(new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-50f, -36f, 0f),
            LightColor = Color.Color8(255, 241, 208),
            LightEnergy = 1.20f,
            ShadowEnabled = true,
            ShadowBlur = 1.6f,
            ShadowOpacity = 0.45f,
        });
        _viewport.AddChild(new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-20f, 140f, 0f),
            LightColor = Color.Color8(168, 200, 234),
            LightEnergy = 0.40f,
        });
        _viewport.AddChild(new WorldEnvironment
        {
            Environment = new global::Godot.Environment
            {
                AmbientLightSource = global::Godot.Environment.AmbientSource.Color,
                AmbientLightColor = Color.Color8(182, 214, 236),
                AmbientLightEnergy = 0.64f,
                TonemapMode = global::Godot.Environment.ToneMapper.Filmic,
                TonemapWhite = 1.4f,
            },
        });
        _stage = new Node3D { Name = "Stage" };
        _viewport.AddChild(_stage);
        AddChild(_viewport);
        MountNext();
        _running = true;
    }

    public override void _Process(double delta)
    {
        if (!_running || ++_waitFrames < 3)
        {
            return;
        }

        _running = false;
        CaptureCurrent();
    }

    private void MountNext()
    {
        foreach (Node child in _stage.GetChildren())
        {
            _stage.RemoveChild(child);
            child.QueueFree();
        }

        Node3D piece = BoardView.BuildPiece(new Occupant(new PlayerId(0), Targets[_index].Type), 100);
        _stage.AddChild(piece);

        Aabb bounds = MeasureBounds(piece);
        Vector3 center = bounds.GetCenter();
        float pitch = Mathf.DegToRad(PitchDeg);
        float yaw = Mathf.DegToRad(YawDeg);
        Vector3 forward = new(-Mathf.Sin(yaw) * Mathf.Cos(pitch), -Mathf.Sin(pitch), -Mathf.Cos(yaw) * Mathf.Cos(pitch));
        Vector3 camUp = new(0f, Mathf.Cos(pitch), -Mathf.Sin(pitch));
        float halfW = bounds.Size.X * 0.52f;
        float halfH = (Mathf.Abs(camUp.Y) * bounds.Size.Y * 0.5f) + (Mathf.Abs(camUp.Z) * bounds.Size.Z * 0.5f);
        float maxHalf = Mathf.Max(halfW, halfH);
        float distance = Mathf.Max(1.2f, maxHalf / Mathf.Tan(Mathf.DegToRad(FovDeg * 0.5f)) * 1.24f);
        _stage.AddChild(new Camera3D
        {
            Fov = FovDeg,
            Position = center - (forward * distance),
            RotationDegrees = new Vector3(-PitchDeg, YawDeg, 0f),
            Current = true,
        });
        _waitFrames = 0;
    }

    private async void CaptureCurrent()
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        string key = Targets[_index].Key;
        string path = Path.Combine(_dir, $"{key}.png");
        Image image = _viewport.GetTexture().GetImage();
        Error error = image.SavePng(path);
        if (error != Error.Ok)
        {
            GD.PushError($"[piece-portraits] 保存失败 {path}: {error}");
            GetTree().Quit(1);
            return;
        }

        _index++;
        if (_index >= Targets.Length)
        {
            GD.Print($"[piece-portraits] 已导出 {_index}/{Targets.Length} 张棋子立绘 → {_dir}");
            GetTree().Quit(0);
            return;
        }

        MountNext();
        _running = true;
    }

    private static Aabb MeasureBounds(Node3D root)
    {
        bool has = false;
        Aabb total = default;
        void Walk(Node node, Transform3D xform)
        {
            Transform3D cur = node is Node3D s ? xform * s.Transform : xform;
            if (node is MeshInstance3D { Mesh: { } mesh })
            {
                Aabb b = mesh.GetAabb();
                Vector3 min = b.Position;
                Vector3 max = min + b.Size;
                for (int m = 0; m < 8; m++)
                {
                    Vector3 p = cur * new Vector3(
                        (m & 1) == 0 ? min.X : max.X,
                        (m & 2) == 0 ? min.Y : max.Y,
                        (m & 4) == 0 ? min.Z : max.Z);
                    if (!has)
                    {
                        total = new Aabb(p, Vector3.Zero);
                        has = true;
                    }
                    else
                    {
                        total = total.Expand(p);
                    }
                }
            }

            foreach (Node child in node.GetChildren())
            {
                Walk(child, cur);
            }
        }

        Walk(root, Transform3D.Identity);
        return has ? total : new Aabb(new Vector3(-0.35f, 0f, -0.35f), new Vector3(0.7f, 0.8f, 0.7f));
    }
}
