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

using System.Buffers.Binary;

namespace GameAssetFormatsLib;

/// <summary>
/// Specifies the channel order of a pixel buffer.
/// </summary>
public enum PixelBufferFormat
{
    /// <summary>
    /// Stores each pixel as alpha, red, green, and blue.
    /// </summary>
    Argb,

    /// <summary>
    /// Stores each pixel as blue, green, red, and alpha.
    /// </summary>
    Bgra
}

/// <summary>
/// Represents an indexed image with a 256-entry color palette.
/// </summary>
/// <remarks>
/// Each pixel contains an index into <see cref="Palette"/>. Palette entries are
/// 32-bit unsigned integers in <c>0xAARRGGBB</c> format.
/// </remarks>
public sealed class Image
{
    /// <summary>
    /// The number of entries in the color palette.
    /// </summary>
    public const int PaletteSize = 256;

    private readonly byte[] _pixelIndices;
    private readonly uint[] _palette = new uint[PaletteSize];

    /// <summary>
    /// Initializes an empty indexed image with the specified dimensions.
    /// </summary>
    /// <remarks>
    /// All pixel indices and palette entries are initialized to zero.
    /// </remarks>
    /// <param name="width">The image width in pixels.</param>
    /// <param name="height">The image height in pixels.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// An image dimension is not positive or the image is too large.
    /// </exception>
    public Image(int width, int height)
    {
        ValidateSize(width, height);

        Width = width;
        Height = height;

        _pixelIndices = new byte[width * height];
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
    /// Gets the pixel indices stored row by row from top to bottom.
    /// </summary>
    public byte[] PixelIndices => _pixelIndices;

    /// <summary>
    /// Gets the writable color palette with entries in <c>0xAARRGGBB</c> format.
    /// </summary>
    public uint[] Palette => _palette;

    /// <summary>
    /// Sets the palette index of the pixel at the specified coordinates.
    /// </summary>
    /// <param name="x">The zero-based horizontal pixel coordinate.</param>
    /// <param name="y">The zero-based vertical pixel coordinate.</param>
    /// <param name="paletteIndex">The palette index to assign to the pixel.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="x"/> or <paramref name="y"/> is outside the image.
    /// </exception>
    public void SetPixel(int x, int y, byte paletteIndex)
    {
        ValidateCoordinates(x, y);
        _pixelIndices[y * Width + x] = paletteIndex;
    }

    /// <summary>
    /// Gets the palette index of the pixel at the specified coordinates.
    /// </summary>
    /// <param name="x">The zero-based horizontal pixel coordinate.</param>
    /// <param name="y">The zero-based vertical pixel coordinate.</param>
    /// <returns>The pixel's palette index.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="x"/> or <paramref name="y"/> is outside the image.
    /// </exception>
    public byte GetPixel(int x, int y)
    {
        ValidateCoordinates(x, y);
        return _pixelIndices[y * Width + x];
    }

    /// <summary>
    /// Gets the ARGB color of the pixel at the specified coordinates.
    /// </summary>
    /// <param name="x">The zero-based horizontal pixel coordinate.</param>
    /// <param name="y">The zero-based vertical pixel coordinate.</param>
    /// <returns>The pixel color in <c>0xAARRGGBB</c> format.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="x"/> or <paramref name="y"/> is outside the image.
    /// </exception>
    public uint GetPixelArgb(int x, int y)
    {
        return _palette[GetPixel(x, y)];
    }

    /// <summary>
    /// Creates a 32-bit pixel buffer from the indexed image.
    /// </summary>
    /// <param name="format">The channel order of the resulting pixel buffer.</param>
    /// <returns>
    /// A pixel buffer stored row by row from top to bottom, with four bytes per
    /// pixel in the requested channel order.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="format"/> is not a supported pixel buffer format.
    /// </exception>
    public byte[] GetPixelBuffer(PixelBufferFormat format)
    {
        byte[] pixelBuffer = new byte[_pixelIndices.Length * sizeof(uint)];

        for (int pixelIndex = 0; pixelIndex < _pixelIndices.Length; pixelIndex++)
        {
            int bufferOffset = pixelIndex * sizeof(uint);
            uint color = _palette[_pixelIndices[pixelIndex]];

            if (format == PixelBufferFormat.Bgra)
            {
                color = BinaryPrimitives.ReverseEndianness(color);
            }

            pixelBuffer[bufferOffset] = (byte)(color >> 24);
            pixelBuffer[bufferOffset + 1] = (byte)(color >> 16);
            pixelBuffer[bufferOffset + 2] = (byte)(color >> 8);
            pixelBuffer[bufferOffset + 3] = (byte)(color >> 0);
        }

        return pixelBuffer;
    }

    /// <summary>
    /// Validates that both image dimensions are positive.
    /// </summary>
    /// <param name="width">The image width in pixels.</param>
    /// <param name="height">The image height in pixels.</param>
    private static void ValidateSize(int width, int height)
    {
        if (width <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "The image width must be positive.");
        }

        if (height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(height), "The image height must be positive.");
        }
    }

    /// <summary>
    /// Validates that a pixel coordinate lies inside the image.
    /// </summary>
    /// <param name="x">The horizontal pixel coordinate.</param>
    /// <param name="y">The vertical pixel coordinate.</param>
    private void ValidateCoordinates(int x, int y)
    {
        if ((uint)x >= (uint)Width)
        {
            throw new ArgumentOutOfRangeException(nameof(x), "The horizontal coordinate is outside the image.");
        }

        if ((uint)y >= (uint)Height)
        {
            throw new ArgumentOutOfRangeException(nameof(y), "The vertical coordinate is outside the image.");
        }
    }
}
