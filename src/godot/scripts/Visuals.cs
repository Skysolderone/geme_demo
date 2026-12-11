using Godot;
using Siege.Presentation.Style;

namespace Siege.Godot;

/// <summary>
/// 视觉常量与材质工厂。颜色、旗帜图案、棋子轮廓的<b>取值</b>全部来自 <see cref="Siege.Presentation.Style"/>，
/// 本类只负责把它们变成 Godot 的 <see cref="Color"/> 与 <see cref="StandardMaterial3D"/>。
/// </summary>
public static class Visuals
{
    /// <summary>棋盘底座色（缝隙露出的颜色，即网格线）。</summary>
    public static readonly Color GridInk = Color.Color8(64, 54, 80);

    /// <summary>浮岛底座与岛缘的淡紫灰石面（map-restyle 段A：参考图的粉彩岩台），比地砖更灰、更紫，与浅色地砖形成内外层次。</summary>
    public static Color IslandRim => TerrainPalette.Current.IslandGround;

    /// <summary>棋盘四边坐标标注的字色。棋盘外是深色背景，深灰字读不出来，取浅色并配深色描边。</summary>
    public static readonly Color CoordinateLabel = ToColor(BoardLabelStyle.CoordinateLabel);

    /// <summary>坐标标注的描边色：压住浅色字在亮地砖上的反差不足。</summary>
    public static readonly Color CoordinateLabelOutline = ToColor(BoardLabelStyle.CoordinateLabelOutline);

    /// <summary>可落子地砖（草地，terrain-model 缺省地表）。map-restyle 段A：参考图的岛面是淡紫灰的浅色石面，草色只靠草丛装饰（段C）读出来。</summary>
    public static Color TilePlayable => TerrainPalette.Current.GrassPatchA;

    /// <summary>
    /// 草地分片之二（map-surface 裁决 3）：淡草绿。三片靠色相分、明度刻意与淡紫石同档（Rec.601 灰度 187 对 184），
    /// 灰度下仍是同一档"可落子"；与土路（158）/ 荒漠（212）/ 岩台（136）各差 ≥ 20 级。
    /// </summary>
    public static Color TilePlayableGreen => TerrainPalette.Current.GrassPatchB;

    /// <summary>草地分片之三（map-surface 裁决 3）：淡泥褐，灰度 187——比土路亮 29 级、比荒漠暗 25 级，不会读成土路或荒漠。</summary>
    public static Color TilePlayableLoam => TerrainPalette.Current.GrassPatchC;

    /// <summary>土路地表：暖褐色，比草地与岩台暗；两侧辅以短轮迹。</summary>
    public static Color TileRoad => TerrainPalette.Current.Road;

    /// <summary>林地地表：深绿，配角落的小树；林地不接收覆盖，靠占据拿。</summary>
    public static Color TileForest => TerrainPalette.Current.Forest;

    /// <summary>
    /// 荒漠地表（terrain-surfaces）：比土路更浅更白的沙色。去色后仍与土路、草地拉开；
    /// 与土路的区分主要靠格角的仙人掌 / 兽骨（段 1 补装饰）。
    /// </summary>
    public static Color TileDesert => TerrainPalette.Current.Desert;

    /// <summary>仙人掌（荒漠装饰）：偏灰的橄榄绿，比林地树冠浅、比沼泽亮；轮廓是竖柱带侧臂，不是锥形树冠。</summary>
    public static readonly Color Cactus = Color.Color8(96, 160, 120);

    /// <summary>兽骨（荒漠装饰）：暖白，贴地横放，灰度下是地砖上最亮的一小块。</summary>
    public static readonly Color Bone = Color.Color8(244, 238, 230);

    /// <summary>沼泽水洼：暗蓝灰的积水斑块，贴地；比深水暗、比浅滩深，读起来是"泥里的水"。</summary>
    public static readonly Color MarshPuddle = Color.Color8(60, 120, 130);

    /// <summary>芦苇（沼泽装饰）：干草黄褐。细长竖条成簇，轮廓与林地锥形树冠、荒漠仙人掌都不同。</summary>
    public static readonly Color Reed = Color.Color8(189, 175, 115);

    /// <summary>岩台的裂纹与碎石：比岩台地砖深一档的冷褐，贴地细线；灰度下是石面上的深色纹理。</summary>
    public static readonly Color CragCrack = Color.Color8(110, 98, 128);

    /// <summary>浅滩的鹅卵石：浅暖灰，比浅滩水色暗一档，灰度下是水面上的一颗颗小斑点。</summary>
    public static readonly Color Pebble = Color.Color8(222, 214, 228);

    /// <summary>浅滩的水纹：近白的细弧线，贴地；深水没有这个纹理，二者靠它与高度一眼分开。</summary>
    public static readonly Color Ripple = Color.Color8(236, 252, 248);

    /// <summary>沼泽地表：暗灰绿色泥面，去色后比林地更暗；形状提示是水洼与芦苇，不用锥形树冠。</summary>
    public static Color TileMarsh => TerrainPalette.Current.Marsh;

    /// <summary>岩台地表：冷灰石面，与障碍岩石靠材质和裂纹区分；形状提示是裂纹与加厚边缘。</summary>
    public static Color TileCrag => TerrainPalette.Current.Crag;

    /// <summary>浅滩地表：亮青水色，与草地拉开灰度；与深水靠高度、水纹和鹅卵石区分。</summary>
    public static Color TileShallows => TerrainPalette.Current.Shallows;

    /// <summary>岩石地表（terrain-bonus 段 B）：灰绿石面，可落子；形状提示是格角的平板岩片与石缝（不再是挡格心的巨石）。</summary>
    public static Color TileRock => TerrainPalette.Current.Rock;

    /// <summary>岩石平板的石缝 / 碎石色。</summary>
    public static Color RockShade => TerrainPalette.Current.RockShade;

    /// <summary>深水：低于地砖的亮青绿水面（map-restyle 段A），不可落子。</summary>
    public static Color DeepWater => TerrainPalette.Current.DeepWater;

    /// <summary>深水的浅色波纹。</summary>
    public static readonly Color WaterRipple = Color.Color8(228, 250, 246);

