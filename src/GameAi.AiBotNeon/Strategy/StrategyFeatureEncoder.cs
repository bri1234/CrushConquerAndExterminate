using GameAi.BuildOrder;
using GameAi.EconomyModel;

namespace GameAi.AiBotNeon.Strategy;

/// <summary>Encodes a fixed, faction-independent observation for future strategy imitation and scoring.</summary>
public static class StrategyFeatureEncoder
{
    /// <summary>The independent strategy observation schema; economic model schemas remain unchanged.</summary>
    public const string Schema = "neon-strategy-observation-1";

    /// <summary>The number of normalized strategy inputs.</summary>
    public const int Count = 48;

    /// <summary>Encodes current capability, commitments, past pressure and strategy age without future information.</summary>
    public static float[] Encode(StrategyObservation observation, EconomyDefinitions definitions)
    {
        var state = observation.Economy;
        var rates = state.Metrics;
        var features = new List<float>(Count)
        {
            Log(state.Resources), Scale(rates.IncomePerSecond, 50), Scale(rates.SpendingPerSecond, 50),
            (float)Math.Clamp((rates.IncomePerSecond - rates.SpendingPerSecond) / 50, -1, 1),
            Log(observation.OutstandingCosts), Log(observation.ResourceReserve),
            Scale(observation.ArmyCount(definitions), 100),
            Scale(state.Orders.Where(order => order.UpgradeTargetId is null &&
                definitions.Products[order.ProductId] is { IsBuilding: false, IsTanker: false, DeploymentTarget: 0 })
                .Sum(order => order.RemainingCount), 100),
        };
        foreach (string role in new[] { BuildOrderRoles.Headquarters, BuildOrderRoles.PowerStation,
            BuildOrderRoles.OilExtractor, BuildOrderRoles.InfantryFactory, BuildOrderRoles.VehicleFactory, BuildOrderRoles.ResearchBuilding })
        {
            features.Add(Scale(observation.OperationalBuildings(definitions, role), 4));
        }
        foreach (string role in new[] { BuildOrderRoles.WeaponsBuilding, BuildOrderRoles.InfantryFactory,
            BuildOrderRoles.VehicleFactory, BuildOrderRoles.PowerStation })
        {
            int id = definitions.Roles[role];
            features.Add(Scale(state.Buildings.Where(building => building.DefinitionId == id)
                .Select(building => building.Level).DefaultIfEmpty().Max(), 5));
        }
        features.AddRange([
            Scale(observation.ActiveSources, 4), Scale(observation.Sources.Count(source => source.Allowed && !source.Own), 4),
            Log(observation.Sources.Where(source => source.Own).Sum(source => (long)source.Oil)),
            Scale(observation.Sources.Where(source => source.Own).Select(source => (double)source.TravelTicks)
                .DefaultIfEmpty().Average(), 30 * definitions.TicksPerSecond),
            Scale(rates.BlockedTankerFraction, 1), Scale(rates.LoadedTankerFraction, 1),
            Scale(observation.RecentUnitLosses, 20), Scale(observation.RecentBuildingLosses, 8),
            Scale(observation.VisibleEnemyStrength, 50), Scale(observation.RememberedEnemyStrength, 50),
            Scale(observation.NearbyThreatStrength, 20), Scale(observation.MaximumTechnologyLevel, 5),
            observation.HasIncomeChain(definitions) ? 1 : 0, observation.WasEconomyEstablished ? 1 : 0,
            Scale(state.Tick, 20 * 60 * definitions.TicksPerSecond),
            Scale(state.Tick - observation.StrategySinceTick, 120 * definitions.TicksPerSecond),
            Scale(observation.MissingEstablishedBuildings.Count, 8),
            Log(Math.Max(0, state.Resources - observation.OutstandingCosts - observation.ResourceReserve)),
            Scale(rates.CompletedUnitsPerSecond, 1), Scale(observation.Kills, 50), Scale(observation.Losses, 50),
        ]);
        foreach (StrategyKind kind in Enum.GetValues<StrategyKind>())
        {
            features.Add(observation.ActiveStrategy == kind ? 1 : 0);
        }
        features.Add(Scale(observation.ExpectedBuildings.Values.Sum() - observation.PresentBuildings.Values.Sum(), 8));
        features.Add(Scale(state.Orders.Count(order => order.UpgradeTargetId is not null), 4));
        return features.ToArray();
    }

    /// <summary>Compresses absolute quantities while preserving distinctions between small and large requests.</summary>
    private static float Log(long value) => (float)Math.Clamp(Math.Log(1.0 + Math.Max(0, value)) / Math.Log(100001), 0, 1);

    /// <summary>Bounds a nonnegative scalar to its declared observation range.</summary>
    private static float Scale(double value, double range) => (float)Math.Clamp(value / range, 0, 1);
}
