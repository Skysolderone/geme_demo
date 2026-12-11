using Godot;

namespace Siege.Godot;

/// <summary>
/// 地形 / 设施部件目录：部件名、变体档数与程序生成函数的唯一一张表。<see cref="PartExport"/> 按它导出 <c>.tscn</c>，
/// <see cref="BoardView"/> 按它取部件——<b>有资源就加载资源</b>（<c>res://parts/terrain_full_art/&lt;名&gt;_&lt;变体 % 档数&gt;.tscn</c>），
/// 没有才退回 <see cref="LowPoly"/> 程序生成。两边共用同一张表，变体档数不会对不上。
/// </summary>
/// <remarks>
/// <para>资源是 <see cref="LowPoly"/> 的烘焙快照，也可以被美术替换成正式模型：只要文件名不变、原点仍在地砖上表面，棋盘就直接用新模型。</para>
/// <para>代价：程序生成里连续变化的量（松树 / 遗迹的朝向）在加载资源时只剩导出的那几档；段 C 重建的岩石与点缀在建模函数里先按档数取模，程序生成与资源同形。</para>
/// <para>每条路径的 <see cref="PackedScene"/> 只加载一次并缓存；不存在的路径也记下，不重复探测。</para>
/// </remarks>
public static class TerrainParts
{
    /// <summary>部件资源目录。</summary>
    public const string Directory = "res://parts/terrain_full_art";

    /// <summary>
    /// 卡通装饰目录（chibi-world 段 ①）：<c>tools/blender/chibi_terrain.py</c> 生成的 <c>&lt;名&gt;[_&lt;档&gt;].glb</c>。装饰类部件（<see cref="Create"/> / <see cref="Template"/>）
    /// 先找这里，再找 <see cref="Directory"/> 的 <c>.tscn</c>，最后退回 <see cref="LowPoly"/>；删掉这个目录即回到改前样式。地块部件（<see cref="PieceOf"/>）不走这里。
    /// </summary>
    public const string ChibiDirectory = "res://parts/terrain_chibi";

    /// <summary>
    /// 一类部件：名字、变体档数（1 表示没有变体后缀）、程序生成函数、锚点约定。
    /// </summary>
    /// <param name="Name">部件名（资源文件名前缀）。</param>
    /// <param name="Variants">变体档数。</param>
    /// <param name="Build">程序生成函数：变体号 → 部件节点（原点即 <paramref name="Anchor"/>）。</param>
    /// <param name="Anchor">
    /// 锚点：部件节点原点在棋盘上对应的位置。装饰类部件（岩石、树、点缀、栅栏、桥）一律在所在格的地砖上表面（缺省值）；
    /// 地块部件各有约定——<c>tile_top</c> 在地砖上表面中心，<c>side_slope</c> / <c>side_cliff</c> 在该层带的顶面中心，<c>liner</c> 在衬底中心。
    /// </param>
    public sealed record Kind(string Name, int Variants, Func<int, Node3D> Build, string Anchor = "所在格的地砖上表面")
    {
        /// <summary>第 <paramref name="variant"/> 档的资源文件名（不含目录）。</summary>
        public string FileName(int variant) => Variants == 1 ? $"{Name}.tscn" : $"{Name}_{((variant % Variants) + Variants) % Variants}.tscn";

        /// <summary>第 <paramref name="variant"/> 档的卡通 glb 文件名（不含目录）：与 <see cref="FileName"/> 同名，扩展名换成 <c>.glb</c>。</summary>
        public string ChibiFileName(int variant) => $"{FileName(variant)[..^".tscn".Length]}.glb";
    }

    // 明亮的棋盘由 BoardView 保持地表判读；这些颜色只作用于部件自身。
    // map-restyle 段A（粉彩浮岛）：石材用淡紫灰，植物用青绿，结构件用暖木色，晶簇用亮紫。
    private static readonly Color ArtStone = Color.Color8(172, 164, 190);
    private static readonly Color ArtRimStone = Color.Color8(200, 190, 212);
    private static readonly Color ArtDarkStone = Color.Color8(112, 100, 134);
    private static readonly Color ArtSoil = Color.Color8(186, 156, 146);
    private static readonly Color ArtTeal = Color.Color8(62, 150, 118);
    private static readonly Color ArtLightTeal = Color.Color8(120, 196, 150);
    private static readonly Color ArtViolet = Color.Color8(70, 110, 120);
    private static readonly Color ArtCrystal = Color.Color8(168, 104, 214);
    private static readonly Color ArtWood = Color.Color8(124, 84, 58);
    private static readonly Color ArtDeck = Color.Color8(214, 166, 108);
    private static readonly Color ArtGold = Color.Color8(222, 190, 110);
    private static readonly Color ArtIvory = Color.Color8(236, 230, 226);
    private static readonly Color ArtWater = Color.Color8(70, 186, 190);
    private static readonly Color ArtFoam = Color.Color8(226, 243, 238);   // 象牙偏青：河岸泡沫 / 浅滩带，比水面亮、比地砖低调
    private static readonly Color ArtCrystalLight = Color.Color8(214, 172, 240);   // 段C：晶簇里那根发亮的小晶
    private static readonly Color ArtFlame = Color.Color8(255, 170, 72);   // 段C：火盆火舌（不受光）
    private static readonly Color ArtEmber = Color.Color8(234, 98, 46);   // 段C：火盆余烬（不受光）
    private static readonly Color ArtBlossom = Color.Color8(242, 150, 186);   // map-surface 裁决 4：粉花瓣
    private static readonly Color ArtButter = Color.Color8(250, 222, 96);   // map-surface 裁决 4：黄花瓣（比 ArtGold 亮而不发褐）

    // 障碍与装饰（map-elements-v2 段 C 用 LowPolyMesh 重建；档数在 LowPoly 一处，建模函数按它取模）。pines / ruins 只服务场景格，按裁决 M3 不重建、不扩档。
    public static readonly Kind Rock = new("rock", LowPoly.RockVariants, v => Themed("rock", LowPoly.Rock(v), v));
    public static readonly Kind Ruins = new("ruins", 4, v => Themed("ruins", LowPoly.Ruins(v), v));
    public static readonly Kind Pines = new("pines", 7, v => Themed("pines", LowPoly.Pines(v), v));
    public static readonly Kind Trees = new("trees", LowPoly.TreesVariants, v => Themed("trees", LowPoly.Trees(v), v));
    public static readonly Kind Desert = new("desert", LowPoly.DesertVariants, v => Themed("desert", LowPoly.Desert(v), v));
    public static readonly Kind Marsh = new("marsh", LowPoly.MarshVariants, v => Themed("marsh", LowPoly.Marsh(v), v));
    public static readonly Kind Crag = new("crag", LowPoly.CragVariants, v => Themed("crag", LowPoly.Crag(v), v));
    public static readonly Kind Shallows = new("shallows", LowPoly.ShallowsVariants, v => Themed("shallows", LowPoly.Shallows(v), v));

    /// <summary>岩石地表的平板岩片（terrain-bonus 段 B 裁决 4）：可落子格上的点缀，格心不挡（与 <see cref="Rock"/> 障碍巨石不同——巨石现在只用于场景格）。</summary>
    public static readonly Kind RockSlab = new("rock_slab", LowPoly.RockSlabVariants, v => Themed("rock_slab", LowPoly.RockSlab(v), v));
    public static readonly Kind FenceX = new("fence_x", 1, _ => Themed("fence", LowPoly.Fence(alongX: true), 0));
    public static readonly Kind FenceZ = new("fence_z", 1, _ => Themed("fence", LowPoly.Fence(alongX: false), 0));
    public static readonly Kind Bridge = new("bridge", 1, _ => Themed("bridge", LowPoly.Bridge(), 0));

    // 粉彩浮岛装饰套件（map-restyle 段C）：草丛散在可落子格的格角，水晶 / 火盆 / 拱门 / 宝箱只在不可落子格（BoardView 按坐标散列挑）；都走 AddObstacle 合批。
    public static readonly Kind Grass = new("grass", LowPoly.GrassVariants, v => Themed("grass", LowPoly.Grass(v), v), "所在格的地砖上表面（草簇在第 v 个格角内侧）");
    public static readonly Kind Crystal = new("crystal", LowPoly.CrystalVariants, v => Themed("crystal", LowPoly.Crystal(v), v));
    public static readonly Kind Brazier = new("brazier", LowPoly.BrazierVariants, v => Themed("brazier", LowPoly.Brazier(v), v));
    public static readonly Kind Arch = new("arch", LowPoly.ArchVariants, v => Themed("arch", LowPoly.Arch(v), v));
    public static readonly Kind Chest = new("chest", LowPoly.ChestVariants, v => Themed("chest", LowPoly.Chest(v), v));

    // 格角点缀（map-surface 裁决 4）：小石块 / 小花与草丛一样撒在草地 / 土路可落子格的格角，格角烙在档号里（合批不带旋转，见 LowPoly.Pebble / Flower）。
    public static readonly Kind Pebble = new("pebble", LowPoly.PebbleVariants, v => Themed("pebble", LowPoly.Pebble(v), v), "所在格的地砖上表面（石堆在第 v 个格角内侧）");
    public static readonly Kind Flower = new("flower", LowPoly.FlowerVariants, v => Themed("flower", LowPoly.Flower(v), v), "所在格的地砖上表面（花簇在第 v + 1 个格角内侧）");

    /// <summary>信物遗址石碑（relic-sites 裁决 10）：档 0 普通（石碑）、档 1 稀有（带金顶）；立在格角内侧，不占格心的棋子底座。</summary>
    public static readonly Kind Stele = new("stele", LowPoly.SteleVariants, v => Themed("stele", LowPoly.Stele(v), v), "所在格的地砖上表面（碑身在西北格角内侧）");

