using System.Text.Json;
using GameAi.EconomyModel.Game;
using GameAi.EconomyModel.TrainingApp;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Checks actor-replay and stress-only correction collection in real isolated matches.</summary>
[Collection("Headless economy")]
public sealed class HeadlessFineTuningTests
{
    /// <summary>Fitting preserves input files, uses the fixed group ratio and never plays held-out partitions.</summary>
    [Fact]
    public void FineTuningCollectsTrainingOnlyWithPreservationReplay()
    {
        string root = Path.Combine(Path.GetTempPath(), "neon-finetune-" + Guid.NewGuid());
        Directory.CreateDirectory(root);
        try
        {
            var config = new HeadlessTrainingConfiguration
            {
                UseCurriculum = false, TrainingPerFaction = 1, ValidationPerFaction = 1,
                EvaluationPerFaction = 1, MaximumTicks = 1000,
                Training = new() { HiddenUnits = 1, Epochs = 1, Generations = 0, LearningRate = .001 },
            };
            var partitions = config.Episodes();
            var stress = partitions.Training.Single(episode => episode.Faction == GameSpriteFaction.Mechanoids) with
            {
                Name = "training-Mechanoids-stress-test", Seed = config.ScenarioSeed + 100000,
            };
            config = config with
            {
                TrainingEpisodes = partitions.Training.Append(stress).ToArray(),
                ValidationEpisodes = partitions.Validation, TestEpisodes = partitions.Evaluation,
            };
            var model = new NeuralEconomyModel(1, Enumerable.Repeat(.1, EconomyFeatureEncoder.Count + 2), config.Training.Seed);
            string input = Path.Combine(root, "input.json");
            string configuration = Path.Combine(root, "configuration.json");
            string output = Path.Combine(root, "output");
            model.Save(input);
            byte[] original = File.ReadAllBytes(input);
            File.WriteAllText(configuration, JsonSerializer.Serialize(config));
            string[] args = ["headless-finetune", "--config", configuration, "--model", input, "--counterexample", input, "--output", output];
            HeadlessFineTuningCommand.Run(args, CancellationToken.None);
            using var report = JsonDocument.Parse(File.ReadAllText(Path.Combine(output, "report.json")));
            var result = report.RootElement;
            Assert.True(result.GetProperty("Complete").GetBoolean());
            Assert.Equal(5, result.GetProperty("Rollouts").GetInt32());
            Assert.Equal(0, result.GetProperty("ValidationCasesPlayed").GetInt32());
            Assert.Equal(0, result.GetProperty("FinalCasesPlayed").GetInt32());
            Assert.Equal(3 * result.GetProperty("StressFittingExamples").GetInt32(), result.GetProperty("ReplayFittingExamples").GetInt32());
            Assert.True(result.GetProperty("ReplayExamples").GetInt32() <= result.GetProperty("ReplayFittingExamples").GetInt32());
            Assert.True(result.GetProperty("StressExamples").GetInt32() <= result.GetProperty("StressFittingExamples").GetInt32());
            Assert.True(result.GetProperty("SavedWeightsMatch").GetBoolean());
            Assert.Equal(original, File.ReadAllBytes(input));
            foreach (string line in File.ReadLines(Path.Combine(output, "examples.jsonl")))
            {
                using var example = JsonDocument.Parse(line);
                bool correction = example.RootElement.GetProperty("Correction").GetBoolean();
                string name = example.RootElement.GetProperty("Episode").GetString()!;
                Assert.Equal(name == stress.Name, correction);
                Assert.Contains(name, config.TrainingEpisodes.Select(episode => episode.Name));
            }
            Assert.Throws<IOException>(() => HeadlessFineTuningCommand.Run(args, CancellationToken.None));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