    /// <summary>预置桥的木板面。</summary>
    public static readonly Color BridgeDeck = Color.Color8(214, 164, 106);

    /// <summary>栅栏与桥墩的深色木料。</summary>
    public static readonly Color Timber = Color.Color8(122, 82, 58);

    /// <summary>h=1 那一层的侧面（缓坡侧面）：土色。</summary>
    public static Color SlopeSide => TerrainPalette.Current.SlopeSide;

    /// <summary>h=2 那一层的侧面（崖壁侧面）：岩灰。Δh=2 的崖壁露出土色 + 岩灰两条色带，Δh=1 的缓坡只露土色一条。</summary>
    public static Color CliffSide => TerrainPalette.Current.CliffSide;

    /// <summary>林地小树的树冠。</summary>
    public static readonly Color TreeCanopy = Color.Color8(72, 168, 138);

    /// <summary>松树丛里点缀的秋色树冠（装饰层）。</summary>
    public static readonly Color PineAutumn = Color.Color8(236, 186, 110);

    /// <summary>断柱遗迹的浅色石材（装饰层）。</summary>
    public static readonly Color RuinStone = Color.Color8(226, 214, 222);

    /// <summary>
    /// 公共棋盘的边框（board-map D10）：不属于任何阵营的浅石色。与四个阵营主色、插旗阶段的出生区提示色（金）、
    /// 锁定后无主出生平台的褪色（冷灰）都拉得开，出生棋盘与公共棋盘一眼可分。
    /// </summary>
    public static readonly Color PublicBoardFrame = ToColor(BoardPlatePalette.PublicFrame);   // board-link-mode D-b：唯一来源在 Presentation 调色板

    /// <summary>未展开的出生棋盘占位的台面边框（board-link-mode D4，低饱和深色；灰度可辨由 Presentation 的 占位轮廓灰度Tests 守住）。</summary>
    public static readonly Color PlaceholderFrame = ToColor(BoardPlatePalette.PlaceholderFrame);

    /// <summary>占位编号文字。</summary>
    public static readonly Color PlaceholderLabel = ToColor(BoardPlatePalette.PlaceholderLabel);

    /// <summary>棋盘台面的格线（board-map D10）：压暗的墨色细线，只画在棋盘清单里的棋盘之内。</summary>
    public static readonly Color BoardGridLine = Color.Color8(72, 62, 88);

    /// <summary>障碍岩石（装饰层）。</summary>
    public static Color TileObstacle => TerrainPalette.Current.Obstacle;

    /// <summary>岩石。</summary>
    public static readonly Color Rock = Color.Color8(176, 168, 190);

    /// <summary>旗帜图案 / 棋子高光：高亮度，保证去色后与阵营主色拉开明度差。</summary>
    public static readonly Color EmblemInk = Color.Color8(255, 242, 205);

    /// <summary>插旗阶段的出生区提示色（尚无归属时统一高亮）。</summary>
    public static readonly Color BirthHint = ToColor(BoardPlatePalette.BirthHint);   // board-link-mode D-b：唯一来源在 Presentation 调色板

    /// <summary>信物预告标记（relic-redesign R11：下一批的落位格，尚不可拾取）。</summary>
    public static readonly Color RelicForecast = Color.Color8(234, 189, 93);

    /// <summary>地图信物 / 持物棋子的信物标记、拾取闪光与"将拾取"徽记。</summary>
    public static readonly Color RelicMark = Color.Color8(111, 224, 202);

    /// <summary>光标。</summary>
    public static readonly Color Cursor = Color.Color8(255, 246, 210);

    /// <summary>领地层四态。</summary>
    public static readonly Color Contested = Color.Color8(238, 187, 81);

    /// <summary>中立。</summary>
    public static readonly Color Neutral = Color.Color8(110, 112, 120);

    /// <summary>气层标记。</summary>
    public static readonly Color Liberty = Color.Color8(112, 196, 232);

    /// <summary>棋串读法里"贴着的空浅滩：不算气"的标记：暗灰小点（配合更小的尺寸），与亮青的气点在明度和大小两条通道上都分得开。</summary>
    public static readonly Color ShallowNoLiberty = Color.Color8(96, 104, 112);

    /// <summary>危险。</summary>
    public static readonly Color Danger = Color.Color8(236, 150, 60);

    /// <summary>紧急。</summary>
    public static readonly Color Urgent = Color.Color8(236, 76, 60);

    /// <summary>新玩法同格冲突的飘字（simul-a D3）：与落子（坐标标注色）、提子（<see cref="Urgent"/>）、信物（<see cref="RelicMark"/>）三种飘字区分开的洋红。</summary>
    public static readonly Color ConflictMark = Color.Color8(255, 120, 196);

    /// <summary>新玩法本机可部署格的半透明铺色（simul-a D5）：只在本机准备中、未提交时铺。</summary>
    public static readonly Color DeployableFill = Color.Color8(150, 236, 255, 72);

    // ---------- 活形（life-shape 3.4）----------

    /// <summary>已活棋串的标记色（翠绿）：只是第二通道，第一通道是悬浮的环形"眼"徽记（<see cref="GroupMarkShape.SolidRingWithEyeBadge"/>）。</summary>
    public static readonly Color Alive = Color.Color8(72, 230, 140);

    /// <summary>禁入格印记的底色（压暗）：配所有者阵营色的叉与方框（<see cref="PlacementMarkStyle.LifeSeal"/>）。</summary>
    public static readonly Color ForbiddenShade = Color.Color8(24, 26, 32);

    // ---------- 改造（artisan-terrain-edit 4.2）----------
    // 三色都不是木料色：候选 / 已选 / 落成都是"标记"，与真设施（<see cref="Timber"/> / <see cref="BridgeDeck"/> 的棕木）一眼分得开。

    /// <summary>可改造目标（候选）：冷青白，配半透明贴地虚线短条。</summary>
    public static readonly Color EditTarget = Color.Color8(150, 230, 240);

    /// <summary>已选中的改造目标：暖亮黄，配立起的实心亮栏 / 实心亮环。</summary>
    public static readonly Color EditChosen = Color.Color8(255, 226, 120);

    /// <summary>改造落成的瞬时反馈：近白高亮，只在演出时长内出现。</summary>
    public static readonly Color EditDone = Color.Color8(255, 250, 220);

