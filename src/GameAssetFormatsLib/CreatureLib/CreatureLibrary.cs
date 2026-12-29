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

namespace GameAssetFormatsLib.CreatureLib;

/// <summary>
/// Represents the contents of a creature library.
/// </summary>
public sealed class CreatureLibrary
{
    private const uint FileMagic = 0x4B32434C;
    private const int HeaderSize = sizeof(uint) + sizeof(ushort);

    private readonly Dictionary<byte, LibraryEntry> _entries = [];

    /// <summary>
    /// Initializes an empty creature library.
    /// </summary>
    public CreatureLibrary()
    {
        EntryList = new System.Collections.ObjectModel.ReadOnlyDictionary<byte, LibraryEntry>(_entries);
    }

    /// <summary>
    /// Gets the library entries indexed by creature identifier.
    /// </summary>
    public IReadOnlyDictionary<byte, LibraryEntry> EntryList
    {
        get;
    }

    /// <summary>
    /// Reads a creature library file.
    /// </summary>
    /// <param name="fileName">The path of the creature library file.</param>
    /// <exception cref="ArgumentException">
    /// <paramref name="fileName"/> is empty.
    /// </exception>
    /// <exception cref="IOException">
    /// The file cannot be read.
    /// </exception>
    /// <exception cref="InvalidDataException">
    /// The file does not contain a valid creature library.
    /// </exception>
    public void ReadLibraryFile(string fileName)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileName);

        byte[] data = File.ReadAllBytes(fileName);
        Dictionary<byte, LibraryEntry> entries = ReadLibraryEntries(data);

        _entries.Clear();
        foreach ((byte id, LibraryEntry entry) in entries)
        {
            _entries.Add(id, entry);
        }
    }

    /// <summary>
    /// Parses and validates all entries in a creature library buffer.
    /// </summary>
    /// <param name="data">The complete creature library data.</param>
    /// <returns>The parsed entries indexed by creature identifier.</returns>
    private static Dictionary<byte, LibraryEntry> ReadLibraryEntries(byte[] data)
    {
        if (data.Length < HeaderSize)
        {
            throw new InvalidDataException("The creature library header is incomplete.");
        }

        if (data.ReadUInt32BE(0) != FileMagic)
        {
            throw new InvalidDataException("Missing magic number at file start.");
        }

        ushort entryCount = data.ReadUInt16LE(sizeof(uint));
        int position = HeaderSize;

        var entries = new Dictionary<byte, LibraryEntry>();

        for (int index = 0; index < entryCount; index++)
        {
            var entry = new LibraryEntry();
            position = entry.ReadLibraryEntry(data, position);
            if (!entries.TryAdd(entry.Id, entry))
            {
                throw new InvalidDataException($"Duplicate creature identifier {entry.Id}.");
            }
        }

        if (position != data.Length)
        {
            throw new InvalidDataException($"The creature library contains {data.Length - position} trailing bytes.");
        }

        return entries;
    }
}
