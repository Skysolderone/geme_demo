using System.Collections.Immutable;
using Siege.Core.Board;
using Siege.Core.PieceRelics;

namespace Siege.Core.Simul;

/// <summary>
/// 新玩法的局外带入与档案写回（simul-c J2 / J3 第 6 步）。档案只经 <see cref="RelicProfileStore"/> 现有的公开入口读写
/// （<see cref="RelicProfileStore.Begin"/> 开局扣库存并写在途记录、<see cref="RelicProfileStore.Settle"/> 终局写回、<see cref="RelicProfileStore.SettleAbandoned"/> 中途退出），这里不另写档案逻辑。
/// </summary>
/// <remarks>
/// <para>带入清单沿用 <see cref="RelicLoadout"/>（至多 5 件、保险至多 2 件，M1）；AI 的带入沿用 <see cref="RelicCarryAi.ForHumanMatch"/>（件数与本机相同，M2），
/// 结果经 <see cref="SimulOptions.CarryIn"/> 传给 <see cref="SimulFlow.Create"/>。对局本身不抽带入、不读写档案。</para>
/// <para>写回（M3）：补给点 +0，<see cref="RelicPlayerSettlement.BroughtOut"/> 填本机最终入库的件（胜者 = 带出 + 挑选，败者 = 保留）。同一局只结算一次由 <see cref="RelicProfileStore.Settle"/> 按对局标识去重。</para>
/// </remarks>
public static class SimulCarry
{
    /// <summary>
    /// 带入件的入槽位置（J2）：保险件按清单顺序依次放安全槽 0、1；其余按清单顺序依次放风险槽 2、3、4。
    /// 风险槽放不下的件（清单里非保险件多于 3 件，例如 5 件都不勾保险）进持有列表（返回 <c>null</c>），不占安全槽。
    /// </summary>
    /// <returns>与清单逐项对应的插槽下标；<c>null</c> 即进持有列表。</returns>
    public static ImmutableArray<int?> TargetSlots(RelicLoadout loadout)
    {
        ArgumentNullException.ThrowIfNull(loadout);
        if (loadout.ShapeRefusal() is { } refusal)
        {
            throw new ArgumentException($"带入清单不合规：{refusal}。", nameof(loadout));
        }

        int safe = 0;
        int risk = SimulRelicRules.SafeSlots;
        var slots = ImmutableArray.CreateBuilder<int?>(loadout.Count);
        foreach (CarriedRelic item in loadout.Items)
        {
            if (item.Insured)
            {
                slots.Add(safe++);
            }
            else
            {
                slots.Add(risk < SimulRelicRules.FixedSlots ? risk++ : null);
            }
        }

        return slots.MoveToImmutable();
    }

    /// <summary>
    /// 校验局外指定的 5 槽位置（v0.1 §11.1）：长度须等于清单件数；每个槽号在 <c>0..4</c> 或为 <c>null</c>（进列表），且不重复；
    /// 槽 <c>0..1</c>（安全槽）上的件须勾保险，槽 <c>2..4</c>（风险槽）或列表上的件须未勾保险。
    /// </summary>
    public static ImmutableArray<int?> ValidateSlots(RelicLoadout loadout, ImmutableArray<int?> slots)
    {
        ArgumentNullException.ThrowIfNull(loadout);
        if (loadout.ShapeRefusal() is { } refusal)
        {
            throw new ArgumentException($"带入清单不合规：{refusal}。", nameof(loadout));
        }

        if (slots.IsDefault || slots.Length != loadout.Count)
        {
            throw new ArgumentException($"指定槽位数量（{(slots.IsDefault ? 0 : slots.Length)}）与带入清单件数（{loadout.Count}）不一致。", nameof(slots));
        }

        var used = new HashSet<int>();
        for (int i = 0; i < loadout.Count; i++)
        {
            int? slot = slots[i];
            if (slot is null)
            {
                if (loadout.Items[i].Insured)
                {
                    throw new ArgumentException($"第 {i + 1} 件带入信物勾了保险，必须放入安全槽（1 或 2）。", nameof(slots));
                }

                continue;
            }

            if (slot < 0 || slot >= SimulRelicRules.FixedSlots)
            {
                throw new ArgumentOutOfRangeException(nameof(slots), slot, $"开局带入只能放固定槽 1–{SimulRelicRules.FixedSlots}。");
            }

            if (!used.Add(slot.Value))
            {
                throw new ArgumentException($"插槽 {slot.Value + 1} 被重复指定。", nameof(slots));
            }

            bool isSafe = SimulRelicRules.IsSafeSlot(slot.Value);
            if (loadout.Items[i].Insured != isSafe)
            {
                throw new ArgumentException(isSafe
                    ? $"第 {i + 1} 件未勾保险，不能放入安全槽 {slot.Value + 1}。"
                    : $"第 {i + 1} 件勾了保险，不能放入非安全槽 {slot.Value + 1}。", nameof(slots));
            }
        }

        return slots;
    }

    /// <summary>
    /// 把本机玩家 <paramref name="local"/> 的清算结果写回档案（J3 第 6 步）：经 <see cref="RelicProfileStore.Settle"/>，库存加上最终入库的件、补给点 +0、清掉在途记录。
    /// 同一局（<paramref name="matchId"/>）再写一次时被忽略并返回 <c>false</c>。
    /// </summary>
    public static bool WriteBack(RelicProfileStore store, string matchId, SimulEndgameReport report, PlayerId local)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(report);
        return store.Settle(matchId, report.ProfileSettlementFor(local));
    }
}