    /// <summary><see cref="Rgba"/>（Presentation 的整数色）→ Godot 颜色。</summary>
    public static Color ToColor(Rgba c) => Color.Color8(c.R, c.G, c.B, c.A);

    /// <summary>某阵营主色。</summary>
    public static Color FactionColorOf(Siege.Core.Board.PlayerId player) => ToColor(FactionTable.For(player).Primary);

    /// <summary>哑光材质。</summary>
    public static StandardMaterial3D Matte(Color albedo, float roughness = 0.9f) => new()
    {
        AlbedoColor = albedo,
        Roughness = roughness,
        Metallic = 0f,
    };

    /// <summary>暖深墨描边（v2 重设计 D2）：棋子与地形装饰的反向外壳共用这一暖墨色。</summary>
    public static readonly Color OutlineInk = Color.Color8(36, 26, 28);

    /// <summary>非不透明 ShaderMaterial 的元数据标记：BoardView.Picking 据此排除半透明水波 / 透明褪色材质，不误排不透明着色器棋子与地形。</summary>
    internal const string TransparentMeta = "siege_transparent";

    /// <summary>拾取遮挡判断：不透明的 StandardMaterial3D 或未标透明的 ShaderMaterial 均视作不透明遮挡体。</summary>
    internal static bool IsOpaqueMaterial(Material? material) => material switch
    {
        ShaderMaterial shader => !shader.GetMeta(TransparentMeta, false).AsBool(),
        BaseMaterial3D baseMaterial => baseMaterial.Transparency == BaseMaterial3D.TransparencyEnum.Disabled && baseMaterial.AlbedoColor.A >= 0.999f,
        _ => true,
    };

    private static Shader? _pieceToonShader;
    private static Shader? _pieceTranslucentShader;
    private static Shader? _outlineOpaqueShader;
    private static Shader? _outlineAlphaShader;
    private static Shader? _retroPixelationShader;

    private static Shader PieceToonShader => _pieceToonShader ??= new Shader
    {
        Code = """
            shader_type spatial;
            render_mode cull_back, depth_draw_opaque;
            uniform sampler2D u_tex : source_color, filter_nearest, repeat_enable;
            uniform float u_use_tex = 0.0;
            uniform vec4 u_albedo : source_color = vec4(1.0);
            uniform float u_specular = 0.0;
            uniform float u_rim = 0.14;
            uniform vec4 u_emission : source_color = vec4(0.0);
            uniform float u_emission_energy = 0.0;
            uniform float u_ghost = 0.0;

            void fragment() {
                vec3 tex = u_use_tex > 0.5 ? texture(u_tex, UV).rgb : vec3(1.0);
                vec3 base = clamp(u_albedo.rgb * COLOR.rgb * tex, 0.0, 1.0);
                base = mix(base, vec3(0.953, 0.863, 0.749), 0.14 * u_ghost);
                ALBEDO = base;
                ROUGHNESS = 0.44;
                METALLIC = 0.0;
                EMISSION = (u_emission.rgb * u_emission_energy) + (base * (0.14 * u_ghost));
            }

            void light() {
                float ndl = dot(NORMAL, LIGHT);
                float lit = ndl * ATTENUATION;
                float s1 = smoothstep(0.01, 0.08, lit);
                float s2 = smoothstep(0.40, 0.52, lit);
                float s3 = smoothstep(0.75, 0.85, lit);
                vec3 shade = mix(vec3(0.44, 0.49, 0.64), vec3(0.84, 0.83, 0.82), s1);
                shade = mix(shade, vec3(1.02, 0.99, 0.94), s2);
                shade = mix(shade, vec3(1.12, 1.09, 1.02), s3);
                float rim = pow(1.0 - max(dot(NORMAL, VIEW), 0.0), 3.2) * smoothstep(0.0, 0.35, ndl) * ATTENUATION * u_rim;
                vec3 h = normalize(LIGHT + VIEW);
                float spec = smoothstep(0.84, 0.90, max(dot(NORMAL, h), 0.0)) * ATTENUATION * u_specular;
                DIFFUSE_LIGHT += ALBEDO * shade * LIGHT_COLOR / PI;
                SPECULAR_LIGHT += (spec + rim) * LIGHT_COLOR / PI;
            }
            """,
    };

    private static Shader PieceTranslucentShader => _pieceTranslucentShader ??= new Shader
    {
        Code = """
            shader_type spatial;
            render_mode cull_back, blend_mix, depth_draw_opaque;
            uniform sampler2D u_tex : source_color, filter_nearest, repeat_enable;
            uniform float u_use_tex = 0.0;
            uniform vec4 u_albedo : source_color = vec4(1.0);
            uniform float u_alpha = 1.0;
            uniform float u_specular = 0.0;
            uniform float u_rim = 0.14;

            void fragment() {
                vec3 tex = u_use_tex > 0.5 ? texture(u_tex, UV).rgb : vec3(1.0);
                vec3 base = clamp(u_albedo.rgb * COLOR.rgb * tex, 0.0, 1.0);
                ALBEDO = base;
                ALPHA = u_alpha;
                ROUGHNESS = 0.44;
                METALLIC = 0.0;
                EMISSION = base * 0.42;
            }

            void light() {
                float ndl = dot(NORMAL, LIGHT);
                float lit = ndl * ATTENUATION;
                float s1 = smoothstep(0.01, 0.08, lit);
                float s2 = smoothstep(0.40, 0.52, lit);
                float s3 = smoothstep(0.75, 0.85, lit);
                vec3 shade = mix(vec3(0.44, 0.49, 0.64), vec3(0.84, 0.83, 0.82), s1);
                shade = mix(shade, vec3(1.02, 0.99, 0.94), s2);
                shade = mix(shade, vec3(1.12, 1.09, 1.02), s3);
                float rim = pow(1.0 - max(dot(NORMAL, VIEW), 0.0), 3.2) * smoothstep(0.0, 0.35, ndl) * ATTENUATION * u_rim;
                vec3 h = normalize(LIGHT + VIEW);
                float spec = smoothstep(0.84, 0.90, max(dot(NORMAL, h), 0.0)) * ATTENUATION * u_specular;
                DIFFUSE_LIGHT += ALBEDO * shade * LIGHT_COLOR / PI;
                SPECULAR_LIGHT += (spec + rim) * LIGHT_COLOR / PI;
            }
            """,
    };

