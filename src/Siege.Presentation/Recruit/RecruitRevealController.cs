using System.Collections.Immutable;
using Siege.Core.Board;
using Siege.Core.Recruit;

namespace Siege.Presentation.Recruit;

/// <summary>征召开场横幅阶段（三拍不可跳过，随后面板淡入）。</summary>
public enum RecruitBannerStage
{
    None,
    Enter,
    Hold,
    Exit,
}

/// <summary>单张盲盒征召卡的翻牌阶段。</summary>
public enum RecruitCardFaceState
{
    FaceDown,
    PreShake,
    FlippingToEdge,
    EdgePause,
    FlippingToFront,
    FaceUp,
}

/// <summary>征召横幅与翻牌音效提示。</summary>
public enum RecruitRevealCue
{
    BannerIn,
    BannerOut,
    CardFlip,
    CardFlipHighRarity,
    RevealAllStart,
}

/// <summary>点击单张盲盒卡后的动作结果。</summary>
public enum RecruitCardClickResult
{
    Ignored,
    Flipped,
    PickRequested,
}

/// <summary>单张盲盒卡的实时呈现状态（零浮点：缩放、震动、闪光均为千分比）。</summary>
public sealed record RecruitCardVisualState(
    int Index,
    PieceType Type,
    CardQualityTier Quality,
    RecruitCardFaceState Face,
    int StageProgressPermille,
    int ScaleXPermille,
    int ScaleYPermille,
    int ShakeOffsetPermille,
    int FlashPermille,
    bool IsFaceUp,
    bool CanShowCardPreview,
    bool IsPicked,
    bool IsBlocked);

/// <summary>盲盒征召控制器对当前帧的不可变快照。</summary>
public sealed record RecruitRevealSnapshot(
    int Round,
    RecruitBannerStage BannerStage,
    int BannerProgressPermille,
    bool BannerBlocksInput,
    int PanelFadePermille,
    bool PanelVisible,
    bool AutoOpened,
    bool RevealAllRunning,
    bool CanRevealAll,
    ImmutableArray<RecruitCardVisualState> Cards);

/// <summary>
/// 新玩法盲盒征召表现控制器（2026-11-21-clash-recruit-reveal-design.md）：
/// 管回合开始"征召开始"三拍横幅（420 + 720 + 420 = 1560 ms）、面板淡入（260 ms）、
/// 盲盒卡背防剧透（翻过半之前 <c>CanShowCardPreview == false</c>）、单张翻牌与"一键翻开"交错翻牌。
/// 全程纯整数（毫秒与千分比），零浮点，零规则计算。
/// </summary>
public sealed class RecruitRevealController
{
    public const int BannerEnterMs = 420;
    public const int BannerHoldMs = 720;
    public const int BannerExitMs = 420;
    public const int BannerTotalMs = BannerEnterMs + BannerHoldMs + BannerExitMs;
    public const int PanelFadeMs = 260;
    public const int RevealAllBaseStepMs = 220;
    public const int FullPermille = 1000;
    private const int EdgeScaleXPermille = 40;

    private sealed class CardSlot
    {
        public int Index;
        public PieceType Type;
        public CardQualityTier Quality;
        public RecruitCardFaceState Face;
        public int StageElapsedMs;
        public int StageDurationMs;
        public bool IsPicked;
        public bool IsBlocked;
    }

    private sealed class RevealQueueItem
    {
        public int Index;
        public int DelayRemainingMs;
    }

    private readonly CardQualityResolver _qualityResolver;
    private readonly List<CardSlot> _cards = [];
    private readonly Queue<RevealQueueItem> _revealQueue = new();
    private readonly List<RecruitRevealCue> _pendingCues = [];

    private int _round;
    private RecruitBannerStage _bannerStage;
    private int _bannerStageElapsedMs;
    private int _panelFadeElapsedMs;
    private bool _panelFading;
    private bool _panelVisible;
    private bool _autoOpened;
    private bool _revealAllRunning;

    public RecruitRevealController(CardQualityResolver? qualityResolver = null)
    {
        _qualityResolver = qualityResolver ?? new CardQualityResolver();
    }

    /// <summary>品质解析器（支持在运行时替换规则、设置覆盖或上下文）。</summary>
    public CardQualityResolver QualityResolver => _qualityResolver;

    /// <summary>最近一次状态快照明细。</summary>
    public RecruitRevealSnapshot Snapshot => BuildSnapshot();

