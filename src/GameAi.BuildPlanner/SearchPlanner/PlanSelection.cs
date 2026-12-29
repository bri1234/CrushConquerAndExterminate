namespace GameAi.BuildPlanner;

/// <summary>
/// Rates measured axes against normalized priorities with an achievement scalarization: the weakest
/// axis relative to its priority decides, and a small share of the sum of all axes breaks ties.
/// Each axis is divided by its reference, the best value any plan reaches on that axis alone. A
/// weighted sum is not used, because it tends to pick the extremes, pure economy or pure military,
/// instead of the mixes that the priorities ask for.
/// </summary>
internal static class PlanSelection
{
    /// <summary>
    /// Computes min over the prioritized axes of axis / (reference · priority), plus epsilon times the
    /// sum of axis / reference. Axes without a positive, finite reference cannot be reached and are
    /// left out; an infinite reference leaves an axis out of the tie-break as well.
    /// </summary>
    public static double Score(PlanAxes axes, PlanAxes priorities, PlanAxes references, double epsilon)
    {
        double weakest = double.PositiveInfinity, sum = 0;
        for (int axis = 0; axis < PlanAxes.Count; axis++)
        {
            double reference = references[axis];
            if (!(reference > 0))
            {
                continue;
            }

            double normalized = axes[axis] / reference;
            sum += normalized;
            if (priorities[axis] > 0 && !double.IsPositiveInfinity(reference))
            {
                weakest = Math.Min(weakest, normalized / priorities[axis]);
            }
        }

        return (double.IsPositiveInfinity(weakest) ? 0 : weakest) + epsilon * sum;
    }
}
