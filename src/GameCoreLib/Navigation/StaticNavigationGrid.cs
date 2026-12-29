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


using GameCoreLib.Map;
using GameCoreLib.Production;

namespace GameCoreLib.Navigation;

/// <summary>
/// Classifies every anchor cell of one movement class by terrain, map bounds, and structures.
/// </summary>
/// <remarks>
/// <para>
/// The classification ignores mobile units and the moving player, so it can be shared by every
/// unit of the same movement type, terrain mask, and size until the structures change. Cells are
/// classified on first use and then remembered.
/// </para>
/// <para>
/// Two concurrent readers may classify the same cell at the same time. Both write the same value,
/// so the race is harmless.
/// </para>
/// </remarks>
internal sealed class StaticNavigationGrid
{
    private readonly GameMap _map;
    private readonly NavigationObstacleSnapshot _obstacles;
    private readonly StaticAnchorState[] _states;
    private int[]? _components;

    /// <summary>
    /// Creates an empty grid for one movement class.
    /// </summary>
    /// <param name="map">The map supplying terrain and size.</param>
    /// <param name="obstacles">The structure obstacles the grid is derived from.</param>
    /// <param name="key">The movement class.</param>
    internal StaticNavigationGrid(
        GameMap map,
        NavigationObstacleSnapshot obstacles,
        StaticNavigationKey key)
    {
        _map = map;
        _obstacles = obstacles;
        Key = key;
        _states = new StaticAnchorState[checked(map.WidthInTiles * map.HeightInTiles)];
    }

    /// <summary>Gets the movement class this grid classifies anchors for.</summary>
    internal StaticNavigationKey Key
    {
        get;
    }

    /// <summary>
    /// Gets the static classification of one anchor cell.
    /// </summary>
    /// <param name="anchor">The anchor cell, which may lie outside the map.</param>
    /// <returns>The classification of the unit footprint around the anchor.</returns>
    internal StaticAnchorState GetState(Point anchor)
    {
        if ((uint)anchor.X >= (uint)_map.WidthInTiles || (uint)anchor.Y >= (uint)_map.HeightInTiles)
        {
            // Every footprint contains its anchor, so it leaves the map with it.
            return StaticAnchorState.Blocked;
        }

        int index = GetIndex(anchor);
        StaticAnchorState state = _states[index];
        if (state == StaticAnchorState.Unknown)
        {
            state = Classify(anchor);
            _states[index] = state;
        }

        return state;
    }

