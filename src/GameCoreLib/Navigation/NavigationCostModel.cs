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

namespace GameCoreLib.Navigation;

/// <summary>
/// Provides deterministic eight-direction movement costs shared by path and field searches.
/// </summary>
internal static class NavigationCostModel
{
    internal const int StraightCost = 10;
    internal const int DiagonalCost = 14;

    private static readonly Point[] Offsets =
    [
        new(0, -1),
        new(1, -1),
        new(1, 0),
        new(1, 1),
        new(0, 1),
        new(-1, 1),
        new(-1, 0),
        new(-1, -1),
    ];

    /// <summary>Gets neighbor offsets in stable clockwise order starting at north.</summary>
    internal static ReadOnlySpan<Point> NeighborOffsets => Offsets;

    /// <summary>
    /// Gets the base movement cost of one adjacent offset.
    /// </summary>
    /// <param name="offset">The adjacent movement offset.</param>
    /// <returns>The straight or diagonal movement cost.</returns>
    internal static int GetMovementCost(Point offset)
    {
        if ((offset.X == 0 && Math.Abs(offset.Y) == 1) ||
            (offset.Y == 0 && Math.Abs(offset.X) == 1))
        {
            return StraightCost;
        }

        if (Math.Abs(offset.X) == 1 && Math.Abs(offset.Y) == 1)
        {
            return DiagonalCost;
        }

        throw new ArgumentOutOfRangeException(nameof(offset));
    }

    /// <summary>
    /// Gets the deterministic octile distance between two cells.
    /// </summary>
    /// <param name="first">The first cell.</param>
    /// <param name="second">The second cell.</param>
    /// <returns>The admissible eight-direction distance.</returns>
    internal static int GetOctileDistance(Point first, Point second)
    {
        int dx = Math.Abs(first.X - second.X);
        int dy = Math.Abs(first.Y - second.Y);
        return checked(
            DiagonalCost * Math.Min(dx, dy) + StraightCost * Math.Abs(dx - dy));
    }
}
