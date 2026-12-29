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

using GameCoreLib.Map;

namespace GameCoreLib.Combat;

/// <summary>
/// Converts between the coordinate spaces the combat rules are written in.
/// </summary>
internal static class CombatGeometry
{
    /// <summary>The fraction of a pixel that distance arithmetic works in.</summary>
    internal const int WorldUnitsPerPixel = 256;

    /// <summary>The shift that turns a raw 32.32 pixel value into a world unit.</summary>
    private const int RawToWorldShift = 24;

    /// <summary>The shift that turns a world unit back into whole pixels.</summary>
    private const int WorldToPixelShift = 8;

    /// <summary>
    /// Measures the distance between two positions in whole pixels, rounded down.
    /// </summary>
    /// <param name="from">The first position.</param>
    /// <param name="to">The second position.</param>
    /// <returns>The non-negative distance in pixels.</returns>
    internal static int DistanceInPixels(FixedVector2 from, FixedVector2 to)
    {
        long deltaX = ToWorldUnits(to.X - from.X);
        long deltaY = ToWorldUnits(to.Y - from.Y);
        return (int)(IntegerMath.Sqrt((deltaX * deltaX) + (deltaY * deltaY)) >> WorldToPixelShift);
    }

    /// <summary>
    /// Measures the distance between two positions in world units.
    /// </summary>
    /// <param name="from">The first position.</param>
    /// <param name="to">The second position.</param>
    /// <returns>The non-negative distance in world units.</returns>
    internal static int DistanceInWorldUnits(FixedVector2 from, FixedVector2 to)
    {
        long deltaX = ToWorldUnits(to.X - from.X);
        long deltaY = ToWorldUnits(to.Y - from.Y);
        return (int)IntegerMath.Sqrt((deltaX * deltaX) + (deltaY * deltaY));
    }

    /// <summary>
    /// Moves one position towards another by a fixed step.
    /// </summary>
    /// <param name="from">The current position.</param>
    /// <param name="to">The position being approached.</param>
    /// <param name="stepInWorldUnits">The positive distance to cover in this step.</param>
    /// <param name="distanceInWorldUnits">The precomputed distance between the two positions.</param>
    /// <returns>The position reached after the step.</returns>
    /// <remarks>
    /// The step is scaled in world units rather than in raw fixed-point values, because the
    /// product of two raw coordinates would not fit in a signed 64-bit integer.
    /// </remarks>
    internal static FixedVector2 MoveTowards(
        FixedVector2 from,
        FixedVector2 to,
        int stepInWorldUnits,
        int distanceInWorldUnits)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(stepInWorldUnits);
        if (distanceInWorldUnits <= stepInWorldUnits)
        {
            return to;
        }

        long deltaX = ToWorldUnits(to.X - from.X);
        long deltaY = ToWorldUnits(to.Y - from.Y);
        return FixedVector2.FromRaw(
            from.X.RawValue + FromWorldUnits(deltaX * stepInWorldUnits / distanceInWorldUnits),
            from.Y.RawValue + FromWorldUnits(deltaY * stepInWorldUnits / distanceInWorldUnits));
    }

    /// <summary>
    /// Converts a world-unit distance back into a raw fixed-point value.
    /// </summary>
    /// <param name="worldUnits">The signed distance in world units.</param>
    /// <returns>The raw fixed-point equivalent.</returns>
    internal static long FromWorldUnits(long worldUnits) => worldUnits << RawToWorldShift;

    /// <summary>
    /// Converts a fixed-point pixel distance into the world units distances are measured in.
    /// </summary>
    /// <param name="value">The signed fixed-point value.</param>
    /// <returns>The value in world units.</returns>
    internal static long ToWorldUnits(Fixed64 value) => value.RawValue >> RawToWorldShift;

    /// <summary>
    /// Converts a world position into the tile that contains it.
    /// </summary>
    /// <param name="position">The world position.</param>
    /// <returns>The tile coordinates, which may lie outside the map.</returns>
    internal static Point ToTile(FixedVector2 position) =>
        new(
            (int)Math.Floor(ToPixels(position.X) / (double)MapTile.WidthInPixels),
            (int)Math.Floor(ToPixels(position.Y) / (double)MapTile.HeightInPixels));

    /// <summary>
    /// Converts a fixed-point coordinate into whole pixels, rounded towards negative infinity.
    /// </summary>
    /// <param name="value">The fixed-point coordinate.</param>
    /// <returns>The coordinate in whole pixels.</returns>
    internal static int ToPixels(Fixed64 value) => (int)(value.RawValue >> Fixed64.FractionalBits);
}
