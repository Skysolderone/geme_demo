using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Siege.Core.Board;
using Siege.Core.Simul;
using Siege.Presentation.Show;
using Siege.Presentation.Style;
using Siege.Presentation.Text;
using Siege.Presentation.Visibility;

namespace Siege.Godot;

public sealed partial class Hud
{
    /// <summary>结算演出右下角“跳过”按钮被按下。</summary>
    public event Action? SimulShowSkipPressed;

    /// <summary>Phase 5a 居中极简结算面板被点击（提前结束 3.60s 停留）。</summary>
    public event Action? SimulShowSummaryInteractPressed;

    private Control? _simulShowLayer;
    private PanelContainer? _simulShowBannerPanel;
    private Label? _simulShowPhaseLabel;
    private Label? _simulShowDetailLabel;
    private Label? _simulShowHintLabel;
    private Control? _simulProjectedBox;
    private Button? _simulSummaryPanel;
    private VBoxContainer? _simulSummaryBody;
    private ProgressBar? _simulSummaryHoldBar;
    private Button? _simulSkipBtn;

    private void BuildSimulShowOverlays()
    {
        var layer = new Control
        {
            Name = "SimulSettlementShowLayer",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = 75,
            Visible = false,
        };
        layer.SetAnchorsPreset(Control.LayoutPreset.FullRect);

        var phaseBanner = Ui.Text(string.Empty, Ui.PanelTop, UiTheme.Banner);
        phaseBanner.AddThemeFontOverride("font", Ui.ChineseBoldFont);
        phaseBanner.HorizontalAlignment = HorizontalAlignment.Center;

        var detailLabel = Ui.Text(string.Empty, Ui.SecondaryText, UiTheme.Small);
        detailLabel.HorizontalAlignment = HorizontalAlignment.Center;
        detailLabel.Visible = false;

        var hintLabel = Ui.Text(SimulTexts.ShowControlsHint, Ui.SecondaryMutedText, UiTheme.Caption);
        hintLabel.HorizontalAlignment = HorizontalAlignment.Center;

        var bannerBox = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        bannerBox.AddThemeConstantOverride("separation", 2);
        bannerBox.AddChild(phaseBanner);
        bannerBox.AddChild(detailLabel);
        bannerBox.AddChild(hintLabel);

        var bannerStyle = new StyleBoxFlat
        {
            BgColor = Ui.SecondaryFill with { A = 0.92f },
            BorderColor = Ui.SecondaryBorder,
            BorderWidthBottom = 1,
            BorderWidthTop = 1,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            ContentMarginLeft = 16,
            ContentMarginRight = 16,
            ContentMarginTop = 6,
            ContentMarginBottom = 6,
        };
        bannerStyle.SetCornerRadiusAll(6);

        var bannerPanel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        bannerPanel.AddThemeStyleboxOverride("panel", bannerStyle);
        bannerPanel.AddChild(bannerBox);

        var phaseWrap = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        Ui.Anchor(phaseWrap, 0.5f, 0f, -340f, 66f, 340f, 152f);
        phaseWrap.AddChild(bannerPanel);
        layer.AddChild(phaseWrap);

        var projected = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        projected.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(projected);

        var summaryPanel = new Button
        {
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Stop,
        };
        StyleBox summaryStyle;
        if (Ui.LoadUiTexture("panel_parchment.png") is { } paperTex)
        {
            summaryStyle = new StyleBoxTexture
            {
                Texture = paperTex,
                TextureMarginLeft = 14,
                TextureMarginTop = 14,
                TextureMarginRight = 14,
                TextureMarginBottom = 14,
                ContentMarginLeft = 22,
                ContentMarginRight = 22,
                ContentMarginTop = 18,
                ContentMarginBottom = 16,
            };
        }
        else
        {
            StyleBoxFlat fb = Ui.PanelStyle(14);
            summaryStyle = fb;
        }
        summaryPanel.AddThemeStyleboxOverride("normal", summaryStyle);
        summaryPanel.AddThemeStyleboxOverride("hover", summaryStyle);
        summaryPanel.AddThemeStyleboxOverride("pressed", summaryStyle);
        summaryPanel.AddThemeStyleboxOverride("focus", summaryStyle);
        Ui.Anchor(summaryPanel, 0.5f, 0.5f, -310f, -190f, 310f, 190f);
        summaryPanel.Pressed += () => SimulShowSummaryInteractPressed?.Invoke();

        var summaryBody = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        summaryBody.AddThemeConstantOverride("separation", UiTheme.Space2);
        Ui.FillButton(summaryPanel, summaryBody);

        var holdBar = new ProgressBar
        {
            ShowPercentage = false,
            MinValue = 0,
            MaxValue = 1000,
            Value = 1000,
            CustomMinimumSize = new Vector2(0f, 6f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        summaryBody.AddChild(holdBar);
        layer.AddChild(summaryPanel);

        Button skipBtn = Ui.Action(SimulTexts.ShowSkip, 110);
        skipBtn.ZIndex = 95;
        skipBtn.Visible = false;
        Ui.Anchor(skipBtn, 1f, 1f, -134f, -66f, -20f, -20f);
        skipBtn.Pressed += () => SimulShowSkipPressed?.Invoke();

        _root.AddChild(layer);
        _root.AddChild(skipBtn);

        _simulShowLayer = layer;
        _simulShowBannerPanel = bannerPanel;
        _simulShowPhaseLabel = phaseBanner;
        _simulShowDetailLabel = detailLabel;
        _simulShowHintLabel = hintLabel;
        _simulProjectedBox = projected;
        _simulSummaryPanel = summaryPanel;
        _simulSummaryBody = summaryBody;
        _simulSummaryHoldBar = holdBar;
        _simulSkipBtn = skipBtn;
    }

    /// <inheritdoc/>
    public override void _ExitTree()
    {
        if (_simulSummaryHoldBar is not null
            && GodotObject.IsInstanceValid(_simulSummaryHoldBar)
            && _simulSummaryHoldBar.GetParent() is null)
        {
            _simulSummaryHoldBar.Free();
        }

        _simulSummaryHoldBar = null;
    }

    /// <summary>刷新回合结算演出期间的 HUD（Phase 0–5a 冻结右侧排行，Phase 5b 同步滚动；显示阶段条、冲突浮动战力/骰点与极简总结面板）。</summary>
    public void RefreshSimulShow(ViewerWorld world, SimulPresentationState state, int round, Func<Coord, Vector2?> projectCell)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(projectCell);

        RefreshOrderBar(world);
        RefreshRank(world, state.BoardMask);
        RefreshPowerCard(world, state.BoardMask);

        if (_simulShowLayer is null || _simulSkipBtn is null)
        {
            return;
        }

        if (state.Phase == SimulPhaseKind.None)
        {
            ClearSimulShow();
            return;
        }

        _notice.Visible = false;
        _simulShowLayer.Visible = true;
        _simulSkipBtn.Visible = true;
        if (_simulShowBannerPanel is not null)
        {
            _simulShowBannerPanel.Visible = true;
        }

        if (_simulShowPhaseLabel is not null)
        {
            _simulShowPhaseLabel.Text = SimulTexts.ShowRoundHeader(round, state.Phase);
        }

        if (_simulShowDetailLabel is not null)
        {
            string detail = SimulTexts.ShowPhaseDetail(state);
            _simulShowDetailLabel.Text = detail;
            _simulShowDetailLabel.Visible = detail.Length > 0;
            Color detailColor = state.Phase == SimulPhaseKind.Placement && state.ActiveWave is { } wave
                ? Visuals.ToColor(FactionTable.For(wave.Player).Primary).Lerp(Ui.SecondaryText, 0.45f)
                : Ui.SecondaryText;
            _simulShowDetailLabel.AddThemeColorOverride("font_color", detailColor);
        }

        // 浮动标注（名牌、冲突战力、信物标签）不在这里建：GameRoot._Process 在相机更新之后每帧调一次 RefreshSimulShowProjected，
        // 这里再建一次就成了每帧整套重建两遍（每次都 new 面板与样式），且这一遍用的还是相机移动前的投影。
        UpdateSimulSummaryPanel(state, round);
    }

    /// <summary>演出浮动标注的唯一建造入口：GameRoot 每帧在相机更新之后调用，标注按相机移动后的投影落位，拖动/推屏时不滞后一帧。</summary>
    public void RefreshSimulShowProjected(SimulPresentationState state, Func<Coord, Vector2?> projectCell)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(projectCell);
        if (_simulShowLayer is null || !_simulShowLayer.Visible || state.Phase == SimulPhaseKind.None)
        {
            return;
        }

        UpdateProjectedShowBox(state, projectCell);
    }

