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

namespace GameCoreLib.Buildings;

/// <summary>
/// Creates the runtime structure subtype described by a building definition.
/// </summary>
internal static class StructureFactory
{
    /// <summary>
    /// Creates a structure at the requested position.
    /// </summary>
    /// <param name="definition">The source building definition.</param>
    /// <param name="position">The structure position.</param>
    /// <param name="ownerId">The owning player identifier.</param>
    /// <returns>The new structure.</returns>
    internal static StructureEntity Create(
        BuildingDefinition definition,
        FixedVector2 position,
        int ownerId)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return definition.Family switch
        {
            BuildingFamily.Normal => new Building(
                position,
                definition.MaximumHitPoints,
                ownerId,
                definition.Id,
                definition.SpriteId),
            BuildingFamily.Tower => new Tower(
                position,
                definition.MaximumHitPoints,
                ownerId,
                definition.Id,
                definition.SpriteId,
                (TowerKind)(definition.Id - 103)),
            BuildingFamily.Wall or BuildingFamily.Barrier => new Fence(
                position,
                definition.MaximumHitPoints,
                ownerId,
                definition.Id,
                definition.SpriteId,
                (FenceKind)(definition.Id - 115)),
            _ => throw new InvalidOperationException(
                $"Building definition {definition.Id} has unsupported family {definition.Family}."),
        };
    }
}