    /// <summary>清空全部盲盒与横幅状态（回合结束或对局结束时调用）。</summary>
    public void Reset()
    {
        _round = 0;
        _bannerStage = RecruitBannerStage.None;
        _bannerStageElapsedMs = 0;
        _panelFadeElapsedMs = 0;
        _panelFading = false;
        _panelVisible = false;
        _autoOpened = false;
        _revealAllRunning = false;
        _cards.Clear();
        _revealQueue.Clear();
        _pendingCues.Clear();
        RebuildSnapshotCache();
    }

    /// <summary>
    /// 进入某回合的征召表现：
    /// <list type="bullet">
    /// <item>没有可拾取候选时直接空闲，不播横幅；</item>
    /// <item><paramref name="instant"/>：无人值守 / 快进模式——全部直接翻正且不播横幅；</item>
    /// <item><paramref name="skipBanner"/>：恢复或重开面板——跳过横幅、保留背面盲盒、直接显示面板；</item>
    /// <item>正常流程：播三拍"征召开始"横幅并阻断输入，横幅结束后自动打开并淡入盲盒面板。</item>
    /// </list>
    /// </summary>
    public void BeginRound(
        int round,
        RecruitPanelView? panel,
        bool skipBanner = false,
        bool instant = false,
        IReadOnlyDictionary<int, IReadOnlyDictionary<string, string>>? cardContexts = null)
    {
        Reset();
        if (panel is null || panel.Candidates.IsEmpty || !panel.Candidates.Any(c => !c.IsPicked))
        {
            return;
        }

        _round = round;
        foreach (RecruitCandidateView candidate in panel.Candidates)
        {
            IReadOnlyDictionary<string, string>? ctx = cardContexts is not null && cardContexts.TryGetValue(candidate.Index, out var found) ? found : null;
            CardQualityTier quality = _qualityResolver.Resolve(candidate.Type, ctx);
            _cards.Add(new CardSlot
            {
                Index = candidate.Index,
                Type = candidate.Type,
                Quality = quality,
                Face = instant || candidate.IsPicked ? RecruitCardFaceState.FaceUp : RecruitCardFaceState.FaceDown,
                StageElapsedMs = 0,
                StageDurationMs = 0,
                IsPicked = candidate.IsPicked,
                IsBlocked = !candidate.IsPicked && !candidate.IsSelectable,
            });
        }

        if (instant)
        {
            _bannerStage = RecruitBannerStage.None;
            _panelVisible = true;
            _panelFading = false;
            _panelFadeElapsedMs = PanelFadeMs;
            _autoOpened = false;
        }
        else if (skipBanner)
        {
            _bannerStage = RecruitBannerStage.None;
            _panelVisible = true;
            _panelFading = false;
            _panelFadeElapsedMs = PanelFadeMs;
            _autoOpened = true;
        }
        else
        {
            _bannerStage = RecruitBannerStage.Enter;
            _bannerStageElapsedMs = 0;
            _panelVisible = false;
            _panelFading = false;
            _panelFadeElapsedMs = 0;
            _autoOpened = true;
            _pendingCues.Add(RecruitRevealCue.BannerIn);
        }

        RebuildSnapshotCache();
    }

    /// <summary>
    /// 在选取候选、关闭重开等场景下增量同步面板候选：保留仍存在的牌的翻开/动画状态，不重新盖回牌背。
    /// </summary>
    public void SyncOffers(
        RecruitPanelView? panel,
        IReadOnlyDictionary<int, IReadOnlyDictionary<string, string>>? cardContexts = null)
    {
        if (panel is null || panel.Candidates.IsEmpty)
        {
            _cards.Clear();
            _revealQueue.Clear();
            _revealAllRunning = false;
            RebuildSnapshotCache();
            return;
        }

        var oldByIndex = _cards.ToDictionary(c => c.Index);
        _cards.Clear();
        foreach (RecruitCandidateView candidate in panel.Candidates)
        {
            if (oldByIndex.TryGetValue(candidate.Index, out CardSlot? existing) && existing.Type == candidate.Type)
            {
                existing.IsPicked = candidate.IsPicked;
                existing.IsBlocked = !candidate.IsPicked && !candidate.IsSelectable;
                if (candidate.IsPicked)
                {
                    existing.Face = RecruitCardFaceState.FaceUp;
                    existing.StageElapsedMs = 0;
                    existing.StageDurationMs = 0;
                }

                _cards.Add(existing);
            }
            else
            {
                IReadOnlyDictionary<string, string>? ctx = cardContexts is not null && cardContexts.TryGetValue(candidate.Index, out var found) ? found : null;
                _cards.Add(new CardSlot
                {
                    Index = candidate.Index,
                    Type = candidate.Type,
                    Quality = _qualityResolver.Resolve(candidate.Type, ctx),
                    Face = candidate.IsPicked ? RecruitCardFaceState.FaceUp : RecruitCardFaceState.FaceDown,
                    StageElapsedMs = 0,
                    StageDurationMs = 0,
                    IsPicked = candidate.IsPicked,
                    IsBlocked = !candidate.IsPicked && !candidate.IsSelectable,
                });
            }
        }

        RebuildSnapshotCache();
    }