    public void ClearSimulShow()
    {
        if (_simulShowLayer is not null && GodotObject.IsInstanceValid(_simulShowLayer))
        {
            _simulShowLayer.Visible = false;
        }

        if (_simulShowBannerPanel is not null && GodotObject.IsInstanceValid(_simulShowBannerPanel))
        {
            _simulShowBannerPanel.Visible = false;
        }

        if (_simulSummaryPanel is not null && GodotObject.IsInstanceValid(_simulSummaryPanel))
        {
            _simulSummaryPanel.Visible = false;
        }

        if (_simulSkipBtn is not null && GodotObject.IsInstanceValid(_simulSkipBtn))
        {
            _simulSkipBtn.Visible = false;
        }

        if (_simulProjectedBox is not null && GodotObject.IsInstanceValid(_simulProjectedBox))
        {
            Ui.Clear(_simulProjectedBox);
        }

        if (_notice is not null && GodotObject.IsInstanceValid(_notice))
        {
            _notice.Visible = !_turnSummary.Visible;
        }
    }

    private void UpdateProjectedShowBox(SimulPresentationState state, Func<Coord, Vector2?> projectCell)
    {
        if (_simulProjectedBox is null || !GodotObject.IsInstanceValid(_simulProjectedBox))
        {
            return;
        }

        Ui.Clear(_simulProjectedBox);

        foreach (SimulActiveWaveItem item in state.ActiveWaveItems)
        {
            if (projectCell(item.Coord) is not { } pos)
            {
                continue;
            }

            Color col = Visuals.ToColor(FactionTable.For(item.Owner).Primary);
            var pill = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            var st = new StyleBoxFlat
            {
                BgColor = Ui.SecondaryFill with { A = 0.90f },
                BorderColor = col,
                BorderWidthBottom = 2,
                BorderWidthTop = 1,
                BorderWidthLeft = 1,
                BorderWidthRight = 1,
                ContentMarginLeft = 7,
                ContentMarginRight = 7,
                ContentMarginTop = 3,
                ContentMarginBottom = 3,
            };
            st.SetCornerRadiusAll(4);
            pill.AddThemeStyleboxOverride("panel", st);
            string tag = $"{Labels.Player(item.Owner)} · {SimulTexts.UnitName(item.Type)}{(item.TriggersCollision ? " ⚔" : string.Empty)}";
            pill.AddChild(Ui.Text(tag, col.Lerp(Ui.SecondaryText, 0.35f), UiTheme.Caption));
            pill.Position = pos + new Vector2(-62f, -48f - ((1000 - item.ProgressPermille) * 0.02f));
            _simulProjectedBox.AddChild(pill);
        }

        if (state.ActiveConflict is { } conf && projectCell(conf.Coord) is { } origin)
        {
            var stack = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            stack.AddThemeConstantOverride("separation", 4);
            var badges = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
            badges.AddThemeConstantOverride("separation", 8);

            foreach (SimulActiveConflictEntrant entrant in conf.Entrants)
            {
                FactionStyle f = FactionTable.For(entrant.Player);
                Color col = Visuals.ToColor(f.Primary);
                var pill = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
                var st = new StyleBoxFlat
                {
                    BgColor = Ui.SecondaryFill,
                    BorderColor = col,
                    BorderWidthBottom = 2,
                    BorderWidthTop = 1,
                    BorderWidthLeft = 1,
                    BorderWidthRight = 1,
                    ContentMarginLeft = 8,
                    ContentMarginRight = 8,
                    ContentMarginTop = 4,
                    ContentMarginBottom = 4,
                };
                st.SetCornerRadiusAll(5);
                pill.AddThemeStyleboxOverride("panel", st);
                var pv = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
                pv.AddThemeConstantOverride("separation", 1);
                pv.AddChild(Ui.Text($"{Labels.Player(entrant.Player)} {entrant.DisplayedPower}", col.Lerp(Ui.SecondaryText, 0.35f), UiTheme.Small));
                if (entrant.ActiveStepLabel is { } step)
                {
                    pv.AddChild(Ui.Text(step, Ui.PanelTop, UiTheme.Caption));
                }

                pill.AddChild(pv);
                badges.AddChild(pill);
            }

            stack.AddChild(badges);

            if (conf.ActiveDice is { } dice)
            {
                string text = "🎲 " + string.Join("  ", dice.Rolls.Select(r => $"{Labels.Player(r.Player)}:{r.Value}"));
                Label diceLabel = Ui.HintBanner(text, new Color(1f, 0.86f, 0.38f, 1f));
                diceLabel.HorizontalAlignment = HorizontalAlignment.Center;
                stack.AddChild(diceLabel);
            }

            stack.Position = origin + new Vector2(-170f, -110f);
            _simulProjectedBox.AddChild(stack);
        }

        if (state.ActiveResonance is { } res)
        {
            int shown = 0;
            float riseY = -(state.ResonancePermille / 1000f) * 18f;
            var tfGroups = new Dictionary<string, List<SimulTerraformOutcome>>();
            foreach (SimulTerraformOutcome tf in res.AppliedTerraforms)
            {
                string anchorKey = $"{tf.Player.Value}:{(int)tf.Recipe}:{string.Join(",", tf.Anchors.Select(a => $"{a.X}_{a.Y}"))}";
                if (!tfGroups.TryGetValue(anchorKey, out List<SimulTerraformOutcome>? list))
                {
                    list = [];
                    tfGroups[anchorKey] = list;
                }

                list.Add(tf);
            }

            foreach (List<SimulTerraformOutcome> group in tfGroups.Values)
            {
                if (shown >= 8) break;
                SimulTerraformOutcome tf = group[group.Count / 2];
                Coord at = tf.Op.Kind is SimulTerraformKind.AddFence or SimulTerraformKind.RemoveFence
                    ? tf.Op.Edge.A
                    : tf.Op.Cell;
                if (projectCell(at) is { } pos)
                {
                    Color tfColor = tf.Recipe switch
                    {
                        SimulTerraformRecipe.DualBuilderBridge => new(0.55f, 0.94f, 1.0f, 1f),
                        SimulTerraformRecipe.StoneworkFence => new(0.94f, 0.92f, 0.72f, 1f),
                        SimulTerraformRecipe.BreachDemolishBridge or SimulTerraformRecipe.BreachRaiseCliff or SimulTerraformRecipe.DualMagmaForge => new(1.0f, 0.48f, 0.24f, 1f),
                        _ => new(1f, 0.84f, 0.34f, 1f),
                    };
                    Label tfLabel = Ui.HintBanner(SimulTexts.TerraformRecipeName(tf.Recipe), tfColor);
                    tfLabel.Position = pos + new Vector2(-56f, -64f + riseY);
                    _simulProjectedBox.AddChild(tfLabel);
                    shown++;
                }
            }

            foreach (SimulLineEffect line in res.NewLines)
            {
                if (shown >= 8) break;
                Coord at = line.Cells.Length > 0 ? line.Cells[line.Cells.Length / 2] : line.Start;
                if (projectCell(at) is { } pos)
                {
                    Color lineColor = line.Kind switch
                    {
                        SimulLineKind.ShieldWall => new(0.98f, 0.82f, 0.38f, 1f),
                        SimulLineKind.CrossfireCorridor => new(1.0f, 0.48f, 0.34f, 1f),
                        SimulLineKind.BastionLine => new(0.88f, 0.92f, 0.98f, 1f),
                        SimulLineKind.ObeliskLeyline => new(0.42f, 0.94f, 0.98f, 1f),
                        SimulLineKind.SpiritForest => new(0.46f, 0.96f, 0.64f, 1f),
                        _ => new(0.45f, 0.92f, 0.96f, 1f),
                    };
                    Label lLabel = Ui.HintBanner(SimulTexts.LineName(line.Kind), lineColor);
                    lLabel.Position = pos + new Vector2(-48f, -54f + riseY);
                    _simulProjectedBox.AddChild(lLabel);
                    shown++;
                }
            }

            foreach (SimulSanctuaryEffect s in res.NewSanctuaries)
            {
                if (shown >= 8) break;
                Coord at = s.Cells.Length > 0 ? s.Cells[s.Cells.Length / 2] : s.A;
                if (projectCell(at) is { } pos)
                {
                    Label sLabel = Ui.HintBanner("三角圣域", new Color(1f, 0.90f, 0.45f, 1f));
                    sLabel.Position = pos + new Vector2(-48f, -54f + riseY);
                    _simulProjectedBox.AddChild(sLabel);
                    shown++;
                }
            }

            foreach (SimulComboEffect combo in res.NewCombos)
            {
                if (shown >= 8) break;
                if (combo.Kind == SimulComboKind.SpiritForest
                    && res.NewLines.Any(l => l.Kind == SimulLineKind.SpiritForest && l.Owner == combo.Owner))
                {
                    continue;
                }

                if (projectCell(combo.Primary) is { } pos)
                {
                    Color comboColor = combo.Kind switch
                    {
                        SimulComboKind.BeaconBastion => new(1.0f, 0.62f, 0.30f, 1f),
                        SimulComboKind.Ironwall => new(0.94f, 0.90f, 0.68f, 1f),
                        SimulComboKind.ForestAmbush => new(0.48f, 0.94f, 0.58f, 1f),
                        SimulComboKind.SpiritForest => new(0.44f, 0.94f, 0.76f, 1f),
                        _ => new(0.95f, 0.85f, 0.45f, 1f),
                    };
                    Label cLabel = Ui.HintBanner(SimulTexts.ComboName(combo.Kind), comboColor);
                    cLabel.Position = pos + new Vector2(-48f, -66f + riseY);
                    _simulProjectedBox.AddChild(cLabel);
                    shown++;
                }
            }

            foreach (SimulAuraEffect aura in res.NewAuras)
            {
                if (shown >= 8) break;
                Coord at = aura.Anchors.Length > 0 ? aura.Anchors[0] : aura.Cells[0];
                if (projectCell(at) is { } pos)
                {
                    Color auraColor = aura.Kind == SimulAuraKind.AstrolabeDomain
                        ? new(0.78f, 0.66f, 1.0f, 1f)
                        : new(0.48f, 0.94f, 0.60f, 1f);
                    Label aLabel = Ui.HintBanner(SimulTexts.AuraName(aura.Kind), auraColor);
                    aLabel.Position = pos + new Vector2(-48f, -68f + riseY);
                    _simulProjectedBox.AddChild(aLabel);
                    shown++;
                }
            }
        }

        if (state.ActiveCapture is { } cap && cap.Cells.Length > 0 && projectCell(cap.Cells[0]) is { } capPos)
        {
            Label capLabel = Ui.HintBanner(cap.CalloutText, cap.SelfCapture ? new Color(0.95f, 0.62f, 0.25f, 1f) : new Color(0.95f, 0.28f, 0.25f, 1f));
            capLabel.Position = capPos + new Vector2(-42f, -54f);
            _simulProjectedBox.AddChild(capLabel);

            if (state.CollapsingFields is { IsEmpty: false })
            {
                Label colLabel = Ui.HintBanner(SimulTexts.FieldCollapseCallout, new Color(1f, 0.48f, 0.36f, 1f));
                colLabel.Position = capPos + new Vector2(-48f, -84f);
                _simulProjectedBox.AddChild(colLabel);
            }
        }

        if (state.ActiveTerritoryRelic is { } tr)
        {
            int trShown = 0;
            foreach (SimulRelicChange gain in tr.Picked)
            {
                if (trShown >= 6) break;
                if (gain.Cell is { } cell && projectCell(cell) is { } pos)
                {
                    Label gLabel = Ui.HintBanner(SimulTexts.ShowRelicGained(gain.Player), new Color(0.98f, 0.84f, 0.34f, 1f));
                    gLabel.Position = pos + new Vector2(-56f, -58f);
                    _simulProjectedBox.AddChild(gLabel);
                    trShown++;
                }
            }

            foreach (SimulRelicChange lost in tr.Dropped)
            {
                if (trShown >= 6) break;
                if (lost.Cell is { } cell && projectCell(cell) is { } pos)
                {
                    Label dLabel = Ui.HintBanner(SimulTexts.ShowRelicLost(lost.Player), new Color(0.92f, 0.34f, 0.30f, 1f));
                    dLabel.Position = pos + new Vector2(-56f, -58f);
                    _simulProjectedBox.AddChild(dLabel);
                    trShown++;
                }
            }
        }
    }