    private static Shader OutlineOpaqueShader => _outlineOpaqueShader ??= new Shader
    {
        Code = """
            shader_type spatial;
            render_mode unshaded, cull_front, depth_draw_opaque;
            uniform vec4 u_ink : source_color = vec4(0.141, 0.102, 0.110, 1.0);
            void fragment() {
                ALBEDO = u_ink.rgb;
            }
            """,
    };

    private static Shader OutlineAlphaShader => _outlineAlphaShader ??= new Shader
    {
        Code = """
            shader_type spatial;
            render_mode unshaded, cull_front, blend_mix;
            uniform vec4 u_ink : source_color = vec4(0.141, 0.102, 0.110, 1.0);
            uniform float u_alpha = 0.4;
            void fragment() {
                ALBEDO = u_ink.rgb;
                ALPHA = u_alpha;
            }
            """,
    };

    private static Shader RetroPixelationShader => _retroPixelationShader ??= new Shader
    {
        Code = """
            shader_type canvas_item;
            uniform sampler2D u_screen : hint_screen_texture, filter_nearest;
            uniform int u_mode = 0;

            void fragment() {
                vec2 px_size = SCREEN_PIXEL_SIZE;
                float block = u_mode >= 2 ? 3.0 : (u_mode == 1 ? 2.0 : 1.0);
                vec2 cell = floor(FRAGCOORD.xy / block);
                vec2 sample_uv = (cell * block + 0.5 * block) * px_size;
                vec4 col = texture(u_screen, sample_uv);
                if (u_mode >= 2) {
                    int bx = int(mod(cell.x, 4.0));
                    int by = int(mod(cell.y, 4.0));
                    float bayer[16] = float[](
                        0.0, 8.0, 2.0, 10.0,
                        12.0, 4.0, 14.0, 6.0,
                        3.0, 11.0, 1.0, 9.0,
                        15.0, 7.0, 13.0, 5.0
                    );
                    float levels = 14.0;
                    float d = (bayer[by * 4 + bx] / 16.0 - 0.5) * (0.55 / levels);
                    col.rgb = floor(clamp(col.rgb + d, 0.0, 1.0) * levels + 0.5) / levels;
                }
                COLOR = col;
            }
            """,
    };

    /// <summary>屏幕后处理复古像素化材质（关 / 2×2 轻像素 / 3×3 + Bayer4×4 强复古像素），仅作用于 3D 世界层。</summary>
    public static ShaderMaterial RetroPixelationMaterial()
    {
        var material = new ShaderMaterial { Shader = RetroPixelationShader };
        material.SetShaderParameter("u_mode", 0);
        return material;
    }

    /// <summary>HD-2D 四阶冷暖像素 3D 棋子着色器材质：可选最近邻像素贴图、金属/水晶高光及顶点 AO 乘算。</summary>
    public static ShaderMaterial ToonPiece(
        Color albedo,
        bool specular = false,
        Color? emission = null,
        float emissionEnergy = 0f,
        Texture2D? pixelTexture = null)
    {
        var material = new ShaderMaterial { Shader = PieceToonShader };
        material.SetShaderParameter("u_albedo", albedo);
        material.SetShaderParameter("u_specular", specular ? 0.38f : 0f);
        material.SetShaderParameter("u_rim", 0.14f);
        material.SetShaderParameter("u_emission", emission ?? Colors.Black);
        material.SetShaderParameter("u_emission_energy", emissionEnergy);
        material.SetShaderParameter("u_ghost", 0f);
        material.SetShaderParameter("u_use_tex", pixelTexture is null ? 0f : 1f);
        if (pixelTexture is not null)
        {
            material.SetShaderParameter("u_tex", pixelTexture);
        }

        return material;
    }

    /// <summary>半透明渐变棋子材质（用于结算淡出 / 临时透明演出）。</summary>
    public static ShaderMaterial ToonPieceTranslucent(
        Color albedo,
        float alpha,
        bool specular = false,
        Texture2D? pixelTexture = null)
    {
        var material = new ShaderMaterial { Shader = PieceTranslucentShader };
        material.SetShaderParameter("u_albedo", albedo);
        material.SetShaderParameter("u_alpha", alpha);
        material.SetShaderParameter("u_specular", specular ? 0.38f : 0f);
        material.SetShaderParameter("u_rim", 0.14f);
        material.SetShaderParameter("u_use_tex", pixelTexture is null ? 0f : 1f);
        if (pixelTexture is not null)
        {
            material.SetShaderParameter("u_tex", pixelTexture);
        }

        material.SetMeta(TransparentMeta, true);
        return material;
    }

    /// <summary>棋子卡通描边外壳着色器材质。</summary>
    public static ShaderMaterial OutlinePiece(Color ink, float alpha = 1f)
    {
        bool opaque = alpha >= 0.999f;
        var material = new ShaderMaterial { Shader = opaque ? OutlineOpaqueShader : OutlineAlphaShader };
        material.SetShaderParameter("u_ink", ink);
        if (!opaque)
        {
            material.SetShaderParameter("u_alpha", alpha);
        }

        material.SetMeta(TransparentMeta, true);
        return material;
    }

    private static Shader? _terrainToonShader;
    private static Shader? _terrainUnshadedShader;
    private static Shader? _terrainOutlineShader;

