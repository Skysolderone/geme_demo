using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Siege.Core.Recruit;
using Siege.Presentation.Hud;
using Siege.Presentation.Recruit;
using Siege.Presentation.Style;
using Siege.Presentation.Text;
using Siege.Presentation.Visibility;

namespace Siege.Godot;

public sealed partial class Hud
{
    private const float SimulBlindRecruitWidthPx = 740f;
    private const float SimulCardWidthPx = 130f;
    private const float SimulCardHeightPx = 198f;
    private const float SimulRecruitFooterHeightPx = 40f;

    /// <summary>点击了一张盲盒征召卡（背面只翻开，正面可选时拾取）。</summary>
    public event Action<int>? SimulRecruitCardClicked;

    /// <summary>点击"一键翻开"按钮。</summary>
    public event Action? SimulRecruitRevealAllPressed;

    private Control? _simulRecruitBanner;
    private ColorRect? _simulBannerBackdrop;
    private PanelContainer? _simulBannerRibbon;
    private Label? _simulBannerTitle;
    private Label? _simulBannerSubtitle;
    private readonly List<ColorRect> _simulBannerSparks = [];

    private Button? _simulRevealAllBtn;
    private readonly List<SimulCardWidget> _simulCards = [];

    private sealed class SimulCardWidget
    {
        public required int Index;
        public required Button Button;
        public required StyleBoxFlat BorderStyle;
        public required Control BackFace;
        public required Control FrontFace;
        public required ColorRect FlashOverlay;
    }

    private void BuildSimulRecruitBanner()
    {
        var overlay = new Control
        {
            Name = "SimulRecruitBanner",
            MouseFilter = Control.MouseFilterEnum.Stop,
            ZIndex = 90,
            Visible = false,
        };
        overlay.SetAnchorsPreset(Control.LayoutPreset.FullRect);

        var backdrop = new ColorRect
        {
            Color = new Color(0.086f, 0.110f, 0.180f, 0.78f),
            MouseFilter = Control.MouseFilterEnum.Stop,
        };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        overlay.AddChild(backdrop);

        var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);

        var ribbon = new PanelContainer
        {
            CustomMinimumSize = new Vector2(680f, 132f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        var ribbonStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.11f, 0.14f, 0.23f, 0.94f),
            BorderColor = new Color(0.96f, 0.72f, 0.25f, 1f),
            BorderWidthTop = 3,
            BorderWidthBottom = 3,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            CornerRadiusTopLeft = 10,
            CornerRadiusTopRight = 10,
            CornerRadiusBottomLeft = 10,
            CornerRadiusBottomRight = 10,
            ContentMarginLeft = 28,
            ContentMarginRight = 28,
            ContentMarginTop = 18,
            ContentMarginBottom = 18,
        };
        ribbon.AddThemeStyleboxOverride("panel", ribbonStyle);

        var vbox = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        vbox.AddThemeConstantOverride("separation", UiTheme.Space2);
        Label title = Ui.Text(SimulTexts.RecruitBannerTitle(1), new Color(1f, 0.89f, 0.56f, 1f), UiTheme.Title + 8);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        title.AddThemeFontOverride("font", Ui.ChineseBoldFont);
        vbox.AddChild(title);

        Label subtitle = Ui.Text(SimulTexts.RecruitBannerSubtitle, new Color(0.84f, 0.89f, 0.98f, 0.92f), UiTheme.Body);
        subtitle.HorizontalAlignment = HorizontalAlignment.Center;
        vbox.AddChild(subtitle);

        var sparkRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        sparkRow.AddThemeConstantOverride("separation", 18);
        _simulBannerSparks.Clear();
        for (int i = 0; i < 7; i++)
        {
            var spark = new ColorRect
            {
                CustomMinimumSize = new Vector2(6f, 6f),
                Color = new Color(0.98f, 0.80f, 0.34f, 0.85f),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            _simulBannerSparks.Add(spark);
            sparkRow.AddChild(spark);
        }

        vbox.AddChild(sparkRow);
        ribbon.AddChild(vbox);
        center.AddChild(ribbon);
        overlay.AddChild(center);

        _root.AddChild(overlay);
        _simulRecruitBanner = overlay;
        _simulBannerBackdrop = backdrop;
        _simulBannerRibbon = ribbon;
        _simulBannerTitle = title;
        _simulBannerSubtitle = subtitle;
    }

