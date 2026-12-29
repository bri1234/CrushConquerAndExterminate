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
using GameAssetFormatsLib.Helper;

namespace GameAssetFormatsLib.MobdFormat;

/// <summary>
/// Loads the available MOBD sprite resources from an asset container.
/// </summary>
public static class MobdSpriteList
{
    /// <summary>
    /// Loads all MOBD entries from a compressed asset container.
    /// </summary>
    /// <param name="fileName">The path of the asset container.</param>
    /// <param name="directionCount">
    /// Number of entries in each direction table. MOBD does not store this value, so it must be supplied by the consuming format.
    /// </param>
    public static IReadOnlyList<MobdSprite> ReadSpriteListFromContainer(string fileName, int directionCount = MobdSprite.Kknd2DirectionCount)
    {
        return ReadSpriteListFromContainer(fileName, [directionCount]);
    }

    /// <summary>
    /// Loads all MOBD entries using the supplied direction-table sizes.
    /// </summary>
    /// <param name="fileName">The path of the asset container.</param>
    /// <param name="directionCounts">
    /// Direction-table sizes to recognize, in priority order. MOBD does not store these values.
    /// </param>
    /// <param name="exclude">Optional sprite identifiers to skip before decoding.</param>
    public static IReadOnlyList<MobdSprite> ReadSpriteListFromContainer(
        string fileName,
        IReadOnlyList<int> directionCounts,
        IReadOnlySet<int>? exclude = null)
    {
        int[] validatedDirectionCounts = MobdSprite.ValidateDirectionCounts(directionCounts);
        var container = new Container();
        container.ReadContainerFile(fileName);

        var sprites = new List<MobdSprite>();

        ContainerEntryList? entryList = container.EntryLists.FirstOrDefault(item => item.Type == "MOBD");
        if (entryList is null)
        {
            return sprites.AsReadOnly();
        }

        foreach (ContainerEntry entry in entryList.Entries)
        {
            if (exclude?.Contains(entry.Index) != true)
            {
                sprites.Add(new MobdSprite(entry, validatedDirectionCounts));
            }
        }

        return sprites.AsReadOnly();
    }
}
