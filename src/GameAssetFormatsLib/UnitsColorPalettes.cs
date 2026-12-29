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
using GameAssetFormatsLib.MobdFormat;

namespace GameAssetFormatsLib;

/// <summary>
/// Loads and provides the unit color palettes.
/// </summary>
public sealed class UnitsColorPalettes
{
    /// <summary>
    /// The file name of the 256-color unit palettes.
    /// </summary>
    public const string SpriteBPaletteName = "spriteb.pal";

    /// <summary>
    /// The file name of the 64-color team palettes.
    /// </summary>
    public const string SpriteTPaletteName = "spritet.pal";

    /// <summary>
    /// The file name of the 16-color blit palettes.
    /// </summary>
    public const string BlitPaletteName = "blit.pal";

    private const int FactionCount = 3;
    private const int TeamColorCount = 8;
    private const int BlitVariantCount = 2;
    private const int SpriteBColorsPerPalette = 256;
    private const int SpriteTColorsPerPalette = 64;
    private const int BlitColorsPerPalette = 16;
    private const int MaxRemapDistanceSquared = 2500;

    private readonly uint[] _spriteBColors;
    private readonly uint[] _spriteTColors;
    private readonly string _palettesDirectory;
    private uint[]? _blitColors;

    /// <summary>
    /// Loads the sprite unit palettes from a directory. The blit palette is loaded on first use.
    /// </summary>
    /// <param name="palettesDirectory">
    /// The directory containing <c>spriteb.pal</c>, <c>spritet.pal</c>, and optionally
    /// <c>blit.pal</c>.
    /// </param>
    /// <exception cref="ArgumentException">
    /// <paramref name="palettesDirectory"/> is empty.
    /// </exception>
    /// <exception cref="IOException">
    /// A palette file cannot be read.
    /// </exception>
    /// <exception cref="InvalidDataException">
    /// A palette file does not have the expected size.
    /// </exception>
    public UnitsColorPalettes(string palettesDirectory)
    {
        ArgumentException.ThrowIfNullOrEmpty(palettesDirectory);
        _palettesDirectory = Path.GetFullPath(palettesDirectory);

        _spriteBColors = ReadPaletteFile(
            Path.Combine(_palettesDirectory, SpriteBPaletteName),
            FactionCount * TeamColorCount * SpriteBColorsPerPalette);

        _spriteTColors = ReadPaletteFile(
            Path.Combine(_palettesDirectory, SpriteTPaletteName),
            FactionCount * TeamColorCount * SpriteTColorsPerPalette);
    }

    /// <summary>
    /// Gets a team palette in <c>0x00RRGGBB</c> format.
    /// </summary>
    /// <param name="faction">The faction identifier from 0 through 2.</param>
    /// <param name="teamColorId">The team color identifier from 0 through 7.</param>
    /// <param name="paletteName">
    /// <c>spritet.pal</c>, <c>blit.pal</c>, or any other value to select
    /// <c>spriteb.pal</c>.
    /// </param>
    /// <returns>A copy of the selected palette.</returns>
    public uint[] GetTeamPaletteRgb(Faction faction, int teamColorId, string? paletteName)
    {
        ValidateFaction(faction);
        ValidateTeamColorId(teamColorId);

        if (paletteName == SpriteTPaletteName)
        {
            int start = ((int)faction * TeamColorCount + teamColorId) * SpriteTColorsPerPalette;
            return CopyColors(_spriteTColors, start, SpriteTColorsPerPalette);
        }

        if (paletteName == BlitPaletteName)
        {
            return GetBlitPaletteRgb(faction, teamColorId);
        }

        int spriteBStart = ((int)faction * TeamColorCount + teamColorId) * SpriteBColorsPerPalette;
        return CopyColors(_spriteBColors, spriteBStart, SpriteBColorsPerPalette);
    }

    /// <summary>
    /// Gets a team palette in <c>0x00BBGGRR</c> format.
    /// </summary>
    /// <param name="faction">The faction identifier from 0 through 2.</param>
    /// <param name="teamColorId">The team color identifier from 0 through 7.</param>
    /// <param name="paletteName">The palette file name to select.</param>
    /// <returns>A copy of the selected palette with red and blue exchanged.</returns>
    public uint[] GetTeamPaletteBgr(Faction faction, int teamColorId, string? paletteName)
    {
        uint[] colors = GetTeamPaletteRgb(faction, teamColorId, paletteName);

        for (int index = 0; index < colors.Length; index++)
        {
            colors[index] = ColorHelper.Rgb24ToBgr24(colors[index]);
        }

        return colors;
    }

    /// <summary>
    /// Gets a 16-color blit palette in <c>0x00RRGGBB</c> format.
    /// </summary>
    /// <param name="faction">The faction identifier from 0 through 2.</param>
    /// <param name="teamColorId">The team color identifier from 0 through 7.</param>
    /// <param name="paletteVariant">The palette variant identifier, 0 or 1.</param>
    /// <returns>A copy of the selected blit palette.</returns>
    public uint[] GetBlitPaletteRgb(Faction faction, int teamColorId, int paletteVariant = 0)
    {
        ValidateFaction(faction);
        ValidateTeamColorId(teamColorId);
        ValidatePaletteVariant(paletteVariant);

        int blockIndex = (int)faction * BlitVariantCount * TeamColorCount + paletteVariant * TeamColorCount + teamColorId;
        int start = blockIndex * BlitColorsPerPalette;

        return CopyColors(GetBlitColors(), start, BlitColorsPerPalette);
    }

