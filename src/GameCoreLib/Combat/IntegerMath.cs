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

namespace GameCoreLib.Combat;

/// <summary>
/// Provides the integer arithmetic the combat simulation needs.
/// </summary>
internal static class IntegerMath
{
    /// <summary>
    /// Calculates the largest integer whose square does not exceed a value.
    /// </summary>
    /// <param name="value">The non-negative value to take the root of.</param>
    /// <returns>The floor of the square root.</returns>
    internal static long Sqrt(long value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        if (value < 2)
        {
            return value;
        }

        // Restoring bitwise square root: the result is built one bit at a time, starting at
        // the highest power of four that does not exceed the value.
        long remainder = value;
        long root = 0;
        long bit = 1L << 62;
        while (bit > remainder)
        {
            bit >>= 2;
        }

        while (bit != 0)
        {
            if (remainder >= root + bit)
            {
                remainder -= root + bit;
                root = (root >> 1) + bit;
            }
            else
            {
                root >>= 1;
            }

            bit >>= 2;
        }

        return root;
    }
}
