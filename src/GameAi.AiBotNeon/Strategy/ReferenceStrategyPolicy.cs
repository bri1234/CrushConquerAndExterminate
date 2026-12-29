using GameAi.BuildOrder;
using GameAi.EconomyModel;

namespace GameAi.AiBotNeon.Strategy;

/// <summary>A deterministic teacher balancing income, output, composition and recovery.</summary>
public sealed class ReferenceStrategyPolicy : IStrategyPolicy
{
    /// <inheritdoc/>
    public double Score(StrategyObservation observation, EconomyDefinitions definitions, StrategyPlan candidate)
    {
        double income = observation.Economy.Metrics.IncomePerSecond;
        int army = observation.ArmyCount(definitions);
        int queued = observation.Economy.Orders.Where(order => order.UpgradeTargetId is null &&
            definitions.Products[order.ProductId] is { IsBuilding: false, IsTanker: false, DeploymentTarget: 0 })
            .Sum(order => order.RemainingCount);

        return candidate.Kind switch
        {
            StrategyKind.Recovery => 1000,
            StrategyKind.Replacement => 900 + Math.Min(50, observation.NearbyThreatStrength),
            StrategyKind.Bootstrap => observation.HasIncomeChain(definitions) ? 5 : 300,
            StrategyKind.Growth => income < candidate.Demand.Capacity.DesiredIncomePerSecond &&
                observation.Economy.Resources < Math.Max(2500, observation.OutstandingCosts) ? 85 : 25,
            StrategyKind.Production => queued >= 4 && income >= 12 && observation.Economy.Resources >= 500 ? 80 : 35,
            StrategyKind.MixedArmy => army >= 16 || observation.VisibleEnemyStrength >= 4 ? 65 : 20,
            StrategyKind.Technology => army >= 24 ? 75 : 15,
            _ => throw new ArgumentOutOfRangeException(nameof(candidate)),
        };
    }
}