    private void UpdateSimulSummaryPanel(SimulPresentationState state, int round)
    {
        if (_simulSummaryPanel is null || _simulSummaryBody is null || _simulSummaryHoldBar is null)
        {
            return;
        }

        if (state.SummaryOverlay is not { } sum)
        {
            _simulSummaryPanel.Visible = false;
            return;
        }

        _simulSummaryPanel.Visible = true;
        _simulSummaryPanel.Modulate = new Color(1f, 1f, 1f, sum.PanelAlphaPermille / 1000f);

        // HoldBar 已挂在 _simulSummaryBody 时先摘下来避免 Ui.Clear 销毁
        if (_simulSummaryHoldBar.GetParent() == _simulSummaryBody)
        {
            _simulSummaryBody.RemoveChild(_simulSummaryHoldBar);
        }

        Ui.Clear(_simulSummaryBody);

        Label title = Ui.Heading(SimulTexts.RoundSummaryTitle(round));
        title.HorizontalAlignment = HorizontalAlignment.Center;
        _simulSummaryBody.AddChild(title);
        _simulSummaryBody.AddChild(Ui.OrnateDivider(8f));

        var grid = new GridContainer { Columns = 4, MouseFilter = Control.MouseFilterEnum.Ignore };
        grid.AddThemeConstantOverride("h_separation", 24);
        grid.AddThemeConstantOverride("v_separation", 8);

        grid.AddChild(Ui.Text("阵营", Ui.MutedText, UiTheme.Caption));
        grid.AddChild(Ui.Text("领地", Ui.MutedText, UiTheme.Caption));
        grid.AddChild(Ui.Text("势力", Ui.MutedText, UiTheme.Caption));
        grid.AddChild(Ui.Text("排名", Ui.MutedText, UiTheme.Caption));

        foreach (SimulSummaryRowState row in sum.Rows)
        {
            FactionStyle f = FactionTable.For(row.Player);
            var factionBox = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            factionBox.AddThemeConstantOverride("separation", 6);
            var icon = new EmblemIcon { CustomMinimumSize = new Vector2(18f, 18f), MouseFilter = Control.MouseFilterEnum.Ignore };
            icon.Set(f.Emblem, Visuals.ToColor(f.Primary));
            factionBox.AddChild(icon);
            Label pName = Ui.Text(Labels.Player(row.Player), Ui.FactionInk(row.Player), UiTheme.Small);
            pName.AddThemeFontOverride("font", Ui.ChineseBoldFont);
            factionBox.AddChild(pName);
            grid.AddChild(factionBox);

            string landText = sum.ShowDeltas && row.TerritoryDelta != 0
                ? $"{row.DisplayedTerritory} ({(row.TerritoryDelta > 0 ? $"+{row.TerritoryDelta}" : row.TerritoryDelta.ToString())})"
                : row.DisplayedTerritory.ToString();
            grid.AddChild(Ui.Text(landText, row.TerritoryDelta > 0 ? Ui.Accent : row.TerritoryDelta < 0 ? Ui.DangerText : Ui.InfoText, UiTheme.Small));

            string powText = sum.ShowDeltas && row.PowerDelta != 0
                ? $"{row.DisplayedPower} ({(row.PowerDelta > 0 ? $"+{row.PowerDelta}" : row.PowerDelta.ToString())})"
                : row.DisplayedPower.ToString();
            grid.AddChild(Ui.Text(powText, row.PowerDelta > 0 ? Ui.Accent : row.PowerDelta < 0 ? Ui.DangerText : Ui.InfoText, UiTheme.Small));

            string rankText = sum.ShowRankChange
                ? SimulTexts.ShowRankDelta(row.OldRank, row.NewRank)
                : (row.OldRank is int oldR ? $"#{oldR}" : "已认输");
            grid.AddChild(Ui.Text(rankText, Ui.InfoText, UiTheme.Small));
        }

        _simulSummaryBody.AddChild(grid);
        _simulSummaryBody.AddChild(Ui.Spacer(0f, 6f));
        _simulSummaryHoldBar.Value = sum.HoldRemainingPermille;
        _simulSummaryBody.AddChild(_simulSummaryHoldBar);

        Label hint = Ui.Text(SimulTexts.ShowSummaryHint, Ui.MutedText, UiTheme.Caption);
        hint.HorizontalAlignment = HorizontalAlignment.Center;
        _simulSummaryBody.AddChild(hint);
    }
}
