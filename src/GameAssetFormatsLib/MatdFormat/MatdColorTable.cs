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
/// Represents the RGB555 color table referenced by a MATD CRPS raster.
/// </summary>
public sealed class MatdColorTable
{
    private ushort[] _colorsRgb555 = [];
    private uint[] _colorsRgb = [];

    /// <summary>
    /// Gets the raw RGB555 colors.
    /// </summary>
    public ReadOnlyMemory<ushort> ColorsRgb555 => _colorsRgb555;

    /// <summary>
    /// Gets the colors in <c>0x00RRGGBB</c> format.
    /// </summary>
    public ReadOnlyMemory<uint> ColorsRgb => _colorsRgb;

    /// <summary>
    /// Gets the number of local colors.
    /// </summary>
    public int NumberOfColors => _colorsRgb.Length;

    /// <summary>
    /// Reads a MATD CRPS color table.
    /// </summary>
    public void Read(byte[] data, int colorTablePosition)
    {
        ArgumentNullException.ThrowIfNull(data);

        int colorCount = data.ReadUInt16LE(colorTablePosition + 12);
        if (colorCount > Image.PaletteSize)
        {
            throw new InvalidDataException($"A MATD color table cannot contain {colorCount} colors.");
        }

        _colorsRgb555 = new ushort[colorCount];
        _colorsRgb = new uint[colorCount];
        int position = colorTablePosition + 14;

        for (int index = 0; index < colorCount; index++)
        {
            ushort rgb555 = data.ReadUInt16LE(position);
            _colorsRgb555[index] = rgb555;
            _colorsRgb[index] = ColorHelper.Rgb555ToRgb24Shifted(rgb555);
            position += sizeof(ushort);
        }
    }
}
