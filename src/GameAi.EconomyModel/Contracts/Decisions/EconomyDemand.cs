namespace GameAi.EconomyModel;

/// <summary>A complete immutable snapshot of the bot's current goals.</summary>
/// <remarks>
/// An omitted goal is withdrawn but does not cancel accepted production. Managers must aggregate
/// requests before publishing: duplicate goal IDs or targets are rejected, never added together.
/// Catalog-dependent checks are performed when constructing the decision context.
/// </remarks>
public sealed class EconomyDemand
{
    /// <summary>Gets an empty demand, which does not itself forbid economic investment.</summary>
    public static EconomyDemand Empty { get; } = new([]);

    /// <summary>Gets goals in the order supplied by the bot.</summary>
    public IReadOnlyList<EconomyGoal> Goals { get; }

    /// <summary>Gets persistent strategic capacity requests, independent of temporary production completion.</summary>
    public EconomyCapacityTargets Capacity { get; }

    /// <summary>Gets whether strategy explicitly supplied investment limits; explicit zero limits disable automatic oil investments.</summary>
    public bool HasCapacityTargets { get; }

    /// <summary>Copies and validates goals without retaining caller-owned collections.</summary>
    public EconomyDemand(IEnumerable<EconomyGoal> goals, EconomyCapacityTargets? capacity = null)
    {
        ArgumentNullException.ThrowIfNull(goals);
        HasCapacityTargets = capacity is not null;
        Capacity = capacity ?? new();
        Capacity.Validate();
        var copy = goals.ToArray();
        var ids = new HashSet<Guid>();
        var targets = new HashSet<(Type Kind, int Target)>();

        foreach (var goal in copy)
        {
            ArgumentNullException.ThrowIfNull(goal);
            if (goal.Id == Guid.Empty || !ids.Add(goal.Id) || !Enum.IsDefined(goal.Priority) || goal.DeadlineTick < 0)
            {
                throw new ArgumentException("Goals require unique nonempty IDs, known priorities and nonnegative deadlines.", nameof(goals));
            }

            (int target, int amount) = goal switch
            {
                EconomyUnitGoal unit => (unit.ProductId, unit.Count),
                EconomyBuildingGoal building => (building.ProductId, building.Count),
                EconomyUpgradeGoal upgrade => (upgrade.BuildingId, upgrade.Level),
                _ => throw new ArgumentException("Unknown economy goal type.", nameof(goals)),
            };

            if (target <= 0 || amount < 0 || !targets.Add((goal.GetType(), target)))
            {
                throw new ArgumentException("Goals require positive, distinct targets and nonnegative totals.", nameof(goals));
            }
        }

        Goals = Array.AsReadOnly(copy);
    }
}
