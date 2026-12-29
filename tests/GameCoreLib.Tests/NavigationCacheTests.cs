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
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies that cached static navigation data answers exactly like the data it replaces.
/// </summary>
public sealed class NavigationCacheTests
{
    private const int BuildingDefinitionId = 75;
    private const int InfantryDefinitionId = 6;

    /// <summary>
    /// Verifies that the component lookup agrees with a full static path search for every movement class.
    /// </summary>
    [Fact]
    public void ReachabilityMatchesTheStaticPathSearch()
    {
        GameMap map = CreateRandomMap(seed: 7);
        var navigationMap = new UnitNavigationMap(map);
        IUnitPathfinder pathfinder = UnitPathfinderFactory.Create(navigationMap);
        var random = new Random(11);
        UnitDefinition[] movementClasses = UnitDefinitionCatalog.All
            .GroupBy(StaticNavigationKey.From)
            .Select(group => group.First())
            .ToArray();
        int entityIndex = 0;

        foreach (UnitDefinition definition in movementClasses)
        {
            for (int sample = 0; sample < 80; sample++)
            {
                var start = new Point(random.Next(map.WidthInTiles), random.Next(map.HeightInTiles));
                var target = new Point(random.Next(map.WidthInTiles), random.Next(map.HeightInTiles));
                MobileEntity unit = UnitFactory.Create(
                    definition,
                    CellPosition(start.X, start.Y),
                    ownerId: 1,
                    CreateId(++entityIndex),
                    armorUpgradeLevel: 0);

                IReadOnlyList<FixedVector2> path = pathfinder.FindPath(unit, target);
                bool pathEndsOnTarget = start == target ||
                    (path.Count > 0 && UnitNavigationGrid.GetCell(path[^1]) == target);

                Assert.True(
                    pathEndsOnTarget == navigationMap.IsReachable(definition, start, target),
                    $"Definition {definition.DefinitionId} from {start} to {target}.");
            }
        }
    }

    /// <summary>
    /// Verifies that the cached snapshot follows a structure that changes in place.
    /// </summary>
    [Fact]
    public void SnapshotFollowsStructureChanges()
    {
        var map = new GameMap(24, 24);
        map.EnableNavigationCache();
        Building building = CreateBuilding(CellPosition(5, 5), CreateId(1));
        map.AddEntity(building);
        UnitDefinition infantry = UnitDefinitionCatalog.Get(InfantryDefinitionId);
        Point blockedCell = GetFirstOccupiedCell(5, 5);
        var before = new UnitNavigationMap(map);

        Assert.Same(map.NavigationCache!.GetSnapshot(map), map.NavigationCache.GetSnapshot(map));
        Assert.False(before.IsCellPassable(infantry, blockedCell));

        building.Position = CellPosition(15, 15);
        var after = new UnitNavigationMap(map);

        Assert.True(after.IsCellPassable(infantry, blockedCell));
        Assert.False(after.IsCellPassable(infantry, GetFirstOccupiedCell(15, 15)));
        Assert.False(before.IsCellPassable(infantry, blockedCell));
    }

    /// <summary>
    /// Verifies that a shared threat map is reused until an enemy attack area changes.
    /// </summary>
    [Fact]
    public void ThreatMapFollowsEnemyMovement()
    {
        var map = new GameMap(30, 20);
        map.EnableNavigationCache();
        MobileEntity enemy = UnitFactory.Create(
            UnitDefinitionCatalog.Get(InfantryDefinitionId),
            CellPosition(10, 7),
            ownerId: 2,
            CreateId(1),
            armorUpgradeLevel: 0);
        map.AddEntity(enemy);

        PlayerThreatMap first = new UnitNavigationMap(map).GetThreatMap(1);
        Assert.Same(first, new UnitNavigationMap(map).GetThreatMap(1));

        enemy.Position = CellPosition(24, 15);
        PlayerThreatMap moved = new UnitNavigationMap(map).GetThreatMap(1);
        var expected = new PlayerThreatMap(map, 1);

        Assert.NotSame(first, moved);
        for (int row = 0; row < map.HeightInTiles; row++)
        {
            for (int column = 0; column < map.WidthInTiles; column++)
            {
                var cell = new Point(column, row);
                Assert.Equal(expected.GetThreat(cell), moved.GetThreat(cell));
            }
        }
    }

    /// <summary>
    /// Verifies that replacing the terrain discards navigation data cached for the old terrain.
    /// </summary>
    [Fact]
    public void CopyingTerrainDiscardsTheCache()
    {
        var map = new GameMap(8, 8);
        map.EnableNavigationCache();
        UnitDefinition infantry = UnitDefinitionCatalog.Get(InfantryDefinitionId);
        Assert.True(new UnitNavigationMap(map).IsCellPassable(infantry, new Point(4, 4)));

        var source = new GameMap(8, 8);
        source.Tiles[4, 4].Terrain = TerrainAttribute.Impassable;
        map.CopyTerrainFrom(source);

        Assert.False(new UnitNavigationMap(map).IsCellPassable(infantry, new Point(4, 4)));
    }

