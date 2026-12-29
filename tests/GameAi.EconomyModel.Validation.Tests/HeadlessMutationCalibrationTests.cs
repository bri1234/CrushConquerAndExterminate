using System.Text.Json;
using GameAi.EconomyModel.Game;
using GameAi.EconomyModel.TrainingApp;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Checks ranking margins and the training-only calibration pipeline.</summary>
[Collection("Headless economy")]
public sealed class HeadlessMutationCalibrationTests
{
    /// <summary>Known scores expose top-two margins, stable ties and forced single-candidate decisions.</summary>
    [Fact]
    public void RankingMatchesStablePolicyOrder()
    {
        double[] weights = new double[EconomyFeatureEncoder.Count + 2];
        weights[0] = 1;
        weights[^1] = 1;
        var model = new NeuralEconomyModel(1, weights, 1729);
        double[] zero = new double[EconomyFeatureEncoder.Count];
        double[] positive = (double[])zero.Clone();
        positive[0] = 1;
        var ranking = HeadlessMutationCalibrationCommand.Rank(model, [zero, positive]);
        Assert.Equal(1, ranking.Selected);
        Assert.Equal(Math.Tanh(1), ranking.Margin!.Value, 12);
        Assert.Equal((0, (double?)0), HeadlessMutationCalibrationCommand.Rank(model, [positive, positive, zero]));
        Assert.Equal((0, (double?)null), HeadlessMutationCalibrationCommand.Rank(model, [zero]));
        Assert.Throws<ArgumentException>(() => HeadlessMutationCalibrationCommand.Rank(model, []));
        weights[^1] = -1;
        var reversed = new NeuralEconomyModel(1, weights, 1729);
        Assert.Equal(0, HeadlessMutationCalibrationCommand.Rank(reversed, [zero, positive]).Selected);
    }

    /// <summary>The real pipeline plays training only and probes four matched directions per scale.</summary>
    [Fact]
    public void CalibrationUsesOnlyTrainingAndPreservesInput()
    {
        string root = Path.Combine(Path.GetTempPath(), "neon-calibrate-" + Guid.NewGuid());
        Directory.CreateDirectory(root);
        try
        {
            var config = new HeadlessTrainingConfiguration
            {
                UseCurriculum = false, TrainingPerFaction = 1, ValidationPerFaction = 1,
                EvaluationPerFaction = 1, MaximumTicks = 1000,
                Training = new() { HiddenUnits = 1, Generations = 0, Workers = 2 },
            };
            var model = new NeuralEconomyModel(1, new double[EconomyFeatureEncoder.Count + 2], config.Training.Seed);
            string input = Path.Combine(root, "model.json");
            string configuration = Path.Combine(root, "configuration.json");
            string output = Path.Combine(root, "output");
            model.Save(input);
            byte[] original = File.ReadAllBytes(input);
            File.WriteAllText(configuration, JsonSerializer.Serialize(config));
            string[] args = ["headless-calibrate", "--config", configuration, "--model", input, "--output", output];
            HeadlessMutationCalibrationCommand.Run(args, CancellationToken.None);

            using var report = JsonDocument.Parse(File.ReadAllText(Path.Combine(output, "report.json")));
            var result = report.RootElement;
            Assert.True(result.GetProperty("Complete").GetBoolean());
            Assert.Equal(3, result.GetProperty("Rollouts").GetInt32());
            Assert.Equal(0, result.GetProperty("ValidationCasesPlayed").GetInt32());
            Assert.Equal(0, result.GetProperty("FinalCasesPlayed").GetInt32());
            Assert.Equal(6, result.GetProperty("Scales").GetArrayLength());
            Assert.Equal(24, result.GetProperty("Probes").GetArrayLength());
            Assert.All(result.GetProperty("Scales").EnumerateArray(), scale =>
                Assert.InRange(scale.GetProperty("ChangedChoiceRate").GetDouble(), 0, 1));
            Assert.Equal(original, File.ReadAllBytes(input));
            var trainingNames = config.Episodes().Training.Select(episode => episode.Name).ToHashSet();
            foreach (string line in File.ReadLines(Path.Combine(output, "decisions.jsonl")))
            {
                using var choice = JsonDocument.Parse(line);
                Assert.Contains(choice.RootElement.GetProperty("Episode").GetString()!, trainingNames);
            }
            Assert.Throws<IOException>(() => HeadlessMutationCalibrationCommand.Run(args, CancellationToken.None));
            args[6] = Path.Combine(root, "repeat");
            HeadlessMutationCalibrationCommand.Run(args, CancellationToken.None);
            using var repeated = JsonDocument.Parse(File.ReadAllText(Path.Combine(args[6], "report.json")));
            Assert.Equal(result.GetProperty("Scales").GetRawText(), repeated.RootElement.GetProperty("Scales").GetRawText());
            Assert.Equal(result.GetProperty("Probes").EnumerateArray().Select(probe => probe.GetProperty("WeightsHash").GetString()).Order(),
                repeated.RootElement.GetProperty("Probes").EnumerateArray().Select(probe => probe.GetProperty("WeightsHash").GetString()).Order());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
