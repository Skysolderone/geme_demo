using System.Collections.Immutable;
using Siege.Core.Board;

namespace Siege.Core.Simul;

/// <summary>新玩法空间直线几何连线类型。</summary>
public enum SimulLineKind
{
    /// <summary>双盾卫：单向盾墙，切断非己方跨越该线的气边。</summary>
    ShieldWall,

    /// <summary>双哨塔：交叉火廊，额外己方覆盖 + 敌方冲突 −2 + 敌方禁覆。</summary>
    CrossfireCorridor,

    /// <summary>双要塞：石城防线，中间空格己方独占 + 整条防线免疫敌方跨崖与远距覆盖。</summary>
    BastionLine,

    /// <summary>双方尖碑：跨地形气脉，两端合并整体共享退路。</summary>
    ObeliskLeyline,

    /// <summary>织地师 + 方尖碑联动：气脉所经格覆上灵林，敌方禁覆且己方基础军势 +2。</summary>
    SpiritForest,
}

/// <summary>一条激活的直线地图效果。</summary>
public sealed record SimulLineEffect(
    PlayerId Owner,
    SimulLineKind Kind,
    Coord Start,
    Coord End,
    ImmutableArray<Coord> Cells)
{
    /// <summary>不含两端点的中间格。</summary>
    public ImmutableArray<Coord> InnerCells =>
        [.. Cells.Where(c => c != Start && c != End)];
}

/// <summary>三碑三角圣域实例（纯整数叉积判定）。</summary>
public sealed record SimulSanctuaryEffect(
    PlayerId Owner,
    Coord A,
    Coord B,
    Coord C,
    ImmutableArray<Coord> Cells);

/// <summary>新玩法实时跨兵种组合技类型。</summary>
public enum SimulComboKind
{
    /// <summary>要塞 + 哨塔（气边相邻）：要塞获得远距覆盖，四邻成为警戒区（敌方冲突 −1）。</summary>
    BeaconBastion,

    /// <summary>盾卫 + 要塞（气边相邻）：自身及共有邻接空格免疫跨崖高地压制与敌方火廊减益。</summary>
    Ironwall,

    /// <summary>哨塔 + 织地师（气边相邻）：覆盖可穿透林地格。</summary>
    ForestAmbush,

    /// <summary>织地师 + 方尖碑（同整体或切比雪夫距离 ≤ 2）：气脉连线覆灵林。</summary>
    SpiritForest,
}

/// <summary>一条激活的跨兵种组合技实例。</summary>
public sealed record SimulComboEffect(
    PlayerId Owner,
    SimulComboKind Kind,
    Coord Primary,
    Coord Secondary,
    ImmutableArray<Coord> Cells);

/// <summary>新玩法实时光环类型。</summary>
public enum SimulAuraKind
{
    /// <summary>生机林域：荒漠计分、浅滩算气、己方军势 +1、敌方禁支援。</summary>
    VerdantGrove,

    /// <summary>星穹领域：5×5 己方冲突 +2、域内每存在 1 个生效多子效果令己方计分领地 +1。</summary>
    AstrolabeDomain,
}

/// <summary>一个激活的实时光环实例。</summary>
public sealed record SimulAuraEffect(
    PlayerId Owner,
    SimulAuraKind Kind,
    ImmutableArray<Coord> Anchors,
    ImmutableArray<Coord> Cells,
    int EffectCount = 0);

/// <summary>
/// 新玩法动态地图场域层（simul-unit-redesign）：完全由当前盘面占用与当前底层永久地形实时全量派生，零缓存、零浮点。
/// 遵守单一邻接实现守门：全部邻接读取走 <see cref="GameBoard.LibertyNeighbors"/>，严禁直接调用 <c>Adjacency.Neighbors</c> 或 <c>GameBoard.Neighbors</c>。
/// </summary>
public sealed class SimulFieldMap
{
    /// <summary>盾墙连线曼哈顿间距区间。</summary>
    public const int ShieldWallMinDist = 2;
    public const int ShieldWallMaxDist = 3;

    /// <summary>交叉火廊、石城防线曼哈顿间距区间。</summary>
    public const int CorridorMinDist = 2;
    public const int CorridorMaxDist = 4;

    /// <summary>双碑气脉曼哈顿间距区间。</summary>
    public const int LeylineMinDist = 2;
    public const int LeylineMaxDist = 5;

    /// <summary>三角圣域两两最大切比雪夫距离。</summary>
    public const int SanctuaryMaxChebyshev = 5;

    /// <summary>光环与星穹领域切比雪夫半径。</summary>
    public const int AuraRadius = 2;

    /// <summary>未校准数值常量（待后续平衡扫档校准）。</summary>
    public const int UncalibratedCrossfireConflictPenalty = -2;
    public const int UncalibratedBeaconVigilancePenalty = -1;
    public const int UncalibratedAstrolabeConflictBonus = 2;
    public const int UncalibratedWatchtowerExtraSupport = 1;
    public const int UncalibratedVerdantGrovePowerBonus = 1;
    public const int UncalibratedSpiritForestPowerBonus = 2;
    public const int UncalibratedAstrolabeRequiredOtherTypes = 3;

