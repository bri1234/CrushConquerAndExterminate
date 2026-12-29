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
using GameAssetFormatsLib.CreatureLib;
using GameAssetFormatsLib.Helper;

namespace GameAssetFormatsLib.CplcFormat;

/// <summary>
/// Represents the spatial objects and control entities stored in a CPLC file.
/// </summary>
/// <remarks>
/// Initializes a CPLC file parser.
/// </remarks>
/// <param name="creatureLibrary">An optional creature library used to resolve entity information.</param>
public sealed class CplcFile(CreatureLibrary? creatureLibrary = null)
{
    private const int HeaderSize = 20;
    private const int EntityMetadataOffset = 32;
    private const int MinimumEntitySize = 52;

    private readonly CreatureLibrary? _creatureLibrary = creatureLibrary;
    private readonly List<CplcEntity> _entities = [];

    /// <summary>
    /// Gets all entities stored in the CPLC file.
    /// </summary>
    public IReadOnlyList<CplcEntity> Entities => _entities;

    /// <summary>
    /// Gets the CPLC export index, or -1 when the data was read directly.
    /// </summary>
    public int EntryIndex { get; private set; } = -1;

    /// <summary>
    /// Reads CPLC data from a container entry.
    /// </summary>
    /// <param name="fileData">The raw CPLC data.</param>
    /// <param name="fileOffset">The offset of the CPLC entry in the container.</param>
    public void Read(byte[] fileData, int fileOffset)
    {
        ArgumentNullException.ThrowIfNull(fileData);

        _entities.Clear();
        EntryIndex = -1;

        if (fileData.Length < HeaderSize)
        {
            throw new InvalidDataException("The CPLC header is incomplete.");
        }

        uint payloadLength = fileData.ReadUInt32LE(0);
        long dataLengthValue = (long)payloadLength + sizeof(uint);
        if ((dataLengthValue < HeaderSize) || (dataLengthValue > fileData.Length))
        {
            throw new InvalidDataException($"Invalid CPLC payload length: {payloadLength}.");
        }

        int dataLength = (int)dataLengthValue;
        int entityPointer = (int)fileData.ReadUInt32LE(4);
        var visitedPositions = new HashSet<int>();
        var entityPositions = new List<int>();

        while (entityPointer != 0)
        {
            int entityPosition = GetRelativePosition(entityPointer, fileOffset, dataLength);
            if (!visitedPositions.Add(entityPosition))
            {
                throw new InvalidDataException($"The CPLC entity list contains a cycle at position {entityPosition}.");
            }

            entityPositions.Add(entityPosition);
            if (entityPosition > dataLength - MinimumEntitySize)
            {
                throw new InvalidDataException($"Invalid CPLC entity position: {entityPosition}.");
            }

            entityPointer = (int)fileData.ReadUInt32LE(entityPosition + 16);
        }

        int[] sortedPositions = [.. entityPositions.Order()];
        var entityEndPositions = new Dictionary<int, int>();
        for (int index = 0; index < sortedPositions.Length; index++)
        {
            int entityPosition = sortedPositions[index];
            int entityEndPosition = index < sortedPositions.Length - 1 ? sortedPositions[index + 1] : dataLength;
            if (entityEndPosition - entityPosition < MinimumEntitySize)
            {
                throw new InvalidDataException($"The CPLC entities at position {entityPosition} overlap.");
            }

            entityEndPositions.Add(entityPosition, entityEndPosition);
        }

        foreach (int entityPosition in entityPositions)
        {
            _entities.Add(ParseEntity(fileData, entityPosition, entityEndPositions[entityPosition]));
        }
    }

    /// <summary>
    /// Loads CPLC export index 0 from a compressed asset container.
    /// </summary>
    /// <param name="fileName">The path of the asset container.</param>
    /// <param name="creatureLibrary">An optional creature library used to resolve entity information.</param>
    /// <returns>The parsed CPLC file.</returns>
    public static CplcFile ReadFromContainer(string fileName, CreatureLibrary? creatureLibrary = null)
    {
        return ReadFromContainer(fileName, 0, creatureLibrary);
    }

    /// <summary>
    /// Loads one CPLC export from a compressed asset container.
    /// </summary>
    /// <param name="fileName">The path of the asset container.</param>
    /// <param name="entryIndex">The CPLC export index.</param>
    /// <param name="creatureLibrary">An optional creature library used to resolve entity information.</param>
    /// <returns>The parsed CPLC file.</returns>
    public static CplcFile ReadFromContainer(string fileName, int entryIndex, CreatureLibrary? creatureLibrary = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(entryIndex);

        var container = new Container();
        container.ReadContainerFile(fileName);

        ContainerEntryList? entryList = container.EntryLists.FirstOrDefault(item => item.Type == "CPLC");
        ContainerEntry? entry = entryList?.Entries.FirstOrDefault(item => item.Index == entryIndex);
        if (entry is null)
        {
            throw new InvalidDataException($"No CPLC entry with index {entryIndex} was found in container {fileName}.");
        }

        return ReadContainerEntry(entry, creatureLibrary);
    }

