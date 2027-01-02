using Siege.Core.Ai;
using Siege.Core.Board;
using Siege.Core.Board.Maps;
using Siege.Core.Match;
using Siege.Presentation.MapSelect;
using Siege.Presentation.Settings;
using Siege.Presentation.Visibility;

namespace Siege.Core.Tests.MapSelection;

/// <summary>
/// uiux-redesign-v3 单元测试：精选五主题元数据、2×2 / 4×4 战役规模与分区标签、五段链接图标识兼容、
/// 主题混盐生成与规格几何不变性、选图视图模型（主题/规格/回合上限/回退/快速局/重开）、设置往返与默认视图指纹。
/// </summary>
public class 多主题地图与战役规模Tests
{
    [Fact]
    public void 标识兼容_旧三段与s解析为中央圣域2x2_l仍抛_五段与四段往返()
    {
        // 旧三段与 :s → 中央圣域 + 2×2，规范化输出逐字节不变。
        ParsedLinkMapId three = LinkMapId.ParseFull("link:42:4");
        Assert.Equal(new ParsedLinkMapId(42UL, 4, MapTier.Small, MapThemes.CentralSanctuaryId, CampaignScale.Compact2x2), three);
        Assert.Equal("link:42:4", LinkMapId.Normalize("link:42:4"));
        Assert.Equal("link:42:4", LinkMapId.Normalize(" link:042:04:s "));
        Assert.Equal(three, LinkMapId.ParseFull("link:42:4:s"));
        Assert.Equal(three, LinkMapId.ParseFull("link:42:4:S"));

        // 旧大图档 :l 继续报错。
        Assert.Throws<FormatException>(() => LinkMapId.ParseFull("link:42:4:l"));
        Assert.Throws<FormatException>(() => LinkMapId.ParseFull("link:42:4:L"));
        Assert.Throws<FormatException>(() => LinkMapId.Parse("link:42:4:l"));

        // 新五段往返：中央+2×2 规范化为三段，其余输出五段。
        Assert.Equal("link:42:4", LinkMapId.Format(42UL, 4, MapThemes.CentralSanctuaryId, CampaignScale.Compact2x2));
        Assert.Equal("link:42:4", LinkMapId.Normalize("link:42:4:sanctuary:2x2"));
        Assert.Equal("link:42:4:sanctuary:4x4", LinkMapId.Format(42UL, 4, MapThemes.CentralSanctuaryId, CampaignScale.Large4x4));
        Assert.Equal("link:42:4:rivers:4x4", LinkMapId.Format(42UL, 4, MapThemes.TwinRiversId, CampaignScale.Large4x4));
        Assert.Equal("link:42:3:snow:2x2", LinkMapId.Format(42UL, 3, MapThemes.SnowyPassId, CampaignScale.Compact2x2));
        Assert.Equal("link:42:2:desert:4x4", LinkMapId.Format(42UL, 2, MapThemes.DesertOasisId, CampaignScale.Large4x4));

        ParsedLinkMapId five = LinkMapId.ParseFull(" link:042:4:RIVERS:4X4 ");
        Assert.Equal(new ParsedLinkMapId(42UL, 4, MapTier.Small, MapThemes.TwinRiversId, CampaignScale.Large4x4), five);
        Assert.Equal("link:42:4:rivers:4x4", LinkMapId.Normalize(" link:042:4:RIVERS:4X4 "));

        // 只带主题的四段写法（= 2×2）。
        ParsedLinkMapId fourTheme = LinkMapId.ParseFull("link:42:4:snow");
        Assert.Equal(new ParsedLinkMapId(42UL, 4, MapTier.Small, MapThemes.SnowyPassId, CampaignScale.Compact2x2), fourTheme);
        Assert.Equal("link:42:4:snow:2x2", LinkMapId.Normalize("link:42:4:snow"));
        Assert.Equal("link:42:4", LinkMapId.Normalize("link:42:4:sanctuary"));

        // 未知主题或未知规格抛 FormatException，且消息说明合法取值。
        FormatException badTheme = Assert.Throws<FormatException>(() => LinkMapId.ParseFull("link:42:4:volcano:4x4"));
        Assert.Contains("rivers", badTheme.Message, StringComparison.Ordinal);
        FormatException badScale = Assert.Throws<FormatException>(() => LinkMapId.ParseFull("link:42:4:rivers:8x8"));
        Assert.Contains("2x2", badScale.Message, StringComparison.Ordinal);
        Assert.Contains("4x4", badScale.Message, StringComparison.Ordinal);
        Assert.Throws<FormatException>(() => LinkMapId.ParseFull("link:42:4:unknown"));
        Assert.Throws<FormatException>(() => LinkMapId.ParseFull("link:42:4:s:4x4"));

        // 未知主题 / 未定义规模传给 Format 抛 ArgumentOutOfRangeException。
        Assert.Throws<ArgumentOutOfRangeException>(() => LinkMapId.Format(42UL, 4, "no_such_theme", CampaignScale.Compact2x2));
        Assert.Throws<ArgumentOutOfRangeException>(() => LinkMapId.Format(42UL, 4, MapThemes.TwinRiversId, (CampaignScale)99));
    }

