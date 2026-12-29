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

using System.Text;
using GameAssetFormatsLib.Helper;

namespace GameAssetFormatsLib.ContainerFormat;

/// <summary>
/// Represents an asset container and provides access to the entry lists
/// loaded from its compressed container file.
/// </summary>
public class Container
{
    private readonly List<ContainerEntryList> _entryLists = [];

    /// <summary>
    /// List of container entry lists.
    /// </summary>
    public IReadOnlyList<ContainerEntryList> EntryLists => _entryLists;

    /// <summary>
    /// Loads and decompresses a container file, reads its entry-list table,
    /// and populates <see cref="EntryLists"/> with the contained entry lists.
    /// </summary>
    /// <param name="containerFilePath">Path to the compressed container file.</param>
    /// <remarks>
    /// Calling this method replaces all entry lists previously loaded by this instance.
    /// </remarks>
    public void ReadContainerFile(string containerFilePath)
    {
        _entryLists.Clear();

        byte[] uncompressedData = FileDecompression.LoadAndUncompressFile(containerFilePath);

        // get the offset of the entry lists
        int entryListsOffset = (int)uncompressedData.ReadUInt32LE(0);

        int entryListIndex = 0;
        while (true)
        {
            // get entry type and entry list offset
            int entryListPosition = entryListsOffset + entryListIndex * 8;
            string entryType = Encoding.ASCII.GetString(uncompressedData, entryListPosition, 4);
            int entryListOffset = (int)uncompressedData.ReadUInt32LE(entryListPosition + 4);

            // end of entry list reached?
            if (entryListOffset == 0)
            {
                break;
            }

            _entryLists.Add(new ContainerEntryList(entryType, entryListIndex, entryListOffset));
            entryListIndex++;
        }

        // get the offset of the first entry lists
        int firstEntryListOffset = entryListsOffset;
        foreach (ContainerEntryList entryList in _entryLists)
        {
            if (entryList.ContainerOffset < firstEntryListOffset)
            {
                firstEntryListOffset = entryList.ContainerOffset;
            }
        }

        // read entry lists for each entry type
        for (int index = 0; index < _entryLists.Count; index++)
        {
            ContainerEntryList entryList = _entryLists[index];
            int nextOffset = (index < _entryLists.Count - 1) ? _entryLists[index + 1].ContainerOffset : entryListsOffset;
            int entryListDataLength = nextOffset - entryList.ContainerOffset;

            entryList.ReadEntryList(uncompressedData, entryListDataLength, firstEntryListOffset);
        }
    }
}
