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

using GameAssetFormatsLib.MapdFormat;
using GameCoreLib.Map;
using Microsoft.Xna.Framework.Graphics;

namespace GameCoreLib.Helper;

/// <summary>
/// Builds CPU- and GPU-side tilesets for imported original levels.
/// </summary>
internal static class ImportedTilesetFactory
{
    /// <summary>
    /// Creates CPU-side RGBA tileset data containing all imported atlas tiles.
    /// </summary>
    internal static ImportedGameLevelData CreateData(
        GameLevel gameLevel,
        MapdColorPalette palette,
        IReadOnlyList<(MapdTile Tile, bool TransparentPaletteIndexZero)> atlasTiles)
    {
        int columnCount = (int)Math.Ceiling(Math.Sqrt(atlasTiles.Count));
        int rowCount = (atlasTiles.Count + columnCount - 1) / columnCount;
        int width = columnCount * MapTile.WidthInPixels;
        int height = rowCount * MapTile.HeightInPixels;
        var pixels = new byte[checked(width * height * 4)];

        for (int tileId = 0; tileId < atlasTiles.Count; tileId++)
        {
            (MapdTile tile, bool transparentPaletteIndexZero) = atlasTiles[tileId];
            int targetX = tileId % columnCount * MapTile.WidthInPixels;
            int targetY = tileId / columnCount * MapTile.HeightInPixels;
            for (int row = 0; row < MapTile.HeightInPixels; row++)
            {
                for (int column = 0; column < MapTile.WidthInPixels; column++)
                {
                    byte paletteIndex = tile.GetPixel(column, row);
                    int targetIndex = (targetX + column + (targetY + row) * width) * 4;
                    if (transparentPaletteIndexZero && paletteIndex == 0)
                    {
                        pixels[targetIndex + 3] = 0;
                        continue;
                    }

                    uint rgb = palette.ColorsRgb[paletteIndex];
                    pixels[targetIndex] = (byte)(rgb >> 16);
                    pixels[targetIndex + 1] = (byte)(rgb >> 8);
                    pixels[targetIndex + 2] = (byte)rgb;
                    pixels[targetIndex + 3] = byte.MaxValue;
                }
            }
        }

        return new ImportedGameLevelData(gameLevel, width, height, pixels);
    }

    /// <summary>
    /// Creates a MonoGame texture from imported CPU-side tileset data.
    /// </summary>
    internal static Texture2D CreateTexture(
        GraphicsDevice graphicsDevice,
        ImportedGameLevelData importedLevel)
    {
        ReadOnlySpan<byte> rgba = importedLevel.TilesetRgba.Span;
        var pixels = new Color[rgba.Length / 4];
        for (int index = 0; index < pixels.Length; index++)
        {
            int sourceIndex = index * 4;
            pixels[index] = new Color(
                rgba[sourceIndex],
                rgba[sourceIndex + 1],
                rgba[sourceIndex + 2],
                rgba[sourceIndex + 3]);
        }

        var tileset = new Texture2D(
            graphicsDevice,
            importedLevel.TilesetWidth,
            importedLevel.TilesetHeight,
            false,
            SurfaceFormat.Color);
        tileset.SetData(pixels);
        return tileset;
    }
}