    // —— 地块部件（map-elements-v2 段 A，design D2 / D3）：每件只有一个 MeshInstance3D、一个 surface，棋盘逐格只取它的网格（见 PieceOf）。

    /// <summary>衬底厚度：面砖之下垫的那块铺满整格的薄板（BoardView 与 <see cref="Liner"/> 共用这一个值）。</summary>
    public const float LinerThickness = 0.03f;

    /// <summary>地砖顶板的倒角宽。</summary>
    public const float TileBevel = 0.038f;

    /// <summary>
    /// 地砖顶板（七种地表共用网格）：TileSize 见方、TileHeight 厚、顶面四边倒角，顶面带细微面差与远离格心的两枚阴刻角饰。
    /// 材质由 BoardView 按底色覆盖；导出时带中性白材质。
    /// </summary>
    public static readonly Kind TileTop = new("tile_top", 3, v => Single("TileTop", TileTopMesh(v), NeutralMaterial()), "地砖上表面中心");

    /// <summary>第 1 层侧面（缓坡）：铺满整格、高一层；两道与格边齐平的土沿，沿下土体略内收，读作两级低矮的土台（map-restyle 段B）。</summary>
    public static readonly Kind SideSlope = new("side_slope", 2, v => Single("SideSlope", SideSlopeMesh(v), SideMaterial(ArtSoil)), "该层带的顶面中心");

    /// <summary>第 2 层侧面（崖壁）：铺满整格、高一层；两道亮岩沿外凸、沿下是压暗的竖向节理岩体，层叠石台（map-restyle 段B）。</summary>
    public static readonly Kind SideCliff = new("side_cliff", 3, v => Single("SideCliff", SideCliffMesh(v), SideMaterial(ArtStone.Lightened(0.42f))), "该层带的顶面中心");

    /// <summary>砖缝衬底：铺满整格、厚 <see cref="LinerThickness"/>。材质由 BoardView 按底色覆盖；导出时带中性白材质。</summary>
    public static readonly Kind Liner = new("liner", 1, _ => Single("Liner", LinerMesh(), NeutralMaterial()), "衬底中心");

    // —— 水系部件（map-elements-v2 段 B，design D4）。

    /// <summary>河岸泡沫带占水格边缘的最大宽度（O-2：一格宽河的水面可见宽度 = 1 − 2 × 0.10 = 0.80 ≥ 0.78）。</summary>
    public const float BankLipWidth = 0.10f;

    /// <summary>
    /// 河岸泡沫带（一条边一件，map-restyle 段B）：沿水格一条边贴一条薄而宽的浅色带——外侧一道泡沫（顶 −0.068）、内侧一道浅滩（顶 −0.082），
    /// 内沿按散列起伏，最宽到 <see cref="BankLipWidth"/>；都高于水面（−0.092）、低于桥底（−0.06）。
    /// 网格里边沿 X 轴、带朝 +Z（水格内侧）展开；BoardView 按边的朝向绕 Y 旋转。内置象牙偏青材质。
    /// </summary>
    public static readonly Kind BankLip = new("bank_lip", 3, v => Single("BankLip", BankLipMesh(v), SideMaterial(ArtFoam)), "水格边中点（高度取该格地砖上表面）");

    // —— 外框与底座部件（map-elements-v2 段 D，design D5）。

    /// <summary>底座外圈石沿：每件沿边的长度（节距约 1 格，余下的读作石块间的缝）。</summary>
    public const float RimLength = 0.95f;

    /// <summary>底座外圈石沿：自底座外缘向内的进深（石沿只占底座外缘那 0.45 格的边，标注离格外缘最远 1.2，这一带净空）。</summary>
    public const float RimDepth = 0.28f;

    /// <summary>底座外圈石沿：外侧面凸出底座侧面的量（与底座侧面不共面）。</summary>
    public const float RimOverhang = 0.02f;

    /// <summary>底座外圈石沿：顶面高出底座顶面的上限——底座顶面在 TopY − WaterDrop，所以石沿顶最高到 TopY − 0.02，比坐标标注所在的 h=0 平面低。</summary>
    public const float RimRise = 0.08f;

    /// <summary>
    /// 底座外圈石沿（一段一件）：沿边排 1–3 块倒角石（档号 + 1 块，分块点按散列），长 <see cref="RimLength"/>、进深 <see cref="RimDepth"/>、外凸 <see cref="RimOverhang"/>、
    /// 顶高 ≤ <see cref="RimRise"/>、底下探到底座底面之下。网格里边沿 X 轴、石沿朝 +Z（底座内侧）展开，BoardView 按边的朝向转。内置暖石材质与顶点古金短铭文。
    /// </summary>
    public static readonly Kind Rim = new("rim", 3, v => Single("Rim", RimMesh(v), SideMaterial(ArtRimStone)), "段中点（底座外缘线上，高度取底座顶面）");

    /// <summary>
    /// 出生区亮条（一格边一件）：长 1 格、宽 0.07、高 0.03，贴在格内侧边缘——与改前的描边盒逐值同包围盒；顶边细倒角、侧面压暗，读作嵌进地砖边缘的亮条。
    /// 网格里边沿 X 轴、亮条朝 +Z（格内侧）展开。材质由 BoardView 按归属色覆盖（不受光）；导出时带中性白材质。
    /// </summary>
    public static readonly Kind ZoneStrip = new("zone_strip", 1, _ => Single("ZoneStrip", ZoneStripMesh(), NeutralMaterial()), "格边中点（高度取该格地砖上表面）");

    /// <summary>
    /// 连体外轮廓边框（逐格边一件）：长 1 格、宽 0.13、高 0.065，骑在格边线上（内外各一半）；顶边倒角并带双道阴刻线，两档只差顶面色差。
    /// 网格里边沿 X 轴。材质由 BoardView 按台面边框色覆盖（不受光）；导出时带中性白材质。
    /// </summary>
    public static readonly Kind PlateFrame = new("plate_frame", 2, v => Single("PlateFrame", PlateFrameMesh(v), NeutralMaterial()), "段中点（逐格边一件：格边中点，高度取 h=0 地砖上表面）");

    /// <summary>
    /// 连体外轮廓边框的转角件：0.14 见方、高 0.07，盖在每段外轮廓的两端（与改前边框盒在段端外伸的 0.07 逐值同形），比边框件略高略宽，相交处不共面。材质同 <see cref="PlateFrame"/>。
    /// </summary>
    public static readonly Kind PlateCorner = new("plate_corner", 1, _ => Single("PlateCorner", PlateCornerMesh(), NeutralMaterial()), "外轮廓段端点（高度取 h=0 地砖上表面）");

    /// <summary>
    /// 浮岛岩层：单位块（顶面 1 × 1、高 1，锚在顶面中心），BoardView 按画幅与层厚整体缩放。八边形外廓（四角小切角）、三条色带、向下略收，侧面按散列微微凹凸。
    /// 三档即三种岩色（暗度递进）：0 土层、1 岩层、2 深岩，材质内置。
    /// </summary>
    public static readonly Kind IslandLayer = new("island_layer", 3, v => Single("IslandLayer", IslandLayerMesh(v), VertexMaterial(IslandColor(v), 1f)), "底座中心（单位块顶面中心，按画幅缩放）");

    /// <summary>
    /// 浮岛垂岩：单位长的倒锥（尖在原点、顶面在 y = 1、顶面半径 1），五 / 六棱、中段按散列歪斜；BoardView 按长短缩放。
    /// 0 档深岩、1–3 档岩灰，材质内置。
    /// </summary>
    public static readonly Kind IslandSpike = new("island_spike", 4, v => Single("IslandSpike", IslandSpikeMesh(v), VertexMaterial(IslandColor(Wrap(v, 4) == 0 ? 2 : 1), 1f)), "尖顶（单位长倒锥的尖端，按长短缩放）");

    /// <summary>浮岛云团：半径 1、厚 0.55 的扁平多面团（与改前的扁球同尺寸），BoardView 按大小等比缩放。不受光、半透明，材质内置。</summary>
    public static readonly Kind Cloud = new("cloud", 3, v => Single("Cloud", CloudMesh(v), CloudMaterial()), "云心");

    /// <summary>
    /// 岛外浮石（shore-islets 方案 A）：紧贴岛缘的虚空格上的一小块浮空岩，场景装饰立在它顶面上。自上而下：九边形不规则草皮（直径 ≈ 0.80，不画格线、不是方砖）、
    /// 土层与岩层两段收口的八边形岩块（与浮岛岩层同一网格与岩色）、一根短垂岩。三档只换大小与垂岩长短。原点在草皮顶面中心。
    /// </summary>
    public static readonly Kind Islet = new("islet", 3, IsletNode, "顶面中心（浮石上的装饰件立在这里）");

    /// <summary>全部部件，导出顺序即此顺序（新部件追加在末尾，既有部件的导出顺序不变）。</summary>
    public static readonly Kind[] All =
    [
        Rock, Ruins, Pines, Trees, Desert, Marsh, Crag, Shallows, FenceX, FenceZ, Bridge, TileTop, SideSlope, SideCliff, Liner, BankLip,
        Rim, ZoneStrip, PlateFrame, PlateCorner, IslandLayer, IslandSpike, Cloud, Grass, Crystal, Brazier, Arch, Chest, Pebble, Flower, Stele, RockSlab,
        Islet,
    ];

    /// <summary>单网格部件取出的网格与它自带的材质（自带材质可能为空：由调用方覆盖的部件只带中性白）。</summary>
    public readonly record struct Piece(Mesh Mesh, Material? Material);