    /// <summary>
    /// 玩家点击第 <paramref name="index"/> 号盲盒卡：
    /// 背面点击只翻牌（哪怕槽满不可选也可翻开查看）；翻牌途中忽略；正面点击且可选时请求拾取。
    /// </summary>
    public RecruitCardClickResult ClickCard(int index)
    {
        if (_bannerStage != RecruitBannerStage.None)
        {
            return RecruitCardClickResult.Ignored;
        }

        CardSlot? slot = _cards.Find(c => c.Index == index);
        if (slot is null)
        {
            return RecruitCardClickResult.Ignored;
        }

        if (slot.Face == RecruitCardFaceState.FaceDown)
        {
            StartFlip(slot);
            RebuildSnapshotCache();
            return RecruitCardClickResult.Flipped;
        }

        if (slot.Face != RecruitCardFaceState.FaceUp || slot.IsPicked || slot.IsBlocked)
        {
            return RecruitCardClickResult.Ignored;
        }

        return RecruitCardClickResult.PickRequested;
    }

    /// <summary>
    /// "一键翻开"：按从左到右交错队列翻开全部仍为背面的卡；间隔 = <c>220 + ExtraRevealPauseMs</c> ms。
    /// </summary>
    public bool RevealAll()
    {
        if (!CanRevealAllNow())
        {
            return false;
        }

        CardSlot[] remaining = [.. _cards.Where(c => c.Face == RecruitCardFaceState.FaceDown).OrderBy(c => c.Index)];
        if (remaining.Length == 0)
        {
            return false;
        }

        _revealQueue.Clear();
        _revealAllRunning = true;
        _pendingCues.Add(RecruitRevealCue.RevealAllStart);

        // 第一张立即开翻；后一张在“220ms + 前一张高品质额外顿点”之后触发。
        StartFlip(remaining[0]);
        for (int i = 1; i < remaining.Length; i++)
        {
            CardQualityStyle prevStyle = CardQualityStyles.For(remaining[i - 1].Quality);
            int delay = RevealAllBaseStepMs + prevStyle.ExtraRevealPauseMs;
            _revealQueue.Enqueue(new RevealQueueItem { Index = remaining[i].Index, DelayRemainingMs = delay });
        }

        RebuildSnapshotCache();
        return true;
    }

    /// <summary>推进指定毫秒数并返回本帧新触发的音效提示。</summary>
    public ImmutableArray<RecruitRevealCue> Advance(int deltaMs)
    {
        int dt = Math.Max(0, deltaMs);
        if (dt > 0)
        {
            int fadeDt = AdvanceBanner(dt);
            AdvancePanelFade(fadeDt);
            AdvanceCards(dt);
            AdvanceRevealQueue(dt);
        }

        if (_revealAllRunning && _revealQueue.Count == 0 && _cards.All(c => c.Face == RecruitCardFaceState.FaceUp))
        {
            _revealAllRunning = false;
        }

        RebuildSnapshotCache();
        if (_pendingCues.Count == 0)
        {
            return [];
        }

        ImmutableArray<RecruitRevealCue> emitted = [.. _pendingCues];
        _pendingCues.Clear();
        return emitted;
    }

    /// <summary>只取出已排队的音效提示（不推进时钟），供点击/一键翻开瞬间立刻播放。</summary>
    public ImmutableArray<RecruitRevealCue> DrainCues()
    {
        if (_pendingCues.Count == 0)
        {
            return [];
        }

        ImmutableArray<RecruitRevealCue> emitted = [.. _pendingCues];
        _pendingCues.Clear();
        return emitted;
    }

