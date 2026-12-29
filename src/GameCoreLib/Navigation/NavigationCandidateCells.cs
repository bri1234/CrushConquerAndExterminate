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

namespace GameCoreLib.Navigation;

/// <summary>
/// Creates the deterministic order in which nearby map cells are considered.
/// </summary>
internal static class NavigationCandidateCells
{
    /// <summary>
    /// Creates every map cell ordered by squared distance, row, and column.
    /// </summary>
    /// <param name="map">The map defining all candidate cells.</param>
    /// <param name="requestedCell">The cell used for distance sorting.</param>
    /// <returns>The stable candidate order.</returns>
    internal static Point[] CreateSequence(GameMap map, Point requestedCell)
    {
        ArgumentNullException.ThrowIfNull(map);
        return CreateSequence(
            map,
            requestedCell,
            new Rectangle(0, 0, map.WidthInTiles, map.HeightInTiles));
    }

    /// <summary>
    /// Creates the cells around one center ordered by squared distance, row, and column.
    /// </summary>
    /// <param name="map">The map clipping the searched area.</param>
    /// <param name="requestedCell">The center used for distance sorting.</param>
    /// <param name="maximumRadiusInTiles">The non-negative search radius in cells.</param>
    /// <returns>The stable candidate order.</returns>
    internal static Point[] CreateSequence(
        GameMap map,
        Point requestedCell,
        int maximumRadiusInTiles)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumRadiusInTiles);
        int left = Math.Max(0, requestedCell.X - maximumRadiusInTiles);
        int top = Math.Max(0, requestedCell.Y - maximumRadiusInTiles);
        int right = Math.Min(map.WidthInTiles, requestedCell.X + maximumRadiusInTiles + 1);
        int bottom = Math.Min(map.HeightInTiles, requestedCell.Y + maximumRadiusInTiles + 1);
        return CreateSequence(
            map,
            requestedCell,
            new Rectangle(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top)));
    }

    /// <summary>
    /// Creates the cells of one map area ordered by squared distance, row, and column.
    /// </summary>
    /// <param name="map">The map containing the area.</param>
    /// <param name="requestedCell">The center used for distance sorting.</param>
    /// <param name="area">The already clipped area of candidate cells.</param>
    /// <returns>The stable candidate order.</returns>
    private static Point[] CreateSequence(GameMap map, Point requestedCell, Rectangle area)
    {
        var candidates = new Point[checked(area.Width * area.Height)];
        int index = 0;
        for (int row = area.Top; row < area.Bottom; row++)
        {
            for (int column = area.Left; column < area.Right; column++)
            {
                candidates[index++] = new Point(column, row);
            }
        }

        Array.Sort(candidates, (first, second) => Compare(first, second, requestedCell));
        return candidates;
    }

    /// <summary>
    /// Compares two candidate cells in the deterministic search order.
    /// </summary>
    /// <param name="first">The first candidate.</param>
    /// <param name="second">The second candidate.</param>
    /// <param name="requestedCell">The requested center cell.</param>
    /// <returns>A signed value describing the stable candidate order.</returns>
    private static int Compare(Point first, Point second, Point requestedCell)
    {
        int distanceComparison = GetSquaredDistance(first, requestedCell)
            .CompareTo(GetSquaredDistance(second, requestedCell));
        if (distanceComparison != 0)
        {
            return distanceComparison;
        }

        int rowComparison = first.Y.CompareTo(second.Y);
        return rowComparison != 0 ? rowComparison : first.X.CompareTo(second.X);
    }

    /// <summary>
    /// Gets a stable squared cell distance without floating-point arithmetic.
    /// </summary>
    /// <param name="first">The first cell.</param>
    /// <param name="second">The second cell.</param>
    /// <returns>The squared Euclidean distance.</returns>
    private static long GetSquaredDistance(Point first, Point second)
    {
        long dx = (long)first.X - second.X;
        long dy = (long)first.Y - second.Y;
        return dx * dx + dy * dy;
    }
}
