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
using GameCoreLib.Map;
using GameCoreLib.Production;

namespace GameCoreLib.Render;

/// <summary>
/// Resolves the presentation anchor shared by mobile sprites and selection overlays.
/// </summary>
internal static class MobileEntityVisualAnchorResolver
{
    /// <summary>
    /// Gets the visual anchor centered on the mobile entity's navigation footprint.
    /// </summary>
    /// <param name="entity">The mobile entity whose visual anchor is requested.</param>
    /// <returns>The deterministic world-space visual anchor.</returns>
    internal static FixedVector2 Resolve(MobileEntity entity)
    {
        FixedVector2 anchor = ResolveGroundAnchor(entity);
        if (entity is Aircraft aircraft)
        {
            anchor = new FixedVector2(anchor.X, anchor.Y - GetHeightOffset(aircraft));
        }

        return anchor;
    }

    /// <summary>
    /// Gets the visual anchor an entity has on the ground, ignoring any flight height.
    /// </summary>
    /// <remarks>
    /// The ground anchor positions the shadow an aircraft casts on everything it flies over.
    /// </remarks>
    /// <param name="entity">The mobile entity whose ground anchor is requested.</param>
    /// <returns>The deterministic world-space ground anchor.</returns>
    internal static FixedVector2 ResolveGroundAnchor(MobileEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        FixedVector2 anchor = entity.Position;
        if (UnitDefinitionCatalog.TryGet(entity.DefinitionId, out UnitDefinition? definition) &&
            definition.NavigationSizeInTiles % 2 != 0)
        {
            Fixed64 halfTile = Fixed64.FromInt32(MapTile.WidthInPixels / 2);
            anchor = new FixedVector2(anchor.X + halfTile, anchor.Y + halfTile);
        }

        return anchor;
    }

    /// <summary>
    /// Gets the vertical screen offset one aircraft height produces.
    /// </summary>
    /// <param name="aircraft">The aircraft whose offset is requested.</param>
    /// <returns>The non-negative vertical offset in world pixels.</returns>
    private static Fixed64 GetHeightOffset(Aircraft aircraft) =>
        Fixed64.FromRaw(aircraft.Height.RawValue / 2);
}
