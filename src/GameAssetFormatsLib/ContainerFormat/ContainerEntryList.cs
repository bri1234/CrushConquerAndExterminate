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

namespace GameAssetFormatsLib.ContainerFormat;

/// <summary>
/// Represents a list of entries of the same type within a container.
/// </summary>
/// <param name="type">The type identifier shared by the entries in the list, such as <c>MOBD</c>.</param>
/// <param name="index">The zero-based index of the entry list within the container.</param>
/// <param name="containerOffset">The byte offset at which the entry list begins in the container.</param>
public class ContainerEntryList(string type, int index, int containerOffset)
{
    /// <summary>
    /// type of file, e.g. MOBD
    /// </summary>
    public string Type { get; } = type;

    /// <summary>
    /// index of the file (some files can be missing)
    /// </summary>
    public int Index { get; } = index;

    /// <summary>
    /// the offset of this data file in the container
    /// </summary>
    public int ContainerOffset { get; } = containerOffset;

    private readonly List<ContainerEntry> _entries = [];

    /// <summary>
    /// List of container entries.
    /// </summary>
    public IReadOnlyList<ContainerEntry> Entries => _entries;

    /// <summary>
    /// Reads the entry offsets from this list and copies the corresponding
    /// entry data from the uncompressed container data.
    /// </summary>
    /// <param name="uncompressedData">The complete uncompressed container data.</param>
    /// <param name="entryListDataLength">Length of this entry list in bytes.</param>
    /// <param name="firstEntryListContainerOffset">
    /// Container offset at which the first entry list starts.
    /// </param>
    public void ReadEntryList(byte[] uncompressedData, int entryListDataLength, int firstEntryListContainerOffset)
    {
        _entries.Clear();

        if ((entryListDataLength < 0) || (entryListDataLength % sizeof(uint) != 0))
        {
            throw new InvalidDataException($"Cannot read entry list: invalid data length {entryListDataLength}.");
        }

        var entryOffsets = new List<(int Index, int ContainerOffset)>();

        // Read the container offset of each entry.
        int entryCount = entryListDataLength / sizeof(uint);
        for (int index = 0; index < entryCount; index++)
        {
            int offsetPosition = ContainerOffset + index * sizeof(uint);
            int entryContainerOffset = (int)uncompressedData.ReadUInt32LE(offsetPosition);

            // An offset of zero marks a removed entry.
            if (entryContainerOffset == 0)
            {
                continue;
            }

            entryOffsets.Add((index, entryContainerOffset));
        }

        // Calculate each entry's length and copy its data from the container.
        for (int index = 0; index < entryOffsets.Count; index++)
        {
            (int entryIndex, int entryContainerOffset) = entryOffsets[index];

            int nextOffset = (index < entryOffsets.Count - 1) ? entryOffsets[index + 1].ContainerOffset : firstEntryListContainerOffset;
            int entryDataLength = nextOffset - entryContainerOffset;

            if ((entryDataLength < 0) || (nextOffset > uncompressedData.Length))
            {
                throw new InvalidDataException($"Cannot read entry {entryIndex}: invalid data range {entryContainerOffset} .. {nextOffset}.");
            }

            byte[] entryData = uncompressedData[entryContainerOffset..nextOffset];

            ContainerEntry entry = new(entryIndex, entryContainerOffset, entryData, entryIndex.ToString());
            _entries.Add(entry);
        }
    }
}
