using System.Text.RegularExpressions;
using Siege.Core.Ai;
using Siege.Core.Board;
using Siege.Core.Board.Maps;
using Siege.Core.Match;
using Siege.Core.PieceRelics;
using Siege.Presentation.MapSelect;
using Siege.Presentation.Settings;
using Siege.Presentation.Text;
using Siege.Presentation.Visibility;

namespace Siege.Core.Tests.MapSelection;

/// <summary>
/// 规格：openspec/specs/map-selection —— Requirement: 首页布局（home-settings 裁决 2–4、13）：玩法卡片各带一行说明、顶部一行随玩法变、地图一行摘要 + 悬停全文；
/// 首页 / 设置页 / 带入面板自己的文案不写"棋盘 / 棋子 / 大回合"（共享文案不动）。「开始」在 1600×900 下完整可见由 <c>--map-select --auto-demo</c> 的设置页第一步核对（图形版不在解决方案里）。
/// </summary>
/// <remarks>
/// 变异验证（home-settings 实跑）：
/// H1 <c>HomePanelText.MapDetail</c> 大图一句改回"前 3 个大回合…" → 「首页文案不含禁用词」红 1；
/// H2 Hud.MapSelect.cs 里新加一个含"棋盘"的字面量 → 同一测试红 1（源码扫描）；
/// L1 大图摘要的可部署格数改为全部格数 → 「地图摘要读默认视图模型」红 1；
/// H3 <c>Intro</c> 不分玩法（恒返回经典句）→ 「顶部一行随玩法变_玩法卡片各带一行说明」红 1。
/// </remarks>
public class 首页布局Tests
{
    private static readonly Regex Banned = new("棋盘|棋子|大回合", RegexOptions.CultureInvariant);

    private static readonly string Src = Path.Combine(TestPaths.RepoRoot(), "src");

    /// <summary>预览会话（未插旗）的默认视图：小图只有占位，大图是整张基图（与图形版首页同构）。</summary>
    private static DefaultBoardView Preview(string id)
    {
        MapData map = MapCatalog.Resolve(id);
        MatchFlow match = MatchFlow.CreateUnvalidated(
            map, TestMaps.Seed, [.. Enumerable.Range(0, map.MaxPlayers).Select(i => new PlayerId(i))],
            MatchOptions.Immediate with { ContentSet = ContentSet.V1 });
        return MapPreviewInfo.Backdrop(DefaultBoardView.From(match.PublicWorldOf()).ForSeat(match.PublishFor(new PlayerId(0)), null));
    }

