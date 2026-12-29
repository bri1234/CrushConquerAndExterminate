using System.Text.Json;
using GameAi.EconomyModel.Game;
using GameAi.EconomyModel.TrainingApp;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Checks independent training stress cases and their isolated screening pipeline.</summary>
[Collection("Headless economy")]
public sealed class MechanoidsStressTests
{
    /// <summary>The fixed grid preserves task semantics and cannot reuse held-out map families or seeds.</summary>
    [Fact]
    public void GridPreservesTrainingTasksAndPartitions()
    {
        var configuration = new HeadlessTrainingConfiguration { UseRecoveryCurriculum = true, TrainingPerFaction = 12 };
        var original = configuration.Episodes();
        var cases = MechanoidsStressCurriculum.Create(configuration);
        Assert.Equal(8, cases.Length);
        Assert.Equal(8, cases.Select(episode => episode.Seed).Distinct().Count());
        Assert.Empty(cases.Select(episode => episode.Seed).Intersect(original.Training.Concat(original.Validation).Concat(original.Evaluation).Select(episode => episode.Seed)));
        foreach (var episode in cases)
        {
            var template = original.Training.Single(item => item.Faction == GameSpriteFaction.Mechanoids && item.Category == episode.Category);
            Assert.Equal(0, episode.MapFamily);
            Assert.Contains(episode.Resources, new[] { 3500, 6500 });
            Assert.Contains(episode.SourceDistance, new[] { 8, 12 });
            Assert.Equal(JsonSerializer.Serialize(template.DemandPhases), JsonSerializer.Serialize(episode.DemandPhases));
            Assert.Equal(template.StartingForce, episode.StartingForce);
            Assert.Equal(template.Obstacles, episode.Obstacles);
            episode.Validate();
        }
        var explicitConfiguration = configuration with
        {
            TrainingEpisodes = original.Training.Concat(cases).ToArray(),
            ValidationEpisodes = original.Validation, TestEpisodes = original.Evaluation,
        };
        var augmented = explicitConfiguration.Episodes();
        Assert.Equal(original.Training.Length + 8, augmented.Training.Length);
        Assert.Equal(JsonSerializer.Serialize(original.Validation), JsonSerializer.Serialize(augmented.Validation));
        Assert.Equal(JsonSerializer.Serialize(original.Evaluation), JsonSerializer.Serialize(augmented.Evaluation));
    }

    /// <summary>Screening executes only the eight training variants and preserves each case's failures.</summary>
    [Fact]
    public void ScreenDoesNotExecuteValidationOrFinalCases()
    {
        string root = Path.Combine(Path.GetTempPath(), "neon-stress-" + Guid.NewGuid());
        Directory.CreateDirectory(root);
        try
        {
            var configuration = new HeadlessTrainingConfiguration
            {
                UseRecoveryCurriculum = true, TrainingPerFaction = 12, MaximumTicks = 1000,
                Training = new() { HiddenUnits = 1, Workers = 1 },
            };
            string config = Path.Combine(root, "configuration.json");
            string models = Path.Combine(root, "models");
            string output = Path.Combine(root, "output");
            Directory.CreateDirectory(models);
            File.WriteAllText(config, JsonSerializer.Serialize(configuration));
            var definition = GameEconomyDefinitions.Capture(GameSpriteFaction.Mechanoids);
            new NeuralEconomyModel(1, new double[EconomyFeatureEncoder.Count + 2], 1729)
                .Save(Path.Combine(models, "zero.json"));
            HeadlessStressScreenCommand.Run(["headless-stress-screen", "--config", config, "--models", models, "--output", output], CancellationToken.None);
            using var report = JsonDocument.Parse(File.ReadAllText(Path.Combine(output, "report.json")));
            Assert.True(report.RootElement.GetProperty("Complete").GetBoolean());
            Assert.Equal(16, report.RootElement.GetProperty("Rollouts").GetInt32());
            Assert.Equal(0, report.RootElement.GetProperty("ValidationCasesPlayed").GetInt32());
            Assert.Equal(0, report.RootElement.GetProperty("FinalCasesPlayed").GetInt32());
            using var cases = JsonDocument.Parse(File.ReadAllText(Path.Combine(output, "zero.json")));
            Assert.Equal(8, cases.RootElement.GetArrayLength());
            Assert.All(cases.RootElement.EnumerateArray(), item => Assert.StartsWith("training-Mechanoids-stress-", item.GetProperty("Name").GetString()));
            Assert.Contains(cases.RootElement.EnumerateArray(), item => item.GetProperty("Issues").GetArrayLength() > 0);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
