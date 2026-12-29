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

using Microsoft.Xna.Framework;

namespace GameApp.GameScreen;

/// <summary>
/// Provides screen- and world-space geometry for drag selection.
/// </summary>
internal static class EntitySelectionRectangle
{
    private const int DragThreshold = 4;

    /// <summary>
    /// Gets whether pointer movement is large enough to count as rectangle selection.
    /// </summary>
    /// <param name="anchor">The gesture start position.</param>
    /// <param name="current">The current gesture position.</param>
    /// <returns>Whether either axis crossed the drag threshold.</returns>
    internal static bool IsDrag(Point anchor, Point current) =>
        Math.Abs(current.X - anchor.X) >= DragThreshold ||
        Math.Abs(current.Y - anchor.Y) >= DragThreshold;

    /// <summary>
    /// Creates a normalized rectangle containing both supplied points.
    /// </summary>
    /// <param name="first">The first inclusive point.</param>
    /// <param name="second">The second inclusive point.</param>
    /// <returns>A positive-size rectangle independent of drag direction.</returns>
    internal static Rectangle CreateInclusiveBounds(Point first, Point second)
    {
        int left = Math.Min(first.X, second.X);
        int top = Math.Min(first.Y, second.Y);
        int right = Math.Max(first.X, second.X);
        int bottom = Math.Max(first.Y, second.Y);
        return new Rectangle(
            left,
            top,
            checked(right - left + 1),
            checked(bottom - top + 1));
    }

    /// <summary>
    /// Restricts a point to the inclusive interior of a positive-size rectangle.
    /// </summary>
    /// <param name="point">The point to restrict.</param>
    /// <param name="bounds">The containing screen bounds.</param>
    /// <returns>The restricted point.</returns>
    internal static Point ClampToBounds(Point point, Rectangle bounds)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(bounds));
        }

        return new Point(
            Math.Clamp(point.X, bounds.Left, bounds.Right - 1),
            Math.Clamp(point.Y, bounds.Top, bounds.Bottom - 1));
    }
}
