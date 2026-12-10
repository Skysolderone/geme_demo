using System.Collections.Immutable;
using Siege.Core.Board;
using Siege.Core.Recruit;
using Siege.Presentation.Recruit;
using Siege.Presentation.Text;

namespace Siege.Core.Tests.Simul;

/// <summary>
/// Stage 2（2026-11-21-clash-recruit-reveal-design.md）：回合开始"征召开始"三拍横幅、盲盒防剧透翻牌、四档可替换品质与一键翻开。
/// </summary>
public sealed class 征召翻牌与品质Tests
{
    private static RecruitPanelView MakePanel(params (PieceType Type, bool Picked, bool Selectable)[] specs)
    {
        ImmutableArray<RecruitCandidateView> candidates =
        [
            .. specs.Select((s, i) => new RecruitCandidateView(i, s.Type, s.Picked, s.Selectable, s.Selectable ? null : "类型槽已满")),
        ];
        return new RecruitPanelView(new PlayerId(0), candidates, FreePickCount: 2, PicksMade: 0, TypeSlots: 3, OccupiedSlots: 2);
    }

    [Fact]
    public void 品质解析四级优先级与十兵种全覆盖()
    {
        Assert.Equal(CardQualityTier.Common, CardQualityResolver.DefaultFor(PieceType.Basic));
        Assert.Equal(CardQualityTier.Common, CardQualityResolver.DefaultFor(PieceType.Boundary));
        Assert.Equal(CardQualityResolver.DefaultFor(PieceType.Basic), CardQualityResolver.DefaultFor(PieceType.Artisan));
        Assert.Equal(CardQualityTier.Uncommon, CardQualityResolver.DefaultFor(PieceType.Fortress));
        Assert.Equal(CardQualityTier.Uncommon, CardQualityResolver.DefaultFor(PieceType.Line));
        Assert.Equal(CardQualityTier.Uncommon, CardQualityResolver.DefaultFor(PieceType.Chain));
        Assert.Equal(CardQualityTier.Rare, CardQualityResolver.DefaultFor(PieceType.Synergy));
        Assert.Equal(CardQualityTier.Rare, CardQualityResolver.DefaultFor(PieceType.Sentry));
        Assert.Equal(CardQualityTier.Rare, CardQualityResolver.DefaultFor(PieceType.Bannerman));
        Assert.Equal(CardQualityTier.Epic, CardQualityResolver.DefaultFor(PieceType.Multiplier));

        var resolver = new CardQualityResolver();
        resolver.SetTypeOverride(PieceType.Basic, CardQualityTier.Uncommon);
        Assert.Equal(CardQualityTier.Uncommon, resolver.Resolve(PieceType.Basic));

        resolver.CustomResolver = (type, _) => type == PieceType.Basic ? CardQualityTier.Rare : null;
        Assert.Equal(CardQualityTier.Rare, resolver.Resolve(PieceType.Basic));
        Assert.Equal(CardQualityTier.Uncommon, resolver.Resolve(PieceType.Line));

        var ctx = new Dictionary<string, string> { [CardQualityResolver.ContextKey] = "epic" };
        Assert.Equal(CardQualityTier.Epic, resolver.Resolve(PieceType.Basic, ctx));
    }

    [Fact]
    public void 横幅三拍计时与不可跳过阻断以及跳过恢复口径()
    {
        RecruitPanelView panel = MakePanel((PieceType.Basic, false, true), (PieceType.Multiplier, false, true));
        var ctrl = new RecruitRevealController();
        ctrl.BeginRound(1, panel);

        Assert.Equal(RecruitBannerStage.Enter, ctrl.Snapshot.BannerStage);
        Assert.True(ctrl.Snapshot.BannerBlocksInput);
        Assert.Equal([RecruitRevealCue.BannerIn], ctrl.DrainCues());
        Assert.Equal(RecruitCardClickResult.Ignored, ctrl.ClickCard(0));

        ctrl.Advance(420);
        Assert.Equal(RecruitBannerStage.Hold, ctrl.Snapshot.BannerStage);
        Assert.True(ctrl.Snapshot.BannerBlocksInput);

        ImmutableArray<RecruitRevealCue> exitCues = ctrl.Advance(720);
        Assert.Equal(RecruitBannerStage.Exit, ctrl.Snapshot.BannerStage);
        Assert.Contains(RecruitRevealCue.BannerOut, exitCues);

        ctrl.Advance(420);
        Assert.Equal(RecruitBannerStage.None, ctrl.Snapshot.BannerStage);
        Assert.False(ctrl.Snapshot.BannerBlocksInput);
        Assert.True(ctrl.Snapshot.PanelVisible);
        Assert.Equal(0, ctrl.Snapshot.PanelFadePermille);

        ctrl.Advance(260);
        Assert.Equal(1000, ctrl.Snapshot.PanelFadePermille);

        // 跳过横幅恢复：仍为卡背、无横幅阻断
        ctrl.BeginRound(2, panel, skipBanner: true);
        Assert.Equal(RecruitBannerStage.None, ctrl.Snapshot.BannerStage);
        Assert.False(ctrl.Snapshot.BannerBlocksInput);
        Assert.True(ctrl.Snapshot.PanelVisible);
        Assert.False(ctrl.Snapshot.Cards[0].IsFaceUp);

        // 无人值守 instant：无横幅且直接翻正
        ctrl.BeginRound(3, panel, instant: true);
        Assert.Equal(RecruitBannerStage.None, ctrl.Snapshot.BannerStage);
        Assert.All(ctrl.Snapshot.Cards, c => Assert.True(c.IsFaceUp && c.CanShowCardPreview));

        // 无可选候选：不播横幅
        ctrl.BeginRound(4, MakePanel((PieceType.Basic, true, false)));
        Assert.Equal(RecruitBannerStage.None, ctrl.Snapshot.BannerStage);
        Assert.Empty(ctrl.Snapshot.Cards);
    }