    private static readonly Dictionary<string, PackedScene?> Cache = [];
    private static readonly Dictionary<string, Piece?> LoadedPieces = [];
    private static readonly Dictionary<string, Piece> GeneratedPieces = [];

    /// <summary>本进程里从资源加载的部件数（供启动日志自证"确实在用资源"）。</summary>
    public static int LoadedCount { get; private set; }

    /// <summary>本进程里退回程序生成的部件数。</summary>
    public static int GeneratedCount { get; private set; }

    /// <summary>本进程里经 <see cref="Create"/> / <see cref="CountLoaded"/> 放置的装饰中，来自卡通 glb（<see cref="ChibiDirectory"/>）的件数。</summary>
    public static int ChibiCount { get; private set; }

    /// <summary>本进程里经 <see cref="Create"/> / <see cref="CountLoaded"/> 放置的装饰中，没有卡通 glb、回退到 <c>.tscn</c> 或程序生成的件数。</summary>
    public static int ChibiFallbackCount { get; private set; }

    /// <summary>探测过但没有（或读不出）卡通 glb 的档（文件名）：启动日志据此点名回退的是哪几档。</summary>
    public static IReadOnlyCollection<string> ChibiMisses => ChibiMissed;

    /// <summary>取一件部件：卡通 glb → <c>.tscn</c> 资源 → 程序生成。返回节点原点在地砖上表面（与 <see cref="LowPoly"/> 同一约定）。</summary>
    public static Node3D Create(Kind kind, int variant = 0)
    {
        ArgumentNullException.ThrowIfNull(kind);
        if (ChibiOf(kind, variant) is { } chibi)
        {
            LoadedCount++;
            ChibiCount++;
            return chibi.Instantiate();
        }

        ChibiFallbackCount++;
        if (SceneOf(kind, variant)?.Instantiate() is Node3D node)
        {
            LoadedCount++;
            return kind == Islet ? ToonifyIslet(node) : node;
        }

        GeneratedCount++;
        return kind.Build(variant);
    }

    /// <summary>
    /// 合批用的模板（board-render-perf D2）：该档资源的一份实例（卡通 glb 优先），<b>不计数</b>；没有资源时返回 <c>null</c>——
    /// 程序生成的松树 / 遗迹随 <paramref name="variant"/> 连续变化（朝向不按档数取模），归并不成有限几种，调用方应退回 <see cref="Create"/> 逐件画。
    /// </summary>
    public static Node3D? Template(Kind kind, int variant)
    {
        if (ChibiOf(kind, variant)?.Instantiate() is { } chibi)
        {
            return chibi;
        }

        return SceneOf(kind, variant)?.Instantiate() is Node3D node
            ? (kind == Islet ? ToonifyIslet(node) : node)
            : null;
    }

    /// <summary>合批放置了一件来自资源的部件（实例由 MultiMesh 画，不再各建节点）：只记数，让启动日志的"资源 N 件"仍是放置件数，并分出其中卡通 glb 的件数。</summary>
    public static void CountLoaded(Kind kind, int variant)
    {
        ArgumentNullException.ThrowIfNull(kind);
        LoadedCount++;
        if (ChibiOf(kind, variant) is not null)
        {
            ChibiCount++;
        }
        else
        {
            ChibiFallbackCount++;
        }
    }

    // —— 卡通装饰（chibi-world 段 ①）：glb 按槽合并成"根下一层、各带一个网格"，每档只合并一次；材质按 (槽, 颜色) 全图共用，描边全图一份。

    /// <summary>卡通 glb 的物体名前缀（材质槽）；Line 是描边外壳。与 <c>tools/blender/chibi_terrain.py</c> 的 SLOTS 一致。</summary>
    private static readonly string[] ChibiSlots = ["Stone", "Shade", "Wood", "Leaf", "Moss", "Water", "Crystal", "Gold", "Flame", "Glow", "Bloom", "Bone", "Line"];

    private const string ChibiLineSlot = "Line";

    private static readonly Dictionary<string, ChibiTemplate?> ChibiTemplates = [];
    private static readonly HashSet<string> ChibiMissed = [];
    private static readonly Dictionary<(string? TexKey, string Slot, Color Color), Material> ChibiMaterials = [];
    private static Material? _chibiOutline;

    /// <summary>一件卡通装饰的合并结果：每个槽一个网格（描边那个名为 <see cref="PieceModels.OutlineName"/>），网格与材质在实例之间共用。</summary>
    private sealed record ChibiTemplate(string Name, (string Node, Mesh Mesh, Material Material, bool Shadow)[] Parts)
    {
        public Node3D Instantiate()
        {
            var root = new Node3D { Name = Name };
            foreach ((string node, Mesh mesh, Material material, bool shadow) in Parts)
            {
                root.AddChild(new MeshInstance3D
                {
                    Name = node,
                    Mesh = mesh,
                    MaterialOverride = material,
                    CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
                });
            }

            return root;
        }
    }

    /// <summary>该档的卡通 glb 合并结果；没有文件、读不出或含未知槽的零件时为 <c>null</c>（只探测一次）。</summary>
    private static ChibiTemplate? ChibiOf(Kind kind, int variant)
    {
        string file = kind.ChibiFileName(variant);
        if (ChibiTemplates.TryGetValue(file, out ChibiTemplate? cached))
        {
            return cached;
        }

        string path = $"{ChibiDirectory}/{file}";
        ChibiTemplate? template = null;
        if (ResourceLoader.Exists(path) && ResourceLoader.Load<PackedScene>(path) is { } scene)
        {
            Node node = scene.Instantiate();
            try
            {
                template = MergeChibi(node, kind, variant, file);
            }
            finally
            {
                node.Free();
            }
        }

        if (template is null)
        {
            ChibiMissed.Add(file);
        }

        ChibiTemplates[file] = template;
        return template;
    }

    /// <summary>把 glb 的零件（任意层级，按全局变换）按名字前缀的槽合并：每槽一个网格，按 <see cref="ChibiSlots"/> 的次序排；Line 槽成为不投影的描边节点。</summary>
    private static ChibiTemplate? MergeChibi(Node scene, Kind kind, int variant, string file)
    {
        var tools = new Dictionary<string, SurfaceTool>();
        string? bad = null;
        Collect(scene, Transform3D.Identity);
        if (bad is not null || tools.Count == 0)
        {
            GD.PushWarning($"[terrain-chibi] {file}：{(bad is null ? "没有零件" : $"零件 {bad} 的名字不带已知材质槽前缀")}，回退旧样式");
            return null;
        }

        var parts = new List<(string, Mesh, Material, bool)>();
        foreach (string slot in ChibiSlots)
        {
            if (!tools.TryGetValue(slot, out SurfaceTool? tool))
            {
                continue;
            }

            ArrayMesh mesh = tool.Commit();
            parts.Add(slot == ChibiLineSlot
                ? (PieceModels.OutlineName, mesh, _chibiOutline ??= Visuals.OutlineTerrain(Visuals.OutlineInk), false)
                : (slot, mesh, ChibiMaterial(kind.Name, slot, ChibiColor(kind.Name, Wrap(variant, kind.Variants), slot)), slot is not ("Flame" or "Glow")));
        }

        return new ChibiTemplate(kind.Name, [.. parts]);

        void Collect(Node node, Transform3D parent)
        {
            Transform3D transform = node is Node3D spatial ? parent * spatial.Transform : parent;
            if (node is MeshInstance3D { Mesh: { } mesh } instance)
            {
                string name = instance.Name.ToString();
                int split = name.IndexOf('_');
                string slot = split > 0 ? name[..split] : name;
                if (Array.IndexOf(ChibiSlots, slot) < 0)
                {
                    bad ??= name;
                    return;
                }

                if (!tools.TryGetValue(slot, out SurfaceTool? tool))
                {
                    tool = new SurfaceTool();
                    tool.Begin(Mesh.PrimitiveType.Triangles);
                    tools.Add(slot, tool);
                }

                for (int surface = 0; surface < mesh.GetSurfaceCount(); surface++)
                {
                    tool.AppendFrom(mesh, surface, transform);
                }
            }

            foreach (Node child in node.GetChildren())
            {
                Collect(child, transform);
            }
        }
    }

    /// <summary>卡通装饰的像素 3D 槽材质（按贴图键 / 槽与颜色全图共用一份，维持 MultiMesh 合批）：火焰/发光不受光，晶体微自发光，水/金/晶体带高光，其余消费像素贴图、顶点 AO 与风动。</summary>
    private static Material ChibiMaterial(string kindName, string slot, Color color)
    {
        if (slot is "Flame" or "Glow")
        {
            if (ChibiMaterials.TryGetValue((null, slot, color), out Material? unshaded))
            {
                return unshaded;
            }

            Material mat = Visuals.UnshadedTerrain(color);
            ChibiMaterials[(null, slot, color)] = mat;
            return mat;
        }

        string? texKey = slot switch
        {
            "Wood" => kindName == "bridge" ? "bridge_deck" : (kindName is "fence_x" or "fence_z" ? "fence_wood" : "piece_wood"),
            "Leaf" or "Moss" => kindName == "pines" ? "prop_pine" : kindName == "desert" ? "prop_cactus" : kindName == "marsh" ? "prop_reed" : "prop_foliage",
            "Stone" or "Shade" => "prop_rock",
            "Water" => "tile_water",
            "Crystal" => "piece_crystal",
            "Gold" => "piece_gold",
            "Bone" or "Bloom" => "piece_cloth",
            _ => null,
        };

        if (ChibiMaterials.TryGetValue((texKey, slot, color), out Material? cached))
        {
            return cached;
        }

        bool preColored = texKey is not (null or "piece_crystal" or "piece_gold" or "piece_cloth");
        Color tint = texKey is null
            ? color
            : color.Lerp(Colors.White, preColored ? 0.68f : 0.18f);

        Material material = Visuals.ToonTerrain(
            tint,
            specular: slot is "Water" or "Gold" or "Crystal",
            emission: slot == "Crystal" ? color : null,
            emissionEnergy: slot == "Crystal" ? 0.24f : 0f,
            pixelTexture: texKey is null ? null : PixelTextures.Get(texKey));

        ChibiMaterials[(texKey, slot, color)] = material;
        return material;
    }

