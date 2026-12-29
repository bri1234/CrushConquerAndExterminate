using Xunit;

namespace GameAi.BuildPlanner.Tests;

/// <summary>Checks the relative interpretation of the three priorities.</summary>
public sealed class StrategyPrioritiesTests
{
    /// <summary>Only the ratio matters: the largest priority becomes 1.</summary>
    [Fact]
    public void NormalizationScalesTheLargestPriorityToOne()
    {
        Assert.Equal(new PlanAxes(1, 0.5, 0.5), new StrategyPriorities(0.25, 0.25, 0.5).Normalized());
        Assert.Equal(new StrategyPriorities(1, 1, 1).Normalized(), new StrategyPriorities(0.5, 0.5, 0.5).Normalized());
    }

    /// <summary>Without any priority the camp still needs income, so all zero means pure economy.</summary>
    [Fact]
    public void AllZeroMeansPureEconomy() =>
        Assert.Equal(new PlanAxes(1, 0, 0), new StrategyPriorities(0, 0, 0).Normalized());

    /// <summary>Priorities outside 0 to 1 are rejected.</summary>
    [Theory]
    [InlineData(-0.1, 0, 0)]
    [InlineData(0, 1.5, 0)]
    [InlineData(0, 0, double.NaN)]
    public void RejectsValuesOutsideTheRange(double defense, double attack, double economy) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new StrategyPriorities(defense, attack, economy));
}
