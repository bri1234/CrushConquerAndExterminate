using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel.TrainingApp.Composition;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Exercises actual mixed production and replenishment with the deployed NN4 checkpoint.</summary>
public sealed class CompositionProductionTests
{
    /// <summary>Visible threat and funding changes produce both mixes, larger totals and replacements in the real engine.</summary>
    [Theory]
    [Trait("Category", "LongRunning")]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void NeuralCompositionProducesAndReplenishesBothMixes(GameSpriteFaction faction)
    {
        var bundle = NeonModelBundle.Load(Path.Combine(AppContext.BaseDirectory, "NN4", "bundle-nn4.json"));
        var config = new CompositionConfiguration();
        var episode = config.Episodes(config.ValidationSeed, 1).Single(episode => episode.Faction == faction && episode.Kind == "switch");
        var result = new CompositionScenario().Run(episode, config, bundle, false, null, CancellationToken.None);
        Assert.True(result.Passed, System.Text.Json.JsonSerializer.Serialize(new { result.BeforeChange, result.BeforeLoss, result.Final,
            result.AppliedLosses, result.Rejections, result.DuplicateProduction, result.Match.AiFailures,
            PeakVehicles = result.Samples.Max(sample => sample.Vehicles) }));
        Assert.True(result.BeforeChange.Basic >= 8 && result.BeforeChange.Secondary >= 4);
        Assert.True(result.BeforeLoss.Basic >= 16 && result.BeforeLoss.Vehicles >= 4);
        Assert.True(result.AppliedLosses >= 4);
        Assert.Contains(result.Samples, sample => sample.Action == "Replenish" && sample.Tick >= config.LossTick);
        Assert.Empty(result.Match.AiFailures);
        Assert.Equal(0, result.Rejections);
        Assert.False(result.DuplicateProduction);
    }
}
