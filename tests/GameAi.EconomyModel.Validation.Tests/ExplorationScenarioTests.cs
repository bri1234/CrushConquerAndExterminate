using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel.TrainingApp.Exploration;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Retains real economic and endgame regressions without retraining any old checkpoint.</summary>
public sealed class ExplorationScenarioTests
{
    /// <summary>Each faction discovers the enemy, restores delivered income from a distant source and finishes the ground match.</summary>
    [Theory]
    [Trait("Category", "LongRunning")]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void FogAndDepletionCompleteThroughOrdinaryFactory(GameSpriteFaction faction)
    {
        var config = new ExplorationConfiguration();
        var bundle = NeonModelBundle.Load(Path.Combine(AppContext.BaseDirectory, "NN4", "bundle-nn5.json"));
        var episode = config.Episodes(config.ValidationSeed, 1).Single(episode => episode.Faction == faction && episode.Kind == "depletion");
        var result = new ExplorationScenario().Run(episode, config, bundle, false, null, CancellationToken.None);
        Assert.True(result.Passed, result.Diagnostic);
        Assert.True(result.DeliveredOil > 0);
        Assert.True(result.Eliminated);
        Assert.False(result.OwnershipConflict);
        Assert.Equal(0, result.Rejections);
        Assert.Empty(result.Match.AiFailures);
    }

    /// <summary>Registration keeps training, selection and final cases disjoint and bounded.</summary>
    [Fact]
    public void RegisteredCasesAndBudgetAreBounded()
    {
        var config = new ExplorationConfiguration();
        config.Validate();
        var cases = config.Episodes(config.TrainingSeed, 0).Concat(config.Episodes(config.ValidationSeed, 1))
            .Concat(config.Episodes(config.FinalSeed, 2)).ToArray();
        Assert.Equal(36, cases.Length);
        Assert.Equal(36, cases.Select(episode => episode.Seed).Distinct().Count());
        Assert.Throws<ArgumentException>(() => (config with { ValidationSeed = config.TrainingSeed }).Validate());
        Assert.Throws<ArgumentException>(() => (config with { MaximumMatches = 257 }).Validate());
        Assert.Throws<ArgumentException>(() => (config with { MaximumSeconds = 7201 }).Validate());
    }
}
