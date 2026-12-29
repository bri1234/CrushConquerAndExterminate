namespace GameAi.EconomyModel;

/// <summary>A small, demand-driven baseline for comparison with learned economy policies.</summary>
/// <remarks>
/// Issues at most one new intent per decision. Urgent goals precede bounded oil investment,
/// followed by normal goals and optional station upgrades. The host owns pending work and retries.
/// Command choices are deterministic; intent identifiers are fresh for each submission.
/// </remarks>
public sealed class ReferenceEconomyPolicy : IEconomyDecisionPolicy
{
    private readonly ReferenceEconomyPolicyOptions _options;

    /// <summary>Creates a controller with nonnegative investment limits.</summary>
    public ReferenceEconomyPolicy(ReferenceEconomyPolicyOptions? options = null)
    {
        _options = options ?? new();
        ArgumentOutOfRangeException.ThrowIfNegative(_options.MaximumActiveSources);
        ArgumentOutOfRangeException.ThrowIfNegative(_options.TankersPerSource);
        ArgumentOutOfRangeException.ThrowIfNegative(_options.EconomicUpgradeLevel);
    }

    /// <summary>Chooses one affordable action from current demand and observed commitments, or waits.</summary>
    public EconomyDecision Decide(EconomyDecisionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Rules.MaximumActions == 0)
        {
            return EconomyDecision.Wait;
        }

        var planner = new ReferenceEconomyPlanner(context);
        var goals = context.Demand.Goals.OrderByDescending(goal => goal.Priority)
            .ThenBy(goal => goal.DeadlineTick ?? int.MaxValue).ThenBy(goal => goal.Id).ToArray();
        foreach (var goal in goals.Where(goal => goal.Priority == EconomyGoalPriority.Urgent))
        {
            if (planner.Serve(goal) is { } action)
            {
                return Decision(action, goal.Id);
            }
        }

        var capacity = context.Demand.Capacity;
        var options = context.Demand.HasCapacityTargets ? _options with
        {
            MaximumActiveSources = capacity.MaximumActiveSources,
            TankersPerSource = capacity.TankersPerSource,
            EconomicUpgradeLevel = capacity.EconomicUpgradeLevel,
        } : _options;
        bool needsEconomy = context.Demand.HasCapacityTargets ? capacity.AllowsInvestment :
            goals.Any(goal => context.GetProgress(goal.Id) is { IsAvailable: true, IsComplete: false });
        if (needsEconomy)
        {
            if (planner.InvestInOil(options) is { } investment)
            {
                return Decision(investment);
            }

            if (planner.SavingForOil)
            {
                return EconomyDecision.Wait;
            }
        }

        foreach (var goal in goals.Where(goal => goal.Priority == EconomyGoalPriority.Normal))
        {
            if (planner.ExpandProduction(goal, capacity.MaximumProducersPerType) is { } expansion)
            {
                return Decision(expansion, goal.Id);
            }
            if (planner.Serve(goal) is { } action)
            {
                return Decision(action, goal.Id);
            }
        }

        return needsEconomy && planner.UpgradeEconomy(options) is { } upgrade
            ? Decision(upgrade) : EconomyDecision.Wait;
    }

    /// <summary>Creates a new identity; observed and pending coverage prevent duplicate production.</summary>
    private static EconomyDecision Decision(EconomyAction action, Guid? goalId = null) =>
        new([new(Guid.NewGuid(), action, goalId)]);
}
