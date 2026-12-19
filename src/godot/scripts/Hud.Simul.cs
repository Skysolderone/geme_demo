using System;
using System.Linq;
using Godot;
using Siege.Core.Board;
using Siege.Core.Recruit;
using Siege.Core.Scoring;
using Siege.Core.Simul;
using Siege.Presentation.Hand;
using Siege.Presentation.Hud;
using Siege.Presentation.Layers;
using Siege.Presentation.Preview;
using Siege.Presentation.Recruit;
using Siege.Presentation.Show;
using Siege.Presentation.Style;
using Siege.Presentation.Text;
using Siege.Presentation.Visibility;

namespace Siege.Godot;

/// <summary>
/// 新玩法（simul-a）的 HUD（A3 裁决 D2：新的分部类，现有 <c>Refresh*</c> 一行不改）：回合横幅、手牌（双行按钮，与现有手牌同一风格）、
/// 座位提交状态区（对手只公开"准备中 / 已提交 / 已认输"）、失败原因文字（D4）、动作按钮、征召面板（仿现有征召面板）、终局面板（D10）、
/// 选座阶段的新玩法说明。排名、个人势力卡片、顺序栏、预演、信息层与演出叠层复用现有面板。文案一律经 <see cref="Labels"/> / <see cref="SimulTexts"/>。
/// </summary>
public sealed partial class Hud
{
    /// <summary>点手牌里的某类（暂放用这一类）。</summary>
    public event Action<PieceType>? SimulTypeSelected;

    /// <summary>打开征召面板。</summary>
    public event Action? SimulRecruitOpened;

    /// <summary>收起征召面板。</summary>
    public event Action? SimulRecruitClosed;

    /// <summary>提交。</summary>
    public event Action? SimulSubmitPressed;

    /// <summary>本回合不部署。</summary>
    public event Action? SimulSkipPressed;

    /// <summary>撤回提交。</summary>
    public event Action? SimulWithdrawPressed;

    /// <summary>清空暂放。</summary>
    public event Action? SimulClearPressed;

    /// <summary>认输。</summary>
    public event Action? SimulResignPressed;

    /// <summary>新玩法预览面板内专门挂载悬停多子蓝图摘要的容器，便于悬停切格时局部刷新。</summary>
    private VBoxContainer? _simulBlueprintBox;

    /// <summary>
    /// 新玩法的整页刷新。<paramref name="aiThinking"/>：本机已提交、AI 正在依次决策（D7）。<paramref name="deferResult"/>：演出未播完，终局面板暂不显示。
    /// </summary>
    public void RefreshSimul(
        SimulSession session,
        TacticalLayerState layers,
        HandPanelState handPanel,
        ShowMask? mask,
        bool deferResult,
        bool aiThinking,
        SimulBlueprintDiff? blueprint = null,
        int? showRound = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(layers);
        ArgumentNullException.ThrowIfNull(handPanel);
        ViewerWorld world = session.World;
        ShowMask shown = mask ?? ShowMask.Empty;

        FactionStyle faction = FactionTable.For(session.Me);
        _turnEmblem.Set(faction.Emblem, Visuals.ToColor(faction.Primary));
        if (deferResult)
        {
            _turnTitle.Text = SimulTexts.ShowTurnTitle(showRound ?? session.Round);
            _turnSubtitle.Text = SimulTexts.ShowTurnSubtitle;
        }
        else
        {
            _turnTitle.Text = $"{Labels.SimulRoundTitle(session.Round)} · {Labels.Player(session.Me)}";
            _turnSubtitle.Text = session.IsOver ? SimulTexts.ResultTitle
                : !session.IsActive ? SimulTexts.Resigned
                : session.CanEdit ? SimulTexts.KeysHint
                : aiThinking ? $"{SimulTexts.WaitingOthers} · {Labels.SimulAiThinking}" : SimulTexts.WaitingOthers;
        }

        bool interactive = session.CanEdit && !deferResult;
        RefreshOrderBar(world);
        RefreshSimulFormation(session);
        RefreshRank(world, shown);
        RefreshPowerCard(world, shown);
        RefreshSimulHand(session, world, interactive);
        RefreshLayerButtons(layers, handPanel);
        RefreshSimulActions(session, interactive: !deferResult);
        RefreshSimulPreview(world, blueprint ?? SimulBlueprintDiff.Empty);
        RefreshLayerPanel(world, layers);
        RefreshSimulRelicLayer(session, layers);
        RefreshSimulRelicBelt(session, layers);
        RefreshSimulCenter(session, world, handPanel, deferResult);
        RefreshShowOverlay(shown);
        _notice.Text = session.Notice;
        _notice.Visible = !deferResult && !_turnSummary.Visible;
    }

