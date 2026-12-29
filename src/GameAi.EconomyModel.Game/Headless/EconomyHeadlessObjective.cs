namespace GameAi.EconomyModel.Game;

/// <summary>Scores completed strategic outcomes and useful income; no accepted command or raw asset count earns reward.</summary>
public static class EconomyHeadlessObjective
{
    /// <summary>Documents the complete objective stored alongside reproducible results.</summary>
    public const string Description = "0.35 * final fulfillment + 0.40 * mean fulfillment + 0.20 * demand-relative income utility + 0.05 * deadline satisfaction - 0.05 * resource stall fraction - 0.03 * idle cash fraction - 0.05 * rejection fraction";

    /// <summary>Combines normalized measurements without an income cap tied to starting money.</summary>
    public static double Score(double finalFulfillment, double meanFulfillment, double incomeUtility,
        double deadlineSatisfaction, double stalls, double idleCash, double rejections)
        => 0.35 * finalFulfillment + 0.40 * meanFulfillment + 0.20 * incomeUtility + 0.05 * deadlineSatisfaction
            - 0.05 * stalls - 0.03 * idleCash - 0.05 * rejections;

    /// <summary>Protects current strategic reserves and savings for relevant prerequisites, rather than every expensive catalog item.</summary>
    public static long ProtectedCash(EconomyHeadlessDemandPhase phase, EconomyDefinitions definitions)
    {
        var relevant = new HashSet<int>();
        int level = phase.Capacity?.EconomicUpgradeLevel ?? 0;
        foreach (var goal in phase.Goals.Where(goal => goal.Target > 0))
        {
            Include(definitions.Resolve(goal.Role));
            if (goal.Kind == EconomyHeadlessGoalKind.Upgrade)
            {
                level = Math.Max(level, goal.Target);
            }
        }
        if (phase.Capacity?.AllowsInvestment == true)
        {
            foreach (string role in new[] { "PowerStation", "Tanker", "OilExtractor", "ExtractorVehicle" })
            {
                Include(definitions.Resolve(role));
            }
        }
        if (level > 0)
        {
            Include(definitions.Resolve("ResearchBuilding"));
        }
        long nextCost = relevant.Select(id => (long)definitions.Products[id].Cost).DefaultIfEmpty(0).Max();
        if (level > 0)
        {
            nextCost = Math.Max(nextCost, definitions.Upgrades.Take(Math.Min(level + 1, definitions.Upgrades.Count)).Max(upgrade => (long)upgrade.Cost));
        }
        long preparation = nextCost + (long)((phase.Capacity?.DesiredIncomePerSecond ?? 0) * 60);
        return phase.ResourceReserve > long.MaxValue - preparation ? long.MaxValue : phase.ResourceReserve + preparation;

        /// <summary>Collects the current request's producer and weapons dependencies with a cycle guard.</summary>
        void Include(EconomyProduct? product)
        {
            if (product is null || !relevant.Add(product.Id))
            {
                return;
            }
            level = Math.Max(level, Math.Max(product.RequiredLevel, product.RequiredWeaponsLevel));
            Include(definitions.Products.GetValueOrDefault(product.ProducerId));
            Include(definitions.Products.GetValueOrDefault(product.RequiredWeaponsDefinitionId));
        }
    }
}
