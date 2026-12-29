using Xunit;

namespace GameAi.EconomyModel.Tests;

/// <summary>Checks sampling budgets, rare-action coverage and reproducibility.</summary>
public sealed class EconomyImitationSamplingTests
{
    /// <summary>Actor disagreements gain weight without changing teacher labels or the number of updates.</summary>
    [Fact]
    public void FocusPreservesLabelsAndIncludesBothActions()
    {
        var wait = new double[EconomyFeatureEncoder.Count];
        wait[14] = 1;
        var buy = new double[EconomyFeatureEncoder.Count];
        buy[15] = 1;
        var agreement = new EconomyImitationSample([wait, buy], 0);
        var overspending = new EconomyImitationSample([wait, buy], 0, true);
        var underproduction = new EconomyImitationSample([wait, buy], 1, true);
        var samples = Enumerable.Repeat(agreement, 900).Concat(Enumerable.Repeat(overspending, 50))
            .Concat(Enumerable.Repeat(underproduction, 50)).ToArray();
        var result = EconomyImitationSampling.Focus(samples, 1729);
        Assert.Equal(samples.Length, result.Count);
        Assert.Equal(result, EconomyImitationSampling.Focus(samples, 1729));
        Assert.InRange(result.Count(sample => sample.IsDisagreement), 240, 380);
        Assert.Contains(overspending, result);
        Assert.Contains(underproduction, result);
        Assert.All(result, sample => Assert.Contains(sample, samples));
        Assert.Empty(EconomyImitationSampling.Focus([], 1729));
    }

    /// <summary>Rare waiting examples gain coverage without inventing labels or increasing the fitting budget.</summary>
    [Fact]
    public void BalancingPreservesBudgetAndLabels()
    {
        var wait = new double[EconomyFeatureEncoder.Count];
        wait[14] = 1;
        var production = new double[EconomyFeatureEncoder.Count];
        production[15] = 1;
        var common = new EconomyImitationSample([wait, production], 1);
        var rare = new EconomyImitationSample([wait, production], 0);
        var samples = Enumerable.Repeat(common, 990).Concat(Enumerable.Repeat(rare, 10)).ToArray();
        var first = EconomyImitationSampling.Balance(samples, 1729);
        var second = EconomyImitationSampling.Balance(samples, 1729);
        Assert.Equal(samples.Length, first.Count);
        Assert.Equal(first, second);
        Assert.All(first, sample => Assert.True(ReferenceEquals(sample, common) || ReferenceEquals(sample, rare)));
        Assert.InRange(first.Count(sample => ReferenceEquals(sample, rare)), 50, 150);
        Assert.Empty(EconomyImitationSampling.Balance([], 1729));
    }
}
