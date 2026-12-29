using GameAi.AiBotNeon.Combat;
using GameAi.EconomyModel.TrainingApp.Combat;
using GameAi.EconomyModel.Game;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Checks model contracts and the experiment split boundaries used by real combat training.</summary>
public sealed class CombatTrainingTests
{
    /// <summary>Neither nonfinite inference nor incompatible feature dimensions can enter a game.</summary>
    [Fact]
    public void ModelRejectsInvalidInputsAndWeights()
    {
        var weights = new double[DenseRankingNetwork.WeightCount(4, NeuralCombatModel.FeatureCount)];
        var model = new NeuralCombatModel(4, weights, 42);
        Assert.Throws<ArgumentException>(() => model.Score(new double[1]));
        var features = new double[NeuralCombatModel.FeatureCount];
        features[3] = double.NaN;
        Assert.Throws<ArgumentException>(() => model.Score(features));
        weights[0] = double.PositiveInfinity;
        Assert.Throws<ArgumentException>(() => new NeuralCombatModel(4, weights, 42));
    }

    /// <summary>Held-out seeds cannot overlap demonstration seeds, including their faction offsets.</summary>
    [Fact]
    public void ConfigurationRejectsOverlappingPartitionsAndUnboundedTraining()
    {
        var config = new CombatTrainingConfiguration();
        Assert.Throws<ArgumentException>(() => (config with { ValidationScenarioSeed = config.TrainingScenarioSeed + 3 }).Validate());
        Assert.Throws<ArgumentException>(() => (config with { MaximumTrainingMatches = 257 }).Validate());
        Assert.Throws<ArgumentException>(() => (config with { MaximumTrainingSeconds = 7201 }).Validate());
        config.Validate();
        var training = config.Episodes(config.TrainingScenarioSeed, true);
        var final = config.Episodes(config.FinalScenarioSeed, true);
        Assert.Equal(15, final.Length);
        Assert.All(training, episode => Assert.Equal(0, episode.MapFamily));
        Assert.All(final, episode => Assert.Equal(2, episode.MapFamily));
        Assert.All(config.Episodes(config.ValidationScenarioSeed, true), episode => Assert.Equal(1, episode.MapFamily));
        Assert.Empty(training.Select(episode => episode.Seed).Intersect(final.Select(episode => episode.Seed)));
    }

    /// <summary>Reloading retains actual predictions, parameters and the strict feature schema.</summary>
    [Fact]
    public void ModelRoundTripIsExactAndRejectsChangedSchema()
    {
        var random = new Random(42);
        var weights = Enumerable.Range(0, DenseRankingNetwork.WeightCount(4, NeuralCombatModel.FeatureCount)).Select(_ => random.NextDouble()).ToArray();
        var model = new NeuralCombatModel(4, weights, 42);
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            model.Save(path);
            var reloaded = NeuralCombatModel.Load(path);
            var features = Enumerable.Repeat(0.25, NeuralCombatModel.FeatureCount).ToArray();
            Assert.Equal(model.Score(features), reloaded.Score(features));
            Assert.Equal(model.CopyWeights(), reloaded.CopyWeights());
            File.WriteAllText(path, File.ReadAllText(path).Replace(NeuralCombatModel.Encoder, "wrong-features"));
            Assert.Throws<InvalidDataException>(() => NeuralCombatModel.Load(path));
        }
        finally { File.Delete(path); }
    }
}
