using System.Security.Cryptography;
using System.Text.Json;

namespace GameAi.EconomyModel.TrainingApp;

/// <summary>Reads initial-actor observations from hash-verified training-only fine-tuning evidence.</summary>
internal static class HeadlessOutputSearchData
{
    /// <summary>Checks the original actor identity and rejects observations outside the configured training partition.</summary>
    internal static (RankingImitationSample[] All, RankingImitationSample[] Anchors) Load(
        string path, string modelPath, NeuralEconomyModel model, HeadlessTrainingConfiguration configuration)
    {
        using var provenance = JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, "provenance.json")));
        string expected = provenance.RootElement.GetProperty("InitialModelSha256").GetString()!;
        if (!string.Equals(expected, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(modelPath))), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Observations belong to another initial actor.");
        }
        var episodes = configuration.Episodes().Training.ToDictionary(episode => episode.Name);
        var all = new List<RankingImitationSample>();
        var anchors = new List<RankingImitationSample>();
        foreach (string line in File.ReadLines(path))
        {
            using var row = JsonDocument.Parse(line);
            if (row.RootElement.GetProperty("Source").GetString() != "initial") continue;
            string name = row.RootElement.GetProperty("Episode").GetString()!;
            if (!episodes.TryGetValue(name, out var episode)) throw new InvalidDataException("Observation is not a training case.");
            var features = row.RootElement.GetProperty("Features").Deserialize<double[][]>()!;
            var sample = new RankingImitationSample(features, HeadlessMutationCalibrationCommand.Rank(model, features).Selected);
            all.Add(sample);
            if (episode.Category == "saving-urgent") anchors.Add(sample);
        }
        if (all.Count == 0 || anchors.Count == 0) throw new InvalidDataException("Training observations and saving anchors are required.");
        return (all.ToArray(), anchors.ToArray());
    }
}
