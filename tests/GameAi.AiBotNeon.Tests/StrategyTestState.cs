using GameAi.AiBotNeon.Strategy;
using GameAi.BuildOrder;
using GameAi.EconomyModel;

namespace GameAi.AiBotNeon.Tests;

/// <summary>Creates detached economic situations for strategy selection without a running game.</summary>
internal static class StrategyTestState
{
    /// <summary>Creates an operational initial economy with two permitted oil sources.</summary>
    internal static StrategyObservation Create(EconomyDefinitions definitions, double income = 3, long resources = 1500, int army = 12)
    {
        string[] roles = [BuildOrderRoles.Headquarters, BuildOrderRoles.PowerStation, BuildOrderRoles.OilExtractor, BuildOrderRoles.InfantryFactory];
        var buildings = roles.Select((role, index) => new EconomyBuilding(index + 1, definitions.Roles[role], 0)).ToArray();
        var counts = buildings.ToDictionary(building => building.DefinitionId, _ => 1);
        var units = new Dictionary<int, EconomyUnitCount>
        {
            [definitions.Roles[BuildOrderRoles.Tanker]] = new(Initial: 1),
            [definitions.Roles[BuildOrderRoles.InfantryType1]] = new(Initial: army),
        };
        var economy = new EconomyObservation(0, resources, buildings, units, [], [])
        {
            Metrics = new(IncomePerSecond: income, SpendingPerSecond: 10),
        };
        StrategyOilSource[] sources =
        [
            new(new Guid("981aabdb-5d99-44df-9115-e1c9ee6c41d1"), 10000, 200, true, true),
            new(new Guid("981aabdb-5d99-44df-9115-e1c9ee6c41d2"), 10000, 400, false, true),
        ];
        return new(economy, counts, counts, sources, [], 5, true, 0, 0, 0, 0, 0, 0, 0, 0);
    }

    /// <summary>Advances a detached observation to a specified strategy time in seconds.</summary>
    internal static StrategyObservation At(StrategyObservation observation, EconomyDefinitions definitions, int seconds) =>
        observation with { Economy = observation.Economy with { Tick = seconds * definitions.TicksPerSecond } };
}
