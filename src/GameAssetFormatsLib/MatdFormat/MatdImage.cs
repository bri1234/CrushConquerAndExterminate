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

using GameAssetFormatsLib.Helper;

namespace GameAssetFormatsLib.MatdFormat;

/// <summary>
/// Represents the uncompressed 8-bit pixels of a MATD frame.
/// </summary>
public sealed class MatdImage
{
    private byte[] _pixels = [];

    /// <summary>
    /// Gets the image width in pixels.
    /// </summary>
    public int Width
    {
        get; private set;
    }

    /// <summary>
    /// Gets the image height in pixels.
    /// </summary>
    public int Height
    {
        get; private set;
    }

    /// <summary>
    /// Gets the raw 8-bit pixel values stored row by row.
    /// </summary>
    public ReadOnlyMemory<byte> Pixels => _pixels;

    /// <summary>
    /// Gets the raw value at a pixel position.
    /// </summary>
    public byte GetPixel(int column, int row)
    {
        if ((uint)column >= (uint)Width || (uint)row >= (uint)Height)
        {
            throw new ArgumentOutOfRangeException(nameof(column), "The pixel position is outside the image.");
        }

        return _pixels[column + row * Width];
    }

    /// <summary>
    /// Reads an uncompressed MATD image.
    /// </summary>
    public void Read(byte[] data, int imagePosition)
    {
        ArgumentNullException.ThrowIfNull(data);

        Width = data.ReadInt32LE(imagePosition);
        Height = data.ReadInt32LE(imagePosition + sizeof(int));
        if (Width <= 0 || Height <= 0)
        {
            throw new InvalidDataException($"Invalid MATD image dimensions: {Width} x {Height}.");
        }

        int pixelCount = checked(Width * Height);
        int pixelPosition = imagePosition + 2 * sizeof(int);
        if (pixelPosition > data.Length - pixelCount)
        {
            throw new InvalidDataException("The MATD image data is incomplete.");
        }

        _pixels = data[pixelPosition..(pixelPosition + pixelCount)];
    }
}
