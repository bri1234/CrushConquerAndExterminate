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
using GameCoreLib.Production;

namespace GameCoreLib.Navigation;

/// <summary>
/// Finds the landing cell an aircraft uses for one requested destination.
/// </summary>
/// <remarks>
/// Aircraft fly across every terrain but touch down only where a ground vehicle could
/// stand. A destination that forbids landing is therefore replaced by the closest cell
/// that permits it.
/// </remarks>
internal static class AircraftLandingSiteResolver
{
    /// <summary>The largest distance in cells searched around a requested destination.</summary>
    internal const int MaximumSearchRadiusInTiles = 16;

    /// <summary>
    /// Resolves the landing cell closest to one requested destination.
    /// </summary>
    /// <param name="map">The map supplying terrain, structures, and units.</param>
    /// <param name="definition">The landing aircraft's definition.</param>
    /// <param name="requestedCell">The requested destination cell.</param>
    /// <param name="landingAircraftId">The aircraft that is allowed to occupy the result.</param>
    /// <returns>The landing cell, or <see langword="null"/> when no cell permits landing.</returns>
    internal static Point? Resolve(
        GameMap map,
        UnitDefinition definition,
        Point requestedCell,
        Guid landingAircraftId)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(definition);
        var navigationMap = new UnitNavigationMap(map);
        IReadOnlySet<Point> occupiedCells = CreateGroundOccupancy(map, landingAircraftId);
        foreach (Point candidate in NavigationCandidateCells.CreateSequence(
                     map,
                     requestedCell,
                     MaximumSearchRadiusInTiles))
        {
            if (navigationMap.IsLandingCellAvailable(definition, candidate, occupiedCells))
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>
    /// Resolves the world position an aircraft lands on for one requested destination.
    /// </summary>
    /// <param name="map">The map supplying terrain, structures, and units.</param>
    /// <param name="definition">The landing aircraft's definition.</param>
    /// <param name="requestedDestination">The requested world destination.</param>
    /// <param name="landingAircraftId">The aircraft that is allowed to occupy the result.</param>
    /// <returns>
    /// The landing position, or the requested destination when no reachable cell permits landing.
    /// </returns>
    internal static FixedVector2 ResolveDestination(
        GameMap map,
        UnitDefinition definition,
        FixedVector2 requestedDestination,
        Guid landingAircraftId)
    {
        Point? landingCell = Resolve(
            map,
            definition,
            UnitNavigationGrid.GetCell(requestedDestination),
            landingAircraftId);
        return landingCell is Point cell
            ? UnitNavigationGrid.GetWorldPosition(cell)
            : requestedDestination;
    }

    /// <summary>
    /// Collects the cells occupied by units resting on the ground.
    /// </summary>
    /// <param name="map">The map containing all mobile entities.</param>
    /// <param name="landingAircraftId">The aircraft excluded from the result.</param>
    /// <returns>The blocked ground cells.</returns>
    private static IReadOnlySet<Point> CreateGroundOccupancy(GameMap map, Guid landingAircraftId)
    {
        var cells = new HashSet<Point>();
        foreach (MobileEntity unit in map.Entities.OfType<MobileEntity>())
        {
            if (unit.Id == landingAircraftId ||
                unit.HitPoints <= 0 ||
                unit.IsLoaded ||
                !UnitDefinitionCatalog.TryGet(unit.DefinitionId, out UnitDefinition? definition) ||
                !UnitOccupancyLayerResolver.OccupiesGround(unit, definition))
            {
                continue;
            }

            Rectangle footprint = UnitNavigationGrid.GetFootprintBounds(
                UnitNavigationGrid.GetCell(unit.Position),
                definition.NavigationSizeInTiles);
            for (int row = footprint.Top; row < footprint.Bottom; row++)
            {
                for (int column = footprint.Left; column < footprint.Right; column++)
                {
                    cells.Add(new Point(column, row));
                }
            }
        }

        return cells;
    }
}
