using Siege.Core.Board;
using Siege.Sim.Logging;

namespace Siege.Sim.Running;

/// <summary>
/// 日志首部检查（compact-map-redesign）：大图档已移除，遇到旧大图日志（<c>MapTier=Large</c> 或带 <c>Flags</c> / <c>RelicSites</c>）立即明确拒绝。
/// </summary>
internal static class SeatedMap
{
    public static MapData Of(MapData map, LogHeader header)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(header);
        if (map.Tier == MapTier.Large
            || string.Equals(header.MapTier, nameof(MapTier.Large), StringComparison.OrdinalIgnoreCase)
            || header.Flags is { Count: > 0 }
            || header.RelicSites is { Count: > 0 })
        {
            throw new FormatException($"日志属于已移除的大图档（地图 {header.MapId}）：大图档已随紧凑地图重设计移除，不再支持回放。");
        }

        return map;
    }
}

