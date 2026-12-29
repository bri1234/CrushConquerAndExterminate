using System.Diagnostics;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel.TrainingApp.Combat;
using GameCoreLib.SpriteFiles;
using static GameAi.EconomyModel.TrainingApp.Learning.NeonExperiment;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Compares continued combat heads on identical cached legal choices and frozen companions.</summary>
internal static class CombatContinuation
{
    /// <summary>Uses the validation family alone for checkpoint selection. Replays known failures afterwards.</summary>
    internal static void Run(string output, Dictionary<string, string> options, CancellationToken token)
    {
        if (!bool.TryParse(options.GetValueOrDefault("--replay", "true"), out bool replay))
            throw new ArgumentException("Expected true or false for --replay.");
        var trials = DecisionTrials.Load(options["--data"]);
        var value = NeonValueNetwork.Load(options["--value"]);
        var source = NeonModelBundle.LoadEmbedded();
        var deployed = source.CombatModel!;
        var start = options.TryGetValue("--model", out string? file) ? NeuralCombatModel.Load(file) : deployed;
        if (start.InputCount != NeuralCombatModel.FeatureCount || start.HiddenUnits is not (48 or 96))
            throw new InvalidDataException("Expected a current 48 or 96 unit combat checkpoint.");

        var training = Pairs(0);
        var validation = Pairs(1);
        if (validation.Length == 0) throw new InvalidDataException("No validation preferences.");
        var timer = Stopwatch.StartNew();
        var results = new List<object>();
        NeuralCombatModel? best = null;
        double bestLoss = double.PositiveInfinity;
        Evaluate(deployed, false);
        foreach (int width in new[] { 48, 96 }.Where(w => w >= start.HiddenUnits))
        {
            foreach (int seed in new[] { 121315, 121316, 121317 })
            {
                double[] weights = width == start.HiddenUnits ? start.CopyWeights()
                    : NeonWideModels.Widen(start.CopyWeights(), start.HiddenUnits, width, seed);
                var initial = new NeuralCombatModel(width, weights, seed);
                if (trials.SelectMany(t => t.Choices).Any(c => initial.Score(c.Features) != start.Score(c.Features)))
                    throw new InvalidDataException("Continuation changed the starting scores.");
                var model = new NeuralCombatModel(width, PreferenceFit.Train(weights, width, training, seed, token), seed);
                model.Save(Path.Combine(output, $"combat-{width}-{seed}.json"));
                Evaluate(model, true);
            }
        }
        Save(output, source, best!);
        Write(output, "fit.json", new { Training = training.Length, Validation = validation.Length,
            Seconds = timer.Elapsed.TotalSeconds, ReplayRequested = replay, results, SelectedWidth = best!.HiddenUnits, best.Seed,
            Value = Hash(options["--value"]), Start = file is null ? source.Id : Hash(file) });
        if (replay) Replay(output, source, best, token);

        /// <summary>Only use the offline critic as a limited correction, never to reverse an observed preference.</summary>
        Preference[] Pairs(int family) => trials.Where(t => t.Episode.MapFamily == family && t.Preference != 0)
            .Select(t => new Preference(t.Choices[t.Selected].Features, t.Choices[t.Alternative!.Value].Features,
                t.Preference, .1 * (value.Predict(t.Reference[0].State) - value.Predict(t.Changed[0].State)))).ToArray();

        /// <summary>Ranks by held-out return-weighted log loss before observing any regression exercises.</summary>
        void Evaluate(NeuralCombatModel model, bool candidate)
        {
            var margins = validation.Select(p => (p.Return, Margin: Math.Sign(p.Return) *
                (model.Score(p.First) - model.Score(p.Second)))).ToArray();
            double loss = margins.Average(m => Math.Abs(m.Return) * Math.Log(1 + Math.Exp(Math.Clamp(-m.Margin, -40, 40))));
            results.Add(new { model.HiddenUnits, model.Seed, candidate, loss, Correct = margins.Count(m => m.Margin > 0) });
            if (candidate && loss < bestLoss) { bestLoss = loss; best = model; }
        }
    }

    /// <summary>Writes a complete training bundle while retaining the other five policies.</summary>
    internal static void Save(string output, NeonModelBundle source, NeuralCombatModel combat)
    {
        source.EconomyModel.Save(Path.Combine(output, "economy.json"));
        source.StrategyModel.Save(Path.Combine(output, "strategy.json"));
        combat.Save(Path.Combine(output, "combat.json"));
        source.CompositionModel!.Save(Path.Combine(output, "composition.json"));
        source.ExplorationModel!.Save(Path.Combine(output, "exploration.json"));
        source.PlacementModel!.Save(Path.Combine(output, "placement.json"));
        NeonWideModels.Manifest(output);
    }

    /// <summary>Runs development regressions with the previously exposed seeds. These cases are never release evidence.</summary>
    internal static void Replay(string output, NeonModelBundle source, NeuralCombatModel candidate, CancellationToken token,
        NeonModelBundle? control = null)
    {
        var bundle = NeonModelBundle.Load(Path.Combine(output, "bundle.json"));
        if (!bundle.CombatModel!.CopyWeights().SequenceEqual(candidate.CopyWeights()))
            throw new InvalidDataException("Replay checkpoint does not match the candidate.");
        var cases = new List<CombatEpisode>();
        foreach (var faction in Factions)
        {
            int seed = 23250101 + Array.IndexOf(Factions, faction) * 10;
            cases.Add(new("reengage", faction, seed + 100, 1200, 3));
            cases.Add(new("ambush", faction, seed + 5, 800, 3));
            cases.Add(new("defense", faction, seed + 2, 1200, 3));
            cases.Add(new("retreat", faction, seed + 1, 1200, 3));
            cases.Add(new("attack", faction, seed, 1200, 3));
            if (faction == GameSpriteFaction.Ashborn) cases.Add(new("opening", faction, seed + 4, 60000, 3));
        }
        // The global factory catalog supports concurrent reads only after registration has finished.
        NeonModelBundle[] policies = control == null ? [source, bundle] : [source, bundle, control];
        var schedule = cases.SelectMany(episode => policies
            .Select(models => (episode, models, Scenario: new CombatScenario()))).ToArray();
        Parallel.ForEach(schedule, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = token }, item =>
        {
            var (episode, models, scenario) = item;
            var run = scenario.Run(episode, models.CombatModel!, models, false, null, token);
            string label = models == source ? "reference" : models == bundle ? "candidate" : "control";
            Write(output, $"{label}-{episode.Seed}.json", new { episode, run.Passed, run.FirstRetreatTick,
                run.RetreatDistance, run.FirstAttackTick, run.FirstDefenseTick, run.RejectedCommands, run.Actions, run.BalanceChanges,
                run.Match.CompletedTicks, run.Match.StateHash, run.Match.AiFailures, run.Match.Players });
            Console.WriteLine($"{label} {episode.Faction} {episode.Kind} passed={run.Passed}");
        });
    }
}
