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
using System.Collections.ObjectModel;

namespace GameAssetFormatsLib.CreatureLib;

/// <summary>
/// Represents a property of a creature library entry.
/// </summary>
public sealed class LibraryEntryProperty
{
    private const int DescriptorSize = 12;

    private readonly Dictionary<string, uint> _values = [];
    private byte[] _metadata = [];

    /// <summary>
    /// Initializes an empty creature library property.
    /// </summary>
    public LibraryEntryProperty()
    {
        Values = new ReadOnlyDictionary<string, uint>(_values);
    }

    /// <summary>
    /// Gets the property name.
    /// </summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the named values stored in the property.
    /// </summary>
    public IReadOnlyDictionary<string, uint> Values
    {
        get;
    }

    /// <summary>
    /// Gets the raw 12-byte field descriptor.
    /// </summary>
    public ReadOnlyMemory<byte> Metadata => _metadata;

    /// <summary>
    /// Gets the stored property type in the range 1 through 7.
    /// </summary>
    public byte Type
    {
        get; private set;
    }

    /// <summary>
    /// Gets whether the CPLC field contains a pointer that requires relocation.
    /// </summary>
    public bool RequiresRelocation
    {
        get; private set;
    }

    /// <summary>
    /// Gets the size of the CPLC field in bytes.
    /// </summary>
    public byte ValueSize
    {
        get; private set;
    }

    /// <summary>
    /// Gets the field offset relative to the type-specific CPLC metadata.
    /// </summary>
    public ushort Offset
    {
        get; private set;
    }

    /// <summary>
    /// Gets the stored lower bound or type-specific parameter.
    /// </summary>
    public int Minimum
    {
        get; private set;
    }

    /// <summary>
    /// Gets the stored upper bound or type-specific parameter.
    /// </summary>
    public int Maximum
    {
        get; private set;
    }

    /// <summary>
    /// Reads a property from raw creature library data.
    /// </summary>
    /// <param name="data">The raw creature library data.</param>
    /// <param name="position">The position at which the property begins.</param>
    /// <returns>The position immediately after the property.</returns>
    /// <exception cref="InvalidDataException">
    /// The property type is unknown or the property data is incomplete.
    /// </exception>
    public int ReadProperty(byte[] data, int position)
    {
        ArgumentNullException.ThrowIfNull(data);

        _values.Clear();
        _metadata = [];
        Type = 0;
        RequiresRelocation = false;
        ValueSize = 0;
        Offset = 0;
        Minimum = 0;
        Maximum = 0;

        Name = StringHelper.ReadPascalString(data, ref position);

        if ((uint)position >= (uint)data.Length)
        {
            throw new InvalidDataException($"Property {Name} has no type.");
        }

        Type = data[position];
        position++;

        if (Type is < 1 or > 7)
        {
            throw new InvalidDataException($"Unknown property type {Type} for property {Name}.");
        }

        if (position > data.Length - DescriptorSize - sizeof(ushort))
        {
            throw new InvalidDataException($"Property {Name} has incomplete metadata.");
        }

        _metadata = data[position..(position + DescriptorSize)];
        RequiresRelocation = data[position] switch
        {
            0 => false,
            1 => true,
            _ => throw new InvalidDataException($"Property {Name} has an invalid relocation flag.")
        };
        ValueSize = data[position + 1];
        Offset = data.ReadUInt16LE(position + 2);
        Minimum = data.ReadInt32LE(position + 4);
        Maximum = data.ReadInt32LE(position + 8);
        position += DescriptorSize;

        ushort valueCount = data.ReadUInt16LE(position);
        position += sizeof(ushort);

        for (int index = 0; index < valueCount; index++)
        {
            string valueName = StringHelper.ReadPascalString(data, ref position);
            if (position > data.Length - sizeof(uint))
            {
                throw new InvalidDataException($"Property {Name} has an incomplete named value.");
            }

            uint value = data.ReadUInt32LE(position);
            position += sizeof(uint);

            if (!_values.TryAdd(valueName, value))
            {
                throw new InvalidDataException($"Property {Name} contains duplicate named value {valueName}.");
            }
        }

        return position;
    }
}