    [Fact]
    public void 精选五主题目录齐全且生成行为符合口径()
    {
        // ListFeaturedThemes 返回 5 张且字段齐全。
        var themes = MapCatalog.ListFeaturedThemes();
        Assert.Equal(5, themes.Length);
        Assert.Equal(
            [MapThemes.CentralSanctuaryId, MapThemes.TwinRiversId, MapThemes.SnowyPassId, MapThemes.DesertOasisId, MapThemes.MoltenRiftId],
            themes.Select(t => t.ThemeId));
        Assert.Equal(["sanctuary", "rivers", "snow", "desert", "magma"], themes.Select(t => t.Code));
        Assert.Equal(["中央圣域", "双河夹洲", "雪山隘口", "沙海绿洲", "熔火裂谷"], themes.Select(t => t.DisplayName));
        Assert.All(themes, t =>
        {
            Assert.False(string.IsNullOrWhiteSpace(t.Trait));
            Assert.False(string.IsNullOrWhiteSpace(t.ContestPoint));
            Assert.Equal(t, MapThemes.FindById(t.ThemeId));
            Assert.Equal(t, MapThemes.FindByCode(t.Code));
        });
        Assert.Throws<ArgumentOutOfRangeException>(() => MapThemes.RequireById("unknown_theme"));

        // 中央圣域与旧 Generate(seed, players) 逐格一致（障碍、地表、高度、出生区、标识）。
        const ulong seed = 42UL;
        const int players = 4;
        MapData legacy = LinkMapGenerator.Generate(seed, players);
        MapData sanctuary = LinkMapGenerator.Generate(seed, players, MapThemes.CentralSanctuaryId, CampaignScale.Compact2x2);
        Assert.Equal(legacy.Id, sanctuary.Id);
        Assert.Equal(MapThemes.CentralSanctuaryId, sanctuary.ThemeId);
        Assert.Equal(2, sanctuary.SectorCols);
        Assert.Equal(2, sanctuary.SectorRows);
        Assert.Equal(MapFile.ToJson(legacy), MapFile.ToJson(sanctuary));

        // 五主题同 seed 生成的 MapData.ThemeId / Sector 正确；不同主题间布局或地表存在差异。
        MapData rivers = LinkMapGenerator.Generate(seed, players, MapThemes.TwinRiversId, CampaignScale.Compact2x2);
        MapData snow = LinkMapGenerator.Generate(seed, players, MapThemes.SnowyPassId, CampaignScale.Compact2x2);
        MapData desert = LinkMapGenerator.Generate(seed, players, MapThemes.DesertOasisId, CampaignScale.Compact2x2);
        MapData molten = LinkMapGenerator.Generate(seed, players, MapThemes.MoltenRiftId, CampaignScale.Compact2x2);
        Assert.Equal((MapThemes.TwinRiversId, 2, 2, "link:42:4:rivers:2x2"), (rivers.ThemeId, rivers.SectorCols, rivers.SectorRows, rivers.Id));
        Assert.Equal((MapThemes.SnowyPassId, 2, 2, "link:42:4:snow:2x2"), (snow.ThemeId, snow.SectorCols, snow.SectorRows, snow.Id));
        Assert.Equal((MapThemes.DesertOasisId, 2, 2, "link:42:4:desert:2x2"), (desert.ThemeId, desert.SectorCols, desert.SectorRows, desert.Id));
        Assert.Equal((MapThemes.MoltenRiftId, 2, 2, "link:42:4:magma:2x2"), (molten.ThemeId, molten.SectorCols, molten.SectorRows, molten.Id));

        // 比较同 seed 下不同主题的实际障碍或地表差异（不只看 Id）。
        static string GeometrySignature(MapData m) => string.Join(
            "|",
            m.Obstacles.Order().Select(c => c.ToNotation()).Concat(
                m.AllCoords().Select(c => $"{c.X},{c.Y}:{m.HeightAt(c)}:{(int)m.SurfaceAt(c)}")));
        string sigSanctuary = GeometrySignature(sanctuary);
        string sigRivers = GeometrySignature(rivers);
        string sigSnow = GeometrySignature(snow);
        string sigDesert = GeometrySignature(desert);
        string sigMolten = GeometrySignature(molten);
        Assert.NotEqual(sigSanctuary, sigRivers);
        Assert.NotEqual(sigSanctuary, sigSnow);
        Assert.NotEqual(sigSanctuary, sigDesert);
        Assert.NotEqual(sigSanctuary, sigMolten);
        Assert.NotEqual(sigRivers, sigSnow);
        Assert.NotEqual(sigDesert, sigMolten);

        // 4×4 与 2×2 同主题同 seed 几何逐格一致，仅 Id 与分区行列不同。
        MapData rivers4x4 = LinkMapGenerator.Generate(seed, players, MapThemes.TwinRiversId, CampaignScale.Large4x4);
        Assert.Equal("link:42:4:rivers:4x4", rivers4x4.Id);
        Assert.Equal(MapThemes.TwinRiversId, rivers4x4.ThemeId);
        Assert.Equal(4, rivers4x4.SectorCols);
        Assert.Equal(4, rivers4x4.SectorRows);
        Assert.Equal(rivers.Width, rivers4x4.Width);
        Assert.Equal(rivers.Height, rivers4x4.Height);
        Assert.Equal(sigRivers, GeometrySignature(rivers4x4));
        Assert.Equal(rivers.BirthZones.Length, rivers4x4.BirthZones.Length);
        for (int i = 0; i < rivers.BirthZones.Length; i++)
        {
            Assert.True(rivers.BirthZones[i].SetEquals(rivers4x4.BirthZones[i]));
        }

        // MapCatalog.Resolve 支持五段标识并正确回填主题与分区。
        MapData resolved = MapCatalog.Resolve("link:42:4:rivers:4x4");
        Assert.Equal("link:42:4:rivers:4x4", resolved.Id);
        Assert.Equal(MapThemes.TwinRiversId, resolved.ThemeId);
        Assert.Equal(4, resolved.SectorCols);
        Assert.Equal(4, resolved.SectorRows);
    }

