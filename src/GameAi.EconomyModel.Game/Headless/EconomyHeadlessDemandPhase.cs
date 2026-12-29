namespace GameAi.EconomyModel.Game;

/// <summary>Identifies the outcome requested by a scripted strategy.</summary>
public enum EconomyHeadlessGoalKind
{
    /// <summary>A living unit total.</summary>
    Units,
    /// <summary>An operational building total.</summary>
    Buildings,
    /// <summary>The level of an available building of the requested role.</summary>
    Upgrade,
}

/// <summary>A faction-independent strategic request; deadlines are relative to phase activation.</summary>
public sealed record EconomyHeadlessGoal(string Role, int Target, EconomyHeadlessGoalKind Kind = EconomyHeadlessGoalKind.Units,
    EconomyGoalPriority Priority = EconomyGoalPriority.Normal, int? DeadlineAfterTicks = null);

/// <summary>A complete current strategy snapshot, published only after its activation tick.</summary>
public sealed record EconomyHeadlessDemandPhase(int Tick, IReadOnlyList<EconomyHeadlessGoal> Goals,
    EconomyCapacityTargets? Capacity = null, long ResourceReserve = 0)
{
    /// <summary>Resolves roles and current building identities without revealing later phases to the policy.</summary>
    public EconomyDemand CreateDemand(EconomyDefinitions definitions, EconomyObservation? observation)
    {
        var goals = new List<EconomyGoal>();
        for (int index = 0; index < Goals.Count; index++)
        {
            var request = Goals[index];
            var product = definitions.Resolve(request.Role)
                ?? throw new ArgumentException($"Unknown economic role: {request.Role}");
            var id = GoalId(product.Id, request.Kind);
            int? deadline = request.DeadlineAfterTicks is int delay ? checked(Tick + delay) : null;
            switch (request.Kind)
            {
                case EconomyHeadlessGoalKind.Units when !product.IsBuilding:
                    goals.Add(new EconomyUnitGoal(id, product.Id, request.Target, request.Priority, deadline));
                    break;
                case EconomyHeadlessGoalKind.Buildings when product.IsBuilding:
                    goals.Add(new EconomyBuildingGoal(id, product.Id, request.Target, request.Priority, deadline));
                    break;
                case EconomyHeadlessGoalKind.Upgrade when product is { IsBuilding: true, Upgradeable: true }:
                    if (request.Target >= definitions.Upgrades.Count)
                    {
                        throw new ArgumentException("Upgrade target exceeds the supported technology level.");
                    }
                    // A destroyed instance is replaced by a prerequisite request, then a fresh observed target.
                    var target = observation?.Buildings.Where(building => building.DefinitionId == product.Id)
                        .OrderByDescending(building => building.Level).ThenBy(building => building.Id).FirstOrDefault();
                    if (target is null && Goals.Any(goal => goal.Role == request.Role && goal.Kind == EconomyHeadlessGoalKind.Buildings && goal.Target > 0))
                    {
                        // The explicit building request already covers this upgrade's missing prerequisite.
                        break;
                    }
                    id = GoalId(product.Id, request.Kind, target?.Id ?? 0);
                    goals.Add(target is null ? new EconomyBuildingGoal(id, product.Id, request.Target == 0 ? 0 : 1, request.Priority, deadline) :
                        new EconomyUpgradeGoal(id, target.Id, request.Target, request.Priority, deadline));
                    break;
                default:
                    throw new ArgumentException($"Invalid goal kind for role: {request.Role}");
            }
        }
        return new(goals, Capacity);
    }

    /// <summary>Keeps IDs stable across target changes and request ordering, replacing instance-specific IDs after a loss.</summary>
    private static Guid GoalId(int product, EconomyHeadlessGoalKind kind, int building = 0) =>
        new(product, (short)kind, 0, (byte)(building >> 24), (byte)(building >> 16), (byte)(building >> 8), (byte)building, 0, 0, 0, 2);

    /// <summary>Validates phase timing and targets independently of a faction catalog.</summary>
    public void Validate(int maximumTicks)
    {
        if (Tick < 0 || Tick >= maximumTicks || ResourceReserve < 0 || Goals is null ||
            Goals.Any(goal => goal is null || string.IsNullOrWhiteSpace(goal.Role) || goal.Target < 0 ||
                !Enum.IsDefined(goal.Kind) || !Enum.IsDefined(goal.Priority) || goal.DeadlineAfterTicks < 0 ||
                goal.DeadlineAfterTicks > int.MaxValue - Tick) ||
            Goals.Select(goal => (goal.Kind, goal.Role)).Distinct().Count() != Goals.Count)
        {
            throw new ArgumentException("Invalid headless economic demand phase.");
        }
        Capacity?.Validate();
    }
}
