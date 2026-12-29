using GameAi.BuildOrder;

namespace GameAi.BuildPlanner;

/// <summary>Defines the six fixed opening strategies available to the planner.</summary>
public static class StrategyBuildOrderPresets
{
    public const string OilExpansion = "oil-expansion";
    public const string ResearchEconomy = "research-economy";
    public const string FortifiedOpening = "fortified-opening";
    public const string InfantryRush = "infantry-rush";
    public const string PassiveIncome = "passive-income";
    public const string AirPower = "air-power";

    /// <summary>Creates the faction-specific orders by resolving shared role names against the catalog.</summary>
    public static IReadOnlyList<StrategyBuildOrderPreset> Create(BuildOrderCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        return
        [
            new(OilExpansion, Order(
                Build(catalog, BuildOrderRoles.PowerStation, 1),
                Build(catalog, BuildOrderRoles.PowerStation, 2),
                Build(catalog, BuildOrderRoles.VehicleFactory, 1),
                Deploy(catalog, BuildOrderRoles.OilExtractor, 2),
                Build(catalog, BuildOrderRoles.PowerStation, 3),
                Build(catalog, BuildOrderRoles.PowerStation, 4),
                Build(catalog, BuildOrderRoles.ResearchBuilding, 1)), MinimumOilSources: 2),

            new(ResearchEconomy, Order(
                Build(catalog, BuildOrderRoles.PowerStation, 1),
                Build(catalog, BuildOrderRoles.ResearchBuilding, 1),
                Upgrade(catalog, BuildOrderRoles.ResearchBuilding, 1),
                Build(catalog, BuildOrderRoles.PowerStation, 2),
                Upgrade(catalog, BuildOrderRoles.PowerStation, 2, buildings: 2),
                Build(catalog, BuildOrderRoles.VehicleFactory, 1),
                Deploy(catalog, BuildOrderRoles.OilExtractor, 2),
                Build(catalog, BuildOrderRoles.PowerStation, 3)), MinimumTechnologyLevel: 2, MinimumOilSources: 2),

            new(FortifiedOpening, Order(
                Build(catalog, BuildOrderRoles.PowerStation, 1),
                Build(catalog, BuildOrderRoles.WeaponsBuilding, 1),
                Build(catalog, BuildOrderRoles.ResearchBuilding, 1),
                Upgrade(catalog, BuildOrderRoles.WeaponsBuilding, 2),
                Build(catalog, BuildOrderRoles.TowerLevel2, 2),
                Build(catalog, BuildOrderRoles.RepairBuilding, 1),
                Build(catalog, BuildOrderRoles.VehicleFactory, 1),
                Deploy(catalog, BuildOrderRoles.OilExtractor, 2),
                Build(catalog, BuildOrderRoles.PowerStation, 2)), MinimumTechnologyLevel: 2, MinimumOilSources: 2),

            new(InfantryRush, Order(
                Build(catalog, BuildOrderRoles.PowerStation, 1),
                Build(catalog, BuildOrderRoles.ResearchBuilding, 1),
                Build(catalog, BuildOrderRoles.InfantryFactory, 2),
                Upgrade(catalog, BuildOrderRoles.InfantryFactory, 1),
                Produce(catalog, BuildOrderRoles.InfantryType2, 20)), MinimumTechnologyLevel: 1, MinimumOilSources: 1),

            new(PassiveIncome, Order(
                Build(catalog, BuildOrderRoles.PowerStation, 1),
                Build(catalog, BuildOrderRoles.ResearchBuilding, 1),
                Upgrade(catalog, BuildOrderRoles.ResearchBuilding, 1),
                Upgrade(catalog, BuildOrderRoles.Headquarters, 5),
                Build(catalog, BuildOrderRoles.HighYieldBuilding, 2),
                Build(catalog, BuildOrderRoles.WeaponsBuilding, 1),
                Upgrade(catalog, BuildOrderRoles.WeaponsBuilding, 2),
                Build(catalog, BuildOrderRoles.TowerLevel2, 1)), MinimumTechnologyLevel: 5, MinimumOilSources: 1),

            new(AirPower, Order(
                Build(catalog, BuildOrderRoles.PowerStation, 1),
                Build(catalog, BuildOrderRoles.PowerStation, 2),
                Build(catalog, BuildOrderRoles.VehicleFactory, 1),
                Deploy(catalog, BuildOrderRoles.OilExtractor, 2),
                Build(catalog, BuildOrderRoles.PowerStation, 3),
                Build(catalog, BuildOrderRoles.ResearchBuilding, 1),
                Build(catalog, BuildOrderRoles.WeaponsBuilding, 1),
                Upgrade(catalog, BuildOrderRoles.WeaponsBuilding, 3),
                Build(catalog, BuildOrderRoles.TowerLevel3, 1),
                Upgrade(catalog, BuildOrderRoles.VehicleFactory, 5),
                Build(catalog, BuildOrderRoles.VehicleFactory, 2),
                Upgrade(catalog, BuildOrderRoles.VehicleFactory, 5, buildings: 2),
                Produce(catalog, BuildOrderRoles.AircraftType1, 6)), MinimumTechnologyLevel: 5, MinimumOilSources: 2),
        ];
    }

    /// <summary>Creates an order with no continuous production and one running order per producer.</summary>
    private static BuildOrderStrategy Order(params BuildStep[] steps) => new(steps, [], 0, 1);

    /// <summary>Gets the faction-specific identifier of a role.</summary>
    private static int Id(BuildOrderCatalog catalog, string role) => catalog.Roles.TryGetValue(role, out int id)
        ? id : throw new ArgumentException($"The catalog has no product for the role {role}.", nameof(catalog));

    /// <summary>Creates a building target.</summary>
    private static BuildStep Build(BuildOrderCatalog catalog, string role, int count) =>
        new(BuildStepKind.Building, Id(catalog, role), count);

    /// <summary>Creates an extractor target.</summary>
    private static BuildStep Deploy(BuildOrderCatalog catalog, string role, int count) =>
        new(BuildStepKind.Extractor, Id(catalog, role), count);

    /// <summary>Creates a unit target.</summary>
    private static BuildStep Produce(BuildOrderCatalog catalog, string role, int count) =>
        new(BuildStepKind.Unit, Id(catalog, role), count);

    /// <summary>Creates an upgrade target.</summary>
    private static BuildStep Upgrade(BuildOrderCatalog catalog, string role, int level, int buildings = 1) =>
        new(BuildStepKind.Upgrade, Id(catalog, role), level, buildings);
}
