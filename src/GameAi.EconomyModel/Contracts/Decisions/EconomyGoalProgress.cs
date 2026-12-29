namespace GameAi.EconomyModel;

/// <summary>Actual completion and expected coverage of a desired total.</summary>
/// <param name="Current">Observed available count or current upgrade level.</param>
/// <param name="Covered">Expected total including outstanding work and pending deployments that consume units.</param>
/// <param name="Target">Desired count or level.</param>
/// <param name="IsAvailable">False when an instance-specific upgrade target no longer exists.</param>
public sealed record EconomyGoalProgress(long Current, long Covered, long Target, bool IsAvailable = true)
{
    /// <summary>Gets the amount not covered by completed or outstanding work; unavailable targets cannot be ordered.</summary>
    public long Uncovered => IsAvailable ? Math.Max(0, Target - Covered) : 0;

    /// <summary>Gets whether actual completion currently meets the target; queued work does not count.</summary>
    public bool IsComplete => IsAvailable && Current >= Target;

    /// <summary>Evaluates a validated goal against one context, without retaining mutable state.</summary>
    internal static EconomyGoalProgress Measure(EconomyGoal goal, EconomyDecisionContext context)
    {
        if (goal is EconomyUpgradeGoal upgrade)
        {
            return MeasureUpgrade(upgrade, context);
        }

        bool isBuilding = goal is EconomyBuildingGoal;
        int id = isBuilding ? ((EconomyBuildingGoal)goal).ProductId : ((EconomyUnitGoal)goal).ProductId;
        int target = isBuilding ? ((EconomyBuildingGoal)goal).Count : ((EconomyUnitGoal)goal).Count;
        long current = isBuilding
            ? context.Observation.Buildings.Count(building => building.DefinitionId == id)
            : context.Observation.Units.GetValueOrDefault(id)?.Available ?? 0;
        long covered = current;

        foreach (var order in context.Observation.Orders)
        {
            if (order.UpgradeTargetId is null)
            {
                covered += CompletionCount(id, isBuilding, order.ProductId, order.RemainingCount,
                    grantsUnits: order.ProducerId != 0, context.Definitions);
            }
        }

        foreach (var pending in context.PendingActions)
        {
            var action = pending.Intent.Action;
            if (action.Kind == EconomyActionKind.Produce)
            {
                covered += CompletionCount(id, isBuilding, action.ProductId, action.Quantity, true, context.Definitions);
            }
            else if (action.Kind == EconomyActionKind.Deploy)
            {
                if (isBuilding && context.Definitions.Products[action.ProductId].DeploymentTarget == id)
                {
                    covered++;
                }
                else if (!isBuilding && action.ProductId == id)
                {
                    covered--;
                }
            }
        }

        return new(current, Math.Max(0, covered), target);
    }

    /// <summary>Counts direct products and units granted when a produced building completes.</summary>
    private static long CompletionCount(int targetId, bool isBuilding, int productId, int quantity,
        bool grantsUnits, EconomyDefinitions definitions)
    {
        var product = definitions.Products[productId];
        if (productId == targetId || !isBuilding && grantsUnits && product.GrantedUnitId == targetId)
        {
            return quantity;
        }

        return 0;
    }

    /// <summary>Counts an in-progress upgrade once, including faction-wide upgrades and paused work.</summary>
    private static EconomyGoalProgress MeasureUpgrade(EconomyUpgradeGoal goal, EconomyDecisionContext context)
    {
        var building = context.Observation.Buildings.FirstOrDefault(building => building.Id == goal.BuildingId);
        if (building is null)
        {
            return new(0, 0, goal.Level, IsAvailable: false);
        }

        var definition = context.Definitions.Products[building.DefinitionId];

        /// <summary>Checks whether an upgrade affects this instance directly or through a faction-wide level.</summary>
        bool Applies(int targetId)
        {
            return targetId == building.Id || definition.FactionWideLevel && context.Observation.Buildings.Any(
                candidate => candidate.Id == targetId && candidate.DefinitionId == building.DefinitionId);
        }

        bool upgrading = context.Observation.Orders.Any(order => order.UpgradeTargetId is int target && Applies(target)) ||
            context.PendingActions.Any(pending => pending.Intent.Action.Kind == EconomyActionKind.Upgrade &&
                Applies(pending.Intent.Action.TargetId));
        return new(building.Level, building.Level + (upgrading ? 1 : 0), goal.Level);
    }
}
