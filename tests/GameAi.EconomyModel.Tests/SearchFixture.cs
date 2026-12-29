using System.Text.Json;
using GameAi.BuildOrder;
using GameAi.EconomyModel;

namespace GameAi.EconomyModel.Tests;

/// <summary>Catalog and search configuration shared by the mutation and search tests.</summary>
internal static class SearchFixture
{
    public const int Headquarters = 1, Station = 2, Factory = 3, Research = 4, Extractor = 5;
    public const int Tanker = 10, ExtractorVehicle = 11, Unit = 12, Heavy = 13;

    /// <summary>A search from a headquarters and a power station with every kind of token.</summary>
    public static readonly EconomySearchConfiguration Configuration = new()
    {
        Scenarios = [new() { MaximumTechnologyLevel = 1, Buildings = [new(Headquarters), new(Station)], Units = new() { [Tanker] = 1 } }],
        Search = new()
        {
            MaximumSteps = 12,
            Tokens = ["PowerStation", "VehicleFactory", "Tanker", "OilExtractor", "Upgrade:VehicleFactory", "12"],
        },
    };

    /// <summary>Creates a catalog with a tanker-granting station, an upgradeable factory, research, an extractor and a unit that needs factory level 2.</summary>
    public static EconomyDefinitions Definitions() => new([
        new(Headquarters, "Headquarters", 100, 10, Headquarters, 0, true), new(Station, "Station", 30, 10, Headquarters, 0, true, MaximumCount: 3, GrantedUnitId: Tanker),
        new(Factory, "Factory", 50, 10, Headquarters, 0, true, Upgradeable: true), new(Research, "Research", 40, 10, Headquarters, 0, true, IsResearch: true),
        new(Extractor, "Extractor", 10, 10, 0, 0, true, IsExtractor: true), new(Tanker, "Tanker", 20, 10, Factory, 0, false, IsTanker: true),
        new(ExtractorVehicle, "Extractor vehicle", 20, 10, Factory, 0, false, DeploymentTarget: Extractor, DeploymentTicks: 2),
        new(Unit, "Unit", 10, 10, Factory, 0, false), new(Heavy, "Heavy", 30, 10, Factory, 2, false),
    ], [new(40, 10, 65536), new(40, 10, 65536), new(40, 10, 65536)], 1, 1, 10, 10, 99, "search", new TestRules(),
        new Dictionary<string, int>
        {
            ["Headquarters"] = Headquarters,
            ["PowerStation"] = Station,
            ["VehicleFactory"] = Factory,
            ["ResearchBuilding"] = Research,
            ["OilExtractor"] = Extractor,
            ["Tanker"] = Tanker,
            ["ExtractorVehicle"] = ExtractorVehicle,
        });

    /// <summary>Reads a build order from step and sustain tokens against the catalog of the configuration.</summary>
    public static BuildOrderStrategy Strategy(string[] steps, string[]? sustain = null) =>
        BuildOrderFormat.Read(JsonSerializer.Serialize(new
        {
            Schema = BuildOrderFormat.Schema,
            Steps = steps,
            Sustain = sustain ?? []
        }),
            Configuration.BuildOrderBase(Definitions()).Catalog);
}
