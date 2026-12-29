using System.Diagnostics;
using System.Text.Json;
using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel.TrainingApp.Combat;
using GameCoreLib.Headless;
using static GameAi.EconomyModel.TrainingApp.Learning.NeonExperiment;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Replays the published development failures without exposing them to a trainer.</summary>
internal static class RegressionTrace
{
    /// <summary>Keeps accepted orders separate from model choices that did not issue orders.</summary>
    private sealed record Decision(int Tick, Option[] Menu, int Selected);

    /// <summary>Checks uninterrupted replay and records both menus at the first discrepancy.</summary>
    internal static void Run(string output, CancellationToken token)
    {
        foreach (var item in NeonLeague.Schedule("screen").Where(c => c.Seed is 41009 or 41017))
        {
            var a = Replay(false);
            var b = Replay(true);
            var ticks = a.orders.Keys.Union(b.orders.Keys).Order();
            int first = ticks.FirstOrDefault(t => !(a.orders.GetValueOrDefault(t) ?? [])
                .SequenceEqual(b.orders.GetValueOrDefault(t) ?? []), -1);
            ulong[] expected = item.Seed == 41009 ? [15578988074075664493, 13661968496759254406]
                : [1417382743774170073, 2643141953866922682];
            Write(output, $"regression-{item.Seed}.json", new { item, first, expected,
                Matches = a.end.Hash == expected[0] && b.end.Hash == expected[1],
                Reference = new { a.end, a.orders, a.decisions }, Candidate = new { b.end, b.orders, b.decisions } });
            Console.WriteLine($"{item.Seed} first order difference {first}, hashes {a.end.Hash}, {b.end.Hash}");

            /// <summary>Starts twice with the exact catalog IDs used in the original screen.</summary>
            (Position end, Dictionary<int, List<string>> orders, List<Decision> decisions) Replay(bool changed)
            {
                string? previous = null;
                for (int repeat = 0; ; repeat++)
                {
                    var orders = new Dictionary<int, List<string>>();
                    var decisions = new List<Decision>();
                    var trace = new LeagueObserver();
                    trace.Order = (tick, command) =>
                    {
                        if (!orders.ContainsKey(tick)) orders[tick] = [];
                        orders[tick].Add(JsonSerializer.Serialize(command));
                    };
                    var match = NeonLeague.Create(item, false, changed ? "current" : NeonPlayerAiFactory.FactoryId, trace);
                    DecisionTrials.Manager<CombatManager>(match).DecisionObserver = (choices, i) =>
                        decisions.Add(new(match.CurrentTick, DecisionTrials.Describe(choices), i));
                    Advance(match, item.Ticks, token);
                    var end = DecisionTrials.Read(match);
                    string digest = JsonSerializer.Serialize(new { orders, decisions, end });
                    if (repeat > 0)
                    {
                        if (digest != previous) throw new InvalidDataException("Divergent development replay.");
                        return (end, orders, decisions);
                    }
                    previous = digest;
                }
            }
        }
    }
}