    [Fact]
    public void 熔火裂谷标识往返与双规格生成校验通过()
    {
        // 熔火裂谷五段与四段标识往返。
        Assert.Equal("link:42:4:magma:4x4", LinkMapId.Format(42UL, 4, MapThemes.MoltenRiftId, CampaignScale.Large4x4));
        Assert.Equal("link:42:4:magma:2x2", LinkMapId.Format(42UL, 4, MapThemes.MoltenRiftId, CampaignScale.Compact2x2));
        ParsedLinkMapId moltenFour = LinkMapId.ParseFull("link:42:3:magma");
        Assert.Equal(new ParsedLinkMapId(42UL, 3, MapTier.Small, MapThemes.MoltenRiftId, CampaignScale.Compact2x2), moltenFour);
        Assert.Equal("link:42:3:magma:2x2", LinkMapId.Normalize("link:42:3:magma"));
        Assert.Equal(
            new ParsedLinkMapId(42UL, 4, MapTier.Small, MapThemes.MoltenRiftId, CampaignScale.Large4x4),
            LinkMapId.ParseFull(" link:042:4:MAGMA:4X4 "));

        // 熔火裂谷两种规格各生成一次，验证 ThemeId、Id、分区及整图静态校验（连通与出生区）。
        const ulong seed = 42UL;
        const int players = 4;
        MapData molten2x2 = LinkMapGenerator.Generate(seed, players, MapThemes.MoltenRiftId, CampaignScale.Compact2x2);
        MapData molten4x4 = LinkMapGenerator.Generate(seed, players, MapThemes.MoltenRiftId, CampaignScale.Large4x4);
        Assert.Equal((MapThemes.MoltenRiftId, 2, 2, "link:42:4:magma:2x2"), (molten2x2.ThemeId, molten2x2.SectorCols, molten2x2.SectorRows, molten2x2.Id));
        Assert.Equal((MapThemes.MoltenRiftId, 4, 4, "link:42:4:magma:4x4"), (molten4x4.ThemeId, molten4x4.SectorCols, molten4x4.SectorRows, molten4x4.Id));

        GameBoard board2x2 = GameBoard.Load(molten2x2);
        GameBoard board4x4 = GameBoard.Load(molten4x4);
        Assert.Equal(molten2x2.Id, board2x2.Map.Id);
        Assert.Equal(molten4x4.Id, board4x4.Map.Id);

        // 同 seed 下 2×2 与 4×4 几何逐格一致，且与中央圣域的布局/地表存在差异。
        static string GeometrySignature(MapData m) => string.Join(
            "|",
            m.Obstacles.Order().Select(c => c.ToNotation()).Concat(
                m.AllCoords().Select(c => $"{c.X},{c.Y}:{m.HeightAt(c)}:{(int)m.SurfaceAt(c)}")));
        MapData sanctuary = LinkMapGenerator.Generate(seed, players, MapThemes.CentralSanctuaryId, CampaignScale.Compact2x2);
        Assert.Equal(GeometrySignature(molten2x2), GeometrySignature(molten4x4));
        Assert.NotEqual(GeometrySignature(sanctuary), GeometrySignature(molten2x2));

        // MapCatalog.Resolve 解析熔火裂谷五段标识并回填主题与分区。
        MapData resolved = MapCatalog.Resolve("link:42:4:magma:4x4");
        Assert.Equal((MapThemes.MoltenRiftId, 4, 4, "link:42:4:magma:4x4"), (resolved.ThemeId, resolved.SectorCols, resolved.SectorRows, resolved.Id));
    }

