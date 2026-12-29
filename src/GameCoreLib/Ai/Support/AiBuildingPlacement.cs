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
using GameCoreLib.Map;

namespace GameCoreLib.Ai.Support;

/// <summary>
/// Finds the map position a computer player puts a new building on.
/// </summary>
/// <remarks>
/// The search asks the simulation itself whether a position works, so terrain, occupied tiles, the
/// distance an oil source keeps clear, and the construction range around the own base are all
/// answered by the same rules a human placement obeys. Rings around the producer are searched from
/// the inside out, which keeps a base compact and, more importantly, keeps every later building
/// inside the construction range the first ones opened up.
/// </remarks>
public static class AiBuildingPlacement
{
    /// <summary>The largest distance from the producer a candidate position may have.</summary>
    /// <remarks>
    /// Beyond the construction range no position can be valid anyway, and the two extra rings only
    /// cover the case that the producer's own footprint reaches far past its anchor tile.
    /// </remarks>
    private const int MaximumSearchRadiusInTiles = BuildingSystem.MaximumPlacementDistanceInTiles + 2;

    /// <summary>
    /// Finds the closest free position a building may be constructed on.
    /// </summary>
    /// <remarks>
    /// Candidates are visited in rings around the origin, so the first legal one is also the
    /// closest. A candidate whose area is still unexplored is skipped rather than used: the
    /// placement rules cannot be evaluated there without revealing what the fog hides.
    /// </remarks>
    /// <param name="spatial">The fog-of-war-safe spatial queries of the current decision.</param>
    /// <param name="buildingDefinitionId">The building definition to place.</param>
    /// <param name="origin">The world position to search around, normally the producer.</param>
    /// <param name="allowOwnUnits">Whether the player's mobile units may be moved away first.</param>
    /// <param name="isAccepted">Rejects legal positions the caller keeps free, or null to accept every one.</param>
    /// <returns>The placement position, or <see langword="null"/> when the base has no room.</returns>
    public static FixedVector2? FindFreePosition(
        AiSpatialQueries spatial,
        int buildingDefinitionId,
        FixedVector2 origin,
        bool allowOwnUnits = false,
        Func<FixedVector2, bool>? isAccepted = null)
    {
        ArgumentNullException.ThrowIfNull(spatial);
        Point originCell = AiGeometry.GetCell(origin);
        for (int radius = 1; radius <= MaximumSearchRadiusInTiles; radius++)
        {
            foreach (Point cell in GetRingCells(originCell, radius))
            {
                FixedVector2 position = FixedVector2.FromPixels(
                    cell.X * MapTile.WidthInPixels,
                    cell.Y * MapTile.HeightInPixels);
                AiBuildingPlacementStatus status = allowOwnUnits
                    ? spatial.EvaluateBuildingPlacementAfterMovingOwnUnits(buildingDefinitionId, position)
                    : spatial.EvaluateBuildingPlacement(buildingDefinitionId, position);
                if (status == AiBuildingPlacementStatus.CanPlace && isAccepted?.Invoke(position) != false)
                {
                    return position;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Finds the closest free position a building may be constructed on.
    /// </summary>
    /// <param name="map">The live gameplay map, which is only read.</param>
    /// <param name="buildingDefinitionId">The building definition to place.</param>
    /// <param name="ownerId">The player whose structures provide the construction range.</param>
    /// <param name="origin">The world position to search around, normally the producer.</param>
    /// <returns>The placement position, or <see langword="null"/> when the base has no room.</returns>
    internal static FixedVector2? FindFreePosition(
        GameMap map,
        int buildingDefinitionId,
        int ownerId,
        FixedVector2 origin)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentOutOfRangeException.ThrowIfNegative(ownerId);
        var buildingSystem = new BuildingSystem(map);
        Point originCell = AiGeometry.GetCell(origin);
        for (int radius = 1; radius <= MaximumSearchRadiusInTiles; radius++)
        {
            foreach (Point cell in GetRingCells(originCell, radius))
            {
                if ((uint)cell.X >= (uint)map.WidthInTiles ||
                    (uint)cell.Y >= (uint)map.HeightInTiles)
                {
                    continue;
                }

                FixedVector2 position = FixedVector2.FromPixels(
                    cell.X * MapTile.WidthInPixels,
                    cell.Y * MapTile.HeightInPixels);
                if (buildingSystem.CanPlace(buildingDefinitionId, position, ownerId))
                {
                    return position;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Enumerates the cells exactly one ring away from a center cell.
    /// </summary>
    /// <param name="center">The center cell of the search.</param>
    /// <param name="radius">The positive ring distance in map tiles.</param>
    /// <returns>The ring cells from top to bottom and left to right.</returns>
    /// <remarks>
    /// The fixed order is what makes two computer players in the same situation place a building
    /// on the same tile, which a lockstep match depends on.
    /// </remarks>
    private static IEnumerable<Point> GetRingCells(Point center, int radius)
    {
        for (int row = center.Y - radius; row <= center.Y + radius; row++)
        {
            bool isEdgeRow = row == center.Y - radius || row == center.Y + radius;
            int columnStep = isEdgeRow ? 1 : radius + radius;
            for (int column = center.X - radius; column <= center.X + radius; column += columnStep)
            {
                yield return new Point(column, row);
            }
        }
    }
}