    /// <summary>
    /// Verifies that reused search buffers still find correct routes on maps of a different shape.
    /// </summary>
    [Fact]
    public void ConsecutiveSearchesOnDifferentlyShapedMapsFindTheirTargets()
    {
        var wide = new GameMap(20, 10);
        var tall = new GameMap(10, 20);
        MobileEntity unit = UnitFactory.Create(
            UnitDefinitionCatalog.Get(InfantryDefinitionId),
            CellPosition(1, 1),
            ownerId: 1,
            CreateId(1),
            armorUpgradeLevel: 0);

        IReadOnlyList<FixedVector2> widePath = UnitPathfinderFactory.Create(wide).FindPath(unit, new Point(18, 8));
        IReadOnlyList<FixedVector2> tallPath = UnitPathfinderFactory.Create(tall).FindPath(unit, new Point(8, 18));

        Assert.Equal(new Point(18, 8), UnitNavigationGrid.GetCell(widePath[^1]));
        Assert.Equal(new Point(8, 18), UnitNavigationGrid.GetCell(tallPath[^1]));
        AssertContinuous(new Point(1, 1), widePath);
        AssertContinuous(new Point(1, 1), tallPath);
    }

    /// <summary>
    /// Asserts that every waypoint is adjacent to the one before it.
    /// </summary>
    private static void AssertContinuous(Point start, IReadOnlyList<FixedVector2> path)
    {
        Point previous = start;
        foreach (FixedVector2 waypoint in path)
        {
            Point cell = UnitNavigationGrid.GetCell(waypoint);
            Assert.True(Math.Abs(cell.X - previous.X) <= 1 && Math.Abs(cell.Y - previous.Y) <= 1);
            previous = cell;
        }
    }

    /// <summary>
    /// Creates a map with mixed terrain and a few buildings of different owners.
    /// </summary>
    private static GameMap CreateRandomMap(int seed)
    {
        TerrainAttribute[] terrains =
        [
            TerrainAttribute.Open,
            TerrainAttribute.Open,
            TerrainAttribute.Open,
            TerrainAttribute.Open,
            TerrainAttribute.Open,
            TerrainAttribute.Impassable,
            TerrainAttribute.Trees,
            TerrainAttribute.InfantryOnly,
            TerrainAttribute.ShallowWater,
            TerrainAttribute.DeepWater,
        ];
        var random = new Random(seed);
        var map = new GameMap(24, 24);
        for (int row = 0; row < map.HeightInTiles; row++)
        {
            for (int column = 0; column < map.WidthInTiles; column++)
            {
                map.Tiles[column, row].Terrain = terrains[random.Next(terrains.Length)];
            }
        }

        map.AddEntity(CreateBuilding(CellPosition(6, 6), CreateId(1001)));
        Building enemyBuilding = CreateBuilding(CellPosition(16, 14), CreateId(1002));
        enemyBuilding.OwnerId = 2;
        map.AddEntity(enemyBuilding);
        return map;
    }

    /// <summary>
    /// Creates one operational building owned by player one.
    /// </summary>
    private static Building CreateBuilding(FixedVector2 position, Guid id)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(BuildingDefinitionId);
        var building = new Building(
            position,
            definition.MaximumHitPoints,
            ownerId: 1,
            definition.Id,
            definition.SpriteId);
        building.RestorePersistentState(id);
        return building;
    }

    /// <summary>
    /// Gets the first cell the test building blocks when its anchor stands on one tile.
    /// </summary>
    private static Point GetFirstOccupiedCell(int column, int row)
    {
        BuildingFootprint footprint = BuildingDefinitionCatalog.Get(BuildingDefinitionId).Footprint;
        Rectangle bounds = footprint.GetTileBounds(column, row);
        for (int relativeRow = 0; relativeRow < footprint.HeightInTiles; relativeRow++)
        {
            for (int relativeColumn = 0; relativeColumn < footprint.WidthInTiles; relativeColumn++)
            {
                if (footprint.IsOccupiedCell(relativeColumn, relativeRow))
                {
                    return new Point(bounds.X + relativeColumn, bounds.Y + relativeRow);
                }
            }
        }

        throw new InvalidOperationException("The test building blocks no cell.");
    }

    /// <summary>
    /// Converts a tile-grid cell to its exact world position.
    /// </summary>
    private static FixedVector2 CellPosition(int column, int row) =>
        FixedVector2.FromPixels(
            column * MapTile.WidthInPixels,
            row * MapTile.HeightInPixels);

    /// <summary>
    /// Creates a stable non-empty entity identifier.
    /// </summary>
    private static Guid CreateId(int index) =>
        new($"00000000-0000-0000-0000-{index:000000000000}");
}
