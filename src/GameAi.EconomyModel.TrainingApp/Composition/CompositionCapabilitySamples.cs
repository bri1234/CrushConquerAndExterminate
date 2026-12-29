using GameAi.AiBotNeon.Composition;
using GameAi.AiBotNeon.Strategy;
using GameAi.BuildOrder;
using GameAi.EconomyModel.Game;
using GameCoreLib.SpriteFiles;

namespace GameAi.EconomyModel.TrainingApp.Composition;

/// <summary>Focused detached observations supplement real rollouts with affordable air-defense, air and repair choices.</summary>
internal static class CompositionCapabilitySamples
{
    /// <summary>Uses real faction catalogs and candidate legality; observations contain no future scenario information.</summary>
    internal static IEnumerable<RankingImitationSample> Create()
    {
        foreach (var faction in new[] { GameSpriteFaction.Remnants, GameSpriteFaction.Ashborn, GameSpriteFaction.Mechanoids })
        {
            var definitions = GameEconomyDefinitions.Capture(faction);
            foreach (int level in new[] { 0, 2, 5 })
            foreach (int funds in new[] { 0, 5000, 15000, 30000, 60000 })
            foreach (int army in new[] { 4, 12, 24 })
            foreach (int situation in Enumerable.Range(0, 5))
            {
                string[] roles = [BuildOrderRoles.Headquarters, BuildOrderRoles.PowerStation, BuildOrderRoles.OilExtractor,
                    BuildOrderRoles.InfantryFactory, BuildOrderRoles.VehicleFactory, BuildOrderRoles.WeaponsBuilding, BuildOrderRoles.ResearchBuilding];
                var buildings = roles.Select((role, index) => new EconomyBuilding(index + 1, definitions.Roles[role], level)).ToArray();
                var counts = buildings.ToDictionary(building => building.DefinitionId, _ => 1);
                var units = new Dictionary<int, EconomyUnitCount>
                {
                    [definitions.Roles[BuildOrderRoles.Tanker]] = new(Initial: 2),
                    [definitions.Roles[BuildOrderRoles.InfantryType1]] = new(Initial: army),
                };
                var economy = new EconomyObservation(12000, funds, buildings, units, [], []) { Metrics = new(IncomePerSecond: 12) };
                var observation = new StrategyObservation(economy, counts, counts,
                    [new(Guid.Parse("00000000-0000-0000-0000-000000000001"), 12000, 200, true, true)], [],
                    5, true, 0, 0, 0, 0, situation == 0 ? 0 : 8, 0, 0, 0)
                {
                    EnemyAircraft = situation == 1 ? 3 : 0,
                    EnemyVehicles = situation is 2 or 3 ? 6 : 0,
                    EnemyAirDefenses = situation == 3 ? 4 : 0,
                    DamagedVehicles = situation == 4 ? 3 : 0,
                };
                var package = StrategyCandidates.Create(observation, definitions).First();
                var choices = CompositionCandidates.Create(observation, definitions, package, null, new Dictionary<int, int>());
                if (choices.Count > 1)
                    yield return new(choices.Select(choice => choice.Features).ToArray(), CompositionTeacher.Select(observation, choices));
            }
        }
    }
}
