using System.Diagnostics;
using System.Text.Json;
using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel.TrainingApp.Combat;
using GameCoreLib.Headless;
using static GameAi.EconomyModel.TrainingApp.Learning.NeonExperiment;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Measures the old sampler separately from guarded exploration on the same starts.</summary>
internal static class ExplorationAudit
{
    /// <summary>Captures accepted orders, including whether a changed choice actually reached the engine.</summary>
    private sealed record Sample(int Seed, bool Swapped, int Rate, int Decisions, int Eligible, int Attempts,
        int Changes, string Orders, double? Result, int Damage);

    /// <summary>Tests the deterministic controller first. Legacy ten percent is diagnostic only.</summary>
    internal static void Run(string output, CancellationToken token)
    {
        var rows = NeonLeague.Schedule("explore").AsParallel().AsOrdered().WithDegreeOfParallelism(4)
            .WithCancellation(token).SelectMany(item => new[] { false, true }.SelectMany(swapped =>
                new[] { 0, 10, 15, 25 }.Select(rate => Play(item, swapped, rate, token)))).ToArray();
        var summary = rows.GroupBy(r => r.Rate).Select(g =>
        {
            var paired = g.Zip(rows.Where(r => r.Rate == 0)).ToArray();
            return new { Rate = g.Key, Decisions = g.Sum(r => r.Decisions), Eligible = g.Sum(r => r.Eligible),
                Attempts = g.Sum(r => r.Attempts), Changes = g.Sum(r => r.Changes),
                ChangedOrders = paired.Count(p => p.First.Orders != p.Second.Orders),
                ChangedResults = paired.Count(p => p.First.Result != p.Second.Result),
                DamageChanges = paired.Count(p => p.First.Damage != p.Second.Damage) };
        }).ToArray();
        Write(output, "exploration-audit.json", new { summary, rows });
        foreach (var row in summary) Console.WriteLine(row);
    }

    /// <summary>Samples another legal action with annealing after repeated eligible choices.</summary>
    private static Sample Play(LeagueCase item, bool swapped, int rate, CancellationToken token)
    {
        var orders = new List<string>();
        var trace = new LeagueObserver { Order = (tick, cmd) => orders.Add(JsonSerializer.Serialize(new { tick, cmd })) };
        var match = NeonLeague.Create(item, swapped, "current", trace);
        var combat = DecisionTrials.Manager<CombatManager>(match);
        var random = new Random(item.Seed);
        int decisions = 0, eligible = 0, attempts = 0, changes = 0;
        combat.DecisionOverride = (choices, selected) =>
        {
            decisions++;
            bool legacy = rate == 10;
            bool draw = legacy && random.Next(10) == 0;
            if (choices[selected].Action is CombatAction.Retreat or CombatAction.Defend) return selected;
            var options = Enumerable.Range(0, choices.Count).Where(i => legacy
                ? combat.LastScores[i] >= combat.LastScores[selected] - 1
                : i != selected && choices[i].Action is not (CombatAction.Continue or CombatAction.Retreat)
                    && (choices[i].Action != choices[selected].Action || choices[i].Target != choices[selected].Target)
                    && (combat.LastScores[i] >= combat.LastScores[selected] - 3 ||
                        choices[i].Action == CombatAction.AttackUnit && choices[i].Features[CombatFeatures.LocalPowerShare] >= .5))
                .OrderByDescending(i => combat.LastScores[i]).Take(3).ToArray();
            if (options.Any(i => i != selected)) eligible++;
            if (legacy ? !draw : options.Length == 0 || random.NextDouble() >= Probability(rate, eligible))
                return selected;
            attempts++;
            int next = options[random.Next(options.Length)];
            if (next != selected) changes++;
            return next;
        };
        Advance(match, item.Ticks, token);
        var result = DecisionTrials.Read(match);
        if (trace.Conflict || trace.Illegal != 0) throw new InvalidDataException("Unsafe exploration.");
        return new(item.Seed, swapped, rate, decisions, eligible, attempts, changes, ExperienceStore.Digest(orders),
            result.Outcome, trace.Damage);
    }

    /// <summary>Halves the initial sampling rate after twenty eligible decisions.</summary>
    internal static double Probability(int rate, int previous) => rate / (100.0 * (1 + previous / 20.0));
}