    /// <summary>
    /// Gets whether a unit of this movement class can travel between two cells without mobile obstacles.
    /// </summary>
    /// <remarks>
    /// This answers the same question as a static path search that must end exactly on the target:
    /// a step enters a free anchor, and a diagonal step also needs both side anchors free. The
    /// relation is symmetric, so the free anchors fall apart into connected components. A start
    /// that is not free itself, such as a unit parked on a dock, reaches the components of the
    /// free neighbours it can step onto.
    /// </remarks>
    /// <param name="start">The current anchor cell inside the map.</param>
    /// <param name="target">The requested anchor cell.</param>
    /// <returns>Whether a path from the start ends on the target.</returns>
    internal bool IsReachable(Point start, Point target)
    {
        if (start == target)
        {
            return true;
        }

        if (GetState(target) != StaticAnchorState.Free)
        {
            return false;
        }

        int[] components = GetComponents();
        int targetComponent = components[GetIndex(target)];
        if (GetState(start) == StaticAnchorState.Free)
        {
            return components[GetIndex(start)] == targetComponent;
        }

        foreach (Point offset in NavigationCostModel.NeighborOffsets)
        {
            Point next = new(start.X + offset.X, start.Y + offset.Y);
            if (CanStep(start, next) && components[GetIndex(next)] == targetComponent)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Gets whether one adjacent step enters a free anchor without cutting a blocked corner.
    /// </summary>
    /// <param name="from">The current anchor cell.</param>
    /// <param name="to">The adjacent anchor cell.</param>
    /// <returns>Whether the static step is allowed.</returns>
    private bool CanStep(Point from, Point to)
    {
        if (GetState(to) != StaticAnchorState.Free)
        {
            return false;
        }

        return from.X == to.X ||
            from.Y == to.Y ||
            (GetState(new Point(to.X, from.Y)) == StaticAnchorState.Free &&
             GetState(new Point(from.X, to.Y)) == StaticAnchorState.Free);
    }

    /// <summary>
    /// Gets the connected component of every free anchor, labelling them on first use.
    /// </summary>
    /// <returns>The component number of every cell, or zero for a cell that is not free.</returns>
    private int[] GetComponents()
    {
        int[]? components = Volatile.Read(ref _components);
        if (components is not null)
        {
            return components;
        }

        lock (_states)
        {
            components = _components ?? LabelComponents();
            Volatile.Write(ref _components, components);
            return components;
        }
    }

    /// <summary>
    /// Labels the connected components of all free anchors with a breadth-first flood fill.
    /// </summary>
    /// <returns>The component number of every cell, or zero for a cell that is not free.</returns>
    private int[] LabelComponents()
    {
        var components = new int[_states.Length];
        var pending = new Queue<Point>();
        int nextComponent = 0;
        for (int row = 0; row < _map.HeightInTiles; row++)
        {
            for (int column = 0; column < _map.WidthInTiles; column++)
            {
                Point seed = new(column, row);
                if (components[GetIndex(seed)] != 0 || GetState(seed) != StaticAnchorState.Free)
                {
                    continue;
                }

                nextComponent++;
                components[GetIndex(seed)] = nextComponent;
                pending.Enqueue(seed);
                while (pending.TryDequeue(out Point current))
                {
                    foreach (Point offset in NavigationCostModel.NeighborOffsets)
                    {
                        Point next = new(current.X + offset.X, current.Y + offset.Y);
                        if (!CanStep(current, next) || components[GetIndex(next)] != 0)
                        {
                            continue;
                        }

                        components[GetIndex(next)] = nextComponent;
                        pending.Enqueue(next);
                    }
                }
            }
        }

        return components;
    }

    /// <summary>
    /// Classifies the footprint around one anchor inside the map.
    /// </summary>
    /// <param name="anchor">The anchor cell inside the map.</param>
    /// <returns>The static classification.</returns>
    private StaticAnchorState Classify(Point anchor)
    {
        Rectangle footprint = UnitNavigationGrid.GetFootprintBounds(anchor, Key.SizeInTiles);
        if (!UnitNavigationGrid.IsInsideMap(_map, footprint))
        {
            return StaticAnchorState.Blocked;
        }

        if (Key.IsAirborne)
        {
            return StaticAnchorState.Free;
        }

        bool hasStructure = false;
        for (int row = footprint.Top; row < footprint.Bottom; row++)
        {
            for (int column = footprint.Left; column < footprint.Right; column++)
            {
                if (!TerrainMovementCatalog.IsPassable(Key.MovementMask, _map.Tiles[column, row].Terrain))
                {
                    return StaticAnchorState.Blocked;
                }

                hasStructure |= _obstacles.HasStructure(column, row);
            }
        }

        return hasStructure ? StaticAnchorState.Structure : StaticAnchorState.Free;
    }

    /// <summary>
    /// Gets the row-major index of one cell inside the map.
    /// </summary>
    /// <param name="cell">The cell inside the map.</param>
    /// <returns>The flat array index.</returns>
    private int GetIndex(Point cell) => cell.Y * _map.WidthInTiles + cell.X;
}

/// <summary>
/// Classifies the footprint around one anchor cell without mobile units.
/// </summary>
internal enum StaticAnchorState : byte
{
    /// <summary>The anchor has not been classified yet.</summary>
    Unknown,

    /// <summary>The footprint lies inside the map on passable terrain without structures.</summary>
    Free,

    /// <summary>The footprint lies on passable terrain but touches at least one structure.</summary>
    Structure,

    /// <summary>The footprint leaves the map or touches impassable terrain.</summary>
    Blocked,
}

/// <summary>
/// Identifies the units that share one static passability grid.
/// </summary>
/// <param name="IsAirborne">Whether the units fly and ignore terrain and structures.</param>
/// <param name="MovementMask">The terrain mask of ground units, or zero for aircraft.</param>
/// <param name="SizeInTiles">The edge length of the navigation footprint.</param>
internal readonly record struct StaticNavigationKey(bool IsAirborne, int MovementMask, int SizeInTiles)
{
    /// <summary>
    /// Gets the movement class of one unit definition.
    /// </summary>
    /// <param name="definition">The unit definition.</param>
    /// <returns>The key of its static passability grid.</returns>
    internal static StaticNavigationKey From(UnitDefinition definition)
    {
        bool isAirborne = definition.MovementType == UnitMovementType.Air;
        return new StaticNavigationKey(
            isAirborne,
            isAirborne ? 0 : definition.MovementMask,
            definition.NavigationSizeInTiles);
    }
}
