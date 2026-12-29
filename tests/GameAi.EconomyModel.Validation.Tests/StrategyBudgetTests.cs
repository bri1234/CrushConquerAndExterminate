using GameAi.EconomyModel.TrainingApp.Strategy;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Checks that parallel optimization cannot silently exceed its registered rollout budget.</summary>
public sealed class StrategyBudgetTests
{
    /// <summary>Only the allowed number of concurrent requests can begin a match.</summary>
    [Fact]
    public void ConcurrentRolloutsRespectTheExactLimit()
    {
        using var budget = new StrategyTrainingBudget(7, 60, CancellationToken.None);
        int admitted = 0;
        Parallel.For(0, 40, _ =>
        {
            try
            {
                budget.StartMatch();
                Interlocked.Increment(ref admitted);
            }
            catch (InvalidOperationException)
            {
                // Expected: no simulation may start after the seven admitted rollouts.
            }
        });
        Assert.Equal(7, admitted);
        Assert.Equal(7, budget.Matches);
    }

    /// <summary>External cancellation prevents a new match without consuming a rollout.</summary>
    [Fact]
    public void CancellationStopsAdmission()
    {
        using var cancellation = new CancellationTokenSource();
        using var budget = new StrategyTrainingBudget(10, 60, cancellation.Token);
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => budget.StartMatch());
        Assert.Equal(0, budget.Matches);
    }
}
