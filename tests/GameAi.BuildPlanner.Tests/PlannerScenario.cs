using GameAi.BuildOrder;
using GameAi.EconomyModel;
using GameAi.EconomyModel.Game;
using GameCoreLib.SpriteFiles;

namespace GameAi.BuildPlanner.Tests;

/// <summary>
/// The Mechanoids start used by the planner tests: a deployed headquarters, an extractor on the nearest of
/// three sources, two starting infantry and 5000 resources, run for 20 minutes like the opening book.
/// </summary>
internal static class PlannerScenario
{
    /// <summary>Mechanoids definitions captured from the game.</summary>
    public static EconomyDefinitions Definitions { get; } = GameEconomyDefinitions.Capture(GameSpriteFaction.Mechanoids);

    /// <summary>Mechanoids infantry type 1, of which the scenario starts with two.</summary>
    public static int Infantry => Definitions.Roles[BuildOrderRoles.InfantryType1];

    /// <summary>Number of starting infantry.</summary>
    public const int StartingInfantry = 2;

    /// <summary>Creates the scenario.</summary>
    public static EconomyScenario Create() => new()
    {
        Name = "mechanoids-r5000-oil-near",
        InitialResources = 5000,
        MaximumTicks = 24000,
        Buildings =
        [
            new(Definitions.Roles[BuildOrderRoles.Headquarters]),
            new(Definitions.Roles[BuildOrderRoles.OilExtractor], Source: 1),
        ],
        Units = new() { [Infantry] = StartingInfantry },
        Sources = [new(50000, 35), new(50000, 105), new(50000, 205)],
    };

    /// <summary>Creates the catalog and initial state against which the scenario's build orders are normalized.</summary>
    public static (BuildOrderCatalog Catalog, BuildOrderInitialState Initial) Base()
    {
        var scenario = Create();
        return (BuildOrderEconomyPolicy.Catalog(Definitions, scenario.MaximumTechnologyLevel), BuildOrderEconomyPolicy.InitialState(scenario));
    }
}
