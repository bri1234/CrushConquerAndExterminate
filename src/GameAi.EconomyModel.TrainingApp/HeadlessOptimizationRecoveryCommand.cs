using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GameAi.EconomyModel.TrainingApp;

/// <summary>Reconstructs recorded mutation candidates without fitting or playing any matches.</summary>
internal static class HeadlessOptimizationRecoveryCommand
{
    private static readonly JsonSerializerOptions Json = TrainingJson.CompactStrictWithEnums;

    /// <summary>Replays deterministic mutation and recorded scores, requiring matching hashes and generation progress.</summary>
    internal static void Run(string[] args, CancellationToken token)
    {
        var options = TrainingArguments.ParseRequired(args, "--experiment", "--output");
        string source = options["--experiment"];
        string output = options["--output"];
        var configuration = JsonSerializer.Deserialize<HeadlessTrainingConfiguration>(File.ReadAllText(Path.Combine(source, "configuration.json")), Json)
            ?? throw new InvalidDataException("Missing configuration.");
        using var report = JsonDocument.Parse(File.ReadAllText(Path.Combine(source, "report.json")));
        var expected = report.RootElement;
        if (expected.TryGetProperty("Search", out var search) && search.GetString() != "all weights")
        {
            throw new InvalidDataException("Recovery supports all-weight runs only. Projected runs already save their candidate models.");
        }
        string initialPath = Path.Combine(source, "initial-model.json");
        if (!expected.GetProperty("Complete").GetBoolean() ||
            Hash(File.ReadAllBytes(initialPath)) != expected.GetProperty("InitialModelSha256").GetString())
        {
            throw new InvalidDataException("An intact completed optimization run is required.");
        }
        var initial = NeuralEconomyModel.Load(initialPath);
        ExperimentDirectory.Create(output);
        var recovered = new HashSet<string>();
        var progress = new List<EconomyTrainingProgress>();
        EconomyNetworkOptimizer.Optimize(initial, configuration.Training with { Workers = 1 }, Score,
            progress.Add, cancellationToken: token);
        var observed = JsonSerializer.SerializeToNode(progress, Json);
        if (!JsonNode.DeepEquals(observed, JsonNode.Parse(expected.GetProperty("Progress").GetRawText())) ||
            recovered.Count != expected.GetProperty("TrainingAssessments").GetInt32() ||
            !recovered.Contains(expected.GetProperty("SelectedWeightsHash").GetString()!))
        {
            throw new InvalidDataException("Reconstructed candidates or progress differ from the recorded run.");
        }
        TrainingJson.Write(output, "report.json", new
        {
            Complete = true, Rollouts = 0, FinalCasesPlayed = 0, Recovered = recovered.Order().ToArray(),
            SourceReportSha256 = Hash(File.ReadAllBytes(Path.Combine(source, "report.json"))),
            SourceConfigurationSha256 = Hash(File.ReadAllBytes(Path.Combine(source, "configuration.json"))),
        }, Json);

        /// <summary>Uses only the assessment addressed by the exact reconstructed weight hash.</summary>
        double Score(NeuralEconomyModel model, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            string hash = Hash(JsonSerializer.SerializeToUtf8Bytes(model.CopyWeights()));
            using var assessment = JsonDocument.Parse(File.ReadAllText(Path.Combine(source, $"training-{hash}.json")));
            double mean = assessment.RootElement.GetProperty("Mean").GetDouble();
            if (!double.IsFinite(mean)) throw new InvalidDataException("Nonfinite recorded score.");
            model.Save(Path.Combine(output, $"{hash}.json"));
            recovered.Add(hash);
            return assessment.RootElement.GetProperty("Issues").GetArrayLength() == 0 ? mean : -1;
        }
    }

    /// <summary>Hashes exact serialized evidence.</summary>
    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
}