    private void RefreshSimulPreview(ViewerWorld world, SimulBlueprintDiff blueprint)
    {
        Ui.Clear(_previewBody);
        _simulBlueprintBox = null;
        PreviewPresentation? preview = world.Preview();
        bool hasBlueprint = !blueprint.IsEmpty;
        _previewPanel.Visible = preview is not null || hasBlueprint;
        if (preview is null && !hasBlueprint)
        {
            return;
        }

        if (preview is not null)
        {
            _previewBody.AddChild(Ui.Text($"额度 {preview.QuotaText}"));
            foreach (HandCostView cost in preview.HandCosts)
            {
                string line = $"消耗 {SimulTexts.UnitName(cost.Type)} ×{cost.Used}（库存 {cost.Stock}）";
                _previewBody.AddChild(Ui.Text(line, Ui.MutedText, UiTheme.BodyFontPx - 1));
            }

            if (preview.Failure is { } failure)
            {
                _previewBody.AddChild(Ui.Separator());
                _previewBody.AddChild(Ui.Text(failure.Title, Ui.DangerText));
                _previewBody.AddChild(Ui.Text(failure.Detail, Ui.DangerText, UiTheme.BodyFontPx - 1, wrap: true));
            }
        }

        _simulBlueprintBox = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _simulBlueprintBox.AddThemeConstantOverride("separation", 2);
        _previewBody.AddChild(_simulBlueprintBox);
        SetSimulBlueprintPreview(blueprint);
    }

    /// <summary>悬停格变更时只刷新蓝图摘要段，不重建左侧整页 HUD。</summary>
    public void SetSimulBlueprintPreview(SimulBlueprintDiff blueprint)
    {
        ArgumentNullException.ThrowIfNull(blueprint);
        if (_simulBlueprintBox is null || !GodotObject.IsInstanceValid(_simulBlueprintBox))
        {
            return;
        }

        Ui.Clear(_simulBlueprintBox);
        AddSection(_simulBlueprintBox, "多子蓝图预览", SimulTexts.BlueprintSummaryLines(blueprint), Ui.Accent);
        _previewPanel.Visible = _previewBody.GetChildCount() > 1 || _simulBlueprintBox.GetChildCount() > 0;
    }

    /// <summary>
    /// 选座阶段（仅命令行跳过选图页进入时显示）：用滚动容器包裹说明，避免文本溢出边框。
    /// 在现有 <see cref="Refresh"/> 之后调用。
    /// </summary>
    public void RefreshSimulPickSeat()
    {
        HideSimulRelicBelt();
        _turnSubtitle.Text = SimulTexts.PickSeat;
        Ui.Clear(_centerBody);
        _recruitBar.Visible = false;
        Ui.Anchor(_centerPanel, 0f, 0f, 14f, 160f, 412f, 540f);
        _centerBody.AddChild(Ui.Heading(SimulTexts.PickSeatTitle));

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        var textCol = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        textCol.AddThemeConstantOverride("separation", UiTheme.Space2);
        textCol.AddChild(Ui.Text(SimulTexts.PickSeat, Ui.InfoText, wrap: true));
        textCol.AddChild(Ui.Text(SimulTexts.PickSeatDetail, Ui.InfoText, wrap: true));
        textCol.AddChild(Ui.Text(Labels.SimulIntro, Ui.MutedText, wrap: true));
        if (CameraHintVisible)
        {
            textCol.AddChild(Ui.Text(SimulTexts.CameraHint, Ui.MutedText, wrap: true));
        }

        scroll.AddChild(textCol);
        _centerBody.AddChild(scroll);
        _centerPanel.Visible = true;
    }

