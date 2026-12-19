using System.Collections.Immutable;
using Siege.Core.Board;

namespace Siege.Core.Simul;

/// <summary>教学沙盘初始盘面上的一枚预置单位。</summary>
public sealed record SimulTutorialStone(PlayerId Owner, Coord Coord, PieceType Type);

/// <summary>教学沙盘某名玩家的初始手牌配置（载体类型与枚数）。</summary>
public sealed record SimulTutorialHand(PlayerId Player, ImmutableArray<(PieceType Type, int Count)> Entries);

/// <summary>教学沙盘某名玩家在开局回合的固定盲盒征召候选。</summary>
public sealed record SimulTutorialRecruitOffer(PlayerId Player, ImmutableArray<PieceType> Candidates);

/// <summary>
/// 同时部署教学沙盘（新手引导）的不可变建局参数：共用真实 <see cref="SimulFlow"/> 规则引擎与合法地图校验，
/// 仅在开局时固定座位、手牌、预置棋子、起始回合与盲盒候选。零浮点、零随机消费。
/// </summary>
public sealed record SimulTutorialSetup(
    string MapId,
    ulong Seed,
    ImmutableArray<(PlayerId Player, int Zone)> Seats,
    int StartRound,
    ImmutableArray<PlayerId> StartOrder,
    ImmutableArray<SimulTutorialStone> InitialStones,
    ImmutableArray<SimulTutorialHand> InitialHands,
    ImmutableArray<SimulTutorialRecruitOffer> RecruitOffers,
    bool SuppressRelics = true);
