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

namespace GameAssetFormatsLib.Helper;

/// <summary>
/// Provides helper methods for reading Pascal strings.
/// </summary>
public static class StringHelper
{
    /// <summary>
    /// Reads an ASCII Pascal string whose length is stored in one byte.
    /// </summary>
    /// <param name="data">The byte array containing the string.</param>
    /// <param name="position">
    /// The position of the length byte. After the method returns, this contains
    /// the position immediately after the string.
    /// </param>
    /// <returns>The decoded string.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="data"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="position"/> is outside the byte array.
    /// </exception>
    /// <exception cref="InvalidDataException">
    /// The string extends beyond the end of the byte array.
    /// </exception>
    public static string ReadPascalString(byte[] data, ref int position)
    {
        ArgumentNullException.ThrowIfNull(data);

        if ((uint)position >= (uint)data.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(position), "The position is outside the provided data array.");
        }

        int length = data[position];
        position++;

        if (length > data.Length - position)
        {
            throw new InvalidDataException("The Pascal string extends beyond the end of the provided data array.");
        }

        string value = Encoding.ASCII.GetString(data, position, length);
        position += length;

        return value;
    }
}
