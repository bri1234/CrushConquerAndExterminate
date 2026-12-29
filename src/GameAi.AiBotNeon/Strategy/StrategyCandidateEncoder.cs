using GameAi.BuildOrder;
using GameAi.EconomyModel;

namespace GameAi.AiBotNeon.Strategy;

/// <summary>Combines the strategy observation with a candidate's bounded outcomes for scalar neural ranking.</summary>
public static class StrategyCandidateEncoder
{
    /// <summary>The strategy network's input schema, independent of economic action features.</summary>
    public const string Schema = "neon-strategy-features-1";
    /// <summary>48 observation inputs, seven package indicators and 17 package measurements.</summary>
    public const int Count = 72;

    /// <summary>Encodes only currently available information and the proposed package.</summary>
    public static double[] Encode(StrategyObservation observation, EconomyDefinitions definitions, StrategyPlan candidate)
    {
        var features = new List<double>(Count);
        features.AddRange(StrategyFeatureEncoder.Encode(observation, definitions).Select(value => (double)value));
        foreach (StrategyKind kind in Enum.GetValues<StrategyKind>())
        {
            features.Add(candidate.Kind == kind ? 1 : 0);
        }
        var capacity = candidate.Demand.Capacity;
        var units = candidate.Demand.Goals.OfType<EconomyUnitGoal>().ToArray();
        var deadlines = candidate.Demand.Goals.Where(goal => goal.DeadlineTick is not null)
            .Select(goal => (double)(goal.DeadlineTick!.Value - observation.Economy.Tick) / definitions.TicksPerSecond);
        features.AddRange([
            candidate.IsEmergency ? 1 : 0,
            Scale(capacity.MaximumActiveSources, 4), Scale(capacity.TankersPerSource, 4),
            Scale(capacity.EconomicUpgradeLevel, 5), Scale(capacity.MaximumProducersPerType, 4),
            Scale(capacity.DesiredIncomePerSecond, 50), Scale(candidate.ResourceReserve, 1000),
            Scale(candidate.AllowedExpansionSourceIds.Count, 4), Scale(units.Sum(goal => goal.Count), 240),
            Scale(candidate.Demand.Goals.OfType<EconomyBuildingGoal>().Sum(goal => goal.Count), 12),
            Scale(candidate.Demand.Goals.OfType<EconomyUpgradeGoal>().Select(goal => goal.Level).DefaultIfEmpty().Max(), 5),
            Scale(candidate.Demand.Goals.Count(goal => goal.Priority == EconomyGoalPriority.Urgent), Math.Max(1, candidate.Demand.Goals.Count)),
            Scale(deadlines.DefaultIfEmpty(0).Min(), 120),
            Scale(UnitTarget(BuildOrderRoles.InfantryType1), 120), Scale(UnitTarget(BuildOrderRoles.InfantryType2), 120),
            Scale(UnitTarget(BuildOrderRoles.VehicleType1), 120),
            Scale(units.Sum(goal => Math.Max(0, goal.Count - observation.Economy.UnitCount(goal.ProductId, queued: true))), 240),
        ]);
        return features.ToArray();

        /// <summary>Extracts a faction-independent unit total from the package.</summary>
        int UnitTarget(string role) => definitions.Resolve(role) is { } product
            ? units.FirstOrDefault(goal => goal.ProductId == product.Id)?.Count ?? 0 : 0;
    }

    /// <summary>Clips a package measurement to its normalized input range.</summary>
    private static double Scale(double value, double range) => Math.Clamp(value / range, 0, 1);
}
