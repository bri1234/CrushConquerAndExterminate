using Xunit;

namespace GameAi.BuildPlanner.Tests;

/// <summary>Checks the achievement scalarization that picks a plan for the priorities.</summary>
public sealed class PlanSelectionTests
{
    private static readonly PlanAxes References = new(20000, 2000, 3000);

    /// <summary>
    /// With equal priorities, a plan that reaches half of every axis beats one that is strong on two
    /// axes and weak on the third, although a weighted sum would prefer the latter.
    /// </summary>
    [Fact]
    public void EqualPrioritiesPreferTheBalancedPlan()
    {
        var balanced = new PlanAxes(10000, 1000, 1500);
        var lopsided = new PlanAxes(20000, 200, 3000);
        var priorities = new PlanAxes(1, 1, 1);
        Assert.True(Score(balanced, priorities) > Score(lopsided, priorities));
    }

    /// <summary>The weakest axis relative to its priority decides: half the priority needs half the share.</summary>
    [Fact]
    public void TheWeakestAxisRelativeToItsPriorityDecides()
    {
        var priorities = new PlanAxes(1, 0.5, 0);
        Assert.Equal(0.8 + 0.05 * (0.8 + 0.4), Score(new PlanAxes(16000, 800, 0), priorities), 9);
    }

    /// <summary>An axis without priority only counts in the tie-break.</summary>
    [Fact]
    public void AxesWithoutPriorityOnlyBreakTies()
    {
        var priorities = new PlanAxes(1, 0, 0);
        Assert.True(Score(new PlanAxes(10000, 2000, 0), priorities) > Score(new PlanAxes(10000, 0, 0), priorities));
        Assert.True(Score(new PlanAxes(11000, 0, 0), priorities) > Score(new PlanAxes(10000, 200, 300), priorities));
    }

    /// <summary>An axis that no plan can reach is left out instead of making every plan score zero.</summary>
    [Fact]
    public void UnreachableAxesAreLeftOut()
    {
        var references = References with { Defense = 0 };
        Assert.Equal(0.5 + 0.05 * 0.5, PlanSelection.Score(new PlanAxes(10000, 0, 0), new PlanAxes(1, 1, 0), references, 0.05), 9);
    }

    /// <summary>Rates axes with the test references and the default epsilon.</summary>
    private static double Score(PlanAxes axes, PlanAxes priorities) => PlanSelection.Score(axes, priorities, References, 0.05);
}
