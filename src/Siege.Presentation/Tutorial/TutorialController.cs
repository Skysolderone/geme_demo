using System.Collections.Immutable;
using Siege.Core.Board;

namespace Siege.Presentation.Tutorial;

/// <summary>
/// 新手引导（3 关独立预设教学沙盘）的纯确定性步骤状态机（零 Godot、零浮点）。
/// 负责按宿主输入的纯值快照推进步骤、提供防跑偏软拦截提示，以及输出 HUD 只读视图。
/// </summary>
public sealed class TutorialController
{
    private TutorialLessonSpec? _lesson;

    /// <summary>当前是否处于新手引导模式。</summary>
    public bool IsActive => _lesson is not null;

    /// <summary>当前教学关卡下标（0..2）；未激活为 <c>-1</c>。</summary>
    public int LessonIndex => _lesson?.Index ?? -1;

    /// <summary>当前教学关卡定义；未激活为 <c>null</c>。</summary>
    public TutorialLessonSpec? CurrentLesson => _lesson;

    /// <summary>当前步骤状态。</summary>
    public TutorialStepKind Step { get; private set; } = TutorialStepKind.StageTargets;

    /// <summary>最近一次软引导拦截反馈（为空时隐藏）。</summary>
    public string Feedback { get; private set; } = string.Empty;

    /// <summary>开始指定关卡。</summary>
    public TutorialLessonSpec BeginLesson(int index)
    {
        TutorialLessonSpec spec = TutorialCatalog.At(index);
        _lesson = spec;
        Feedback = string.Empty;
        Step = spec.RequiredRecruitPicks > 0 ? TutorialStepKind.RecruitPick : TutorialStepKind.StageTargets;
        return spec;
    }

    /// <summary>重开当前关卡。</summary>
    public TutorialLessonSpec RestartLesson()
    {
        if (_lesson is null)
        {
            return BeginLesson(0);
        }

        return BeginLesson(_lesson.Index);
    }

    /// <summary>进入下一关；若已在最后一关则返回 <c>null</c>。</summary>
    public TutorialLessonSpec? TryNextLesson()
    {
        if (_lesson is null || _lesson.Index + 1 >= TutorialCatalog.Count)
        {
            return null;
        }

        return BeginLesson(_lesson.Index + 1);
    }

    /// <summary>退出新手引导状态。</summary>
    public void Exit()
    {
        _lesson = null;
        Feedback = string.Empty;
        Step = TutorialStepKind.StageTargets;
    }

    /// <summary>清除最近一条拦截提示。</summary>
    public void ClearFeedback() => Feedback = string.Empty;

    /// <summary>按当前对局纯值状态同步步骤。</summary>
    public void Sync(TutorialProgressInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (_lesson is null)
        {
            return;
        }

        TutorialStepKind prev = Step;
        if (input.SettledTargetRound && !input.ShowPlaying)
        {
            Step = _lesson.Index + 1 >= TutorialCatalog.Count
                ? TutorialStepKind.Graduated
                : TutorialStepKind.LessonComplete;
        }
        else if (input.ShowPlaying || input.MySubmitted)
        {
            Step = TutorialStepKind.WatchShow;
        }
        else if (_lesson.RequiredRecruitPicks > 0
            && (input.RecruitPickedCount < _lesson.RequiredRecruitPicks
                || (input.RecruitPanelOpen && input.RecruitPickedCount < TutorialCatalog.DefaultFreeRecruitPicks)))
        {
            Step = TutorialStepKind.RecruitPick;
        }
        else if (!AllTargetsStaged(_lesson, input.StagedCoords))
        {
            Step = TutorialStepKind.StageTargets;
        }
        else
        {
            Step = TutorialStepKind.SubmitRound;
        }

        if (Step != prev)
        {
            Feedback = string.Empty;
        }
    }

    /// <summary>软引导拦截：判定此刻是否允许点击棋盘格 <paramref name="coord"/>（允许点击已暂放格以便撤回）。</summary>
    public bool AllowBoardClick(Coord coord, ImmutableArray<Coord> currentStaged)
    {
        if (_lesson is null)
        {
            return true;
        }

        if (Step == TutorialStepKind.RecruitPick)
        {
            Feedback = "请先在盲盒征召面板中翻开并选取至少 1 张单位。";
            return false;
        }

        if (Step is TutorialStepKind.WatchShow or TutorialStepKind.LessonComplete or TutorialStepKind.Graduated)
        {
            Feedback = "本步无需落子，请观看结算演出或点击面板按钮继续。";
            return false;
        }

        if (!currentStaged.IsDefault && currentStaged.Contains(coord))
        {
            Feedback = string.Empty;
            return true;
        }

        if (Step == TutorialStepKind.SubmitRound)
        {
            Feedback = $"目标格已全部暂放！请点击「提交 [Enter]」，或再次点击已暂放格撤回。";
            return false;
        }

        if (!_lesson.TargetCells.Contains(coord))
        {
            string expected = string.Join("、", _lesson.TargetCells.Select(c => c.ToNotation()));
            Feedback = $"本关请点击金色高亮目标格：{expected}。";
            return false;
        }

        Feedback = string.Empty;
        return true;
    }

