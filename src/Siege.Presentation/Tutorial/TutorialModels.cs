using System.Collections.Immutable;
using Siege.Core.Batch;
using Siege.Core.Board;
using Siege.Core.Simul;

namespace Siege.Presentation.Tutorial;

/// <summary>教学关卡标识（精简入门版 3 关）。</summary>
public enum TutorialLessonId
{
    /// <summary>第 1 关：盲盒征召与隔格部署。</summary>
    Lesson1RecruitDeploy = 0,

    /// <summary>第 2 关：同格冲突与支援对决。</summary>
    Lesson2ConflictSupport = 1,

    /// <summary>第 3 关：围杀提子与领地制胜。</summary>
    Lesson3CaptureScore = 2,
}

/// <summary>教学当前步骤类型。</summary>
public enum TutorialStepKind
{
    /// <summary>翻开盲盒并选取候选单位。</summary>
    RecruitPick,

    /// <summary>在高亮目标格暂放单位。</summary>
    StageTargets,

    /// <summary>点击提交本回合部署。</summary>
    SubmitRound,

    /// <summary>观看对手提交与三阶段结算演出。</summary>
    WatchShow,

    /// <summary>单关完成，等待进入下一关或重玩。</summary>
    LessonComplete,

    /// <summary>全部 3 关完成，展示结业弹窗。</summary>
    Graduated,
}

/// <summary>教学 HUD 高亮重点区域。</summary>
public enum TutorialHighlightArea
{
    None,
    RecruitPanel,
    HandBar,
    TargetCells,
    SubmitButton,
    PowerRank,
}

/// <summary>单个教学关卡的静态剧本定义（零 Godot、零浮点）。</summary>
public sealed record TutorialLessonSpec(
    TutorialLessonId Id,
    int Index,
    string Title,
    string ShortGoal,
    Coord FocusCoord,
    bool AutoOpenRecruit,
    int RequiredRecruitPicks,
    ImmutableArray<Coord> TargetCells,
    SimulTutorialSetup Setup,
    ImmutableArray<Placement> ScriptedRivalPlacements,
    string RecruitHint,
    string StageHint,
    string SubmitHint,
    string ShowHint,
    string CompleteTitle,
    string CompleteSummary);

/// <summary>宿主层每帧/每次状态变化传入的纯值进度快照。</summary>
public sealed record TutorialProgressInput(
    int Round,
    bool RecruitPanelOpen,
    int RecruitPickedCount,
    ImmutableArray<Coord> StagedCoords,
    bool MySubmitted,
    bool ShowPlaying,
    bool SettledTargetRound,
    int LastRoundConflicts,
    int LastRoundCapturedStones);

/// <summary>给 HUD 与 3D 高亮层消费的只读教学视图模型。</summary>
public sealed record TutorialStepView(
    TutorialLessonId LessonId,
    int LessonNumber,
    int LessonCount,
    string LessonTitle,
    TutorialStepKind Step,
    TutorialHighlightArea HighlightArea,
    string StepHeading,
    string Instruction,
    string RuleTip,
    string Feedback,
    ImmutableArray<Coord> HighlightCells,
    bool CanRetry,
    bool ShowNextLesson,
    bool IsGraduated,
    string CompleteTitle,
    string CompleteSummary);
