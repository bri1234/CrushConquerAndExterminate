using GameAi.BuildOrder;
using GameAi.EconomyModel;

namespace GameAi.AiBotNeon.Strategy;

/// <summary>One visible source with conservative local expansion permission; travel time is an estimate.</summary>
public sealed record StrategyOilSource(Guid EntityId, int Oil, int TravelTicks, bool Own, bool Allowed);

/// <summary>Detached past-and-present strategy inputs, suitable for a reference policy or later neural training.</summary>
/// <remarks>Visible and remembered enemy strength are approximate combat-unit counts, not combat simulations.</remarks>
public sealed record StrategyObservation(EconomyObservation Economy,
    IReadOnlyDictionary<int, int> PresentBuildings, IReadOnlyDictionary<int, int> ExpectedBuildings,
    IReadOnlyList<StrategyOilSource> Sources, IReadOnlyList<int> MissingEstablishedBuildings,
    int MaximumTechnologyLevel, bool WasEconomyEstablished, int RecentUnitLosses, int RecentBuildingLosses,
    int Kills, int Losses, double VisibleEnemyStrength, double RememberedEnemyStrength,
    double NearbyThreatStrength, long OutstandingCosts)
{
    /// <summary>Counts currently visible airborne enemies; no hidden production is inferred.</summary>
    public int EnemyAircraft { get; init; }
    /// <summary>Counts currently visible armed ground vehicles.</summary>
    public int EnemyVehicles { get; init; }
    /// <summary>Counts visible enemy weapons able to attack aircraft.</summary>
    public int EnemyAirDefenses { get; init; }
    /// <summary>Counts damaged own combat vehicles that can use a repair bay.</summary>
    public int DamagedVehicles { get; init; }
    /// <summary>Gets the strategy active before this observation was captured.</summary>
    public StrategyKind? ActiveStrategy { get; init; }

    /// <summary>Gets the tick at which the current strategy began.</summary>
    public int StrategySinceTick { get; init; }

    /// <summary>Gets the currently protected resource amount.</summary>
    public long ResourceReserve { get; init; }

    /// <summary>Gets the number of owned extractors with visible usable oil.</summary>
    public int ActiveSources => Sources.Count(source => source.Own && source.Oil > 0);

    /// <summary>Counts actual operational buildings of one role.</summary>
    public int OperationalBuildings(EconomyDefinitions definitions, string role) =>
        definitions.Resolve(role) is { } product ? Economy.Buildings.Count(building => building.DefinitionId == product.Id) : 0;

    /// <summary>Counts existing, constructing, queued and deployable building coverage of one role.</summary>
    public int CoveredBuildings(EconomyDefinitions definitions, string role) =>
        definitions.Resolve(role) is { } product ? ExpectedBuildings.GetValueOrDefault(product.Id) : 0;

    /// <summary>Gets whether the basic oil-income chain is currently operational.</summary>
    public bool HasIncomeChain(EconomyDefinitions definitions) =>
        OperationalBuildings(definitions, BuildOrderRoles.Headquarters) > 0 && ActiveSources > 0 &&
        OperationalBuildings(definitions, BuildOrderRoles.PowerStation) > 0 &&
        definitions.Resolve(BuildOrderRoles.Tanker) is { } tanker && Economy.UnitCount(tanker.Id) > 0;

    /// <summary>Counts living combat units, excluding economic and deployment vehicles.</summary>
    public int ArmyCount(EconomyDefinitions definitions) => Economy.Units.Sum(pair =>
        definitions.Products[pair.Key] is { IsBuilding: false, IsTanker: false, DeploymentTarget: 0 } ? pair.Value.Available : 0);
}
