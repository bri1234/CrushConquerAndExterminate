/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Economy;
using GameAi.AiBotHelium.Knowledge;
using GameAi.BuildingPlacement.Common;
using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Map.Analysis;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Creates a deterministic oil chain and executes Helium's validated tanker commands.</summary>
internal sealed class OilRouteTestScenario
{
    private readonly AiCommandSequenceSource _sequences = new();

    /// <summary>Gets the authoritative test state.</summary>
    public LockstepGameState State { get; }

    /// <summary>Gets the faction-specific production roles.</summary>
    public HeliumRoles Roles { get; }

    /// <summary>Gets the oil chain under test.</summary>
    public OilSupply Oil { get; } = new();

    /// <summary>Gets the initial oil extractor.</summary>
    public Building Extractor { get; }

    /// <summary>Gets its initial power station.</summary>
    public Building Station { get; }

    /// <summary>Creates an operational oil chain with no tankers or production jobs.</summary>
    /// <param name="faction">The player's faction.</param>
    public OilRouteTestScenario(GameSpriteFaction faction = GameSpriteFaction.Remnants)
    {
        State = LockstepGameState.CreateInitialState(
            [new PlayerProductionState(1, faction, 5000), new PlayerProductionState(2, GameSpriteFaction.Mechanoids, 5000)],
            randomSeed: 4711);
        Roles = HeliumRoles.Resolve(faction);
        PrototypeTestScenario.AddBuilding(State, Roles.Camp.HeadquartersDefinitionId, 1, 6, 6);
        Extractor = PrototypeTestScenario.AddBuilding(State, Roles.Camp.OilExtractorDefinitionId, 1, 12, 24);
        Station = PrototypeTestScenario.AddBuilding(State, Roles.Camp.PowerStationDefinitionId, 1, 24, 24);
        PrototypeTestScenario.AddBuilding(State, 74, 2, 50, 50);
    }

    /// <summary>Adds a tanker with a stable identifier and optional carried oil.</summary>
    /// <param name="index">The identifier and position offset.</param>
    /// <param name="content">The carried oil.</param>
    /// <returns>The tanker.</returns>
    public Vehicle AddTanker(int index = 1, int content = 0)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(Roles.Camp.TankerDefinitionId);
        var tanker = new Vehicle(FixedVector2.FromPixels((26 + index) * 32, 30 * 32),
            definition.MaximumHitPoints, 1, definition.DefinitionId, definition.SpriteId);
        tanker.RestorePersistentState(new Guid(index, 0, 0, "OILROUTE"u8.ToArray()));
        tanker.RestoreTankContent(content);
        State.Map.AddEntity(tanker);
        return tanker;
    }

    /// <summary>Collects fresh observations and updates the oil records.</summary>
    public void Update()
    {
        AiWorldView world = PrototypeTestScenario.World(State);
        Situation situation = PrototypeTestScenario.CreateSituation(State);
        AiMapView map = situation.Snapshot.MapView;
        RegionMap regions = RegionMap.Create(map.WidthInTiles, map.HeightInTiles, map.GetTerrain);
        CampPlan plan = CampPlan.Create(world, Roles.Camp, regions, 4711);
        Oil.Update(world, situation, new DamageMemory(), Roles, plan);
    }

    /// <summary>Applies the accepted commands after the decision without advancing oil transfer.</summary>
    /// <param name="budget">The command budget for the decision.</param>
    /// <returns>The submitted commands.</returns>
    public IReadOnlyList<GameCommand> Serve(int budget = 8)
    {
        var (issuer, commands) = PrototypeTestScenario.Issuer(State, _sequences, budget);
        Oil.ServeExtractors(issuer);
        var executor = new GameCommandExecutor(State.Map, State.Production, State.Match);
        foreach (GameCommand command in commands)
        {
            Assert.True(State.IsCommandValid(command));
            executor.ApplyCommand(command);
        }

        return commands;
    }
}
