/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Knowledge;
using GameAi.AiBotHelium.Military;
using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Map.Analysis;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using GameCoreLib.Production;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Creates detached decisions with a base, a bunker, one technician, and a measured reserve.</summary>
internal sealed class BunkerTestScenario
{
    internal LockstepGameState State { get; } = PrototypeTestScenario.Create().State;
    internal HeliumRoles Roles { get; } = HeliumRoles.Resolve(GameCoreLib.SpriteFiles.GameSpriteFaction.Remnants);
    internal HomeDefense Home { get; } = new();
    internal SquadRoster Roster { get; } = new();
    internal BunkerCommander Commander { get; } = new();
    internal MobileEntity Technician { get; }
    internal TechBunker Bunker { get; }

    /// <summary>Populates an open map with stable entities for bunker decisions.</summary>
    internal BunkerTestScenario(int reserveCount = 5)
    {
        Technician = AddUnit(21, 1, 10, 16, 21);
        Bunker = new TechBunker(FixedVector2.FromPixels(35 * 32, 12 * 32), 0, 18);
        Bunker.RestorePersistentState(new Guid("00000000-0000-0000-0000-000000000151"));
        State.Map.AddEntity(Bunker);
        for (int index = 0; index < reserveCount; index++)
        {
            AddUnit(53, 1, 10 + index, 18, 100 + index);
        }
    }

    /// <summary>Adds a stationary mobile entity with an explicit test identity.</summary>
    internal MobileEntity AddUnit(int definitionId, int ownerId, int column, int row, int id)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(definitionId);
        FixedVector2 position = FixedVector2.FromPixels(column * 32, row * 32);
        MobileEntity unit = definition.Kind == ProductionProductKind.Infantry
            ? new Infantry(position, definition.MaximumHitPoints, ownerId, definitionId, definition.SpriteId)
            : new Vehicle(position, definition.MaximumHitPoints, ownerId, definitionId, definition.SpriteId);
        unit.RestorePersistentState(new Guid($"00000000-0000-0000-0000-{id:D12}"));
        State.Map.AddEntity(unit);
        return unit;
    }

    /// <summary>Refreshes all facts from the current authoritative state.</summary>
    internal (Situation Situation, RegionGraph Regions) Observe()
    {
        AiWorldView world = PrototypeTestScenario.World(State);
        AiMapSnapshot snapshot = world.CreateMapSnapshot(ignoreFogOfWar: true);
        RegionMap map = RegionMap.Create(snapshot.MapView.WidthInTiles, snapshot.MapView.HeightInTiles, snapshot.MapView.GetTerrain);
        RegionGraph regions = RegionGraph.Create(map, snapshot.MapView.GetTerrain);
        var situation = new Situation(world, snapshot, Roles, regions);
        Home.Update(world, situation, new DamageMemory(), Roles, regions);
        Roster.Update(situation, Roles, regions, Home, new DamageMemory(), false);
        return (situation, regions);
    }

    /// <summary>Runs a bunker dispatch without ordinary military orders obscuring its result.</summary>
    internal List<GameCommand> Dispatch(bool hasRepairTarget = false, int budget = 8)
    {
        var (situation, regions) = Observe();
        var (issuer, commands) = PrototypeTestScenario.Issuer(State, new AiCommandSequenceSource(), budget);
        Commander.Dispatch(issuer, situation, Roles, regions, Home, Roster, hasRepairTarget);
        return commands;
    }
}
