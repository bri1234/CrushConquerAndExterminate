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

using GameApp.GameScreen;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using Microsoft.Xna.Framework;

namespace GameApp.BuildingInteraction;

/// <summary>
/// Resolves an owned operational building below the recycle pointer.
/// </summary>
internal static class BuildingRecycleTargetResolver
{
    /// <summary>
    /// Finds the topmost recyclable structure at one world position.
    /// </summary>
    /// <param name="map">The current deterministic game map.</param>
    /// <param name="ownerId">The player that must own the structure.</param>
    /// <param name="worldPosition">The pointer position in world pixels.</param>
    /// <returns>The recyclable structure, or <see langword="null"/>.</returns>
    internal static StructureEntity? Resolve(
        GameMap map,
        int ownerId,
        Point worldPosition)
    {
        ArgumentNullException.ThrowIfNull(map);
        StructureEntity? structure = map.Entities
            .OfType<StructureEntity>()
            .OrderBy(candidate => candidate.Position.Y)
            .ThenBy(candidate => candidate.Id)
            .LastOrDefault(candidate =>
                EntitySelectionHitTester.GetPointerBounds(candidate).Contains(worldPosition));
        return structure is not null &&
            new BuildingSystem(map).CanRecycleStructure(structure.Id, ownerId)
                ? structure
                : null;
    }
}
