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
using GameCoreLib.Map;
using GameCoreLib.Production;

namespace GameCoreLib.Navigation;

/// <summary>
/// Holds the static structure obstacles of one map state and the passability grids derived from them.
/// </summary>
/// <remarks>
/// A snapshot never changes after it has been created. When structures change, the map's
/// <see cref="NavigationSnapshotCache"/> creates a new snapshot, while navigation maps that
/// still hold the old one keep seeing exactly the state they were created for.
/// </remarks>
internal sealed class NavigationObstacleSnapshot
{
    private readonly GameMap _map;
    private readonly StructureObstacle?[,] _structureObstacles;
    private readonly object _gridCreationLock = new();
    private StaticNavigationGrid[] _grids = [];

    /// <summary>
    /// Creates a snapshot from already collected structure obstacles.
    /// </summary>
    /// <param name="map">The map the obstacles belong to.</param>
    /// <param name="structureObstacles">The structure obstacle of every tile.</param>
    private NavigationObstacleSnapshot(GameMap map, StructureObstacle?[,] structureObstacles)
    {
        _map = map;
        _structureObstacles = structureObstacles;
    }

    /// <summary>
    /// Captures the current structure obstacles of a map.
    /// </summary>
    /// <param name="map">The map containing terrain and structures.</param>
    /// <returns>The new snapshot.</returns>
    internal static NavigationObstacleSnapshot Create(GameMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        return new NavigationObstacleSnapshot(map, CreateStructureObstacleMap(map));
    }

    /// <summary>
    /// Gets whether any structure blocks one tile.
    /// </summary>
    /// <param name="column">The tile column inside the map.</param>
    /// <param name="row">The tile row inside the map.</param>
    /// <returns>Whether a structure or tech bunker occupies the tile.</returns>
    internal bool HasStructure(int column, int row) => _structureObstacles[column, row].HasValue;

    /// <summary>
    /// Gets the structure that blocks one tile.
    /// </summary>
    /// <param name="column">The tile column inside the map.</param>
    /// <param name="row">The tile row inside the map.</param>
    /// <param name="obstacle">Receives the blocking structure.</param>
    /// <returns>Whether a structure or tech bunker occupies the tile.</returns>
    internal bool TryGetStructure(int column, int row, out StructureObstacle obstacle)
    {
        StructureObstacle? candidate = _structureObstacles[column, row];
        obstacle = candidate.GetValueOrDefault();
        return candidate.HasValue;
    }

    /// <summary>
    /// Gets the static passability grid of one movement class.
    /// </summary>
    /// <param name="definition">The unit definition supplying movement type, mask, and size.</param>
    /// <returns>The grid shared by every unit of the same movement class.</returns>
    /// <remarks>
    /// A map has only a handful of movement classes, so the grids are kept in a short array that
    /// is replaced as a whole when one is added. Readers therefore need no lock.
    /// </remarks>
    internal StaticNavigationGrid GetGrid(UnitDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        StaticNavigationKey key = StaticNavigationKey.From(definition);
        if (FindGrid(Volatile.Read(ref _grids), key) is StaticNavigationGrid known)
        {
            return known;
        }

        lock (_gridCreationLock)
        {
            if (FindGrid(_grids, key) is StaticNavigationGrid created)
            {
                return created;
            }

            var grid = new StaticNavigationGrid(_map, this, key);
            Volatile.Write(ref _grids, [.. _grids, grid]);
            return grid;
        }
    }

    /// <summary>
    /// Finds the grid of one movement class among the grids created so far.
    /// </summary>
    /// <param name="grids">The grids created so far.</param>
    /// <param name="key">The movement class.</param>
    /// <returns>The grid, or <see langword="null"/> when none exists yet.</returns>
    private static StaticNavigationGrid? FindGrid(StaticNavigationGrid[] grids, StaticNavigationKey key)
    {
        foreach (StaticNavigationGrid grid in grids)
        {
            if (grid.Key == key)
            {
                return grid;
            }
        }

        return null;
    }

    /// <summary>
    /// Creates classified structure-obstacle cells from structure footprints.
    /// </summary>
    /// <param name="map">The map whose structures are inspected.</param>
    /// <returns>The structure obstacle map including ownership.</returns>
    private static StructureObstacle?[,] CreateStructureObstacleMap(GameMap map)
    {
        var obstacles = new StructureObstacle?[map.WidthInTiles, map.HeightInTiles];
        foreach (GameEntity entity in map.Entities)
        {
            if (!TryGetBlockingBounds(
                    entity,
                    out Rectangle obstacle,
                    out BuildingFootprint? footprint))
            {
                continue;
            }

            for (int row = Math.Max(0, obstacle.Top);
                 row < Math.Min(map.HeightInTiles, obstacle.Bottom);
                 row++)
            {
                for (int column = Math.Max(0, obstacle.Left);
                     column < Math.Min(map.WidthInTiles, obstacle.Right);
                     column++)
                {
                    if (footprint is not null &&
                        !footprint.IsOccupiedCell(column - obstacle.Left, row - obstacle.Top))
                    {
                        continue;
                    }

                    obstacles[column, row] = new StructureObstacle(entity.OwnerId);
                }
            }
        }

        return obstacles;
    }

    /// <summary>
    /// Gets the reserved tile rectangle of one entity that blocks unit movement.
    /// </summary>
    /// <param name="entity">The entity to classify.</param>
    /// <param name="bounds">Receives the complete reserved tile rectangle.</param>
    /// <param name="footprint">
    /// Receives the occupancy mask selecting the blocking cells inside <paramref name="bounds"/>,
    /// or <see langword="null"/> when every cell of the rectangle blocks.
    /// </param>
    /// <returns>Whether the entity blocks unit movement at all.</returns>
    private static bool TryGetBlockingBounds(
        GameEntity entity,
        out Rectangle bounds,
        out BuildingFootprint? footprint)
    {
        switch (entity)
        {
            case StructureEntity structure when BuildingDefinitionCatalog.TryGet(
                structure.DefinitionId,
                out BuildingDefinition? definition):
                footprint = definition.Footprint;
                bounds = footprint.GetTileBounds(
                    GetTileCoordinate(structure.Position.X),
                    GetTileCoordinate(structure.Position.Y));
                return true;

            case TechBunker bunker:
                footprint = null;
                bounds = new Rectangle(
                    GetTileCoordinate(bunker.Position.X),
                    GetTileCoordinate(bunker.Position.Y),
                    1,
                    1);
                return true;

            default:
                footprint = null;
                bounds = Rectangle.Empty;
                return false;
        }
    }

    /// <summary>
    /// Converts a non-negative world coordinate to its containing terrain tile.
    /// </summary>
    /// <param name="coordinate">The world coordinate to convert.</param>
    /// <returns>The containing tile coordinate.</returns>
    private static int GetTileCoordinate(Fixed64 coordinate) =>
        checked((int)(coordinate.RawValue / ((long)MapTile.WidthInPixels * Fixed64.OneRaw)));
}

/// <summary>
/// Contains the ownership data needed to classify one static structure obstacle.
/// </summary>
/// <param name="OwnerId">The structure owner's identifier.</param>
internal readonly record struct StructureObstacle(int OwnerId);
