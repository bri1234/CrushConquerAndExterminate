using GameAi.AiBotNeon.Composition;
using GameAi.AiBotNeon.Managers.Demand;
using GameAi.AiBotNeon.Managers.Economy;
using GameAi.AiBotNeon.Strategy;
using GameAi.AiBotNeon.Models;
using GameAi.BuildOrder;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.AiBotNeon.Tests;

/// <summary>Checks that supported capability plans result in completed engine production for all factions.</summary>
public sealed class CapabilityProductionTests
{
    /// <summary>Produces aircraft, air defense and a repair bay through the ordinary single economic spender.</summary>
    [Theory]
    [Trait("Category", "LongRunning")]
    [InlineData(GameSpriteFaction.Remnants, CompositionAction.AirSupport)]
    [InlineData(GameSpriteFaction.Ashborn, CompositionAction.AirSupport)]
    [InlineData(GameSpriteFaction.Mechanoids, CompositionAction.AirSupport)]
    [InlineData(GameSpriteFaction.Remnants, CompositionAction.AirDefense)]
    [InlineData(GameSpriteFaction.Ashborn, CompositionAction.AirDefense)]
    [InlineData(GameSpriteFaction.Mechanoids, CompositionAction.AirDefense)]
    [InlineData(GameSpriteFaction.Remnants, CompositionAction.Repair)]
    [InlineData(GameSpriteFaction.Ashborn, CompositionAction.Repair)]
    [InlineData(GameSpriteFaction.Mechanoids, CompositionAction.Repair)]
    [InlineData(GameSpriteFaction.Remnants, CompositionAction.VehiclesSmall)]
    [InlineData(GameSpriteFaction.Ashborn, CompositionAction.VehiclesSmall)]
    [InlineData(GameSpriteFaction.Mechanoids, CompositionAction.VehiclesSmall)]
    public void CapabilityPlanCompletes(GameSpriteFaction faction, CompositionAction action)
    {
        var match = NeonTestMatch.Create(faction, economy: true, resources: 150000);
        var player = (NeonPlayerAi)match.ComputerPlayers.Single();
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => match.State.Production.Players[1].EarnedResources > 0, 14000));
        var definitions = GameEconomyDefinitions.Capture(faction);
        var controller = new CompositionController(NeonModelBundle.LoadEmbedded().CompositionModel!)
            { TrainingPolicy = (_, choices) => Enumerable.Range(0, choices.Count).FirstOrDefault(index => choices[index].Action == action) };
        var observations = new GameStrategyObservation();
        int target = action switch
        {
            CompositionAction.AirSupport => definitions.Roles[BuildOrderRoles.AircraftType1],
            CompositionAction.AirDefense => ArmyCapabilities.AirDefense(definitions)!.Id,
            CompositionAction.VehiclesSmall => ArmyCapabilities.GroundCounter(definitions,
                StrategyTestState.Create(definitions, income: 20, resources: 100000, army: 2), GameCoreLib.Combat.DamageClass.Vehicle)!.Id,
            _ => definitions.Roles[BuildOrderRoles.RepairBuilding],
        };
        int required = action is CompositionAction.AirSupport or CompositionAction.VehiclesSmall ? 2 : action == CompositionAction.AirDefense ? 6 : 1;
        int limit = match.CurrentTick + 20000;
        while (Count() < required && match.CurrentTick < limit && !match.IsComplete)
        {
            if (match.CurrentTick % 20 == 0)
            {
                var scope = new AiDecisionScope();
                try
                {
                    var observation = observations.Capture(new AiWorldView(match.State, match.State.Production.Players[1], scope), definitions)
                        with { EnemyAircraft = 3, EnemyVehicles = 6, DamagedVehicles = 3 };
                    var package = StrategyCandidates.Create(observation, definitions)[0];
                    player.Commander.Managers.OfType<DemandManager>().Single().Publish(controller.Decide(observation, definitions, package).Demand);
                }
                finally { scope.Invalidate(); }
            }
            match.AdvanceTick();
        }
        Assert.True(Count() >= required, $"{faction}/{action}: produced {Count()}/{required} at tick {match.CurrentTick}");
        Assert.Empty(match.CreateResult().AiFailures);
        Assert.Equal(0, player.Commander.Managers.OfType<EconomyManager>().Single().RejectedActions);

        /// <summary>Counts completed live products, excluding unfinished construction and queued promises.</summary>
        int Count() => match.State.Map.Entities.OfType<DamageableEntity>().Count(entity => entity.OwnerId == 1 && !entity.IsDestroyed &&
            (entity is MobileEntity unit && unit.DefinitionId == target || entity is Building building && building.DefinitionId == target &&
                building.State == GameCoreLib.Enums.StructureState.Operational));
    }
}
