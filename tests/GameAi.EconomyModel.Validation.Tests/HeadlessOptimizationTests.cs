using System.Text.Json;
using GameAi.EconomyModel.Game;
using GameAi.EconomyModel.TrainingApp;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Checks checkpoint continuation against actual isolated development matches.</summary>
[Collection("Headless economy")]
public sealed class HeadlessOptimizationTests
{
    /// <summary>Continuation preserves the input, replays saved outcomes and never evaluates final cases.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void ResumePreservesCheckpointAndExcludesFinalPartition(int generations)
    {
        string root = Path.Combine(Path.GetTempPath(), "neon-resume-" + Guid.NewGuid());
        Directory.CreateDirectory(root);
        try
        {
            var configuration = new HeadlessTrainingConfiguration
            {
                UseCurriculum = false, TrainingPerFaction = 1, ValidationPerFaction = 1,
                EvaluationPerFaction = 1, MaximumTicks = 1000,
                Training = new() { HiddenUnits = 1, Generations = generations, Population = 1 },
            };
            var model = new NeuralEconomyModel(1, new double[EconomyFeatureEncoder.Count + 2], configuration.Training.Seed);
            string input = Path.Combine(root, "input.json");
            string config = Path.Combine(root, "config.json");
            string output = Path.Combine(root, "output");
            model.Save(input);
            File.WriteAllText(config, JsonSerializer.Serialize(configuration));
            string[] args = ["headless-optimize", "--output", output, "--model", input, "--config", config];

            HeadlessOptimizationCommand.Run(args, CancellationToken.None);

            using var report = JsonDocument.Parse(File.ReadAllText(Path.Combine(output, "report.json")));
            var result = report.RootElement;
            Assert.True(result.GetProperty("Complete").GetBoolean());
            Assert.False(result.GetProperty("ImitationFitted").GetBoolean());
            Assert.Equal(0, result.GetProperty("FinalCasesPlayed").GetInt32());
            Assert.InRange(result.GetProperty("Rollouts").GetInt32(), 18 + generations * 3, 18 + generations * 6);
            Assert.Equal(1 + generations, result.GetProperty("TrainingAssessments").GetInt32());
            Assert.True(result.GetProperty("TrainingReplayMatches").GetBoolean());
            Assert.True(result.GetProperty("ValidationReplayMatches").GetBoolean());
            Assert.Equal(File.ReadAllBytes(input), File.ReadAllBytes(Path.Combine(output, "initial-model.json")));
            if (generations == 0)
            {
                Assert.Equal(result.GetProperty("InitialWeightsHash").GetString(), result.GetProperty("SelectedWeightsHash").GetString());
                Assert.Equal(model.CopyWeights(), NeuralEconomyModel.Load(Path.Combine(output, "model.json")).CopyWeights());
            }
            Assert.True(result.GetProperty("SelectedValidation").GetProperty("Mean").GetDouble() >=
                result.GetProperty("InitialValidation").GetProperty("Mean").GetDouble());
            using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(output, "episodes.json")));
            Assert.Equal(6, manifest.RootElement.GetArrayLength());
            Assert.All(manifest.RootElement.EnumerateArray(), entry => Assert.Contains(entry.GetProperty("Split").GetString(), new[] { "training", "validation" }));
            string recovery = Path.Combine(root, "recovery");
            HeadlessOptimizationRecoveryCommand.Run(["headless-recover", "--output", recovery, "--experiment", output], CancellationToken.None);
            using var recovered = JsonDocument.Parse(File.ReadAllText(Path.Combine(recovery, "report.json")));
            Assert.True(recovered.RootElement.GetProperty("Complete").GetBoolean());
            Assert.Equal(0, recovered.RootElement.GetProperty("Rollouts").GetInt32());
            Assert.Equal(1 + generations, recovered.RootElement.GetProperty("Recovered").GetArrayLength());
            string selectedHash = result.GetProperty("SelectedWeightsHash").GetString()!;
            Assert.Equal(NeuralEconomyModel.Load(Path.Combine(output, "model.json")).CopyWeights(),
                NeuralEconomyModel.Load(Path.Combine(recovery, selectedHash + ".json")).CopyWeights());
            Assert.Equal(1 + generations, Directory.GetFiles(output, "candidate-*.json").Length);
            Assert.Throws<IOException>(() => HeadlessOptimizationCommand.Run(args, CancellationToken.None));

            File.WriteAllText(config, JsonSerializer.Serialize(configuration with { Training = configuration.Training with { Seed = 99 } }));
            Assert.Throws<ArgumentException>(() => HeadlessOptimizationCommand.Run(args, CancellationToken.None));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
