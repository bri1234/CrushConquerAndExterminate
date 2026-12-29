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

namespace GameCoreLib.Numerics;

/// <summary>Converts between deterministic vectors and eight-bit clockwise angles.</summary>
internal static class KkndDirectionAngle
{
    private const int VectorScale = 1_000_000;

    private static readonly byte[] ArctangentTable =
    [
        0x00, 0x00, 0x01, 0x01, 0x02, 0x03, 0x03, 0x04,
        0x05, 0x05, 0x06, 0x06, 0x07, 0x08, 0x08, 0x09,
        0x09, 0x0A, 0x0B, 0x0B, 0x0C, 0x0C, 0x0D, 0x0E,
        0x0E, 0x0F, 0x0F, 0x10, 0x10, 0x11, 0x11, 0x12,
        0x12, 0x13, 0x13, 0x14, 0x14, 0x15, 0x15, 0x16,
        0x16, 0x17, 0x17, 0x18, 0x18, 0x18, 0x19, 0x19,
        0x1A, 0x1A, 0x1B, 0x1B, 0x1B, 0x1C, 0x1C, 0x1C,
        0x1D, 0x1D, 0x1D, 0x1E, 0x1E, 0x1F, 0x1F, 0x1F,
        0x20,
    ];

    /// <summary>
    /// The sine of the angle units zero through sixty-four, scaled by
    /// <see cref="VectorScale"/>.
    /// </summary>
    private static readonly int[] SineTable =
    [
        0, 24_541, 49_068, 73_565, 98_017, 122_411, 146_730, 170_962,
        195_090, 219_101, 242_980, 266_713, 290_285, 313_682, 336_890, 359_895,
        382_683, 405_241, 427_555, 449_611, 471_397, 492_898, 514_103, 534_998,
        555_570, 575_808, 595_699, 615_232, 634_393, 653_173, 671_559, 689_541,
        707_107, 724_247, 740_951, 757_209, 773_010, 788_346, 803_208, 817_585,
        831_470, 844_854, 857_729, 870_087, 881_921, 893_224, 903_989, 914_210,
        923_880, 932_993, 941_544, 949_528, 956_940, 963_776, 970_031, 975_702,
        980_785, 985_278, 989_177, 992_480, 995_185, 997_290, 998_795, 999_699,
        VectorScale,
    ];

    /// <summary>Gets the 256-step angle for a non-zero vector.</summary>
    /// <param name="x">The deterministic horizontal component.</param>
    /// <param name="y">The deterministic vertical component.</param>
    /// <param name="fallback">The angle returned for a zero vector.</param>
    /// <returns>A clockwise angle where zero is north and 64 is east.</returns>
    internal static byte FromVector(long x, long y, byte fallback)
    {
        if (x == 0 && y == 0)
        {
            return fallback;
        }

        Int128 absoluteX = x < 0 ? -(Int128)x : x;
        Int128 absoluteY = y < 0 ? -(Int128)y : y;
        if (x >= 0)
        {
            if (y >= 0)
            {
                return absoluteX < absoluteY
                    ? checked((byte)(0x80 - LookupAcuteAngle(absoluteX, absoluteY)))
                    : checked((byte)(0x40 + LookupAcuteAngle(absoluteY, absoluteX)));
            }

            return absoluteY < absoluteX
                ? checked((byte)(0x40 - LookupAcuteAngle(absoluteY, absoluteX)))
                : LookupAcuteAngle(absoluteX, absoluteY);
        }

        if (y >= 0)
        {
            return absoluteY <= absoluteX
                ? checked((byte)(0xC0 - LookupAcuteAngle(absoluteY, absoluteX)))
                : checked((byte)(0x80 + LookupAcuteAngle(absoluteX, absoluteY)));
        }

        return absoluteX < absoluteY
            ? checked((byte)(0xFF - LookupAcuteAngle(absoluteX, absoluteY)))
            : checked((byte)(0xC0 + LookupAcuteAngle(absoluteY, absoluteX)));
    }

    /// <summary>
    /// Converts an eight-way direction slot to its canonical angle.
    /// </summary>
    /// <param name="direction">The zero-based clockwise direction slot.</param>
    /// <returns>The canonical angle.</returns>
    internal static byte FromEightDirection(int direction)
    {
        int normalized = ((direction % 8) + 8) % 8;
        return checked((byte)(normalized << 5));
    }

    /// <summary>
    /// Rounds an angle to the nearest sixteen-way direction slot.
    /// </summary>
    /// <param name="angle">The clockwise angle.</param>
    /// <returns>The zero-based clockwise direction slot.</returns>
    internal static int ToSixteenDirection(byte angle) => ((angle + 0x08) >> 4) & 15;

    /// <summary>
    /// Rounds an angle to the nearest eight-way direction slot.
    /// </summary>
    /// <param name="angle">The clockwise angle.</param>
    /// <returns>The zero-based clockwise direction slot.</returns>
    internal static int ToEightDirection(byte angle) => ((angle + 0x10) >> 5) & 7;

    /// <summary>
    /// Gets the sine of one clockwise angle, scaled by <see cref="VectorScale"/>.
    /// </summary>
    /// <param name="angle">The clockwise angle.</param>
    /// <returns>The scaled sine, between minus and plus <see cref="VectorScale"/>.</returns>
    private static int Sine(byte angle) => angle switch
    {
        <= 0x40 => SineTable[angle],
        <= 0x80 => SineTable[0x80 - angle],
        <= 0xC0 => -SineTable[angle - 0x80],
        _ => -SineTable[0x100 - angle],
    };

    /// <summary>
    /// Gets the movement vector of one angle scaled to the supplied step length.
    /// </summary>
    /// <param name="angle">The clockwise angle travelled along.</param>
    /// <param name="step">The non-negative fixed-point step length.</param>
    /// <returns>The deterministic movement components of one step.</returns>
    /// <remarks>
    /// The step follows the angle itself and is not reduced to one of the sixteen drawn
    /// directions. Travelling along a rounded direction leaves the straight line to the
    /// waypoint, which turns the bearing back and forth across a sixteen-way boundary and makes
    /// the sprite of a diagonally flying aircraft flip direction every tick.
    /// </remarks>
    internal static (long X, long Y) ScaleToStep(byte angle, long step)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(step);
        int directionX = Sine(angle);
        int directionY = -Sine((byte)(angle + 0x40));
        return (
            (long)((Int128)directionX * step / VectorScale),
            (long)((Int128)directionY * step / VectorScale));
    }

    /// <summary>Looks up an acute angle from the integer arctangent table.</summary>
    /// <param name="minorComponent">The non-negative smaller vector component.</param>
    /// <param name="majorComponent">The positive larger vector component.</param>
    /// <returns>The angle from zero through 32.</returns>
    private static byte LookupAcuteAngle(Int128 minorComponent, Int128 majorComponent)
    {
        int index = checked((int)(minorComponent * 64 / majorComponent));
        return ArctangentTable[index];
    }
}
