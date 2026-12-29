/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program. If not, see <http://www.gnu.org/licenses/>.
*/

using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Navigation;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies that a finished unit leaves its producer through the door instead of appearing
/// on whichever free cell a scan reaches first.
/// </summary>
public sealed class ProducerExitTests
{
    /// <summary>The Remnants barracks, which produces infantry.</summary>
    private const int BarracksDefinitionId = 75;

    /// <summary>The Remnants machine gunner.</summary>
    private const int GunnerProductDefinitionId = 6;

    /// <summary>
    /// Recovers the door of every building that releases units, and of nothing else.
    /// </summary>
    [Fact]
    public void EveryUnitProducingBuildingHasADoor()
    {
        foreach (int definitionId in new[] { 75, 76, 77, 78, 79, 80 })
        {
            Assert.True(
                BuildingDoorCatalog.TryGetDoor(definitionId, out FixedVector2 door),
                $"Building {definitionId} produces units but has no door.");

            // The door sits low on the building, which is what makes it a door and not the
            // smoke anchor high above the roof.
            Assert.True(door.Y > Fixed64.Zero, $"The door of building {definitionId} is not low.");
        }

        // Walls, towers and barriers release nothing.
        foreach (int definitionId in new[] { 103, 110, 115, 118 })
        {
            Assert.False(BuildingDoorCatalog.TryGetDoor(definitionId, out _));
        }
    }

    /// <summary>
    /// Places a finished unit in the doorway and sends it to a cell outside the building.
    /// </summary>
    [Fact]
    public void AFinishedUnitStartsInTheDoorwayAndWalksOut()
    {
        var map = new GameMap(16, 16);
        Building barracks = AddBarracks(map, tileX: 5, tileY: 5);
        Rectangle footprint = BuildingDefinitionCatalog
            .Get(barracks.DefinitionId)
            .Footprint
            .GetTileBounds(5, 5);
        var production = new ProductionSystem(map, [CreatePlayer()]);

        Assert.True(production.TryDeployCompletedUnit(
            CreateId(1),
            playerId: 1,
            barracks.Id,
            GunnerProductDefinitionId));

        MobileEntity unit = Assert.Single(map.Entities.OfType<MobileEntity>());
        Assert.True(unit.IsLeavingProducer);
        Assert.Equal(
            BuildingDoorCatalog.GetDoorPosition(barracks.DefinitionId, barracks.Position),
            unit.Position);
        Assert.True(
            footprint.Contains(UnitNavigationGrid.GetCell(unit.Position)),
            "The doorway lies on the building itself.");
        Assert.False(footprint.Contains(UnitNavigationGrid.GetCell(unit.Destination)));

        var movement = new UnitMovementSystem(map);
        for (int tick = 0; tick < 60 && unit.IsLeavingProducer; tick++)
        {
            movement.AdvanceTick();
        }

        Assert.False(unit.IsLeavingProducer);
        Assert.Equal(unit.Destination, unit.Position);
        Assert.False(footprint.Contains(UnitNavigationGrid.GetCell(unit.Position)));
    }

    /// <summary>
    /// Places a unit on its exit cell when the walk out never completes.
    /// </summary>
    /// <remarks>
    /// The safety net matters because the doorway lies on the building's own tiles: a unit
    /// left standing there could not be reached by the pathfinder at all.
    /// </remarks>
    [Fact]
    public void AUnitThatCannotWalkOutIsPlacedOnItsExitCell()
    {
        const int timeoutTicks = 2;
        var map = new GameMap(16, 16);
        Building barracks = AddBarracks(map, tileX: 5, tileY: 5);
        var unit = new Infantry(
            BuildingDoorCatalog.GetDoorPosition(barracks.DefinitionId, barracks.Position),
            maximumHitPoints: 450,
            ownerId: 1,
            GunnerProductDefinitionId,
            spriteId: 212);
        unit.RestorePersistentState(CreateId(2));
        map.AddEntity(unit);

        // An exit far out of reach stands in for a doorway that never clears: the walk cannot
        // finish before its time runs out.
        FixedVector2 exitPosition = TilePosition(14, 14);
        unit.BeginLeavingProducer(exitPosition, timeoutTicks);

        var movement = new UnitMovementSystem(map);
        for (int tick = 0; tick <= timeoutTicks; tick++)
        {
            movement.AdvanceTick();
        }

        // The exit is snapped to a free sub-cell of its tile, so the unit lands on the
        // destination the movement system settled on, not on the raw tile centre.
        Assert.False(unit.IsLeavingProducer);
        Assert.Equal(unit.Destination, unit.Position);
        Assert.Equal(
            UnitNavigationGrid.GetCell(exitPosition),
            UnitNavigationGrid.GetCell(unit.Position));
    }

