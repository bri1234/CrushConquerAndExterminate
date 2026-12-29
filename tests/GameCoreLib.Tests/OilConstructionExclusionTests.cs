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
using GameCoreLib.Numerics;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies oil construction reservations around each oil source.</summary>
public sealed class OilConstructionExclusionTests
{
    /// <summary>Checks every surrounding cell, including the inclusive edges and square corners.</summary>
    [Fact]
    public void OriginalReservationCoversNineColumnsAndSevenRows()
    {
        var map = new GameMap(30, 30);
        map.AddEntity(new OilPatch(FixedVector2.FromPixels(320, 320), 0, 16));
        var system = new BuildingSystem(map);
        int blockedCells = 0;

        for (int y = 5; y <= 15; y++)
        {
            for (int x = 4; x <= 16; x++)
            {
                // Barracks cell zero is occupied and sits one column left of its anchor.
                BuildingPlacementTile tile = system.EvaluatePlacement(
                    75, FixedVector2.FromPixels((x + 1) * 32, y * 32)).Tiles[0];
                bool excluded = x >= 6 && x <= 14 && y >= 7 && y <= 13;
                Assert.Equal(!excluded, tile.IsOutsideOilExclusion);
                if (!tile.IsOutsideOilExclusion)
                {
                    blockedCells++;
                }
            }
        }

        Assert.Equal(63, blockedCells);
    }

    /// <summary>Rejects direct placement when only the unoccupied mask row overlaps the reservation.</summary>
    [Fact]
    public void EveryFootprintCellBlocksDirectPlacement()
    {
        var map = new GameMap(30, 30);
        map.AddEntity(new OilPatch(FixedVector2.FromPixels(320, 320), 0, 16));
        map.AddEntity(StructureFactory.Create(BuildingDefinitionCatalog.Get(75), TilePosition(5, 3), 1));
        var system = new BuildingSystem(map);

        // Barracks occupies its first two rows; its third row only reserves building space.
        Assert.True(system.CanPlace(75, TilePosition(10, 4), ownerId: 1));
        BuildingPlacementEvaluation placement = system.EvaluatePlacement(75, TilePosition(10, 5), ownerId: 1);
        Assert.True(placement.MeetsPlacementWideRules);
        Assert.Equal(3, placement.Tiles.Count(tile => !tile.IsOutsideOilExclusion));
        Assert.False(system.CanPlace(75, TilePosition(10, 5), ownerId: 1));
        Assert.Throws<InvalidOperationException>(() => system.StartDirectConstruction(
            Guid.NewGuid(), 75, TilePosition(10, 5), ownerId: 1));
    }

    /// <summary>Requires an owned oil extractor even when an ordinary building supplies construction range.</summary>
    [Fact]
    public void DefensesWithoutAnOwnedExtractorCannotOverlapOil()
    {
        GameMap map = CreateOilMap();
        var system = new BuildingSystem(map);
        FixedVector2 position = TilePosition(14, 10);

        foreach (int definitionId in Enumerable.Range(103, 18))
        {
            BuildingPlacementEvaluation placement = system.EvaluatePlacement(definitionId, position, ownerId: 1);
            Assert.True(placement.MeetsPlacementWideRules);
            Assert.Contains(placement.Tiles, tile => !tile.IsOutsideOilExclusion);
            Assert.False(system.CanPlace(definitionId, position, ownerId: 1));
        }

        Assert.Throws<InvalidOperationException>(() => system.StartProductionConstruction(
            Guid.NewGuid(), 103, position, ownerId: 1));
    }