    private float SimulRecruitPanelHeightOf(RecruitPanelView panel)
    {
        int cols = Math.Clamp(panel.Candidates.Length, 1, 5);
        int rows = Math.Max(1, (panel.Candidates.Length + cols - 1) / cols);
        return 146f + (rows * (SimulCardHeightPx + UiTheme.Space3)) + SimulRecruitFooterHeightPx;
    }

    private void BuildSimulRecruitBlind(SimulSession session, RecruitPanelView panel, HandPrivateView ownHand)
    {
        _simulCards.Clear();
        _simulRevealAllBtn = null;

        RecruitRevealSnapshot snap = session.RecruitReveal.Snapshot;
        RecruitHeaderView header = HudPanelRows.RecruitHeader(panel);
        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", UiTheme.Space4);
        Label title = Ui.Heading(SimulTexts.RecruitTitle);
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        head.AddChild(title);
        head.AddChild(Ui.Text(header.MetaText, Ui.MutedText, UiTheme.Caption));
        _centerBody.AddChild(head);
        _centerBody.AddChild(Ui.Text(header.PicksText, header.PicksExhausted ? Ui.MutedText : Ui.Accent, UiTheme.Title));
        _centerBody.AddChild(Ui.Separator());

        int cols = Math.Clamp(panel.Candidates.Length, 1, 5);
        var grid = new GridContainer { Columns = cols };
        grid.AddThemeConstantOverride("h_separation", UiTheme.Space3);
        grid.AddThemeConstantOverride("v_separation", UiTheme.Space3);
        grid.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;

        foreach (RecruitCandidateView candidate in panel.Candidates)
        {
            RecruitRowView row = HudPanelRows.RecruitRow(candidate, ownHand);
            RecruitCardVisualState? cardState = snap.Cards.FirstOrDefault(c => c.Index == candidate.Index);
            CardQualityTier quality = cardState?.Quality ?? CardQualityResolver.DefaultFor(candidate.Type);
            SimulCardWidget widget = CreateSimulBlindCard(row, quality);
            _simulCards.Add(widget);
            grid.AddChild(widget.Button);
        }

        _centerBody.AddChild(grid);
        _centerBody.AddChild(Ui.Separator());

        var footer = new HBoxContainer();
        footer.AddThemeConstantOverride("separation", UiTheme.Space3);
        Button revealAll = Ui.Action(SimulTexts.RecruitRevealAll, 150);
        revealAll.Pressed += () => SimulRecruitRevealAllPressed?.Invoke();
        _simulRevealAllBtn = revealAll;
        footer.AddChild(revealAll);

        Button done = Ui.Action(SimulTexts.CloseRecruit, 300);
        Ui.Primary(done);
        done.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        done.Pressed += () => SimulRecruitClosed?.Invoke();
        footer.AddChild(done);
        _centerBody.AddChild(footer);

        StepSimulRecruitVisuals(session);
    }

