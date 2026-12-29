using GameAi.AiBotNeon.Composition;
using GameAi.EconomyModel.TrainingApp.Composition;
using GameAi.EconomyModel.Game;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Protects the independent NN4 model contract and held-out experiment boundaries.</summary>
public sealed class CompositionTrainingTests
{
    /// <summary>Invalid numerical inputs and foreign catalogs fail before gameplay.</summary>
    [Fact]
    public void ModelRejectsInvalidInputsAndWeights()
    {
        var definitions = GameEconomyDefinitions.Capture(GameSpriteFaction.Remnants);
        var weights = new double[DenseRankingNetwork.WeightCount(4, NeuralCompositionModel.FeatureCount)];
        var model = new NeuralCompositionModel(4, weights, 42);
        Assert.Throws<ArgumentException>(() => model.Score(new double[1]));
        var features = new double[NeuralCompositionModel.FeatureCount];
        features[3] = double.NaN;
        Assert.Throws<ArgumentException>(() => model.Score(features));
        weights[0] = double.PositiveInfinity;
        Assert.Throws<ArgumentException>(() => new NeuralCompositionModel(4, weights, 42));
    }

    /// <summary>Training cannot consume held-out seeds or silently expand the registered milestone budget.</summary>
    [Fact]
    public void ConfigurationKeepsSplitsAndBudgetsSeparate()
    {
        var config = new CompositionConfiguration();
        config.Validate();
        Assert.Throws<ArgumentException>(() => (config with { ValidationSeed = config.TrainingSeed + 3 }).Validate());
        Assert.Throws<ArgumentException>(() => (config with { MaximumMatches = 257 }).Validate());
        Assert.Throws<ArgumentException>(() => (config with { MaximumSeconds = 7201 }).Validate());
        Assert.Throws<ArgumentException>(() => (config with { LossTick = config.ChangeTick }).Validate());
        var training = config.Episodes(config.TrainingSeed, 0);
        var validation = config.Episodes(config.ValidationSeed, 1);
        var final = config.Episodes(config.FinalSeed, 2);
        Assert.Equal(12, final.Length);
        Assert.Equal(36, training.Concat(validation).Concat(final).Select(episode => episode.Seed).Distinct().Count());
        Assert.All(final, episode => Assert.Equal(2, episode.MapFamily));
    }

    /// <summary>A saved model retains exact predictions and rejects an incompatible observation schema.</summary>
    [Fact]
    public void ModelRoundTripPreservesPredictionsAndRejectsChangedSchema()
    {
        var random = new Random(42);
        var weights = Enumerable.Range(0, DenseRankingNetwork.WeightCount(4, NeuralCompositionModel.FeatureCount)).Select(_ => random.NextDouble()).ToArray();
        var model = new NeuralCompositionModel(4, weights, 42);
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            model.Save(path);
            var restored = NeuralCompositionModel.Load(path);
            Assert.Equal(model.CopyWeights(), restored.CopyWeights());
            var features = Enumerable.Repeat(0.25, NeuralCompositionModel.FeatureCount).ToArray();
            Assert.Equal(model.Score(features), restored.Score(features));
            File.WriteAllText(path, File.ReadAllText(path).Replace(NeuralCompositionModel.Encoder, "wrong-features"));
            Assert.Throws<InvalidDataException>(() => NeuralCompositionModel.Load(path));
        }
        finally { File.Delete(path); }
    }
}
