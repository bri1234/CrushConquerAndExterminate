using GameAi.BuildOrder;

namespace GameAi.BuildPlanner;

/// <summary>Creates a build order for the scenario and options supplied when the planner was constructed.</summary>
public interface IBuildOrderPlanner
{
    /// <summary>Creates a normalized build order.</summary>
    /// <param name="cancellationToken">Checked before planning starts.</param>
    /// <returns>The build order to follow.</returns>
    BuildOrderStrategy CreateOrder(CancellationToken cancellationToken = default);
}