    private static Shader ToonTerrainShader => _terrainToonShader ??= new Shader
    {
        Code = """
            shader_type spatial;
            render_mode cull_back, depth_draw_opaque;
            uniform sampler2D u_tex : source_color, filter_nearest, repeat_enable;
            uniform float u_use_tex = 0.0;
            uniform vec4 u_albedo : source_color = vec4(1.0);
            uniform float u_specular = 0.0;
            uniform float u_rim = 0.12;
            uniform vec4 u_emission : source_color = vec4(0.0);
            uniform float u_emission_energy = 0.0;
            uniform float u_wind = 0.014;

            void vertex() {
                float w = COLOR.a * u_wind;
                if (w > 0.0001) {
                    vec3 inst = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
                    float phase = TIME * 1.85 + inst.x * 0.9 + inst.z * 1.15;
                    VERTEX.x += sin(phase) * w;
                    VERTEX.z += cos(phase * 0.83 + 1.1) * w * 0.65;
                }
            }

            void fragment() {
                vec3 tex = u_use_tex > 0.5 ? texture(u_tex, UV).rgb : vec3(1.0);
                vec3 base = clamp(u_albedo.rgb * COLOR.rgb * tex, 0.0, 1.0);
                ALBEDO = base;
                ROUGHNESS = 0.44;
                METALLIC = 0.0;
                EMISSION = u_emission.rgb * u_emission_energy;
            }

            void light() {
                float ndl = dot(NORMAL, LIGHT);
                float lit = ndl * ATTENUATION;
                float s1 = smoothstep(0.01, 0.08, lit);
                float s2 = smoothstep(0.40, 0.52, lit);
                float s3 = smoothstep(0.75, 0.85, lit);
                vec3 shade = mix(vec3(0.44, 0.49, 0.64), vec3(0.84, 0.83, 0.82), s1);
                shade = mix(shade, vec3(1.02, 0.99, 0.94), s2);
                shade = mix(shade, vec3(1.12, 1.09, 1.02), s3);
                float rim = pow(1.0 - max(dot(NORMAL, VIEW), 0.0), 3.2) * smoothstep(0.0, 0.35, ndl) * ATTENUATION * u_rim;
                vec3 h = normalize(LIGHT + VIEW);
                float spec = smoothstep(0.84, 0.90, max(dot(NORMAL, h), 0.0)) * ATTENUATION * u_specular;
                DIFFUSE_LIGHT += ALBEDO * shade * LIGHT_COLOR / PI;
                SPECULAR_LIGHT += (spec + rim) * LIGHT_COLOR / PI;
            }
            """,
    };

    private static Shader UnshadedTerrainShader => _terrainUnshadedShader ??= new Shader
    {
        Code = """
            shader_type spatial;
            render_mode unshaded, cull_back, depth_draw_opaque;
            uniform vec4 u_albedo : source_color = vec4(1.0);
            uniform float u_wind = 0.014;

            void vertex() {
                float w = COLOR.a * u_wind;
                if (w > 0.0001) {
                    vec3 inst = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
                    float phase = TIME * 1.85 + inst.x * 0.9 + inst.z * 1.15;
                    VERTEX.x += sin(phase) * w;
                    VERTEX.z += cos(phase * 0.83 + 1.1) * w * 0.65;
                }
            }

            void fragment() {
                ALBEDO = u_albedo.rgb;
            }
            """,
    };

    private static Shader OutlineTerrainShader => _terrainOutlineShader ??= new Shader
    {
        Code = """
            shader_type spatial;
            render_mode unshaded, cull_front, depth_draw_opaque;
            uniform vec4 u_ink : source_color = vec4(0.141, 0.102, 0.110, 1.0);
            uniform float u_wind = 0.014;

            void vertex() {
                float w = COLOR.a * u_wind;
                if (w > 0.0001) {
                    vec3 inst = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
                    float phase = TIME * 1.85 + inst.x * 0.9 + inst.z * 1.15;
                    VERTEX.x += sin(phase) * w;
                    VERTEX.z += cos(phase * 0.83 + 1.1) * w * 0.65;
                }
            }

            void fragment() {
                ALBEDO = u_ink.rgb;
            }
            """,
    };

    /// <summary>HD-2D 像素 3D 地形装饰着色器材质：可选最近邻像素贴图、四阶暖冷漫反射、晶体/水/金高光，消费顶点色 RGB（AO）与 Alpha（微风权重）。</summary>
    public static ShaderMaterial ToonTerrain(Color albedo, bool specular = false, Color? emission = null, float emissionEnergy = 0f, Texture2D? pixelTexture = null)
    {
        var material = new ShaderMaterial { Shader = ToonTerrainShader };
        material.SetShaderParameter("u_albedo", albedo);
        material.SetShaderParameter("u_specular", specular ? 0.38f : 0f);
        material.SetShaderParameter("u_rim", 0.12f);
        material.SetShaderParameter("u_emission", emission ?? Colors.Black);
        material.SetShaderParameter("u_emission_energy", emissionEnergy);
        material.SetShaderParameter("u_wind", 0.014f);
        material.SetShaderParameter("u_use_tex", pixelTexture is null ? 0f : 1f);
        if (pixelTexture is not null)
        {
            material.SetShaderParameter("u_tex", pixelTexture);
        }

        return material;
    }

    /// <summary>地形装饰无光照着色器材质（火焰/发光内芯用，与实体及描边共用风动公式）。</summary>
    public static ShaderMaterial UnshadedTerrain(Color albedo)
    {
        var material = new ShaderMaterial { Shader = UnshadedTerrainShader };
        material.SetShaderParameter("u_albedo", albedo);
        material.SetShaderParameter("u_wind", 0.014f);
        return material;
    }

    /// <summary>地形装饰卡通描边外壳材质（共用风动公式并标记透明元数据以跳过拾取遮挡）。</summary>
    public static ShaderMaterial OutlineTerrain(Color ink)
    {
        var material = new ShaderMaterial { Shader = OutlineTerrainShader };
        material.SetShaderParameter("u_ink", ink);
        material.SetShaderParameter("u_wind", 0.014f);
        material.SetMeta(TransparentMeta, true);
        return material;
    }

    /// <summary>同步设置材质主色：兼容信息层降饱和与衬底切换的 <see cref="ShaderMaterial"/> 与 <see cref="BaseMaterial3D"/>。</summary>
    public static void SetAlbedo(Material material, Color color)
    {
        if (material is ShaderMaterial shader)
        {
            shader.SetShaderParameter("u_albedo", color);
        }
        else if (material is BaseMaterial3D baseMaterial)
        {
            baseMaterial.AlbedoColor = color;
        }
    }

    private static Shader? _surfaceToonShader;
    private static Shader? _cliffToonShader;
    private static Shader? _cliffToonDoubleShader;
    private static Shader? _waterToonShader;