    /// <summary>手牌：底部横向手绘插画卡牌，选中的类型即点格暂放用的类型。</summary>
    private void RefreshSimulHand(SimulSession session, ViewerWorld world, bool interactive)
    {
        Ui.Clear(_handBody);
        OwnHandAreaView own = world.HandPanel().Own;
        _handBody.AddChild(Ui.Text(SimulTexts.HandHeader(own.OccupiedSlots, own.TypeSlots, own.PendingGained), Ui.SecondaryMutedText, UiTheme.Caption));
        if (own.Rows.IsDefaultOrEmpty)
        {
            _handBody.AddChild(Ui.Text(SimulTexts.HandEmpty, Ui.SecondaryMutedText));
            return;
        }

        var cardsRow = new HBoxContainer();
        cardsRow.AddThemeConstantOverride("separation", UiTheme.Space2);
        foreach (OwnHandRowView row in own.Rows)
        {
            HandRowView view = HudPanelRows.SimulHandRow(row);
            bool selected = session.SelectedType == view.Type;
            Button button = view.Kind == ButtonKind.Default ? Ui.Toggle(string.Empty, selected) : Ui.Action(string.Empty, view.Kind);
            button.CustomMinimumSize = new Vector2(HandCardWidthPx, HandCardHeightPx);
            button.TooltipText = view.EffectText;
            button.Disabled = !interactive;
            Color color = Ui.ButtonTextColor(view.Kind, selected);
            var card = new VBoxContainer();
            card.AddThemeConstantOverride("separation", UiTheme.Space1);
            card.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
            var columns = new HBoxContainer();
            columns.AddThemeConstantOverride("separation", UiTheme.Space2);
            Label name = Ui.Text(view.NameText, color, UiTheme.Small);
            name.AddThemeFontOverride("font", Ui.ChineseBoldFont);
            name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            columns.AddChild(name);
            Label count = Ui.Text(view.CountText, color, UiTheme.Small);
            count.AddThemeFontOverride("font", Ui.ChineseBoldFont);
            count.HorizontalAlignment = HorizontalAlignment.Right;
            columns.AddChild(count);
            card.AddChild(columns);
            var artCenter = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
            card.AddChild(artCenter);
            Label effect = Ui.Text(view.EffectText, Ui.MutedText, UiTheme.Caption);
            effect.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            effect.HorizontalAlignment = HorizontalAlignment.Center;
            card.AddChild(effect);
            Ui.FillButton(button, card);

            PieceType type = view.Type;
            button.Pressed += () => SimulTypeSelected?.Invoke(type);
            cardsRow.AddChild(WrapHandCardPortrait(button, row.Type, selected));
        }

        _handBody.AddChild(cardsRow);
    }

    /// <summary>动作区最多显示几条不通过原因（其余合并成一行）。</summary>
    private const int SimulIssueLines = 3;

