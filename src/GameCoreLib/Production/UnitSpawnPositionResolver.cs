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

using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Navigation;

namespace GameCoreLib.Production;

/// <summary>
/// Finds deterministic free unit spawn positions near a source tile rectangle.
/// </summary>
internal sealed class UnitSpawnPositionResolver
{
    private readonly GameMap _map;

    /// <summary>
    /// Creates a resolver for one current map state.
    /// </summary>
    /// <param name="map">The map containing terrain and occupied entities.</param>
    internal UnitSpawnPositionResolver(GameMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        _map = map;
    }

    /// <summary>
    /// Finds the nearest passable and unoccupied unit anchor around a source rectangle.
    /// </summary>
    /// <remarks>
    /// A unit that shares tiles only needs one free sub-cell, so a tile that other infantry
    /// partially occupies is a valid spawn position for it but not for a vehicle.
    /// </remarks>
    /// <param name="definition">The unit definition to place.</param>
    /// <param name="sourceBounds">The source rectangle in map tiles.</param>
    /// <param name="door">
    /// The position units leave the source through, or <see langword="null"/> when the source
    /// has none. Candidates of the same ring are tried nearest to the door first, so a unit
    /// appears at the gate rather than at whichever corner the scan reaches first.
    /// </param>
    /// <returns>The nearest free world position, or <see langword="null"/> when none exists.</returns>
    internal FixedVector2? FindNearestFreePosition(
        UnitDefinition definition,
        Rectangle sourceBounds,
        FixedVector2? door = null)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var navigationMap = new UnitNavigationMap(_map);
        Dictionary<Point, int> occupancy = GetMobileOccupancy();
        bool needsCompleteTile = definition.FootprintKind != UnitFootprintKind.SubCell;
        HashSet<Point> occupiedCells = occupancy
            .Where(entry => needsCompleteTile || entry.Value == UnitSubCell.FullMask)
            .Select(entry => entry.Key)
            .ToHashSet();
        for (int distance = 0;
             distance <= Math.Max(_map.WidthInTiles, _map.HeightInTiles);
             distance++)
        {
            foreach (Point candidate in OrderByDoorDistance(
                         EnumerateRing(sourceBounds, distance),
                         door))
            {
                if (!navigationMap.IsCellPassable(definition, candidate, occupiedCells))
                {
                    continue;
                }

                if (needsCompleteTile)
                {
                    return UnitNavigationGrid.GetWorldPosition(candidate);
                }

                occupancy.TryGetValue(candidate, out int occupiedMask);
                return UnitSubCell.GetWorldPosition(
                    candidate,
                    UnitSubCell.SelectFreeSlot(occupiedMask));
            }
        }