    private static Shader ToonSurfaceShader => _surfaceToonShader ??= new Shader
    {
        Code = """
            shader_type spatial;
            render_mode cull_back, depth_draw_opaque;
            uniform sampler2D u_tex : source_color, filter_nearest, repeat_enable;
            uniform float u_use_tex = 0.0;
            uniform float u_tex_scale = 1.0;
            uniform vec4 u_albedo : source_color = vec4(1.0);
            uniform float u_brush = 0.042;
            varying vec3 v_world;

            float hash21(vec2 p) {
                p = fract(p * vec2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return fract(p.x * p.y);
            }

            float vnoise(vec2 p) {
                vec2 i = floor(p);
                vec2 f = fract(p);
                vec2 u = f * f * (3.0 - 2.0 * f);
                float a = hash21(i);
                float b = hash21(i + vec2(1.0, 0.0));
                float c = hash21(i + vec2(0.0, 1.0));
                float d = hash21(i + vec2(1.0, 1.0));
                return mix(mix(a, b, u.x), mix(c, d, u.x), u.y);
            }

            void vertex() {
                v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
            }

            void fragment() {
                if (u_use_tex > 0.5) {
                    vec3 tex = texture(u_tex, fract(v_world.xz * u_tex_scale)).rgb;
                    ALBEDO = clamp(tex * u_albedo.rgb * COLOR.rgb, 0.0, 1.0);
                } else {
                    float n1 = vnoise(v_world.xz * 0.65);
                    float n2 = vnoise(vec2(v_world.x * 2.1 + v_world.z * 0.9, v_world.z * 3.4 - v_world.x * 1.1) + n1 * 0.8);
                    float n3 = vnoise(v_world.xz * 6.5);
                    float brush = (n1 * 0.50 + n2 * 0.35 + n3 * 0.15 - 0.5) * 2.0;
                    vec3 warm_shift = vec3(
                        1.0 + brush * u_brush,
                        1.0 + brush * u_brush * 0.92,
                        1.0 + brush * u_brush * 0.68
                    );
                    ALBEDO = clamp(u_albedo.rgb * COLOR.rgb * warm_shift, 0.0, 1.0);
                }
                ROUGHNESS = 0.48;
                METALLIC = 0.0;
            }

            void light() {
                float ndl = dot(NORMAL, LIGHT);
                float lit = ndl * ATTENUATION;
                float s1 = smoothstep(0.01, 0.08, lit);
                float s2 = smoothstep(0.40, 0.52, lit);
                float s3 = smoothstep(0.75, 0.85, lit);
                vec3 shade = mix(vec3(0.44, 0.49, 0.64), vec3(0.84, 0.83, 0.82), s1);
                shade = mix(shade, vec3(1.02, 0.99, 0.94), s2);
                shade = mix(shade, vec3(1.12, 1.09, 1.02), s3);
                DIFFUSE_LIGHT += ALBEDO * shade * LIGHT_COLOR / PI;
            }
            """,
    };

    private static Shader BuildCliffShader(bool doubleSided) => new()
    {
        Code = $$"""
            shader_type spatial;
            render_mode {{(doubleSided ? "cull_disabled" : "cull_back")}}, depth_draw_opaque;
            uniform sampler2D u_tex : source_color, filter_nearest, repeat_enable;
            uniform float u_use_tex = 0.0;
            uniform float u_band_h = 0.0;
            uniform vec4 u_albedo : source_color = vec4(1.0);
            varying vec3 v_world;
            varying vec3 v_wnorm;
            varying vec3 v_local;

            float hash21(vec2 p) {
                p = fract(p * vec2(127.1, 311.7));
                p += dot(p, p + 34.17);
                return fract(p.x * p.y);
            }

            float vnoise(vec2 p) {
                vec2 i = floor(p);
                vec2 f = fract(p);
                vec2 u = f * f * (3.0 - 2.0 * f);
                float a = hash21(i);
                float b = hash21(i + vec2(1.0, 0.0));
                float c = hash21(i + vec2(0.0, 1.0));
                float d = hash21(i + vec2(1.0, 1.0));
                return mix(mix(a, b, u.x), mix(c, d, u.x), u.y);
            }

            void vertex() {
                v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                v_wnorm = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
                v_local = VERTEX;
            }

            void fragment() {
                float hcoord = abs(v_wnorm.x) > abs(v_wnorm.z) ? v_world.z : v_world.x;
                if (u_use_tex > 0.5) {
                    vec2 uv = u_band_h > 0.01
                        ? vec2(fract(hcoord), clamp(-v_local.y / u_band_h, 0.0, 0.999))
                        : fract(vec2(hcoord, -v_world.y) * 0.75);
                    vec3 tex = texture(u_tex, uv).rgb;
                    ALBEDO = clamp(tex * u_albedo.rgb * COLOR.rgb, 0.0, 1.0);
                } else {
                    float steep = 1.0 - smoothstep(0.55, 0.80, abs(v_wnorm.y));
                    float top_ledge = smoothstep(0.55, 0.82, v_wnorm.y);
                    float n_strata = vnoise(v_world.xz * 0.85);
                    float strata = sin(v_world.y * 9.5 + n_strata * 2.6);
                    float cleft_noise = vnoise(vec2(hcoord * 2.8, v_world.y * 1.1));
                    float cleft = smoothstep(0.74, 0.88, cleft_noise) * -0.08 + smoothstep(0.18, 0.32, cleft_noise) * 0.05;
                    float cliff_mod = (strata * 0.045 + cleft) * steep + top_ledge * 0.04;
                    vec3 mod_tint = vec3(1.0 + cliff_mod, 1.0 + cliff_mod * 0.96, 1.0 + cliff_mod * 0.88);
                    ALBEDO = clamp(u_albedo.rgb * COLOR.rgb * mod_tint, 0.0, 1.0);
                }
                ROUGHNESS = 0.44;
                METALLIC = 0.0;
            }

            void light() {
                float ndl = dot(NORMAL, LIGHT);
                float lit = ndl * ATTENUATION;
                float s1 = smoothstep(0.01, 0.08, lit);
                float s2 = smoothstep(0.40, 0.52, lit);
                float s3 = smoothstep(0.75, 0.85, lit);
                vec3 shade = mix(vec3(0.44, 0.49, 0.64), vec3(0.84, 0.83, 0.82), s1);
                shade = mix(shade, vec3(1.02, 0.99, 0.94), s2);
                shade = mix(shade, vec3(1.12, 1.09, 1.02), s3);
                float rim = pow(1.0 - max(dot(NORMAL, VIEW), 0.0), 3.4) * smoothstep(0.0, 0.35, ndl) * ATTENUATION * 0.08;
                DIFFUSE_LIGHT += ALBEDO * shade * LIGHT_COLOR / PI;
                SPECULAR_LIGHT += rim * LIGHT_COLOR / PI;
            }
            """,
    };

