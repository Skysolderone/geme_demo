using System.Collections.Immutable;
using Siege.Core.Board;
using Siege.Presentation.Tutorial;

namespace Siege.Core.Tests.Tutorial;

/// <summary>
/// 新手引导（12-18-simul-tutorial）Presentation 状态机验证：
/// 三关完整推进、软拦截提示、撤回放行、重玩/跳关/毕业流转。
/// </summary>
public class 新手引导流程Tests
{
    private static Coord At(string notation) => Coord.Parse(notation);

    [Fact]
    public void 三关目录完整且参数合法()
    {
        Assert.Equal(3, TutorialCatalog.Count);
        Assert.Equal(TutorialLessonId.Lesson1RecruitDeploy, TutorialCatalog.At(0).Id);
        Assert.Equal(TutorialLessonId.Lesson2ConflictSupport, TutorialCatalog.At(1).Id);
        Assert.Equal(TutorialLessonId.Lesson3CaptureScore, TutorialCatalog.At(2).Id);

        foreach (TutorialLessonSpec spec in TutorialCatalog.Lessons)
        {
            Assert.Equal("link:1:2", spec.Setup.MapId);
            Assert.NotEmpty(spec.TargetCells);
            Assert.NotEmpty(spec.ScriptedRivalPlacements);
            Assert.True(spec.Setup.SuppressRelics);
        }
    }

    [Fact]
    public void 第1关_盲盒征召_隔格部署_提交_结算流转()
    {
        var ctrl = new TutorialController();
        TutorialLessonSpec l1 = ctrl.BeginLesson(0);
        Assert.True(ctrl.IsActive);
        Assert.Equal(TutorialStepKind.RecruitPick, ctrl.Step);
        Assert.False(ctrl.AllowBoardClick(At("E9"), []));
        Assert.NotEmpty(ctrl.Feedback);
        Assert.False(ctrl.AllowSubmit([]));

        // 选 1 张但面板仍开着 → 仍停在 RecruitPick；关闭面板后推进到 StageTargets
        ctrl.Sync(new TutorialProgressInput(1, RecruitPanelOpen: true, RecruitPickedCount: 1, StagedCoords: [], MySubmitted: false, ShowPlaying: false, SettledTargetRound: false, 0, 0));
        Assert.Equal(TutorialStepKind.RecruitPick, ctrl.Step);

        ctrl.Sync(new TutorialProgressInput(1, RecruitPanelOpen: false, RecruitPickedCount: 1, StagedCoords: [], MySubmitted: false, ShowPlaying: false, SettledTargetRound: false, 0, 0));
        Assert.Equal(TutorialStepKind.StageTargets, ctrl.Step);
        Assert.Empty(ctrl.Feedback);

        // 非目标格拦截，目标格放行
        Assert.False(ctrl.AllowBoardClick(At("F9"), []));
        Assert.NotEmpty(ctrl.Feedback);
        Assert.True(ctrl.AllowBoardClick(At("E9"), []));
        Assert.False(ctrl.AllowSubmit([At("E9")]));

        // 暂放满目标格后进入 SubmitRound，且允许撤回已暂放格
        ImmutableArray<Coord> staged = [At("E9"), At("G9")];
        ctrl.Sync(new TutorialProgressInput(1, false, 1, staged, false, false, false, 0, 0));
        Assert.Equal(TutorialStepKind.SubmitRound, ctrl.Step);
        Assert.True(ctrl.AllowBoardClick(At("E9"), staged));
        Assert.False(ctrl.AllowBoardClick(At("D9"), staged));
        Assert.False(ctrl.AllowSkipDeploy());
        Assert.True(ctrl.AllowSubmit(staged));

        TutorialStepView view = ctrl.BuildView(staged);
        Assert.Equal(TutorialHighlightArea.SubmitButton, view.HighlightArea);
        Assert.Empty(view.HighlightCells);

        // 演出与结算完成
        ctrl.Sync(new TutorialProgressInput(1, false, 1, staged, MySubmitted: true, ShowPlaying: true, SettledTargetRound: false, 0, 0));
        Assert.Equal(TutorialStepKind.WatchShow, ctrl.Step);

        ctrl.Sync(new TutorialProgressInput(2, false, 1, [], MySubmitted: false, ShowPlaying: false, SettledTargetRound: true, 0, 0));
        Assert.Equal(TutorialStepKind.LessonComplete, ctrl.Step);
        Assert.True(ctrl.BuildView([]).ShowNextLesson);
        Assert.Equal(l1.CompleteTitle, ctrl.BuildView([]).CompleteTitle);
    }

    [Fact]
    public void 第2关与第3关_跳关_重玩_毕业与退出()
    {
        var ctrl = new TutorialController();
        ctrl.BeginLesson(0);
        TutorialLessonSpec? l2 = ctrl.TryNextLesson();
        Assert.NotNull(l2);
        Assert.Equal(TutorialStepKind.StageTargets, ctrl.Step);
        Assert.Equal([At("O6")], ctrl.BuildView([]).HighlightCells);

        ctrl.Sync(new TutorialProgressInput(4, false, 0, [At("O6")], false, false, false, 0, 0));
        Assert.Equal(TutorialStepKind.SubmitRound, ctrl.Step);

        // 重玩回到 StageTargets
        ctrl.RestartLesson();
        Assert.Equal(1, ctrl.LessonIndex);
        Assert.Equal(TutorialStepKind.StageTargets, ctrl.Step);

        // 进入第 3 关并毕业
        TutorialLessonSpec? l3 = ctrl.TryNextLesson();
        Assert.NotNull(l3);
        Assert.Equal([At("O4"), At("O7")], ctrl.BuildView([]).HighlightCells);

        ctrl.Sync(new TutorialProgressInput(5, false, 0, [], false, false, SettledTargetRound: true, LastRoundConflicts: 0, LastRoundCapturedStones: 2));
        Assert.Equal(TutorialStepKind.Graduated, ctrl.Step);
        Assert.True(ctrl.BuildView([]).IsGraduated);
        Assert.False(ctrl.BuildView([]).ShowNextLesson);
        Assert.Null(ctrl.TryNextLesson());

        ctrl.Exit();
        Assert.False(ctrl.IsActive);
    }
}
