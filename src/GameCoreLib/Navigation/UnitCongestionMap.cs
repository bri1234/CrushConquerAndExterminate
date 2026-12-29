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
using GameCoreLib.Production;

namespace GameCoreLib.Navigation;

/// <summary>
/// Derives deterministic local navigation costs from current occupancy and route demand.
/// </summary>
internal static class UnitCongestionMap
{
    private const int OccupiedCellCost = 40;
    private const int RouteDemandCost = 12;
    private const int NearbyUnitCost = 4;
    private const int RouteLookAhead = 4;

    /// <summary>
    /// Creates congestion costs for other units on the moving unit's collision layer.
    /// </summary>
    /// <remarks>
    /// Two units that share tiles do not exclude each other, so an occupied tile only costs
    /// its share of the tile instead of the full detour incentive.
    /// </remarks>
    /// <param name="movingUnit">The moving unit excluded from its own congestion map.</param>
    /// <param name="units">All current living units.</param>
    /// <returns>Positive additional costs indexed by navigation cell.</returns>
    internal static IReadOnlyDictionary<Point, int> Create(
        MobileEntity movingUnit,
        IEnumerable<MobileEntity> units)
    {
        ArgumentNullException.ThrowIfNull(movingUnit);
        ArgumentNullException.ThrowIfNull(units);
        UnitDefinition movingDefinition = UnitDefinitionCatalog.Get(movingUnit.DefinitionId);
        bool movingSharesTiles = movingDefinition.FootprintKind == UnitFootprintKind.SubCell;
        var costs = new Dictionary<Point, int>();
        if (!UnitOccupancyLayerResolver.OccupiesGround(movingUnit, movingDefinition))
        {
            // A cruising aircraft is never congested because nothing can block it.
            return costs;
        }

        foreach (MobileEntity unit in units)
        {
            if (unit == movingUnit ||
                !UnitDefinitionCatalog.TryGet(unit.DefinitionId, out UnitDefinition? definition) ||
                !UnitOccupancyLayerResolver.OccupiesGround(unit, definition))
            {
                continue;
            }

            Point position = UnitNavigationGrid.GetCell(unit.Position);
            int occupiedCost = movingSharesTiles &&
                definition.FootprintKind == UnitFootprintKind.SubCell
                ? OccupiedCellCost / UnitSubCell.SlotCount
                : OccupiedCellCost;
            AddFootprint(costs, position, definition.NavigationSizeInTiles, occupiedCost);
            foreach (Point offset in NavigationCostModel.NeighborOffsets)
            {
                AddCost(costs, new Point(position.X + offset.X, position.Y + offset.Y), NearbyUnitCost);
            }

            if (movingUnit.MovementGroupId != 0 &&
                movingUnit.MovementGroupId == unit.MovementGroupId)
            {
                continue;
            }

            foreach (FixedVector2 waypoint in unit.NavigationPath.Take(RouteLookAhead))
            {
                AddFootprint(
                    costs,
                    UnitNavigationGrid.GetCell(waypoint),
                    definition.NavigationSizeInTiles,
                    RouteDemandCost);
            }
        }

        return costs;
    }

    /// <summary>
    /// Sums congestion cost over one complete prospective unit footprint.
    /// </summary>
    /// <param name="anchor">The prospective unit anchor.</param>
    /// <param name="definition">The unit definition.</param>
    /// <param name="costs">The current congestion costs.</param>
    /// <returns>The non-negative summed footprint cost.</returns>
    internal static int GetFootprintCost(
        Point anchor,
        UnitDefinition definition,
        IReadOnlyDictionary<Point, int> costs)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(costs);
        Rectangle footprint = UnitNavigationGrid.GetFootprintBounds(
            anchor,
            definition.NavigationSizeInTiles);
        int result = 0;
        for (int row = footprint.Top; row < footprint.Bottom; row++)
        {
            for (int column = footprint.Left; column < footprint.Right; column++)
            {
                if (costs.TryGetValue(new Point(column, row), out int cost))
                {
                    result = checked(result + cost);
                }
            }
        }

        return result;
    }

    /// <summary>
    /// Adds one weighted square footprint to a congestion map.
    /// </summary>
    /// <param name="costs">The mutable cost map.</param>
    /// <param name="anchor">The footprint anchor.</param>
    /// <param name="sizeInTiles">The square footprint size.</param>
    /// <param name="cost">The positive cost to add per cell.</param>
    private static void AddFootprint(
        IDictionary<Point, int> costs,
        Point anchor,
        int sizeInTiles,
        int cost)
    {
        Rectangle footprint = UnitNavigationGrid.GetFootprintBounds(anchor, sizeInTiles);
        for (int row = footprint.Top; row < footprint.Bottom; row++)
        {
            for (int column = footprint.Left; column < footprint.Right; column++)
            {
                AddCost(costs, new Point(column, row), cost);
            }
        }
    }

    /// <summary>
    /// Adds one positive cost to a navigation cell.
    /// </summary>
    /// <param name="costs">The mutable cost map.</param>
    /// <param name="cell">The navigation cell.</param>
    /// <param name="cost">The positive cost to add.</param>
    private static void AddCost(IDictionary<Point, int> costs, Point cell, int cost)
    {
        costs.TryGetValue(cell, out int existing);
        costs[cell] = checked(existing + cost);
    }
}