    private static Shader ToonCliffShader => _cliffToonShader ??= BuildCliffShader(doubleSided: false);
    private static Shader ToonCliffDoubleSidedShader => _cliffToonDoubleShader ??= BuildCliffShader(doubleSided: true);

    private static Shader ToonWaterShader => _waterToonShader ??= new Shader
    {
        Code = """
            shader_type spatial;
            render_mode cull_back, depth_draw_opaque;
            uniform sampler2D u_tex : source_color, filter_nearest, repeat_enable;
            uniform float u_use_tex = 0.0;
            uniform vec4 u_albedo : source_color = vec4(0.125, 0.522, 0.780, 1.0);
            varying vec3 v_world;

            void vertex() {
                v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
            }

            void fragment() {
                if (u_use_tex > 0.5) {
                    float step_t = floor(TIME * 3.0) * 0.0625;
                    vec2 uv = fract(v_world.xz + vec2(step_t, step_t * 0.5));
                    ALBEDO = clamp(texture(u_tex, uv).rgb * u_albedo.rgb, 0.0, 1.0);
                } else {
                    float t = TIME * 0.45;
                    float w1 = sin(v_world.x * 1.45 + v_world.z * 0.95 + t);
                    float w2 = cos(v_world.z * 1.85 - v_world.x * 1.15 - t * 0.8);
                    float wave = (w1 + w2) * 0.5;
                    vec3 turquoise = u_albedo.rgb + vec3(-0.03, 0.08, 0.06);
                    vec3 deep_cerulean = u_albedo.rgb * vec3(0.86, 0.92, 1.05);
                    ALBEDO = clamp(mix(deep_cerulean, turquoise, 0.5 + wave * 0.42), 0.0, 1.0);
                }
                ROUGHNESS = 0.24;
                METALLIC = 0.0;
            }

            void light() {
                float ndl = dot(NORMAL, LIGHT);
                float lit = ndl * ATTENUATION;
                float s1 = smoothstep(0.02, 0.12, lit);
                vec3 shade = mix(vec3(0.50, 0.58, 0.74), vec3(1.00, 1.02, 1.02), s1);
                vec3 h = normalize(LIGHT + VIEW);
                float spec = step(0.88, max(dot(NORMAL, h), 0.0)) * ATTENUATION * 0.30;
                DIFFUSE_LIGHT += ALBEDO * shade * LIGHT_COLOR / PI;
                SPECULAR_LIGHT += spec * LIGHT_COLOR / PI;
            }
            """,
    };

    /// <summary>地面/地砖/台框专用着色器（支持最近邻像素贴图；无贴图时走暖冷笔触 + HD-2D 四阶漫反射）。</summary>
    public static ShaderMaterial ToonSurface(Color albedo, float brushStrength = 0.042f, Texture2D? pixelTexture = null, float texScale = 1f)
    {
        var material = new ShaderMaterial { Shader = ToonSurfaceShader };
        material.SetShaderParameter("u_albedo", albedo);
        material.SetShaderParameter("u_brush", brushStrength);
        material.SetShaderParameter("u_tex_scale", texScale);
        material.SetShaderParameter("u_use_tex", pixelTexture is null ? 0f : 1f);
        if (pixelTexture is not null)
        {
            material.SetShaderParameter("u_tex", pixelTexture);
        }

        return material;
    }

    /// <summary>缓坡/崖壁/浮岛岩层专用层理着色器（支持最近邻像素贴图与层带顶沿对齐；无贴图时走程序岩层）。</summary>
    public static ShaderMaterial ToonCliff(Color albedo, bool doubleSided = false, Texture2D? pixelTexture = null, float bandHeight = 0f)
    {
        var material = new ShaderMaterial { Shader = doubleSided ? ToonCliffDoubleSidedShader : ToonCliffShader };
        material.SetShaderParameter("u_albedo", albedo);
        material.SetShaderParameter("u_band_h", bandHeight);
        material.SetShaderParameter("u_use_tex", pixelTexture is null ? 0f : 1f);
        if (pixelTexture is not null)
        {
            material.SetShaderParameter("u_tex", pixelTexture);
        }

        return material;
    }

    /// <summary>深水体像素 3D 水色着色器（离散像素波纹漂移 + HD-2D 闪光高光）。</summary>
    public static ShaderMaterial ToonWater(Color albedo, Texture2D? pixelTexture = null)
    {
        Texture2D? tex = pixelTexture ?? PixelTextures.Get("tile_water");
        var material = new ShaderMaterial { Shader = ToonWaterShader };
        material.SetShaderParameter("u_albedo", albedo);
        material.SetShaderParameter("u_use_tex", tex is null ? 0f : 1f);
        if (tex is not null)
        {
            material.SetShaderParameter("u_tex", tex);
        }

        return material;
    }

    /// <summary>
    /// 卡通分阶材质（chibi-pieces 起的单位风格，chibi-world 段 ① 起地形装饰共用）：<c>DiffuseMode = Toon</c>、粗糙度 0.22、无金属；
    /// <paramref name="specular"/> 为真时开卡通高光（钢甲 / 晶体 / 水面），否则关高光。阵营相关的取色、顶点色与自发光由调用方再加。
    /// </summary>
    public static StandardMaterial3D Toon(Color albedo, bool specular = false) => new()
    {
        AlbedoColor = albedo,
        Roughness = 0.22f,
        Metallic = 0f,
        DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Toon,
        SpecularMode = specular ? BaseMaterial3D.SpecularModeEnum.Toon : BaseMaterial3D.SpecularModeEnum.Disabled,
    };

