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
using GameCoreLib.Docking;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Navigation;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies faction-specific free tankers created by completed power stations.
/// </summary>
public sealed class PowerStationTankerSpawnerTests
{
    /// <summary>
    /// Gives every faction exactly one matching tanker when its power station becomes operational.
    /// </summary>
    [Fact]
    public void CompletedPowerStationsSpawnOneMatchingTankerPerFaction()
    {
        var map = new GameMap(24, 24);
        var system = new BuildingSystem(map);
        StructureEntity remnants = system.StartDirectConstruction(
            CreateId(84), 84, TilePosition(5, 5), ownerId: 1);
        StructureEntity ashborn = system.StartDirectConstruction(
            CreateId(85), 85, TilePosition(15, 5), ownerId: 2);
        StructureEntity mechanoids = system.StartDirectConstruction(
            CreateId(86), 86, TilePosition(5, 15), ownerId: 3);
        int maximumDuration = new[] { 84, 85, 86 }
            .Max(id => BuildingDefinitionCatalog.Get(id).ConstructionDurationTicks);

        for (int tick = 0; tick < maximumDuration; tick++)
        {
            system.AdvanceTick();
        }

        Vehicle[] tankers = map.Entities.OfType<Vehicle>()
            .OrderBy(vehicle => vehicle.OwnerId)
            .ToArray();
        Assert.Equal(new[] { 48, 49, 50 }, tankers.Select(tanker => tanker.DefinitionId));
        Assert.Equal(new[] { 1, 2, 3 }, tankers.Select(tanker => tanker.OwnerId));
        Assert.Equal(StructureState.Operational, remnants.State);
        Assert.Equal(StructureState.Operational, ashborn.State);
        Assert.Equal(StructureState.Operational, mechanoids.State);
        AssertFreeOfSourceBuilding(tankers[0], remnants);
        AssertFreeOfSourceBuilding(tankers[1], ashborn);
        AssertFreeOfSourceBuilding(tankers[2], mechanoids);

        for (int tick = 0; tick < 10; tick++)
        {
            system.AdvanceTick();
        }

        Assert.Equal(3, map.Entities.OfType<Vehicle>().Count());
    }

    /// <summary>
    /// Starts the shuttle of a free tanker at the power station that supplied it.
    /// </summary>
    [Fact]
    public void FreeTankerStartsItsShuttleAtItsPowerStation()
    {
        var map = new GameMap(24, 24);
        var system = new BuildingSystem(map);
        StructureEntity powerStation = system.StartDirectConstruction(
            CreateId(84), 84, TilePosition(5, 5), ownerId: 1);

        for (int tick = 0; tick < BuildingDefinitionCatalog.Get(84).ConstructionDurationTicks; tick++)
        {
            system.AdvanceTick();
        }

        Vehicle tanker = Assert.Single(map.Entities.OfType<Vehicle>());
        Assert.Equal(TankerControlMode.Automatic, tanker.TankerControlMode);
        Assert.Equal(TankerState.Idle, tanker.TankerState);
        Assert.Equal(powerStation.Id, tanker.AutomaticPowerStationId);
        Assert.Null(tanker.AutomaticOilExtractorId);
    }

    /// <summary>
    /// Verifies that an existing nearby mobile unit is not overlapped by a free tanker.
    /// </summary>
    [Fact]
    public void FreeTankerAvoidsOccupiedMobileFootprints()
    {
        var map = new GameMap(12, 12);
        BuildingDefinition powerStationDefinition = BuildingDefinitionCatalog.Get(84);
        var powerStation = new Building(
            TilePosition(5, 5),
            powerStationDefinition.MaximumHitPoints,
            ownerId: 1,
            powerStationDefinition.Id,
            powerStationDefinition.SpriteId);
        powerStation.RestorePersistentState(CreateId(184));
        var blockingVehicle = new Vehicle(
            TilePosition(2, 4),
            maximumHitPoints: 1000,
            ownerId: 2,
            definitionId: 42,
            spriteId: 237);
        map.AddEntity(powerStation);
        map.AddEntity(blockingVehicle);

        new PowerStationTankerSpawner(map).SpawnForCompletedStructure(powerStation);

        Vehicle tanker = Assert.Single(
            map.Entities.OfType<Vehicle>(),
            vehicle => vehicle.DefinitionId == 48);
        Assert.False(GetUnitBounds(tanker).Intersects(GetUnitBounds(blockingVehicle)));
        AssertFreeOfSourceBuilding(tanker, powerStation);
    }

    /// <summary>
    /// Places the free tanker next to the station's approach cell, where tankers dock, rather
    /// than at the first corner of the footprint: on converted maps that corner was often a
    /// niche the tanker never left.
    /// </summary>
    [Theory]
    [InlineData(84)]
    [InlineData(85)]
    [InlineData(86)]
    public void FreeTankerAppearsNextToTheDock(int definitionId)
    {
        var map = new GameMap(24, 24);
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
        var powerStation = new Building(
            TilePosition(10, 10),
            definition.MaximumHitPoints,
            ownerId: 1,
            definition.Id,
            definition.SpriteId);
        powerStation.RestorePersistentState(CreateId(definitionId));
        map.AddEntity(powerStation);

        new PowerStationTankerSpawner(map).SpawnForCompletedStructure(powerStation);

        Vehicle tanker = Assert.Single(map.Entities.OfType<Vehicle>());
        Point anchor = UnitNavigationGrid.GetContainingCell(powerStation.Position);
        DockingProfile profile = DockingProfileCatalog.Get(definitionId);
        var approach = new Point(anchor.X + profile.ApproachTileOffset.X, anchor.Y + profile.ApproachTileOffset.Y);
        Point cell = UnitNavigationGrid.GetCell(tanker.Position);
        Assert.True(Math.Max(Math.Abs(cell.X - approach.X), Math.Abs(cell.Y - approach.Y)) <= 1,
            $"The tanker appeared at {cell}, the approach cell is {approach}.");
        AssertFreeOfSourceBuilding(tanker, powerStation);
    }

    /// <summary>
    /// Verifies that a tanker footprint does not overlap its source structure.
    /// </summary>
    private static void AssertFreeOfSourceBuilding(
        Vehicle tanker,
        StructureEntity source)
    {
        BuildingDefinition sourceDefinition = BuildingDefinitionCatalog.Get(source.DefinitionId);
        Point sourceAnchor = UnitNavigationGrid.GetContainingCell(source.Position);
        Rectangle sourceBounds = sourceDefinition.Footprint.GetTileBounds(
            sourceAnchor.X,
            sourceAnchor.Y);
        Assert.False(GetUnitBounds(tanker).Intersects(sourceBounds));
    }

    /// <summary>
    /// Gets the tile footprint of one mobile unit.
    /// </summary>
    private static Rectangle GetUnitBounds(MobileEntity unit)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(unit.DefinitionId);
        return UnitNavigationGrid.GetFootprintBounds(
            UnitNavigationGrid.GetCell(unit.Position),
            definition.NavigationSizeInTiles);
    }

    /// <summary>
    /// Returns the top-left world position of one map tile.
    /// </summary>
    private static FixedVector2 TilePosition(int column, int row) =>
        FixedVector2.FromPixels(
            column * MapTile.WidthInPixels,
            row * MapTile.HeightInPixels);

    /// <summary>
    /// Creates a deterministic non-empty identifier from a small integer.
    /// </summary>
    private static Guid CreateId(int value)
    {
        Span<byte> bytes = stackalloc byte[16];
        BitConverter.TryWriteBytes(bytes, value);
        bytes[15] = 2;
        return new Guid(bytes);
    }
}
