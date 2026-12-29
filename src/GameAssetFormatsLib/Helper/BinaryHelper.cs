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

namespace GameAssetFormatsLib.Helper;

/// <summary>
/// Provides helper methods for reading binary values from byte arrays.
/// </summary>
public static class BinaryHelper
{
    /// <summary>
    /// Reads a 32-bit unsigned integer in little-endian byte order from the
    /// specified offset in a byte array.
    /// </summary>
    /// <param name="data">The byte array containing the value to read.</param>
    /// <param name="offset">The zero-based offset at which the value begins.</param>
    /// <returns>The 32-bit unsigned integer read from the byte array.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="data"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="offset"/> is negative, or fewer than four bytes are
    /// available at the specified offset.
    /// </exception>
    public static uint ReadUInt32LE(this byte[] data, int offset)
    {
        return BinaryPrimitives.ReadUInt32LittleEndian(GetValueSpan(data, offset, sizeof(uint)));
    }

    /// <summary>
    /// Reads a 32-bit unsigned integer in big-endian byte order from the
    /// specified offset in a byte array.
    /// </summary>
    /// <param name="data">The byte array containing the value to read.</param>
    /// <param name="offset">The zero-based offset at which the value begins.</param>
    /// <returns>The 32-bit unsigned integer read from the byte array.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="data"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="offset"/> is negative, or fewer than four bytes are
    /// available at the specified offset.
    /// </exception>
    public static uint ReadUInt32BE(this byte[] data, int offset)
    {
        return BinaryPrimitives.ReadUInt32BigEndian(GetValueSpan(data, offset, sizeof(uint)));
    }

    /// <summary>
    /// Reads a 32-bit signed integer in little-endian byte order from the
    /// specified offset in a byte array.
    /// </summary>
    /// <param name="data">The byte array containing the value to read.</param>
    /// <param name="offset">The zero-based offset at which the value begins.</param>
    /// <returns>The 32-bit signed integer read from the byte array.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="data"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="offset"/> is negative, or fewer than four bytes are
    /// available at the specified offset.
    /// </exception>
    public static int ReadInt32LE(this byte[] data, int offset)
    {
        return BinaryPrimitives.ReadInt32LittleEndian(GetValueSpan(data, offset, sizeof(int)));
    }

    /// <summary>
    /// Reads a 32-bit signed integer in big-endian byte order from the
    /// specified offset in a byte array.
    /// </summary>
    /// <param name="data">The byte array containing the value to read.</param>
    /// <param name="offset">The zero-based offset at which the value begins.</param>
    /// <returns>The 32-bit signed integer read from the byte array.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="data"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="offset"/> is negative, or fewer than four bytes are
    /// available at the specified offset.
    /// </exception>
    public static int ReadInt32BE(this byte[] data, int offset)
    {
        return BinaryPrimitives.ReadInt32BigEndian(GetValueSpan(data, offset, sizeof(int)));
    }

    /// <summary>
    /// Reads a 16-bit signed integer in little-endian byte order from the
    /// specified offset in a byte array.
    /// </summary>
    /// <param name="data">The byte array containing the value to read.</param>
    /// <param name="offset">The zero-based offset at which the value begins.</param>
    /// <returns>The 16-bit signed integer read from the byte array.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="data"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="offset"/> is negative, or fewer than two bytes are
    /// available at the specified offset.
    /// </exception>
    public static short ReadInt16LE(this byte[] data, int offset)
    {
        return BinaryPrimitives.ReadInt16LittleEndian(GetValueSpan(data, offset, sizeof(short)));
    }

    /// <summary>
    /// Reads a 16-bit signed integer in big-endian byte order from the
    /// specified offset in a byte array.
    /// </summary>
    /// <param name="data">The byte array containing the value to read.</param>
    /// <param name="offset">The zero-based offset at which the value begins.</param>
    /// <returns>The 16-bit signed integer read from the byte array.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="data"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="offset"/> is negative, or fewer than two bytes are
    /// available at the specified offset.
    /// </exception>
    public static short ReadInt16BE(this byte[] data, int offset)
    {
        return BinaryPrimitives.ReadInt16BigEndian(GetValueSpan(data, offset, sizeof(short)));
    }

    /// <summary>
    /// Reads a 16-bit unsigned integer in little-endian byte order from the
    /// specified offset in a byte array.
    /// </summary>
    /// <param name="data">The byte array containing the value to read.</param>
    /// <param name="offset">The zero-based offset at which the value begins.</param>
    /// <returns>The 16-bit unsigned integer read from the byte array.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="data"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="offset"/> is negative, or fewer than two bytes are
    /// available at the specified offset.
    /// </exception>
    public static ushort ReadUInt16LE(this byte[] data, int offset)
    {
        return BinaryPrimitives.ReadUInt16LittleEndian(GetValueSpan(data, offset, sizeof(ushort)));
    }

    /// <summary>
    /// Reads a 16-bit unsigned integer in big-endian byte order from the
    /// specified offset in a byte array.
    /// </summary>
    /// <param name="data">The byte array containing the value to read.</param>
    /// <param name="offset">The zero-based offset at which the value begins.</param>
    /// <returns>The 16-bit unsigned integer read from the byte array.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="data"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="offset"/> is negative, or fewer than two bytes are
    /// available at the specified offset.
    /// </exception>
    public static ushort ReadUInt16BE(this byte[] data, int offset)
    {
        return BinaryPrimitives.ReadUInt16BigEndian(GetValueSpan(data, offset, sizeof(ushort)));
    }

    /// <summary>
    /// Gets a validated span containing one binary value.
    /// </summary>
    /// <param name="data">The source byte array.</param>
    /// <param name="offset">The zero-based value offset.</param>
    /// <param name="valueSize">The number of bytes in the value.</param>
    /// <returns>A read-only span containing the requested bytes.</returns>
    private static ReadOnlySpan<byte> GetValueSpan(byte[] data, int offset, int valueSize)
    {
        ArgumentNullException.ThrowIfNull(data);

        if ((offset < 0) || (offset > data.Length - valueSize))
        {
            throw new ArgumentOutOfRangeException(nameof(offset), "Offset is out of range for the provided data array.");
        }

        return data.AsSpan(offset, valueSize);
    }
}
