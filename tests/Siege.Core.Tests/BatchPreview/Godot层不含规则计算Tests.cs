using System.Text.RegularExpressions;
using static Siege.Core.Tests.PresentationFixtures;

namespace Siege.Core.Tests.BatchPreview;

/// <summary>
/// 强制回归（implement 2.2 / 6.3、tactical-ui D2、coordinates.md「映射唯一」）：<b>Godot 表现层</b>的源码守门。
/// </summary>
/// <remarks>
/// <para>裁决 10：<c>src/godot/</c> 用独立解决方案，不进 <c>siege.sln</c>，<c>dotnet test</c> 不依赖 Godot SDK——
/// 所以 <see cref="UI层不含规则计算Tests"/> 的 IL 扫描扫不到它（那条只扫 <c>Siege.Presentation</c>）。
/// 本类改用<b>源码文本</b>扫描补上这个缺口：Godot 侧不得调用规则计算入口、不得读他人私有手牌、
/// 不得在 <c>BoardGeometry</c> 之外写第二份坐标映射。</para>
/// <para>文本扫描是弱手段（能被改写绕过），但它抓的是"随手多写一份"这类真实事故，而这类事故此前<b>零守门</b>：
/// check 阶段实做的变异（把 <c>BoardView.DrawPieces</c> 的 <c>BoardGeometry.Center</c> 换成本地写反 Z 的第二份公式）
/// 在 <c>--build-solutions</c> 与 <c>--auto-demo</c> 下构建零警告、终局输出逐字相同、退出码 0，只有人眼看截图才能发现。</para>
/// </remarks>
public class Godot层不含规则计算Tests
{
    private static (string Name, string Text)[] Scripts()
    {
        string dir = Path.Combine(RepoRoot(), "src", "godot", "scripts");
        Assert.True(Directory.Exists(dir), dir);
        return [.. Directory.GetFiles(dir, "*.cs").Order().Select(f => (Path.GetFileName(f), File.ReadAllText(f)))];
    }

    /// <summary>样本口径下界：路径写错 / 扫到空目录时，下面所有"不含"断言都会恒真。</summary>
    private static (string Name, string Text)[] NonEmptyScripts()
    {
        (string Name, string Text)[] scripts = Scripts();
        Assert.True(scripts.Length >= 10, $"只扫到 {scripts.Length} 个脚本");
        Assert.True(scripts.Sum(s => s.Text.Length) >= 50_000, $"只扫到 {scripts.Sum(s => s.Text.Length)} 字符");
        return scripts;
    }

    [Fact]
    public void Godot层不调用规则计算入口()
    {
        // D2 / 裁决 9：棋串、气、军势、覆盖、提子、先手值一律由 Core 富预演与公开快照给出，Godot 只渲染。
        // 变异验证 M-G1（check 阶段实做）：BoardView.DrawLiberties 里加一行 `_ = Siege.Core.Scoring.CoverageMap.Compute(...)` → 本测试红 1。
        string[] forbidden =
        [
            "PowerCalculator", "CoverageMap", "BatchRehearsal", "BatchPreviewBuilder", "LibertySnapshot",
            "CaptureResolver", "FinalStandings", "Adjacency", "MapValidator", "RelicSpawner", "RelicEffects", "InitiativeOrder",
            ".GroupAt(", ".LibertiesOf(", ".AllGroups(", ".GroupsOf(", ".IsCaptured(", ".RemoveStones(", ".Apply(",
            // terrain-model：几何邻居 / 气边 / 覆盖关系三个导出入口，Godot 层不得自算邻接或地形过滤
            ".Neighbors(", ".LibertyNeighbors(", ".CoverageTargets(", ".EyeNeighbors(",   // fence-eye-rule 1.1：眼边同样只供规则层
            // 高地加值的唯一实现入口。只禁调用形态——GroupPowerView.HighGroundBonus 属性是合法读数。
            // 变异验证（scoring-sites 段 B）M-B8：BoardView 里改调 `PieceEffects.HighGroundBonus(null!, null!)` → 本测试红 1。
            "PieceEffects", ".HighGroundBonus(",
            // artisan-terrain-edit 4.3：改造合法性与地形写入口的入口名。Godot 侧的可改造目标一律来自
            // PreviewPresentation.ArtisanEdits（Core 富预演 → 表现层），地形改动一律由规则层结算后经默认棋盘视图带过来。
            // 只禁带点的调用形态：TerrainEdit / TerrainEditKind 是值类型与枚举，Godot 读它们合法，且都不含下列子串。
            // 变异验证 M-SC5（实做，4.3 点名的那一条）：BoardView.DrawPreview 加一行
            //   `if (_width < 0) { _ = Siege.Core.Board.TerrainEditRules.LegalTargets(null!, default); }` → 本测试红 1。
            "TerrainEditRules.", "TerrainWriter.", "ApplyTerrainEdits",
            // life-shape 3.4：活形状态、眼空间与禁入格一律经 Siege.Presentation 视图模型（LibertyGroupView.Life / BoardCellView.LifeForbiddenBy / HoverReadout）到达，
            // Godot 侧 MUST NOT 直接碰活形报告——既不调 Analyze 重算，也不读公开视图里的 LifeShapeReport（否则就是在引擎层再写一份"谁的禁入"判断）。
            "LifeShapeReport", ".LifeShape.",
            // simul-unit-redesign Stage 3：新玩法动态场域重算、协同改地、动态围杀、势力计算与蓝图差分一律只在 Core；
            // Godot 侧只消费 SimulFieldOverlayView / SimulBlueprintDiff / SimulSettlementPlan，绝不自算场域或改地。
            "SimulFieldMap.Compute", "SimulTerraformResolver.", "SimulCaptureResolver.", "SimulPowerCalculator.",
            "SimulBlueprintPreview.Compute", "ApplySimulTerraforms",
            "SimulRules.Validate", "SimulRules.ResolveConflicts", "SimulRules.ProjectAlone",
        ];

        string[] violations =
        [
            .. NonEmptyScripts()
                .SelectMany(s => forbidden.Where(f => s.Text.Contains(f, StringComparison.Ordinal)).Select(f => $"{s.Name}: {f}"))
                .Order(),
        ];

        Assert.Empty(violations);
    }

