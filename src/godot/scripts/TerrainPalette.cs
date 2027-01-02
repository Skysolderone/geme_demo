using System;
using System.Collections.Generic;
using Godot;
using Siege.Core.Board.Maps;

namespace Siege.Godot;

/// <summary>
/// 地块 + 浮岛色板（chibi-world 段 ②，裁决 5：放弃粉彩，统一为单位那套饱和配色）。七种地表、侧面、河岸、浮岛岩色、云、瀑布的颜色集中在这一张表，
/// 段 ② 负责人看图选定 A（2026-11-21）；调试参数 <c>--palette=A</c> 保留，套名不认识即报错。
/// </summary>
/// <remarks>
/// <para>七种地表底色按 Rec.601 灰度排成七档（沼泽 68 / 林地 86 / 岩台 97 / 土路 121 / 草地 155 / 浅滩 181 / 荒漠 212；亮端档距放宽，抵消卡通分阶顶面全亮与色调映射在亮端的压缩），去色后两两可分；
/// 草地三片（<see cref="GrassPatchA"/> 等）只差色相、灰度同档（map-surface 裁决 3 的口径不变）。
/// 段 ② 裁决 5：土路、岩台、草地第 1 / 2 片避开金、紫、蓝三方的色相，四阵营独占着色叠在任一地表上，色块中心前后 RGB 距离都 ≥ 45（实测最小 46.6，金方叠土路）。</para>
/// <para>取值只在这里；<see cref="Visuals"/> 的地表色、<see cref="TerrainParts"/> 的地块内置材质、<see cref="BoardView"/> 的浮岛材质都读 <see cref="Current"/>。
/// 须在建局前（GameRoot 解析命令行时）定下；之后不再切换。</para>
/// </remarks>
public sealed record TerrainPalette
{
    /// <summary>套名（现只有 A）。</summary>
    public required string Name { get; init; }

    /// <summary>一句话设计意图（启动日志与 README 用）。</summary>
    public required string Intent { get; init; }

    /// <summary>草地第 0 片（岛面主色，原"淡紫石"那一片）。</summary>
    public required Color GrassPatchA { get; init; }

    /// <summary>草地第 1 片（原"淡草绿"）：与第 0 片同灰度、色相偏黄。</summary>
    public required Color GrassPatchB { get; init; }

    /// <summary>草地第 2 片（原"淡泥褐"）：与第 0 片同灰度、色相再偏土。</summary>
    public required Color GrassPatchC { get; init; }

    /// <summary>土路。</summary>
    public required Color Road { get; init; }

    /// <summary>林地。</summary>
    public required Color Forest { get; init; }

    /// <summary>荒漠。</summary>
    public required Color Desert { get; init; }

    /// <summary>沼泽。</summary>
    public required Color Marsh { get; init; }

    /// <summary>岩台。</summary>
    public required Color Crag { get; init; }

    /// <summary>浅滩。</summary>
    public required Color Shallows { get; init; }

    /// <summary>
    /// 岩石（terrain-bonus 段 B 裁决 5：可落子的岩石地表，地砖底色 + 平板岩片 glb 的石面槽都取它）。四阵营独占着色叠上去前后的渲染距离须 ≥ 45；
    /// 追加裁决 Q2：渲染灰度与相邻地表（土路、草地三片、沼泽，及 h=2 提亮后的同档地表）差 ≥ 17——取暗色玄武岩，排在灰度最暗一档（沼泽之下）。
    /// 实测见色块图 art/terrain-bonus-b/palette-rock.png：灰度 68.3（h=2 119.7），色差最小 109.0（h=2 73.2）。
    /// </summary>
    public required Color Rock { get; init; }

    /// <summary>岩石平板的深色石缝 / 碎石（比 <see cref="Rock"/> 深一档）。</summary>
    public required Color RockShade { get; init; }

    /// <summary>深水水体。</summary>
    public required Color DeepWater { get; init; }

    /// <summary>障碍格 / 场景格的地面。</summary>
    public required Color Obstacle { get; init; }

    /// <summary>h=1 缓坡侧面（土）。</summary>
    public required Color SlopeSide { get; init; }

    /// <summary>h=2 崖壁侧面（岩）。</summary>
    public required Color CliffSide { get; init; }

