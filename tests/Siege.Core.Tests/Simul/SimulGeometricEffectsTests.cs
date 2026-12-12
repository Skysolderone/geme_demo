using System.Collections.Immutable;
using System.Numerics;
using Siege.Core.Board;
using Siege.Core.Scoring;
using Siege.Core.Simul;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>
/// openspec/changes/simul-unit-redesign —— Requirement: 空间几何连线与三角圣域。
/// 验证盾墙（单向断气 + 共线不重叠）、交叉火廊（额外覆盖 + 敌冲突 -2 + 禁覆 + 高差阻断）、
/// 石城防线（空中间格独占 + 免远距跨崖）、双碑气脉（跨深水/障碍合串共享退路）、
/// 三碑三角圣域（OpenSpec C3/G3/E7 → 3 算例 + 四碑双三角不叠乘，守卫 M2）。
/// </summary>
public sealed class SimulGeometricEffectsTests
{
    private static readonly PieceType Shield = SimulUnitCodec.ToCarrier(SimulUnitType.Shieldbearer);
    private static readonly PieceType Tower = SimulUnitCodec.ToCarrier(SimulUnitType.Watchtower);
    private static readonly PieceType Bastion = SimulUnitCodec.ToCarrier(SimulUnitType.Bastion);
    private static readonly PieceType Obelisk = SimulUnitCodec.ToCarrier(SimulUnitType.Obelisk);

    [Fact]
    public void 盾墙单向切断敌气边且共线相邻不重叠()
    {
        // P0 三枚共线盾卫 C5、E5、G5（d=2 与 d=2），形成两段不重叠盾墙（阻断 D5-D4/D5-D6 与 F5-F4/F5-F6）。
        // 敌子 P1 在 D4 被堵（若四周其余气边也被封，P0 盾墙阻止 D4 从 D5 获取气，导致 P1 死而 P0 己方不受盾墙阻挡）。
        SimulFlow flow = Started(2, f =>
        {
            f.Debug.Place(P0, Shield, Coord.Parse("C5"), Coord.Parse("E5"), Coord.Parse("G5"));
            // 用 P0 筑工（在 S0 上不形成新玩法盾墙、亦不触发本回合改地）围住 P1 的 D4 的其余三个方向 C4 / D3 / E4（均保留外气），仅留 D5-D4 气边穿过盾墙 D5
            f.Debug.Place(P0, SimulUnitCodec.ToCarrier(SimulUnitType.Builder), Coord.Parse("C4"), Coord.Parse("D3"), Coord.Parse("E4"));
            f.Debug.Place(P1, Shield, Coord.Parse("D4"));
        }, round: 4);

        Assert.Equal(2, flow.Field.Lines.Count(l => l.Owner == P0 && l.Kind == SimulLineKind.ShieldWall));
        Assert.Contains(flow.Field.Lines, l => l.Kind == SimulLineKind.ShieldWall && l.Start == Coord.Parse("C5") && l.End == Coord.Parse("E5"));
        Assert.Contains(flow.Field.Lines, l => l.Kind == SimulLineKind.ShieldWall && l.Start == Coord.Parse("E5") && l.End == Coord.Parse("G5"));

        // 对敌方 P1：D4-D5 被盾墙切断
        Assert.True(flow.Field.IsShieldWallBlockedFor(P1, Coord.Parse("D4"), Coord.Parse("D5")));
        Assert.DoesNotContain(Coord.Parse("D5"), SimulCaptureResolver.EffectiveLibertyNeighbors(flow.Board, flow.Field, P1, Coord.Parse("D4")));
        // 对己方 P0：气边照常畅通
        Assert.False(flow.Field.IsShieldWallBlockedFor(P0, Coord.Parse("D4"), Coord.Parse("D5")));
        Assert.Contains(Coord.Parse("D5"), SimulCaptureResolver.EffectiveLibertyNeighbors(flow.Board, flow.Field, P0, Coord.Parse("D4")));

        // P1 的 D4 因 D4-D5 被盾墙切断、三面被堵，有效气为 0，提交空批后直接被提
        flow.SubmitRestEmpty();
        SimulRoundReport report = flow.ResolveRound();
        Assert.Contains(report.Removed, s => s.Coord == Coord.Parse("D4") && s.Owner == P1);
    }

