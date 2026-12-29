using System.Diagnostics;
using System.Text.Json;
using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel.TrainingApp.Combat;
using GameCoreLib.Headless;
using static GameAi.EconomyModel.TrainingApp.Learning.NeonExperiment;
using GameAi.EconomyModel.Validation;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Records the no-critic validation selection separately from tactical and league evidence.</summary>
internal sealed record Selection(string Name, double Loss, double ReferenceLoss, int Correct, int ReferenceCorrect,
    int Validation, int Training, string Data);

/// <summary>Compares frozen hidden layers and full combat fits on exactly the same examples.</summary>
internal static class CombatStudy
{
    /// <summary>Reproduces the legacy exploration experiment, then tests the selected model without exploration.</summary>
    internal static void Run(string[] args, CancellationToken token)
    {
        var options = TrainingArguments.Parse(args, ["--data", "--output", "--seconds", "--value", "--bundle"],
            "--output", "--data", "--value", "--bundle");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(Seconds(options)));
        var source = NeonModelBundle.LoadEmbedded();
        NeonLeague.Register(source, source, NeonModelBundle.Load(options["--bundle"]));
        var path = options["--output"];
        ExperimentDirectory.Create(path);
        Fit(path, ExperienceStore.Load(options["--data"]), source, NeonValueNetwork.Load(options["--value"]), limit.Token);
        ExplorationAudit.Run(path, limit.Token);
        var selected = NeonModelBundle.Load(Path.Combine(path, "bundle.json"));
        CombatContinuation.Replay(path, source, selected.CombatModel!, limit.Token);
    }

    /// <summary>Uses the reference as the initial point and permits only no-critic models to advance.</summary>
    internal static Selection Fit(string path, Experience[] data, NeonModelBundle source, NeonValueNetwork? value,
        CancellationToken token)
    {
        var timer = Stopwatch.StartNew();
        string digest = ExperienceStore.Digest(data);
        var rows = data.Select(r => r.Trial).Where(t => t.Preference != 0).ToArray();
        var validation = Pairs(1, false);
        var control = Pairs(0, false);
        if (validation.Length == 0 || control.Length == 0) throw new InvalidDataException("Need both partitions.");
        var start = source.CombatModel!;
        var metrics = new List<object>();
        var baseline = Measure(start, "reference", 0);
        NeuralCombatModel? best = null;
        Selection? selection = null;
        var tasks = from width in new[] { 48, 96 } where width >= start.HiddenUnits
                    from seed in new[] { 121315, 121316, 121317 }
                    from critic in value == null ? new[] { false } : new[] { false, true }
                    from full in new[] { false, true }
                    select (width, seed, critic, full);
        var corrected = value == null ? control : Pairs(0, true);
        // All workers get immutable examples and private optimizer state. Preserve the serial tie-break order.
        var fits = tasks.AsParallel().AsOrdered().WithDegreeOfParallelism(4).WithCancellation(token).Select(task =>
        {
            var (width, seed, critic, full) = task;
            var weights = width == start.HiddenUnits ? start.CopyWeights()
                : NeonWideModels.Widen(start.CopyWeights(), start.HiddenUnits, width, seed);
            if (width != start.HiddenUnits && full && !critic)
            {
                var initial = new NeuralCombatModel(width, weights, seed);
                if (rows.SelectMany(t => t.Choices).Any(c => initial.Score(c.Features) != start.Score(c.Features)))
                    throw new InvalidDataException("Unequal starting scores.");
            }
            var pairs = critic ? corrected : control;
            string name = $"{(full ? "adam" : "output")}-{width}-{seed}-{(critic ? "critic" : "control")}";
            var watch = Stopwatch.StartNew();
            var optimizer = full ? CombatAdam.Fit(weights, width, pairs, validation, seed, token) : null;
            var learned = optimizer?.Weights ?? PreferenceFit.Train(weights, width, pairs, seed, token);
            return (name, critic, model: new NeuralCombatModel(width, learned, seed), optimizer, ms: watch.Elapsed.TotalMilliseconds);
        }).ToArray();
        foreach (var (name, critic, model, optimizer, ms) in fits)
        {
            var result = Measure(model, name, ms);
            if (optimizer != null) ExperienceStore.Save(Path.Combine(path, name + ".adam.json"), optimizer);
            model.Save(Path.Combine(path, name + ".json"));
            if (!critic && (selection == null || result.loss < selection.Loss))
            {
                best = model;
                selection = new(name, result.loss, baseline.loss, result.correct, baseline.correct,
                    validation.Length, control.Length, digest);
            }
        }
        CombatContinuation.Save(path, source, best!);
        Write(path, "comparison.json", new { metrics, Seconds = timer.Elapsed.TotalSeconds, selection });
        ExperienceStore.Save(Path.Combine(path, "selection.json"), selection);
        Console.WriteLine(selection);
        return selection!;

        /// <summary>Uses the sign of measured outcomes, never a critic-generated label.</summary>
        Preference[] Pairs(int family, bool critic) => rows.Where(t => t.Episode.MapFamily == family)
            .Select(t => new Preference(t.Choices[t.Selected].Features, t.Choices[t.Alternative!.Value].Features,
                t.Preference, !critic ? 0 : .1 * (value!.Predict(t.Reference[0].State) - value.Predict(t.Changed[0].State)))).ToArray();

        /// <summary>Counts lost reference successes as well as overall ranking accuracy.</summary>
        (double loss, int correct) Measure(NeuralCombatModel model, string name, double ms)
        {
            double loss = CombatAdam.Loss(model.CopyWeights(), model.HiddenUnits, validation);
            int correct = validation.Count(p => (model.Score(p.First) - model.Score(p.Second)) * p.Return > 0);
            int lost = validation.Count(p => p.Return > 0 && model.Score(p.First) < model.Score(p.Second));
            metrics.Add(new { name, loss, correct, lost, ms, Useful = control.Length });
            return (loss, correct);
        }
    }
}