    // 卡通装饰色板（v2 重设计：绘本暖晴色调，与 C1 棋子及参考图协调一致）。先按槽给底色，再按种类 / 档覆盖。
    private static readonly Color ChibiSlate = Color.Color8(146, 158, 178);        // 巨石、晶簇座、火盆：冷石板蓝灰
    private static readonly Color ChibiSlateDark = Color.Color8(84, 92, 114);
    private static readonly Color ChibiSandstone = Color.Color8(232, 212, 172);    // 遗迹、拱门、石碑：暖砂岩
    private static readonly Color ChibiSandstoneDark = Color.Color8(154, 126, 98);
    private static readonly Color ChibiWood = Color.Color8(168, 108, 62);           // 同单位 Cloth / 木料色系
    private static readonly Color ChibiWoodDark = Color.Color8(102, 64, 42);
    private static readonly Color ChibiLeaf = Color.Color8(66, 166, 70);
    private static readonly Color ChibiMoss = Color.Color8(146, 206, 74);
    private static readonly Color ChibiPine = Color.Color8(34, 132, 82);
    private static readonly Color ChibiPineLight = Color.Color8(74, 174, 88);
    private static readonly Color ChibiWater = Color.Color8(64, 166, 214);
    private static readonly Color ChibiCrystal = Color.Color8(166, 92, 236);
    private static readonly Color ChibiGold = Color.Color8(248, 198, 56);
    private static readonly Color ChibiFlame = Color.Color8(255, 134, 34);
    private static readonly Color ChibiGlow = Color.Color8(255, 228, 84);
    private static readonly Color ChibiBloomPink = Color.Color8(246, 108, 154);
    private static readonly Color ChibiBloomYellow = Color.Color8(254, 216, 56);
    private static readonly Color ChibiBloomWhite = Color.Color8(252, 248, 236);
    private static readonly Color ChibiBone = Color.Color8(244, 236, 212);

    /// <summary>卡通装饰某档某槽的颜色。</summary>
    private static Color ChibiColor(string kind, int variant, string slot) => (kind, slot) switch
    {
        ("ruins" or "arch" or "stele", "Stone") => ChibiSandstone,
        ("ruins" or "arch" or "stele", "Shade") => ChibiSandstoneDark,
        ("islet", "Moss") => TerrainPalette.Current.GrassPatchB,
        ("islet", "Wood") => TerrainPalette.Current.IslandTiers[0],
        ("islet", "Stone") => TerrainPalette.Current.IslandTiers[1],
        ("islet", "Shade") => TerrainPalette.Current.IslandTiers[2],
        ("pines", "Leaf") => ChibiPine,
        ("pines", "Moss") => ChibiPineLight,
        ("desert", "Shade") => Color.Color8(204, 150, 86),       // 沙纹：比荒漠地砖深一档的砂色
        ("rock_slab", "Stone") => TerrainPalette.Current.Rock.Lightened(0.16f),   // v2 精修：岩片在暗玄武岩上清晰勾勒
        ("rock_slab", "Shade") => TerrainPalette.Current.RockShade,
        ("crag", "Stone") => Color.Color8(188, 170, 150),
        ("crag", "Shade") => Color.Color8(78, 70, 82),
        ("shallows", "Stone") => Color.Color8(206, 198, 186),
        ("bridge", "Bloom") => Color.Color8(222, 170, 104),     // 桥面木板：比木料亮的原木色
        ("chest", "Bloom") => Color.Color8(206, 138, 72),       // 箱盖：比箱体亮一档的木色
        ("crystal", "Bloom") => Color.Color8(228, 186, 255),    // 晶簇里那根浅色小晶
        ("brazier", "Bloom") => Color.Color8(196, 58, 36),      // 盆里的余烬
        ("chest", "Shade") => Color.Color8(82, 64, 70),
        ("fence_x" or "fence_z" or "bridge", "Shade") => ChibiWoodDark,
        ("flower", "Bloom") => variant switch { 0 => ChibiBloomPink, 1 => ChibiBloomYellow, _ => ChibiBloomWhite },
        (_, "Stone") => SlotColor(slot, ChibiSlate),
        (_, "Shade") => SlotColor(slot, ChibiSlateDark),
        (_, "Wood") => SlotColor(slot, ChibiWood),
        (_, "Leaf") => SlotColor(slot, ChibiLeaf),
        (_, "Moss") => SlotColor(slot, ChibiMoss),
        (_, "Water") => SlotColor(slot, ChibiWater),
        (_, "Crystal") => SlotColor(slot, ChibiCrystal),
        (_, "Gold") => SlotColor(slot, ChibiGold),
        (_, "Flame") => SlotColor(slot, ChibiFlame),
        (_, "Glow") => SlotColor(slot, ChibiGlow),
        (_, "Bloom") => SlotColor(slot, ChibiBloomPink),
        (_, "Bone") => SlotColor(slot, ChibiBone),
        _ => Colors.Magenta,
    };

    /// <summary>按槽取的缺省色：当前色板（段 ② 候选）若覆盖了这个槽就用覆盖值（段 ① 裁决 2：只改常量、不重新生成 glb）。种类专属色不经这里。</summary>
    private static Color SlotColor(string slot, Color fallback) => TerrainPalette.Current.ChibiSlots.GetValueOrDefault(slot, fallback);

    /// <summary>
    /// 取单网格部件（地块用）的网格与自带材质：有资源就取资源里第一个 <see cref="MeshInstance3D"/> 的网格（计"资源"），没有就程序生成（计"程序生成"）。
    /// 每档只取一次并缓存，所以全图的地块网格只有"种类 × 档数"那么多份；计数按放置件数，与 <see cref="Create"/> 同一口径。
    /// </summary>
    /// <remarks>约定：单网格部件的根节点下第一个 MeshInstance3D 变换为单位、网格顶点已按 <see cref="Kind.Anchor"/> 摆好；替换美术时保持这一点。</remarks>
    public static Piece PieceOf(Kind kind, int variant)
    {
        ArgumentNullException.ThrowIfNull(kind);
        string file = kind.FileName(variant);
        if (!LoadedPieces.TryGetValue(file, out Piece? loaded))
        {
            loaded = SceneOf(kind, variant)?.Instantiate() is Node3D node ? Take(node) : null;
            LoadedPieces[file] = loaded;
        }

        if (loaded is { } piece)
        {
            LoadedCount++;
            return Toonify(kind, variant, piece);
        }

        GeneratedCount++;
        if (!GeneratedPieces.TryGetValue(file, out Piece generated))
        {
            generated = Take(kind.Build(variant)) ?? throw new InvalidOperationException($"部件 {kind.Name} 的程序生成结果里没有网格");
            GeneratedPieces[file] = generated;
        }

        return Toonify(kind, variant, generated);
    }

    // —— 段 ②（chibi-world）：地块卡通材质与高差描边。网格不重建（.tscn 快照照用），只把部件自带的哑光材质换成按色板取色的卡通材质，顶点色色带保留。

    /// <summary>崖壁 / 缓坡 / 台面外框的描边宽（世界单位）：与 C1/C2 墨线一致，近景干净不过重。</summary>
    public const float ReliefOutlineWidth = 0.026f;

    /// <summary>浮岛外轮廓（阶梯断崖、垂岩）的描边宽：岛是远景里的大件，按远景约 1.5–2 像素勾边。</summary>
    public const float IslandOutlineWidth = 0.055f;

    /// <summary>描边顶沿（朝下的那条压边）高出棱线的量：盖在棱线外侧、低于一切贴地标记（最低 +0.008）。</summary>
    public const float OutlineLift = 0.004f;

    private static readonly Dictionary<(string Kind, int Tier), Material> ToonPieces = [];
    private static readonly Dictionary<Mesh, ArrayMesh> Hulls = [];
    private static readonly Dictionary<(TerrainPalette Palette, int Tier), Material> IsletMaterials = [];
    private static StandardMaterial3D? _reliefOutline;
    private static ArrayMesh? _edgeOutline;
    private static ArrayMesh? _cornerOutline;

    /// <summary>地块 / 浮岛描边共用的一份材质（<see cref="Visuals.Outline"/>，墨色同单位）：只画背面、不受光；全图所有高差描边按网格归并进同一批。</summary>
    public static StandardMaterial3D ReliefOutline => _reliefOutline ??= Visuals.Outline(Visuals.OutlineInk);

