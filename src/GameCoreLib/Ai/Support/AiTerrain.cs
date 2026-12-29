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

using GameCoreLib.Enums;
using GameCoreLib.Navigation;
using GameCoreLib.Production;

namespace GameCoreLib.Ai.Support;

/// <summary>
/// Answers the terrain rule a computer player needs to build its own passability bitmap.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="AiSpatialQueries.IsTerrainPassable"/> answers the same question for a concrete unit
/// definition <em>and its footprint</em>, which is the right shape when placing a unit and the
/// wrong one when filling a grid: a bitmap per movement class would otherwise need a stand-in unit
/// definition and pay footprint cost for every tile.
/// </para>
/// <para>
/// The public terrain flags cannot substitute. <c>IsNoGo</c>, <c>IsImpassable</c> and
/// <c>IsNoBuild</c> do not separate infantry-only ground, trees, and the three water depths per
/// movement class, and those distinctions are exactly what a movement mask expresses.
/// </para>
/// </remarks>
public static class AiTerrain
{
    /// <summary>
    /// Determines whether one movement mask may traverse one terrain attribute.
    /// </summary>
    /// <param name="movementMask">The terrain-group mask of a unit definition.</param>
    /// <param name="terrain">The terrain attribute of one tile.</param>
    /// <returns>Whether the mask permits traversal.</returns>
    public static bool IsPassable(int movementMask, TerrainAttribute terrain) =>
        TerrainMovementCatalog.IsPassable(movementMask, terrain);

    /// <summary>
    /// Determines whether one unit definition may traverse one terrain attribute.
    /// </summary>
    /// <remarks>
    /// Aircraft cross every terrain, which this overload accounts for and the mask overload
    /// cannot, because the exemption is a property of the movement type rather than of the mask.
    /// </remarks>
    /// <param name="definition">The moving unit definition.</param>
    /// <param name="terrain">The terrain attribute of one tile.</param>
    /// <returns>Whether the definition permits traversal.</returns>
    public static bool IsPassable(UnitDefinition definition, TerrainAttribute terrain) =>
        TerrainMovementCatalog.IsPassable(definition, terrain);
}
