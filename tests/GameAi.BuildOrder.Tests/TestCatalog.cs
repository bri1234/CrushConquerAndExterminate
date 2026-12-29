using System.Text.Json;
using GameAi.BuildOrder;

namespace GameAi.BuildOrder.Tests;

/// <summary>Small faction catalog with every kind of prerequisite, and helpers for token lists.</summary>
internal static class TestCatalog
{
    public const int Headquarters = 1, PowerStation = 2, VehicleFactory = 3, InfantryFactory = 4, Research = 5, Extractor = 6, Weapons = 7;
    public const int Tanker = 20, ExtractorVehicle = 21, Infantry = 30, HeavyVehicle = 31, Rocket = 32, Tower = 40;

    /// <summary>Creates the catalog; the heavy vehicle needs factory level 2, the rocket weapons level 1.</summary>
    public static BuildOrderCatalog Create(int technologyLimit = 3) => new(
    [
        new(Headquarters, 1000, 0, 0, true, MaximumCount: 1),
        new(PowerStation, 300, Headquarters, 0, true, MaximumCount: 5, GrantedUnitId: Tanker, Upgradeable: true),
        new(VehicleFactory, 200, Headquarters, 0, true, Upgradeable: true),
        new(InfantryFactory, 100, Headquarters, 0, true),
        new(Research, 150, Headquarters, 0, true, IsResearch: true, Upgradeable: true),
        new(Extractor, 1, 0, 0, true, MaximumCount: 10, IsExtractor: true),
        new(Weapons, 100, Headquarters, 0, true, Upgradeable: true),
        new(Tanker, 100, VehicleFactory, 0, false),
        new(ExtractorVehicle, 120, VehicleFactory, 0, false, DeploymentTarget: Extractor),
        new(Infantry, 10, InfantryFactory, 0, false),
        new(HeavyVehicle, 500, VehicleFactory, 2, false),
        new(Rocket, 50, InfantryFactory, 0, false, RequiredWeaponsDefinitionId: Weapons, RequiredWeaponsLevel: 1),
        new(Tower, 80, Headquarters, 0, true, MaximumCount: 2),
    ], [100, 200, 300, 400], technologyLimit, new Dictionary<string, int>
    {
        [BuildOrderRoles.Headquarters] = Headquarters,
        [BuildOrderRoles.PowerStation] = PowerStation,
        [BuildOrderRoles.VehicleFactory] = VehicleFactory,
        [BuildOrderRoles.InfantryFactory] = InfantryFactory,
        [BuildOrderRoles.ResearchBuilding] = Research,
        [BuildOrderRoles.OilExtractor] = Extractor,
        [BuildOrderRoles.WeaponsBuilding] = Weapons,
        [BuildOrderRoles.Tanker] = Tanker,
        [BuildOrderRoles.ExtractorVehicle] = ExtractorVehicle,
    });

    /// <summary>Only the headquarters exists at the start.</summary>
    public static BuildOrderInitialState Start { get; } = new([new(1, Headquarters, 0)], new Dictionary<int, int>());

    /// <summary>Reads a build order from tokens.</summary>
    public static BuildOrderStrategy Read(string[] steps, string[]? sustain = null, int credit = 0, int limit = 1, BuildOrderCatalog? catalog = null) =>
        BuildOrderFormat.Read(JsonSerializer.Serialize(new
        {
            Schema = BuildOrderFormat.Schema,
            Credit = credit,
            MaxOrdersPerProducer = limit,
            Steps = steps,
            Sustain = sustain ?? []
        }), catalog ?? Create());

    /// <summary>Writes a build order and returns its step tokens.</summary>
    public static string[] Steps(BuildOrderStrategy strategy, BuildOrderCatalog? catalog = null)
    {
        var tokens = strategy.Steps.Select(s => BuildOrderFormat.WriteToken(s, catalog ?? Create())).ToArray();
        var result = new List<string>();
        for (int i = 0; i < tokens.Length;)
        {
            int count = 1;
            while (strategy.Steps[i].IsStep && i + count < tokens.Length && tokens[i + count] == tokens[i])
            {
                count++;
            }

            result.Add(count > 1 ? $"{tokens[i]}*{count}" : tokens[i]);
            i += count;
        }
        return result.ToArray();
    }

    /// <summary>Normalizes tokens against the catalog and the start with only a headquarters.</summary>
    public static string[] Normalize(string[] steps, BuildOrderInitialState? initial = null, BuildOrderCatalog? catalog = null) =>
        Steps(BuildOrderNormalizer.Normalize(Read(steps, catalog: catalog), catalog ?? Create(), initial ?? Start), catalog);
}