    /// <summary>
    /// 自带材质的地块部件换成世界空间卡通材质（按 <see cref="TerrainPalette.Current"/> 取色，同种类同档共用一份，合批键不变）；由 BoardView 覆盖材质的部件
    /// （地砖、衬底、亮条、台面边框）原样返回。
    /// </summary>
    private static Piece Toonify(Kind kind, int variant, Piece piece)
    {
        TerrainPalette palette = TerrainPalette.Current;
        (Color Color, int Tier)? spec = kind.Name switch
        {
            "side_slope" => (palette.SlopeSide, 0),
            "side_cliff" => (palette.CliffSide, 0),
            "bank_lip" => (palette.BankFoam, 0),
            "rim" => (palette.RimStone, 0),
            "island_layer" => (palette.IslandTiers[Wrap(variant, 3)], Wrap(variant, 3)),
            "island_spike" => Wrap(variant, IslandSpike.Variants) == 0 ? (palette.IslandTiers[2], 2) : (palette.IslandTiers[1], 1),
            "cloud" => (palette.Cloud, 0),
            _ => null,
        };
        if (spec is not { } s)
        {
            return piece;
        }

        if (!ToonPieces.TryGetValue((kind.Name, s.Tier), out Material? material))
        {
            if (kind == Cloud)
            {
                // 云团：卡通分阶、半透明（α 取色板），不接收阴影（它们挂在岛底下，接收阴影会整片发黑）、不投影由 BoardView 设。
                StandardMaterial3D cloud = Visuals.ToonVertex(s.Color);
                cloud.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
                cloud.DisableReceiveShadows = true;
                material = cloud;
            }
            else if (kind == BankLip)
            {
                material = Visuals.ToonSurface(s.Color, brushStrength: 0.022f);
            }
            else if (kind == SideSlope)
            {
                material = Visuals.ToonCliff(Colors.White, pixelTexture: PixelTextures.Get("side_slope"), bandHeight: BoardGeometry.LayerHeight);
            }
            else if (kind == SideCliff)
            {
                material = Visuals.ToonCliff(Colors.White, pixelTexture: PixelTextures.Get("side_cliff"), bandHeight: BoardGeometry.LayerHeight);
            }
            else
            {
                material = Visuals.ToonCliff(s.Color.Lerp(Colors.White, 0.45f), pixelTexture: PixelTextures.Get("prop_rock"));
            }

            ToonPieces[(kind.Name, s.Tier)] = material;
        }

        return piece with { Material = material };
    }

    private static Material IsletMaterial(int tier)
    {
        TerrainPalette palette = TerrainPalette.Current;
        if (!IsletMaterials.TryGetValue((palette, tier), out Material? material))
        {
            material = tier switch
            {
                0 => Visuals.ToonSurface(Colors.White, pixelTexture: PixelTextures.Get("tile_grass_b")),
                1 => Visuals.ToonCliff(palette.IslandTiers[0].Lerp(Colors.White, 0.45f), pixelTexture: PixelTextures.Get("prop_rock")),
                2 => Visuals.ToonCliff(palette.IslandTiers[1].Lerp(Colors.White, 0.45f), pixelTexture: PixelTextures.Get("prop_rock")),
                _ => Visuals.ToonCliff(palette.IslandTiers[2].Lerp(Colors.White, 0.45f), pixelTexture: PixelTextures.Get("prop_rock")),
            };
            IsletMaterials[(palette, tier)] = material;
        }

        return material;
    }

    private static Node3D ToonifyIslet(Node3D root)
    {
        int index = 0;
        foreach (Node child in root.GetChildren())
        {
            if (child is MeshInstance3D mesh)
            {
                string name = mesh.Name.ToString();
                int tier = name switch
                {
                    "Turf" => 0,
                    "Soil" => 1,
                    "Stone" => 2,
                    "Spike" => 3,
                    _ => Math.Min(index, 3),
                };
                mesh.MaterialOverride = IsletMaterial(tier);
                index++;
            }
        }

        return root;
    }

    /// <summary>
    /// 高差外缘描边件（一条格边一件）：网格里边沿 X 轴（±0.5）、外侧朝 −Z，原点在棱线中点。两部分，都用 <see cref="ReliefOutline"/>（只画背面）：
    /// <list type="bullet">
    /// <item>外壳竖墙：崖面沿外法线外推 <see cref="ReliefOutlineWidth"/>，从棱线上方一个描边宽一直落到两层之下（埋进低处地面）；正面朝外——朝相机的一侧被剔除，背向相机的远侧崖沿露出一线。</item>
    /// <item>压边：棱线外侧一条宽 <see cref="ReliefOutlineWidth"/> 的水平带，正面朝下——俯视时画出来，朝相机的崖沿也有一道墨线。</item>
    /// </list>
    /// 只摆在"邻格更低"的格边上（BoardView 按邻格层数判），同高相邻的格之间没有这件，平地不出格线（裁决 4）。
    /// </summary>
    public static ArrayMesh EdgeOutlineMesh => _edgeOutline ??= BuildEdgeOutline();

    /// <summary>凸角补件：两条外缘在凸角相接处缺的那一小方（压边一小块 + 外壳两小片），局部 +X 与 −Z 两个方向朝外，原点在角点（棱线高）。</summary>
    public static ArrayMesh CornerOutlineMesh => _cornerOutline ??= BuildCornerOutline();

    private static ArrayMesh BuildEdgeOutline()
    {
        const float t = ReliefOutlineWidth;
        float bottom = -((2f * BoardGeometry.LayerHeight) + BoardGeometry.TileHeight);
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        OutlineQuad(tool, new Vector3(-0.5f, t, -t), new Vector3(0.5f, t, -t), new Vector3(0.5f, bottom, -t), new Vector3(-0.5f, bottom, -t), Vector3.Forward);
        OutlineQuad(tool, new Vector3(-0.5f, OutlineLift, -t), new Vector3(0.5f, OutlineLift, -t), new Vector3(0.5f, OutlineLift, 0f), new Vector3(-0.5f, OutlineLift, 0f), Vector3.Down);
        return tool.Commit();
    }

    private static ArrayMesh BuildCornerOutline()
    {
        const float t = ReliefOutlineWidth;
        float bottom = -((2f * BoardGeometry.LayerHeight) + BoardGeometry.TileHeight);
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        OutlineQuad(tool, new Vector3(0f, t, -t), new Vector3(t, t, -t), new Vector3(t, bottom, -t), new Vector3(0f, bottom, -t), Vector3.Forward);
        OutlineQuad(tool, new Vector3(t, t, -t), new Vector3(t, t, 0f), new Vector3(t, bottom, 0f), new Vector3(t, bottom, -t), Vector3.Right);
        OutlineQuad(tool, new Vector3(0f, OutlineLift, -t), new Vector3(t, OutlineLift, -t), new Vector3(t, OutlineLift, 0f), new Vector3(0f, OutlineLift, 0f), Vector3.Down);
        return tool.Commit();
    }

    /// <summary>描边四边形：按 <paramref name="front"/> 定绕序（Godot 从正面看顺时针），法线即 <paramref name="front"/>（描边不受光，法线只为完整）。</summary>
    public static void OutlineQuad(SurfaceTool tool, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 front)
    {
        OutlineTri(tool, a, b, c, front);
        OutlineTri(tool, a, c, d, front);
    }

    private static void OutlineTri(SurfaceTool tool, Vector3 a, Vector3 b, Vector3 c, Vector3 front)
    {
        bool counterClockwise = (b - a).Cross(c - a).Dot(front) > 0f;
        foreach (Vector3 v in counterClockwise ? new[] { a, c, b } : new[] { a, b, c })
        {
            tool.SetNormal(front);
            tool.AddVertex(v);
        }
    }

    /// <summary>
    /// 某网格的反向外壳（同网格只算一次）：顶点先按位置焊接、法线取各面按面积加权的平均（平直着色的硬边不再裂开），再沿平均法线外推
    /// <paramref name="push"/>（按轴给：实例若非等比缩放，在这里按缩放的倒数补偿，外推后的世界厚度才均匀）。三角面绕序同本体，配 <see cref="ReliefOutline"/> 只画背面。
    /// </summary>
    public static ArrayMesh HullOf(Mesh mesh, Vector3 push)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        if (Hulls.TryGetValue(mesh, out ArrayMesh? cached))
        {
            return cached;
        }

        var triangles = new List<Vector3>();
        for (int surface = 0; surface < mesh.GetSurfaceCount(); surface++)
        {
            global::Godot.Collections.Array arrays = mesh.SurfaceGetArrays(surface);
            Vector3[] vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            int[] indices = arrays[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.Nil ? [] : arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            if (indices.Length == 0)
            {
                triangles.AddRange(vertices);
            }
            else
            {
                triangles.AddRange(indices.Select(i => vertices[i]));
            }
        }

        static (int, int, int) Key(Vector3 p) => ((int)MathF.Round(p.X * 4096f), (int)MathF.Round(p.Y * 4096f), (int)MathF.Round(p.Z * 4096f));
        var normals = new Dictionary<(int, int, int), Vector3>();
        for (int i = 0; i + 2 < triangles.Count; i += 3)
        {
            Vector3 a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
            // Godot 正面为顺时针：(c − a) × (b − a) 朝正面（外侧），模长即两倍面积——按面积加权。
            Vector3 face = (c - a).Cross(b - a);
            foreach (Vector3 p in new[] { a, b, c })
            {
                normals[Key(p)] = normals.GetValueOrDefault(Key(p)) + face;
            }
        }

        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        foreach (Vector3 p in triangles)
        {
            Vector3 n = normals[Key(p)];
            n = n.LengthSquared() > 1e-12f ? n.Normalized() : Vector3.Zero;
            tool.SetNormal(n);
            tool.AddVertex(p + (n * push));
        }

        ArrayMesh hull = tool.Commit();
        Hulls[mesh] = hull;
        return hull;
    }

    /// <summary>取节点树里第一个带网格的 <see cref="MeshInstance3D"/> 的网格与材质，然后释放节点（网格与材质是引用计数资源，留在缓存里）。</summary>
    private static Piece? Take(Node3D root)
    {
        Piece? piece = FirstMesh(root) is { Mesh: { } mesh } instance ? new Piece(mesh, instance.MaterialOverride) : null;
        root.Free();
        return piece;

        static MeshInstance3D? FirstMesh(Node node)
        {
            foreach (Node child in node.GetChildren())
            {
                if (child is MeshInstance3D { Mesh: not null } found)
                {
                    return found;
                }

                if (FirstMesh(child) is { } deeper)
                {
                    return deeper;
                }
            }

            return null;
        }
    }