    /// <summary>Allows every defense beside each faction's operational extractor while keeping normal buildings out.</summary>
    [Theory]
    [InlineData(87)]
    [InlineData(88)]
    [InlineData(89)]
    public void OwnedExtractorPermitsOnlyDefenses(int extractorDefinitionId)
    {
        GameMap map = CreateOilMap();
        StructureEntity extractor = StructureFactory.Create(
            BuildingDefinitionCatalog.Get(extractorDefinitionId), TilePosition(10, 10), 1);
        map.AddEntity(extractor);
        Assert.Single(map.Entities.OfType<OilPatch>()).Occupy(extractor.Id);
        var system = new BuildingSystem(map);
        FixedVector2 position = TilePosition(14, 10);

        foreach (int definitionId in Enumerable.Range(103, 18))
        {
            Assert.True(system.CanPlace(definitionId, position, ownerId: 1), $"Definition {definitionId}");
        }

        BuildingPlacementEvaluation normal = system.EvaluatePlacement(75, position, ownerId: 1);
        Assert.True(normal.MeetsPlacementWideRules);
        Assert.False(normal.CanPlace);
        Assert.Equal(6, normal.Tiles.Count(tile => !tile.IsOutsideOilExclusion));
        Assert.False(system.CanPlace(103, position));

        StructureEntity tower = system.StartProductionConstruction(Guid.NewGuid(), 103, position, ownerId: 1);
        Assert.Equal(StructureState.Constructing, tower.State);
    }

    /// <summary>Rejects foreign or unfinished extractors without confusing oil exclusion with construction range.</summary>
    [Theory]
    [InlineData(2, StructureState.Operational)]
    [InlineData(1, StructureState.Transforming)]
    [InlineData(1, StructureState.Constructing)]
    [InlineData(1, StructureState.Destroying)]
    [InlineData(1, StructureState.Recycling)]
    public void ForeignOrNonOperationalExtractorDoesNotPermitDefenses(int ownerId, StructureState state)
    {
        GameMap map = CreateOilMap();
        StructureEntity extractor = StructureFactory.Create(
            BuildingDefinitionCatalog.Get(87), TilePosition(10, 10), ownerId);
        extractor.State = state;
        map.AddEntity(extractor);

        BuildingPlacementEvaluation placement = new BuildingSystem(map).EvaluatePlacement(
            103, TilePosition(14, 10), ownerId: 1);

        Assert.True(placement.MeetsPlacementWideRules);
        Assert.False(placement.CanPlace);
        Assert.Contains(placement.Tiles, tile => !tile.IsOutsideOilExclusion);
    }

    /// <summary>Uses the existing inclusive five-tile square range for the oil exception.</summary>
    [Theory]
    [InlineData(20, true)]
    [InlineData(21, false)]
    public void ExtractorExceptionRequiresConstructionRange(int extractorColumn, bool expected)
    {
        GameMap map = CreateOilMap();
        map.AddEntity(StructureFactory.Create(
            BuildingDefinitionCatalog.Get(87), TilePosition(extractorColumn, 15), 1));

        BuildingPlacementEvaluation placement = new BuildingSystem(map).EvaluatePlacement(
            103, TilePosition(14, 10), ownerId: 1);

        Assert.True(placement.MeetsPlacementWideRules);
        Assert.Equal(expected, placement.CanPlace);
    }

    /// <summary>Still rejects terrain and entity collisions when an extractor grants the oil exception.</summary>
    [Fact]
    public void ExtractorExceptionDoesNotBypassOtherPlacementRules()
    {
        GameMap map = CreateOilMap();
        map.AddEntity(StructureFactory.Create(BuildingDefinitionCatalog.Get(87), TilePosition(10, 10), 1));
        var system = new BuildingSystem(map);
        FixedVector2 position = TilePosition(14, 10);
        map.Tiles[13, 9].Terrain = TerrainAttribute.NoBuild;
        BuildingPlacementEvaluation terrain = system.EvaluatePlacement(103, position, ownerId: 1);

        Assert.All(terrain.Tiles, tile => Assert.True(tile.IsOutsideOilExclusion));
        Assert.False(terrain.CanPlace);
        Assert.Contains(terrain.Tiles, tile => !tile.IsTerrainBuildable);

        BuildingPlacementEvaluation collision = system.EvaluatePlacement(103, TilePosition(10, 10), ownerId: 1);
        Assert.All(collision.Tiles, tile => Assert.True(tile.IsOutsideOilExclusion));
        Assert.False(collision.CanPlace);
        Assert.Contains(collision.Tiles, tile => !tile.IsUnoccupied);
    }