    [Fact]
    public void 选图模型支持主题与规模切换_回退_快速局_五段预选与重开()
    {
        var model = new MapSelectModel(42UL);
        Assert.Equal(MapThemes.CentralSanctuaryId, model.ThemeId);
        Assert.Equal(CampaignScale.Compact2x2, model.Scale);
        Assert.Null(model.RoundCap);
        Assert.Equal("link:42:4", model.CurrentId);
        model.Accept();

        // 切换主题改 CurrentId，同主题返回 false，未知主题抛 ArgumentOutOfRangeException。
        Assert.True(model.SelectTheme(MapThemes.TwinRiversId));
        Assert.Equal("link:42:4:rivers:2x2", model.CurrentId);
        Assert.False(model.SelectTheme(MapThemes.TwinRiversId));
        Assert.Throws<ArgumentOutOfRangeException>(() => model.SelectTheme("unknown"));

        // 切到 4×4 设 RoundCap=30；同值不改 RoundCap；切回 2×2 清空 RoundCap。
        Assert.True(model.SelectScale(CampaignScale.Large4x4));
        Assert.Equal(CampaignScale.Large4x4, model.Scale);
        Assert.Equal(MapSelectModel.LargeCampaignRoundCap, model.RoundCap);
        Assert.Equal("link:42:4:rivers:4x4", model.CurrentId);
        Assert.False(model.SelectScale(CampaignScale.Large4x4));
        Assert.Equal(30, model.RoundCap);

        // 回退恢复到上一次 Accept 的中央圣域 + 2×2 + null RoundCap。
        model.RollBack("预览失败");
        Assert.Equal(MapThemes.CentralSanctuaryId, model.ThemeId);
        Assert.Equal(CampaignScale.Compact2x2, model.Scale);
        Assert.Null(model.RoundCap);
        Assert.Equal("link:42:4", model.CurrentId);

        // 切主题 + 4×4 后点快速局：重置为 2×2、2 人、RoundCap=15，保留当前主题。
        Assert.True(model.SelectTheme(MapThemes.SnowyPassId));
        Assert.True(model.SelectScale(CampaignScale.Large4x4));
        Assert.Equal(30, model.RoundCap);
        Assert.True(model.ApplyQuickGamePreset());
        Assert.Equal(2, model.Players);
        Assert.Equal(MapThemes.SnowyPassId, model.ThemeId);
        Assert.Equal(CampaignScale.Compact2x2, model.Scale);
        Assert.Equal(MapSelectModel.QuickGameRoundCap, model.RoundCap);
        Assert.Equal("link:42:2:snow:2x2", model.CurrentId);

        // 同值选择 2×2 不改快速局的 RoundCap=15。
        Assert.False(model.SelectScale(CampaignScale.Compact2x2));
        Assert.Equal(MapSelectModel.QuickGameRoundCap, model.RoundCap);

        // 切到 4×4 → 30，再切回 2×2 → null。
        Assert.True(model.SelectScale(CampaignScale.Large4x4));
        Assert.Equal(30, model.RoundCap);
        Assert.True(model.SelectScale(CampaignScale.Compact2x2));
        Assert.Null(model.RoundCap);

        // TrySelectId 五段标识带上主题、规格与回合上限；SubmitSeed / Reroll / SelectPlayers 保持主题与规格。
        Assert.True(model.TrySelectId("link:99:3:desert:4x4"));
        Assert.Equal((99UL, 3, MapThemes.DesertOasisId, CampaignScale.Large4x4, (int?)30),
            (model.MapSeed, model.Players, model.ThemeId, model.Scale, model.RoundCap));
        Assert.Equal("link:99:3:desert:4x4", model.CurrentId);
        Assert.True(model.SubmitSeed("100"));
        Assert.Equal("link:100:3:desert:4x4", model.CurrentId);
        Assert.True(model.Reroll(101UL));
        Assert.Equal("link:101:3:desert:4x4", model.CurrentId);
        Assert.True(model.SelectPlayers(4));
        Assert.Equal("link:101:4:desert:4x4", model.CurrentId);

        // 确认后操作抛 InvalidOperationException；Reopen 保留全部状态。
        model.Accept();
        string confirmed = model.Confirm();
        Assert.Equal("link:101:4:desert:4x4", confirmed);
        Assert.Throws<InvalidOperationException>(() => model.SelectTheme(MapThemes.CentralSanctuaryId));
        Assert.Throws<InvalidOperationException>(() => model.SelectScale(CampaignScale.Compact2x2));

        MapSelectModel reopened = MapSelectModel.Reopen(model);
        Assert.Equal("link:101:4:desert:4x4", reopened.CurrentId);
        Assert.Equal(MapThemes.DesertOasisId, reopened.ThemeId);
        Assert.Equal(CampaignScale.Large4x4, reopened.Scale);
        Assert.Equal(30, reopened.RoundCap);
        Assert.False(reopened.IsConfirmed);

        // 构造时 initial.Scale=4×4 且 RoundCap 为 null → RoundCap 默认取 30。
        var fromLarge = new MapSelectModel(7UL, NewGameChoice.Default with { ThemeId = MapThemes.TwinRiversId, Scale = CampaignScale.Large4x4 });
        Assert.Equal(30, fromLarge.RoundCap);
        Assert.Equal("link:7:4:rivers:4x4", fromLarge.CurrentId);
    }

