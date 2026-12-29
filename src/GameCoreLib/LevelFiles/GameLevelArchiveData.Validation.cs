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
using GameCoreLib.Enums;

namespace GameCoreLib.LevelFiles;

/// <summary>
/// Maps and validates CCE archive data.
/// </summary>
internal static partial class GameLevelArchiveData
{
    /// <summary>Validates all cross-entity archive references.</summary>
    internal static void ValidateEntityTargets(IEnumerable<GameEntity> entities, ISet<Guid> entityIds) =>
        EntityArchiveReferenceValidator.ValidateEntityTargets(entities, entityIds);

    /// <summary>
    /// Ensures that a terrain attribute is one of the values defined by the runtime enum.
    /// </summary>
    /// <param name="terrainAttribute">The terrain attribute to validate.</param>
    private static void ValidateTerrainAttribute(TerrainAttribute terrainAttribute)
    {
        if (!Enum.IsDefined(terrainAttribute))
        {
            throw new InvalidDataException(
                $"Unknown terrain attribute value {(int)terrainAttribute}.");
        }
    }

    /// <summary>
    /// Ensures that a tile identifier addresses an existing tile in the associated tileset.
    /// </summary>
    /// <param name="tileId">The zero-based tile identifier to validate.</param>
    /// <param name="tilesetTileCount">The number of tiles in the associated tileset.</param>
    /// <param name="layer">The logical layer name used in validation errors.</param>
    private static void ValidateTileId(int tileId, int tilesetTileCount, string layer)
    {
        if ((uint)tileId >= (uint)tilesetTileCount)
        {
            throw new InvalidDataException(
                $"The {layer} tile identifier {tileId} is outside the tileset range " +
                $"0 through {tilesetTileCount - 1}.");
        }
    }
}
