using System.Collections.Immutable;
using System.Diagnostics;
using System.Text;
using Siege.Core.Batch;
using Siege.Core.Board;
using Siege.Core.Board.Maps;
using Siege.Core.Determinism;
using Siege.Core.PieceRelics;
using Siege.Core.Simul;
using Siege.Sim.Cli;

namespace Siege.Sim.Simul;

/// <summary>
/// 新玩法（同时决策，simul-a J5）的全 AI 跑局入口：<c>Siege.Sim simul</c>。每名玩家都用 <see cref="SimulGreedyAi"/>，
/// 日志逐回合写结算顺位、各家部署、冲突（战力构成与骰点）、围杀分步、本回合势力，最后写终局原因与名次。
/// simul-b 起另写信物：落位与预告、顺位形成过程（军旗调序）、AI 换装、揭晓时锁定的每人槽位配置与本回合实际起作用的效果、取得 / 失去 / 退回、冲突里的信物加成。
/// simul-c 起：<c>--carry &lt;件数&gt;</c> 全员按 <see cref="RelicCarryAi.Draw"/> 带入（不读写档案，M8）；<c>--finish</c> 把回合上限设为 <c>--rounds</c>，跑完即按"回合上限"终局；
/// 终局后全员按 <see cref="SimulEndgameAi"/> 走完清算，日志写每人的终局持有、保留、入池、带出、挑选、消失与奖池剩余。
/// </summary>
/// <remarks>
/// "实际起作用"不直接数生效判定（<see cref="SimulHeldRelic.Effective"/>）：望台取回合开始读到的件数（<see cref="SimulFlow.RoundStartWatchtowersOf"/>），
/// 军旗取顺位形成过程里的步数，号令、战鼓、百变取锁定配置里的生效件数（它们按当前 / 锁定的配置读）。
/// </remarks>
internal static class SimulCommand
{
    internal const string Usage =
        "  Siege.Sim simul [--seed <对局种子，十进制或 0x 十六进制，缺省 1>] [--players <人数 2–4>] [--map <link:地图种子:人数，只开小图，缺省 link:1:<人数>>]"
        + " [--rounds <最多跑几个回合，0 = 跑到终局，缺省 0；也接受 --rounds=N>] [--carry <每人带入件数 0–5，缺省 0，不读写档案>]"
        + " [--finish（跑完 --rounds 即按回合上限终局并走完清算，须给 --rounds）] [--out <日志文件，缺省只写控制台>]";

    /// <summary>入口。<paramref name="args"/> 是子命令之后的原始参数（<c>--key=value</c> 先拆成 <c>--key value</c>，只在本子命令里这样做）。</summary>
    internal static int Run(IEnumerable<string> args, Func<ulong> mapSeedSource, TextWriter console)
    {
        var cli = new CommandLine(SplitEquals(args));
        ulong seed = cli.GetUInt64("seed", 1);
        int? players = cli.Has("players") ? cli.GetInt("players", 0) : null;
        string? mapId = cli.GetOrNull("map");
        int rounds = cli.GetInt("rounds", 0);
        int carry = cli.GetInt("carry", 0);
        bool finish = cli.Flag("finish");
        string? outPath = cli.GetOrNull("out");
        cli.EnsureRecognized();
        if (rounds < 0)
        {
            throw new ArgumentException($"--rounds 须为非负整数（0 = 跑到终局），实际为 {rounds}。");
        }

        if (carry < 0 || carry > RelicKinds.MaxCarried)
        {
            throw new ArgumentException($"--carry 须为 0–{RelicKinds.MaxCarried}，实际为 {carry}。");
        }

        if (finish && rounds == 0)
        {
            throw new ArgumentException("--finish 须同时给出 --rounds（跑完这些回合即终局）。");
        }

        (string resolvedId, int count) = Program.ResolveLinkRequest(mapId, players, "simul", console, mapSeedSource);
        MapData map = MapCatalog.Resolve(resolvedId);
        var log = new StringBuilder();
        Play(map, new GameSeed(seed), count, rounds, carry, finish, line =>
        {
            console.WriteLine(line);
            log.AppendLine(line);
        });

        if (outPath is not null)
        {
            string? dir = Path.GetDirectoryName(Path.GetFullPath(outPath));
            if (dir is not null)
            {
                Directory.CreateDirectory(dir);
            }

            File.WriteAllText(outPath, log.ToString(), new UTF8Encoding(false));
        }

        return 0;
    }