    /// <summary>
    /// Keeps the second finished unit out of a doorway the first one still stands in.
    /// </summary>
    [Fact]
    public void ASecondUnitDoesNotStartInAnOccupiedDoorway()
    {
        var map = new GameMap(16, 16);
        Building barracks = AddBarracks(map, tileX: 5, tileY: 5);
        var production = new ProductionSystem(map, [CreatePlayer()]);
        Assert.True(production.TryDeployCompletedUnit(
            CreateId(3),
            playerId: 1,
            barracks.Id,
            GunnerProductDefinitionId));
        Assert.True(production.TryDeployCompletedUnit(
            CreateId(4),
            playerId: 1,
            barracks.Id,
            GunnerProductDefinitionId));

        MobileEntity[] units = map.Entities
            .OfType<MobileEntity>()
            .OrderBy(unit => unit.Id)
            .ToArray();
        Assert.Equal(2, units.Length);
        Assert.NotEqual(units[0].Position, units[1].Position);
        Assert.Single(units, unit => unit.IsLeavingProducer);
    }

    /// <summary>
    /// Sends a finished unit on to the gathering point once it has cleared the doorway.
    /// </summary>
    [Fact]
    public void AFinishedUnitHeadsForTheGatheringPointAfterLeaving()
    {
        var map = new GameMap(16, 16);
        Building barracks = AddBarracks(map, tileX: 5, tileY: 5);
        FixedVector2 rallyPoint = TilePosition(12, 12);
        barracks.SetRallyPoint(rallyPoint);
        var production = new ProductionSystem(map, [CreatePlayer()]);
        Assert.True(production.TryDeployCompletedUnit(
            CreateId(5),
            playerId: 1,
            barracks.Id,
            GunnerProductDefinitionId));

        MobileEntity unit = Assert.Single(map.Entities.OfType<MobileEntity>());

        // The doorway comes first: heading straight for the gathering point would send the
        // unit through the building.
        Assert.True(unit.IsLeavingProducer);
        Assert.NotEqual(rallyPoint, unit.Destination);
        Assert.Equal(rallyPoint, unit.RallyPointDestination);

        var movement = new UnitMovementSystem(map);
        for (int tick = 0; tick < 60 && unit.IsLeavingProducer; tick++)
        {
            movement.AdvanceTick();
        }

        Assert.False(unit.IsLeavingProducer);
        Assert.Null(unit.RallyPointDestination);
        Assert.Equal(
            UnitNavigationGrid.GetCell(rallyPoint),
            UnitNavigationGrid.GetCell(unit.Destination));
    }

    /// <summary>
    /// Sends a unit straight to the gathering point when it does not walk out of a door.
    /// </summary>
    [Fact]
    public void AUnitWithoutADoorHeadsForTheGatheringPointAtOnce()
    {
        var map = new GameMap(16, 16);
        Building barracks = AddBarracks(map, tileX: 5, tileY: 5);
        FixedVector2 rallyPoint = TilePosition(12, 12);
        barracks.SetRallyPoint(rallyPoint);
        var production = new ProductionSystem(map, [CreatePlayer()]);

        // The first unit takes the doorway, so the second one starts outside it.
        Assert.True(production.TryDeployCompletedUnit(
            CreateId(6), 1, barracks.Id, GunnerProductDefinitionId));
        Assert.True(production.TryDeployCompletedUnit(
            CreateId(7), 1, barracks.Id, GunnerProductDefinitionId));

        MobileEntity direct = Assert.Single(
            map.Entities.OfType<MobileEntity>(),
            unit => !unit.IsLeavingProducer);
        Assert.Null(direct.RallyPointDestination);
        Assert.Equal(
            UnitNavigationGrid.GetCell(rallyPoint),
            UnitNavigationGrid.GetCell(direct.Destination));
    }

    /// <summary>Creates a Remnants production state for player one.</summary>
    /// <returns>The production state.</returns>
    private static PlayerProductionState CreatePlayer() =>
        new(1, GameSpriteFaction.Remnants, 10_000);

    /// <summary>Adds one operational barracks at a tile position.</summary>
    /// <param name="map">The map receiving the building.</param>
    /// <param name="tileX">The horizontal anchor tile.</param>
    /// <param name="tileY">The vertical anchor tile.</param>
    /// <returns>The added building.</returns>
    private static Building AddBarracks(GameMap map, int tileX, int tileY)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(BarracksDefinitionId);
        var building = new Building(
            TilePosition(tileX, tileY),
            definition.MaximumHitPoints,
            ownerId: 1,
            definition.Id,
            definition.SpriteId);
        building.RestorePersistentState(CreateId(100));
        building.EnterState(StructureState.Operational, Fixed64.FromRaw(Fixed64.OneRaw));
        map.AddEntity(building);
        return building;
    }

    /// <summary>Gets the centre of one tile in world pixels.</summary>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <returns>The tile centre.</returns>
    private static FixedVector2 TilePosition(int tileX, int tileY) =>
        FixedVector2.FromPixels(
            (tileX * MapTile.WidthInPixels) + (MapTile.WidthInPixels / 2),
            (tileY * MapTile.HeightInPixels) + (MapTile.HeightInPixels / 2));

    /// <summary>Creates a reproducible entity identifier.</summary>
    /// <param name="seed">The seed byte.</param>
    /// <returns>The identifier.</returns>
    private static Guid CreateId(int seed)
    {
        byte[] bytes = new byte[16];
        bytes[0] = (byte)seed;
        bytes[15] = 0x5C;
        return new Guid(bytes);
    }
}
