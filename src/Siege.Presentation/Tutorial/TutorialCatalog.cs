using System.Collections.Immutable;
using Siege.Core.Batch;
using Siege.Core.Board;
using Siege.Core.Simul;

namespace Siege.Presentation.Tutorial;

/// <summary>
/// 精简入门版 3 关教学剧本目录（12-18-simul-tutorial，零 Godot、零浮点）。
/// 坐标均已基于 <c>link:1:2</c> 紧凑浮空岛核对，保证确定性冲突胜出（零掷骰）与确定性 2 子围杀提子。
/// </summary>
public static class TutorialCatalog
{
    /// <summary>教学统一使用的 2 人紧凑浮空岛标识。</summary>
    public const string MapId = "link:1:2";

    /// <summary>教学关卡默认每回合免费选取上限（用于判断是否选满盲盒）。</summary>
    public const int DefaultFreeRecruitPicks = 3;

    private static readonly PlayerId P0 = new(0);
    private static readonly PlayerId P1 = new(1);

    private static PieceType Unit(SimulUnitType unit) => SimulUnitCodec.ToCarrier(unit);

    /// <summary>全部 3 关有序列表。</summary>
    public static ImmutableArray<TutorialLessonSpec> Lessons { get; } =
    [
        BuildLesson1(),
        BuildLesson2(),
        BuildLesson3(),
    ];

    /// <summary>总关卡数。</summary>
    public static int Count => Lessons.Length;

    /// <summary>按序号获取关卡定义。</summary>
    public static TutorialLessonSpec At(int index)
    {
        if (index < 0 || index >= Lessons.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, $"教学关卡下标须在 0..{Lessons.Length - 1}。");
        }

