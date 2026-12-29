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

namespace GameCoreLib.SpriteFiles;

/// <summary>
/// Represents one 256-entry palette.
/// </summary>
public sealed class GameSpritePalette
{
    /// <summary>Creates a palette.</summary>
    public GameSpritePalette(
        string id,
        string paletteSet,
        GameSpriteFaction faction,
        int? playerColor,
        IEnumerable<uint> colorsArgb)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(paletteSet);
        ArgumentNullException.ThrowIfNull(colorsArgb);

        Id = id;
        PaletteSet = paletteSet;
        Faction = faction;
        PlayerColor = playerColor;
        ColorsArgb = Array.AsReadOnly(colorsArgb.ToArray());
    }

    /// <summary>Gets the unique palette identifier.</summary>
    public string Id
    {
        get;
    }

    /// <summary>Gets the logical palette-set identifier.</summary>
    public string PaletteSet
    {
        get;
    }

    /// <summary>Gets the faction associated with the palette.</summary>
    public GameSpriteFaction Faction
    {
        get;
    }

    /// <summary>Gets the optional player-color identifier.</summary>
    public int? PlayerColor
    {
        get;
    }

    /// <summary>Gets the colors in <c>0xAARRGGBB</c> format.</summary>
    public IReadOnlyList<uint> ColorsArgb
    {
        get;
    }

    /// <summary>Gets one palette color as a MonoGame color.</summary>
    /// <param name="colorIndex">The zero-based palette index.</param>
    /// <returns>The selected color.</returns>
    public Color GetColor(int colorIndex)
    {
        if ((uint)colorIndex >= (uint)ColorsArgb.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(colorIndex));
        }

        uint argb = ColorsArgb[colorIndex];
        return new Color(
            (byte)(argb >> 16),
            (byte)(argb >> 8),
            (byte)argb,
            (byte)(argb >> 24));
    }
}
