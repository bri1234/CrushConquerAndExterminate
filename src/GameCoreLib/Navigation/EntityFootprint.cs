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
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Production;

namespace GameCoreLib.Navigation;

/// <summary>
/// Answers which map tiles one entity occupies and whether two entities touch.
/// </summary>
public static class EntityFootprint
{
    /// <summary>
    /// Determines whether two entities stand on touching tiles.
    /// </summary>
    /// <param name="entity">The acting entity.</param>
    /// <param name="other">The entity it reaches for.</param>
    /// <returns><see langword="true"/> when the two footprints touch or overlap.</returns>
    public static bool AreAdjacent(GameEntity entity, GameEntity other)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(other);
        if (!TryGetTileBounds(entity, out Rectangle bounds) ||
            !TryGetTileBounds(other, out Rectangle otherBounds))
        {
            return false;
        }

        bounds.Inflate(1, 1);
        return bounds.Intersects(otherBounds);
    }

    /// <summary>
    /// Gets the tiles one entity occupies.
    /// </summary>
    /// <param name="entity">The entity to measure.</param>
    /// <param name="bounds">Receives the occupied tile rectangle.</param>
    /// <returns><see langword="true"/> when the entity has a known footprint.</returns>
    public static bool TryGetTileBounds(GameEntity entity, out Rectangle bounds)
    {
        ArgumentNullException.ThrowIfNull(entity);
        switch (entity)
        {
            case MobileEntity unit when
                UnitDefinitionCatalog.TryGet(unit.DefinitionId, out UnitDefinition? definition):
                bounds = UnitNavigationGrid.GetFootprintBounds(
                    UnitNavigationGrid.GetCell(unit.Position),
                    definition.NavigationSizeInTiles);
                return true;

            case StructureEntity structure when
                BuildingDefinitionCatalog.TryGet(
                    structure.DefinitionId,
                    out BuildingDefinition? definition):
                Point anchor = UnitNavigationGrid.GetContainingCell(structure.Position);
                bounds = definition.Footprint.GetTileBounds(anchor.X, anchor.Y);
                return true;

            default:
                bounds = Rectangle.Empty;
                return false;
        }
    }
}
