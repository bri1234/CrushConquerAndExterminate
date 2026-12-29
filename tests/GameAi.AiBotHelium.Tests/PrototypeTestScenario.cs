/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Economy;
using GameAi.AiBotHelium.Knowledge;
using GameAi.AiBotHelium.Orders;
using GameCoreLib.Ai;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Map.Analysis;
using GameCoreLib.Multiplayer;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Creates deterministic factory and research situations for modular production tests.</summary>
internal static class PrototypeTestScenario
{
    /// <summary>Creates a match state with one owned factory, weapons building, and headquarters.</summary>
    /// <param name="faction">The producing faction.</param>
    /// <param name="factoryLevel">The vehicle factory's upgrade level.</param>
    /// <param name="weaponsLevel">The weapons building's upgrade level.</param>
    /// <param name="resources">The production resources of the first player.</param>
    /// <returns>The state and the owned factory.</returns>
    internal static (LockstepGameState State, Building Factory) Create(GameSpriteFaction faction = GameSpriteFaction.Remnants,
        int factoryLevel = 3, int weaponsLevel = 3, int resources = 10_000)
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(
            [new PlayerProductionState(1, faction, resources), new PlayerProductionState(2, GameSpriteFaction.Mechanoids, 5000)],
            randomSeed: 4711);
        HeliumRoles roles = HeliumRoles.Resolve(faction);
        AddBuilding(state, roles.Camp.HeadquartersDefinitionId, 1, 12, 12);
        Building factory = AddBuilding(state, roles.Camp.VehicleFactoryDefinitionId, 1, 24, 12, factoryLevel);
        AddBuilding(state, roles.Camp.WeaponsBuildingDefinitionId, 1, 24, 24, weaponsLevel);
        AddBuilding(state, 74, 2, 50, 50);
        return (state, factory);
    }

    /// <summary>Adds an operational building with a stable identifier and a selected research level.</summary>
    /// <param name="state">The state receiving the building.</param>
    /// <param name="definitionId">The building definition.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="column">The anchor column.</param>
    /// <param name="row">The anchor row.</param>
    /// <param name="upgradeLevel">The selected upgrade level.</param>
    /// <returns>The operational building.</returns>
    internal static Building AddBuilding(LockstepGameState state, int definitionId, int ownerId,
        int column, int row, int upgradeLevel = 0)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
        var building = (Building)StructureFactory.Create(definition, definition.Footprint.GetAnchorPosition(column, row), ownerId);
        building.RestorePersistentState(new Guid(ownerId << 16 | definitionId, (short)column, (short)row, "PROTOTST"u8.ToArray()));
        building.RestoreUpgradeLevel(upgradeLevel);
        state.Map.AddEntity(building);
        return building;
    }

    /// <summary>Creates a detached world view for the first player.</summary>
    /// <param name="state">The authoritative state.</param>
    /// <returns>The observations and synchronous rule queries.</returns>
    internal static AiWorldView World(LockstepGameState state) =>
        new(state, state.Production.Players[1], new AiDecisionScope());

    /// <summary>Collects the same production facts the Helium brain uses.</summary>
    /// <param name="state">The authoritative state.</param>
    /// <returns>The collected production facts.</returns>
    internal static ProductionFacts Collect(LockstepGameState state)
    {
        AiWorldView world = World(state);
        HeliumRoles roles = HeliumRoles.Resolve(world.Faction);
        return ProductionFacts.Collect(world, CreateSituation(state), roles, new HomeDefense(), 2, false);
    }

    /// <summary>Collects a complete Helium situation from the test state.</summary>
    /// <param name="state">The authoritative state.</param>
    /// <returns>The omniscient situation used for inventory and rotation checks.</returns>
    internal static Situation CreateSituation(LockstepGameState state)
    {
        AiWorldView world = World(state);
        HeliumRoles roles = HeliumRoles.Resolve(world.Faction);
        AiMapSnapshot snapshot = world.CreateMapSnapshot(ignoreFogOfWar: true);
        RegionMap regions = RegionMap.Create(snapshot.MapView.WidthInTiles, snapshot.MapView.HeightInTiles, snapshot.MapView.GetTerrain);
        RegionGraph graph = RegionGraph.Create(regions, snapshot.MapView.GetTerrain);
        return new Situation(world, snapshot, roles, graph);
    }

    /// <summary>Creates an order processor with the regular camp placement services.</summary>
    /// <param name="state">The authoritative state.</param>
    /// <returns>The order processor.</returns>
    internal static OrderProcessor Processor(LockstepGameState state)
    {
        AiWorldView world = World(state);
        HeliumRoles roles = HeliumRoles.Resolve(world.Faction);
        AiMapView map = world.CreateMapSnapshot(ignoreFogOfWar: true).MapView;
        RegionMap regions = RegionMap.Create(map.WidthInTiles, map.HeightInTiles, map.GetTerrain);
        return new OrderProcessor(new BuildSiteFinder(roles, CampPlan.Create(world, roles.Camp, regions, 4711), regions));
    }

    /// <summary>Records validated commands for application after a decision.</summary>
    /// <param name="state">The authoritative state used for validation.</param>
    /// <param name="sequences">The shared command sequences of successive decisions.</param>
    /// <param name="budget">The available command budget.</param>
    /// <returns>The issuer and its accepted commands.</returns>
    internal static (AiCommandIssuer Issuer, List<GameCommand> Commands) Issuer(LockstepGameState state,
        AiCommandSequenceSource sequences, int budget = 8)
    {
        var commands = new List<GameCommand>();
        var issuer = new AiCommandIssuer(state, 1, sequences, command =>
        {
            commands.Add(command);
            return true;
        }, budget, new AiDecisionScope());
        return (issuer, commands);
    }
}
