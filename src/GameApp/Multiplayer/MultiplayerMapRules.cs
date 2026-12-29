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
using Microsoft.Xna.Framework;

namespace GameApp.Multiplayer;

/// <summary>
/// Applies lobby-selected rules to the map used by one multiplayer match.
/// </summary>
internal static class MultiplayerMapRules
{
    private const int HiddenBorderTileCount = 2;

    /// <summary>
    /// Gets the map rectangle inside the hidden outer tile rows and columns.
    /// </summary>
    /// <param name="level">The selected multiplayer level.</param>
    /// <returns>The world rectangle visible during the match.</returns>
    internal static Rectangle GetVisibleWorldBounds(GameLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        int horizontalBorder = HiddenBorderTileCount * MapTile.WidthInPixels;
        int verticalBorder = HiddenBorderTileCount * MapTile.HeightInPixels;
        int visibleWidth = level.Map.WidthInPixels - horizontalBorder * 2;
        int visibleHeight = level.Map.HeightInPixels - verticalBorder * 2;
        if (visibleWidth <= 0 || visibleHeight <= 0)
        {
            throw new InvalidDataException(
                "A multiplayer map must be larger than its hidden two-tile border.");
        }

        return new Rectangle(horizontalBorder, verticalBorder, visibleWidth, visibleHeight);
    }

    /// <summary>
    /// Removes technology bunkers from the active match map when they are disabled.
    /// </summary>
    /// <param name="level">The selected multiplayer level.</param>
    /// <param name="bunkersEnabled">Whether technology bunkers are enabled for the match.</param>
    internal static void ApplyTechBunkerRule(GameLevel level, bool bunkersEnabled)
    {
        ArgumentNullException.ThrowIfNull(level);
        if (!bunkersEnabled)
        {
            level.Map.RemoveEntities(static entity => entity is TechBunker);
        }
    }
}