    [Fact]
    public void 设置往返保留主题与规模_坏值回null_缺省不写新键()
    {
        // 非缺省主题与规模：Remember → Serialize → Parse 完整往返。
        var choice = new NewGameChoice(GameMode.Simul, 3, AiDifficulty.Hard)
        {
            ThemeId = MapThemes.SnowyPassId,
            Scale = CampaignScale.Large4x4,
        };
        GameSettings saved = GameSettings.Default.Remember(choice);
        Assert.Equal(MapThemes.SnowyPassId, saved.LastThemeId);
        Assert.Equal(CampaignScale.Large4x4, saved.LastScale);

        string text = SettingsText.Serialize(saved);
        Assert.Contains($"{SettingsText.LastThemeKey}=snowy_pass\n", text, StringComparison.Ordinal);
        Assert.Contains($"{SettingsText.LastScaleKey}=4x4\n", text, StringComparison.Ordinal);

        GameSettings parsed = SettingsText.Parse(text);
        Assert.Equal(saved, parsed);
        NewGameChoice restored = NewGameChoice.Remembered(parsed);
        Assert.Equal(MapThemes.SnowyPassId, restored.ThemeId);
        Assert.Equal(CampaignScale.Large4x4, restored.Scale);

        // ResetPreferences 保留记住的主题与规模。
        GameSettings reset = parsed.ResetPreferences();
        Assert.Equal(MapThemes.SnowyPassId, reset.LastThemeId);
        Assert.Equal(CampaignScale.Large4x4, reset.LastScale);

        // 坏值回 null；未知键忽略。
        GameSettings bad = SettingsText.Parse("last_map_theme=volcano\nlast_campaign_scale=8x8\nunknown_future_key=1\n");
        Assert.Null(bad.LastThemeId);
        Assert.Null(bad.LastScale);
        Assert.Equal(MapThemes.DefaultThemeId, NewGameChoice.Remembered(bad).ThemeId);
        Assert.Equal(CampaignScale.Compact2x2, NewGameChoice.Remembered(bad).Scale);

        // 缺省主题与 2×2 不写出新键。
        GameSettings defaultChoice = GameSettings.Default.Remember(new NewGameChoice(GameMode.Simul, 4, AiDifficulty.Standard));
        string defaultText = SettingsText.Serialize(defaultChoice);
        Assert.DoesNotContain(SettingsText.LastThemeKey, defaultText, StringComparison.Ordinal);
        Assert.DoesNotContain(SettingsText.LastScaleKey, defaultText, StringComparison.Ordinal);
        Assert.Equal(defaultChoice, SettingsText.Parse(defaultText));
    }