    private readonly Dictionary<PlayerId, PlayerFieldState> _byPlayer;

    private SimulFieldMap(
        Dictionary<PlayerId, PlayerFieldState> byPlayer,
        ImmutableArray<SimulLineEffect> lines,
        ImmutableArray<SimulSanctuaryEffect> sanctuaries,
        ImmutableArray<SimulComboEffect> combos,
        ImmutableArray<SimulAuraEffect> auras)
    {
        _byPlayer = byPlayer;
        Lines = lines;
        Sanctuaries = sanctuaries;
        Combos = combos;
        Auras = auras;
    }

    public static SimulFieldMap Empty { get; } = new([], [], [], [], []);

    /// <summary>全部激活的直线几何效果（按玩家、类型、起点、终点序）。</summary>
    public ImmutableArray<SimulLineEffect> Lines { get; }

    /// <summary>全部激活的三碑三角圣域。</summary>
    public ImmutableArray<SimulSanctuaryEffect> Sanctuaries { get; }

    /// <summary>全部激活的跨兵种组合技。</summary>
    public ImmutableArray<SimulComboEffect> Combos { get; }

    /// <summary>全部激活的实时光环。</summary>
    public ImmutableArray<SimulAuraEffect> Auras { get; }

    /// <summary>对当前 <paramref name="board"/> 全量派生动态地图场域层。</summary>
    public static SimulFieldMap Compute(GameBoard board)
    {
        ArgumentNullException.ThrowIfNull(board);
        var stonesByPlayer = new SortedDictionary<PlayerId, List<(Coord Coord, SimulUnitType Type)>>();
        bool needPhysicalGroups = false;
        foreach (Coord c in board.OccupiedCoords())
        {
            if (board[c].Occupant is { } occ)
            {
                SimulUnitType unit = SimulUnitCodec.FromCarrier(occ.Type);
                if (unit is SimulUnitType.Geomancer or SimulUnitType.Obelisk or SimulUnitType.Astrolabe)
                {
                    needPhysicalGroups = true;
                }

                if (!stonesByPlayer.TryGetValue(occ.Owner, out List<(Coord, SimulUnitType)>? list))
                {
                    list = [];
                    stonesByPlayer[occ.Owner] = list;
                }

                list.Add((c, unit));
            }
        }

        if (stonesByPlayer.Count == 0)
        {
            return Empty;
        }

        var groupByCoord = new Dictionary<Coord, Group>();
        if (needPhysicalGroups)
        {
            foreach (Group g in board.AllGroups())
            {
                foreach (Coord s in g.Stones)
                {
                    groupByCoord[s] = g;
                }
            }
        }

        var byPlayer = new Dictionary<PlayerId, PlayerFieldState>();
        var allLines = ImmutableArray.CreateBuilder<SimulLineEffect>();
        var allSanctuaries = ImmutableArray.CreateBuilder<SimulSanctuaryEffect>();
        var allCombos = ImmutableArray.CreateBuilder<SimulComboEffect>();
        var allAuras = ImmutableArray.CreateBuilder<SimulAuraEffect>();

        foreach ((PlayerId owner, List<(Coord Coord, SimulUnitType Type)> units) in stonesByPlayer)
        {
            var state = new PlayerFieldState();
            byPlayer[owner] = state;
            var unitTypeAt = units.ToDictionary(u => u.Coord, u => u.Type);
            var registeredEffects = new List<(int EffectId, HashSet<Coord> Cells)>();
            int nextEffectId = 0;

            void RegisterEffect(IEnumerable<Coord> cells)
            {
                var set = cells.ToHashSet();
                if (set.Count > 0)
                {
                    registeredEffects.Add((nextEffectId++, set));
                }
            }

            // 1. 直线几何效应（共线只按相邻锚点配对，星穹仪可顶替 1 枚非史诗单位，禁止双星穹仪自举）。
            foreach ((Coord start, Coord end, ImmutableArray<Coord> segCells) in
                FindLineSegments(board, units, SimulUnitType.Shieldbearer, ShieldWallMinDist, ShieldWallMaxDist, LineBlocker.GroundPhysical))
            {
                var wallEdges = new HashSet<FenceEdge>();
                bool horizontal = start.Y == end.Y;
                foreach (Coord mid in segCells)
                {
                    if (mid == start || mid == end)
                    {
                        continue;
                    }

                    foreach (Coord n in board.LibertyNeighbors(mid))
                    {
                        bool perpendicular = horizontal ? n.X == mid.X : n.Y == mid.Y;
                        if (perpendicular)
                        {
                            wallEdges.Add(new FenceEdge(mid, n));
                        }
                    }
                }

                state.ShieldWallBlockedEdges.UnionWith(wallEdges);
                var line = new SimulLineEffect(owner, SimulLineKind.ShieldWall, start, end, segCells);
                allLines.Add(line);
                RegisterEffect(segCells);
            }

            foreach ((Coord start, Coord end, ImmutableArray<Coord> segCells) in
                FindLineSegments(board, units, SimulUnitType.Watchtower, CorridorMinDist, CorridorMaxDist, LineBlocker.WatchtowerCorridor))
            {
                foreach (Coord c in segCells)
                {
                    if (board.Map.IsPlayable(c))
                    {
                        state.CrossfireCells.Add(c);
                    }
                }

                var line = new SimulLineEffect(owner, SimulLineKind.CrossfireCorridor, start, end, segCells);
                allLines.Add(line);
                RegisterEffect(segCells);
            }

            foreach ((Coord start, Coord end, ImmutableArray<Coord> segCells) in
                FindLineSegments(board, units, SimulUnitType.Bastion, CorridorMinDist, CorridorMaxDist, LineBlocker.GroundPhysical))
            {
                foreach (Coord c in segCells)
                {
                    state.ProtectedCells.Add(c);
                    if (c != start && c != end && board.Map.IsPlayable(c))
                    {
                        state.BastionClaimedCells.Add(c);
                    }
                }

                var line = new SimulLineEffect(owner, SimulLineKind.BastionLine, start, end, segCells);
                allLines.Add(line);
                RegisterEffect(segCells);
            }

            var leylines = new List<(Coord Start, Coord End, ImmutableArray<Coord> Cells)>();
            foreach ((Coord start, Coord end, ImmutableArray<Coord> segCells) in
                FindLineSegments(board, units, SimulUnitType.Obelisk, LeylineMinDist, LeylineMaxDist, LineBlocker.EnergyPenetrating))
            {
                AddObeliskLink(state.ObeliskLinks, start, end);
                AddObeliskLink(state.ObeliskLinks, end, start);
                leylines.Add((start, end, segCells));
                allLines.Add(new SimulLineEffect(owner, SimulLineKind.ObeliskLeyline, start, end, segCells));
                RegisterEffect(segCells);
            }

            // 2. 三碑三角圣域（纯 long 整数叉积判定，至少 2 座真实方尖碑 + 至多 1 座星穹仪）。
            Coord[] obeliskCandidates =
            [
                .. units.Where(u => u.Type is SimulUnitType.Obelisk or SimulUnitType.Astrolabe)
                    .Select(u => u.Coord)
                    .Order(),
            ];
            for (int i = 0; i < obeliskCandidates.Length; i++)
            {
                for (int j = i + 1; j < obeliskCandidates.Length; j++)
                {
                    Coord a = obeliskCandidates[i];
                    Coord b = obeliskCandidates[j];
                    if (SimulRules.Chebyshev(a, b) > SanctuaryMaxChebyshev)
                    {
                        continue;
                    }

                    for (int k = j + 1; k < obeliskCandidates.Length; k++)
                    {
                        Coord c = obeliskCandidates[k];
                        if (SimulRules.Chebyshev(a, c) > SanctuaryMaxChebyshev || SimulRules.Chebyshev(b, c) > SanctuaryMaxChebyshev)
                        {
                            continue;
                        }

                        int astrolabes = (unitTypeAt[a] == SimulUnitType.Astrolabe ? 1 : 0)
                            + (unitTypeAt[b] == SimulUnitType.Astrolabe ? 1 : 0)
                            + (unitTypeAt[c] == SimulUnitType.Astrolabe ? 1 : 0);
                        if (astrolabes > 1)
                        {
                            continue;
                        }

                        if (Cross(a, b, c) == 0)
                        {
                            continue;
                        }

                        ImmutableArray<Coord> triCells = TriangleCells(board, a, b, c);
                        state.SanctuaryCells.UnionWith(triCells);
                        allSanctuaries.Add(new SimulSanctuaryEffect(owner, a, b, c, triCells));
                        RegisterEffect(triCells);
                    }
                }
            }

            // 3. 实时跨兵种组合技（气边相邻 + 灵脉林阵）。
            for (int i = 0; i < units.Count; i++)
            {
                (Coord a, SimulUnitType ta) = units[i];
                foreach (Coord n in board.LibertyNeighbors(a))
                {
                    if (!unitTypeAt.TryGetValue(n, out SimulUnitType tb) || n <= a)
                    {
                        continue;
                    }

                    // 烽火要塞：要塞 + 哨塔
                    if (MatchesPair(ta, tb, SimulUnitType.Bastion, SimulUnitType.Watchtower, out bool aIsBastion))
                    {
                        Coord bastion = aIsBastion ? a : n;
                        Coord tower = aIsBastion ? n : a;
                        state.FarReachCells.Add(bastion);
                        ImmutableArray<Coord> vigilance = board.LibertyNeighbors(bastion);
                        state.VigilanceCells.UnionWith(vigilance);
                        ImmutableArray<Coord> cells = [bastion, tower, .. vigilance];
                        allCombos.Add(new SimulComboEffect(owner, SimulComboKind.BeaconBastion, bastion, tower, [.. cells.Distinct().Order()]));
                        RegisterEffect(cells);
                    }

                    // 铁壁阵线：盾卫 + 要塞
                    if (MatchesPair(ta, tb, SimulUnitType.Shieldbearer, SimulUnitType.Bastion, out bool aIsShield))
                    {
                        Coord shield = aIsShield ? a : n;
                        Coord bastion = aIsShield ? n : a;
                        var protectedSet = new HashSet<Coord> { shield, bastion };
                        foreach (Coord adj in board.LibertyNeighbors(shield))
                        {
                            if (board[adj].Occupant is null)
                            {
                                protectedSet.Add(adj);
                            }
                        }

                        foreach (Coord adj in board.LibertyNeighbors(bastion))
                        {
                            if (board[adj].Occupant is null)
                            {
                                protectedSet.Add(adj);
                            }
                        }

                        state.ProtectedCells.UnionWith(protectedSet);
                        ImmutableArray<Coord> cells = [.. protectedSet.Order()];
                        allCombos.Add(new SimulComboEffect(owner, SimulComboKind.Ironwall, shield, bastion, cells));
                        RegisterEffect(cells);
                    }

                    // 穿林伏击：哨塔 + 织地师
                    if (MatchesPair(ta, tb, SimulUnitType.Watchtower, SimulUnitType.Geomancer, out bool aIsTower))
                    {
                        Coord tower = aIsTower ? a : n;
                        Coord geo = aIsTower ? n : a;
                        state.ForestAmbushCells.Add(tower);
                        state.ForestAmbushCells.Add(geo);
                        ImmutableArray<Coord> cells = [tower, geo];
                        allCombos.Add(new SimulComboEffect(owner, SimulComboKind.ForestAmbush, tower, geo, cells));
                        RegisterEffect(cells);
                    }
                }
            }

            // 灵脉林阵：织地师（或星穹仪顶替，此时端点必须为真实方尖碑）与气脉端点同整体或切比雪夫距离 ≤ 2
            foreach ((Coord start, Coord end, ImmutableArray<Coord> segCells) in leylines)
            {
                bool endpointsHaveAstrolabe = unitTypeAt[start] == SimulUnitType.Astrolabe || unitTypeAt[end] == SimulUnitType.Astrolabe;
                Coord? catalyst = null;
                foreach ((Coord u, SimulUnitType ut) in units)
                {
                    if (u == start || u == end)
                    {
                        continue;
                    }

                    bool isGeo = ut == SimulUnitType.Geomancer || (!endpointsHaveAstrolabe && ut == SimulUnitType.Astrolabe);
                    if (!isGeo)
                    {
                        continue;
                    }

                    bool nearStart = SimulRules.Chebyshev(u, start) <= AuraRadius || SamePhysicalGroup(groupByCoord, u, start);
                    bool nearEnd = SimulRules.Chebyshev(u, end) <= AuraRadius || SamePhysicalGroup(groupByCoord, u, end);
                    if (nearStart || nearEnd)
                    {
                        catalyst = u;
                        break;
                    }
                }

                if (catalyst is { } cat)
                {
                    ImmutableArray<Coord> innerPlayable = [.. segCells.Where(c => c != start && c != end && board.Map.IsPlayable(c))];
                    if (!innerPlayable.IsEmpty)
                    {
                        state.SpiritForestCells.UnionWith(innerPlayable);
                        allLines.Add(new SimulLineEffect(owner, SimulLineKind.SpiritForest, start, end, innerPlayable));
                        allCombos.Add(new SimulComboEffect(owner, SimulComboKind.SpiritForest, cat, start, innerPlayable));
                        RegisterEffect(innerPlayable);
                    }
                }
            }

            // 4. 实时光环：生机林域
            var verdantAnchors = new SortedSet<Coord>();
            foreach ((Coord c, SimulUnitType t) in units)
            {
                if (t is not (SimulUnitType.Geomancer or SimulUnitType.Astrolabe))
                {
                    continue;
                }

                bool hasPartner = units.Any(other =>
                    other.Coord != c
                    && (other.Type == SimulUnitType.Geomancer || (t == SimulUnitType.Geomancer && other.Type == SimulUnitType.Astrolabe))
                    && (SimulRules.Chebyshev(c, other.Coord) <= AuraRadius || SamePhysicalGroup(groupByCoord, c, other.Coord)));
                if (hasPartner)
                {
                    verdantAnchors.Add(c);
                }
            }

            if (verdantAnchors.Count > 0)
            {
                var groveCells = new SortedSet<Coord>();
                foreach (Coord anchor in verdantAnchors)
                {
                    groveCells.Add(anchor);
                    foreach (Coord n in board.LibertyNeighbors(anchor))
                    {
                        groveCells.Add(n);
                    }
                }

                state.VerdantGroveCells.UnionWith(groveCells);
                ImmutableArray<Coord> anchors = [.. verdantAnchors];
                ImmutableArray<Coord> cells = [.. groveCells];
                allAuras.Add(new SimulAuraEffect(owner, SimulAuraKind.VerdantGrove, anchors, cells));
                RegisterEffect(cells);
            }

            // 地脉熔炉相邻敌支援封锁（单体被动）
            foreach ((Coord c, SimulUnitType t) in units)
            {
                if (t == SimulUnitType.MagmaForge)
                {
                    state.ForgeSuppressSupportCells.UnionWith(board.LibertyNeighbors(c));
                }
            }

            // 5. 实时光环：星穹领域（与 ≥ 3 种其他不同类型同整体或切比雪夫 ≤ 2；统计域内激活多子效应数）
            foreach ((Coord c, SimulUnitType t) in units)
            {
                if (t != SimulUnitType.Astrolabe)
                {
                    continue;
                }

                var otherTypes = new HashSet<SimulUnitType>();
                foreach ((Coord otherCoord, SimulUnitType otherType) in units)
                {
                    if (otherType == SimulUnitType.Astrolabe)
                    {
                        continue;
                    }

                    if (SimulRules.Chebyshev(c, otherCoord) <= AuraRadius || SamePhysicalGroup(groupByCoord, c, otherCoord))
                    {
                        otherTypes.Add(otherType);
                    }
                }

                if (otherTypes.Count < UncalibratedAstrolabeRequiredOtherTypes)
                {
                    continue;
                }

                var domainCells = new List<Coord>();
                int minX = Math.Max(0, c.X - AuraRadius);
                int maxX = Math.Min(board.Width - 1, c.X + AuraRadius);
                int minY = Math.Max(0, c.Y - AuraRadius);
                int maxY = Math.Min(board.Height - 1, c.Y + AuraRadius);
                for (int y = minY; y <= maxY; y++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        var cell = new Coord(x, y);
                        if (board.Map.IsPlayable(cell))
                        {
                            domainCells.Add(cell);
                            state.AstrolabeDomainCells.Add(cell);
                        }
                    }
                }

                var domainSet = domainCells.ToHashSet();
                var activeInside = new List<int>();
                foreach ((int eid, HashSet<Coord> eCells) in registeredEffects)
                {
                    if (eCells.Overlaps(domainSet))
                    {
                        activeInside.Add(eid);
                    }
                }

                foreach (Coord cell in domainCells)
                {
                    if (!state.DomainEffectsAt.TryGetValue(cell, out HashSet<int>? set))
                    {
                        set = [];
                        state.DomainEffectsAt[cell] = set;
                    }

                    set.UnionWith(activeInside);
                }

                allAuras.Add(new SimulAuraEffect(owner, SimulAuraKind.AstrolabeDomain, [c], [.. domainCells], activeInside.Count));
            }
        }

