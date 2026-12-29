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

namespace GameCoreLib.Combat;

/// <summary>
/// Answers range questions in map tiles for callers that think in tiles.
/// </summary>
public static class CombatRange
{
    /// <summary>
    /// Gets the weapon range of one entity definition in map tiles, rounded down.
    /// </summary>
    /// <param name="definitionId">The stable entity-definition identifier.</param>
    /// <returns>Zero when the definition cannot attack; otherwise its range in tiles.</returns>
    public static int GetRangeInTiles(int definitionId) =>
        CombatDefinitionCatalog.TryGet(definitionId, out CombatDefinition? definition)
            ? GetRangeInTiles(definition)
            : 0;

    /// <summary>
    /// Gets the weapon range one entity actually threatens, in map tiles.
    /// </summary>
    /// <param name="entity">The entity to inspect.</param>
    /// <returns>Zero when the entity cannot attack; otherwise its range in tiles.</returns>
    /// <remarks>
    /// A modular vehicle carries its range in its mounted assembly, so the bare definition
    /// would report every prototype as harmless.
    /// </remarks>
    public static int GetRangeInTiles(GameEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return CombatLoadoutResolver.TryResolve(entity, out CombatDefinition? definition)
            ? GetRangeInTiles(definition)
            : 0;
    }

    /// <summary>
    /// Gets the weapon range of one resolved combat definition, in map tiles.
    /// </summary>
    /// <param name="definition">The effective combat values.</param>
    /// <returns>Zero when the definition cannot attack; otherwise its range in tiles.</returns>
    private static int GetRangeInTiles(CombatDefinition definition) =>
        definition.IsArmed && definition.HasUsableRange
            ? definition.MaximumRangeInPixels / CombatDefinition.PixelsPerTile
            : 0;
}
