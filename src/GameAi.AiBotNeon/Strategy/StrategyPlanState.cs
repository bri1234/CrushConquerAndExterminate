using GameAi.EconomyModel;

namespace GameAi.AiBotNeon.Strategy;

/// <summary>Preserves an immutable strategic package and ordered, typed goals in host saves.</summary>
internal sealed record StrategyPlanState(StrategyKind Kind, GoalState[] Goals, EconomyCapacityTargets? Capacity,
    long Reserve, Guid[] Sources, bool Emergency, string Reason)
{
    /// <summary>Copies the exact active package, including its original absolute deadlines.</summary>
    internal static StrategyPlanState? Capture(StrategyPlan? plan) => plan is null ? null : new(plan.Kind,
        plan.Demand.Goals.Select(GoalState.Capture).ToArray(), plan.Demand.HasCapacityTargets ? plan.Demand.Capacity : null,
        plan.ResourceReserve, plan.AllowedExpansionSourceIds.ToArray(), plan.IsEmergency, plan.Reason);

    /// <summary>Reconstructs the validated immutable package without issuing production.</summary>
    internal StrategyPlan Restore() => new(Kind, new(Goals.Select(goal => goal.Restore()), Capacity), Reserve, Sources, Emergency, Reason);
}

/// <summary>Serializes supported goal variants without accepting arbitrary runtime types.</summary>
internal sealed record GoalState(string Kind, Guid Id, int Product, int Count, EconomyGoalPriority Priority, int? Deadline)
{
    /// <summary>Copies a known goal with its stable identity.</summary>
    internal static GoalState Capture(EconomyGoal goal) => goal switch
    {
        EconomyUnitGoal unit => new("unit", unit.Id, unit.ProductId, unit.Count, unit.Priority, unit.DeadlineTick),
        EconomyBuildingGoal building => new("building", building.Id, building.ProductId, building.Count, building.Priority, building.DeadlineTick),
        EconomyUpgradeGoal upgrade => new("upgrade", upgrade.Id, upgrade.BuildingId, upgrade.Level, upgrade.Priority, upgrade.DeadlineTick),
        _ => throw new InvalidDataException("Unsupported saved goal."),
    };

    /// <summary>Restores the original concrete goal kind.</summary>
    internal EconomyGoal Restore() => Kind switch
    {
        "unit" => new EconomyUnitGoal(Id, Product, Count, Priority, Deadline),
        "building" => new EconomyBuildingGoal(Id, Product, Count, Priority, Deadline),
        "upgrade" => new EconomyUpgradeGoal(Id, Product, Count, Priority, Deadline),
        _ => throw new InvalidDataException("Unknown saved goal kind."),
    };
}
