using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Models;
using GameAi.AiBotNeon.Placement;
using GameAi.EconomyModel.TrainingApp.Combat;
using GameAi.EconomyModel.TrainingApp.FullGame;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Protects adaptation curriculum boundaries and the deployed neural input contract.</summary>
public sealed class AdaptationTrainingTests
{
    /// <summary>Surprise, mixed, economic, air and endgame scenes have independent identities in every split.</summary>
    [Fact]
    public void ExpandedCurriculumKeepsAllPartitionsDisjoint()
    {
        var config = new CombatTrainingConfiguration { AdaptiveCurriculum = true, ExtendedCurriculum = true, FinalMapFamily = 3 };
        config.Validate();
        var training = config.Episodes(config.TrainingScenarioSeed, true);
        var validation = config.Episodes(config.ValidationScenarioSeed, true);
        var final = config.Episodes(config.FinalScenarioSeed, true);
        Assert.Equal(30, training.Length);
        Assert.Equal(90, training.Concat(validation).Concat(final).Select(episode => episode.Seed).Distinct().Count());
        Assert.All(final, episode => Assert.Equal(3, episode.MapFamily));
        foreach (string kind in new[] { "ambush", "mixed", "economic", "air", "endgame" })
            Assert.Equal(3, training.Count(episode => episode.Kind == kind));
        Assert.Throws<ArgumentException>(() => (config with { TrainingPasses = 0 }).Validate());
    }

    /// <summary>Disabling learning preserves the exact opponent, map, start and intervention identities.</summary>
    [Fact]
    public void LearningAblationPreservesScenarioIdentity()
    {
        var config = new FullGameConfiguration();
        Assert.Equal(config.Episodes("final-test"), (config with { OnlineLearning = false }).Episodes("final-test"));
    }

    /// <summary>New temporal and spatial inputs reach trained neurons rather than silent zero-padding.</summary>
    [Fact]
    public void EmbeddedModelsConsumeTheExpandedInputs()
    {
        var bundle = NeonModelBundle.LoadEmbedded();
        Assert.Equal(CombatFeatures.Count, bundle.CombatModel!.InputCount);
        Assert.Equal(PlacementFeatures.Count, bundle.PlacementModel!.InputCount);
        AssertSensitive(bundle.CombatModel.Score, CombatFeatures.Count,
            [CombatFeatures.RecentDamage, CombatFeatures.DestinationPressure, CombatFeatures.EconomicTarget, CombatFeatures.EnemyAircraft]);
        AssertSensitive(bundle.PlacementModel.Score, PlacementFeatures.Count,
            [PlacementFeatures.LocalThreatPower, PlacementFeatures.RouteExposure, PlacementFeatures.RouteDetour]);
    }

    /// <summary>Checks numerical influence, without equating nonzero weights with a measured win-rate improvement.</summary>
    private static void AssertSensitive(Func<double[], double> score, int width, int[] inputs)
    {
        var features = Enumerable.Repeat(0.25, width).ToArray();
        double baseline = score(features);
        foreach (int input in inputs)
        {
            var changed = (double[])features.Clone();
            changed[input] = 0.75;
            Assert.True(Math.Abs(score(changed) - baseline) > 1e-8);
        }
    }
}