    /// <summary>高台面砖的提亮色：h=1 面砖向它拉 <see cref="HighWashLow"/>，h=2 拉 <see cref="HighWashHigh"/>（改前是向淡紫白拉 30%）。</summary>
    public required Color HighWash { get; init; }

    /// <summary>h=1 面砖向 <see cref="HighWash"/> 拉的比例。</summary>
    public float HighWashLow { get; init; } = 0.07f;

    /// <summary>h=2 面砖向 <see cref="HighWash"/> 拉的比例。</summary>
    public float HighWashHigh { get; init; } = 0.16f;

    /// <summary>河岸泡沫带。</summary>
    public required Color BankFoam { get; init; }

    /// <summary>底座外圈石沿（大图已撤，小图档保留）。</summary>
    public required Color RimStone { get; init; }

    /// <summary>浮岛岛面（压在地砖之下，只在岛缘露一线）。</summary>
    public required Color IslandGround { get; init; }

    /// <summary>浮岛阶梯断崖（顶点色色带乘在它上面）。</summary>
    public required Color IslandCliff { get; init; }

    /// <summary>浮岛根须。</summary>
    public required Color IslandRoot { get; init; }

    /// <summary>浮岛三档岩色：0 土层、1 岩层、2 深岩（垂岩 0 档用深岩、其余用岩层）。</summary>
    public required Color[] IslandTiers { get; init; }

    /// <summary>云团（α 即不透明度）。</summary>
    public required Color Cloud { get; init; }

    /// <summary>瀑布水帘主色（着色器 <c>water</c>，α 即不透明度）。</summary>
    public required Color Waterfall { get; init; }

    /// <summary>
    /// 装饰槽颜色的覆盖（段 ① 裁决 2：与该套色板明显打架时一并微调，只改常量、不重新生成 glb）：键为槽名（Stone / Shade …），只覆盖按槽取的缺省色，
    /// 种类专属色（砂岩、松针等）不动。空表即装饰与段 ① 定稿一致。
    /// </summary>
    public IReadOnlyDictionary<string, Color> ChibiSlots { get; init; } = new Dictionary<string, Color>();

    /// <summary>A：晴空绘本卡通——柔暖柔和又不失阵营辨识度，与羊皮纸界面、手绘海图及 Q 版雕塑单位和谐统一。</summary>
    public static readonly TerrainPalette A = new()
    {
        Name = "A",
        Intent = "晴空绘本卡通：草绿、暖赭土路、苔青林地、明沙荒漠、暖石板灰岩与蔚蓝柔水，与羊皮纸界面及手绘海图风格一致",
        GrassPatchA = Color.Color8(136, 184, 102),
        GrassPatchB = Color.Color8(126, 184, 118),
        GrassPatchC = Color.Color8(148, 180, 106),
        Road = Color.Color8(186, 146, 104),
        Forest = Color.Color8(78, 134, 82),
        Desert = Color.Color8(236, 208, 138),
        Marsh = Color.Color8(76, 108, 96),
        Crag = Color.Color8(136, 128, 120),
        Shallows = Color.Color8(126, 198, 206),
        Rock = Color.Color8(72, 68, 76),
        RockShade = Color.Color8(46, 42, 50),
        DeepWater = Color.Color8(66, 152, 198),
        Obstacle = Color.Color8(128, 130, 142),
        SlopeSide = Color.Color8(182, 128, 84),
        CliffSide = Color.Color8(124, 132, 152),
        HighWash = Color.Color8(255, 250, 232),
        BankFoam = Color.Color8(236, 250, 255),
        RimStone = Color.Color8(200, 186, 170),
        IslandGround = Color.Color8(172, 122, 82),
        IslandCliff = Color.Color8(162, 114, 78),
        IslandRoot = Color.Color8(116, 78, 54),
        IslandTiers = [Color.Color8(162, 114, 78), Color.Color8(122, 118, 138), Color.Color8(84, 78, 98)],
        Cloud = new Color(1f, 1f, 1f, 0.9f),
        Waterfall = new Color(0.25f, 0.67f, 0.93f, 0.92f),
    };

    /// <summary>中央圣域主题色板：与现有定稿色板 <see cref="A"/> 完全一致。</summary>
    public static readonly TerrainPalette CentralSanctuary = A;