    [Fact]
    public void 盲盒翻过半前不剧透且两次点击拾取槽满也可翻开()
    {
        RecruitPanelView panel = MakePanel((PieceType.Multiplier, false, true), (PieceType.Bannerman, false, false));
        var ctrl = new RecruitRevealController();
        ctrl.BeginRound(1, panel, skipBanner: true);

        RecruitCardVisualState epicCard = ctrl.Snapshot.Cards[0];
        Assert.Equal(RecruitCardFaceState.FaceDown, epicCard.Face);
        Assert.False(epicCard.CanShowCardPreview);

        // 第一次点击：开始翻牌（Epic 先进入 90ms PreShake），不拾取
        Assert.Equal(RecruitCardClickResult.Flipped, ctrl.ClickCard(0));
        Assert.Contains(RecruitRevealCue.CardFlipHighRarity, ctrl.DrainCues());
        Assert.Equal(RecruitCardFaceState.PreShake, ctrl.Snapshot.Cards[0].Face);
        Assert.False(ctrl.Snapshot.Cards[0].CanShowCardPreview);
        Assert.Equal(RecruitCardClickResult.Ignored, ctrl.ClickCard(0));

        // 过 PreShake(90) + 100ms 仍在 FlippingToEdge：仍不得剧透
        ctrl.Advance(190);
        Assert.Equal(RecruitCardFaceState.FlippingToEdge, ctrl.Snapshot.Cards[0].Face);
        Assert.False(ctrl.Snapshot.Cards[0].CanShowCardPreview);

        // 过完 FlipHalf(160) 进入 EdgePause(160)：仍不得剧透
        ctrl.Advance(100);
        Assert.Equal(RecruitCardFaceState.EdgePause, ctrl.Snapshot.Cards[0].Face);
        Assert.False(ctrl.Snapshot.Cards[0].CanShowCardPreview);

        // 跨过 EdgePause 进入 FlippingToFront：此时起允许展示正面
        ctrl.Advance(125);
        Assert.Equal(RecruitCardFaceState.FlippingToFront, ctrl.Snapshot.Cards[0].Face);
        Assert.True(ctrl.Snapshot.Cards[0].CanShowCardPreview);

        ctrl.Advance(300);
        Assert.Equal(RecruitCardFaceState.FaceUp, ctrl.Snapshot.Cards[0].Face);
        Assert.Equal(RecruitCardClickResult.PickRequested, ctrl.ClickCard(0));

        // 槽满不可选卡同样可点击翻开查看，但二次点击不请求拾取
        Assert.Equal(RecruitCardClickResult.Flipped, ctrl.ClickCard(1));
        ctrl.Advance(1000);
        Assert.True(ctrl.Snapshot.Cards[1].IsFaceUp);
        Assert.True(ctrl.Snapshot.Cards[1].IsBlocked);
        Assert.Equal(RecruitCardClickResult.Ignored, ctrl.ClickCard(1));
    }

