using Siege.Core.Board;

namespace Siege.Core.Simul;

/// <summary>
/// 新玩法 8 种专属单位与复用 <see cref="PieceType"/> 视觉载体之间的唯一双向强校验编码器（D6 第一期方案）。
/// 不扩充经典 <see cref="PieceType"/> 枚举，保证经典模式测试与序列化 100% 隔离。
/// </summary>
public static class SimulUnitCodec
{
    /// <summary>新玩法单位 → 第一期复用的 <see cref="PieceType"/> 视觉载体。</summary>
    public static PieceType ToCarrier(SimulUnitType unit) => unit switch
    {
        SimulUnitType.Shieldbearer => PieceType.Basic,
        SimulUnitType.Builder => PieceType.Artisan,
        SimulUnitType.Watchtower => PieceType.Line,
        SimulUnitType.Geomancer => PieceType.Bannerman,
        SimulUnitType.Bastion => PieceType.Fortress,
        SimulUnitType.Obelisk => PieceType.Synergy,
        SimulUnitType.MagmaForge => PieceType.Boundary,
        SimulUnitType.Astrolabe => PieceType.Multiplier,
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "未知新玩法单位。"),
    };

    /// <summary>尝试将盘面载体 <see cref="PieceType"/> 解码为新玩法单位；非新玩法载体（如旧铁链子/哨兵子）返回 <c>false</c>。</summary>
    public static bool TryFromCarrier(PieceType carrier, out SimulUnitType unit)
    {
        switch (carrier)
        {
            case PieceType.Basic:
                unit = SimulUnitType.Shieldbearer;
                return true;
            case PieceType.Artisan:
                unit = SimulUnitType.Builder;
                return true;
            case PieceType.Line:
                unit = SimulUnitType.Watchtower;
                return true;
            case PieceType.Bannerman:
                unit = SimulUnitType.Geomancer;
                return true;
            case PieceType.Fortress:
                unit = SimulUnitType.Bastion;
                return true;
            case PieceType.Synergy:
                unit = SimulUnitType.Obelisk;
                return true;
            case PieceType.Boundary:
                unit = SimulUnitType.MagmaForge;
                return true;
            case PieceType.Multiplier:
                unit = SimulUnitType.Astrolabe;
                return true;
            default:
                unit = default;
                return false;
        }
    }

    /// <summary>是否为新玩法合法载体类型。</summary>
    public static bool IsValidCarrier(PieceType carrier) => TryFromCarrier(carrier, out _);

    /// <summary>将盘面载体 <see cref="PieceType"/> 解码为新玩法单位；遇到未映射类型立即响亮抛出。</summary>
    public static SimulUnitType FromCarrier(PieceType carrier) =>
        TryFromCarrier(carrier, out SimulUnitType unit)
            ? unit
            : throw new SiegeRuleException($"载体类型 {carrier} 不是新玩法 8 种专属单位之一。");
}
