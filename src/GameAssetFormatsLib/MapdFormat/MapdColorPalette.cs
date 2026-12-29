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

namespace GameAssetFormatsLib.MapdFormat;

/// <summary>
/// Represents the RGB555 color palette stored in a MAPD file.
/// </summary>
public sealed class MapdColorPalette
{
    /// <summary>
    /// Gets the palette colors in <c>0x00RRGGBB</c> format.
    /// </summary>
    public uint[] ColorsRgb { get; private set; } = [];

    /// <summary>
    /// Gets the palette colors in <c>0x00BBGGRR</c> format.
    /// </summary>
    public uint[] ColorsBgr { get; private set; } = [];

    /// <summary>
    /// Reads a MAPD color palette.
    /// </summary>
    /// <param name="data">The raw MAPD data.</param>
    /// <param name="palettePosition">The position of the palette.</param>
    public void Read(byte[] data, int palettePosition)
    {
        ArgumentNullException.ThrowIfNull(data);

        uint colorCountValue = data.ReadUInt32LE(palettePosition);
        if (colorCountValue != Image.PaletteSize)
        {
            throw new InvalidDataException($"A MAPD palette must contain exactly {Image.PaletteSize} colors, but contains {colorCountValue}.");
        }

        int colorCount = (int)colorCountValue;
        ColorsRgb = new uint[colorCount];
        ColorsBgr = new uint[colorCount];
        int position = palettePosition + sizeof(uint);

        for (int index = 0; index < colorCount; index++)
        {
            uint rgb = ColorHelper.Rgb555ToRgb24Shifted(data.ReadUInt16LE(position));
            ColorsRgb[index] = rgb;
            ColorsBgr[index] = ColorHelper.Rgb24ToBgr24(rgb);
            position += sizeof(ushort);
        }
    }

    /// <summary>
    /// Applies the palette to an indexed image.
    /// </summary>
    /// <param name="image">The target image.</param>
    /// <param name="transparentPaletteIndexZero">
    /// Whether palette index zero is transparent, as in the transparent MAPD drawing path.
    /// </param>
    public void ApplyTo(Image image, bool transparentPaletteIndexZero = false)
    {
        ArgumentNullException.ThrowIfNull(image);

        for (int index = 0; index < ColorsRgb.Length; index++)
        {
            image.Palette[index] = 0xFF000000 | ColorsRgb[index];
        }

        if (transparentPaletteIndexZero)
        {
            image.Palette[0] = ColorsRgb[0];
        }
    }
}
