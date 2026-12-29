using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel.TrainingApp.Placement;
using GameAi.EconomyModel.TrainingApp.Exploration;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Exercises construction and the frozen economic, strategic and exploration policies with NN6 sites.</summary>
public sealed class PlacementScenarioTests
{
    /// <summary>Real mobile openings clear occupied extractor sites, establish delivery and release both ground roles.</summary>
    [Theory]
    [Trait("Category", "LongRunning")]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void MobileOpeningAndFactoriesWorkUnderFog(GameSpriteFaction faction)
    {
        var config = new PlacementConfiguration();
        var bundle = NeonModelBundle.Load(Path.Combine(AppContext.BaseDirectory, "NN4", "bundle-nn6.json"));
        foreach (bool swapped in new[] { false, true })
        {
            var episode = config.Episodes(config.ValidationSeed, 1).Single(episode => episode.Faction == faction && episode.Fog && episode.Swapped == swapped);
            var result = new PlacementScenario().Run(episode, config, bundle, false, null, CancellationToken.None);
            Assert.True(result.Passed, result.Diagnostic);
            Assert.True(result.MaximumBlockedTankerTicks < 600);
        }
    }

    /// <summary>New sites preserve actual distant-source income recovery and complete passive fog matches.</summary>
    [Theory]
    [Trait("Category", "LongRunning")]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void PlacementPreservesFogDepletionAndElimination(GameSpriteFaction faction)
    {
        var config = new ExplorationConfiguration();
        var bundle = NeonModelBundle.Load(Path.Combine(AppContext.BaseDirectory, "NN4", "bundle-nn6.json"));
        var episode = config.Episodes(config.ValidationSeed, 1).Single(episode => episode.Faction == faction && episode.Kind == "depletion");
        var result = new ExplorationScenario().Run(episode, config, bundle, false, null, CancellationToken.None);
        Assert.True(result.Passed, $"eliminated={result.Eliminated}; depleted={result.Depleted}; hadIncome={result.HadIncome}; restored={result.RestoredIncomeTick}; rejected={result.EconomyRejections}/{result.Rejections}/{result.CombatRejections}; ticks={result.Match.CompletedTicks}; overlap={result.OwnershipConflict}\n{result.Diagnostic}");
    }

    /// <summary>The former fixed combat rally cannot park a squad on an active extractor departure lane.</summary>
    [Fact]
    [Trait("Category", "LongRunning")]
    public void CombatRallyKeepsTheExtractorExitClear()
    {
        var bundle = NeonModelBundle.Load(Path.Combine(AppContext.BaseDirectory, "NN4", "bundle-nn6.json"));
        var result = new PlacementScenario().Run(new PlacementEpisode(GameSpriteFaction.Remnants, 20620113, 2, false, true),
            new PlacementConfiguration(), bundle, false, null, CancellationToken.None);
        Assert.True(result.Passed, result.Diagnostic);
        Assert.True(result.Alternatives.GetValueOrDefault("Rally") > 10);
        Assert.True(result.MaximumBlockedTankerTicks < 600);
    }

    /// <summary>Case identities and optimization ceilings remain explicitly bounded and disjoint.</summary>
    [Fact]
    public void RegistrationSeparatesPartitions()
    {
        var config = new PlacementConfiguration();
        config.Validate();
        var cases = config.Episodes(config.TrainingSeed, 0).Concat(config.Episodes(config.ValidationSeed, 1)).Concat(config.Episodes(config.FinalSeed, 2)).ToArray();
        Assert.Equal(36, cases.Length);
        Assert.Equal(36, cases.Select(episode => episode.Seed).Distinct().Count());
        Assert.Throws<ArgumentException>(() => (config with { FinalSeed = config.TrainingSeed }).Validate());
        Assert.Throws<ArgumentException>(() => (config with { MaximumMatches = 257 }).Validate());
    }
}
