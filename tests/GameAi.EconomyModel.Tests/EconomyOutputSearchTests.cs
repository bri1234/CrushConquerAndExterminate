using Xunit;

namespace GameAi.EconomyModel.Tests;

/// <summary>Checks that projected search changes only output weights and preserves actual recorded rankings.</summary>
public sealed class EconomyOutputSearchTests
{
    /// <summary>A proposal that reverses an anchor is projected back while independent output coordinates can change.</summary>
    [Fact]
    public void ProjectionPreservesAnchorMarginAndFrozenHiddenWeights()
    {
        int stride = EconomyFeatureEncoder.Count + 1;
        double[] weights = new double[2 * (EconomyFeatureEncoder.Count + 2)];
        weights[0] = 1;
        weights[stride + 1] = 1;
        weights[^2] = weights[^1] = 1;
        var model = new NeuralEconomyModel(2, weights, 1729);
        double[] zero = new double[EconomyFeatureEncoder.Count];
        double[] first = (double[])zero.Clone(); first[0] = 1;
        double[] second = (double[])zero.Clone(); second[1] = 1;
        var search = new EconomyOutputSearch(model, [new RankingImitationSample([zero, first], 1)]);
        var proposed = search.CreateCandidate(new double[] { -5, -2 });
        Assert.Equal(weights[..^2], proposed.CopyWeights()[..^2]);
        Assert.True(proposed.Score(first) - proposed.Score(zero) >= .5 * (model.Score(first) - model.Score(zero)) - 1e-8);
        Assert.True(proposed.Score(second) < proposed.Score(zero));
        Assert.Equal(weights, model.CopyWeights());
        Assert.Throws<ArgumentException>(() => new EconomyOutputSearch(model, [new RankingImitationSample([zero, first], 0)]));
        Assert.Throws<ArgumentException>(() => search.CreateCandidate(new double[] { double.NaN, 0 }));
    }
}
