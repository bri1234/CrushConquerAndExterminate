using GameCoreLib.Buildings;
using GameCoreLib.Economy;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.LevelFiles;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies discrete passive income, lifecycle eligibility and persisted payment phases.</summary>
public sealed class PassiveResourceSystemTests
{
    /// <summary>Checks all six definitions against the amounts and six-second cadence.</summary>
    [Theory]
    [InlineData(90, 21)]
    [InlineData(91, 21)]
    [InlineData(92, 21)]
    [InlineData(93, 7)]
    [InlineData(94, 7)]
    [InlineData(95, 7)]
    public void ProductionCreditsDiscreteIncomeAndStatistics(int definitionId, int amount)
    {
        var map = new GameMap(32, 32);
        map.AddEntity(CreateBuilding(definitionId));
        var player = new PlayerProductionState(1, ProductionDefinitionCatalog.Get(definitionId).Faction, 0);
        var production = new ProductionSystem(map, [player], buildingSpeedMultiplier: 3);
        for (int tick = 1; tick <= 1200; tick++)
        {
            production.AdvanceTick();
            int expected = amount * (1 + (tick - 1) / 120);
            Assert.Equal(expected, player.Resources);
            Assert.Equal(expected, player.EarnedResources);
        }
    }

    /// <summary>Prevents construction, recycling, destruction and the solar defense tower from earning income.</summary>
    [Fact]
    public void OnlyLivingOperationalResourceBuildingsPay()
    {
        var map = new GameMap(32, 32);
        foreach (var state in Enum.GetValues<StructureState>().Where(s => s != StructureState.Operational))
        {
            var building = CreateBuilding(93);
            building.State = state;
            map.AddEntity(building);
        }
        var destroyed = CreateBuilding(93);
        destroyed.ApplyDamage(destroyed.MaximumHitPoints);
        map.AddEntity(destroyed);
        map.AddEntity(StructureFactory.Create(BuildingDefinitionCatalog.Get(111), FixedVector2.FromPixels(600, 600), 1));
        var player = new PlayerProductionState(1, GameSpriteFaction.Remnants, 0);
        var players = new Dictionary<int, PlayerProductionState> { [1] = player };
        for (int tick = 0; tick < 240; tick++)
        {
            PassiveResourceSystem.AdvanceTick(map, players);
        }

        Assert.Equal(0, player.Resources);
        Assert.Equal(0, player.EarnedResources);
        Assert.Null(PassiveResourceIncome.ForBuilding(111));
    }

    /// <summary>Keeps independent activation phases and credits the current owner after capture.</summary>
    [Fact]
    public void StaggeredBuildingsAndOwnershipHaveIndependentIncome()
    {
        var map = new GameMap(32, 32);
        var first = CreateBuilding(93);
        map.AddEntity(first);
        var owner = new PlayerProductionState(1, GameSpriteFaction.Remnants, 0);
        var captor = new PlayerProductionState(2, GameSpriteFaction.Remnants, 0);
        var production = new ProductionSystem(map, [owner, captor]);
        for (int tick = 1; tick <= 180; tick++)
        {
            if (tick == 61)
            {
                map.AddEntity(CreateBuilding(90));
            }

            if (tick == 121)
            {
                first.OwnerId = 2;
            }

            production.AdvanceTick();
        }
        Assert.Equal(28, owner.Resources);
        Assert.Equal(7, captor.Resources);
        production.AdvanceTick();
        Assert.Equal(49, owner.Resources);
        Assert.Equal(7, captor.Resources);
    }

    /// <summary>Ensures recycling and lethal damage stop further income before the next payment.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LeavingOperationStopsIncome(bool recycle)
    {
        var map = new GameMap(32, 32);
        var building = CreateBuilding(93);
        map.AddEntity(building);
        var player = new PlayerProductionState(1, GameSpriteFaction.Remnants, 0);
        var production = new ProductionSystem(map, [player]);
        production.AdvanceTick();
        var buildings = new BuildingSystem(map);
        if (recycle)
        {
            buildings.StartRecycling(building.Id);
        }
        else
        {
            buildings.ApplyDamage(building.Id, building.MaximumHitPoints);
        }

        for (int tick = 0; tick < 240; tick++)
        {
            production.AdvanceTick();
        }

        Assert.Equal(7, player.EarnedResources);
    }

    /// <summary>Retains the timer in entity archives and lockstep snapshots without an extra initial payout.</summary>
    [Fact]
    public void PaymentPhaseSurvivesArchiveAndSnapshot()
    {
        var player = new PlayerProductionState(1, GameSpriteFaction.Remnants, 0);
        var state = LockstepGameState.CreateInitialState([player], 42);
        state.AttachGameplayMap(new GameMap(32, 32));
        var building = CreateBuilding(93);
        state.Map.AddEntity(building);
        for (int tick = 1; tick <= 73; tick++)
        {
            state.ApplyTick(tick, []);
        }

        var archived = Assert.IsType<Building>(GameLevelArchiveData.CreateEntity(GameLevelArchiveData.CreateEntityDocument(building)));
        Assert.Equal(73, archived.StateElapsedTicks);
        var archivedMap = new GameMap(32, 32);
        archivedMap.AddEntity(archived);
        var archivedPlayer = new PlayerProductionState(1, GameSpriteFaction.Remnants, 7);
        var archivedProduction = new ProductionSystem(archivedMap, [archivedPlayer]);
        var restored = GameStateSnapshotCodec.Deserialize(GameStateSnapshotCodec.Serialize(state));
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
        for (int tick = 74; tick <= 241; tick++)
        {
            state.ApplyTick(tick, []);
            restored.ApplyTick(tick, []);
            archivedProduction.AdvanceTick();
            Assert.Equal(7 * (1 + (tick - 1) / 120), player.Resources);
            Assert.Equal(player.Resources, archivedPlayer.Resources);
            Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
        }
    }

    /// <summary>Creates an operational catalog building with an independent persistent identity.</summary>
    private static Building CreateBuilding(int id) => Assert.IsType<Building>(StructureFactory.Create(
        BuildingDefinitionCatalog.Get(id), FixedVector2.FromPixels(200, 200), 1));
}