    /// <summary>动作区：座位提交状态（阵营徽记 + 名字 + 状态）、失败原因文字（D4）、提交 / 不部署 / 征召 / 清空 / 撤回 / 认输。</summary>
    private void RefreshSimulActions(SimulSession session, bool interactive)
    {
        SimulActionPanelGrowsUp();
        Ui.Clear(_actionBody);
        _actionBody.AddChild(Ui.Heading("回合行动 · 座位状态"));
        _actionBody.AddChild(Ui.OrnateDivider(8f));
        _actionBody.AddChild(Ui.Text(SimulTexts.SeatsTitle, Ui.MutedText, UiTheme.Caption));
        foreach ((PlayerId player, PlayerStatus status, bool submitted) in session.Seats)
        {
            FactionStyle faction = FactionTable.For(player);
            var line = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            line.AddThemeConstantOverride("separation", UiTheme.Space2);
            var icon = new EmblemIcon { CustomMinimumSize = new Vector2(16f, 16f), MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
            icon.Set(faction.Emblem, Visuals.ToColor(faction.Primary));
            line.AddChild(icon);
            Label name = Ui.Text(Labels.Player(player), player == session.Me ? Ui.FactionInk(player) : Ui.InfoText, UiTheme.Small);
            if (player == session.Me)
            {
                name.AddThemeFontOverride("font", Ui.ChineseBoldFont);
            }
            name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            line.AddChild(name);
            bool active = status == PlayerStatus.Active;
            line.AddChild(Ui.Text(SimulTexts.SeatState(status, submitted), !active ? Ui.MutedText : submitted ? Ui.Accent : Ui.InfoText, UiTheme.Small));
            line.AddChild(Ui.Text(SimulTexts.HandCountSummary(session.PublicHandTotalOf(player)), Ui.MutedText, UiTheme.Caption));
            line.AddChild(SimulRelicSeatButton(session, player));   // simul-b B3 E8：信物摘要，点它查看该玩家的配置
            _actionBody.AddChild(line);
        }

        if (session.IsOver)
        {
            if (session.EndgameDone)
            {
                // simul-c C3-S2：清算总结收起后可再打开。
                Button summary = Ui.Toggle(SimulTexts.EndgameSummaryToggle, !session.EndgameDismissed, 120);
                summary.Pressed += () => SimulEndgameSummaryToggled?.Invoke();
                _actionBody.AddChild(summary);
            }

            return;
        }

        _actionBody.AddChild(Ui.OrnateDivider(8f));

        // 失败原因只显示文字（D4）：取 Core 校验的原因，坐标用围棋记法；最多显示 SimulIssueLines 条，其余合并成一行，面板不会被撑出屏幕。
        if (session.Check is { IsValid: false } check)
        {
            foreach (SimulBatchIssue issue in check.Issues.Take(SimulIssueLines))
            {
                _actionBody.AddChild(Ui.Text(issue.Message, Ui.DangerText, UiTheme.Small, wrap: true));
            }

            if (check.Issues.Length > SimulIssueLines)
            {
                _actionBody.AddChild(Ui.Text(SimulTexts.MoreIssues(check.Issues.Length - SimulIssueLines), Ui.DangerText, UiTheme.Small));
            }
        }

        if (session.CanEdit)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 4);
            Button submit = Ui.Action(SimulTexts.Submit, 132);
            Ui.Primary(submit);
            submit.Disabled = !interactive || session.Check is { IsValid: false };
            submit.Pressed += () => SimulSubmitPressed?.Invoke();
            row.AddChild(submit);
            if (!TutorialActive)
            {
                Button skip = Ui.Action(SimulTexts.Skip, 132);
                skip.Disabled = !interactive;
                skip.Pressed += () => SimulSkipPressed?.Invoke();
                row.AddChild(skip);
            }
            _actionBody.AddChild(row);

            var second = new HBoxContainer();
            second.AddThemeConstantOverride("separation", 4);
            Button recruit = Ui.Action(SimulTexts.OpenRecruit, 92);
            recruit.Disabled = !interactive;
            recruit.Pressed += () => SimulRecruitOpened?.Invoke();
            second.AddChild(recruit);
            Button clear = Ui.Action(SimulTexts.Clear, 120);
            clear.Disabled = !interactive;
            clear.Pressed += () => SimulClearPressed?.Invoke();
            second.AddChild(clear);
            _actionBody.AddChild(second);
        }
        else if (session.CanWithdraw)
        {
            Button withdraw = Ui.Action(SimulTexts.Withdraw, 160);
            withdraw.Disabled = !interactive;
            withdraw.Pressed += () => SimulWithdrawPressed?.Invoke();
            _actionBody.AddChild(withdraw);
        }

