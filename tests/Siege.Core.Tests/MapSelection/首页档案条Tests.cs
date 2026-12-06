using Siege.Core.PieceRelics;
using Siege.Presentation.MapSelect;

namespace Siege.Core.Tests.MapSelection;

/// <summary>
/// 规格：openspec/specs/map-selection —— Requirement: 首页档案条（home-settings 裁决 5，表现层投影）：按来源与只读预览结果给出一行文案；
/// 不读文件的来源（设置关、命令行关、自动化）不要预览结果。期望文案逐字取自 design.md「档案条状态 → 文案」。
/// </summary>
/// <remarks>
/// 变异验证（home-settings 实跑）：B1 Preview 不加"· 预览"后缀 → 「档案条按来源与预览结果给文案」红 1；
/// B2 Missing 的赠送件数写死成 2 → 同一测试红 1；B3 SettingsOff 与 CommandLineOff 文案互换 → 同一测试红 1。
/// </remarks>
public class 首页档案条Tests
{
    [Fact]
    public void 档案条按来源与预览结果给文案()
    {
        Assert.Equal("补给点 17 · 信物库存 4 件 · 开局前可带入",
            HomePanelText.ProfileStrip(HomeProfileSource.Peek, new RelicProfilePeek(RelicProfilePeekStatus.Loaded, 17, 4)));
        Assert.Equal("首次开局时新建档案（赠送 3 件信物）",
            HomePanelText.ProfileStrip(HomeProfileSource.Peek, new RelicProfilePeek(RelicProfilePeekStatus.Missing)));
        Assert.Equal("旧版档案，开局时自动升级",
            HomePanelText.ProfileStrip(HomeProfileSource.Peek, new RelicProfilePeek(RelicProfilePeekStatus.NeedsMigration, 16, 0)));
        Assert.Equal("档案无法读取，开局时备份并重置",
            HomePanelText.ProfileStrip(HomeProfileSource.Peek, new RelicProfilePeek(RelicProfilePeekStatus.Corrupt)));
        Assert.Equal("档案来自更新版本，本局不提供带入",
            HomePanelText.ProfileStrip(HomeProfileSource.Peek, new RelicProfilePeek(RelicProfilePeekStatus.NewerVersion)));

        Assert.Equal("带入带出已关闭（设置）", HomePanelText.ProfileStrip(HomeProfileSource.SettingsOff, null));
        Assert.Equal("带入带出已关闭（命令行）", HomePanelText.ProfileStrip(HomeProfileSource.CommandLineOff, null));
        Assert.Equal("自动化模式不读档案", HomePanelText.ProfileStrip(HomeProfileSource.Unattended, null));
        Assert.Equal("补给点 17 · 信物库存 4 件 · 开局前可带入 · 预览",
            HomePanelText.ProfileStrip(HomeProfileSource.Preview, new RelicProfilePeek(RelicProfilePeekStatus.Loaded, 17, 4)));

        // 要读档案的来源没给预览结果即报错（调用方漏读，不静默写成别的状态）。
        Assert.Throws<ArgumentNullException>(() => HomePanelText.ProfileStrip(HomeProfileSource.Peek, null));
    }

    [Fact]
    public void 预览示例档案与件数()
    {
        // 预览来源用的是内存示例档案（与带入面板预览同一份：17 点，战鼓 1、望台 2、军旗 1 → 4 件），这里只核对件数按库存加总。
        var sample = new RelicProfile
        {
            Points = 17,
            Inventory = System.Collections.Immutable.ImmutableSortedDictionary<RelicKind, int>.Empty.Add(RelicKind.WarDrum, 1).Add(RelicKind.Watchtower, 2).Add(RelicKind.Banner, 1),
        };
        Assert.Equal(new RelicProfilePeek(RelicProfilePeekStatus.Loaded, 17, 4), RelicProfilePeek.Of(RelicProfilePeekStatus.Loaded, sample));
    }
}