    /// <summary>软引导拦截：判定此刻是否允许提交。</summary>
    public bool AllowSubmit(ImmutableArray<Coord> currentStaged)
    {
        if (_lesson is null)
        {
            return true;
        }

        if (Step == TutorialStepKind.RecruitPick)
        {
            Feedback = "请先翻开并选取盲盒征召单位，再进行部署。";
            return false;
        }

        if (!AllTargetsStaged(_lesson, currentStaged))
        {
            ImmutableArray<Coord> missing = MissingTargets(_lesson, currentStaged);
            Feedback = $"请先在高亮目标格暂放单位：{string.Join("、", missing.Select(c => c.ToNotation()))}。";
            return false;
        }

        Feedback = string.Empty;
        return true;
    }

    /// <summary>软引导拦截：教学关卡禁止跳过部署。</summary>
    public bool AllowSkipDeploy()
    {
        if (_lesson is null)
        {
            return true;
        }

        Feedback = "教学关卡请先完成高亮目标部署后再点击「提交」。";
        return false;
    }

    /// <summary>生成给 HUD 和 3D 高亮层渲染的只读视图。</summary>
    public TutorialStepView BuildView(ImmutableArray<Coord> currentStaged)
    {
        if (_lesson is null)
        {
            throw new InvalidOperationException("新手引导未激活。");
        }

        ImmutableArray<Coord> remaining = MissingTargets(_lesson, currentStaged);
        (TutorialHighlightArea area, string heading, string instruction, string tip) = Step switch
        {
            TutorialStepKind.RecruitPick => (
                TutorialHighlightArea.RecruitPanel,
                "步骤 1 · 盲盒翻牌征召",
                _lesson.RecruitHint,
                "提示：普通 / 精良 / 稀有 / 史诗四档品质各有不同边框与战力。"),
            TutorialStepKind.StageTargets => (
                TutorialHighlightArea.TargetCells,
                _lesson.RequiredRecruitPicks > 0 ? "步骤 2 · 隔格暂放部署" : "步骤 1 · 选择高亮目标格",
                _lesson.StageHint,
                _lesson.Index == 0
                    ? "规则：同一回合、同一座岛上的己方落点之间必须至少隔一格。"
                    : _lesson.Index == 1
                        ? "规则：冲突只读回合初盘面战力与相邻友军支援，高者胜、平手掷 d6。"
                        : "规则：敌方棋串被封死最后一口气即全数提掉，空地化为己方领地。"),
            TutorialStepKind.SubmitRound => (
                TutorialHighlightArea.SubmitButton,
                _lesson.RequiredRecruitPicks > 0 ? "步骤 3 · 提交揭晓" : "步骤 2 · 提交揭晓",
                _lesson.SubmitHint,
                "小贴士：按 Enter 快捷提交；右键或再次点击暂放格可撤回重放。"),
            TutorialStepKind.WatchShow => (
                TutorialHighlightArea.PowerRank,
                "结算演出中",
                _lesson.ShowHint,
                "提示：右下角可随时点击「跳过」加快观看。"),
            TutorialStepKind.LessonComplete => (
                TutorialHighlightArea.None,
                _lesson.CompleteTitle,
                _lesson.CompleteSummary,
                "点击「进入下一关」继续实战演练。"),
            _ => (
                TutorialHighlightArea.None,
                _lesson.CompleteTitle,
                _lesson.CompleteSummary,
                "随时可从主标题或对局菜单重新打开「新手引导」。"),
        };

        return new TutorialStepView(
            LessonId: _lesson.Id,
            LessonNumber: _lesson.Index + 1,
            LessonCount: TutorialCatalog.Count,
            LessonTitle: _lesson.Title,
            Step: Step,
            HighlightArea: area,
            StepHeading: heading,
            Instruction: instruction,
            RuleTip: tip,
            Feedback: Feedback,
            HighlightCells: Step == TutorialStepKind.StageTargets ? remaining : [],
            CanRetry: true,
            ShowNextLesson: Step == TutorialStepKind.LessonComplete,
            IsGraduated: Step == TutorialStepKind.Graduated,
            CompleteTitle: _lesson.CompleteTitle,
            CompleteSummary: _lesson.CompleteSummary);
    }

    private static bool AllTargetsStaged(TutorialLessonSpec lesson, ImmutableArray<Coord> staged)
    {
        if (staged.IsDefault)
        {
            return false;
        }

        foreach (Coord target in lesson.TargetCells)
        {
            if (!staged.Contains(target))
            {
                return false;
            }
        }

        return true;
    }

    private static ImmutableArray<Coord> MissingTargets(TutorialLessonSpec lesson, ImmutableArray<Coord> staged) =>
    [
        .. lesson.TargetCells.Where(t => staged.IsDefault || !staged.Contains(t)),
    ];
}
