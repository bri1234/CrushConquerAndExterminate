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
using GameCoreLib.Navigation;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameApp.GameScreen;

/// <summary>
/// Resolves world- and screen-space collision bounds for the debug overlay.
/// </summary>
internal static class EntityCollisionOverlayLayout
{
    /// <summary>
    /// Enumerates the world-pixel areas of one entity that actually block movement.
    /// </summary>
    /// <remarks>
    /// A building reserves a complete tile rectangle but only blocks the cells selected by its
    /// occupancy mask; the remaining cells stay walkable for vehicles and infantry. Every other
    /// entity blocks its complete footprint, so it yields exactly one area.
    /// </remarks>
    /// <param name="entity">The entity whose blocking areas are requested.</param>
    /// <returns>The blocking areas in world pixels.</returns>
    internal static IEnumerable<Rectangle> EnumerateCollisionBounds(GameEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (entity is not StructureEntity structure ||
            !BuildingDefinitionCatalog.TryGet(
                structure.DefinitionId,
                out BuildingDefinition? definition))
        {
            yield return GetWorldBounds(entity);
            yield break;
        }

        BuildingFootprint footprint = definition.Footprint;
        Point anchor = UnitNavigationGrid.GetContainingCell(structure.Position);
        Rectangle bounds = footprint.GetTileBounds(anchor.X, anchor.Y);
        for (int relativeRow = 0; relativeRow < footprint.HeightInTiles; relativeRow++)
        {
            for (int relativeColumn = 0; relativeColumn < footprint.WidthInTiles; relativeColumn++)
            {
                if (!footprint.IsOccupiedCell(relativeColumn, relativeRow))
                {
                    continue;
                }

                yield return new Rectangle(
                    checked((bounds.X + relativeColumn) * MapTile.WidthInPixels),
                    checked((bounds.Y + relativeRow) * MapTile.HeightInPixels),
                    MapTile.WidthInPixels,
                    MapTile.HeightInPixels);
            }
        }
    }

    /// <summary>
    /// Gets the runtime footprint of one entity in world pixels.
    /// </summary>
    /// <remarks>
    /// Units of collision class zero share a tile, so their bounds are the sub-cell they
    /// stand in instead of the complete tile. A building reports its complete reserved
    /// rectangle, which is the culling area rather than the blocking area; the blocking cells
    /// come from <see cref="EnumerateCollisionBounds"/>.
    /// </remarks>
    /// <param name="entity">The entity whose collision bounds are requested.</param>
    /// <returns>The entity footprint in world pixels.</returns>
    internal static Rectangle GetWorldBounds(GameEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);

        Rectangle tileBounds;
        if (entity is MobileEntity mobileEntity &&
            UnitDefinitionCatalog.TryGet(mobileEntity.DefinitionId, out UnitDefinition? unitDefinition))
        {
            if (unitDefinition.FootprintKind == UnitFootprintKind.SubCell)
            {
                // A unit of this kind blocks one quarter of its tile, so the overlay stays
                // readable when four of them stand on the same tile.
                Point subCell = UnitSubCell.GetSubCell(mobileEntity.Position);
                return new Rectangle(
                    checked(subCell.X * UnitSubCell.SizeInPixels),
                    checked(subCell.Y * UnitSubCell.SizeInPixels),
                    UnitSubCell.SizeInPixels,
                    UnitSubCell.SizeInPixels);
            }

            tileBounds = UnitNavigationGrid.GetFootprintBounds(
                UnitNavigationGrid.GetCell(mobileEntity.Position),
                unitDefinition.NavigationSizeInTiles);
        }
        else if (entity is StructureEntity structure &&
            BuildingDefinitionCatalog.TryGet(
                structure.DefinitionId,
                out BuildingDefinition? buildingDefinition))
        {
            Point anchor = UnitNavigationGrid.GetContainingCell(structure.Position);
            tileBounds = buildingDefinition.Footprint.GetTileBounds(anchor.X, anchor.Y);
        }
        else if (entity is OilPatch oilPatch)
        {
            tileBounds = oilPatch.GetFootprintBounds();
        }
        else
        {
            Point anchor = UnitNavigationGrid.GetContainingCell(entity.Position);
            tileBounds = new Rectangle(anchor.X, anchor.Y, 1, 1);
        }

        return new Rectangle(
            checked(tileBounds.X * MapTile.WidthInPixels),
            checked(tileBounds.Y * MapTile.HeightInPixels),
            checked(tileBounds.Width * MapTile.WidthInPixels),
            checked(tileBounds.Height * MapTile.HeightInPixels));
    }

    /// <summary>
    /// Converts world-space collision bounds to the current screen-space map viewport.
    /// </summary>
    /// <param name="worldBounds">The collision bounds in world pixels.</param>
    /// <param name="visibleWorldArea">The currently visible world rectangle.</param>
    /// <param name="mapViewport">The map viewport in screen pixels.</param>
    /// <param name="zoom">The positive world-to-screen zoom.</param>
    /// <returns>The corresponding screen-space rectangle.</returns>
    internal static Rectangle GetScreenBounds(
        Rectangle worldBounds,
        Rectangle visibleWorldArea,
        Rectangle mapViewport,
        float zoom)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(zoom);
        int left = mapViewport.X + Round((worldBounds.Left - visibleWorldArea.Left) * zoom);
        int top = mapViewport.Y + Round((worldBounds.Top - visibleWorldArea.Top) * zoom);
        int right = mapViewport.X + Round((worldBounds.Right - visibleWorldArea.Left) * zoom);
        int bottom = mapViewport.Y + Round((worldBounds.Bottom - visibleWorldArea.Top) * zoom);
        return new Rectangle(left, top, Math.Max(1, right - left), Math.Max(1, bottom - top));
    }

    /// <summary>
    /// Rounds one finite screen coordinate to its nearest pixel.
    /// </summary>
    /// <param name="value">The coordinate to round.</param>
    /// <returns>The rounded pixel coordinate.</returns>
    private static int Round(float value) => checked((int)MathF.Round(value));
}