    /// <summary>
    /// Gets a 16-color blit palette in <c>0x00BBGGRR</c> format.
    /// </summary>
    /// <param name="faction">The faction identifier from 0 through 2.</param>
    /// <param name="teamColorId">The team color identifier from 0 through 7.</param>
    /// <param name="paletteVariant">The palette variant identifier, 0 or 1.</param>
    /// <returns>A copy of the selected blit palette with red and blue exchanged.</returns>
    public uint[] GetBlitPaletteBgr(Faction faction, int teamColorId, int paletteVariant = 0)
    {
        uint[] colors = GetBlitPaletteRgb(faction, teamColorId, paletteVariant);

        for (int index = 0; index < colors.Length; index++)
        {
            colors[index] = ColorHelper.Rgb24ToBgr24(colors[index]);
        }

        return colors;
    }

    /// <summary>
    /// Remaps colors matching the default team palette to another team color.
    /// </summary>
    /// <param name="localPaletteRgb">The palette to remap in <c>0x00RRGGBB</c> format.</param>
    /// <param name="faction">The faction identifier from 0 through 2.</param>
    /// <param name="teamColorId">The target team color identifier from 0 through 7.</param>
    /// <returns>A remapped copy of <paramref name="localPaletteRgb"/>.</returns>
    public uint[] RemapTeamColorsRgb(IReadOnlyList<uint> localPaletteRgb, Faction faction, int teamColorId)
    {
        ArgumentNullException.ThrowIfNull(localPaletteRgb);
        ValidateFaction(faction);
        ValidateTeamColorId(teamColorId);

        uint[] remappedPalette = new uint[localPaletteRgb.Count];
        for (int index = 0; index < localPaletteRgb.Count; index++)
        {
            remappedPalette[index] = localPaletteRgb[index];
        }

        if (teamColorId == 0)
        {
            return remappedPalette;
        }

        uint[] sourcePalette = GetTeamPaletteRgb(faction, 0, SpriteTPaletteName);
        uint[] targetPalette = GetTeamPaletteRgb(faction, teamColorId, SpriteTPaletteName);

        for (int localColorIndex = 0; localColorIndex < localPaletteRgb.Count; localColorIndex++)
        {
            uint localColor = localPaletteRgb[localColorIndex];
            int bestDistance = MaxRemapDistanceSquared + 1;
            uint? bestTargetColor = null;

            for (int colorIndex = 0; colorIndex < sourcePalette.Length; colorIndex++)
            {
                if (sourcePalette[colorIndex] == targetPalette[colorIndex])
                {
                    continue;
                }

                int distance = ColorHelper.RgbDistanceSquared(localColor, sourcePalette[colorIndex]);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestTargetColor = targetPalette[colorIndex];
                }
            }

            if (bestTargetColor.HasValue)
            {
                remappedPalette[localColorIndex] = bestTargetColor.Value;
            }
        }

        return remappedPalette;
    }

    /// <summary>
    /// Reads and converts an RGB555 palette file.
    /// </summary>
    /// <param name="path">The palette file path.</param>
    /// <param name="colorCount">The required number of colors.</param>
    /// <returns>The palette colors in RGB24 format.</returns>
    private static uint[] ReadPaletteFile(string path, int colorCount)
    {
        byte[] data = File.ReadAllBytes(path);
        int expectedSize = colorCount * sizeof(ushort);

        if (data.Length != expectedSize)
        {
            throw new InvalidDataException($"Invalid size of palette file {path}. Expected {expectedSize} bytes, but found {data.Length}.");
        }

        var colors = new uint[colorCount];
        for (int index = 0; index < colors.Length; index++)
        {
            colors[index] = ColorHelper.Rgb555ToRgb24(data.ReadUInt16LE(index * sizeof(ushort)));
        }

        return colors;
    }

    /// <summary>
    /// Loads and returns the blit palette data.
    /// </summary>
    /// <returns>The complete blit palette table.</returns>
    private uint[] GetBlitColors()
    {
        return _blitColors ??= ReadPaletteFile(
            Path.Combine(_palettesDirectory, BlitPaletteName),
            FactionCount * BlitVariantCount * TeamColorCount * BlitColorsPerPalette);
    }

    /// <summary>
    /// Copies a contiguous color range into a new array.
    /// </summary>
    /// <param name="source">The source palette.</param>
    /// <param name="start">The zero-based first color index.</param>
    /// <param name="count">The number of colors to copy.</param>
    /// <returns>The copied color range.</returns>
    private static uint[] CopyColors(uint[] source, int start, int count)
    {
        var colors = new uint[count];
        Array.Copy(source, start, colors, 0, count);
        return colors;
    }

    /// <summary>
    /// Validates a faction identifier used by the palette tables.
    /// </summary>
    /// <param name="faction">The faction identifier to validate.</param>
    private static void ValidateFaction(Faction faction)
    {
        if ((int)faction >= FactionCount)
        {
            throw new ArgumentOutOfRangeException(nameof(faction), "The faction identifier must be from 0 through 2.");
        }
    }

    /// <summary>
    /// Validates a team color identifier.
    /// </summary>
    /// <param name="teamColorId">The team color identifier to validate.</param>
    private static void ValidateTeamColorId(int teamColorId)
    {
        if ((uint)teamColorId >= TeamColorCount)
        {
            throw new ArgumentOutOfRangeException(nameof(teamColorId), "The team color identifier must be from 0 through 7.");
        }
    }

    /// <summary>
    /// Validates a BLIT palette variant identifier.
    /// </summary>
    /// <param name="paletteVariant">The palette variant to validate.</param>
    private static void ValidatePaletteVariant(int paletteVariant)
    {
        if ((uint)paletteVariant >= BlitVariantCount)
        {
            throw new ArgumentOutOfRangeException(nameof(paletteVariant), "The variant identifier must be 0 or 1.");
        }
    }
}