    /// <summary>非注释代码行里的字符串字面量。</summary>
    private static IEnumerable<string> Literals(string text) =>
        text.Split('\n')
            .Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal))
            .SelectMany(l => Regex.Matches(l, @"""(?:[^""\\]|\\.)*""").Select(m => m.Value));

    [Fact]
    public void 首页文案不含禁用词()
    {
        // 1) 运行时文案：小图 / 大图的地图摘要与全文、两种玩法的卡片与顶部一行、档案条全部来源 × 预览结果、设置页全部说明、按键一览、命令行用法。
        DefaultBoardView small = Preview("link:1:4");
        DefaultBoardView large = Preview("link:1:4:l");
        Assert.NotEmpty(small.Placeholders);   // 样本口径：两种背景各走到自己的分支
        Assert.Empty(large.Placeholders);
        List<string> shown =
        [
            HomePanelText.Title, HomePanelText.TierLockNote, HomePanelText.IdLine("link:1:4:l"),
            HomePanelText.MapLine(small), HomePanelText.MapDetail(small), HomePanelText.MapLine(large), HomePanelText.MapDetail(large),
            .. MapSelectModel.ModeOptions.Select(HomePanelText.ModeLine),
            .. MapSelectModel.ModeOptions.SelectMany(m => MapSelectModel.TierOptions.Select(t => HomePanelText.Intro(m, t))),
            .. MapSelectModel.ModeOptions.Select(Labels.GameModeName),
            .. MapSelectModel.TierOptions.Select(Labels.TierName),
            .. MapSelectModel.DifficultyOptions.Select(Labels.Difficulty),
            .. Enum.GetValues<RelicProfilePeekStatus>().Select(s => HomePanelText.ProfileStrip(HomeProfileSource.Peek, new RelicProfilePeek(s, 3, 4))),
            .. Enum.GetValues<HomeProfileSource>().Select(s => HomePanelText.ProfileStrip(s, new RelicProfilePeek(RelicProfilePeekStatus.Loaded, 1, 1))),
            .. KeyHelp.Lines, .. SettingsPage.CommandLines("Easy|Standard|Hard|Expert"),
        ];
        foreach (LaunchOverrides launch in new[] { LaunchOverrides.None, new LaunchOverrides(true, true, false), new LaunchOverrides(false, false, true) })
        {
            SettingsView view = SettingsPage.View(GameSettings.Default, launch, null, null, "0.0.0", "Easy|Standard|Hard|Expert");
            shown.AddRange([view.SoundNote, view.CarryNote, view.ProfileLocation, view.StorageNote, view.Version]);
        }

        var pick = new FlagPickModel();
        pick.Bind(MapCatalog.Resolve("link:1:4:l"));
        shown.AddRange([pick.StartText, pick.StartHint, Labels.PlantAndStart]);
        Assert.Empty(shown.Where(t => Banned.IsMatch(t)));

        // 2) 源码字面量：首页 / 设置页 / 带入面板（只取 ShowSupply 那一段）自己写在代码里的文字。
        string[] whole =
        [
            Path.Combine(Src, "Siege.Presentation", "MapSelect", "HomePanelText.cs"),
            .. Directory.EnumerateFiles(Path.Combine(Src, "Siege.Presentation", "Settings"), "*.cs"),
            Path.Combine(Src, "godot", "scripts", "Hud.MapSelect.cs"),
            Path.Combine(Src, "godot", "scripts", "Hud.Settings.cs"),
            Path.Combine(Src, "godot", "scripts", "GameRoot.Settings.cs"),
        ];
        Assert.True(whole.Length >= 8, $"样本口径：只扫到 {whole.Length} 个文件。");
        List<(string File, string Literal)> hits = [.. whole.SelectMany(f => Literals(File.ReadAllText(f)).Select(l => (Path.GetFileName(f), l)))];
        string carry = File.ReadAllText(Path.Combine(Src, "godot", "scripts", "Hud.Carry.cs"));
        int from = carry.IndexOf("public void ShowSupply(", StringComparison.Ordinal);
        int to = carry.IndexOf("public void HideSupply(", StringComparison.Ordinal);
        Assert.True(from > 0 && to > from, "带入面板的 ShowSupply 段没找到。");
        hits.AddRange(Literals(carry[from..to]).Select(l => ("Hud.Carry.cs#ShowSupply", l)));
        Assert.True(hits.Count >= 60, $"样本口径：只扫到 {hits.Count} 个字面量。");
        Assert.Empty(hits.Where(h => Banned.IsMatch(h.Literal)));

        // 反面：禁用词正则确实命中共享文案里的旧说法（共享文案不动）。
        Assert.Matches(Banned, Labels.LargeMapIntro);
        Assert.Matches(Banned, MapPreviewInfo.Of(large));
    }

    [Fact]
    public void 顶部一行随玩法变_玩法卡片各带一行说明()
    {
        // 裁决 3 / 4：两张卡片的说明不同；顶部一行经典按尺寸分两句、新玩法一句（不随尺寸变）；新玩法注明只开小图。
        Assert.NotEqual(HomePanelText.ModeLine(GameMode.Classic), HomePanelText.ModeLine(GameMode.Simul));
        Assert.Contains("只开小图", HomePanelText.ModeLine(GameMode.Simul), StringComparison.Ordinal);
        Assert.NotEqual(HomePanelText.Intro(GameMode.Classic, MapTier.Large), HomePanelText.Intro(GameMode.Classic, MapTier.Small));
        Assert.Equal(HomePanelText.Intro(GameMode.Simul, MapTier.Small), HomePanelText.Intro(GameMode.Simul, MapTier.Large));
        Assert.NotEqual(HomePanelText.Intro(GameMode.Simul, MapTier.Small), HomePanelText.Intro(GameMode.Classic, MapTier.Small));
        Assert.Contains(Labels.PlantAndStart, HomePanelText.Intro(GameMode.Classic, MapTier.Large), StringComparison.Ordinal);
        Assert.Equal(Labels.SimulTierLocked, HomePanelText.TierLockNote);

        // 每段都是一行（卡片说明、顶部一行、地图摘要不换行），全文才多行。
        DefaultBoardView large = Preview("link:1:4:l");
        foreach (string line in MapSelectModel.ModeOptions.Select(HomePanelText.ModeLine)
                     .Concat(MapSelectModel.ModeOptions.SelectMany(m => MapSelectModel.TierOptions.Select(t => HomePanelText.Intro(m, t))))
                     .Append(HomePanelText.MapLine(large)))
        {
            Assert.DoesNotContain('\n', line);
        }

        Assert.Contains('\n', HomePanelText.MapDetail(large));
    }

    [Fact]
    public void 地图摘要读默认视图模型()
    {
        // 小图：画布 × 出生座位数 × 中立平台块数；大图：画布 × 可部署格数 × 中立平台块数（数字由测试内独立数出）。全文以摘要开头，并带上插旗 / 座位布局句。
        DefaultBoardView small = Preview("link:1:4");
        int neutralSmall = small.NeutralPlates.Length;
        Assert.Equal($"{small.Width}×{small.Height} 浮空岛 · 4 个出生座位 · {neutralSmall} 块中立平台", HomePanelText.MapLine(small));
        Assert.StartsWith(HomePanelText.MapLine(small) + "。", HomePanelText.MapDetail(small), StringComparison.Ordinal);
        Assert.Contains(Labels.SeatLayout, HomePanelText.MapDetail(small), StringComparison.Ordinal);

        DefaultBoardView large = Preview("link:1:4:l");
        int playable = 0;
        foreach (BoardCellView cell in large.Cells)
        {
            playable += cell.Terrain == Terrain.Playable ? 1 : 0;
        }

        int plates = large.Boards.Count(b => b.Kind == BoardPlateKind.Public);
        Assert.True(playable > 0 && plates > 0, "样本口径：大图有可部署格与中立平台。");
        Assert.Equal($"{large.Width}×{large.Height} 大陆 · 可部署 {playable} 格 · {plates} 块中立平台", HomePanelText.MapLine(large));
        Assert.Contains(Labels.FlagLayout, HomePanelText.MapDetail(large), StringComparison.Ordinal);
    }
}