    /// <summary>
    /// 地块用卡通分阶材质（chibi-world 段 ②）：<see cref="Toon"/> 再打开顶点色——地块网格的顶点色是亮度系数（色带、岩缝、倒角），卡通分阶叠在色带上。
    /// </summary>
    public static StandardMaterial3D ToonVertex(Color albedo)
    {
        StandardMaterial3D material = Toon(albedo);
        material.VertexColorUseAsAlbedo = true;
        return material;
    }

    /// <summary>
    /// 卡通描边材质：配反向外壳网格（本体沿法线外推）用——只画背面（<c>CullMode = Front</c>）、不受光、纯墨色。
    /// 节点名约定 <c>Outline</c>（<see cref="PieceModels.IsOutline"/>，拾取跳过）；调用方另设 <c>CastShadow = Off</c>。
    /// </summary>
    public static StandardMaterial3D Outline(Color ink) => new()
    {
        AlbedoColor = ink,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        CullMode = BaseMaterial3D.CullModeEnum.Front,
    };

    /// <summary>自发光材质（用于标记与高亮，保证在任何光照下都读得出来）。</summary>
    public static StandardMaterial3D Glow(Color albedo, float energy, bool translucent)
    {
        var material = new StandardMaterial3D
        {
            AlbedoColor = albedo,
            Roughness = 0.6f,
            EmissionEnabled = true,
            Emission = albedo,
            EmissionEnergyMultiplier = energy,
        };
        if (translucent)
        {
            material.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
        }

        return material;
    }

    private static ShaderMaterial? _waterFlow;
    private static ShaderMaterial? _waterfall;

    /// <summary>
    /// 水面流动（纯装饰）：一张贴在水面上的透明层，按<b>世界坐标</b>画两组漂移的浅色波纹与细碎闪光——相邻水格的纹路自然接上，
    /// 整条河读作一体在流。全图水格共用这一份材质；打开信息层时由 <c>dim</c> 压淡（与装饰对比同步）。不参与拾取、不投影。
    /// </summary>
    public static ShaderMaterial WaterFlow => _waterFlow ??= CreateWaterFlow();

    private static ShaderMaterial CreateWaterFlow()
    {
        var material = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;
                    uniform vec4 foam : source_color = vec4(0.88, 0.99, 0.98, 0.72);
                    uniform float speed = 0.55;
                    uniform float dim = 1.0;
                    varying vec3 world;
                    void vertex() { world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
                    void fragment() {
                        float t = TIME * speed;
                        float a = sin(world.x * 2.9 + sin(world.z * 1.6 + t * 0.8) * 1.35 + t);
                        float b = sin(world.z * 3.9 - t * 1.4 + sin(world.x * 2.1 + t * 0.5) * 1.15);
                        float c = sin((world.x + world.z) * 6.4 + t * 2.1) * sin((world.x - world.z) * 4.6 - t * 1.2);
                        float ribbonA = smoothstep(0.84, 0.90, a * 0.5 + 0.5);
                        float ribbonB = 0.78 * smoothstep(0.86, 0.92, b * 0.5 + 0.5);
                        float core = 0.45 * smoothstep(0.95, 0.98, max(a, b) * 0.5 + 0.5);
                        float glint = 0.42 * smoothstep(0.76, 0.96, c);
                        float shimmer = 0.10 * (0.5 + 0.5 * sin(world.x * 1.1 + world.z * 1.3 + t * 0.7));
                        ALBEDO = mix(vec3(0.56, 0.92, 0.95), vec3(0.99, 1.00, 0.98), clamp(ribbonA + core + glint, 0.0, 1.0));
                        ALPHA = clamp(ribbonA + ribbonB + glint + shimmer, 0.0, 1.0) * foam.a * dim;
                    }
                    """,
            },
        };
        material.SetMeta(TransparentMeta, true);
        return material;
    }

    /// <summary>瀑布水帘（纯装饰）：顶部白沫浪冠 + 沿世界 Y 向下滚动的手绘水花条纹，全图共用一份材质。</summary>
    public static ShaderMaterial Waterfall => _waterfall ??= CreateWaterfall();

    private static ShaderMaterial CreateWaterfall()
    {
        var material = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode unshaded, blend_mix, cull_disabled, shadows_disabled;
                    uniform vec4 water : source_color = vec4(0.25, 0.67, 0.93, 0.92);
                    uniform float speed = 3.2;
                    varying vec3 world;
                    void vertex() { world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
                    void fragment() {
                        float across = world.x * 8.5 + world.z * 8.5;
                        float fall = sin(world.y * 2.4 + TIME * speed + sin(across) * 2.2);
                        float sub = sin(world.y * 5.2 + TIME * speed * 1.3 + across * 0.6);
                        float streak = smoothstep(0.48, 0.86, fall * 0.5 + 0.5) + 0.35 * smoothstep(0.68, 0.92, sub * 0.5 + 0.5);
                        float crest_foam = smoothstep(-0.75, -0.05, world.y) * (0.55 + 0.45 * sin(across * 1.4 - TIME * 1.8));
                        float fade = clamp((world.y + 9.4) / 2.8, 0.0, 1.0);
                        vec3 top_col = mix(water.rgb, vec3(0.96, 0.99, 1.0), clamp(crest_foam * 0.85, 0.0, 1.0));
                        ALBEDO = mix(top_col, vec3(0.98, 1.0, 0.99), clamp(streak * 0.72, 0.0, 1.0));
                        ALPHA = water.a * fade;
                    }
                    """,
            },
        };
        material.SetMeta(TransparentMeta, true);
        return material;
    }

    /// <summary>无光照的扁平材质：贴在地砖上的标记用，避免被光照吃掉判读性。</summary>
    public static StandardMaterial3D Flat(Color albedo)
    {
        var material = new StandardMaterial3D
        {
            AlbedoColor = albedo,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        if (albedo.A < 1f)
        {
            material.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
        }

        return material;
    }

    /// <summary>按百分比（100 = 原样）把颜色拉向中性灰，用于信息层的装饰对比 / 棋子弱化处理。</summary>
    public static Color Damp(Color color, int percent)
    {
        float t = 1f - (Mathf.Clamp(percent, 0, 100) / 100f);
        var grey = new Color(0.34f, 0.34f, 0.36f, color.A);
        return color.Lerp(grey, t);
    }
}
