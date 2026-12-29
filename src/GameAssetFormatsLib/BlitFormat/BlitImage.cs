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

namespace GameAssetFormatsLib.BlitFormat;

/// <summary>
/// Represents one indexed image from a BLIT collection.
/// </summary>
public sealed class BlitImage
{
    private readonly IReadOnlyList<uint> _palette;
    private readonly byte[] _paletteIndices;
    private readonly byte[] _rgbaPixels;

    /// <summary>
    /// Initializes a decoded BLIT image.
    /// </summary>
    /// <param name="index">The original zero-based collection index.</param>
    /// <param name="width">The image width in pixels.</param>
    /// <param name="height">The image height in pixels.</param>
    /// <param name="offsetX">The horizontal drawing offset.</param>
    /// <param name="offsetY">The vertical drawing offset.</param>
    /// <param name="paletteIndices">The row-major source palette indices.</param>
    /// <param name="palette">The 256 decoded RGB colors used by the source collection.</param>
    internal BlitImage(
        int index,
        int width,
        int height,
        int offsetX,
        int offsetY,
        byte[] paletteIndices,
        IReadOnlyList<uint> palette)
    {
        ArgumentNullException.ThrowIfNull(paletteIndices);
        ArgumentNullException.ThrowIfNull(palette);
        if (paletteIndices.Length != checked(width * height))
        {
            throw new ArgumentException(
                "The palette-index count must match the image dimensions.",
                nameof(paletteIndices));
        }

        if (palette.Count != 256)
        {
            throw new ArgumentException("A BLIT palette must contain 256 colors.", nameof(palette));
        }

        Index = index;
        Width = width;
        Height = height;
        OffsetX = offsetX;
        OffsetY = offsetY;
        _paletteIndices = paletteIndices;
        _palette = palette;
        _rgbaPixels = CreateRgbaPixels(0);
    }

    /// <summary>
    /// Gets the original zero-based collection index.
    /// </summary>
    public int Index
    {
        get;
    }

    /// <summary>
    /// Gets the image width in pixels.
    /// </summary>
    public int Width
    {
        get;
    }

    /// <summary>
    /// Gets the image height in pixels.
    /// </summary>
    public int Height
    {
        get;
    }

    /// <summary>
    /// Gets the horizontal drawing offset stored in the BPK file.
    /// </summary>
    public int OffsetX
    {
        get;
    }

    /// <summary>
    /// Gets the vertical drawing offset stored in the BPK file.
    /// </summary>
    public int OffsetY
    {
        get;
    }

    /// <summary>
    /// Gets the original row-major 8-bit palette indices.
    /// </summary>
    public ReadOnlyMemory<byte> PaletteIndices => _paletteIndices;

    /// <summary>
    /// Gets the decoded row-major pixels in red, green, blue, alpha order.
    /// </summary>
    public ReadOnlyMemory<byte> RgbaPixels => _rgbaPixels;

    /// <summary>
    /// Decodes the image after adding an offset to every source palette index.
    /// </summary>
    /// <param name="paletteIndexOffset">The wrapping 8-bit offset added to every palette index.</param>
    /// <returns>The decoded row-major pixels in red, green, blue, alpha order.</returns>
    public byte[] CreateRgbaPixels(byte paletteIndexOffset)
    {
        return CreateRgbaPixels(paletteIndexOffset, null);
    }

    /// <summary>
    /// Decodes the image after replacing selected source palette indices.
    /// </summary>
    /// <param name="paletteIndexMap">The target palette index for each replaced source index.</param>
    /// <returns>The decoded row-major pixels in red, green, blue, alpha order.</returns>
    public byte[] CreateRgbaPixels(IReadOnlyDictionary<byte, byte> paletteIndexMap)
    {
        ArgumentNullException.ThrowIfNull(paletteIndexMap);
        return CreateRgbaPixels(0, paletteIndexMap);
    }

    /// <summary>
    /// Decodes the indexed pixels with either a wrapping offset or explicit replacements.
    /// </summary>
    /// <param name="paletteIndexOffset">The wrapping offset for indices without replacements.</param>
    /// <param name="paletteIndexMap">Optional explicit source-to-target index replacements.</param>
    /// <returns>The decoded row-major pixels in red, green, blue, alpha order.</returns>
    private byte[] CreateRgbaPixels(
        byte paletteIndexOffset,
        IReadOnlyDictionary<byte, byte>? paletteIndexMap)
    {
        var pixels = new byte[checked(_paletteIndices.Length * 4)];
        for (int pixelIndex = 0; pixelIndex < _paletteIndices.Length; pixelIndex++)
        {
            byte sourceIndex = _paletteIndices[pixelIndex];
            byte paletteIndex = paletteIndexMap is not null &&
                paletteIndexMap.TryGetValue(sourceIndex, out byte replacementIndex)
                ? replacementIndex
                : unchecked((byte)(sourceIndex + paletteIndexOffset));
            uint color = _palette[paletteIndex];
            int destinationOffset = pixelIndex * 4;
            pixels[destinationOffset] = (byte)(color >> 16);
            pixels[destinationOffset + 1] = (byte)(color >> 8);
            pixels[destinationOffset + 2] = (byte)color;
            pixels[destinationOffset + 3] = sourceIndex == 0 ? (byte)0 : byte.MaxValue;
        }

        return pixels;
    }
}