        if (TutorialActive)
        {
            return;
        }

        var last = new HBoxContainer();
        last.AddThemeConstantOverride("separation", 4);
        last.AddChild(SimulRelicToggleButton(session));   // simul-b B3 E5：信物插槽面板
        if (session.IsActive)
        {
            Button resign = Ui.Action(SimulTexts.Resign, ButtonKind.Danger, 92);
            resign.Pressed += () => SimulResignPressed?.Invoke();
            last.AddChild(resign);
        }
        else
        {
            // N2：认输后可快进到终局（零演出、AI 不停顿）。
            Button fast = Ui.Toggle(SimulTexts.FastForward, session.FastForward, 120);
            fast.Disabled = session.FastForward;
            fast.Pressed += () => SimulFastForwardPressed?.Invoke();
            last.AddChild(fast);
        }

        _actionBody.AddChild(last);
    }

    /// <summary>中央面板：终局（D10）&gt; 征召面板 &gt; 信物插槽面板（simul-b B3 E5）&gt; 手牌信息面板；都不需要时收起。</summary>
    private void RefreshSimulCenter(SimulSession session, ViewerWorld world, HandPanelState handPanel, bool deferResult)
    {
        Ui.Clear(_centerBody);
        _recruitBar.Visible = false;
        SimulEndgameStepShown = false;
        SimulEndgameSummaryShown = false;
        if (SimulEndgamePreview is { } preview)
        {
            BuildSimulEndgamePreview(preview.Step, preview.Summary);   // simul-c C3-S2：--simul-endgame-preview 截图
            _centerPanel.Visible = true;
            return;
        }

        if (session.Result is { } result && !deferResult && !session.EndgameDismissed)
        {
            // 终局段 + 清算段（simul-c C3-S2）：本机待做的选择或清算总结接在终局面板下方。
            SimulEndgameStepView? step = session.EndgameStep;
            SimulEndgameSummaryView? summary = step is null ? session.EndgameSummary : null;
            bool endgame = step is not null || summary is not null;
            CenterBox(0.5f, endgame ? SimulEndgameWidthPx : 620f, 170f + (34f * result.Placing.Length) + SimulEndgameHeight(step, summary));
            BuildSimulResult(result, session.Me);
            if (step is not null)
            {
                BuildSimulEndgameStep(step);
            }
            else if (summary is not null)
            {
                BuildSimulEndgameSummary(summary, dismissible: true);
            }

            _centerPanel.Visible = true;
            return;
        }

        if (session.RecruitOpen && session.RecruitPanel is { } panel)
        {
            if (session.RecruitReveal.Snapshot.BannerBlocksInput)
            {
                _centerPanel.Visible = false;
                return;
            }

            CenterBox(TutorialActive ? 0.58f : 0.5f, SimulBlindRecruitWidthPx, SimulRecruitPanelHeightOf(panel));
            BuildSimulRecruitBlind(session, panel, world.OwnHand);
            _centerPanel.Visible = true;
            return;
        }

        _centerPanel.Modulate = Colors.White;

        if (session.RelicPanelOpen)
        {
            BuildSimulRelicPanel(session);
            _centerPanel.Visible = true;
            return;
        }

        if (handPanel.IsOpen)
        {
            _centerPanel.Modulate = Colors.White;
            SimulHandInfoPanelView handInfo = SimulHandInfoPanelView.Build(world, session.PublicHandCounts);
            int rows = handInfo.Own.Rows.Length + handInfo.Opponents.Sum(o => Math.Max(1, o.Rows.Length));
            CenterBox(0.5f, HandInfoWidthPx, 240f + (48f * handInfo.Opponents.Length) + (rows * HandInfoRowHeightPx));
            BuildSimulHandInfo(handInfo);
            _centerPanel.Visible = true;
            return;
        }

        _centerPanel.Visible = false;
    }

    /// <summary>终局面板（D10）：原因与回合、胜利名额与胜者、严格名次（种子兜底后的次序）与终局势力。</summary>
    private void BuildSimulResult(SimulResult result, PlayerId me)
    {
        _centerBody.AddChild(Ui.Heading(SimulTexts.ResultTitle));
        _centerBody.AddChild(Ui.Text(SimulTexts.ResultReason(result.Reason, result.Round), Ui.InfoText));
        Label winners = Ui.Text(SimulTexts.WinnerSlots(result.Winners.Length, result.Winners), Ui.Accent, UiTheme.BodyFontPx + 2);
        winners.AddThemeFontOverride("font", Ui.ChineseBoldFont);
        _centerBody.AddChild(winners);
        _centerBody.AddChild(Ui.OrnateDivider(8f));
        for (int i = 0; i < result.Placing.Length; i++)
        {
            PlayerId player = result.Placing[i];
            FactionStyle faction = FactionTable.For(player);
            System.Numerics.BigInteger power = result.Of(player).Input.Power;
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", UiTheme.Space2);
            var emblem = new EmblemIcon { CustomMinimumSize = new Vector2(18f, 18f), MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
            emblem.Set(faction.Emblem, Visuals.ToColor(faction.Primary));
            row.AddChild(emblem);
            Label text = Ui.Text(SimulTexts.PlacingRow(i + 1, player, result.Winners.Contains(player), power), player == me ? Ui.FactionInk(player) : Ui.InfoText);
            if (player == me)
            {
                text.AddThemeFontOverride("font", Ui.ChineseBoldFont);
            }
            row.AddChild(text);
            _centerBody.AddChild(row);
        }
    }

    /// <summary>新玩法手牌信息面板（v0.1 §6.2）：全员手牌类型与数量全公开，隐藏本回合暂放计划。</summary>
    private void BuildSimulHandInfo(SimulHandInfoPanelView panel)
    {
        _centerBody.AddChild(Ui.Heading(SimulTexts.HandInfoTitle));
        OwnHandAreaView own = panel.Own;
        Label ownHead = Ui.Text($"■ 我方 {Labels.Player(own.Player)}　类型槽 {own.OccupiedSlots} / {own.TypeSlots?.ToString() ?? "—"}　余 {own.FreeSlots?.ToString() ?? "—"}", Ui.FactionInk(own.Player));
        ownHead.AddThemeFontOverride("font", Ui.ChineseBoldFont);
        _centerBody.AddChild(ownHead);
        foreach (OwnHandRowView row in own.Rows)
        {
            _centerBody.AddChild(HandInfoRow(row.Text, row.EffectText, Ui.InfoText));
        }

        AddStructure(own.Structure);
        _centerBody.AddChild(Ui.OrnateDivider(8f));

        foreach (SimulOpponentHandAreaView opponent in panel.Opponents)
        {
            string summary = opponent.Rows.IsDefaultOrEmpty ? "手牌：（无）" : $"持有 {opponent.Rows.Length} 种 · 共 {opponent.TotalCount} 枚";
            string status = opponent.StatusText is null ? string.Empty : $"　{opponent.StatusText}";
            Color ink = opponent.StatusText is null ? Ui.InfoText : Ui.MutedText;
            Color headInk = opponent.StatusText is null ? Ui.FactionInk(opponent.Player) : Ui.MutedText;
            Label oppHead = Ui.Text($"□ {Labels.Player(opponent.Player)}　{summary}{status}", headInk);
            oppHead.AddThemeFontOverride("font", Ui.ChineseBoldFont);
            _centerBody.AddChild(oppHead);
            foreach (SimulOpponentHandRowView row in opponent.Rows)
            {
                _centerBody.AddChild(HandInfoRow(row.Text, row.EffectText, ink));
            }

            AddStructure(opponent.Structure);
        }

        _centerBody.AddChild(Ui.Text(SimulTexts.HandInfoNote, Ui.MutedText, UiTheme.BodyFontPx - 2, wrap: true));
    }
}
