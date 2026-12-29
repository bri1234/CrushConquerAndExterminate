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

using Microsoft.Xna.Framework.Graphics;
using GameCoreLib.Map;

namespace GameCoreLib.Render;

/// <summary>
/// Draws terrain attribute icons over the visible cells of a game map.
/// </summary>
public sealed class TerrainAttributeRenderer
{
    private readonly TerrainAttributeIconAtlas _iconAtlas;

    /// <summary>
    /// Creates a renderer using the specified terrain attribute icon atlas.
    /// The caller retains ownership of the atlas.
    /// </summary>
    /// <param name="iconAtlas">The atlas containing the terrain attribute icons.</param>
    public TerrainAttributeRenderer(TerrainAttributeIconAtlas iconAtlas)
    {
        ArgumentNullException.ThrowIfNull(iconAtlas);
        _iconAtlas = iconAtlas;
    }

    /// <summary>
    /// Draws terrain attribute icons for the part of the map covered by the visible world area.
    /// The sprite batch must already be active.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="map">The map containing the terrain attributes.</param>
    /// <param name="visibleWorldArea">The visible rectangle in world coordinates.</param>
    public void Draw(SpriteBatch spriteBatch, GameMap map, Rectangle visibleWorldArea)
    {
        ArgumentNullException.ThrowIfNull(spriteBatch);
        ArgumentNullException.ThrowIfNull(map);

        Rectangle mapBounds = new(0, 0, map.WidthInPixels, map.HeightInPixels);
        Rectangle visibleMapArea = Rectangle.Intersect(visibleWorldArea, mapBounds);
        if (visibleMapArea.IsEmpty)
        {
            return;
        }

        int firstColumn = visibleMapArea.Left / MapTile.WidthInPixels;
        int lastColumn = (visibleMapArea.Right - 1) / MapTile.WidthInPixels;
        int firstRow = visibleMapArea.Top / MapTile.HeightInPixels;
        int lastRow = (visibleMapArea.Bottom - 1) / MapTile.HeightInPixels;

        for (int row = firstRow; row <= lastRow; row++)
        {
            for (int column = firstColumn; column <= lastColumn; column++)
            {
                MapTile tile = map.Tiles[column, row];
                var destinationRectangle = new Rectangle(
                    column * MapTile.WidthInPixels - visibleWorldArea.X,
                    row * MapTile.HeightInPixels - visibleWorldArea.Y,
                    MapTile.WidthInPixels,
                    MapTile.HeightInPixels);
                Rectangle sourceRectangle = _iconAtlas.GetSourceRectangle(tile.Terrain);

                spriteBatch.Draw(_iconAtlas.Texture, destinationRectangle, sourceRectangle, Color.White);
            }
        }
    }
}
