using Xunit;

namespace GameAi.EconomyModel.Tests;

/// <summary>Verifies true continuation, detached parameters and preserved economy model identity.</summary>
public sealed class EconomyFineTuningTests
{
    /// <summary>Initial loss comes from the supplied checkpoint rather than a fresh random initialization.</summary>
    [Fact]
    public void ContinueUsesExistingWeightsAndLeavesThemUnchanged()
    {
        double[] weights = [1, 0, 1];
        var sample = new RankingImitationSample([new double[] { 0 }, new double[] { 1 }], 1);
        var settings = new EconomyNetworkTrainingSettings { HiddenUnits = 1, Epochs = 1, LearningRate = 1e-12 };
        var result = RankingImitationTrainer.Continue([sample], 1, weights, settings);
        Assert.Equal(Math.Log(1 + Math.Exp(-Math.Tanh(1))), result.InitialLoss, 12);
        Assert.Equal(new double[] { 1, 0, 1 }, weights);
        Assert.NotSame(weights, result.Weights);
        for (int index = 0; index < weights.Length; index++) Assert.InRange(Math.Abs(weights[index] - result.Weights[index]), 0, 1e-10);
    }

    /// <summary>Continuation lowers a deliberately incorrect ranking loss and is reproducible for the same seed.</summary>
    [Fact]
    public void ContinueLearnsDeterministicallyAndRejectsInvalidWeights()
    {
        var sample = new RankingImitationSample([new double[] { 0 }, new double[] { 1 }], 0);
        var settings = new EconomyNetworkTrainingSettings { HiddenUnits = 1, Epochs = 30, LearningRate = .05 };
        var first = RankingImitationTrainer.Continue([sample], 1, new double[] { 1, 0, 1 }, settings);
        var second = RankingImitationTrainer.Continue([sample], 1, new double[] { 1, 0, 1 }, settings);
        Assert.True(first.FinalLoss < first.InitialLoss);
        Assert.Equal(first.Weights, second.Weights);
        Assert.Throws<ArgumentException>(() => RankingImitationTrainer.Continue([sample], 1, new double[] { 1, 0 }, settings));
        Assert.Throws<ArgumentException>(() => RankingImitationTrainer.Continue([sample], 1, new double[] { double.NaN, 0, 1 }, settings));
    }

    /// <summary>Fine-tuning preserves catalogs, seed and mask and rejects accidental architecture changes.</summary>
    [Fact]
    public void EconomyContinuationPreservesIdentityAndMask()
    {
        double[] weights = Enumerable.Repeat(.1, EconomyFeatureEncoder.Count + 2).ToArray();
        var model = new NeuralEconomyModel(1, weights, 1729, maskUpgradeContext: true);
        double[] zero = new double[EconomyFeatureEncoder.Count];
        double[] contextOnly = (double[])zero.Clone();
        contextOnly[^1] = 1;
        var sample = new EconomyImitationSample([zero, contextOnly], 1);
        var settings = new EconomyNetworkTrainingSettings { HiddenUnits = 1, Epochs = 2, MaskUpgradeContext = true };
        var result = EconomyImitationTrainer.Continue(model, [sample], settings);
        Assert.Equal(weights, model.CopyWeights());
        Assert.Equal(weights, result.Model.CopyWeights());
        Assert.Equal(model.EncoderSchema, result.Model.EncoderSchema);
        Assert.Equal(model.Seed, result.Model.Seed);
        Assert.Equal(Math.Log(2), result.InitialLoss, 12);
        Assert.Throws<ArgumentException>(() => EconomyImitationTrainer.Continue(model, [sample], settings with { MaskUpgradeContext = false }));
        Assert.Throws<ArgumentException>(() => EconomyImitationTrainer.Continue(model, [sample], settings with { Seed = 99 }));
    }
}