    private SimulCardWidget CreateSimulBlindCard(RecruitRowView row, CardQualityTier quality)
    {
        CardQualityStyle q = CardQualityStyles.For(quality);
        bool picked = row.State == RecruitRowState.Picked;
        bool blocked = row.State == RecruitRowState.Blocked;

        Button button = Ui.Action(string.Empty);
        button.CustomMinimumSize = new Vector2(SimulCardWidthPx, SimulCardHeightPx);
        button.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        button.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;

        var borderStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.11f, 0.14f, 0.22f, 0.96f),
            BorderColor = new Color(0.32f, 0.38f, 0.52f, 0.9f),
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            ContentMarginLeft = 8,
            ContentMarginRight = 8,
            ContentMarginTop = 8,
            ContentMarginBottom = 8,
        };
        button.AddThemeStyleboxOverride("normal", borderStyle);
        button.AddThemeStyleboxOverride("hover", borderStyle);
        button.AddThemeStyleboxOverride("pressed", borderStyle);
        button.AddThemeStyleboxOverride("disabled", borderStyle);

        var root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);

        // 盲盒卡背：统一中性深蓝样式，完全不剧透兵种或品质色。
        var backFace = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        backFace.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        backFace.AddThemeConstantOverride("separation", UiTheme.Space2);
        Label backGlyph = Ui.Text("◈", new Color(0.75f, 0.80f, 0.92f, 0.85f), UiTheme.Title + 10);
        backGlyph.HorizontalAlignment = HorizontalAlignment.Center;
        backFace.AddChild(backGlyph);
        Label backHint = Ui.Text(SimulTexts.RecruitCardBackHint, new Color(0.82f, 0.86f, 0.95f, 0.9f), UiTheme.Small);
        backHint.HorizontalAlignment = HorizontalAlignment.Center;
        backFace.AddChild(backHint);
        root.AddChild(backFace);

        // 卡牌正面：翻过半后才显示。
        var frontFace = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        frontFace.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        frontFace.AddThemeConstantOverride("separation", UiTheme.Space1);

        var topRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        var badgePanel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        var badgeStyle = new StyleBoxFlat
        {
            BgColor = Color.FromHtml(q.BadgeBgHex),
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4,
            ContentMarginLeft = 6,
            ContentMarginRight = 6,
            ContentMarginTop = 1,
            ContentMarginBottom = 1,
        };
        badgePanel.AddThemeStyleboxOverride("panel", badgeStyle);
        badgePanel.AddChild(Ui.Text(q.Name, Color.FromHtml(q.BadgeFgHex), UiTheme.Caption));
        topRow.AddChild(badgePanel);

        Label spacer = Ui.Text(row.StateText ?? string.Empty, picked ? Ui.Accent : Ui.MutedText, UiTheme.Caption);
        spacer.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        spacer.HorizontalAlignment = HorizontalAlignment.Right;
        topRow.AddChild(spacer);
        frontFace.AddChild(topRow);

        Color ink = blocked ? Ui.MutedText : picked ? Ui.Accent : Ui.InfoText;
        var iconCenter = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(0f, 40f) };
        iconCenter.AddChild(PieceIcon.Create(row.Type, ink, 34f));
        frontFace.AddChild(iconCenter);

        Label nameLabel = Ui.Text(row.NameText, ink, UiTheme.Small);
        nameLabel.HorizontalAlignment = HorizontalAlignment.Center;
        nameLabel.AddThemeFontOverride("font", Ui.ChineseBoldFont);
        nameLabel.ClipText = true;
        frontFace.AddChild(nameLabel);

        Label handLabel = Ui.Text(row.HandText, Ui.MutedText, UiTheme.Caption);
        handLabel.HorizontalAlignment = HorizontalAlignment.Center;
        frontFace.AddChild(handLabel);

        Label detailLabel = Ui.Text(row.DetailText, Ui.MutedText, UiTheme.Caption, wrap: true);
        detailLabel.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        frontFace.AddChild(detailLabel);

        root.AddChild(frontFace);

        var flashOverlay = new ColorRect
        {
            Color = Color.FromHtml(q.FlashHex) with { A = 0f },
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false,
        };
        flashOverlay.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(flashOverlay);

        Ui.FillButton(button, root);
        int cardIndex = row.Index;
        button.Pressed += () => SimulRecruitCardClicked?.Invoke(cardIndex);

        return new SimulCardWidget
        {
            Index = cardIndex,
            Button = button,
            BorderStyle = borderStyle,
            BackFace = backFace,
            FrontFace = frontFace,
            FlashOverlay = flashOverlay,
        };
    }

    /// <summary>逐帧更新征召横幅、盲盒卡翻面形变与一键翻开按钮，不重建控件树。</summary>
    public void StepSimulRecruitVisuals(SimulSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        RecruitRevealSnapshot snap = session.RecruitReveal.Snapshot;
        UpdateSimulBannerOverlay(snap);

        if (_centerPanel is not null && GodotObject.IsInstanceValid(_centerPanel) && session.RecruitOpen && session.RecruitPanel is not null && session.Result is null)
        {
            if (snap.BannerBlocksInput)
            {
                _centerPanel.Visible = false;
            }
            else if (snap.PanelVisible)
            {
                _centerPanel.Visible = true;
                _centerPanel.Modulate = new Color(1f, 1f, 1f, snap.PanelFadePermille / 1000f);
            }
        }

        if (_simulRevealAllBtn is not null && GodotObject.IsInstanceValid(_simulRevealAllBtn))
        {
            _simulRevealAllBtn.Disabled = !snap.CanRevealAll;
            _simulRevealAllBtn.Text = snap.RevealAllRunning ? SimulTexts.RecruitRevealAllRunning : SimulTexts.RecruitRevealAll;
        }

        foreach (SimulCardWidget card in _simulCards)
        {
            if (!GodotObject.IsInstanceValid(card.Button))
            {
                continue;
            }

            RecruitCardVisualState? state = snap.Cards.FirstOrDefault(c => c.Index == card.Index);
            if (state is null)
            {
                continue;
            }

            CardQualityStyle q = CardQualityStyles.For(state.Quality);
            card.BackFace.Visible = !state.CanShowCardPreview;
            card.FrontFace.Visible = state.CanShowCardPreview;

            if (state.CanShowCardPreview)
            {
                Color border = state.IsPicked ? Ui.PanelBorder
                    : state.IsBlocked ? Ui.MutedText
                    : Color.FromHtml(q.BorderHex);
                card.BorderStyle.BorderColor = border;
                card.BorderStyle.BgColor = state.IsPicked
                    ? new Color(0.18f, 0.16f, 0.11f, 0.96f)
                    : new Color(0.11f, 0.14f, 0.22f, 0.96f);
            }
            else
            {
                card.BorderStyle.BorderColor = new Color(0.32f, 0.38f, 0.52f, 0.9f);
                card.BorderStyle.BgColor = new Color(0.11f, 0.14f, 0.22f, 0.96f);
            }

            // 正面且已拾取不再重复点；背面即便是 Blocked 也允许点击翻开查看。
            card.Button.Disabled = state.IsFaceUp && (state.IsPicked || state.IsBlocked);

            card.Button.PivotOffset = card.Button.Size * 0.5f;
            float sx = Math.Clamp(state.ScaleXPermille / 1000f, 0.04f, 1.3f);
            float sy = Math.Clamp(state.ScaleYPermille / 1000f, 0.5f, 1.3f);
            card.Button.Scale = new Vector2(sx, sy);

            if (state.FlashPermille > 0)
            {
                card.FlashOverlay.Visible = true;
                card.FlashOverlay.Color = Color.FromHtml(q.FlashHex) with { A = state.FlashPermille / 1000f * 0.65f };
            }
            else
            {
                card.FlashOverlay.Visible = false;
            }
        }
    }

    private void UpdateSimulBannerOverlay(RecruitRevealSnapshot snap)
    {
        if (_simulRecruitBanner is null || !GodotObject.IsInstanceValid(_simulRecruitBanner))
        {
            return;
        }

        if (snap.BannerStage == RecruitBannerStage.None)
        {
            _simulRecruitBanner.Visible = false;
            return;
        }

        _simulRecruitBanner.Visible = true;
        float p = snap.BannerProgressPermille / 1000f;
        float alpha = snap.BannerStage switch
        {
            RecruitBannerStage.Enter => p,
            RecruitBannerStage.Hold => 1f,
            RecruitBannerStage.Exit => 1f - p,
            _ => 0f,
        };
        if (_simulBannerTitle is not null)
        {
            _simulBannerTitle.Text = SimulTexts.RecruitBannerTitle(snap.Round);
        }

        if (_simulBannerBackdrop is not null)
        {
            _simulBannerBackdrop.Color = new Color(0.086f, 0.110f, 0.180f, 0.78f * alpha);
        }

        if (_simulBannerRibbon is not null)
        {
            _simulBannerRibbon.Modulate = new Color(1f, 1f, 1f, alpha);
            _simulBannerRibbon.PivotOffset = _simulBannerRibbon.Size * 0.5f;
            float scale = snap.BannerStage == RecruitBannerStage.Enter ? 0.88f + (0.12f * p)
                : snap.BannerStage == RecruitBannerStage.Exit ? 1f + (0.04f * p)
                : 1f;
            _simulBannerRibbon.Scale = new Vector2(scale, scale);
        }

        for (int i = 0; i < _simulBannerSparks.Count; i++)
        {
            float wave = Mathf.Sin((p * Mathf.Pi * 2f) + (i * 0.9f)) * 0.5f + 0.5f;
            _simulBannerSparks[i].Color = new Color(0.98f, 0.80f, 0.34f, alpha * (0.35f + (0.65f * wave)));
        }
    }
}