    /// <summary>单网格部件的节点：根节点下一个名为 Mesh 的 MeshInstance3D，单位变换（节点名写死，导出产物不带进程内自增序号）。</summary>
    private static Node3D Single(string name, ArrayMesh mesh, StandardMaterial3D material)
    {
        var root = new Node3D { Name = name };
        root.AddChild(new MeshInstance3D { Name = "Mesh", Mesh = mesh, MaterialOverride = material });
        return root;
    }

    /// <summary>中性白材质（打开顶点色）：由 BoardView 覆盖材质的部件导出时带这一份，加载后被换成按底色共用的那一份。</summary>
    private static StandardMaterial3D NeutralMaterial()
    {
        StandardMaterial3D material = Visuals.Matte(Colors.White);
        material.VertexColorUseAsAlbedo = true;
        return material;
    }

    /// <summary>侧面的内置材质：沿用现有侧面色（土色 / 岩灰），打开顶点色让色带读出来。</summary>
    private static StandardMaterial3D SideMaterial(Color color)
    {
        StandardMaterial3D material = Visuals.Matte(color);
        material.VertexColorUseAsAlbedo = true;
        return material;
    }

    /// <summary>给所有程序部件与导出快照使用同一套新材质；不改棋子所用的 LowPoly 源材质。</summary>
    private static Node3D Themed(string kind, Node3D root, int variant)
    {
        Paint(root);
        if (kind == "rock" || kind == "ruins")
        {
            // 只有障碍格有高于格面的晶簇；它们本来不可落子，晶簇保持在原有障碍高度内。
            float x = kind == "rock" ? -0.14f : 0.24f;
            float z = kind == "rock" ? 0.10f : -0.04f;
            float y = kind == "rock" ? 0.27f : 0.08f;
            var crystal = new MeshInstance3D
            {
                Name = "Crystal",
                Mesh = LowPolyMesh.Frustum(0.043f, 0f, kind == "rock" ? 0.13f : 0.17f, 5, 0.98f,
                    yaw: LowPolyMesh.Unit(variant + 1701, 0) * Mathf.Tau, bottomCap: true),
                MaterialOverride = SideMaterial(kind == "rock" ? ArtCrystal : ArtGold),
                Position = new Vector3(x, y, z),
            };
            root.AddChild(crystal);
        }
        else if (kind == "fence")
        {
            root.AddChild(new MeshInstance3D
            {
                Name = "Finial",
                Mesh = LowPolyMesh.BeveledSlab(new Vector3(0.045f, 0.008f, 0.045f), 0.002f, 1f, top: 0.303f),
                MaterialOverride = SideMaterial(ArtGold),
            });
        }
        else if (kind == "bridge")
        {
            // 绳栏之后扶手不再是一根直木，金饰改成六根立柱的柱顶小金帽（角墩顶 0.122 → 帽顶 0.13，中柱顶 0.112 → 0.12），仍不超出改前包围盒。
            var gilding = new List<(ArrayMesh, Transform3D)>();
            foreach ((float x, float z, float top, float size) in LowPoly.BridgePostTops)
            {
                gilding.Add((LowPolyMesh.BeveledSlab(new Vector3(size, 0.008f, size), 0.002f, 0.98f, top: top + 0.008f, sideShade: 0.94f),
                    new Transform3D(Basis.Identity, new Vector3(x, 0f, z))));
            }

            root.AddChild(new MeshInstance3D
            {
                Name = "Gilding",
                Mesh = LowPolyMesh.Merge(gilding),
                MaterialOverride = SideMaterial(ArtGold),
            });
        }

        return root;

        void Paint(Node node)
        {
            foreach (Node child in node.GetChildren())
            {
                if (child is MeshInstance3D { MaterialOverride: StandardMaterial3D original } mesh)
                {
                    var material = (StandardMaterial3D)original.Duplicate();
                    material.AlbedoColor = ArtColor(kind, mesh.Name, original.AlbedoColor);
                    mesh.MaterialOverride = material;
                }

                Paint(child);
            }
        }
    }

    private static Color ArtColor(string kind, string part, Color original) => kind switch
    {
        "rock" => part == "Shade" ? ArtDarkStone : ArtStone,
        "ruins" => part == "Shade" ? ArtDarkStone : ArtIvory,
        "pines" => part == "Trunk" ? ArtWood : part == "CanopyDusk" ? ArtViolet
            : part == "CanopyLight" ? ArtLightTeal : ArtTeal,
        "trees" => part == "Trunk" ? ArtWood : ArtTeal,
        "desert" => part == "Cactus" ? ArtTeal : part == "Bone" ? ArtIvory : ArtDarkStone,
        "marsh" => part == "Puddle" ? ArtWater : ArtLightTeal,
        "crag" => part == "Rim" ? ArtStone.Lightened(0.13f) : ArtDarkStone,
        "rock_slab" => part == "Slab" ? Visuals.TileRock.Lightened(0.10f) : Visuals.RockShade,
        "shallows" => part == "Pebble" ? ArtStone.Lightened(0.24f) : ArtLightTeal.Lightened(0.45f),
        "fence" => ArtWood,
        "bridge" => part == "Deck" ? ArtDeck : part == "Rope" ? ArtIvory : ArtWood,
        "grass" => part == "BladesLight" ? ArtLightTeal : ArtTeal,
        "crystal" => part switch { "Base" => ArtStone, "Shade" => ArtDarkStone, "Glow" => ArtCrystalLight, _ => ArtCrystal },
        "brazier" => part switch { "Shade" => ArtDarkStone, "Ember" => ArtEmber, "Flame" => ArtFlame, _ => ArtStone },
        "arch" => part == "Shade" ? ArtDarkStone : ArtStone,
        "chest" => part switch { "Lid" => ArtDeck, "Band" => ArtGold, "Shade" => ArtDarkStone, _ => ArtWood },
        // map-surface 裁决 4：小石块的浅石比 ArtStone 再压一档——淡紫石地砖（188,180,198）上 ArtStone 几乎看不见；花色只按瓣的部件名分。
        "pebble" => part == "Shade" ? ArtDarkStone : ArtStone.Darkened(0.12f),
        "flower" => part switch { "Stem" => ArtTeal, "Heart" => ArtGold, "PetalPink" => ArtBlossom, "PetalYellow" => ArtButter, _ => ArtIvory },
        "stele" => part switch { "Cap" => ArtGold, "Shade" => ArtDarkStone, _ => ArtStone },   // relic-sites 裁决 10：石材碑身，稀有档金顶
        _ => original,
    };

    private static StandardMaterial3D? _runeMaterial;

    /// <summary>符文环材质（全图共用一份）：白底、打开顶点色，颜色全由 <see cref="RuneRingMesh"/> 的顶点色给出。chibi-world 段 ③：哑光改卡通分阶（<see cref="Visuals.ToonVertex"/>），与地块同一套。</summary>
    public static StandardMaterial3D RuneMaterial => _runeMaterial ??= Visuals.ToonVertex(Colors.White);

    /// <summary>
    /// 中立平台的符文环（map-restyle 段C）：贴在平台顶面的薄片——外圈紫晶色宽带、内圈古金细带、两带之间八道短刻与四枚开口朝外的 V 形符文（chibi-world 段 ③：深石色改墨色 Visuals.OutlineInk）、
    /// 中心一圈六边形紫晶细带，全是顶点着色的贴地 Ribbon（y 0.0035–0.0045：高于地砖角饰 0.0015、低于平台格线 0.006 与一切标记）。
    /// 半径由 BoardView 按平台尺寸给；每段只在 <paramref name="keep"/>（段中点相对平台中心的偏移）认为底下是本层平地时才建——河面 / 棋盘内岩石上方不留悬空碎段。
    /// 参数随平台变化，所以这一件不进 <see cref="All"/>、不导出快照。
    /// </summary>
    public static ArrayMesh RuneRingMesh(float radius, Func<Vector3, bool> keep)
    {
        ArgumentNullException.ThrowIfNull(keep);
        const float bandY = 0.0035f, glyphY = 0.0045f;
        var parts = new List<(ArrayMesh, Transform3D)>();
        void Polyline(IReadOnlyList<Vector3> points, float width, Color tint)
        {
            for (int i = 0; i + 1 < points.Count; i++)
            {
                if (keep((points[i] + points[i + 1]) * 0.5f))
                {
                    parts.Add((LowPolyMesh.Ribbon([points[i], points[i + 1]], width, tint: tint), Transform3D.Identity));
                }
            }
        }

        static Vector3[] Circle(float r, int sides, float y, float phase)
        {
            var ring = new Vector3[sides + 1];
            for (int k = 0; k <= sides; k++)
            {
                float a = phase + (Mathf.Tau * (k % sides) / sides);
                ring[k] = new Vector3(MathF.Cos(a) * r, y, MathF.Sin(a) * r);
            }

            return ring;
        }

        Polyline(Circle(radius, 48, bandY, 0f), 0.10f, ArtCrystal);
        Polyline(Circle(radius * 0.80f, 40, bandY, 0f), 0.05f, ArtGold);
        Polyline(Circle(radius * 0.22f, 6, bandY, Mathf.Pi / 6f), 0.05f, ArtCrystal);
        for (int k = 0; k < 8; k++)
        {
            float a = Mathf.Tau * k / 8f;
            var dir = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
            Polyline([(dir * (radius * 0.85f)) + new Vector3(0f, glyphY, 0f), (dir * (radius * 0.95f)) + new Vector3(0f, glyphY, 0f)], 0.04f, Visuals.OutlineInk);
        }

        for (int k = 0; k < 4; k++)
        {
            float a = Mathf.Tau * (k + 0.5f) / 4f;
            var dir = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
            var side = new Vector3(-dir.Z, 0f, dir.X);
            var lift = new Vector3(0f, glyphY, 0f);
            Vector3 tip = (dir * (radius * 0.42f)) + lift;
            Vector3 left = (dir * (radius * 0.64f)) - (side * (radius * 0.08f)) + lift;
            Vector3 right = (dir * (radius * 0.64f)) + (side * (radius * 0.08f)) + lift;
            Polyline([left, tip, right], 0.04f, Visuals.OutlineInk);
        }

        return LowPolyMesh.Merge(parts);
    }