    /// <summary>跑一局（最多 <paramref name="rounds"/> 个回合，0 = 跑到终局），逐行写日志，返回对局。不带入、不强制终局。</summary>
    internal static SimulFlow Play(MapData map, GameSeed seed, int players, int rounds, Action<string> write) =>
        Play(map, seed, players, rounds, carry: 0, finish: false, write);

    /// <summary>
    /// 跑一局：全员各带入 <paramref name="carry"/> 件（<see cref="RelicCarryAi.Draw"/>，子流 <c>carry-ai</c>；0 = 不带入、不派生子流）；
    /// <paramref name="finish"/> 时回合上限取 <paramref name="rounds"/>（复用现有回合上限终局，原因记为回合上限）。终局后全员按 AI 规则走完清算并写日志。
    /// </summary>
    internal static SimulFlow Play(MapData map, GameSeed seed, int players, int rounds, int carry, bool finish, Action<string> write)
    {
        ImmutableArray<PlayerId> roster = [.. Enumerable.Range(0, players).Select(i => new PlayerId(i))];
        var options = new SimulOptions
        {
            CarryIn = RelicCarryAi.Draw(seed, roster, carry),
            RoundCap = finish ? rounds : null,
        };
        SimulFlow flow = SimulFlow.Create(map, seed, roster, options);
        flow.PlantPrototype();
        write($"新玩法 地图 {map.Id} 种子 {seed} 人数 {players} 大回合上限 {flow.RoundCap}" + (rounds > 0 ? $" 本次最多跑 {rounds} 回合" : string.Empty));
        write("出生岛 " + string.Join(" ", flow.Players.Select(p => $"{p}:{BirthZoneLabel.Of(flow.BirthZoneOf(p)!.Value)}")));
        foreach ((PlayerId p, RelicLoadout loadout) in options.CarryIn)
        {
            write($"带入 {p} [{loadout}] → 插槽 {SlotsLine(flow.LoadoutOf(p))}");
        }

        while (flow.Phase == SimulPhase.InProgress && (rounds == 0 || flow.Round <= rounds))
        {
            int round = flow.Round;
            write($"== 第 {round} 回合  结算顺位 {string.Join(" > ", flow.Order)}");
            SimulRelicsView atStart = flow.Relics();
            Dictionary<PlayerId, int> watch = flow.Players.ToDictionary(p => p, flow.RoundStartWatchtowersOf);
            if (atStart.OrderFormation is { Steps.IsEmpty: false } formation)
            {
                write($"  顺位形成 {formation}");
            }

            foreach (PlayerId p in flow.Order)
            {
                var clock = Stopwatch.StartNew();
                SimulAiDecision decision = SimulGreedyAi.Play(flow.PublicView(), flow.PrepFor(p));
                clock.Stop();
                write($"  {p} 部署 [{string.Join(", ", decision.Placements.Select(Describe))}]"
                    + $" 征召 [{string.Join(",", decision.Recruited.Select(SimulUnitCatalog.DisplayName))}] 评价 {decision.Evaluated} 次 预期 +{decision.ExpectedGain} AI 耗时 {clock.ElapsedMilliseconds} ms"
                    + (decision.RelicMoves.IsEmpty ? string.Empty : $" 换装 [{string.Join(" ", decision.RelicMoves)}]"));
            }

            SimulRoundReport report = flow.ResolveRound();
            if (!report.RelicsLanded.IsEmpty)
            {
                write($"  信物落位 [{string.Join(", ", report.RelicsLanded.Select(r => $"#{r.Id}{r.Kind.DisplayName()}@{r.Cell.ToNotation()}"))}]");
            }

            if (report.RelicForecast is { } forecast)
            {
                write($"  信物预告 第 {forecast.LandingRound} 回合落位 [{string.Join(", ", forecast.Slots)}]");
            }

            int applied = 0;
            foreach (SimulLoadoutView l in report.Loadouts.Where(l => l.HeldCount > 0))
            {
                int banners = report.OrderFormation?.Steps.Count(s => s.Player == l.Player) ?? 0;
                int[] effects =
                [
                    l.EffectiveOf(RelicKind.WarDrum), l.EffectiveOf(RelicKind.Command), watch[l.Player], l.EffectiveOf(RelicKind.Chameleon), banners,
                ];
                applied += effects.Sum();
                string slots = string.Join(" ", l.Slots.Select(s => (s.IsSafe ? "安" : s.IsTemporary ? "临" : "槽")
                    + (s.RelicId is { } id ? $"#{id}{l.Relic(id).Kind.DisplayName()}" : "-")));
                string list = string.Join(" ", l.List.Select(id => $"#{id}{l.Relic(id).Kind.DisplayName()}"));
                write($"  信物配置 {l.Player} [{slots}] 列表 [{list}] 起作用 战鼓 {effects[0]} 号令 {effects[1]} 望台 {effects[2]} 百变 {effects[3]} 军旗 {effects[4]}");
            }

            foreach (SimulConflict c in report.Conflicts)
            {
                string parts = string.Join("；", c.Entrants.Select(e =>
                {
                    string chain = e.Steps.IsDefaultOrEmpty
                        ? $"基础 {e.BasePower} + 支援 {e.Support}" + (e.RelicBonus != 0 ? $" + 信物 {e.RelicBonus}" : string.Empty)
                        : string.Join(" → ", e.Steps.Select(s => $"{s.Label}({s.Op} {s.Operand}={s.After})"));
                    return $"{e.Player} {SimulUnitCatalog.DisplayName(e.Type)} [{chain}] = {e.Power}";
                }));
                write($"  冲突 {c.Describe()}（{parts}）");
            }

            foreach (SimulEditOutcome e in report.Edits)
            {
                write($"  改造 {e.Player}@{e.ArtisanCell.ToNotation()} {e.Edit}：{(e.Applied ? "生效" : $"作废（{e.VoidReason}）")}");
            }

            foreach (SimulTerraformOutcome t in report.Terraforms)
            {
                write($"  协同改地 {t.Player} {TerraformRecipeName(t.Recipe)} {t.Op}：{(t.Applied ? "生效" : $"作废（{t.VoidReason}）")}");
            }

            foreach (SimulCaptureStep step in report.Captures)
            {
                string who = step.By is { } by ? $"{by} 的顺位" : "孤立自绝";
                write($"  围杀 {who}：" + (step.Removed.IsEmpty ? "无" : $"移除 {step.Removed.Length} 个单位 [{string.Join(", ", step.Removed.Select(DescribeCaptured))}]"));
            }

            if (report.FieldAfter is { } field)
            {
                List<string> fieldItems = [];
                foreach (SimulLineEffect line in field.Lines)
                {
                    fieldItems.Add($"{line.Owner}:{LineKindName(line.Kind)}({line.Start.ToNotation()}-{line.End.ToNotation()})");
                }

                foreach (SimulSanctuaryEffect sanctuary in field.Sanctuaries)
                {
                    fieldItems.Add($"{sanctuary.Owner}:三角圣域({sanctuary.A.ToNotation()},{sanctuary.B.ToNotation()},{sanctuary.C.ToNotation()})");
                }

                foreach (SimulComboEffect combo in field.Combos)
                {
                    fieldItems.Add($"{combo.Owner}:{ComboKindName(combo.Kind)}({combo.Primary.ToNotation()}+{combo.Secondary.ToNotation()})");
                }

                foreach (SimulAuraEffect aura in field.Auras)
                {
                    fieldItems.Add($"{aura.Owner}:{AuraKindName(aura.Kind)}({string.Join("+", aura.Anchors.Select(a => a.ToNotation()))})");
                }

                if (fieldItems.Count > 0)
                {
                    write($"  动态场域 [{string.Join(" ", fieldItems)}]");
                }

                write($"  场域摘要 回合 {round}：连线 {field.Lines.Length} 圣域 {field.Sanctuaries.Length} 组合 {field.Combos.Length} 光环 {field.Auras.Length} 改地生效 {report.Terraforms.Count(t => t.Applied)}");
            }

            write("  势力 " + string.Join(" ", report.Power.Players
                .OrderByDescending(p => p.Total).ThenBy(p => p.Player)
                .Select(p => $"{p.Player}={p.Total}（领地 {p.ScoredTerritory.Length}"
                    + (p.DomainTerritoryBonus > 0 ? $" + 星穹奖 {p.DomainTerritoryBonus}" : string.Empty)
                    + $" + 军势 {p.GroupScore}，单位 {flow.Board.GroupsOf(p.Player).Sum(g => g.Size)}）")));
            int captured = report.Captures.Sum(s => s.Removed.Length);
            string top = string.Join(" ", report.Power.Players.OrderByDescending(p => p.Total).ThenBy(p => p.Player).Take(3).Select(p => $"{p.Player}={p.Total}"));
            foreach (SimulRelicChange change in report.RoundStartRelicChanges.Concat(report.RelicChanges))
            {
                write($"  信物 {change}");
            }

            int relicBoosts = report.Conflicts.Sum(c => c.Entrants.Count(e => e.RelicBonus != 0));
            bool reordered = report.OrderFormation?.Steps.Any(s => s.Moved) ?? false;
            write($"  摘要 回合 {round}：部署 {report.SubmittedCount} 落下 {report.Landed.Length} 冲突 {report.Conflicts.Length} 掷骰 {report.DiceRolled} 围杀移除 {captured} 势力前三 {top}");
            write($"  信物摘要 回合 {round}：落位 {report.RelicsLanded.Length} 取得 {report.RelicChanges.Count(c => c.Change == SimulRelicChangeKind.Acquired)}"
                + $" 失去 {report.RelicChanges.Count(c => c.Change == SimulRelicChangeKind.Lost)} 起作用 {applied} 调序 {(reordered ? "有" : "无")} 冲突信物加成 {relicBoosts} 次");
        }

        if (flow.Result is { } result)
        {
            write($"终局：原因 {result.Reason}，第 {result.Round} 回合；名次 {string.Join(" ", result.Standings.Select(s => $"{s.Rank}.{s.Player}"))}；胜者 {string.Join("、", result.Winners)}");
            WriteEndgame(flow, write);
        }
        else
        {
            write($"未终局：已跑满 --rounds {rounds}，停在第 {flow.Round} 回合的准备阶段。");
        }

        return flow;
    }

    private static string Describe(Placement p) => $"{SimulUnitCatalog.DisplayName(p.Type)}@{p.Coord.ToNotation()}";

    private static string DescribeCaptured(CapturedStone s) => $"{s.Owner}:{SimulUnitCatalog.DisplayName(s.Type)}@{s.Coord.ToNotation()}";

    private static string LineKindName(SimulLineKind kind) => kind switch
    {
        SimulLineKind.ShieldWall => "盾墙",
        SimulLineKind.CrossfireCorridor => "交叉火廊",
        SimulLineKind.BastionLine => "石城防线",
        SimulLineKind.ObeliskLeyline => "双碑气脉",
        SimulLineKind.SpiritForest => "灵脉林阵",
        _ => kind.ToString(),
    };

    private static string ComboKindName(SimulComboKind kind) => kind switch
    {
        SimulComboKind.BeaconBastion => "烽火要塞",
        SimulComboKind.Ironwall => "铁壁阵线",
        SimulComboKind.ForestAmbush => "穿林伏击",
        SimulComboKind.SpiritForest => "灵脉林阵",
        _ => kind.ToString(),
    };

    private static string AuraKindName(SimulAuraKind kind) => kind switch
    {
        SimulAuraKind.VerdantGrove => "生机林域",
        SimulAuraKind.AstrolabeDomain => "星穹领域",
        _ => kind.ToString(),
    };

    private static string TerraformRecipeName(SimulTerraformRecipe recipe) => recipe switch
    {
        SimulTerraformRecipe.DualBuilderBridge => "双筑工架桥",
        SimulTerraformRecipe.DualBuilderRoad => "双筑工开土路",
        SimulTerraformRecipe.TripleBuilderRaise => "三筑工抬高地",
        SimulTerraformRecipe.StoneworkFence => "磐石工程立栅",
        SimulTerraformRecipe.BreachDemolishBridge => "破壁工坊拆桥",
        SimulTerraformRecipe.BreachRaiseCliff => "破壁工坊隆崖",
        SimulTerraformRecipe.DualMagmaForge => "双熔炉焦土碎栅",
        _ => recipe.ToString(),
    };

    /// <summary>终局清算（simul-c J5）：全员按 <see cref="SimulEndgameAi"/> 交完选择，写奖池、每人的去向与一行件数摘要。</summary>
    private static void WriteEndgame(SimulFlow flow, Action<string> write)
    {
        SimulEndgameSession endgame = flow.Endgame ?? throw new InvalidOperationException("对局已结束却没有清算阶段。");
        SimulEndgameAi.Advance(endgame, flow.Players.ToHashSet());
        SimulEndgameReport report = endgame.Report ?? throw new InvalidOperationException("全员按 AI 规则交完选择后清算应已完成。");
        write($"清算 奖池 [{Names(report.Pool)}]");
        foreach (SimulEndgamePlayer p in report.Players)
        {
            string role = p.Role switch
            {
                SimulEndgameRole.Winner => $"胜者第 {p.WinnerRank} 名",
                SimulEndgameRole.Loser => "败者",
                _ => "认输",
            };
            write(p.Role == SimulEndgameRole.Winner
                ? $"  {p.Player} {role} 持有 [{Names(p.Held)}] 带出 [{Names(p.CarriedOut)}] 挑选 [{Names(p.Picked)}] 未带出消失 [{Names(p.Dropped)}]"
                : $"  {p.Player} {role} 持有 [{Names(p.Held)}] 保留 [{Names(p.Retained)}] 入池 [{Names(p.Pooled)}]");
        }

        write($"清算摘要：持有 {report.Players.Sum(p => p.Held.Length)} 保留 {report.Players.Sum(p => p.Retained.Length)} 入池 {report.Pool.Length}"
            + $" 带出 {report.Players.Sum(p => p.CarriedOut.Length)} 未带出消失 {report.Players.Sum(p => p.Dropped.Length)}"
            + $" 挑选 {report.Players.Sum(p => p.Picked.Length)} 奖池剩余消失 {report.Vanished.Length} [{Names(report.Vanished)}]");
    }

    private static string Names(IEnumerable<SimulEndgameRelic> relics) => string.Join(", ", relics);

    private static string SlotsLine(SimulLoadoutView loadout) =>
        string.Join(" ", loadout.Slots.Select(s => $"{(s.IsSafe ? "安" : string.Empty)}{s.Index + 1}:{(s.RelicId is { } id ? loadout.Relic(id).Kind.DisplayName() : "空")}"))
        + (loadout.List.IsEmpty ? string.Empty : $" 列表 [{string.Join(",", loadout.List.Select(id => loadout.Relic(id).Kind.DisplayName()))}]");

    /// <summary>把 <c>--key=value</c> 拆成 <c>--key value</c>（只在本子命令里），其余原样。</summary>
    private static IEnumerable<string> SplitEquals(IEnumerable<string> args)
    {
        foreach (string arg in args)
        {
            int eq = arg.IndexOf('=', StringComparison.Ordinal);
            if (arg.StartsWith("--", StringComparison.Ordinal) && eq > 2)
            {
                yield return arg[..eq];
                yield return arg[(eq + 1)..];
            }
            else
            {
                yield return arg;
            }
        }
    }
}