    [Fact]
    public void 分区标签与默认视图指纹正确()
    {
        // 2×2 四角：左下=1、右下=2、左上=3、右上=4。
        Assert.Equal(2, CampaignScales.SectorCols(CampaignScale.Compact2x2));
        Assert.Equal(2, CampaignScales.SectorRows(CampaignScale.Compact2x2));
        Assert.Equal("2x2", CampaignScales.Code(CampaignScale.Compact2x2));
        Assert.Equal("1", CampaignScales.SectorLabel(CampaignScale.Compact2x2, col: 0, rowFromBottom: 0));
        Assert.Equal("2", CampaignScales.SectorLabel(CampaignScale.Compact2x2, col: 1, rowFromBottom: 0));
        Assert.Equal("3", CampaignScales.SectorLabel(CampaignScale.Compact2x2, col: 0, rowFromBottom: 1));
        Assert.Equal("4", CampaignScales.SectorLabel(CampaignScale.Compact2x2, col: 1, rowFromBottom: 1));

        // 4×4 四角与中央：左上=A1、右上=A4、左下=D1、右下=D4（字母行自北向南 A–D，数字列自西向东 1–4）。
        Assert.Equal(4, CampaignScales.SectorCols(CampaignScale.Large4x4));
        Assert.Equal(4, CampaignScales.SectorRows(CampaignScale.Large4x4));
        Assert.Equal("4x4", CampaignScales.Code(CampaignScale.Large4x4));
        Assert.Equal("A1", CampaignScales.SectorLabel(CampaignScale.Large4x4, col: 0, rowFromBottom: 3));
        Assert.Equal("A4", CampaignScales.SectorLabel(CampaignScale.Large4x4, col: 3, rowFromBottom: 3));
        Assert.Equal("D1", CampaignScales.SectorLabel(CampaignScale.Large4x4, col: 0, rowFromBottom: 0));
        Assert.Equal("D4", CampaignScales.SectorLabel(CampaignScale.Large4x4, col: 3, rowFromBottom: 0));
        Assert.Equal("B2", CampaignScales.SectorLabel(CampaignScale.Large4x4, col: 1, rowFromBottom: 2));
        Assert.Equal("C3", CampaignScales.SectorLabel(CampaignScale.Large4x4, col: 2, rowFromBottom: 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => CampaignScales.SectorLabel(CampaignScale.Compact2x2, 2, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => CampaignScales.SectorLabel(CampaignScale.Large4x4, 0, 4));

        // DefaultBoardView.From 写入主题与分区，且 LayoutKey 纳入主题与分区；SeatPickModel 绑定后带上分区行列。
        DefaultBoardView ViewOf(string id)
        {
            MapData map = MapCatalog.Resolve(id);
            MatchFlow match = MatchFlow.CreateUnvalidated(
                map, TestMaps.Seed, [new PlayerId(0), new PlayerId(1), new PlayerId(2), new PlayerId(3)],
                MatchOptions.Immediate with { ContentSet = ContentSet.V1 });
            return DefaultBoardView.From(match.PublicWorldOf()).ForSeat(match.PublishFor(new PlayerId(0)), null);
        }

        DefaultBoardView v2x2 = ViewOf("link:42:4:rivers:2x2");
        DefaultBoardView v4x4 = ViewOf("link:42:4:rivers:4x4");
        Assert.Equal((MapThemes.TwinRiversId, 2, 2), (v2x2.ThemeId, v2x2.SectorCols, v2x2.SectorRows));
        Assert.Equal((MapThemes.TwinRiversId, 4, 4), (v4x4.ThemeId, v4x4.SectorCols, v4x4.SectorRows));
        Assert.NotEqual(v2x2.LayoutKey(), v4x4.LayoutKey());

        var seatPick = new SeatPickModel();
        seatPick.Bind(v4x4);
        Assert.Equal((4, 4, CampaignScale.Large4x4), (seatPick.SectorCols, seatPick.SectorRows, seatPick.Scale));
    }
}