    /// <summary>
    /// Loads all available CPLC exports from a compressed asset container.
    /// </summary>
    /// <param name="fileName">The path of the asset container.</param>
    /// <param name="creatureLibrary">An optional creature library used to resolve entity information.</param>
    /// <returns>The parsed CPLC files in export-index order.</returns>
    public static IReadOnlyList<CplcFile> ReadAllFromContainer(string fileName, CreatureLibrary? creatureLibrary = null)
    {
        var container = new Container();
        container.ReadContainerFile(fileName);

        ContainerEntryList? entryList = container.EntryLists.FirstOrDefault(item => item.Type == "CPLC");
        if (entryList is null)
        {
            return Array.Empty<CplcFile>();
        }

        var cplcFiles = new List<CplcFile>();
        foreach (ContainerEntry entry in entryList.Entries.OrderBy(item => item.Index))
        {
            cplcFiles.Add(ReadContainerEntry(entry, creatureLibrary));
        }

        return cplcFiles.AsReadOnly();
    }

    /// <summary>
    /// Parses a CPLC container entry and preserves its export index.
    /// </summary>
    /// <param name="entry">The container entry to parse.</param>
    /// <param name="creatureLibrary">The optional library used to resolve entity metadata.</param>
    /// <returns>The parsed CPLC file.</returns>
    private static CplcFile ReadContainerEntry(ContainerEntry entry, CreatureLibrary? creatureLibrary)
    {
        var cplcFile = new CplcFile(creatureLibrary);

        cplcFile.Read(entry.Data, entry.ContainerOffset);
        cplcFile.EntryIndex = entry.Index;
        return cplcFile;
    }

    /// <summary>
    /// Parses one entity and resolves its optional creature-library information.
    /// </summary>
    /// <param name="fileData">The raw CPLC entry data.</param>
    /// <param name="entityPosition">The entity start position relative to the entry.</param>
    /// <param name="entityEndPosition">The exclusive entity end position.</param>
    /// <returns>The parsed entity.</returns>
    private CplcEntity ParseEntity(byte[] fileData, int entityPosition, int entityEndPosition)
    {
        if (entityPosition < HeaderSize)
        {
            throw new InvalidDataException($"Invalid CPLC entity position: {entityPosition}.");
        }

        int id = fileData.ReadInt32LE(entityPosition);
        LibraryEntry? libraryEntry = null;
        if (_creatureLibrary is not null && id is >= byte.MinValue and <= byte.MaxValue)
        {
            _creatureLibrary.EntryList.TryGetValue((byte)id, out libraryEntry);
        }

        var entity = new CplcEntity
        {
            Id = id,
            X = fileData.ReadInt32LE(entityPosition + 4) >> 8,
            Y = fileData.ReadInt32LE(entityPosition + 8) >> 8,
            Z = fileData.ReadInt32LE(entityPosition + 12) >> 8
        };
        int metadataPosition = entityPosition + EntityMetadataOffset;
        int metadataLength = entityEndPosition - metadataPosition;
        if (libraryEntry is not null)
        {
            int logicalMetadataLength = libraryEntry.DefaultMetadata.Length;
            if (logicalMetadataLength > metadataLength)
            {
                throw new InvalidDataException($"The CPLC metadata for entity {id} is incomplete.");
            }

            metadataLength = logicalMetadataLength;
        }

        entity.SetMetadata(fileData.AsSpan(metadataPosition, metadataLength));

        if (libraryEntry is not null)
        {
            entity.IsOptional = libraryEntry.IsOptional;
            entity.Name = libraryEntry.Name;
            entity.Image = libraryEntry.Image;
        }

        return entity;
    }

    /// <summary>
    /// Converts and validates an absolute container pointer as an entry-relative position.
    /// </summary>
    /// <param name="pointer">The absolute container pointer.</param>
    /// <param name="fileOffset">The CPLC entry offset in the container.</param>
    /// <param name="dataLength">The length of the CPLC entry.</param>
    /// <returns>The validated entry-relative position.</returns>
    private static int GetRelativePosition(int pointer, int fileOffset, int dataLength)
    {
        int position = pointer - fileOffset;
        if ((position < 0) || (position >= dataLength))
        {
            throw new InvalidDataException($"Invalid container pointer: {pointer}.");
        }

        return position;
    }
}
