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
using GameAssetFormatsLib.Helper;

namespace GameAssetFormatsLib.MobdFormat;

/// <summary>
/// Represents a color palette embedded in a MOBD file.
/// </summary>
public sealed class MobdColorPalette
{
    private uint[] _colorsRgb = [];
    private uint[] _colorsBgr = [];

    /// <summary>
    /// Initializes a MOBD palette.
    /// </summary>
    public MobdColorPalette(int animationIndex, int frameIndex)
    {
        AnimationIndex = animationIndex;
        FrameIndex = frameIndex;
    }

    /// <summary>
    /// Gets the colors in <c>0x00RRGGBB</c> format.
    /// </summary>
    public ReadOnlyMemory<uint> ColorsRgb => _colorsRgb;

    /// <summary>
    /// Gets the colors in <c>0x00BBGGRR</c> format.
    /// </summary>
    public ReadOnlyMemory<uint> ColorsBgr => _colorsBgr;

    /// <summary>
    /// Gets the animation index.
    /// </summary>
    public int AnimationIndex
    {
        get;
    }

    /// <summary>
    /// Gets the frame index.
    /// </summary>
    public int FrameIndex
    {
        get;
    }

    /// <summary>
    /// Gets the palette position in the MOBD data.
    /// </summary>
    public int PalettePosition
    {
        get; private set;
    }

    /// <summary>
    /// Gets the number of local palette colors.
    /// </summary>
    public int NumberOfColors => _colorsRgb.Length;

    /// <summary>
    /// Reads a local MOBD palette.
    /// </summary>
    public void Read(byte[] data, int palettePosition)
    {
        Read(data, palettePosition, null);
    }

    /// <summary>
    /// Reads a local palette while sharing immutable color buffers through an optional cache.
    /// </summary>
    /// <param name="data">The raw MOBD entry data.</param>
    /// <param name="palettePosition">The palette position within the entry.</param>
    /// <param name="cache">The optional decoded-resource cache.</param>
    internal void Read(byte[] data, int palettePosition, MobdResourceCache? cache)
    {
        ArgumentNullException.ThrowIfNull(data);
        MobdHelper.RecordStructure(palettePosition, $"MobdColorPalette animation {AnimationIndex:000} frame {FrameIndex:000}");

        if (cache is not null && cache.TryGetPalette(palettePosition, out MobdResourceCache.PaletteData cached))
        {
            PalettePosition = palettePosition;
            _colorsRgb = cached.ColorsRgb;
            _colorsBgr = cached.ColorsBgr;
            return;
        }

        PalettePosition = palettePosition;

        int colorCount = data.ReadUInt16LE(palettePosition + 12);
        if (colorCount > Image.PaletteSize)
        {
            throw new InvalidDataException($"A MOBD palette cannot contain {colorCount} colors.");
        }

        _colorsRgb = new uint[colorCount];
        _colorsBgr = new uint[colorCount];
        int position = palettePosition + 14;

        for (int index = 0; index < colorCount; index++)
        {
            uint rgb = ColorHelper.Rgb555ToRgb24Shifted(data.ReadUInt16LE(position));
            _colorsRgb[index] = rgb;
            _colorsBgr[index] = ColorHelper.Rgb24ToBgr24(rgb);
            position += sizeof(ushort);
        }

        cache?.AddPalette(palettePosition, new MobdResourceCache.PaletteData(_colorsRgb, _colorsBgr));
    }

    /// <summary>
    /// Returns the RGB colors as little-endian 32-bit values.
    /// </summary>
    public byte[] GetColorsRgbBytes()
    {
        var data = new byte[_colorsRgb.Length * sizeof(uint)];
        for (int index = 0; index < _colorsRgb.Length; index++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(index * sizeof(uint)), _colorsRgb[index]);
        }

        return data;
    }
}