        return new SimulFieldMap(byPlayer, allLines.ToImmutable(), allSanctuaries.ToImmutable(), allCombos.ToImmutable(), allAuras.ToImmutable());
    }

    // ---------- 规则查询接口 ----------

    /// <summary>物理气边 (a, b) 是否被任意敌方盾墙切断。</summary>
    public bool IsShieldWallBlockedFor(PlayerId mover, Coord a, Coord b)
    {
        var edge = new FenceEdge(a, b);
        foreach ((PlayerId owner, PlayerFieldState state) in _byPlayer)
        {
            if (owner != mover && state.ShieldWallBlockedEdges.Contains(edge))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>方尖碑跨地形气脉连接的目标点。</summary>
    public ImmutableArray<Coord> ObeliskLinksOf(PlayerId owner, Coord c) =>
        _byPlayer.TryGetValue(owner, out PlayerFieldState? state) && state.ObeliskLinks.TryGetValue(c, out SortedSet<Coord>? targets)
            ? [.. targets]
            : [];

    /// <summary>格 <paramref name="c"/> 是否处于 <paramref name="owner"/> 的生机林域内。</summary>
    public bool IsInVerdantGrove(PlayerId owner, Coord c) =>
        _byPlayer.TryGetValue(owner, out PlayerFieldState? state) && state.VerdantGroveCells.Contains(c);

    /// <summary>位于 <paramref name="supportCell"/> 的己方单位是否被敌方生机林域或敌方地脉熔炉阻断而不能提供冲突支援。</summary>
    public bool IsSupportBlocked(PlayerId owner, Coord supportCell)
    {
        foreach ((PlayerId other, PlayerFieldState state) in _byPlayer)
        {
            if (other != owner && (state.VerdantGroveCells.Contains(supportCell) || state.ForgeSuppressSupportCells.Contains(supportCell)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary><paramref name="player"/> 在 <paramref name="cell"/> 投入冲突时，来自动态场域层的战力修正项（确定性顺序）。</summary>
    public ImmutableArray<(string Label, int Delta)> ConflictCellModifiers(PlayerId player, Coord cell)
    {
        var list = ImmutableArray.CreateBuilder<(string Label, int Delta)>();
        bool immuneToCorridor = _byPlayer.TryGetValue(player, out PlayerFieldState? mine) && mine.ProtectedCells.Contains(cell);

        foreach ((PlayerId other, PlayerFieldState state) in _byPlayer.OrderBy(kv => kv.Key))
        {
            if (other == player)
            {
                continue;
            }

            if (!immuneToCorridor && state.CrossfireCells.Contains(cell))
            {
                list.Add(("交叉火廊压制", UncalibratedCrossfireConflictPenalty));
            }

            if (state.VigilanceCells.Contains(cell))
            {
                list.Add(("烽火警戒区", UncalibratedBeaconVigilancePenalty));
            }
        }

        if (mine is not null && mine.AstrolabeDomainCells.Contains(cell))
        {
            list.Add(("星穹领域加持", UncalibratedAstrolabeConflictBonus));
        }

        return list.ToImmutable();
    }

    /// <summary>站在 <paramref name="stone"/> 的己方单位是否被敌方交叉火廊剥夺覆盖能力。</summary>
    public bool IsCoverageSuppressedAt(PlayerId owner, Coord stone)
    {
        foreach ((PlayerId other, PlayerFieldState state) in _byPlayer)
        {
            if (other != owner && state.CrossfireCells.Contains(stone))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>站在 <paramref name="stone"/> 的己方单位是否具备距离 2 远距覆盖（哨塔自身或烽火要塞）。</summary>
    public bool HasFarReach(GameBoard board, PlayerId owner, Coord stone) =>
        (board[stone].Occupant is { } o && SimulUnitCodec.TryFromCarrier(o.Type, out SimulUnitType u) && u == SimulUnitType.Watchtower)
        || (_byPlayer.TryGetValue(owner, out PlayerFieldState? state) && state.FarReachCells.Contains(stone));

    /// <summary>站在 <paramref name="stone"/> 的己方单位是否可穿透林地覆盖（穿林伏击）。</summary>
    public bool HasForestAmbush(PlayerId owner, Coord stone) =>
        _byPlayer.TryGetValue(owner, out PlayerFieldState? state) && state.ForestAmbushCells.Contains(stone);

    /// <summary>目标格 <paramref name="target"/> 是否被 <paramref name="defender"/> 的石城防线或铁壁阵线保护（免疫敌方跨崖与远距覆盖）。</summary>
    public bool IsProtectedFromFarOrCliff(PlayerId defender, Coord target) =>
        _byPlayer.TryGetValue(defender, out PlayerFieldState? state) && state.ProtectedCells.Contains(target);

    /// <summary>目标格 <paramref name="target"/> 是否被任意其他玩家的石城防线或铁壁阵线保护（空保护格同样屏蔽远距/跨崖覆盖）。</summary>
    public bool IsProtectedFromFarOrCliffByOther(PlayerId attacker, Coord target)
    {
        foreach ((PlayerId owner, PlayerFieldState state) in _byPlayer)
        {
            if (owner != attacker && state.ProtectedCells.Contains(target))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>目标格 <paramref name="target"/> 是否因敌方灵脉林阵而禁止 <paramref name="attacker"/> 覆盖。</summary>
    public bool IsBlockedByEnemySpiritForest(PlayerId attacker, Coord target)
    {
        foreach ((PlayerId other, PlayerFieldState state) in _byPlayer)
        {
            if (other != attacker && state.SpiritForestCells.Contains(target))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>交叉火廊直接赋予 <paramref name="owner"/> 的额外覆盖格。</summary>
    public IReadOnlySet<Coord> CrossfireExtraCoverageCells(PlayerId owner) =>
        _byPlayer.TryGetValue(owner, out PlayerFieldState? state) ? state.CrossfireCells : EmptyCoordSet;

    /// <summary>石城防线直接独占的空中间格。</summary>
    public IReadOnlySet<Coord> BastionClaimedCells(PlayerId owner) =>
        _byPlayer.TryGetValue(owner, out PlayerFieldState? state) ? state.BastionClaimedCells : EmptyCoordSet;

    /// <summary>三碑三角圣域覆盖的格。</summary>
    public IReadOnlySet<Coord> SanctuaryCells(PlayerId owner) =>
        _byPlayer.TryGetValue(owner, out PlayerFieldState? state) ? state.SanctuaryCells : EmptyCoordSet;

    /// <summary>某格是否在 <paramref name="owner"/> 的三角圣域内。</summary>
    public bool IsInSanctuary(PlayerId owner, Coord cell) =>
        _byPlayer.TryGetValue(owner, out PlayerFieldState? state) && state.SanctuaryCells.Contains(cell);

    /// <summary>位于 <paramref name="stone"/> 的己方单位获得的场域基础军势加值（生机林域 +1 / 灵脉林阵 +2）。</summary>
    public int UnitScoreBonus(PlayerId owner, Coord stone)
    {
        if (!_byPlayer.TryGetValue(owner, out PlayerFieldState? state))
        {
            return 0;
        }

        int bonus = 0;
        if (state.VerdantGroveCells.Contains(stone))
        {
            bonus += UncalibratedVerdantGrovePowerBonus;
        }

        if (state.SpiritForestCells.Contains(stone))
        {
            bonus += UncalibratedSpiritForestPowerBonus;
        }

        return bonus;
    }

    /// <summary>位于 <paramref name="cell"/> 的己方计分领地格获得的星穹领域额外领地分。</summary>
    public int DomainTerritoryBonusAt(PlayerId owner, Coord cell) =>
        _byPlayer.TryGetValue(owner, out PlayerFieldState? state) && state.DomainEffectsAt.TryGetValue(cell, out HashSet<int>? set)
            ? set.Count
            : 0;

    // ---------- 内部确定性几何与阻断工具（供 SimulTerraformResolver 共享） ----------

    internal enum LineBlocker
    {
        GroundPhysical,
        WatchtowerCorridor,
        EnergyPenetrating,
    }

    /// <summary>
    /// 共线相邻锚点配对（允许星穹仪顶替 1 枚非史诗锚点，严禁双星穹仪互配）。
    /// </summary>
    internal static IEnumerable<(Coord Start, Coord End, ImmutableArray<Coord> Cells)> FindLineSegments(
        GameBoard board,
        IReadOnlyList<(Coord Coord, SimulUnitType Type)> units,
        SimulUnitType targetType,
        int minDist,
        int maxDist,
        LineBlocker blocker)
    {
        var candidates = units
            .Where(u => u.Type == targetType || (SimulUnitCatalog.IsNonEpic(targetType) && u.Type == SimulUnitType.Astrolabe))
            .ToList();
        if (candidates.Count < 2)
        {
            yield break;
        }

        // 横向（同 Y 按 X 升序相邻对）
        foreach (IGrouping<int, (Coord Coord, SimulUnitType Type)> row in candidates.GroupBy(u => u.Coord.Y).OrderBy(g => g.Key))
        {
            (Coord Coord, SimulUnitType Type)[] ordered = [.. row.OrderBy(u => u.Coord.X)];
            for (int i = 0; i + 1 < ordered.Length; i++)
            {
                if (TryBuildSegment(board, ordered[i], ordered[i + 1], minDist, maxDist, blocker, out ImmutableArray<Coord> cells))
                {
                    yield return (ordered[i].Coord, ordered[i + 1].Coord, cells);
                }
            }
        }

        // 纵向（同 X 按 Y 升序相邻对）
        foreach (IGrouping<int, (Coord Coord, SimulUnitType Type)> col in candidates.GroupBy(u => u.Coord.X).OrderBy(g => g.Key))
        {
            (Coord Coord, SimulUnitType Type)[] ordered = [.. col.OrderBy(u => u.Coord.Y)];
            for (int i = 0; i + 1 < ordered.Length; i++)
            {
                if (TryBuildSegment(board, ordered[i], ordered[i + 1], minDist, maxDist, blocker, out ImmutableArray<Coord> cells))
                {
                    yield return (ordered[i].Coord, ordered[i + 1].Coord, cells);
                }
            }
        }
    }

    private static bool TryBuildSegment(
        GameBoard board,
        (Coord Coord, SimulUnitType Type) a,
        (Coord Coord, SimulUnitType Type) b,
        int minDist,
        int maxDist,
        LineBlocker blocker,
        out ImmutableArray<Coord> cells)
    {
        cells = default;
        if (a.Type == SimulUnitType.Astrolabe && b.Type == SimulUnitType.Astrolabe)
        {
            return false;
        }

        int dx = b.Coord.X - a.Coord.X;
        int dy = b.Coord.Y - a.Coord.Y;
        int dist = Math.Abs(dx) + Math.Abs(dy);
        if (dist < minDist || dist > maxDist)
        {
            return false;
        }

        int stepX = Math.Sign(dx);
        int stepY = Math.Sign(dy);
        var builder = ImmutableArray.CreateBuilder<Coord>(dist + 1);
        for (int k = 0; k <= dist; k++)
        {
            builder.Add(new Coord(a.Coord.X + (stepX * k), a.Coord.Y + (stepY * k)));
        }

        cells = builder.MoveToImmutable();
        int maxEndpointHeight = Math.Max(board.Map.HeightAt(a.Coord), board.Map.HeightAt(b.Coord));

        switch (blocker)
        {
            case LineBlocker.GroundPhysical:
                for (int k = 0; k < cells.Length; k++)
                {
                    if (k > 0 && k < cells.Length - 1 && !board.Map.IsPlayable(cells[k]))
                    {
                        return false;
                    }

                    if (k > 0 && Math.Abs(board.Map.HeightAt(cells[k]) - board.Map.HeightAt(cells[k - 1])) >= TerrainData.CliffDrop)
                    {
                        return false;
                    }
                }

                return true;

            case LineBlocker.WatchtowerCorridor:
                for (int k = 1; k < cells.Length - 1; k++)
                {
                    if (board.Map.HeightAt(cells[k]) > maxEndpointHeight + 1)
                    {
                        return false;
                    }
                }

                return true;

            case LineBlocker.EnergyPenetrating:
                return true;

            default:
                return false;
        }
    }

    internal static bool MatchesPair(SimulUnitType ta, SimulUnitType tb, SimulUnitType want1, SimulUnitType want2, out bool aIsWant1)
    {
        if (ta == SimulUnitType.Astrolabe && tb == SimulUnitType.Astrolabe)
        {
            aIsWant1 = false;
            return false;
        }

        bool aFits1 = ta == want1 || (SimulUnitCatalog.IsNonEpic(want1) && ta == SimulUnitType.Astrolabe);
        bool bFits2 = tb == want2 || (SimulUnitCatalog.IsNonEpic(want2) && tb == SimulUnitType.Astrolabe);
        if (aFits1 && bFits2 && !(ta == SimulUnitType.Astrolabe && tb == SimulUnitType.Astrolabe))
        {
            aIsWant1 = true;
            return true;
        }

        bool aFits2 = ta == want2 || (SimulUnitCatalog.IsNonEpic(want2) && ta == SimulUnitType.Astrolabe);
        bool bFits1 = tb == want1 || (SimulUnitCatalog.IsNonEpic(want1) && tb == SimulUnitType.Astrolabe);
        if (aFits2 && bFits1 && !(ta == SimulUnitType.Astrolabe && tb == SimulUnitType.Astrolabe))
        {
            aIsWant1 = false;
            return true;
        }

        aIsWant1 = false;
        return false;
    }

    private static bool SamePhysicalGroup(Dictionary<Coord, Group> groupByCoord, Coord a, Coord b) =>
        groupByCoord.TryGetValue(a, out Group? ga) && groupByCoord.TryGetValue(b, out Group? gb) && ReferenceEquals(ga, gb);

    private static long Cross(Coord a, Coord b, Coord c) =>
        ((long)(b.X - a.X) * (c.Y - a.Y)) - ((long)(b.Y - a.Y) * (c.X - a.X));

    private static ImmutableArray<Coord> TriangleCells(GameBoard board, Coord a, Coord b, Coord c)
    {
        int minX = Math.Min(a.X, Math.Min(b.X, c.X));
        int maxX = Math.Max(a.X, Math.Max(b.X, c.X));
        int minY = Math.Min(a.Y, Math.Min(b.Y, c.Y));
        int maxY = Math.Max(a.Y, Math.Max(b.Y, c.Y));
        var cells = ImmutableArray.CreateBuilder<Coord>();
        for (int y = minY; y <= maxY; y++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                var p = new Coord(x, y);
                if (!board.Map.IsPlayable(p))
                {
                    continue;
                }

                long c1 = Cross(a, b, p);
                long c2 = Cross(b, c, p);
                long c3 = Cross(c, a, p);
                bool hasNeg = c1 < 0 || c2 < 0 || c3 < 0;
                bool hasPos = c1 > 0 || c2 > 0 || c3 > 0;
                if (!(hasNeg && hasPos))
                {
                    cells.Add(p);
                }
            }
        }

        return cells.ToImmutable();
    }

    private static void AddObeliskLink(Dictionary<Coord, SortedSet<Coord>> map, Coord from, Coord to)
    {
        if (!map.TryGetValue(from, out SortedSet<Coord>? set))
        {
            set = [];
            map[from] = set;
        }

        set.Add(to);
    }

    private static readonly IReadOnlySet<Coord> EmptyCoordSet = ImmutableHashSet<Coord>.Empty;

    private sealed class PlayerFieldState
    {
        internal HashSet<FenceEdge> ShieldWallBlockedEdges { get; } = [];
        internal HashSet<Coord> CrossfireCells { get; } = [];
        internal HashSet<Coord> BastionClaimedCells { get; } = [];
        internal HashSet<Coord> ProtectedCells { get; } = [];
        internal Dictionary<Coord, SortedSet<Coord>> ObeliskLinks { get; } = [];
        internal HashSet<Coord> SanctuaryCells { get; } = [];
        internal HashSet<Coord> FarReachCells { get; } = [];
        internal HashSet<Coord> VigilanceCells { get; } = [];
        internal HashSet<Coord> ForestAmbushCells { get; } = [];
        internal HashSet<Coord> SpiritForestCells { get; } = [];
        internal HashSet<Coord> VerdantGroveCells { get; } = [];
        internal HashSet<Coord> ForgeSuppressSupportCells { get; } = [];
        internal HashSet<Coord> AstrolabeDomainCells { get; } = [];
        internal Dictionary<Coord, HashSet<int>> DomainEffectsAt { get; } = [];
    }
}
