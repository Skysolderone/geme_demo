using System.Collections.Immutable;
using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Core.Simul;

namespace Siege.Presentation.Hud;

/// <summary>
/// 新玩法开局前 5 槽位直接带入选择器（v0.1 §11.1）：槽 0–1 为安全槽（自动标为保险），槽 2–4 为风险槽（自动标为非保险）。
/// 允许自定义开局时每件信物所在的槽号与顺序（槽位顺序决定冲突中战鼓 +1 / 军旗 ×2 的触发先后）。
/// 所有库存 / 上限 / 保险校验仍一律委托 <see cref="RelicLoadout.RefusalAgainst"/> 与 <see cref="SimulCarry.ValidateSlots"/>。
/// </summary>
public sealed class SimulCarrySlotPicker
{
    private readonly RelicKind?[] _slots = new RelicKind?[SimulRelicRules.FixedSlots];

    /// <summary>当前 5 个固定槽位的内容（下标 0–1 为安全槽，2–4 为风险槽）。</summary>
    public ImmutableArray<RelicKind?> Slots => [.. _slots];

    /// <summary>已放入槽位的件数。</summary>
    public int Count => _slots.Count(s => s is not null);

    /// <summary>已放入安全槽（0–1）的保险件数。</summary>
    public int InsuredCount => _slots.Take(SimulRelicRules.SafeSlots).Count(s => s is not null);

    /// <summary>某种信物已放入的件数。</summary>
    public int CountOf(RelicKind kind) => _slots.Count(s => s == kind);

    /// <summary>生成对应的 <see cref="RelicLoadout"/>（按槽位顺序：安全槽勾保险，风险槽不勾保险）。</summary>
    public RelicLoadout Loadout => new(
    [
        .. _slots
            .Select((kind, slot) => (kind, slot))
            .Where(e => e.kind is not null)
            .Select(e => new CarriedRelic(e.kind!.Value, SimulRelicRules.IsSafeSlot(e.slot))),
    ]);

    /// <summary>与 <see cref="Loadout"/> 一一对应的显式槽位下标（供 <see cref="SimulOptions.CarrySlots"/> 传给对局）。</summary>
    public ImmutableArray<int?> ExplicitSlots =>
    [
        .. _slots
            .Select((kind, slot) => (kind, slot))
            .Where(e => e.kind is not null)
            .Select(e => (int?)e.slot),
    ];

