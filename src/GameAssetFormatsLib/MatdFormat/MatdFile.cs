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

namespace GameAssetFormatsLib.MatdFormat;

/// <summary>
/// Represents the material sequences stored in a MATD container entry.
/// </summary>
public sealed class MatdFile
{
    private readonly List<MatdMaterial> _materials = [];
    private readonly Dictionary<int, MatdMaterial> _materialsByOffset = [];

    /// <summary>
    /// Initializes an empty MATD file.
    /// </summary>
    public MatdFile()
    {
        Materials = _materials.AsReadOnly();
    }

    /// <summary>
    /// Gets the material sequences in file order.
    /// </summary>
    public IReadOnlyList<MatdMaterial> Materials
    {
        get;
    }

    /// <summary>
    /// Gets the MATD export index, or -1 when the data was read directly.
    /// </summary>
    public int EntryIndex { get; private set; } = -1;

    /// <summary>
    /// Gets a material sequence by its byte offset relative to the MATD entry.
    /// </summary>
    public MatdMaterial GetMaterialByOffset(int materialOffset)
    {
        if (!_materialsByOffset.TryGetValue(materialOffset, out MatdMaterial? material))
        {
            throw new ArgumentOutOfRangeException(nameof(materialOffset), $"No MATD material exists at offset {materialOffset}.");
        }

        return material;
    }

    /// <summary>
    /// Reads MATD data from a container entry.
    /// </summary>
    /// <param name="fileData">The raw MATD entry data.</param>
    /// <param name="fileOffset">The offset of the MATD entry in the container.</param>
    public void Read(byte[] fileData, int fileOffset)
    {
        ArgumentNullException.ThrowIfNull(fileData);

        _materials.Clear();
        _materialsByOffset.Clear();
        EntryIndex = -1;

        if (fileData.Length < 3 * sizeof(uint))
        {
            throw new InvalidDataException("The MATD entry is too small to contain a material sequence.");
        }

        int position = 0;
        int firstFramePosition = fileData.Length;
        var framesByPosition = new Dictionary<int, MatdFrame>();

        while (position < firstFramePosition)
        {
            int materialOffset = position;
            uint timingRaw = fileData.ReadUInt32LE(position);
            position += sizeof(uint);

            var frames = new List<MatdFrame>();
            uint framePointer = fileData.ReadUInt32LE(position);
            while (framePointer != 0 && framePointer != uint.MaxValue)
            {
                int framePosition = GetRelativePosition(framePointer, fileOffset, fileData.Length);
                if (framePosition <= materialOffset)
                {
                    throw new InvalidDataException($"Invalid MATD frame pointer: {framePointer}.");
                }

                firstFramePosition = Math.Min(firstFramePosition, framePosition);
                if (!framesByPosition.TryGetValue(framePosition, out MatdFrame? frame))
                {
                    frame = new MatdFrame();
                    frame.Read(fileData, framePosition, fileOffset);
                    framesByPosition.Add(framePosition, frame);
                }

                frames.Add(frame);
                position += sizeof(uint);
                framePointer = fileData.ReadUInt32LE(position);
            }

            if (frames.Count == 0)
            {
                throw new InvalidDataException($"The MATD material at offset {materialOffset} contains no frames.");
            }

            int terminator = unchecked((int)framePointer);
            position += sizeof(uint);
            var material = new MatdMaterial(_materials.Count, materialOffset, fileOffset + materialOffset, timingRaw, terminator, frames);
            _materials.Add(material);
            _materialsByOffset.Add(materialOffset, material);
        }

        if (position != firstFramePosition)
        {
            throw new InvalidDataException("The MATD material sequence table overlaps the frame data.");
        }
    }

    /// <summary>
    /// Loads MATD export index 0 from a compressed asset container.
    /// </summary>
    public static MatdFile ReadFromContainer(string fileName)
    {
        return ReadFromContainer(fileName, 0);
    }

    /// <summary>
    /// Loads one MATD export from a compressed asset container.
    /// </summary>
    public static MatdFile ReadFromContainer(string fileName, int entryIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(entryIndex);

        var container = new Container();
        container.ReadContainerFile(fileName);

        ContainerEntryList? entryList = container.EntryLists.FirstOrDefault(item => item.Type == "MATD");
        ContainerEntry? entry = entryList?.Entries.FirstOrDefault(item => item.Index == entryIndex);
        if (entry is null)
        {
            throw new InvalidDataException($"No MATD entry with index {entryIndex} was found in container {fileName}.");
        }

        return ReadContainerEntry(entry);
    }

    /// <summary>
    /// Loads all available MATD exports from a compressed asset container.
    /// </summary>
    public static IReadOnlyList<MatdFile> ReadAllFromContainer(string fileName)
    {
        var container = new Container();
        container.ReadContainerFile(fileName);

        ContainerEntryList? entryList = container.EntryLists.FirstOrDefault(item => item.Type == "MATD");
        if (entryList is null)
        {
            return Array.Empty<MatdFile>();
        }

        var files = new List<MatdFile>();
        foreach (ContainerEntry entry in entryList.Entries.OrderBy(item => item.Index))
        {
            files.Add(ReadContainerEntry(entry));
        }

        return files.AsReadOnly();
    }

    /// <summary>
    /// Parses a MATD container entry and preserves its export index.
    /// </summary>
    /// <param name="entry">The container entry to parse.</param>
    /// <returns>The parsed MATD file.</returns>
    private static MatdFile ReadContainerEntry(ContainerEntry entry)
    {
        var file = new MatdFile();

        file.Read(entry.Data, entry.ContainerOffset);
        file.EntryIndex = entry.Index;
        return file;
    }

    /// <summary>
    /// Converts and validates an absolute container pointer as an entry-relative position.
    /// </summary>
    /// <param name="pointer">The absolute container pointer.</param>
    /// <param name="fileOffset">The MATD entry offset in the container.</param>
    /// <param name="dataLength">The length of the MATD entry.</param>
    /// <returns>The validated entry-relative position.</returns>
    private static int GetRelativePosition(uint pointer, int fileOffset, int dataLength)
    {
        long position = (long)pointer - fileOffset;
        if (position < 0 || position >= dataLength)
        {
            throw new InvalidDataException($"Invalid MATD pointer: {pointer}.");
        }

        return (int)position;
    }
}
