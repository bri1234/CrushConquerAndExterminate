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

using GameAssetFormatsLib.ContainerFormat;

namespace GameAssetFormatsLib.MobdFormat;

public enum Faction
{
    Remnants = 0,
    Ashborn = 1,
    Mechanoids = 2,
    None = -1
}

/// <summary>
/// Provides format-specific MOBD helper functions.
/// </summary>
public static class MobdHelper
{
    /// <summary>
    /// Identifies a team-color block stored in the local MOBD palette.
    /// </summary>
    public const string LocalTeamPaletteName = "local-team-palette";

    private static readonly Dictionary<int, string> FileStructure = [];

    /// <summary>
    /// Gets the faction identifier associated with a MOBD container index.
    /// </summary>
    public static Faction GetFactionIdFromSpriteIndex(int spriteIndex)
    {
        if (spriteIndex == 23)
        {
            return Faction.Ashborn;
        }

        if (spriteIndex is >= 178 and <= 251)
        {
            return Faction.Remnants;
        }

        if (spriteIndex is >= 26 and <= 96)
        {
            return Faction.Ashborn;
        }

        if (spriteIndex is >= 106 and <= 177)
        {
            return Faction.Mechanoids;
        }

        return Faction.None;
    }

    /// <summary>
    /// Gets the display name of a faction.
    /// </summary>
    public static string GetFactionName(Faction factionId)
    {
        return factionId switch
        {
            Faction.Remnants => "Remnants",
            Faction.Ashborn => "Ashborn",
            Faction.Mechanoids => "Mechanoids",
            _ => ""
        };
    }

    /// <summary>
    /// Gets the external team palette required for a range of pixel indices.
    /// </summary>
    public static string GetRequiredTeamPaletteName(int maxPixelValue, bool has256Colors)
    {
        return has256Colors || maxPixelValue >= 64
            ? UnitsColorPalettes.SpriteBPaletteName
            : UnitsColorPalettes.SpriteTPaletteName;
    }

    /// <summary>
    /// Saves the structure information collected while reading the last MOBD file.
    /// </summary>
    public static void SaveFileStructure(string fileName)
    {
        using var writer = new StreamWriter(fileName);
        foreach (KeyValuePair<int, string> item in FileStructure.OrderBy(item => item.Key))
        {
            writer.WriteLine($"{item.Key:000000} {item.Value}");
        }
    }

    internal static void ClearFileStructure()
    {
        FileStructure.Clear();
    }

    internal static void RecordStructure(int offset, string description)
    {
        FileStructure[offset] = description;
    }
}