    /// <summary>
    /// 双河夹洲主题色板（uiux-redesign-v3，以 <see cref="A"/> 为基底派生）：
    /// 草地偏青碧、深水更亮蓝、沼泽偏青、岛崖偏湿岩青灰；避开金/紫/蓝阵营大面积色相冲突。
    /// </summary>
    public static readonly TerrainPalette TwinRivers = A with
    {
        Name = "TwinRivers",
        Intent = "双河夹洲：青碧草地、亮蓝双河、青苍沼泽与湿岩青灰岛崖（由色板 A 派生）",
        GrassPatchA = Color.Color8(102, 178, 132),
        GrassPatchB = Color.Color8(92, 172, 144),
        GrassPatchC = Color.Color8(116, 174, 126),
        Forest = Color.Color8(56, 126, 98),
        Marsh = Color.Color8(58, 118, 112),
        Shallows = Color.Color8(106, 204, 222),
        DeepWater = Color.Color8(46, 168, 226),
        SlopeSide = Color.Color8(134, 136, 128),
        CliffSide = Color.Color8(98, 118, 130),
        IslandGround = Color.Color8(118, 136, 140),
        IslandCliff = Color.Color8(100, 120, 128),
        IslandRoot = Color.Color8(70, 88, 96),
        IslandTiers = [Color.Color8(108, 126, 132), Color.Color8(86, 104, 114), Color.Color8(60, 74, 86)],
        Waterfall = new Color(0.20f, 0.72f, 0.96f, 0.94f),
    };

    /// <summary>
    /// 雪山隘口主题色板（uiux-redesign-v3，以 <see cref="A"/> 为基底派生）：
    /// 银白雪原草地、霜松深青林地、冷灰土路、冰蓝白荒漠、冷灰岩岛崖与冰蓝浅滩。
    /// </summary>
    public static readonly TerrainPalette SnowyPass = A with
    {
        Name = "SnowyPass",
        Intent = "雪山隘口：银白雪原、霜松深青、冷灰土路、冰蓝浅滩与冷灰岩崖（由色板 A 派生）",
        GrassPatchA = Color.Color8(212, 224, 234),
        GrassPatchB = Color.Color8(202, 218, 232),
        GrassPatchC = Color.Color8(220, 228, 236),
        Forest = Color.Color8(54, 102, 104),
        Road = Color.Color8(152, 160, 170),
        Desert = Color.Color8(228, 238, 246),
        Marsh = Color.Color8(86, 110, 122),
        Crag = Color.Color8(124, 132, 144),
        Shallows = Color.Color8(146, 206, 232),
        DeepWater = Color.Color8(56, 132, 184),
        SlopeSide = Color.Color8(138, 148, 160),
        CliffSide = Color.Color8(104, 114, 128),
        HighWash = Color.Color8(244, 250, 255),
        IslandGround = Color.Color8(138, 146, 158),
        IslandCliff = Color.Color8(116, 126, 140),
        IslandRoot = Color.Color8(80, 90, 104),
        IslandTiers = [Color.Color8(126, 136, 148), Color.Color8(98, 108, 122), Color.Color8(68, 76, 90)],
        Waterfall = new Color(0.42f, 0.76f, 0.94f, 0.92f),
    };

    /// <summary>
    /// 沙海绿洲主题色板（uiux-redesign-v3，以 <see cref="A"/> 为基底派生）：
    /// 暖金沙草地、绿洲翡翠绿林地、赤红岩土路、明金沙荒漠、赤红风蚀岩岛崖与翡翠碧深水。
    /// </summary>
    public static readonly TerrainPalette DesertOasis = A with
    {
        Name = "DesertOasis",
        Intent = "沙海绿洲：暖金沙丘、翡翠绿洲、赤红风蚀岩与翡翠碧泉（由色板 A 派生）",
        GrassPatchA = Color.Color8(216, 184, 124),
        GrassPatchB = Color.Color8(224, 192, 134),
        GrassPatchC = Color.Color8(204, 170, 114),
        Forest = Color.Color8(56, 148, 98),
        Road = Color.Color8(178, 106, 82),
        Desert = Color.Color8(238, 212, 148),
        Marsh = Color.Color8(64, 132, 108),
        Crag = Color.Color8(158, 96, 78),
        Shallows = Color.Color8(96, 198, 176),
        DeepWater = Color.Color8(42, 156, 146),
        SlopeSide = Color.Color8(176, 104, 76),
        CliffSide = Color.Color8(146, 78, 62),
        IslandGround = Color.Color8(172, 98, 72),
        IslandCliff = Color.Color8(154, 82, 60),
        IslandRoot = Color.Color8(112, 58, 44),
        IslandTiers = [Color.Color8(168, 94, 68), Color.Color8(136, 70, 54), Color.Color8(98, 48, 38)],
        Waterfall = new Color(0.22f, 0.74f, 0.68f, 0.92f),
    };