    [Fact]
    public void Godot层不读他人私有信息()
    {
        // §13.2 / D1：Godot 侧只能取本机玩家的私有视图；他人的手牌数量、征募面板、暂放批次一律经公开世界，取不到。
        // 变异验证 M-G2（check 阶段实做）：MatchSession.BuildWorld 里把 `AccessFor(Me)` 改为 `AccessFor(Match.CurrentPlayer!.Value)` → 本测试红 1。
        string[] violations =
        [
            .. NonEmptyScripts().SelectMany(s => Forbidden(s).Select(v => $"{s.Name}: {v}")).Order(),
        ];

        Assert.Empty(violations);

        static IEnumerable<string> Forbidden((string Name, string Text) script)
        {
            foreach (System.Text.RegularExpressions.Match m in Regex.Matches(script.Text, @"AccessFor\(([^)]*)\)", RegexOptions.None, TimeSpan.FromSeconds(5)))
            {
                if (m.Groups[1].Value != "Me")
                {
                    yield return m.Value;
                }
            }

            foreach (string token in new[] { ".Debug.", "PrivateViewOf(", "Hands.Records", "Relics.Generation", "ExportState(" })
            {
                if (script.Text.Contains(token, StringComparison.Ordinal))
                {
                    yield return token;
                }
            }
        }
    }

    [Fact]
    public void 坐标映射在Godot侧唯一()
    {
        // coordinates.md「映射唯一」：围棋记法坐标 ↔ 3D 世界位置只有 BoardGeometry 一份实现，别处一律调用它。
        // 判据取换算的两个语法特征：居中偏移 `(width - 1)` / `(height - 1)` 与反算的 `RoundToInt`。
        // 变异验证 M-G3（check 阶段实做）：BoardView.DrawPieces 用本地公式 `(cell.Coord.X - ((_width - 1) * 0.5f))` 代替
        //   BoardGeometry.Center（且 Z 符号写反）→ 本测试红 1；同一变异下 Godot 构建与 --auto-demo 全绿，是本测试存在的理由。
        (string Name, string Text)[] scripts = NonEmptyScripts();
        const string centering = @"(?:width|height|_width|_height)\s*-\s*1";
        const string inverse = @"RoundToInt";

        (string Name, string Text) geometry = scripts.Single(s => s.Name == "BoardGeometry.cs");

        // 反面：判据在唯一实现里确实命中，否则下面的"别处没有"只是规则失效。
        // 10 处的构成：Center 的 x / z 各一处，Nearest（世界 → 格反算本体，TryFromWorld 与 NearestCell 共用）的 x / y 各一处，
        // board-coordinates 新增的两个标注锚点各取一次边界行列（ColumnLabelAnchor 的 height - 1、RowLabelAnchor 的 width - 1），
        // big-map 段 B / 段 C check 并入的 ClampToBoard（列、行上界各一处——光标格网、插旗预览框与流式注视格共用）与 MinimapCellAt 的北在上翻转（height - 1 − 行）一处，
        // relic-zones 并入的 MinimapImageRow（位图行翻转：地形底图与插旗压暗层共用，原先地形底图在 Minimap.cs 里自写）一处。
        // 这个数字是精确值而非下界：BoardGeometry 每多一处换算都该有人复审一次，确认它不是第二份映射。
        Assert.Equal(10, Regex.Matches(geometry.Text, centering, RegexOptions.None, TimeSpan.FromSeconds(5)).Count);
        Assert.Equal(2, Regex.Matches(geometry.Text, inverse, RegexOptions.None, TimeSpan.FromSeconds(5)).Count);

        string[] second =
        [
            .. scripts.Where(s => s.Name != "BoardGeometry.cs")
                .Where(s => Regex.IsMatch(s.Text, centering, RegexOptions.None, TimeSpan.FromSeconds(5))
                    || Regex.IsMatch(s.Text, inverse, RegexOptions.None, TimeSpan.FromSeconds(5)))
                .Select(s => s.Name)
                .Order(),
        ];

        Assert.Empty(second);

        // 唯一入口确实在被使用（否则"别处没有换算"可能只是别处根本没画棋盘）
        Assert.True(scripts.Count(s => s.Text.Contains("BoardGeometry.", StringComparison.Ordinal)) >= 2);
    }
}
