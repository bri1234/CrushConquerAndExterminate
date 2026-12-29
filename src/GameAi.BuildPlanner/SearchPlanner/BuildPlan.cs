using GameAi.BuildOrder;

namespace GameAi.BuildPlanner;

/// <summary>The build order a planner chose for a set of priorities, with the values it reaches.</summary>
/// <param name="Strategy">The normalized build order.</param>
/// <param name="Candidate">The parameters from which the build order was assembled.</param>
/// <param name="Axes">Mean income, early defense and early attack over the scenarios.</param>
/// <param name="References">Best value of each axis on its own; the axes divided by these lie between 0 and about 1.</param>
/// <param name="Priorities">The priorities scaled so that the largest is 1.</param>
/// <param name="Score">Rating of the plan by <see cref="PlanSelection"/>.</param>
/// <param name="Evaluations">Candidates the planner has simulated so far, including the reference searches.</param>
public sealed record BuildPlan(BuildOrderStrategy Strategy, PlanCandidate Candidate, PlanAxes Axes, PlanAxes References,
    PlanAxes Priorities, double Score, int Evaluations)
{
    /// <summary>Gets each axis divided by its reference, or zero for an axis that cannot be reached.</summary>
    public PlanAxes Normalized => new(Divide(Axes.Economy, References.Economy), Divide(Axes.Defense, References.Defense),
        Divide(Axes.Attack, References.Attack));

    /// <summary>Divides by a reference, treating a missing reference as unreachable.</summary>
    private static double Divide(double value, double reference) => reference > 0 ? value / reference : 0;
}