    /// <summary>把 <paramref name="kind"/> 放入指定槽位 <paramref name="slot"/>（覆盖该槽原有件，或填入空槽）。</summary>
    public void PlaceInSlot(int slot, RelicKind kind)
    {
        RequireSlot(slot);
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "未知信物种类。");
        }

        _slots[slot] = kind;
    }

    /// <summary>放入第一个空槽（优先安全槽 0–1，再风险槽 2–4）；全满时返回 <c>false</c>。</summary>
    public bool AddToFirstEmpty(RelicKind kind)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "未知信物种类。");
        }

        for (int i = 0; i < _slots.Length; i++)
        {
            if (_slots[i] is null)
            {
                _slots[i] = kind;
                return true;
            }
        }

        return false;
    }

    /// <summary>优先放入风险槽（2–4）的第一个空位，满了再放安全槽（0–1）；全满返回 <c>false</c>。</summary>
    public bool AddToFirstRiskOrEmpty(RelicKind kind)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "未知信物种类。");
        }

        for (int i = SimulRelicRules.SafeSlots; i < _slots.Length; i++)
        {
            if (_slots[i] is null)
            {
                _slots[i] = kind;
                return true;
            }
        }

        for (int i = 0; i < SimulRelicRules.SafeSlots; i++)
        {
            if (_slots[i] is null)
            {
                _slots[i] = kind;
                return true;
            }
        }

        return false;
    }

    /// <summary>清空指定槽位。</summary>
    public bool RemoveSlot(int slot)
    {
        if (slot < 0 || slot >= _slots.Length || _slots[slot] is null)
        {
            return false;
        }

        _slots[slot] = null;
        return true;
    }

    /// <summary>交换两个槽位的内容（含调换安全槽与风险槽，从而同步切换保险状态与触发顺序）。</summary>
    public bool SwapSlots(int a, int b)
    {
        if (a < 0 || a >= _slots.Length || b < 0 || b >= _slots.Length || a == b)
        {
            return false;
        }

        if (_slots[a] is null && _slots[b] is null)
        {
            return false;
        }

        (_slots[a], _slots[b]) = (_slots[b], _slots[a]);
        return true;
    }

    /// <summary>清空全部 5 个槽。</summary>
    public void Clear() => Array.Fill(_slots, null);

    /// <summary>从 <see cref="CarryPicker"/> 的清单同步填入（兼容测试与自动自检入口）。</summary>
    public void SyncFrom(CarryPicker picker)
    {
        ArgumentNullException.ThrowIfNull(picker);
        Clear();
        RelicLoadout loadout = picker.Loadout;
        if (loadout.ShapeRefusal() is null)
        {
            ImmutableArray<int?> targets = SimulCarry.TargetSlots(loadout);
            for (int i = 0; i < loadout.Count; i++)
            {
                if (targets[i] is { } slot)
                {
                    _slots[slot] = loadout.Items[i].Kind;
                }
            }
        }
        else
        {
            for (int i = 0; i < Math.Min(loadout.Count, _slots.Length); i++)
            {
                _slots[i] = loadout.Items[i].Kind;
            }
        }
    }

    /// <summary>把当前 5 槽位同步回 <paramref name="picker"/>（使现有库存/开始按钮复用同一份校验与提交逻辑）。</summary>
    public void CopyTo(CarryPicker picker)
    {
        ArgumentNullException.ThrowIfNull(picker);
        picker.Clear();
        int idx = 0;
        for (int slot = 0; slot < _slots.Length; slot++)
        {
            if (_slots[slot] is { } kind)
            {
                picker.Add(kind);
                if (SimulRelicRules.IsSafeSlot(slot))
                {
                    picker.ToggleInsured(idx);
                }

                idx++;
            }
        }
    }

    /// <summary>对照档案检查合法性（委托 Core）。</summary>
    public string? Refusal(RelicProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return Loadout.RefusalAgainst(profile);
    }

    /// <summary>能否再放一件 <paramref name="kind"/> 到第一个空槽。</summary>
    public bool CanAdd(RelicKind kind, RelicProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        int empty = Array.IndexOf(_slots, null);
        if (empty < 0)
        {
            return false;
        }

        var copy = new SimulCarrySlotPicker();
        Array.Copy(_slots, copy._slots, _slots.Length);
        copy._slots[empty] = kind;
        return copy.Refusal(profile) is null;
    }

    /// <summary>
    /// 为新玩法开局构造 <see cref="SimulOptions.CarrySlots"/>：
    /// 只有带入清单非空且提供了非默认槽位映射时才登记本机显式槽位；
    /// 空带入清单必须返回空字典，否则会因 <see cref="SimulOptions.CarryIn"/> 不含本机键而被规则层拒收。
    /// </summary>
    public static ImmutableSortedDictionary<PlayerId, ImmutableArray<int?>> BuildExplicitSlots(
        PlayerId me,
        RelicLoadout? carry,
        ImmutableArray<int?>? carrySlots) =>
        carry is { Count: > 0 } && carrySlots is { IsDefault: false } slots
            ? ImmutableSortedDictionary<PlayerId, ImmutableArray<int?>>.Empty.Add(me, slots)
            : ImmutableSortedDictionary<PlayerId, ImmutableArray<int?>>.Empty;

    private static void RequireSlot(int slot)
    {
        if (slot < 0 || slot >= SimulRelicRules.FixedSlots)
        {
            throw new ArgumentOutOfRangeException(nameof(slot), slot, $"槽位下标须在 0–{SimulRelicRules.FixedSlots - 1} 之间。");
        }
    }
}
