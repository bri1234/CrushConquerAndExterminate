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
using System.Text;
using GameAssetFormatsLib.ContainerFormat;
using GameAssetFormatsLib.Helper;

namespace GameAssetFormatsLib.BlitFormat;

/// <summary>
/// Reads one BLIT bitmap collection from a compressed KKND2 container.
/// </summary>
public sealed class BlitCollection
{
    private const int HeaderSize = 16;
    private const int ImageHeaderSize = 16;
    private const int PaletteEntryCount = 256;
    private const int MaximumImageDimension = 4096;
    private const int MaximumEntryCount = 65536;
    private const string BlitExportType = "BLIT";
    private const string BlitHandlerType = "8TLB";

    private readonly List<BlitImage> _images;

    /// <summary>
    /// Initializes a decoded BLIT collection.
    /// </summary>
    /// <param name="images">The decoded images in source order.</param>
    private BlitCollection(List<BlitImage> images)
    {
        _images = images;
    }

    /// <summary>
    /// Gets all decoded images in their original collection order.
    /// </summary>
    public IReadOnlyList<BlitImage> Images => _images;

    /// <summary>
    /// Loads and decompresses a BPK file and reads one of its BLIT slots.
    /// </summary>
    /// <param name="containerFilePath">The compressed BPK file path.</param>
    /// <param name="collectionIndex">The zero-based BLIT slot index.</param>
    /// <returns>The decoded BLIT collection.</returns>
    public static BlitCollection Load(string containerFilePath, int collectionIndex)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(containerFilePath);
        ArgumentOutOfRangeException.ThrowIfNegative(collectionIndex);
        byte[] data = FileDecompression.LoadAndUncompressFile(containerFilePath);
        return ReadUncompressed(data, collectionIndex);
    }

    /// <summary>
    /// Reads one BLIT slot from already decompressed container data.
    /// </summary>
    /// <param name="data">The complete decompressed container data.</param>
    /// <param name="collectionIndex">The zero-based BLIT slot index.</param>
    /// <returns>The decoded BLIT collection.</returns>
    internal static BlitCollection ReadUncompressed(byte[] data, int collectionIndex)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentOutOfRangeException.ThrowIfNegative(collectionIndex);

        int tableOffset = FindExportTable(data, BlitExportType);
        int pointerOffset = checked(tableOffset + collectionIndex * sizeof(uint));
        int collectionOffset = ReadRequiredPointer(data, pointerOffset, "BLIT collection");
        return ReadCollection(data, collectionOffset);
    }

    /// <summary>
    /// Reads a collection header, palette, and all referenced images.
    /// </summary>
    /// <param name="data">The complete decompressed container data.</param>
    /// <param name="collectionOffset">The absolute collection offset.</param>
    /// <returns>The decoded collection.</returns>
    private static BlitCollection ReadCollection(byte[] data, int collectionOffset)
    {
        EnsureRange(data, collectionOffset, HeaderSize, "BLIT collection header");
        int entryCount = data.ReadInt32LE(collectionOffset);
        if (entryCount is < 0 or > MaximumEntryCount)
        {
            throw new InvalidDataException($"Invalid BLIT entry count {entryCount}.");
        }

        int pointerTableLength = checked(entryCount * sizeof(uint));
        EnsureRange(data, collectionOffset + HeaderSize, pointerTableLength, "BLIT image table");
        int paletteOffset = ReadRequiredPointer(data, collectionOffset + 8, "BLIT palette");
        string handlerType = Encoding.ASCII.GetString(data, collectionOffset + 12, 4);
        if (handlerType != BlitHandlerType)
        {
            throw new InvalidDataException(
                $"Unsupported BLIT handler '{handlerType}' at offset 0x{collectionOffset:X}.");
        }

        uint[] palette = ReadPalette(data, paletteOffset);
        var images = new List<BlitImage>(entryCount);
        for (int index = 0; index < entryCount; index++)
        {
            int imageOffset = ReadRequiredPointer(
                data,
                collectionOffset + HeaderSize + index * sizeof(uint),
                $"BLIT image {index}");
            images.Add(ReadImage(data, imageOffset, index, palette));
        }

        return new BlitCollection(images);
    }

    /// <summary>
    /// Reads and converts the 256-entry RGB555 palette.
    /// </summary>
    /// <param name="data">The complete decompressed container data.</param>
    /// <param name="paletteOffset">The absolute palette offset.</param>
    /// <returns>The palette as opaque RGBA-compatible packed colors.</returns>
    private static uint[] ReadPalette(byte[] data, int paletteOffset)
    {
        EnsureRange(
            data,
            paletteOffset,
            PaletteEntryCount * sizeof(ushort),
            "BLIT palette");
        var palette = new uint[PaletteEntryCount];
        for (int index = 0; index < palette.Length; index++)
        {
            ushort rgb555 = BinaryPrimitives.ReadUInt16LittleEndian(
                data.AsSpan(paletteOffset + index * sizeof(ushort), sizeof(ushort)));
            byte red = ExpandFiveBits((rgb555 >> 10) & 0x1f);
            byte green = ExpandFiveBits((rgb555 >> 5) & 0x1f);
            byte blue = ExpandFiveBits(rgb555 & 0x1f);
            palette[index] = ((uint)red << 16) | ((uint)green << 8) | blue;
        }

        return palette;
    }

    /// <summary>
    /// Reads one indexed image and converts its pixels to RGBA.
    /// </summary>
    /// <param name="data">The complete decompressed container data.</param>
    /// <param name="imageOffset">The absolute image offset.</param>
    /// <param name="index">The original collection index.</param>
    /// <param name="palette">The decoded collection palette.</param>
    /// <returns>The decoded BLIT image.</returns>
    private static BlitImage ReadImage(
        byte[] data,
        int imageOffset,
        int index,
        IReadOnlyList<uint> palette)
    {
        EnsureRange(data, imageOffset, ImageHeaderSize, $"BLIT image {index} header");
        int width = data.ReadInt32LE(imageOffset);
        int height = data.ReadInt32LE(imageOffset + 4);
        int offsetX = data.ReadInt32LE(imageOffset + 8);
        int offsetY = data.ReadInt32LE(imageOffset + 12);
        if (width is <= 0 or > MaximumImageDimension ||
            height is <= 0 or > MaximumImageDimension)
        {
            throw new InvalidDataException(
                $"Invalid BLIT image {index} dimensions {width}x{height}.");
        }

        int pixelCount = checked(width * height);
        int pixelsOffset = checked(imageOffset + ImageHeaderSize);
        EnsureRange(data, pixelsOffset, pixelCount, $"BLIT image {index} pixels");
        var paletteIndices = new byte[pixelCount];
        for (int pixelIndex = 0; pixelIndex < pixelCount; pixelIndex++)
        {
            paletteIndices[pixelIndex] = data[pixelsOffset + pixelIndex];
        }

        return new BlitImage(
            index,
            width,
            height,
            offsetX,
            offsetY,
            paletteIndices,
            palette);
    }

    /// <summary>
    /// Locates the pointer table for one exported container type.
    /// </summary>
    /// <param name="data">The complete decompressed container data.</param>
    /// <param name="exportType">The four-character export type.</param>
    /// <returns>The absolute pointer-table offset.</returns>
    private static int FindExportTable(byte[] data, string exportType)
    {
        int exportDirectoryOffset = ReadRequiredPointer(data, 0, "container export directory");
        for (int position = exportDirectoryOffset; ; position = checked(position + 8))
        {
            EnsureRange(data, position, 8, "container export entry");
            int tableOffset = checked((int)data.ReadUInt32LE(position + 4));
            if (tableOffset == 0)
            {
                break;
            }

            string currentType = Encoding.ASCII.GetString(data, position, 4);
            if (currentType == exportType)
            {
                EnsureRange(data, tableOffset, sizeof(uint), $"{exportType} export table");
                return tableOffset;
            }
        }

        throw new InvalidDataException($"The container does not export '{exportType}'.");
    }

    /// <summary>
    /// Reads and validates a non-null absolute container pointer.
    /// </summary>
    /// <param name="data">The complete decompressed container data.</param>
    /// <param name="pointerOffset">The offset of the pointer field.</param>
    /// <param name="description">A description used in validation errors.</param>
    /// <returns>The validated absolute target offset.</returns>
    private static int ReadRequiredPointer(byte[] data, int pointerOffset, string description)
    {
        EnsureRange(data, pointerOffset, sizeof(uint), description);
        uint pointer = data.ReadUInt32LE(pointerOffset);
        if (pointer == 0 || pointer > int.MaxValue || pointer >= data.Length)
        {
            throw new InvalidDataException(
                $"The {description} pointer 0x{pointer:X8} is outside the container.");
        }

        return (int)pointer;
    }

    /// <summary>
    /// Ensures that a byte range lies inside the container data.
    /// </summary>
    /// <param name="data">The complete decompressed container data.</param>
    /// <param name="offset">The range start offset.</param>
    /// <param name="length">The range length.</param>
    /// <param name="description">A description used in validation errors.</param>
    private static void EnsureRange(byte[] data, int offset, int length, string description)
    {
        if (offset < 0 || length < 0 || offset > data.Length - length)
        {
            throw new InvalidDataException(
                $"The {description} range {offset}..{(long)offset + length} is outside the container.");
        }
    }

    /// <summary>
    /// Expands one five-bit color channel to eight bits.
    /// </summary>
    /// <param name="value">The five-bit channel value.</param>
    /// <returns>The expanded eight-bit value.</returns>
    private static byte ExpandFiveBits(int value) => (byte)((value << 3) | (value >> 2));
}
