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
    private const float SimulBlindRecruitWidthPx = 860f;
    private const float SimulCardWidthPx = 154f;
    private const float SimulCardHeightPx = 268f;
    private const float SimulRecruitFooterHeightPx = 42f;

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
        public required StyleBox BackStyle;
        public required StyleBoxFlat FrontStyle;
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
            Color = new Color(0.11f, 0.08f, 0.07f, 0.72f),
            MouseFilter = Control.MouseFilterEnum.Stop,
        };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        overlay.AddChild(backdrop);

        var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);

        (PanelContainer ribbon, VBoxContainer vbox) = Ui.Panel(PanelTier.Secondary, UiTheme.Space5, UiTheme.Space2);
        ribbon.CustomMinimumSize = new Vector2(680f, 136f);
        ribbon.MouseFilter = Control.MouseFilterEnum.Ignore;
        vbox.Alignment = BoxContainer.AlignmentMode.Center;

        Label title = Ui.Text(SimulTexts.RecruitBannerTitle(1), Ui.PanelTop, UiTheme.Title + 8);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        title.AddThemeFontOverride("font", Ui.ChineseBoldFont);
        vbox.AddChild(title);

        Label subtitle = Ui.Text(SimulTexts.RecruitBannerSubtitle, Ui.SecondaryText, UiTheme.Body);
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
                Color = Ui.PanelTop with { A = 0.88f },
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            _simulBannerSparks.Add(spark);
            sparkRow.AddChild(spark);
        }

        vbox.AddChild(sparkRow);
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
        return 152f + (rows * (SimulCardHeightPx + UiTheme.Space3)) + SimulRecruitFooterHeightPx;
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
        _centerBody.AddChild(Ui.OrnateDivider(8f));

        int cols = Math.Clamp(panel.Candidates.Length, 1, 5);
        var grid = new GridContainer { Columns = cols };
        grid.AddThemeConstantOverride("h_separation", UiTheme.Space3);
        grid.AddThemeConstantOverride("v_separation", UiTheme.Space3);
        grid.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;

        foreach (RecruitCandidateView candidate in panel.Candidates)
        {
            RecruitRowView row = HudPanelRows.SimulRecruitRow(candidate, ownHand);
            RecruitCardVisualState? cardState = snap.Cards.FirstOrDefault(c => c.Index == candidate.Index);
            CardQualityTier quality = cardState?.Quality ?? session.RecruitReveal.QualityResolver.Resolve(candidate.Type);
            SimulCardWidget widget = CreateSimulBlindCard(row, quality);
            _simulCards.Add(widget);
            grid.AddChild(widget.Button);
        }

        _centerBody.AddChild(grid);
        _centerBody.AddChild(Ui.OrnateDivider(8f));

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
        button.ClipContents = true;

        StyleBox backStyle;
        if (Ui.LoadUiTexture("card_back_wood.png") is { } backTex)
        {
            backStyle = new StyleBoxTexture
            {
                Texture = backTex,
                TextureMarginLeft = 18,
                TextureMarginTop = 18,
                TextureMarginRight = 18,
                TextureMarginBottom = 18,
                ContentMarginLeft = 10,
                ContentMarginRight = 10,
                ContentMarginTop = 10,
                ContentMarginBottom = 10,
            };
        }
        else
        {
            var fb = new StyleBoxFlat { BgColor = Ui.SecondaryFill, BorderColor = Ui.SecondaryBorder };
            fb.SetBorderWidthAll(2);
            fb.SetCornerRadiusAll(8);
            backStyle = fb;
        }

        var frontStyle = new StyleBoxFlat
        {
            BgColor = Visuals.ToColor(UiTheme.CardPanelFill),
            BorderColor = Color.FromHtml(q.BorderHex),
            ContentMarginLeft = 10,
            ContentMarginRight = 10,
            ContentMarginTop = 10,
            ContentMarginBottom = 10,
        };
        frontStyle.SetBorderWidthAll(3);
        frontStyle.SetCornerRadiusAll(8);

        foreach (string sbName in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" })
        {
            button.AddThemeStyleboxOverride(sbName, backStyle);
        }

        var root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);

        // 盲盒卡背：深板岩木雕纹 + 火漆徽章，完全不剧透兵种或品质色。
        var backFace = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        backFace.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        backFace.AddThemeConstantOverride("separation", UiTheme.Space2);
        if (Ui.LoadUiTexture("card_wax_seal.png") is { } sealTex)
        {
            backFace.AddChild(new TextureRect
            {
                Texture = sealTex,
                CustomMinimumSize = new Vector2(44f, 44f),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            });
        }
        Label backHint = Ui.Text(SimulTexts.RecruitCardBackHint, Ui.SecondaryText, UiTheme.Small);
        backHint.HorizontalAlignment = HorizontalAlignment.Center;
        backFace.AddChild(backHint);
        root.AddChild(backFace);

        // 卡牌正面：翻过半后才显示（暖羊皮纸卡面 + 火漆品质徽章 + 3D 烘焙棋子立绘）。
        var frontFace = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        frontFace.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        frontFace.AddThemeConstantOverride("separation", UiTheme.Space1);

        var topRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        var badgePanel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        var badgeStyle = new StyleBoxFlat
        {
            BgColor = Color.FromHtml(q.BadgeBgHex),
            ContentMarginLeft = 6,
            ContentMarginRight = 6,
            ContentMarginTop = 1,
            ContentMarginBottom = 1,
        };
        badgeStyle.SetCornerRadiusAll(4);
        badgePanel.AddThemeStyleboxOverride("panel", badgeStyle);
        badgePanel.AddChild(Ui.Text(q.Name, Color.FromHtml(q.BadgeFgHex), UiTheme.Caption));
        topRow.AddChild(badgePanel);

        Label spacer = Ui.Text(row.StateText ?? string.Empty, picked ? Ui.Accent : Ui.MutedText, UiTheme.Caption);
        spacer.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        spacer.HorizontalAlignment = HorizontalAlignment.Right;
        topRow.AddChild(spacer);
        frontFace.AddChild(topRow);

        Color ink = blocked ? Ui.MutedText : picked ? Ui.Accent : Ui.InfoText;
        var iconCenter = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(0f, 48f) };
        iconCenter.AddChild(PieceIcon.Portrait(row.Type, 44f, framed: true, modulate: blocked ? new Color(1f, 1f, 1f, 0.55f) : null));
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
            BackStyle = backStyle,
            FrontStyle = frontStyle,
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
                Color border = state.IsPicked ? Ui.PanelTop
                    : state.IsBlocked ? Ui.MutedText
                    : Color.FromHtml(q.BorderHex);
                card.FrontStyle.BorderColor = border;
                card.FrontStyle.BgColor = state.IsPicked
                    ? new Color(0.969f, 0.922f, 0.792f, 0.99f)
                    : state.IsBlocked
                        ? new Color(0.898f, 0.871f, 0.788f, 0.96f)
                        : Visuals.ToColor(UiTheme.CardPanelFill);
                foreach (string sbName in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" })
                {
                    card.Button.AddThemeStyleboxOverride(sbName, card.FrontStyle);
                }
            }
            else
            {
                foreach (string sbName in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" })
                {
                    card.Button.AddThemeStyleboxOverride(sbName, card.BackStyle);
                }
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
            _simulBannerBackdrop.Color = new Color(0.11f, 0.08f, 0.07f, 0.72f * alpha);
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
            _simulBannerSparks[i].Color = Ui.PanelTop with { A = alpha * (0.35f + (0.65f * wave)) };
        }
    }
}
