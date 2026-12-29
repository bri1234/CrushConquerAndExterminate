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
using GameCoreLib.Production;

namespace GameCoreLib.Navigation;

/// <summary>Provides terrain-group masks used by mobile units.</summary>
internal static class TerrainMovementCatalog
{
    private static readonly IReadOnlyDictionary<TerrainAttribute, int> Masks =
        new Dictionary<TerrainAttribute, int>
        {
            [TerrainAttribute.NoBuild] = 1,
            [TerrainAttribute.Trees] = 4,
            [TerrainAttribute.InfantryOnly] = 4,
            [TerrainAttribute.Road] = 1,
            [TerrainAttribute.Swamp] = 1,
            [TerrainAttribute.ShallowWater] = 1,
            [TerrainAttribute.MediumWater] = 6,
            [TerrainAttribute.DeepWater] = 2,
            [TerrainAttribute.DownhillSouth] = 1,
            [TerrainAttribute.DownhillNorth] = 1,
            [TerrainAttribute.DownhillWest] = 1,
            [TerrainAttribute.DownhillEast] = 1,
            [TerrainAttribute.DownhillNorthWest] = 1,
            [TerrainAttribute.DownhillNorthEast] = 1,
            [TerrainAttribute.DownhillSouthWest] = 1,
            [TerrainAttribute.DownhillSouthEast] = 1,
            [TerrainAttribute.DownhillRoadSouth] = 1,
            [TerrainAttribute.DownhillRoadNorth] = 1,
            [TerrainAttribute.DownhillRoadWest] = 1,
            [TerrainAttribute.DownhillRoadEast] = 1,
            [TerrainAttribute.DownhillRoadNorthWest] = 1,
            [TerrainAttribute.DownhillRoadNorthEast] = 1,
            [TerrainAttribute.DownhillRoadSouthWest] = 1,
            [TerrainAttribute.DownhillRoadSouthEast] = 1,
            [TerrainAttribute.Underground] = 4,
        };

    /// <summary>
    /// Gets whether a movement definition may traverse one terrain attribute.
    /// </summary>
    /// <param name="definition">The moving unit definition.</param>
    /// <param name="terrain">The destination terrain.</param>
    /// <returns>Whether the terrain masks overlap.</returns>
    internal static bool IsPassable(UnitDefinition definition, TerrainAttribute terrain)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return definition.MovementType == UnitMovementType.Air ||
            IsPassable(definition.MovementMask, terrain);
    }

    /// <summary>
    /// Gets whether one terrain-group mask may traverse one terrain attribute.
    /// </summary>
    /// <param name="movementMask">The terrain-group mask.</param>
    /// <param name="terrain">The destination terrain.</param>
    /// <returns>Whether the terrain masks overlap.</returns>
    internal static bool IsPassable(int movementMask, TerrainAttribute terrain)
    {
        int terrainMask = terrain == TerrainAttribute.Open
            ? 7
            : Masks.GetValueOrDefault(terrain);
        return (movementMask & terrainMask) != 0;
    }
}