    private int AdvanceBanner(int dt)
    {
        int rem = dt;
        while (rem > 0 && _bannerStage != RecruitBannerStage.None)
        {
            int duration = BannerDurationOf(_bannerStage);
            int need = duration - _bannerStageElapsedMs;
            if (rem < need)
            {
                _bannerStageElapsedMs += rem;
                rem = 0;
                break;
            }

            rem -= need;
            _bannerStageElapsedMs = 0;
            switch (_bannerStage)
            {
                case RecruitBannerStage.Enter:
                    _bannerStage = RecruitBannerStage.Hold;
                    break;
                case RecruitBannerStage.Hold:
                    _bannerStage = RecruitBannerStage.Exit;
                    _pendingCues.Add(RecruitRevealCue.BannerOut);
                    break;
                case RecruitBannerStage.Exit:
                    _bannerStage = RecruitBannerStage.None;
                    _panelVisible = true;
                    _panelFading = true;
                    _panelFadeElapsedMs = 0;
                    return rem;
            }
        }

        return _bannerStage == RecruitBannerStage.None ? rem : 0;
    }

    private void AdvancePanelFade(int dt)
    {
        if (!_panelFading)
        {
            return;
        }

        _panelFadeElapsedMs += dt;
        if (_panelFadeElapsedMs >= PanelFadeMs)
        {
            _panelFadeElapsedMs = PanelFadeMs;
            _panelFading = false;
        }
    }

    private void AdvanceCards(int dt)
    {
        foreach (CardSlot slot in _cards)
        {
            if (slot.Face is RecruitCardFaceState.FaceDown or RecruitCardFaceState.FaceUp)
            {
                continue;
            }

            CardQualityStyle style = CardQualityStyles.For(slot.Quality);
            int rem = dt;
            while (rem > 0 && slot.Face != RecruitCardFaceState.FaceUp)
            {
                int need = slot.StageDurationMs - slot.StageElapsedMs;
                if (rem < need)
                {
                    slot.StageElapsedMs += rem;
                    rem = 0;
                    break;
                }

                rem -= need;
                slot.StageElapsedMs = 0;
                switch (slot.Face)
                {
                    case RecruitCardFaceState.PreShake:
                        EnterStage(slot, RecruitCardFaceState.FlippingToEdge, style.FlipHalfMs);
                        break;
                    case RecruitCardFaceState.FlippingToEdge:
                        if (style.EdgePauseMs > 0)
                        {
                            EnterStage(slot, RecruitCardFaceState.EdgePause, style.EdgePauseMs);
                        }
                        else
                        {
                            EnterStage(slot, RecruitCardFaceState.FlippingToFront, style.RevealMs);
                        }

                        break;
                    case RecruitCardFaceState.EdgePause:
                        EnterStage(slot, RecruitCardFaceState.FlippingToFront, style.RevealMs);
                        break;
                    case RecruitCardFaceState.FlippingToFront:
                        slot.Face = RecruitCardFaceState.FaceUp;
                        slot.StageElapsedMs = 0;
                        slot.StageDurationMs = 0;
                        break;
                }
            }
        }
    }

    private void AdvanceRevealQueue(int dt)
    {
        if (!_revealAllRunning || _revealQueue.Count == 0)
        {
            return;
        }

        int rem = dt;
        while (rem > 0 && _revealQueue.Count > 0)
        {
            RevealQueueItem head = _revealQueue.Peek();
            if (head.DelayRemainingMs > rem)
            {
                head.DelayRemainingMs -= rem;
                break;
            }

            rem -= head.DelayRemainingMs;
            _revealQueue.Dequeue();
            CardSlot? slot = _cards.Find(c => c.Index == head.Index);
            if (slot is not null && slot.Face == RecruitCardFaceState.FaceDown)
            {
                StartFlip(slot);
            }
        }
    }

    private void StartFlip(CardSlot slot)
    {
        CardQualityStyle style = CardQualityStyles.For(slot.Quality);
        _pendingCues.Add(slot.Quality >= CardQualityTier.Rare ? RecruitRevealCue.CardFlipHighRarity : RecruitRevealCue.CardFlip);
        if (style.PreShakeMs > 0)
        {
            EnterStage(slot, RecruitCardFaceState.PreShake, style.PreShakeMs);
        }
        else
        {
            EnterStage(slot, RecruitCardFaceState.FlippingToEdge, style.FlipHalfMs);
        }
    }