    [Fact]
    public void 交叉火廊给己覆与敌冲突减二且禁止敌覆盖并受高地阻断()
    {
        // P0 双哨塔 D4、G4（d=3），火廊覆盖 D4-E4-F4-G4；P1 站在 E4 被火廊剥夺覆盖能力；
        // 另外一组双哨塔 D9、G9（与 D4/G4 间距 5 > 4，互不连线）中间 F9 高度 2（> maxEndpointHeight + 1 = 1）应阻断不成形。
        TerrainData terrain = new(
            new[] { ("F9", 2) }.ToImmutableDictionary(x => Coord.Parse(x.Item1), x => x.Item2),
            ImmutableDictionary<Coord, Surface>.Empty,
            [],
            []);

        SimulFlow flow = Started(2, f =>
        {
            f.Debug.Place(P0, Tower, Coord.Parse("D4"), Coord.Parse("G4"));
            f.Debug.Place(P0, Tower, Coord.Parse("D9"), Coord.Parse("G9"));
            f.Debug.Place(P1, Shield, Coord.Parse("E4"));
        }, round: 4, terrain: terrain);

        // 仅 D4-G4 成廊，D8-G8 被 h=2 高地阻断
        SimulLineEffect corridor = Assert.Single(flow.Field.Lines, l => l.Owner == P0 && l.Kind == SimulLineKind.CrossfireCorridor);
        Assert.Equal(Coord.Parse("D4"), corridor.Start);
        Assert.Equal(Coord.Parse("G4"), corridor.End);

        // 冲突负修正 -2，且 E4 上 P1 被禁覆（不覆盖 E3）
        Assert.Contains(("交叉火廊压制", SimulFieldMap.UncalibratedCrossfireConflictPenalty), flow.Field.ConflictCellModifiers(P1, Coord.Parse("E4")));
        Assert.True(flow.Field.IsCoverageSuppressedAt(P1, Coord.Parse("E4")));
        Assert.DoesNotContain(Coord.Parse("E3"), flow.Power!.Of(P1).Territory);
        Assert.Contains(Coord.Parse("F4"), flow.Power!.Of(P0).Territory);
    }

    [Fact]
    public void 石城防线独占中间格且全线免疫远距与跨崖覆盖()
    {
        // P0 双要塞 C5、F5（d=3）形成石城防线：D5、E5 直接独占；
        // P1 在 D3 部署哨塔（远距 2 覆盖 D5）并在 F4 站在 h=2 悬崖上向下覆盖 F5：两者均被石城防线屏蔽。
        TerrainData terrain = new(
            new[] { ("F4", 2) }.ToImmutableDictionary(x => Coord.Parse(x.Item1), x => x.Item2),
            ImmutableDictionary<Coord, Surface>.Empty,
            [],
            []);

        SimulFlow flow = Started(2, f =>
        {
            f.Debug.Place(P0, Bastion, Coord.Parse("C5"), Coord.Parse("F5"));
            f.Debug.Place(P1, Tower, Coord.Parse("D3"));
            f.Debug.Place(P1, Shield, Coord.Parse("F4"));
        }, round: 4, terrain: terrain);

        Assert.Contains(flow.Field.Lines, l => l.Owner == P0 && l.Kind == SimulLineKind.BastionLine);
        Assert.True(flow.Field.IsProtectedFromFarOrCliff(P0, Coord.Parse("D5")));
        Assert.True(flow.Field.IsProtectedFromFarOrCliff(P0, Coord.Parse("F5")));
        Assert.Contains(Coord.Parse("D5"), flow.Power!.Of(P0).Territory);
        Assert.Contains(Coord.Parse("E5"), flow.Power!.Of(P0).Territory);
    }