    [Fact]
    public void 同步候选不重置其余卡已翻开状态()
    {
        var ctrl = new RecruitRevealController();
        ctrl.BeginRound(1, MakePanel((PieceType.Basic, false, true), (PieceType.Line, false, true), (PieceType.Synergy, false, true)), skipBanner: true);
        Assert.Equal(RecruitCardClickResult.Flipped, ctrl.ClickCard(0));
        Assert.Equal(RecruitCardClickResult.Flipped, ctrl.ClickCard(1));
        ctrl.Advance(600);
        Assert.True(ctrl.Snapshot.Cards[0].IsFaceUp);
        Assert.True(ctrl.Snapshot.Cards[1].IsFaceUp);
        Assert.False(ctrl.Snapshot.Cards[2].IsFaceUp);

        ctrl.SyncOffers(MakePanel((PieceType.Basic, true, false), (PieceType.Line, false, true), (PieceType.Synergy, false, true)));
        Assert.True(ctrl.Snapshot.Cards[0].IsPicked);
        Assert.True(ctrl.Snapshot.Cards[1].IsFaceUp);
        Assert.False(ctrl.Snapshot.Cards[2].IsFaceUp);
    }

    [Fact]
    public void 一键翻开按品质交错触发且运行与全正面时禁用()
    {
        var ctrl = new RecruitRevealController();
        ctrl.BeginRound(
            1,
            MakePanel(
                (PieceType.Basic, false, true),      // Common: extra 0 -> next +220ms
                (PieceType.Fortress, false, true),   // Uncommon: extra 0 -> next +220ms
                (PieceType.Synergy, false, true),    // Rare: extra 180 -> next +400ms
                (PieceType.Multiplier, false, true), // Epic: extra 240 -> next +460ms
                (PieceType.Chain, false, true)),
            skipBanner: true);

        Assert.True(ctrl.Snapshot.CanRevealAll);
        Assert.True(ctrl.RevealAll());
        Assert.True(ctrl.Snapshot.RevealAllRunning);
        Assert.False(ctrl.Snapshot.CanRevealAll);
        Assert.Equal([RecruitRevealCue.RevealAllStart, RecruitRevealCue.CardFlip], ctrl.DrainCues());
        Assert.Equal(RecruitCardFaceState.FlippingToEdge, ctrl.Snapshot.Cards[0].Face);
        Assert.Equal(RecruitCardFaceState.FaceDown, ctrl.Snapshot.Cards[1].Face);

        // +220ms：第 1 张（Basic 之后 220ms）开翻
        ctrl.Advance(220);
        Assert.NotEqual(RecruitCardFaceState.FaceDown, ctrl.Snapshot.Cards[1].Face);
        Assert.Equal(RecruitCardFaceState.FaceDown, ctrl.Snapshot.Cards[2].Face);

        // +220ms：第 2 张（Fortress 之后 220ms）开翻
        ImmutableArray<RecruitRevealCue> c2 = ctrl.Advance(220);
        Assert.NotEqual(RecruitCardFaceState.FaceDown, ctrl.Snapshot.Cards[2].Face);
        Assert.Contains(RecruitRevealCue.CardFlipHighRarity, c2);

        // +220ms：因前一张是 Rare（+180ms 额外顿点），+220ms 时第 3 张还未翻
        ctrl.Advance(220);
        Assert.Equal(RecruitCardFaceState.FaceDown, ctrl.Snapshot.Cards[3].Face);

        // 再 +180ms（合计 400ms）：第 3 张 Epic 开翻
        ctrl.Advance(180);
        Assert.NotEqual(RecruitCardFaceState.FaceDown, ctrl.Snapshot.Cards[3].Face);
        Assert.Equal(RecruitCardFaceState.FaceDown, ctrl.Snapshot.Cards[4].Face);

        // 再 +400ms（< 460ms）：第 4 张因 Epic 额外 240ms 顿点仍未翻
        ctrl.Advance(400);
        Assert.Equal(RecruitCardFaceState.FaceDown, ctrl.Snapshot.Cards[4].Face);

        // 再 +60ms（合计 460ms）：第 4 张开翻
        ctrl.Advance(60);
        Assert.NotEqual(RecruitCardFaceState.FaceDown, ctrl.Snapshot.Cards[4].Face);

        ctrl.Advance(1000);
        Assert.False(ctrl.Snapshot.RevealAllRunning);
        Assert.False(ctrl.Snapshot.CanRevealAll);
        Assert.All(ctrl.Snapshot.Cards, c => Assert.True(c.IsFaceUp));

        // 征召禁用词检查
        foreach (string text in new[] { SimulTexts.RecruitBannerTitle(1), SimulTexts.RecruitBannerSubtitle, SimulTexts.RecruitCardBackHint, SimulTexts.RecruitRevealAll, SimulTexts.RecruitRevealAllRunning })
        {
            foreach (string bad in new[] { "棋盘", "棋子", "大回合" })
            {
                Assert.DoesNotContain(bad, text, StringComparison.Ordinal);
            }
        }
    }
}