        return Lessons[index];
    }

    private static TutorialLessonSpec BuildLesson1() => new(
        Id: TutorialLessonId.Lesson1RecruitDeploy,
        Index: 0,
        Title: "盲盒征召与隔格部署",
        ShortGoal: "翻选盲盒入库，并在出生岛隔格暂放 2 个单位后提交",
        FocusCoord: Coord.Parse("F9"),
        AutoOpenRecruit: true,
        RequiredRecruitPicks: 1,
        TargetCells: [Coord.Parse("E9"), Coord.Parse("G9")],
        Setup: new SimulTutorialSetup(
            MapId: MapId,
            Seed: 10001UL,
            Seats: [(P0, 0), (P1, 1)],
            StartRound: 1,
            StartOrder: [P0, P1],
            InitialStones: [],
            InitialHands:
            [
                new(P0, [(Unit(SimulUnitType.Shieldbearer), 2), (Unit(SimulUnitType.Builder), 1)]),
                new(P1, [(Unit(SimulUnitType.Shieldbearer), 3), (Unit(SimulUnitType.Builder), 2)]),
            ],
            RecruitOffers:
            [
                new(P0,
                [
                    Unit(SimulUnitType.Shieldbearer),
                    Unit(SimulUnitType.Watchtower),
                    Unit(SimulUnitType.Builder),
                    Unit(SimulUnitType.Shieldbearer),
                    Unit(SimulUnitType.Builder),
                ]),
            ],
            SuppressRelics: true),
        ScriptedRivalPlacements:
        [
            new(Coord.Parse("V9"), Unit(SimulUnitType.Shieldbearer)),
        ],
        RecruitHint: "点开蜡封盲盒（或「一键翻开」），至少挑选 1 张单位入库；选满 3 张将自动收起面板。",
        StageHint: "依次点击高亮的 E9 与 G9 暂放 2 个单位（可先在下方手牌切换单位类型）。",
        SubmitHint: "已就绪！点击右侧「提交 [Enter]」揭晓本回合。",
        ShowHint: "观看双方单位同时落盘，并留意四周空格转化为己方独占领地。",
        CompleteTitle: "第 1 关完成：掌握征召与部署",
        CompleteSummary: "总势力 = 独占领地格分 + 连通单位军势。同回合、同岛内的己方落点必须至少隔一格，所以每回合都要提前布局！");

    private static TutorialLessonSpec BuildLesson2() => new(
        Id: TutorialLessonId.Lesson2ConflictSupport,
        Index: 1,
        Title: "同格冲突与支援对决",
        ShortGoal: "在中央高地 O6 与敌军正面对决，利用友军支援赢得落格权",
        FocusCoord: Coord.Parse("O6"),
        AutoOpenRecruit: false,
        RequiredRecruitPicks: 0,
        TargetCells: [Coord.Parse("O6")],
        Setup: new SimulTutorialSetup(
            MapId: MapId,
            Seed: 10002UL,
            Seats: [(P0, 0), (P1, 1)],
            StartRound: 4,
            StartOrder: [P0, P1],
            InitialStones:
            [
                new(P0, Coord.Parse("N6"), Unit(SimulUnitType.Shieldbearer)),
                new(P0, Coord.Parse("O7"), Unit(SimulUnitType.Shieldbearer)),
                new(P1, Coord.Parse("P6"), Unit(SimulUnitType.Builder)),
                new(P1, Coord.Parse("V9"), Unit(SimulUnitType.Shieldbearer)),
            ],
            InitialHands:
            [
                new(P0, [(Unit(SimulUnitType.Bastion), 1), (Unit(SimulUnitType.Shieldbearer), 2)]),
                new(P1, [(Unit(SimulUnitType.Builder), 2)]),
            ],
            RecruitOffers: [],
            SuppressRelics: true),
        ScriptedRivalPlacements:
        [
            new(Coord.Parse("O6"), Unit(SimulUnitType.Builder)),
        ],
        RecruitHint: string.Empty,
        StageHint: "点击中央高亮格 O6 暂放单位（推荐「要塞」战力 4+2=6；选「盾卫」亦可 2+2=4 稳赢敌方 1+1=2）。",
        SubmitHint: "点击「提交 [Enter]」，迎接与对手在 O6 的同格冲突！",
        ShowHint: "观看冲突演出：双剑预兆 → 镜头拉近 → 支援脉冲 → 战力碾压击飞敌军。",
        CompleteTitle: "第 2 关完成：掌握同格冲突",
        CompleteSummary: "多名玩家同时选中同一格时触发冲突：战力 = 基础战力 + 回合初气边友军支援（高者胜、平手掷 d6），胜者独占该格。");

    private static TutorialLessonSpec BuildLesson3() => new(
        Id: TutorialLessonId.Lesson3CaptureScore,
        Index: 2,
        Title: "围杀提子与领地制胜",
        ShortGoal: "同时封死 O4 与 O7 最后两口气，合围提掉敌方 2 子棋串",
        FocusCoord: Coord.Parse("O5"),
        AutoOpenRecruit: false,
        RequiredRecruitPicks: 0,
        TargetCells: [Coord.Parse("O4"), Coord.Parse("O7")],
        Setup: new SimulTutorialSetup(
            MapId: MapId,
            Seed: 10003UL,
            Seats: [(P0, 0), (P1, 1)],
            StartRound: 4,
            StartOrder: [P0, P1],
            InitialStones:
            [
                new(P1, Coord.Parse("O5"), Unit(SimulUnitType.Shieldbearer)),
                new(P1, Coord.Parse("O6"), Unit(SimulUnitType.Builder)),
                new(P1, Coord.Parse("V9"), Unit(SimulUnitType.Shieldbearer)),
                new(P0, Coord.Parse("N5"), Unit(SimulUnitType.Builder)),
                new(P0, Coord.Parse("N6"), Unit(SimulUnitType.Shieldbearer)),
                new(P0, Coord.Parse("P5"), Unit(SimulUnitType.Shieldbearer)),
                new(P0, Coord.Parse("P6"), Unit(SimulUnitType.Builder)),
            ],
            InitialHands:
            [
                new(P0, [(Unit(SimulUnitType.Shieldbearer), 2), (Unit(SimulUnitType.Watchtower), 1)]),
                new(P1, [(Unit(SimulUnitType.Builder), 2)]),
            ],
            RecruitOffers: [],
            SuppressRelics: true),
        ScriptedRivalPlacements:
        [
            new(Coord.Parse("W9"), Unit(SimulUnitType.Builder)),
        ],
        RecruitHint: string.Empty,
        StageHint: "敌方 O5–O6 仅剩最后 2 口气！依次点击高亮格 O4 与 O7 形成合围。",
        SubmitHint: "合围已布下！点击「提交 [Enter]」执行围杀提子！",
        ShowHint: "观看围杀施压脉冲与敌军错开坍塌消散，空地立刻转化为己方势力。",
        CompleteTitle: "新手引导全部通关！",
        CompleteSummary: "你已掌握「盲盒征召、隔格部署、同格冲突与围杀提子」全部核心玩法。更多多子协同、信物插槽与地形修正可随时在「玩法图鉴」查阅。");
}