    [Fact]
    public void 双碑气脉跨未架桥深水合并整体并共享退路()
    {
        // D4-D6 被未架桥深水/林地隔开：P0 方尖碑 D4、D7（d=3）；P1 围住 D4 四邻中的三面、仅剩 D3 被 P1 填满也活，因经气脉共享 D7 的空四邻！
        TerrainData deep = new(
            ImmutableDictionary<Coord, int>.Empty,
            new[] { ("D5", Surface.DeepWater), ("D6", Surface.DeepWater) }.ToImmutableDictionary(x => Coord.Parse(x.Item1), x => x.Item2),
            [],
            []);

        SimulFlow flow = Started(2, f =>
        {
            f.Debug.Place(P0, Obelisk, Coord.Parse("D4"), Coord.Parse("D7"));
            f.Debug.Place(P1, Shield, Coord.Parse("C4"), Coord.Parse("E4"), Coord.Parse("D3"));
        }, round: 4, terrain: deep);

        Assert.Contains(flow.Field.Lines, l => l.Owner == P0 && l.Kind == SimulLineKind.ObeliskLeyline);
        ImmutableArray<Group> p0Groups = [.. SimulCaptureResolver.EffectiveGroups(flow.Board, flow.Field).Where(g => g.Owner == P0)];
        Group merged = Assert.Single(p0Groups);
        Assert.Contains(Coord.Parse("D4"), merged.Stones);
        Assert.Contains(Coord.Parse("D7"), merged.Stones);
        Assert.NotEmpty(SimulCaptureResolver.EffectiveLiberties(flow.Board, flow.Field, merged));

        flow.SubmitRestEmpty();
        SimulRoundReport report = flow.ResolveRound();
        Assert.Equal(P0, flow.OwnerAt("D4"));
        Assert.Equal(P0, flow.OwnerAt("D7"));
    }

    [Fact]
    public void 三碑三角圣域精确整数倍率且重叠双三角不叠乘()
    {
        // 算例 1（OpenSpec exact example）：三座方尖碑分别位于 C3、G3、E7 构成不共线三角圣域；
        // 域内 D4、E4 相邻构成 1 个含 2 枚基础军势 1 单位的整体 → 指数 +1（×1.5），整体军势 ⌊(1 + 1) × 3 / 2⌋ = 3；
        // 域内完全无覆盖的中立可落子空格归己方独占。
        SimulFlow exact = Started(2, f =>
        {
            f.Debug.Place(P0, Obelisk, Coord.Parse("C3"), Coord.Parse("G3"), Coord.Parse("E7"));
            f.Debug.Place(P0, Shield, Coord.Parse("D4"), Coord.Parse("E4"));
        }, options: new SimulOptions { ScoringVersion = ScoringVersion.V1 });

        SimulSanctuaryEffect sanctuary = Assert.Single(exact.Field.Sanctuaries);
        Assert.Equal(P0, sanctuary.Owner);
        GroupPower innerGroup = exact.Power!.Of(P0).Base.Groups.Single(g => g.Stones.Contains(Coord.Parse("D4")));
        Assert.Equal(1, innerGroup.RelicExponent);
        Assert.Equal(new BigInteger(3), innerGroup.Power);

        // E5 在三角内但离 C3/G3/E7/D4/E4 均无相邻覆盖，应靠圣域归入 P0 领地
        Assert.Contains(Coord.Parse("E5"), exact.Power.Of(P0).Territory);

        // 算例 2（守卫 M2）：再多放一座方尖碑 E8 形成两个重叠三角（C3-G3-E7 与 C3-G3-E8），
        // 域内 D4-E4 同在两三角内部，但整体倍率指数只计一次 +1（军势仍为 3，严禁叠乘为 ×2.25 的 4）。
        SimulFlow overlap = Started(2, f =>
        {
            f.Debug.Place(P0, Obelisk, Coord.Parse("C3"), Coord.Parse("G3"), Coord.Parse("E7"), Coord.Parse("E8"));
            f.Debug.Place(P0, Shield, Coord.Parse("D4"), Coord.Parse("E4"));
        }, options: new SimulOptions { ScoringVersion = ScoringVersion.V1 });

        Assert.True(overlap.Field.Sanctuaries.Count(s => s.Owner == P0 && s.Cells.Contains(Coord.Parse("D4"))) >= 2);
        GroupPower overlapInner = overlap.Power!.Of(P0).Base.Groups.Single(g => g.Stones.Contains(Coord.Parse("D4")));
        Assert.Equal(1, overlapInner.RelicExponent);
        Assert.Equal(new BigInteger(3), overlapInner.Power);
    }
}
