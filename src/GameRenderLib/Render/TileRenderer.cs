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
/// Draws the visible tiles of a game map from a single tileset texture.
/// </summary>
public sealed class TileRenderer
{
    private readonly Texture2D _tileset;
    private readonly int _tilesetColumns;
    private readonly int _tileCount;
    private readonly int _sourceSize;

    /// <summary>
    /// Creates a tile renderer for the specified tileset texture.
    /// </summary>
    public TileRenderer(Texture2D tileset)
        : this(tileset, MapTile.WidthInPixels)
    {
    }

    /// <summary>Decouples square atlas cells from the fixed simulation grid.</summary>
    internal TileRenderer(Texture2D tileset, int sourceSize)
    {
        ArgumentNullException.ThrowIfNull(tileset);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sourceSize);

        if (tileset.Width % sourceSize != 0 || tileset.Height % sourceSize != 0)
        {
            throw new ArgumentException(
                $"The tileset size must be a multiple of {sourceSize}x{sourceSize} pixels.",
                nameof(tileset));
        }

        _tileset = tileset;
        _sourceSize = sourceSize;
        _tilesetColumns = tileset.Width / sourceSize;
        _tileCount = _tilesetColumns * (tileset.Height / sourceSize);
    }

    /// <summary>
    /// Draws the part of the map covered by the visible world area.
    /// The sprite batch must already be active.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="map">The map containing the tiles to draw.</param>
    /// <param name="visibleWorldArea">The visible rectangle in world coordinates.</param>
    /// <param name="drawTerrainLayer">Whether terrain tiles are drawn.</param>
    /// <param name="drawOverlayLayer">Whether overlay tiles are drawn.</param>
    public void Draw(
        SpriteBatch spriteBatch,
        GameMap map,
        Rectangle visibleWorldArea,
        bool drawTerrainLayer = true,
        bool drawOverlayLayer = true)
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
                Point screenPosition = new(
                    column * MapTile.WidthInPixels - visibleWorldArea.X,
                    row * MapTile.HeightInPixels - visibleWorldArea.Y);

                if (drawTerrainLayer)
                {
                    DrawTile(spriteBatch, tile.TerrainTileId, screenPosition);
                }

                if (drawOverlayLayer && tile.OverlayTileId is int overlayTileId)
                {
                    DrawTile(spriteBatch, overlayTileId, screenPosition);
                }
            }
        }
    }

    /// <summary>
    /// Draws one atlas tile at a screen position.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="tileId">The zero-based tile identifier in the tileset.</param>
    /// <param name="position">The destination position in screen coordinates.</param>
    private void DrawTile(SpriteBatch spriteBatch, int tileId, Point position)
    {
        if ((uint)tileId >= (uint)_tileCount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(tileId),
                tileId,
                $"The tile identifier must be between 0 and {_tileCount - 1}.");
        }

        int sourceColumn = tileId % _tilesetColumns;
        int sourceRow = tileId / _tilesetColumns;
        Rectangle sourceRectangle = new(
            sourceColumn * _sourceSize,
            sourceRow * _sourceSize,
            _sourceSize,
            _sourceSize);

        var destination = new Rectangle(position.X, position.Y, MapTile.WidthInPixels, MapTile.HeightInPixels);
        spriteBatch.Draw(_tileset, destination, sourceRectangle, Color.White);
    }
}
