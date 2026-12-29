using System.Diagnostics;
using System.Text.Json;
using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel.TrainingApp.Combat;
using GameCoreLib.Headless;
using static GameAi.EconomyModel.TrainingApp.Learning.NeonExperiment;
using GameAi.BuildOrder;
using GameAi.EconomyModel.Game;
using GameAi.EconomyModel.Validation;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Entity;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Compares controlled prior histories at exactly the same visible oil-field decision.</summary>
internal static class MemoryStudy
{
    /// <summary>Measures real branch effects and verifies resumed history against a second replay.</summary>
    internal static void Run(string path, CancellationToken token)
    {
        DecisionTrials.VerifyFog(new("ambush", Factions[0], 99123, 120, 0), token, true);
        Parallel.ForEach(Factions, new ParallelOptions { MaxDegreeOfParallelism = 3, CancellationToken = token }, faction =>
        {
            var episode = new CombatEpisode("camp", faction, 82021 + Array.IndexOf(Factions, faction), 1200, 1);
            var match = Start(episode);
            int extractor = GameEconomyDefinitions.Capture(faction).Roles[BuildOrderRoles.OilExtractor];
            for (int n = 0; n < 2; n++)
                match.State.Map.AddEntity(CompositionScenarioSetup.Building(extractor, 65, 38 + 12 * n, 8700 + n, 2));
            Advance(match, 320, token);
            var fork = match.CaptureFork();
            var baseline = Play(fork(null));
            var destination = baseline.first.Destination;
            var rows = new List<object>();
            foreach (string scenario in new[] { "growth", "losses", "reopened" })
            {
                var branch = fork(null);
                var history = DecisionTrials.Manager<CombatManager>(branch).Learning.Memory;
                history.Enabled = true;
                history.Observe(100, scenario == "growth" ? 2 : 8, 0, 0);
                history.Observe(300, 4, 1, 0);
                history.Record(destination, 100, -1, "attack", baseline.first.Target);
                history.Record(destination, 280, -1, "blocked", baseline.first.Target);
                if (scenario == "reopened") history.Record(destination, 310, 1, "raid", baseline.first.Target);
                var replay = branch.CaptureFork();
                var a = Play(branch);
                var b = Play(replay(null));
                if (a.end.Hash != b.end.Hash || a.first.Target != b.first.Target || a.menu != baseline.menu)
                    throw new InvalidDataException("History replay failed.");
                double gain = DecisionTrials.Utility(a.end) - DecisionTrials.Utility(baseline.end);
                rows.Add(new { scenario, a.first.Target, a.end, gain });
                Console.WriteLine($"{faction} {scenario} switched={baseline.first.Target != a.first.Target} gain={gain:F3}");
            }
            Write(path, $"{faction}.json", new { baseline.first.Target, baseline.end, rows });

            /// <summary>Captures the first actual ranked choice and a thirty-two-second follow-up.</summary>
            (CombatChoice first, Position end, string menu) Play(HeadlessMatch game)
            {
                CombatChoice? first = null;
                string menu = "";
                var combat = DecisionTrials.Manager<CombatManager>(game);
                combat.DecisionObserver = (choices, i) =>
                {
                    if (first != null) return;
                    first = choices[i];
                    menu = ExperienceStore.Digest(DecisionTrials.Describe(choices));
                };
                Advance(game, 960, token);
                return (first ?? throw new InvalidDataException("No attack."), DecisionTrials.Read(game), menu);
            }
        });
    }
}
