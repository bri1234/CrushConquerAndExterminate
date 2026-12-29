using GameAi.AiBotNeon;
using GameAi.EconomyModel.Game;
using GameAi.EconomyModel.TrainingApp.Strategy;
using GameAi.EconomyModel.TrainingApp;
using GameCoreLib.Ai;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Replays the two real deployment failures preserved by the NN0 baseline.</summary>
[Collection("Headless economy")]
public sealed class NeonExecutionRegressionTests
{
    /// <summary>Retains the exact NN0 external task while verifying completed output and clean execution.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Mechanoids, "replacement")]
    [InlineData(GameSpriteFaction.Ashborn, "mixed-army")]
    public void BaselineDeploymentsCompleteWithoutUnexplainedFeedback(GameSpriteFaction faction, string category)
    {
        var factory = new EconomyHeadlessPlayerAiFactory(setup => new NeonEconomyTrainingController(setup.RandomSeed),
            $"neon-nn1-regression-{faction}");
        PlayerAiCatalog.Register(factory);
        var episode = new StrategyTrainingConfiguration().Episodes().Training.Single(item =>
            item.Faction == faction && item.Category == category);
        var report = new EconomyHeadlessEvaluator(factory).Evaluate(episode, GameEconomyDefinitions.Capture(faction), captureTimeline: true);
        Assert.True(report.Evaluation.Rejections == 0, System.Text.Json.JsonSerializer.Serialize(report.ExecutionIssues));
        Assert.All(report.FinalGoalProgress.Values, progress => Assert.Equal(1, progress));
    }

    /// <summary>Exercises the extra mobile extractor after production and transport routes are already busy.</summary>
    [Fact]
    public void ExpansionDuringSustainedProductionCompletes()
    {
        var factory = new EconomyHeadlessPlayerAiFactory(setup => new NeonEconomyTrainingController(setup.RandomSeed), "nn1-expansion-regression");
        PlayerAiCatalog.Register(factory);
        var configuration = new HeadlessTrainingConfiguration { ScenarioSeed = 20261011, TrainingPerFaction = 12,
            ValidationPerFaction = 12, EvaluationPerFaction = 12, UseRecoveryCurriculum = true, MaximumTicks = 30000 };
        var episode = configuration.Episodes().Training.Single(episode => episode.Faction == GameSpriteFaction.Remnants && episode.Category == "expansion-scarcity");
        var definitions = GameEconomyDefinitions.Capture(episode.Faction);
        var report = new EconomyHeadlessEvaluator(factory).Evaluate(episode, definitions);
        Assert.True(report.Evaluation.Rejections == 0, System.Text.Json.JsonSerializer.Serialize(report.ExecutionIssues));
        Assert.True(report.Extractors >= 2);
    }

}
