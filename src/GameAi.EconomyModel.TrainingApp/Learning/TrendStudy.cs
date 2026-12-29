using System.Diagnostics;
using System.Text.Json;
using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel.TrainingApp.Combat;
using GameCoreLib.Headless;
using static GameAi.EconomyModel.TrainingApp.Learning.NeonExperiment;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Evaluates temporal features on an independent family with equal influence per completed game.</summary>
internal static class TrendStudy
{
    /// <summary>Resumes unfinished simulation and compares matched fits on the same cached frames.</summary>
    internal static void Run(string[] args, CancellationToken token)
    {
        var options = TrainingArguments.Parse(args, ["--data", "--output", "--seconds"], "--output", "--data");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(Seconds(options)));
        var source = NeonModelBundle.LoadEmbedded();
        var builds = NeonLeague.Register(source, source, source);
        var path = options["--output"];
        Directory.CreateDirectory(path);
        string id = ExperienceStore.Digest(new { source.Id, builds });
        string stamp = Path.Combine(path, "build.json");
        if (File.Exists(stamp) && ExperienceStore.Read<string>(stamp) != id) throw new InvalidDataException("Mixed stage builds.");
        ExperienceStore.Save(stamp, id);
        var timer = Stopwatch.StartNew();
        var games = Enumerable.Range(0, 72).AsParallel().AsOrdered().WithDegreeOfParallelism(4)
            .WithCancellation(limit.Token).Select(i =>
            {
                string file = Path.Combine(path, $"stage-{i}.json");
                if (!File.Exists(file)) ExperienceStore.Save(file, StageGames.Play(i, limit.Token));
                var game = ExperienceStore.Read<StageGame>(file);
                if (game.Case != StageGames.Case(i) || game.Result is not (null or 0 or .5 or 1))
                    throw new InvalidDataException("Invalid stage game.");
                return game;
            }).ToArray();
        double simulation = timer.Elapsed.TotalSeconds;
        timer.Restart();
        var completed = games.Where(g => g.Result.HasValue && g.Inputs.Length > 0).ToArray();
        var pairs = ExperienceStore.Load(options["--data"]).Where(r => r.Trial.Episode.MapFamily == 1 &&
            r.Trial.Preference != 0 && r.Trial.Reference.Length > 2 && r.Trial.Changed.Length > 2).ToArray();
        var summaries = new List<object>();
        foreach (string group in new[] { "base", "masked", "forces", "economy", "pressure", "sightings", "all" })
        {
            var training = completed.Where(g => g.Case.Family == 0).Select(g =>
                new OutcomeGame(0, g.Case.Seed, g.Case.Own, g.Case.Opponent,
                    g.Inputs.Select(x => VisibleTrends.Select(x, group)).ToArray(), g.Result)).ToArray();
            if (training.Select(g => g.Result).Distinct().Count() < 2) throw new InvalidDataException("Insufficient outcomes.");
            var model = ValueTraining.Fit(training, limit.Token);
            model.Save(Path.Combine(path, group + ".json"));
            var validation = completed.Where(g => g.Case.Family == 1).ToArray();
            if (validation.Length == 0) throw new InvalidDataException("No validation outcomes.");
            var rank = pairs.Select(r =>
            {
                var t = r.Trial;
                bool fog = (r.Batch + (t.Episode.Seed - 1) / 2) % 4 == 1;
                return new { t.Episode.Faction, Stage = t.Episode.Kind, Opponent = "scenario",
                    Correct = (Score(t.Reference, fog) - Score(t.Changed, fog)) * t.Preference > 0 };
            }).ToArray();
            double? mse = null;
            var overall = Summary(validation);
            summaries.Add(new { group, Training = training.Length, overall,
                Groups = validation.GroupBy(g => (g.Case.Own, g.Case.Opponent, g.Stage))
                    .Select(g => new { g.Key.Own, g.Key.Opponent, g.Key.Stage, Metrics = Summary(g) }),
                Ranking = rank, Interval95 = Wilson(rank.Count(r => r.Correct), rank.Length) });
            Console.WriteLine($"{group}: {training.Length}/{validation.Length}, MSE {mse:F4}, rank {rank.Count(r => r.Correct)}/{rank.Length}");

            /// <summary>Only the first two nonterminal observations precede the final measured return.</summary>
            double Score(Position[] branch, bool fog)
            {
                var history = new VisibleTrends(fog);
                history.Encode(branch[0]);
                return model.Predict(VisibleTrends.Select(history.Encode(branch[1]), group));
            }

            /// <summary>Averages squared errors within games before averaging across games.</summary>
            object Summary(IEnumerable<StageGame> samples)
            {
                var rows = samples.Select(g =>
                {
                    double y = g.Result!.Value;
                    var predictions = g.Inputs.Select(x => model.Predict(VisibleTrends.Select(x, group))).ToArray();
                    return new { y, prediction = predictions.Average(), net = predictions.Average(p => Math.Pow(p - y, 2)),
                        simple = g.Inputs.Average(x => Math.Pow(ValueTraining.Simple(x) - y, 2)), constant = Math.Pow(.5 - y, 2) };
                }).ToArray();
                double error = rows.Average(r => r.net);
                mse ??= error;
                return new { Games = rows.Length, Mse = error, Simple = rows.Average(r => r.simple),
                    Constant = rows.Average(r => r.constant), Actual = rows.Average(r => r.y), Predicted = rows.Average(r => r.prediction),
                    Calibration = rows.GroupBy(r => (int)(r.prediction * 5)).Select(g => new { Count = g.Count(),
                        Actual = g.Average(r => r.y), Predicted = g.Average(r => r.prediction) }) };
            }
        }
        Write(path, "study.json", new { simulation, FitSeconds = timer.Elapsed.TotalSeconds, summaries,
            Timeouts = games.Count(g => g.Result == null), Deployment = "observation only" });
    }

    /// <summary>Wilson interval for the observed fraction of correct rankings.</summary>
    internal static double[] Wilson(int correct, int total)
    {
        if (total == 0) return [0, 1];
        double p = (double)correct / total;
        double z = 1.96, q = z * z / total;
        double radius = z * Math.Sqrt((p * (1 - p) + q / 4) / total);
        return [(p + q / 2 - radius) / (1 + q), (p + q / 2 + radius) / (1 + q)];
    }
}
