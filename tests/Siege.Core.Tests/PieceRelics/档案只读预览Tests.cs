using Siege.Core.PieceRelics;

namespace Siege.Core.Tests.PieceRelics;

/// <summary>
/// 规格：openspec/specs/map-selection —— Requirement: 首页档案条（home-settings 裁决 5，Core 部分）：<see cref="RelicProfileStore.Peek"/> 只读预览档案，
/// 不新建、不迁移、不备份、不建目录。每个用例都断言<b>文件字节与目录列表</b>在预览前后完全相同（对照 <see cref="RelicProfileStore.Load"/> 在同样输入下都会写文件）。
/// 期望 JSON 一律在测试内手写（<see cref="TempRelicProfile.JsonV2"/> / <see cref="TempRelicProfile.JsonV1"/>）。
/// </summary>
/// <remarks>
/// 变异验证（home-settings 实跑）：
/// P1 <c>Peek</c> 改为 <c>new RelicProfileStore(path, …).Load()</c> 再按结果投影 → 不存在 / v1 / 损坏 / 父目录不存在 四条红（文件被新建、迁移写回、改名备份、目录被建）；
/// V1 高版本改报 Corrupt → 「高版本档案预览不读内容」红 1；
/// P2 v1 档案的状态改报 <c>Loaded</c>（丢掉 migrated 标记）→ 「v1档案预览不迁移」红 1；
/// P3 库存件数改为库存种类数（<c>Inventory.Count</c>）→ 「正常档案预览给出补给点与库存件数」与 首页档案条Tests「预览示例档案与件数」红 2。
/// </remarks>
public class 档案只读预览Tests
{
    /// <summary>目录下全部文件（含子目录）的相对路径与字节。</summary>
    private static (string, byte[])[] Snapshot(string directory) =>
        [.. Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(f => (Path.GetRelativePath(directory, f), File.ReadAllBytes(f)))];

    private static void AssertUnchanged((string, byte[])[] before, string directory)
    {
        (string, byte[])[] after = Snapshot(directory);
        Assert.Equal(before.Select(f => f.Item1), after.Select(f => f.Item1));
        for (int i = 0; i < before.Length; i++)
        {
            Assert.Equal(before[i].Item2, after[i].Item2);
        }
    }

    [Fact]
    public void 档案不存在时预览不新建()
    {
        using var temp = new TempRelicProfile();
        (string, byte[])[] before = Snapshot(temp.Directory);

        RelicProfilePeek peek = RelicProfileStore.Peek(temp.FilePath);

        Assert.Equal(new RelicProfilePeek(RelicProfilePeekStatus.Missing), peek);
        Assert.False(File.Exists(temp.FilePath));
        AssertUnchanged(before, temp.Directory);
        Assert.Empty(before);   // 样本口径：目录本来就是空的
    }

    [Fact]
    public void 父目录不存在时预览不建目录()
    {
        using var temp = new TempRelicProfile();
        string nested = Path.Combine(temp.Directory, "Siege", "profile.json");

        RelicProfilePeek peek = RelicProfileStore.Peek(nested);

        Assert.Equal(RelicProfilePeekStatus.Missing, peek.Status);
        Assert.False(Directory.Exists(Path.GetDirectoryName(nested)));
    }

    [Fact]
    public void 正常档案预览给出补给点与库存件数()
    {
        // 11 点；战鼓 2、望台 1、军旗 3 → 库存 6 件（3 种）。件数 ≠ 种类数，钉住"按件数加总"。
        using var temp = new TempRelicProfile();
        temp.Write(TempRelicProfile.JsonV2(11, drum: 2, watchtower: 1, banner: 3));
        (string, byte[])[] before = Snapshot(temp.Directory);

        RelicProfilePeek peek = RelicProfileStore.Peek(temp.FilePath);

        Assert.Equal(new RelicProfilePeek(RelicProfilePeekStatus.Loaded, 11, 6), peek);
        AssertUnchanged(before, temp.Directory);
    }

    [Fact]
    public void v1档案预览不迁移()
    {
        // 5 点 + 备用子 1 × 3 + 征召签 2 × 2 + 换型令 1 × 4 = 16 点（与 信物档案Tests 同一算例）；预览按解析结果给数据，但文件仍是 v1、不写回。
        using var temp = new TempRelicProfile();
        temp.Write(TempRelicProfile.JsonV1(5, spare: 1, draft: 2, commission: 1));
        (string, byte[])[] before = Snapshot(temp.Directory);

        RelicProfilePeek peek = RelicProfileStore.Peek(temp.FilePath);

        Assert.Equal(new RelicProfilePeek(RelicProfilePeekStatus.NeedsMigration, 16, 0), peek);
        AssertUnchanged(before, temp.Directory);
    }

    [Fact]
    public void 损坏档案预览不备份()
    {
        using var temp = new TempRelicProfile();
        temp.Write("{ not json");
        (string, byte[])[] before = Snapshot(temp.Directory);

        RelicProfilePeek peek = RelicProfileStore.Peek(temp.FilePath);

        Assert.Equal(new RelicProfilePeek(RelicProfilePeekStatus.Corrupt), peek);
        AssertUnchanged(before, temp.Directory);
        Assert.Equal(["profile.json"], temp.Files());   // 没有 .corrupt-* 备份、没有 .tmp
    }

    [Fact]
    public void 高版本档案预览不读内容()
    {
        using var temp = new TempRelicProfile();
        temp.Write(TempRelicProfile.JsonV2(40, drum: 9, version: 3));
        (string, byte[])[] before = Snapshot(temp.Directory);

        RelicProfilePeek peek = RelicProfileStore.Peek(temp.FilePath);

        Assert.Equal(new RelicProfilePeek(RelicProfilePeekStatus.NewerVersion), peek);   // 不报补给点与件数（高版本内容不读）
        AssertUnchanged(before, temp.Directory);
    }
}
