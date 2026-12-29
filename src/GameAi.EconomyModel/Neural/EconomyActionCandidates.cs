namespace GameAi.EconomyModel;

/// <summary>One feasible model action, without an execution identity; null means wait.</summary>
public sealed record EconomyActionCandidate(EconomyAction? Action, Guid? GoalId = null)
{
    /// <summary>Creates a fresh submission identity only after the policy has selected this candidate.</summary>
    public EconomyDecision Decide() => Action is null ? EconomyDecision.Wait : new([new(Guid.NewGuid(), Action, GoalId)]);
}

/// <summary>A bounded, shared action shortlist for training and inference using the reference prerequisite resolver.</summary>
public static class EconomyActionCandidates
{
    /// <summary>Identifies shortlist semantics stored with trained weights.</summary>
    public const string Schema = "economy-candidates-2";

    /// <summary>Offers waiting, each goal's next step, and bounded source, fleet and conversion investments.</summary>
    public static IReadOnlyList<EconomyActionCandidate> Create(EconomyDecisionContext context, bool legacy = false)
    {
        ArgumentNullException.ThrowIfNull(context);
        var candidates = new List<EconomyActionCandidate> { new(null) };
        if (context.Rules.MaximumActions == 0)
        {
            return candidates.AsReadOnly();
        }

        var planner = new ReferenceEconomyPlanner(context);
        foreach (var goal in context.Demand.Goals.OrderByDescending(goal => goal.Priority)
            .ThenBy(goal => goal.DeadlineTick ?? int.MaxValue).ThenBy(goal => goal.Id))
        {
            Add(candidates, planner.Serve(goal), goal.Id);
            if (!legacy)
            {
                Add(candidates, planner.ExpandProduction(goal, context.Demand.Capacity.MaximumProducersPerType), goal.Id);
            }
        }

        bool persistent = !legacy && context.Demand.Capacity.AllowsInvestment;
        bool incomplete = context.Demand.Goals.Any(goal => context.GetProgress(goal.Id) is { IsAvailable: true, IsComplete: false });
        if (persistent || (legacy || !context.Demand.HasCapacityTargets) && incomplete)
        {
            int sourceLimit = persistent ? context.Demand.Capacity.MaximumActiveSources : 2;
            int tankerLimit = persistent ? context.Demand.Capacity.TankersPerSource : 4;
            for (int sources = 1; sources <= sourceLimit; sources++)
            {
                for (int tankers = 1; tankers <= tankerLimit; tankers++)
                {
                    Add(candidates, planner.InvestInOil(new() { MaximumActiveSources = sources, TankersPerSource = tankers }));
                }
            }

            int upgradeLimit = persistent ? context.Demand.Capacity.EconomicUpgradeLevel : 2;
            Add(candidates, planner.UpgradeEconomy(new() { EconomicUpgradeLevel = upgradeLimit }));
            if (!legacy)
            {
                foreach (var source in context.Observation.Sources.Where(source => source.Oil > 0 &&
                    source.ExtractorId == 0 && !source.Deploying && context.Constraints.AllowedExpansionSourceIds.Contains(source.Id))
                    .OrderBy(source => source.TravelTicks).ThenBy(source => source.Id).Take(4))
                {
                    Add(candidates, new ReferenceEconomyPlanner(context, source.Id).InvestInOil(new()
                    {
                        MaximumActiveSources = sourceLimit, TankersPerSource = tankerLimit,
                    }));
                }
            }
        }

        return candidates.AsReadOnly();
    }

    /// <summary>Deduplicates command payloads, retaining the highest-priority goal when several goals share prerequisites.</summary>
    private static void Add(List<EconomyActionCandidate> candidates, EconomyAction? action, Guid? goalId = null)
    {
        if (action is not null && !candidates.Any(candidate => candidate.Action == action))
        {
            candidates.Add(new(action, goalId));
        }
    }
}
