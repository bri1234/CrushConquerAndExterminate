namespace GameAi.EconomyModel;

/// <summary>Relative urgency of a goal; neither value bypasses spending constraints.</summary>
public enum EconomyGoalPriority
{
    /// <summary>A regular strategic request.</summary>
    Normal,

    /// <summary>A request to prefer over regular goals where feasible.</summary>
    Urgent
}

/// <summary>A desired outcome, not an instruction to add another quantity on every decision.</summary>
/// <param name="Id">Stable identifier while this goal remains active.</param>
/// <param name="Priority">Relative urgency without a guarantee of completion.</param>
/// <param name="DeadlineTick">Optional absolute tick preference; passing it does not withdraw the goal.</param>
public abstract record EconomyGoal(Guid Id, EconomyGoalPriority Priority, int? DeadlineTick);

/// <summary>Desired available unit count; losses reopen demand and outstanding production covers the shortfall.</summary>
public sealed record EconomyUnitGoal(Guid Id, int ProductId, int Count,
    EconomyGoalPriority Priority = EconomyGoalPriority.Normal, int? DeadlineTick = null)
    : EconomyGoal(Id, Priority, DeadlineTick);

/// <summary>Desired operational building count of one definition, including deployed buildings.</summary>
public sealed record EconomyBuildingGoal(Guid Id, int ProductId, int Count,
    EconomyGoalPriority Priority = EconomyGoalPriority.Normal, int? DeadlineTick = null)
    : EconomyGoal(Id, Priority, DeadlineTick);

/// <summary>Desired level of one building instance; a lost target remains unavailable until the bot replaces the goal.</summary>
public sealed record EconomyUpgradeGoal(Guid Id, int BuildingId, int Level,
    EconomyGoalPriority Priority = EconomyGoalPriority.Normal, int? DeadlineTick = null)
    : EconomyGoal(Id, Priority, DeadlineTick);
