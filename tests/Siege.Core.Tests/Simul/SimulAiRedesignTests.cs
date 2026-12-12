using System.Text.RegularExpressions;
using Siege.Core.Board;
using Siege.Core.Board.Maps;
using Siege.Core.Determinism;
using Siege.Core.Simul;
using Siege.Sim.Simul;
using static Siege.Core.Tests.Simul.SimulFixtures;

namespace Siege.Core.Tests.Simul;

/// <summary>openspec/changes/simul-unit-redesign —— 阶段 2.1/2.3：新玩法贪心 AI 确定性、多子联动/改地意识与日志记录。</summary>
public sealed class SimulAiRedesignTests
{
    [Fact]
    public void 新玩法AI同种子确定性且零额外随机并在6回合内凑出多子联动或改地()
    {
        static (SimulFlow Flow, List<SimulAiDecision> Decisions, List<string> Lines) RunSix()
        {
            var lines = new List<string>();
            SimulFlow flow = SimulCommand.Play(MapCatalog.Resolve("link:1:2"), new GameSeed(1), 2, 6, lines.Add);
            var decisions = flow.Reports
                .SelectMany(r => r.Batches.Select(b => new SimulAiDecision(b.Player, [], b.Placements, 0, 0)))
                .ToList();
            return (flow, decisions, lines);
        }

        static string Normalize(List<string> lines) =>
            Regex.Replace(string.Join("\n", lines), @"AI 耗时 \d+ ms", "AI 耗时 <ms>");

        (SimulFlow a, _, List<string> la) = RunSix();
        (SimulFlow b, _, List<string> lb) = RunSix();

        Assert.Equal(Normalize(la), Normalize(lb));
        Assert.Equal(a.Board.Serialize(), b.Board.Serialize());
        Assert.True(a.Phase is SimulPhase.InProgress or SimulPhase.Ended);

        bool triggeredSynergyOrTerraform = a.Reports.Any(r =>
            !r.Terraforms.IsEmpty
            || (r.FieldAfter is { } f && (!f.Lines.IsEmpty || !f.Sanctuaries.IsEmpty || !f.Combos.IsEmpty || !f.Auras.IsEmpty)));
        Assert.True(triggeredSynergyOrTerraform, "AI 在 6 回合内应能凑出至少一处多子场域效应或永久改地。");

        string fullLog = string.Join("\n", la);
        Assert.Contains("盾卫", fullLog, StringComparison.Ordinal);
        Assert.DoesNotContain("棋盘", fullLog, StringComparison.Ordinal);
        Assert.DoesNotContain("棋子", fullLog, StringComparison.Ordinal);
    }

    [Fact]
    public void AI征召按新玩法品质与基础战力优先()
    {
        SimulFlow flow = SimulFlow.Create(MapCatalog.Resolve("link:1:2"), new GameSeed(7), PlayersOf(2));
        flow.PlantPrototype();

        // 从初始第 1 回合开始打完 1 轮，验证 AI 选取的候选在面板候选中具备最高（或并列最高）品质档。
        SimulPrep prep = flow.PrepFor(P0);
        SimulAiDecision decision = SimulGreedyAi.Play(flow.PublicView(), prep);
        Assert.True(decision.Recruited.Length > 0);
        var panel = prep.Panel();
        int maxRarity = panel.Candidates.Max(c => (int)SimulUnitCatalog.RarityOf(SimulUnitCodec.FromCarrier(c.Type)));
        int pickedMax = decision.Recruited.Max(t => (int)SimulUnitCatalog.RarityOf(SimulUnitCodec.FromCarrier(t)));
        Assert.Equal(maxRarity, pickedMax);
    }
}
