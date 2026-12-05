namespace Siege.Core.PieceRelics;

/// <summary>只读预览档案的结果类别（home-settings 裁决 5）：与 <see cref="RelicProfileLoadStatus"/> 一一对照，但预览<b>什么都不做</b>——不新建、不迁移、不备份。</summary>
public enum RelicProfilePeekStatus
{
    /// <summary>档案不存在（开局时 <see cref="RelicProfileStore.Load"/> 才新建）。</summary>
    Missing,

    /// <summary>正常的 v2 档案。</summary>
    Loaded,

    /// <summary>格式版本高于本程序支持的版本（开局时只读、本局不提供带入）。</summary>
    NewerVersion,

    /// <summary>无法解析（开局时先备份再重置）。</summary>
    Corrupt,

    /// <summary>v1 补给档案：按解析结果给出补给点与库存，开局时才迁移并写回。</summary>
    NeedsMigration,
}

/// <summary>
/// 只读预览档案的结果：类别、补给点与信物库存件数（<see cref="RelicProfilePeekStatus.Loaded"/> / <see cref="RelicProfilePeekStatus.NeedsMigration"/> 时有值，其余为 0）。
/// </summary>
public sealed record RelicProfilePeek(RelicProfilePeekStatus Status, int Points = 0, int StockCount = 0)
{
    /// <summary>按一份已解析的档案给出预览（库存件数 = 各种信物库存之和）。</summary>
    public static RelicProfilePeek Of(RelicProfilePeekStatus status, RelicProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return new RelicProfilePeek(status, profile.Points, profile.Inventory.Values.Sum());
    }
}