    private static ArrayMesh TileTopMesh(int variant)
    {
        // 短刻线留在地砖边角，格心保持清晰。
        int v = Wrap(variant, TileTop.Variants);
        var parts = new List<(ArrayMesh, Transform3D)>
        {
            (LowPolyMesh.BeveledSlab(new Vector3(BoardGeometry.TileSize, BoardGeometry.TileHeight, BoardGeometry.TileSize),
                TileBevel, 0.99f, seed: 101 + v, facetJitter: 0.025f, sideShade: 0.91f), Transform3D.Identity),
        };
        float corner = BoardGeometry.TileSize * 0.34f;
        float length = BoardGeometry.TileSize * 0.075f;
        for (int i = 0; i < 2; i++)
        {
            float sign = i == 0 ? 1f : -1f;
            float x = sign * corner;
            float z = (((v & 1) == 0) ? sign : -sign) * corner;
            parts.Add((LowPolyMesh.Ribbon([new Vector3(x - length * 0.5f, 0.0015f, z),
                new Vector3(x + length * 0.5f, 0.0015f, z)], 0.008f, shade: 0.82f, minShade: 0.8f), Transform3D.Identity));
        }
        return LowPolyMesh.Merge(parts);
    }

    /// <summary>缓坡：两级土台（土沿内收 0.05，没有岩缝），土体两条色带 0.86 / 0.94——比崖壁柔和，仍读作"坡"。</summary>
    private static ArrayMesh SideSlopeMesh(int variant) => LowPolyMesh.Strata(
        new Vector3(BoardGeometry.CellSize, BoardGeometry.LayerHeight, BoardGeometry.CellSize),
        bands: 2, jitter: 0.012f, seed: 201 + Wrap(variant, SideSlope.Variants), lip: 0.05f, ledges: 2, bodyShades: [0.86f, 0.94f]);

    /// <summary>
    /// 崖壁：两级石台，每级一圈与格边齐平的亮岩沿（1.0），沿下岩体内收并压暗到 0.62 / 0.76（段A 定的明暗差），竖向节理与岩缝由 Strata 的内凹保留。
    /// 单一 surface 以顶点色区分岩沿和岩体，既保留共享材质也不增加每格绘制。第二道岩沿顶在 −0.155，TerrainShadow 的底级踏面（−0.18）贴在它正面。
    /// </summary>
    private static ArrayMesh SideCliffMesh(int variant) => LowPolyMesh.Strata(
        new Vector3(BoardGeometry.CellSize, BoardGeometry.LayerHeight, BoardGeometry.CellSize),
        bands: 2, jitter: 0.03f, seed: 301 + Wrap(variant, SideCliff.Variants), lip: 0.08f, crevice: 0.09f, ledges: 2, bodyShades: [0.62f, 0.76f]);

    private static ArrayMesh LinerMesh() => LowPolyMesh.BeveledSlab(
        new Vector3(BoardGeometry.CellSize, LinerThickness, BoardGeometry.CellSize), 0f, 1f, top: LinerThickness * 0.5f);

    /// <summary>
    /// 泡沫带网格：x ∈ ±0.495（两端离格角 0.005，与相邻那条带的端面不共面），外沿贴格边 z = 0，沿边 8 段；
    /// 浅滩带在下（顶 −0.082，内沿 0.07–0.10 按散列起伏，亮度 0.90），泡沫带叠在上（顶 −0.068，内沿 0.035–0.065，亮度 1），
    /// 泡沫内沿再压一条更亮的细线。两条带底都在 −0.10，没入水面（−0.092）。
    /// </summary>
    private static ArrayMesh BankLipMesh(int variant)
    {
        int seed = 401 + Wrap(variant, BankLip.Variants);
        const float end = 0.495f, bottom = -0.10f, foamTop = -0.068f, shoalTop = -0.082f;
        const int segments = 8;
        var parts = new List<(ArrayMesh, Transform3D)>();
        var foamInner = new List<Vector3>();
        foreach ((float top, float near, float far, float shade, int salt) in new[] { (shoalTop, 0.07f, BankLipWidth, 0.90f, 0), (foamTop, 0.035f, 0.065f, 1f, 50) })
        {
            var outer = new List<Vector3>();
            var inner = new List<Vector3>();
            for (int i = 0; i <= segments; i++)
            {
                float x = Mathf.Lerp(-end, end, i / (float)segments);
                // 两端收窄一点：相邻两条带在格角处相遇时不互相穿插成尖角。
                float taper = i == 0 || i == segments ? 0.7f : 1f;
                float width = Mathf.Lerp(near, far, LowPolyMesh.Unit(seed, salt + i)) * taper;
                outer.Add(new Vector3(x, top, 0f));
                inner.Add(new Vector3(x, top, width));
            }

            parts.Add((LowPolyMesh.Band(outer, inner, top - bottom, shade, shade * 0.93f), Transform3D.Identity));
            if (salt > 0)
            {
                foamInner.AddRange(inner.Select(p => new Vector3(p.X, foamTop + 0.002f, p.Z - 0.006f)));
            }
        }

        parts.Add((LowPolyMesh.Ribbon(foamInner, 0.012f, shade: 1f, minShade: 1f), Transform3D.Identity));
        return LowPolyMesh.Merge(parts);
    }

    /// <summary>
    /// 石沿网格：第 v 档沿边排 v + 1 块倒角石（总长 <see cref="RimLength"/>，分块点按散列错开、块间留 0.012 的缝），z ∈ [−<see cref="RimOverhang"/>, <see cref="RimDepth"/>]；
    /// 顶面 ≤ <see cref="RimRise"/>（各块按散列再低 0–0.012），底在 −0.14（底座厚 0.12，即探到底座底面之下 0.02）。
    /// </summary>
    private static ArrayMesh RimMesh(int variant)
    {
        int v = Wrap(variant, Rim.Variants);
        int seed = 501 + v;
        const float half = RimLength * 0.5f, gap = 0.006f, bottom = -0.14f;
        float[] cuts = v switch
        {
            0 => [],
            1 => [LowPolyMesh.Signed(seed, 0) * 0.18f],
            _ => [-0.17f + (LowPolyMesh.Signed(seed, 0) * 0.06f), 0.17f + (LowPolyMesh.Signed(seed, 1) * 0.06f)],
        };
        float[] edges = [-half, .. cuts, half];
        var parts = new List<(ArrayMesh, Transform3D)>();
        for (int i = 0; i + 1 < edges.Length; i++)
        {
            float from = edges[i] + (i > 0 ? gap : 0f), to = edges[i + 1] - (i + 2 < edges.Length ? gap : 0f);
            float top = RimRise - (0.012f * LowPolyMesh.Unit(seed, 10 + i));
            float depth = RimDepth + RimOverhang;
            ArrayMesh stone = LowPolyMesh.BeveledSlab(new Vector3(to - from, top - bottom, depth), 0.03f, 0.97f,
                seed: seed + (i * 7), facetJitter: 0.03f, top: top, sideShade: 0.94f);
            parts.Add((stone, new Transform3D(Basis.Identity, new Vector3((from + to) * 0.5f, 0f, (depth * 0.5f) - RimOverhang))));

            // 古金 V 字短铭文压在石沿顶面的中段；它与石块合成一个网格，不增加节点和绘制调用。
            float mid = (from + to) * 0.5f;
            float glyphHalf = Math.Min(0.055f, (to - from) * 0.22f);
            Vector3[] rune =
            [
                new(mid - glyphHalf, top + 0.002f, 0.08f),
                new(mid, top + 0.002f, 0.125f),
                new(mid + glyphHalf, top + 0.002f, 0.08f),
            ];
            parts.Add((LowPolyMesh.Ribbon(rune, 0.011f, tint: new Color(0.90f, 0.82f, 0.60f)), Transform3D.Identity));
        }

        return LowPolyMesh.Merge(parts);
    }

    /// <summary>亮条网格：x ∈ ±0.5、y ∈ [0, 0.03]、z ∈ [0, 0.07]（与改前描边盒逐值同包围盒），顶边倒角 0.008、侧面亮度 0.92。</summary>
    private static ArrayMesh ZoneStripMesh()
    {
        const float width = 0.07f, height = 0.03f;
        ArrayMesh strip = LowPolyMesh.BeveledSlab(new Vector3(BoardGeometry.CellSize, height, width), 0.008f, 1f, top: height, sideShade: 0.92f);
        return LowPolyMesh.Merge([(strip, new Transform3D(Basis.Identity, new Vector3(0f, 0f, width * 0.5f)))]);
    }