    private static void EnterStage(CardSlot slot, RecruitCardFaceState next, int durationMs)
    {
        slot.Face = next;
        slot.StageElapsedMs = 0;
        slot.StageDurationMs = Math.Max(1, durationMs);
    }

    private bool CanRevealAllNow() =>
        _bannerStage == RecruitBannerStage.None
        && !_revealAllRunning
        && _cards.Any(c => c.Face == RecruitCardFaceState.FaceDown);

    private static int BannerDurationOf(RecruitBannerStage stage) => stage switch
    {
        RecruitBannerStage.Enter => BannerEnterMs,
        RecruitBannerStage.Hold => BannerHoldMs,
        RecruitBannerStage.Exit => BannerExitMs,
        _ => 1,
    };

    private RecruitRevealSnapshot? _cachedSnapshot;

    private void RebuildSnapshotCache() => _cachedSnapshot = null;

    private RecruitRevealSnapshot BuildSnapshot()
    {
        if (_cachedSnapshot is not null)
        {
            return _cachedSnapshot;
        }

        int bannerProgress = _bannerStage == RecruitBannerStage.None
            ? 0
            : Math.Clamp(_bannerStageElapsedMs * FullPermille / BannerDurationOf(_bannerStage), 0, FullPermille);
        int panelFade = !_panelVisible
            ? 0
            : _panelFading ? Math.Clamp(_panelFadeElapsedMs * FullPermille / PanelFadeMs, 0, FullPermille) : FullPermille;

        ImmutableArray<RecruitCardVisualState>.Builder cards = ImmutableArray.CreateBuilder<RecruitCardVisualState>(_cards.Count);
        foreach (CardSlot slot in _cards)
        {
            CardQualityStyle style = CardQualityStyles.For(slot.Quality);
            int p = slot.StageDurationMs <= 0
                ? (slot.Face == RecruitCardFaceState.FaceUp ? FullPermille : 0)
                : Math.Clamp(slot.StageElapsedMs * FullPermille / slot.StageDurationMs, 0, FullPermille);

            (int sx, int sy, int shake, int flash) = slot.Face switch
            {
                RecruitCardFaceState.FaceDown => (FullPermille, FullPermille, 0, 0),
                RecruitCardFaceState.PreShake => (
                    FullPermille,
                    FullPermille,
                    ((slot.StageElapsedMs / 24) % 2 == 0 ? 1 : -1) * (FullPermille - p),
                    0),
                RecruitCardFaceState.FlippingToEdge => (
                    FullPermille - ((FullPermille - EdgeScaleXPermille) * p / FullPermille),
                    FullPermille,
                    0,
                    0),
                RecruitCardFaceState.EdgePause => (
                    EdgeScaleXPermille,
                    FullPermille + ((style.ScalePeakPermille - FullPermille) * p / FullPermille),
                    0,
                    p / 2),
                RecruitCardFaceState.FlippingToFront => (
                    EdgeScaleXPermille + ((FullPermille - EdgeScaleXPermille) * p / FullPermille),
                    FullPermille + ((style.ScalePeakPermille - FullPermille) * (FullPermille - p) / FullPermille),
                    0,
                    FullPermille - p),
                RecruitCardFaceState.FaceUp => (FullPermille, FullPermille, 0, 0),
                _ => (FullPermille, FullPermille, 0, 0),
            };

            bool isFaceUp = slot.Face == RecruitCardFaceState.FaceUp;
            bool canShowPreview = slot.Face is RecruitCardFaceState.FlippingToFront or RecruitCardFaceState.FaceUp;
            cards.Add(new RecruitCardVisualState(
                slot.Index,
                slot.Type,
                slot.Quality,
                slot.Face,
                p,
                sx,
                sy,
                shake,
                flash,
                isFaceUp,
                canShowPreview,
                slot.IsPicked,
                slot.IsBlocked));
        }

        _cachedSnapshot = new RecruitRevealSnapshot(
            _round,
            _bannerStage,
            bannerProgress,
            _bannerStage != RecruitBannerStage.None,
            panelFade,
            _panelVisible,
            _autoOpened,
            _revealAllRunning,
            CanRevealAllNow(),
            cards.MoveToImmutable());
        return _cachedSnapshot;
    }
}
