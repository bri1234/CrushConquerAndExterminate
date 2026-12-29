using System.Text.Json;
using GameAi.AiBotNeon.Models;

namespace NeonComparison;

/// <summary>Recomputes recorded exploration alternatives using the ordinary embedded model.</summary>
internal static class ExplorationDecisionCheck
{
    /// <summary>Validates the logged scores and prints the actual neural ranking.</summary>
    internal static int Run(string path)
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
        JsonElement values = document.RootElement.GetProperty("values");
        var bundle = NeonModelBundle.LoadEmbedded();
        var model = bundle.ExplorationModel ?? throw new InvalidDataException("No exploration model.");
        double[] logged = values.GetProperty("scores").EnumerateArray().Select(value => value.GetDouble()).ToArray();
        var alternatives = values.GetProperty("alternatives").EnumerateArray().ToArray();
        double[] actual = alternatives.Select(alternative => model.Score(alternative.GetProperty("features")
            .EnumerateArray().Select(feature => feature.GetDouble()).ToArray())).ToArray();
        if (logged.Length != actual.Length || logged.Where((value, index) => Math.Abs(value - actual[index]) > 1e-10).Any())
            throw new InvalidDataException("Recomputed scores differ from the recording.");

        int selected = Enumerable.Range(0, actual.Length).MaxBy(index => actual[index]);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            selected,
            action = alternatives[selected].GetProperty("action").GetString(),
            scores = actual,
            exactMatch = logged.SequenceEqual(actual),
        }));
        return 0;
    }
}