    /// <summary>边框网格：x ∈ ±0.5、y ∈ [0, 0.065]、z ∈ ±0.065，顶边倒角 0.015，顶面四个三角面按档散列带 ±2% 色差，侧面亮度 0.92。</summary>
    private static ArrayMesh PlateFrameMesh(int variant)
    {
        var parts = new List<(ArrayMesh, Transform3D)>
        {
            (LowPolyMesh.BeveledSlab(new Vector3(BoardGeometry.CellSize, 0.065f, 0.13f), 0.015f, 1f,
                seed: 701 + Wrap(variant, PlateFrame.Variants), facetJitter: 0.04f, top: 0.065f, sideShade: 0.92f), Transform3D.Identity),
        };
        foreach (float z in new[] { -0.032f, 0.032f })
        {
            parts.Add((LowPolyMesh.Ribbon([new Vector3(-0.43f, 0.0665f, z), new Vector3(0.43f, 0.0665f, z)],
                0.009f, shade: 0.70f, minShade: 0.68f), Transform3D.Identity));
        }

        return LowPolyMesh.Merge(parts);
    }

    /// <summary>转角件网格：x、z ∈ ±0.07，y ∈ [0, 0.07]，顶边倒角 0.02。</summary>
    private static ArrayMesh PlateCornerMesh() => LowPolyMesh.BeveledSlab(new Vector3(0.14f, 0.07f, 0.14f), 0.02f, 1f, top: 0.07f, sideShade: 0.92f);

    /// <summary>
    /// 岩层网格（单位块）：外廓是四角切去 0.035 的八边形，长边各分 4 段；自上而下 4 圈（3 条色带），每圈向内收 taper × 圈序 / 3（底圈收到 0.46），
    /// 中间两圈的段点按散列再向内凹 ≤ 0.012（外轮廓不超出顶圈）。顶面不建（压在上一层 / 底座下面），底面封上。
    /// </summary>
    private static ArrayMesh IslandLayerMesh(int variant)
    {
        int seed = 801 + Wrap(variant, IslandLayer.Variants);
        const float chamfer = 0.055f, taper = 0.065f, jitter = 0.018f;
        const int segments = 5, bands = 3;

        // 外廓（顶圈，半边长 0.5）：四条长边各 segments + 1 个点，相邻两边之间那一小段即切角。
        var outline = new List<Vector2>();
        Vector2[] corners = [new(-0.5f, -0.5f), new(0.5f, -0.5f), new(0.5f, 0.5f), new(-0.5f, 0.5f)];
        for (int side = 0; side < 4; side++)
        {
            Vector2 a = corners[side], b = corners[(side + 1) % 4];
            Vector2 along = (b - a).Normalized();
            Vector2 start = a + (along * chamfer), end = b - (along * chamfer);
            for (int c = 0; c <= segments; c++)
            {
                outline.Add(start.Lerp(end, c / (float)segments));
            }
        }

        var rings = new List<Vector3[]>();
        var shades = new List<float>();
        for (int r = 0; r <= bands; r++)
        {
            float scale = 1f - (2f * taper * r / bands);
            var ring = new Vector3[outline.Count];
            for (int i = 0; i < outline.Count; i++)
            {
                bool rough = r > 0 && r < bands && (i % (segments + 1)) is > 0 and < segments;
                float dent = rough ? jitter * LowPolyMesh.Unit(seed, (r * 100) + i) * 2f : 0f;
                Vector2 p = outline[i] * (scale - dent);
                ring[i] = new Vector3(p.X, -r / (float)bands, p.Y);
            }

            rings.Add(ring);
            if (r < bands)
            {
                shades.Add(1f - (0.025f * r) - (0.01f * LowPolyMesh.Unit(seed, 900 + r)));
            }
        }

        return LowPolyMesh.Loft(rings, shades, capBottom: true);
    }

    /// <summary>
    /// 垂岩网格（单位长倒锥）：顶圈 y = 1、半径 1；中段两圈 y = 0.62 / 0.30、半径 0.58 / 0.27，按散列在 ±0.08 内横向歪斜、各点径向抖 ±12%；尖在原点。
    /// 0、2 档五棱，1、3 档六棱。顶面封上（贴着岩层底面，几乎看不见）。
    /// </summary>
    private static ArrayMesh IslandSpikeMesh(int variant)
    {
        int v = Wrap(variant, IslandSpike.Variants);
        int seed = 901 + v;
        int sides = 6 + (v & 1);
        (float Y, float Radius, float Lean)[] profile = [(1f, 1f, 0f), (0.68f, 0.67f, 0.055f), (0.32f, 0.31f, 0.055f), (0f, 0f, 0f)];
        var rings = new List<Vector3[]>();
        for (int r = 0; r < profile.Length; r++)
        {
            (float y, float radius, float lean) = profile[r];
            var offset = new Vector2(LowPolyMesh.Signed(seed, 50 + r) * lean, LowPolyMesh.Signed(seed, 60 + r) * lean);
            var ring = new Vector3[sides];
            for (int k = 0; k < sides; k++)
            {
                float angle = (2f * MathF.PI * k / sides) + (LowPolyMesh.Signed(seed, 70) * 0.3f);
                float rr = radius * (1f + (0.12f * LowPolyMesh.Signed(seed, (r * 10) + k)));
                ring[k] = new Vector3(offset.X + (MathF.Cos(angle) * rr), y, offset.Y + (MathF.Sin(angle) * rr));
            }

            rings.Add(ring);
        }

        return LowPolyMesh.Loft(rings, [1f, 0.96f, 0.93f], capTop: true);
    }

    /// <summary>云团网格：多面扁团（经线 8 / 9 / 7 条，径向抖 ±10%），半径约 1、厚约 0.55，各档横向略拉长、错开。</summary>
    private static ArrayMesh CloudMesh(int variant)
    {
        int v = Wrap(variant, Cloud.Variants);
        Vector3 stretch = v switch
        {
            0 => new Vector3(1.04f, 0.275f, 0.96f),
            1 => new Vector3(0.98f, 0.29f, 1.02f),
            _ => new Vector3(1.08f, 0.26f, 0.92f),
        };
        return LowPolyMesh.FacetRock(1f, v switch { 0 => 8, 1 => 9, _ => 7 }, 0.10f, 1001 + v, stretch);
    }

    /// <summary>浮石节点（<see cref="Islet"/>）：各段都是普通网格子节点（无孙节点、无逐面材质），可整件合批。</summary>
    private static Node3D IsletNode(int variant)
    {
        int v = Wrap(variant, Islet.Variants);
        float width = 0.76f + (0.04f * v);
        float spike = 0.42f + (0.12f * ((v + 1) % 3));
        var root = new Node3D { Name = "Islet" };
        root.AddChild(new MeshInstance3D
        {
            Name = "Turf",
            // 九边形不规则草皮（不是方砖）：半径按散列错开 ±10%。
            Mesh = LowPolyMesh.Patch(width * 0.5f, 9, 0.05f, 1101 + v, 0.10f),
            MaterialOverride = IsletMaterial(0),
            Position = new Vector3(0f, -0.05f, 0f),
        });
        root.AddChild(new MeshInstance3D
        {
            Name = "Soil",
            Mesh = IslandLayerMesh(0),
            MaterialOverride = IsletMaterial(1),
            Transform = new Transform3D(Basis.Identity.Scaled(new Vector3(width * 0.98f, 0.14f, width * 0.98f)), new Vector3(0f, -0.05f, 0f)),
        });
        root.AddChild(new MeshInstance3D
        {
            Name = "Stone",
            Mesh = IslandLayerMesh(1),
            MaterialOverride = IsletMaterial(2),
            Transform = new Transform3D(Basis.Identity.Scaled(new Vector3(width * 0.84f, 0.22f, width * 0.84f)), new Vector3(0f, -0.19f, 0f)),
        });
        root.AddChild(new MeshInstance3D
        {
            Name = "Spike",
            Mesh = IslandSpikeMesh(v),
            MaterialOverride = IsletMaterial(3),
            Transform = new Transform3D(Basis.Identity.Scaled(new Vector3(width * 0.30f, spike, width * 0.30f)), new Vector3(0f, -0.41f - spike, 0f)),
        });
        return root;
    }

    /// <summary>浮岛三档岩色（改前 AddFloatingIsland 的三份材质色）：0 土层、1 岩层、2 深岩。</summary>
    private static Color IslandColor(int tier) => tier switch
    {
        0 => ArtSoil.Darkened(0.10f),
        1 => ArtStone.Darkened(0.11f),
        _ => ArtDarkStone.Darkened(0.18f),
    };

    /// <summary>打开顶点色的哑光材质（浮岛部件内置）。</summary>
    private static StandardMaterial3D VertexMaterial(Color color, float roughness)
    {
        StandardMaterial3D material = Visuals.Matte(color, roughness);
        material.VertexColorUseAsAlbedo = true;
        return material;
    }

    /// <summary>云团材质：不受光的浅暮紫半透明色（Visuals.Flat，α 0.55），打开顶点色（顶点色 α 恒 1，乘出来仍是 0.55）。</summary>
    private static StandardMaterial3D CloudMaterial()
    {
        StandardMaterial3D material = Visuals.Flat(new Color(0.95f, 0.93f, 0.99f, 0.55f));
        material.VertexColorUseAsAlbedo = true;
        return material;
    }

    private static int Wrap(int variant, int variants) => ((variant % variants) + variants) % variants;

    private static PackedScene? SceneOf(Kind kind, int variant)
    {
        string path = $"{Directory}/{kind.FileName(variant)}";
        if (!Cache.TryGetValue(path, out PackedScene? scene))
        {
            scene = ResourceLoader.Exists(path) ? ResourceLoader.Load<PackedScene>(path) : null;
            Cache[path] = scene;
        }

        return scene;
    }
}
