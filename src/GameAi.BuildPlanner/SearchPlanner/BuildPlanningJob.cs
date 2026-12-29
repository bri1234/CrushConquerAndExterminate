namespace GameAi.BuildPlanner;

/// <summary>
/// A plan computed in portions, so that a game host can spread the simulations over several decisions.
/// The result does not depend on the portion sizes.
/// </summary>
public sealed class BuildPlanningJob
{
    private readonly IEnumerator<BuildPlan?> _search;

    /// <summary>Wraps the planner's search iterator.</summary>
    internal BuildPlanningJob(IEnumerable<BuildPlan?> search) => _search = search.GetEnumerator();

    /// <summary>Gets the plan once the job has finished, otherwise null.</summary>
    public BuildPlan? Result
    {
        get; private set;
    }

    /// <summary>Whether the plan is complete.</summary>
    public bool IsCompleted => Result is not null;

    /// <summary>
    /// Continues the search for at most the given number of simulated candidates.
    /// Returns true when the plan is complete.
    /// </summary>
    public bool Advance(int maximumEvaluations)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumEvaluations);
        for (int evaluations = 0; Result is null && evaluations < maximumEvaluations;)
        {
            if (!_search.MoveNext())
            {
                throw new InvalidOperationException("The planning search ended without a plan.");
            }

            if (_search.Current is { } plan)
            {
                Result = plan;
                _search.Dispose();
            }
            else
            {
                evaluations++;
            }
        }

        return IsCompleted;
    }
}
