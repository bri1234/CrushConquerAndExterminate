using System.Diagnostics;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Models;
using static GameAi.EconomyModel.TrainingApp.Learning.NeonExperiment;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Trains on opening and conditional preferences, selecting only protected checkpoints.</summary>
internal static class SequenceFit
{
    /// <summary>Keeps opening and follow-up validation scores separate in every comparison.</summary>
    private sealed record Metrics(string Name, double Loss, int Opening, int Follow, int Violations, int Constraints);

    /// <summary>Selects on held-out tree comparisons alone. Both models in a pair share the same learned encoder.</summary>
    internal static (Selection Fit, bool Retained) Fit(string path, SequencePair[] rows, Preference[] rehearsal,
        NeonModelBundle source, CancellationToken token)
    {
        var timer = Stopwatch.StartNew();
        var train = rows.Where(p => p.Setup.Match.Family == 0).ToArray();
        var validation = rows.Where(p => p.Setup.Match.Family == 1).ToArray();
        if (new[] { train, validation }.Any(group => !group.Any(p => p.Opening) || !group.Any(p => !p.Opening)))
            throw new InvalidDataException("Opening and follow-up comparisons are required in both partitions.");
        var pairs = train.Select(Example).ToArray();
        var held = validation.Select(Example).ToArray();
        var original = source.CombatModel!;
        var baseline = Measure("reference", original, []);
        var scores = new List<Metrics> { baseline };
        var results = new List<(Metrics Score, NeuralCombatModel Model)>();
        foreach (int seed in new[] { 161701, 161702, 161703 })
        {
            const int width = 96;
            var start = original.HiddenUnits == width ? original.CopyWeights()
                : NeonWideModels.Widen(original.CopyWeights(), original.HiddenUnits, width, seed);

            // Increase variation in the added features only. Their initial output weights are zero.
            int stride = original.InputCount + 1;
            for (int i = original.HiddenUnits * stride; i < width * stride; i++) start[i] *= 3;
            var floors = TacticalRetention.Floors(start, width, rehearsal);
            var learned = PreferenceFit.Train(start, width, pairs, seed, token);
            var raw = new NeuralCombatModel(width, learned, seed);
            scores.Add(Measure($"raw-{seed}", raw, floors));
            raw.Save(Path.Combine(path, $"raw-{seed}.json"));
            var rehearsed = PreferenceFit.Train(start, width, pairs, seed, token,
                weights => TacticalRetention.Rehearse(weights, floors));
            var model = new NeuralCombatModel(width, TacticalRetention.Protect(rehearsed, start, floors, token), seed);
            var score = Measure($"protected-{seed}", model, floors);
            scores.Add(score);
            results.Add((score, model));
        }
        var best = results.Where(r => r.Score.Violations == 0)
            .OrderByDescending(r => r.Score.Opening >= baseline.Opening && r.Score.Follow >= baseline.Follow)
            .ThenBy(r => r.Score.Loss).First();
        var fit = new Selection(best.Score.Name, best.Score.Loss, baseline.Loss, best.Score.Opening + best.Score.Follow,
            baseline.Opening + baseline.Follow, held.Length, pairs.Length, ExperienceStore.Digest(rows));
        CombatContinuation.Save(path, source, best.Model);
        Write(path, "fit.json", new { fit, Opening = validation.Count(p => p.Opening),
            Follow = validation.Count(p => !p.Opening), scores, Seconds = timer.Elapsed.TotalSeconds });
        Console.WriteLine(fit);
        return (fit, best.Score.Opening >= baseline.Opening && best.Score.Follow >= baseline.Follow);

        /// <summary>Transfers only observable features and measured signed outcomes into the optimizer.</summary>
        static Preference Example(SequencePair p) => new(p.Choice.Original.Features, p.Choice.Alternative.Features, p.Return);

        /// <summary>Counts only strict wins, including ties as errors.</summary>
        Metrics Measure(string name, NeuralCombatModel model, RankingFloor[] floors)
        {
            var weights = model.CopyWeights();
            int opening = 0, follow = 0;
            foreach (var row in validation)
            {
                double margin = model.Score(row.Choice.Original.Features) - model.Score(row.Choice.Alternative.Features);
                if (margin * row.Return <= 0) continue;
                if (row.Opening) opening++;
                else follow++;
            }
            return new(name, CombatAdam.Loss(weights, model.HiddenUnits, held), opening, follow,
                floors.Count(f => TacticalRetention.Margin(weights, f) < f.Minimum - 1e-8), floors.Length);
        }
    }
}