    /// <summary>Retains each faction's vehicle deployment onto a free oil source.</summary>
    [Theory]
    [InlineData(87)]
    [InlineData(88)]
    [InlineData(89)]
    public void ExtractorsStillDeployOnFreeOil(int definitionId)
    {
        var map = new GameMap(30, 30);
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
        FixedVector2 position = TilePosition(10, 10);
        var vehicle = new Vehicle(position, 1000, 1,
            definition.DeploymentVehicleDefinitionId!.Value, definition.DeploymentVehicleSpriteId!.Value);
        var source = new OilPatch(position, 0, 16);
        map.AddEntity(source);
        map.AddEntity(vehicle);
        var system = new BuildingSystem(map);

        Assert.True(system.CanDeployVehicle(vehicle.Id));
        StructureEntity extractor = system.DeployVehicle(vehicle.Id);
        Assert.Equal(definitionId, extractor.DefinitionId);
        Assert.Equal(extractor.Id, source.OccupyingExtractorId);
    }

    /// <summary>Retains the mask-based deployment rule when only a headquarters reservation row overlaps oil.</summary>
    [Fact]
    public void VehicleDeploymentUsesOccupiedMaskCellsForOil()
    {
        var map = new GameMap(30, 30);
        map.AddEntity(new OilPatch(TilePosition(10, 10), 0, 16));
        var vehicle = new Vehicle(TilePosition(10, 5), 1000, 1, 42, 237);
        map.AddEntity(vehicle);
        var system = new BuildingSystem(map);

        // The headquarters reserves rows 3..7, but only rows 5 and 6 are occupied.
        Assert.True(system.CanDeployVehicle(vehicle.Id));
        Assert.Equal(72, system.DeployVehicle(vehicle.Id).DefinitionId);
    }

    /// <summary>Preserves the exclusive upper map limit used when oil flags are written.</summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(14, 14)]
    public void ReservationIsClippedAtMapEdges(int oilX, int oilY)
    {
        var map = new GameMap(15, 15);
        map.AddEntity(new OilPatch(FixedVector2.FromPixels(oilX * 32, oilY * 32), 0, 16));
        var system = new BuildingSystem(map);

        for (int y = 0; y < 15; y++)
        {
            for (int x = 0; x < 14; x++)
            {
                BuildingPlacementEvaluation placement = system.EvaluatePlacement(
                    75, FixedVector2.FromPixels((x + 1) * 32, y * 32));
                // The first two rows have all three mask bits set, including the last map column.
                foreach (BuildingPlacementTile tile in placement.Tiles.Take(6))
                {
                    bool excluded = tile.Column >= oilX - 4 && tile.Column <= oilX + 4 &&
                        tile.Row >= oilY - 3 && tile.Row <= oilY + 3 &&
                        tile.Column < 14 && tile.Row < 14;
                    Assert.Equal(!excluded, tile.IsOutsideOilExclusion);
                }
            }
        }
    }

    /// <summary>Creates a source and a nearby ordinary building that supplies independent construction range.</summary>
    private static GameMap CreateOilMap()
    {
        var map = new GameMap(30, 30);
        map.AddEntity(new OilPatch(TilePosition(10, 10), 0, 16));
        map.AddEntity(StructureFactory.Create(BuildingDefinitionCatalog.Get(75), TilePosition(18, 9), 1));
        return map;
    }

    /// <summary>Converts tile coordinates to a world anchor.</summary>
    private static FixedVector2 TilePosition(int column, int row) =>
        FixedVector2.FromPixels(column * MapTile.WidthInPixels, row * MapTile.HeightInPixels);
}
