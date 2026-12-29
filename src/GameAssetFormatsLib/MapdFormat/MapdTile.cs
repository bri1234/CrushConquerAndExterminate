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

namespace GameAssetFormatsLib.MapdFormat;

/// <summary>
/// Represents one indexed tile from a MAPD layer.
/// </summary>
public sealed class MapdTile
{
    /// <summary>
    /// Initializes an empty tile.
    /// </summary>
    public MapdTile()
    {
    }

    /// <summary>
    /// Initializes a zero-filled tile with the specified dimensions.
    /// </summary>
    public MapdTile(int width, int height)
    {
        if ((width < 0) || (height < 0))
        {
            throw new ArgumentOutOfRangeException(nameof(width), "Tile dimensions cannot be negative.");
        }

        Width = width;
        Height = height;
        Pixels = new byte[width * height];
    }

    /// <summary>
    /// Gets the palette indices stored row by row.
    /// </summary>
    public byte[] Pixels { get; private set; } = [];

    /// <summary>
    /// Gets the tile width in pixels.
    /// </summary>
    public int Width
    {
        get; private set;
    }

    /// <summary>
    /// Gets the tile height in pixels.
    /// </summary>
    public int Height
    {
        get; private set;
    }

    /// <summary>
    /// Gets the last rendered tile image.
    /// </summary>
    public Image? TileImage
    {
        get; private set;
    }

    /// <summary>
    /// Gets the palette index at a pixel position.
    /// </summary>
    public byte GetPixel(int column, int row)
    {
        if ((column >= Width) || (row >= Height))
        {
            throw new ArgumentOutOfRangeException(nameof(column), "The pixel position is outside the tile.");
        }

        return Pixels[column + row * Width];
    }

    /// <summary>
    /// Reads a tile from raw MAPD data.
    /// </summary>
    public void Read(byte[] fileData, int tileOffset, int tileWidth, int tileHeight)
    {
        ArgumentNullException.ThrowIfNull(fileData);

        int pixelCount = tileWidth * tileHeight;
        if ((tileWidth <= 0) || (tileHeight <= 0) || (tileOffset < 0) || (tileOffset > fileData.Length - pixelCount))
        {
            throw new InvalidDataException("The MAPD tile has invalid dimensions or data range.");
        }

        Width = tileWidth;
        Height = tileHeight;
        Pixels = fileData[tileOffset..(tileOffset + pixelCount)];
        TileImage = null;
    }

    /// <summary>
    /// Renders the tile as an indexed image.
    /// </summary>
    public Image Render(MapdColorPalette colorPalette, bool transparentPaletteIndexZero = false)
    {
        ArgumentNullException.ThrowIfNull(colorPalette);

        if ((Width <= 0) || (Height <= 0))
        {
            throw new InvalidOperationException("The tile has no image data.");
        }

        var image = new Image(Width, Height);
        colorPalette.ApplyTo(image, transparentPaletteIndexZero);
        Pixels.CopyTo(image.PixelIndices, 0);
        TileImage = image;
        return image;
    }
}
