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
using Microsoft.Xna.Framework;

namespace GameApp.GameScreen;

/// <summary>
/// Finds units, structures, and oil patches that can serve as action targets.
/// </summary>
internal static class EntityActionTargetHitTester
{
    /// <summary>
    /// Finds the topmost action-target candidate at one world position.
    /// </summary>
    /// <param name="entities">The map entities to inspect.</param>
    /// <param name="worldPosition">The pointer position in world pixels.</param>
    /// <returns>The topmost candidate, or <see langword="null"/>.</returns>
    internal static GameEntity? FindTopmost(
        IReadOnlyList<GameEntity> entities,
        Point worldPosition)
    {
        ArgumentNullException.ThrowIfNull(entities);

        GameEntity? topmost = null;
        foreach (GameEntity entity in entities)
        {
            if (entity is not (MobileEntity or StructureEntity or OilPatch { IsOccupied: false }) ||
                !EntitySelectionHitTester.GetPointerBounds(entity).Contains(worldPosition))
            {
                continue;
            }

            if (topmost is null || CompareDrawOrder(entity, topmost) >= 0)
            {
                topmost = entity;
            }
        }

        return topmost;
    }

    /// <summary>
    /// Compares action-target layers, vertical positions, and identifiers in drawing order.
    /// </summary>
    private static int CompareDrawOrder(GameEntity first, GameEntity second) =>
        (GetLayer(first), first.Position.Y, first.Id).CompareTo(
            (GetLayer(second), second.Position.Y, second.Id));

    /// <summary>
    /// Gets the pointer-hit layer used to keep oil below ordinary entities and aircraft above them.
    /// </summary>
    /// <param name="entity">The candidate entity.</param>
    /// <returns>The ordered pointer-hit layer.</returns>
    private static int GetLayer(GameEntity entity) => entity switch
    {
        OilPatch => 0,
        Aircraft => 2,
        _ => 1,
    };
}
