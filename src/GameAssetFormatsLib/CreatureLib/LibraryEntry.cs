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
/// Represents an entry in a creature library.
/// </summary>
public sealed class LibraryEntry
{
    private const uint EntryMagic = 0x4B324352;
    private const ushort BitmapMagic = 0x424D;
    private const int BitmapHeaderSize = 54;
    private const uint BitmapInfoHeaderSize = 40;
    private const ushort SupportedBitmapBitCount = 8;
    private const int EditorMetadataSize = 6;

    private readonly List<LibraryEntryProperty> _properties = [];
    private byte[] _defaultMetadata = [];
    private byte[] _editorMetadata = [];

    /// <summary>
    /// Initializes an empty creature library entry.
    /// </summary>
    public LibraryEntry()
    {
        Properties = _properties.AsReadOnly();
    }

    /// <summary>
    /// Gets the creature identifier.
    /// </summary>
    public byte Id
    {
        get; private set;
    }

    /// <summary>
    /// Gets the optional flag stored for this creature type.
    /// The exact editor semantics of this flag are unknown.
    /// </summary>
    public bool IsOptional
    {
        get; private set;
    }

    /// <summary>
    /// Gets the creature name.
    /// </summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the creature image, or <see langword="null"/> if the entry has no image.
    /// </summary>
    public Image? Image
    {
        get; private set;
    }

    /// <summary>
    /// Gets the default type-specific CPLC metadata.
    /// </summary>
    public ReadOnlyMemory<byte> DefaultMetadata => _defaultMetadata;

    /// <summary>
    /// Gets the six editor-specific metadata bytes stored after the CPLC defaults.
    /// </summary>
    public ReadOnlyMemory<byte> EditorMetadata => _editorMetadata;

    /// <summary>
    /// Gets the property descriptors for the type-specific CPLC metadata.
    /// </summary>
    public IReadOnlyList<LibraryEntryProperty> Properties
    {
        get;
    }

    /// <summary>
    /// Reads an entry from raw creature library data.
    /// </summary>
    /// <param name="data">The raw creature library data.</param>
    /// <param name="position">The position at which the entry begins.</param>
    /// <returns>The position immediately after the entry.</returns>
    /// <exception cref="InvalidDataException">
    /// The entry or its embedded bitmap is invalid or unsupported.
    /// </exception>
    public int ReadLibraryEntry(byte[] data, int position)
    {
        ArgumentNullException.ThrowIfNull(data);
        _properties.Clear();
        _defaultMetadata = [];
        _editorMetadata = [];
        Image = null;

        int entryStart = position;
        if (position < 0 || position > data.Length - sizeof(uint))
        {
            throw new InvalidDataException($"Incomplete entry at position {entryStart}.");
        }

        if (data.ReadUInt32BE(position) != EntryMagic)
        {
            throw new InvalidDataException($"Missing magic number at entry start (position {entryStart}).");
        }

        position += sizeof(uint);

        if (position > data.Length - 2)
        {
            throw new InvalidDataException($"Incomplete entry header at position {entryStart}.");
        }

        Id = data[position];
        position++;

        IsOptional = data[position] != 0;
        position++;

        Name = StringHelper.ReadPascalString(data, ref position);
        if (position > data.Length - sizeof(ushort))
        {
            throw new InvalidDataException($"Entry {Id} has no CPLC metadata length.");
        }

        ushort metadataLength = data.ReadUInt16LE(position);
        position += sizeof(ushort);

        int storedMetadataLength = metadataLength + EditorMetadataSize;
        if (position > data.Length - storedMetadataLength)
        {
            throw new InvalidDataException($"Entry {Id} has incomplete metadata.");
        }

        _defaultMetadata = data[position..(position + metadataLength)];
        position += metadataLength;
        _editorMetadata = data[position..(position + EditorMetadataSize)];
        position += EditorMetadataSize;

        if (position > data.Length - sizeof(ushort))
        {
            throw new InvalidDataException($"Entry {Id} has no property count.");
        }

        ushort propertyCount = data.ReadUInt16LE(position);
        position += sizeof(ushort);

        for (int index = 0; index < propertyCount; index++)
        {
            var property = new LibraryEntryProperty();
            position = property.ReadProperty(data, position);

            if (property.ValueSize == 0 || property.Offset + property.ValueSize > metadataLength)
            {
                throw new InvalidDataException(
                    $"Property {property.Name} exceeds the CPLC metadata of entry {Id}.");
            }

            _properties.Add(property);
        }

        if ((uint)position >= (uint)data.Length)
        {
            throw new InvalidDataException($"Entry {Id} has no bitmap flag.");
        }

        bool hasBitmap = data[position] != 0;
        position++;

        if (hasBitmap)
        {
            position = ParseBitmap(data, position);
        }

        return position;
    }