        return null;
    }

    /// <summary>
    /// Enumerates one rectangular distance ring in stable row-major order.
    /// </summary>
    /// <param name="bounds">The central source rectangle.</param>
    /// <param name="distance">The non-negative distance from the rectangle.</param>
    /// <returns>In-map cells on the requested ring outside the source rectangle.</returns>
    private IEnumerable<Point> EnumerateRing(Rectangle bounds, int distance)
    {
        int left = bounds.Left - distance;
        int top = bounds.Top - distance;
        int right = bounds.Right - 1 + distance;
        int bottom = bounds.Bottom - 1 + distance;
        for (int row = Math.Max(0, top); row <= Math.Min(_map.HeightInTiles - 1, bottom); row++)
        {
            for (int column = Math.Max(0, left);
                 column <= Math.Min(_map.WidthInTiles - 1, right);
                 column++)
            {
                if ((column == left || column == right || row == top || row == bottom) &&
                    !bounds.Contains(column, row))
                {
                    yield return new Point(column, row);
                }
            }
        }
    }

    /// <summary>
    /// Determines whether one position is clear of other mobile units.
    /// </summary>
    /// <param name="definition">The unit definition to place.</param>
    /// <param name="position">The world position to test.</param>
    /// <returns>Whether the position's cell holds no mobile unit in the way.</returns>
    /// <remarks>
    /// Terrain and buildings are deliberately not consulted: this tests the doorway of a
    /// producer, which lies on the building's own tiles and is therefore never passable. Only
    /// a unit that has not walked away yet can block it.
    /// </remarks>
    internal bool IsClearOfUnits(UnitDefinition definition, FixedVector2 position)
    {
        ArgumentNullException.ThrowIfNull(definition);
        Dictionary<Point, int> occupancy = GetMobileOccupancy();
        foreach ((Point cell, int requiredMask) in
            UnitOccupancyFootprint.EnumerateTiles(definition, position))
        {
            occupancy.TryGetValue(cell, out int occupiedMask);
            if ((occupiedMask & requiredMask) != 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Orders the cells of one ring by their distance to the door.
    /// </summary>
    /// <param name="candidates">The cells of one distance ring in scan order.</param>
    /// <param name="door">The door position, or <see langword="null"/> to keep the scan order.</param>
    /// <returns>The cells to try, nearest to the door first.</returns>
    /// <remarks>
    /// The tie-break on the cell coordinates keeps the order reproducible when two cells are
    /// exactly the same distance away, which every peer of a lockstep match depends on.
    /// </remarks>
    private static IEnumerable<Point> OrderByDoorDistance(
        IEnumerable<Point> candidates,
        FixedVector2? door)
    {
        if (door is not FixedVector2 doorPosition)
        {
            return candidates;
        }

        return candidates
            .OrderBy(candidate => GetSquaredPixelDistance(candidate, doorPosition))
            .ThenBy(candidate => candidate.Y)
            .ThenBy(candidate => candidate.X);
    }

    /// <summary>
    /// Measures the squared distance between one cell centre and a position, in pixels.
    /// </summary>
    /// <param name="cell">The navigation cell to measure.</param>
    /// <param name="position">The position to measure against.</param>
    /// <returns>The non-negative squared distance.</returns>
    private static long GetSquaredPixelDistance(Point cell, FixedVector2 position)
    {
        FixedVector2 centre = UnitNavigationGrid.GetWorldPosition(cell);
        long deltaX = (centre.X - position.X).RawValue >> Fixed64.FractionalBits;
        long deltaY = (centre.Y - position.Y).RawValue >> Fixed64.FractionalBits;
        return (deltaX * deltaX) + (deltaY * deltaY);
    }

    /// <summary>
    /// Gets the sub-cells existing mobile entities occupy, indexed by navigation cell.
    /// </summary>
    /// <returns>The occupancy masks across all mobile collision layers.</returns>
    private Dictionary<Point, int> GetMobileOccupancy()
    {
        var occupancy = new Dictionary<Point, int>();
        foreach (MobileEntity unit in _map.Entities.OfType<MobileEntity>())
        {
            // A destroyed unit stays on the map until its death sequence ends. It is no longer
            // an obstacle, and counting it would block the exit of the factory that killed it.
            if (unit.IsDestroyed ||
                unit.IsLoaded ||
                !UnitDefinitionCatalog.TryGet(unit.DefinitionId, out UnitDefinition? definition))
            {
                continue;
            }

            foreach ((Point cell, int occupiedMask) in
                UnitOccupancyFootprint.EnumerateTiles(definition, unit.Position))
            {
                occupancy.TryGetValue(cell, out int existing);
                occupancy[cell] = existing | occupiedMask;
            }

            // A unit still walking out of its producer has not reached its exit cell yet, but
            // it has claimed it. Without this the next finished unit would be placed there and
            // the two would meet on the same cell.
            if (!unit.IsLeavingProducer)
            {
                continue;
            }

            foreach ((Point cell, int occupiedMask) in
                UnitOccupancyFootprint.EnumerateTiles(definition, unit.Destination))
            {
                occupancy.TryGetValue(cell, out int existing);
                occupancy[cell] = existing | occupiedMask;
            }
        }

        return occupancy;
    }
}
