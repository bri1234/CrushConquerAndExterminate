/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.
*/

using GameCoreLib.Actions;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.LevelFiles;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Navigation;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies technician entry, consumption, repair timing, and persistence.
/// </summary>
public sealed class BuildingRepairSystemTests
{
    private const int BuildingDefinitionId = 75;

    /// <summary>Prefers the topmost occupied cell when two entry cells are equally close.</summary>
    [Fact]
    public void RepairEntryBreaksDistanceTiesByRow()
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(88);
        var building = new Building(TilePosition(16, 16), definition.MaximumHitPoints,
            ownerId: 1, definition.Id, definition.SpriteId);
        MobileEntity unit = CreateUnit(21, ownerId: 1, TilePosition(15, 14), idValue: 21);

        // The footprint leaves the corner empty; (16, 14) and (15, 15) are equally near.
        Assert.Equal(TilePosition(16, 14), BuildingRepairEntryResolver.ResolveEntryPosition(unit, building));
    }

    /// <summary>Every faction's technician repairs a real tower, including recovery while entering and while work is active.</summary>
    [Theory]
    [InlineData(21)]
    [InlineData(22)]
    [InlineData(23)]
    public void TowerRepairAndEntrySurviveDeterministicSnapshots(int unitDefinitionId)
    {
        var (state, unit, building) = CreateState(unitDefinitionId);
        state.Map.RemoveEntity(building);
        var definition = BuildingDefinitionCatalog.Get(103);
        var tower = new Tower(TilePosition(16, 16), definition.MaximumHitPoints, 1, definition.Id, definition.SpriteId, (TowerKind)0);
        tower.ApplyDamage(500);
        state.Map.AddEntity(tower);
        var command = GameCommand.RepairBuilding(1, 1, unit.Id, tower.Id);
        Assert.True(state.IsCommandValid(command));
        state.ApplyTick(1, [command]);
        var restored = GameStateSnapshotCodec.Deserialize(GameStateSnapshotCodec.Serialize(state));
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
        for (int tick = 0; tick < 800 && state.Map.Entities.Contains(unit); tick++)
        {
            state.ApplyTick(state.CurrentTick + 1, []);
            restored.ApplyTick(restored.CurrentTick + 1, []);
        }
        Assert.DoesNotContain(unit, state.Map.Entities);
        Assert.Single(tower.RepairOperations);
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
        restored = GameStateSnapshotCodec.Deserialize(GameStateSnapshotCodec.Serialize(state));
        var restoredTower = restored.Map.Entities.OfType<Tower>().Single();
        Assert.Single(restoredTower.RepairOperations);
        while (tower.RepairOperations.Count > 0)
        {
            state.ApplyTick(state.CurrentTick + 1, []);
            restored.ApplyTick(restored.CurrentTick + 1, []);
        }
        Assert.Equal(tower.MaximumHitPoints, tower.HitPoints);
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>
    /// Sends every faction's repair unit into a building and applies exactly 2,500 hit points.
    /// </summary>
    /// <param name="unitDefinitionId">The Technician, Tinkerer, or Repair Drone definition.</param>
    [Theory]
    [InlineData(21)]
    [InlineData(22)]
    [InlineData(23)]
    public void RepairUnitEntersBuildingAndSuppliesOriginalRepairAmount(int unitDefinitionId)
    {
        (LockstepGameState state, MobileEntity unit, Building building) =
            CreateState(unitDefinitionId);
        int initialHitPoints = building.HitPoints;
        GameCommand command = GameCommand.RepairBuilding(1, 1, unit.Id, building.Id);

        Assert.True(state.IsCommandValid(command));
        state.ApplyTick(1, [command]);

        for (int elapsed = 0;
             elapsed < 800 && state.Map.Entities.Contains(unit);
             elapsed++)
        {
            state.ApplyTick(state.CurrentTick + 1, []);
        }

        Assert.DoesNotContain(unit, state.Map.Entities);
        Assert.Single(building.RepairOperations);
        Assert.Equal(initialHitPoints, building.HitPoints);
        Assert.Equal(0, state.Production.Players[1].Losses);

        while (building.RepairOperations.Count > 0)
        {
            state.ApplyTick(state.CurrentTick + 1, []);
        }

        Assert.Equal(initialHitPoints + 2_500, building.HitPoints);
    }

    /// <summary>
    /// Enters the building from a position a few pixels off the entry anchor.
    /// </summary>
    /// <remarks>
    /// The entry point is a tile anchor, and a repair unit caught anywhere else inside that tile
    /// has a route the tile grid cannot plan. Entering waits for the unit to stand exactly on the
    /// entry, so without the direct final step the repair would never start.
    /// </remarks>
    [Fact]
    public void RepairUnitEntersFromInsideTheEntryTile()
    {
        (LockstepGameState state, MobileEntity unit, Building building) = CreateState(21);
        unit.PlaceAt(
            FixedVector2.FromPixels(
                13 * MapTile.WidthInPixels,
                (16 * MapTile.HeightInPixels) + 5));
        int hitPointsBeforeRepair = building.HitPoints;

        state.ApplyTick(1, [GameCommand.RepairBuilding(1, 1, unit.Id, building.Id)]);
        for (int tick = 0; tick < 200 && state.Map.Entities.Contains(unit); tick++)
        {
            state.ApplyTick(state.CurrentTick + 1, []);
        }

        Assert.DoesNotContain(unit, state.Map.Entities);
        Assert.NotEmpty(building.RepairOperations);
        Assert.True(building.HitPoints >= hitPointsBeforeRepair);
    }

    /// <summary>
    /// Gives up on an approach point that is occupied when the unit gets there.
    /// </summary>
    /// <remarks>
    /// The same limit the tanker and repair-bay systems give a target. Every sub-cell of the
    /// approach tile is taken, so the walk can never finish. Waiting instead would park the unit
    /// in front of the building for the rest of the match, with the order neither done nor
    /// visibly failed.
    /// </remarks>
    [Fact]
    public void RepairUnitGivesUpOnAnOccupiedApproachPoint()
    {
        (LockstepGameState state, MobileEntity unit, Building building) = CreateState(21);
        state.ApplyTick(1, [GameCommand.RepairBuilding(1, 1, unit.Id, building.Id)]);
        Assert.Equal(UnitActionKind.RepairBuilding, unit.PendingActionKind);

        Point approachCell = UnitNavigationGrid.GetCell(unit.Destination);
        for (int slot = 0; slot < UnitSubCell.SlotCount; slot++)
        {
            MobileEntity blocker = CreateUnit(
                6,
                ownerId: 1,
                UnitSubCell.GetWorldPosition(approachCell, slot),
                idValue: 100 + slot);
            state.Map.AddEntity(blocker);
        }

        for (int tick = 0; tick < 300 && unit.PendingActionKind is not null; tick++)
        {
            state.ApplyTick(state.CurrentTick + 1, []);
        }

        Assert.True(
            unit.PendingActionKind is null,
            $"pos={unit.Position} dest={unit.Destination} blocked={unit.BlockedMovementTicks}");
        Assert.Contains(unit, state.Map.Entities);
        Assert.Empty(building.RepairOperations);
    }

    /// <summary>Reproduces the 30 callbacks per second on the 20 Hz simulation clock.</summary>
    [Fact]
    public void RepairRateIsThreeHundredHitPointsPerSecond()
    {
        (LockstepGameState state, MobileEntity unit, Building building) = CreateState(21);
        state.ApplyTick(1, [GameCommand.RepairBuilding(1, 1, unit.Id, building.Id)]);
        AdvanceUntilConsumed(state, unit);
        int hitPointsAtEntry = building.HitPoints;

        for (int tick = 0; tick < GameRules.TicksPerSecond; tick++)
        {
            state.ApplyTick(state.CurrentTick + 1, []);
        }

        Assert.Equal(hitPointsAtEntry + 300, building.HitPoints);
        Assert.Equal(220, Assert.Single(building.RepairOperations).RemainingSteps);
    }

    /// <summary>
    /// Preserves both entry and active repair work through deterministic snapshots.
    /// </summary>
    [Fact]
    public void PendingAndActiveRepairSurviveSnapshotRecovery()
    {
        (LockstepGameState host, MobileEntity unit, Building building) = CreateState(23);
        host.ApplyTick(1, [GameCommand.RepairBuilding(1, 1, unit.Id, building.Id)]);
        LockstepGameState travelling = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(host));

        Assert.Equal(GameStateHasher.Compute(host), GameStateHasher.Compute(travelling));
        AdvanceUntilConsumed(host, unit);
        for (int tick = 0; tick < 20; tick++)
        {
            host.ApplyTick(host.CurrentTick + 1, []);
        }

        LockstepGameState repairing = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(host));
        Building restoredBuilding = Assert.Single(
            repairing.Map.Entities.OfType<Building>(),
            candidate => candidate.Id == building.Id);

        Assert.Single(restoredBuilding.RepairOperations);
        Assert.Equal(GameStateHasher.Compute(host), GameStateHasher.Compute(repairing));
        while (building.RepairOperations.Count > 0)
        {
            host.ApplyTick(host.CurrentTick + 1, []);
            repairing.ApplyTick(repairing.CurrentTick + 1, []);
        }

        Assert.Equal(GameStateHasher.Compute(host), GameStateHasher.Compute(repairing));
        Assert.Equal(building.HitPoints, restoredBuilding.HitPoints);
    }

    /// <summary>
    /// Rejects actors and targets that do not form an owned damaged repair pair.
    /// </summary>
    [Fact]
    public void CommandRequiresRepairUnitAndOwnedDamagedBuilding()
    {
        (LockstepGameState state, MobileEntity unit, Building building) = CreateState(21);
        GameCommand valid = GameCommand.RepairBuilding(1, 1, unit.Id, building.Id);

        Assert.True(state.IsCommandValid(valid));
        building.RestoreHitPoints(building.MaximumHitPoints);
        Assert.False(state.IsCommandValid(valid));

        building.ApplyDamage(100);
        Assert.False(state.IsCommandValid(GameCommand.RepairBuilding(2, 2, unit.Id, building.Id)));
        MobileEntity gunner = CreateUnit(6, ownerId: 1, position: TilePosition(3, 3), idValue: 3);
        state.Map.AddEntity(gunner);
        Assert.False(state.IsCommandValid(
            GameCommand.RepairBuilding(1, 3, gunner.Id, building.Id)));
    }

    /// <summary>
    /// Stacks repair units independently, clamps hit points, and still consumes all supplied work.
    /// </summary>
    [Fact]
    public void MultipleRepairOperationsStackAndClampAtMaximumHitPoints()
    {
        (LockstepGameState state, _, Building building) = CreateState(21);
        int initialHitPoints = building.HitPoints;
        building.StartRepairOperation(ownerId: 1);
        building.StartRepairOperation(ownerId: 1);
        var system = new BuildingRepairSystem(state.Map);

        for (int tick = 0; tick < GameRules.TicksPerSecond; tick++)
        {
            system.AdvanceTick();
        }

        Assert.Equal(initialHitPoints + 600, building.HitPoints);
        Assert.All(building.RepairOperations, operation => Assert.Equal(220, operation.RemainingSteps));
        for (int tick = GameRules.TicksPerSecond;
             tick < 200 && building.RepairOperations.Count > 0;
             tick++)
        {
            system.AdvanceTick();
        }

        Assert.Equal(building.MaximumHitPoints, building.HitPoints);
        Assert.Empty(building.RepairOperations);
    }

    /// <summary>
    /// Leaves a repair unit alive and idle when no outside target cell can be reached.
    /// </summary>
    [Fact]
    public void UnreachableBuildingDoesNotConsumeRepairUnit()
    {
        (LockstepGameState state, MobileEntity unit, Building building) = CreateState(21);
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(building.DefinitionId);
        Rectangle bounds = definition.Footprint.GetTileBounds(16, 16);
        for (int column = bounds.Left - 1; column <= bounds.Right; column++)
        {
            state.Map.Tiles[column, bounds.Top - 1].Terrain = TerrainAttribute.Impassable;
            state.Map.Tiles[column, bounds.Bottom].Terrain = TerrainAttribute.Impassable;
        }

        for (int row = bounds.Top; row < bounds.Bottom; row++)
        {
            state.Map.Tiles[bounds.Left - 1, row].Terrain = TerrainAttribute.Impassable;
            state.Map.Tiles[bounds.Right, row].Terrain = TerrainAttribute.Impassable;
        }

        state.ApplyTick(1, [GameCommand.RepairBuilding(1, 1, unit.Id, building.Id)]);

        Assert.Contains(unit, state.Map.Entities);
        Assert.Null(unit.PendingActionKind);
        Assert.Empty(building.RepairOperations);
    }

    /// <summary>
    /// Advances a state until the entering unit has been consumed by its target.
    /// </summary>
    private static void AdvanceUntilConsumed(LockstepGameState state, MobileEntity unit)
    {
        for (int elapsed = 0;
             elapsed < 800 && state.Map.Entities.Contains(unit);
             elapsed++)
        {
            state.ApplyTick(state.CurrentTick + 1, []);
        }

        Assert.DoesNotContain(unit, state.Map.Entities);
    }

    /// <summary>
    /// Creates one damaged operational barracks and a repair unit on an open map.
    /// </summary>
    private static (LockstepGameState State, MobileEntity Unit, Building Building) CreateState(
        int unitDefinitionId)
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 4711);
        state.AttachGameplayMap(new GameMap(32, 32));
        BuildingDefinition buildingDefinition = BuildingDefinitionCatalog.Get(BuildingDefinitionId);
        var building = new Building(
            buildingDefinition.Footprint.GetAnchorPosition(16, 16),
            buildingDefinition.MaximumHitPoints,
            ownerId: 1,
            BuildingDefinitionId,
            buildingDefinition.SpriteId);
        building.RestorePersistentState(new Guid("00000000-0000-0000-0000-000000000075"));
        building.EnterState(StructureState.Operational, Fixed64.FromRaw(Fixed64.OneRaw));
        building.ApplyDamage(3_000);
        MobileEntity unit = CreateUnit(
            unitDefinitionId,
            ownerId: 1,
            TilePosition(4, 16),
            idValue: unitDefinitionId);
        state.Map.AddEntity(building);
        state.Map.AddEntity(unit);
        return (state, unit, building);
    }

    /// <summary>Creates one mobile entity from its production definition.</summary>
    private static MobileEntity CreateUnit(
        int definitionId,
        int ownerId,
        FixedVector2 position,
        int idValue)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(definitionId);
        MobileEntity unit = definition.Kind switch
        {
            ProductionProductKind.Infantry => new Infantry(
                position,
                definition.MaximumHitPoints,
                ownerId,
                definitionId,
                definition.SpriteId),
            _ => throw new InvalidOperationException("The test expects an infantry definition."),
        };
        unit.RestorePersistentState(new Guid($"00000000-0000-0000-0000-{idValue:D12}"));
        return unit;
    }

    /// <summary>Gets a tile-grid world position.</summary>
    private static FixedVector2 TilePosition(int column, int row) => FixedVector2.FromPixels(
        column * MapTile.WidthInPixels,
        row * MapTile.HeightInPixels);
}
