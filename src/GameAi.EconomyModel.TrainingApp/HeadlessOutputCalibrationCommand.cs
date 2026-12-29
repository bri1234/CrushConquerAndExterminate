using System.Security.Cryptography;
using System.Text.Json;

namespace GameAi.EconomyModel.TrainingApp;

/// <summary>Measures projected output proposals against immutable training observations without playing games.</summary>
internal static class HeadlessOutputCalibrationCommand
{
    /// <summary>Probes four fixed scales while retaining all recorded saving anchors.</summary>
    internal static void Run(string[] args, CancellationToken token)
    {
        var options = TrainingArguments.ParseRequired(args, "--config", "--model", "--examples", "--output");
        var json = TrainingJson.ReportsWithEnums;
        var configuration = JsonSerializer.Deserialize<HeadlessTrainingConfiguration>(File.ReadAllText(options["--config"]), json)!;
        var initial = NeuralEconomyModel.Load(options["--model"]);
        var data = HeadlessOutputSearchData.Load(options["--examples"], options["--model"], initial, configuration);
        string output = options["--output"];
        ExperimentDirectory.Create(output);
        var other = data.All.Except(data.Anchors).Select(sample => (Sample: sample, Features: sample.CopyFeatures())).ToArray();
        var anchorVectors = data.Anchors.Select(sample => (Sample: sample, Features: sample.CopyFeatures())).ToArray();
        var rows = new List<object>();
        foreach (double scale in new[] { .16, .32, .64, 1.0 })
        {
            var search = new EconomyOutputSearch(initial, data.Anchors);
            int changed = 0;
            int proposals = 0;
            search.Optimize(configuration.Training with { Generations = 1, Population = 8, Workers = 1, MutationScale = scale }, (model, cancellation) =>
            {
                if (proposals++ == 0) return 0;
                foreach (var row in anchorVectors)
                    if (HeadlessMutationCalibrationCommand.Rank(model, row.Features).Selected != row.Sample.Target) throw new InvalidOperationException("Anchor changed.");
                changed += other.Count(row => HeadlessMutationCalibrationCommand.Rank(model, row.Features).Selected != row.Sample.Target);
                return 0;
            }, cancellationToken: token);
            rows.Add(new { Scale = scale, ChangedChoices = changed, Comparisons = other.Length * 8,
                Rate = other.Length == 0 ? 0 : (double)changed / (other.Length * 8), search.ProjectionFallbacks });
        }
        TrainingJson.Write(output, "report.json", new
        {
            Complete = true, Rollouts = 0, FinalCasesPlayed = 0, initial.Seed,
            ModelSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(options["--model"]))),
            ExamplesSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(options["--examples"]))),
            Anchors = data.Anchors.Length, OtherChoices = other.Length, Scales = rows,
        }, json);
    }
}