    /// <summary>
    /// Reads an embedded 8-bit uncompressed BMP image.
    /// </summary>
    private int ParseBitmap(byte[] data, int position)
    {
        int bitmapStart = position;
        if (position < 0 || position > data.Length - BitmapHeaderSize)
        {
            throw new InvalidDataException($"Incomplete BMP header at position {position}.");
        }

        if (data.ReadUInt16BE(position) != BitmapMagic)
        {
            throw new InvalidDataException($"Missing magic number at BMP start (position {position}).");
        }

        uint fileSize = data.ReadUInt32LE(position + 2);
        uint pixelDataOffset = data.ReadUInt32LE(position + 10);
        uint infoHeaderSize = data.ReadUInt32LE(position + 14);
        uint widthValue = data.ReadUInt32LE(position + 18);
        int signedHeight = data.ReadInt32LE(position + 22);
        ushort planes = data.ReadUInt16LE(position + 26);
        ushort bitCount = data.ReadUInt16LE(position + 28);
        uint compression = data.ReadUInt32LE(position + 30);
        uint imageSizeValue = data.ReadUInt32LE(position + 34);
        uint colorsUsedValue = data.ReadUInt32LE(position + 46);

        if (infoHeaderSize != BitmapInfoHeaderSize)
        {
            throw new InvalidDataException($"Invalid bitmap info header size: {infoHeaderSize}.");
        }

        if (planes != 1)
        {
            throw new InvalidDataException($"Invalid BMP plane count: {planes}.");
        }

        if (bitCount != SupportedBitmapBitCount)
        {
            throw new InvalidDataException($"Unsupported BMP bitmap bit count: {bitCount}.");
        }

        if (compression != 0)
        {
            throw new InvalidDataException($"Unsupported bitmap compression: {compression}.");
        }

        if (widthValue == 0 || widthValue > int.MaxValue)
        {
            throw new InvalidDataException($"Invalid BMP width: {widthValue}.");
        }

        if (signedHeight == 0 || signedHeight == int.MinValue)
        {
            throw new InvalidDataException($"Invalid BMP height: {signedHeight}.");
        }

        int width = (int)widthValue;
        int height = Math.Abs(signedHeight);
        long rowWidthValue = ((long)width + 3) / 4 * 4;
        long expectedImageSize = rowWidthValue * height;

        if (expectedImageSize != imageSizeValue)
        {
            throw new InvalidDataException(
                $"Invalid BMP bitmap size: width = {width}, height = {signedHeight}, bitmap size = {imageSizeValue}.");
        }

        if (rowWidthValue > int.MaxValue || imageSizeValue > int.MaxValue)
        {
            throw new InvalidDataException("The BMP image is too large.");
        }

        uint colorsUsed = colorsUsedValue == 0
            ? 1u << SupportedBitmapBitCount
            : colorsUsedValue;

        if (colorsUsed > Image.PaletteSize)
        {
            throw new InvalidDataException($"The BMP palette contains too many colors: {colorsUsed}.");
        }

        position += BitmapHeaderSize;

        var image = new Image(width, height);
        for (int paletteIndex = 0; paletteIndex < colorsUsed; paletteIndex++)
        {
            uint rgb = data.ReadUInt32LE(position) & 0x00FFFFFF;
            uint alpha = paletteIndex == 0 ? 0u : 0xFF000000;

            image.Palette[paletteIndex] = alpha | rgb;
            position += sizeof(uint);
        }

        if (position != bitmapStart + pixelDataOffset)
        {
            throw new InvalidDataException("Invalid BMP palette and header size.");
        }

        int rowWidth = (int)rowWidthValue;
        int imageSize = (int)imageSizeValue;
        if (position > data.Length - imageSize)
        {
            throw new InvalidDataException("The BMP pixel data is incomplete.");
        }

        for (int row = 0; row < height; row++)
        {
            int sourceRow = signedHeight > 0 ? height - row - 1 : row;
            int sourceOffset = position + sourceRow * rowWidth;

            for (int column = 0; column < width; column++)
            {
                byte paletteIndex = data[sourceOffset + column];
                if (paletteIndex >= colorsUsed)
                {
                    throw new InvalidDataException(
                        $"Pixel refers to missing palette index {paletteIndex}.");
                }

                image.SetPixel(column, row, paletteIndex);
            }
        }

        Image = image;
        position += imageSize;

        if (position != bitmapStart + fileSize)
        {
            throw new InvalidDataException($"Invalid BMP file size: {fileSize}.");
        }

        return position;
    }
}