    /// <summary>
    /// 熔火裂谷主题色板（以 <see cref="A"/> 为基底派生）：
    /// 玄武岩黑灰岛体、灰烬暖调暗草、焦土土路、深炭林地、暗红岩台与崖壁、炽橙熔岩流及熔浆橙瀑布。
    /// </summary>
    public static readonly TerrainPalette MoltenRift = A with
    {
        Name = "MoltenRift",
        Intent = "熔火裂谷：灰烬暗草、焦土深炭、暗红岩崖、玄武岩黑灰岛体与炽橙熔岩流（由色板 A 派生）",
        GrassPatchA = Color.Color8(128, 114, 108),
        GrassPatchB = Color.Color8(136, 112, 102),
        GrassPatchC = Color.Color8(120, 116, 112),
        Road = Color.Color8(166, 128, 98),
        Forest = Color.Color8(68, 64, 58),
        Desert = Color.Color8(218, 196, 166),
        Marsh = Color.Color8(84, 86, 68),
        Crag = Color.Color8(136, 86, 78),
        Shallows = Color.Color8(246, 154, 96),
        Rock = Color.Color8(50, 44, 48),
        RockShade = Color.Color8(30, 26, 30),
        DeepWater = Color.Color8(238, 98, 30),
        Obstacle = Color.Color8(88, 76, 78),
        SlopeSide = Color.Color8(124, 72, 58),
        CliffSide = Color.Color8(94, 48, 44),
        HighWash = Color.Color8(255, 228, 196),
        BankFoam = Color.Color8(255, 198, 112),
        IslandGround = Color.Color8(62, 54, 56),
        IslandCliff = Color.Color8(54, 46, 48),
        IslandRoot = Color.Color8(36, 30, 34),
        IslandTiers = [Color.Color8(74, 62, 60), Color.Color8(52, 46, 48), Color.Color8(34, 30, 34)],
        Waterfall = new Color(0.95f, 0.42f, 0.14f, 0.94f),
    };

    /// <summary>
    /// 命令行 <c>--palette=</c> 可选的基础色板（段 ② 负责人选定 A，保持既有行为不变；5 张精选地图的主题色板均以 A 为基底派生）。
    /// </summary>
    public static readonly IReadOnlyList<TerrainPalette> All = [A];

    /// <summary>本进程当前激活的一套色板（缺省 A）；随 <see cref="BoardView.Build"/> 按地图主题自动切换。</summary>
    public static TerrainPalette Current { get; private set; } = A;

    /// <summary>按精选地图主题标识取对应色板（未知标识回落到 <see cref="A"/>）。</summary>
    public static TerrainPalette ForTheme(string? themeId) =>
        MapThemes.FindById(themeId)?.ThemeId switch
        {
            MapThemes.TwinRiversId => TwinRivers,
            MapThemes.SnowyPassId => SnowyPass,
            MapThemes.DesertOasisId => DesertOasis,
            MapThemes.MoltenRiftId => MoltenRift,
            _ => A,
        };

    /// <summary>按精选地图主题标识切换 <see cref="Current"/>（由 <see cref="BoardView.Build"/> 开头单点调用，保证预览/插旗/对局一致）。</summary>
    public static void SelectTheme(string? themeId) => Current = ForTheme(themeId);

    /// <summary>按套名（不区分大小写）选定本进程的色板；未知套名返回 false、不改动。</summary>
    public static bool TrySelect(string name)
    {
        foreach (TerrainPalette palette in All)
        {
            if (string.Equals(palette.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                Current = palette;
                return true;
            }
        }

        return false;
    }
}
