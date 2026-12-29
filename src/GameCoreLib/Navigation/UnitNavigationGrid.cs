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
/// Converts deterministic world positions and square unit footprints to navigation cells.
/// </summary>
internal static class UnitNavigationGrid
{
    /// <summary>
    /// Resolves a world anchor to its nearest navigation cell.
    /// </summary>
    /// <param name="position">The world position.</param>
    /// <returns>The nearest tile-grid anchor.</returns>
    internal static Point GetCell(FixedVector2 position) => new(
        GetNearestCellCoordinate(position.X, MapTile.WidthInPixels),
        GetNearestCellCoordinate(position.Y, MapTile.HeightInPixels));

    /// <summary>
    /// Resolves a non-negative world position to the navigation cell containing it.
    /// </summary>
    /// <param name="position">The world position.</param>
    /// <returns>The containing tile-grid cell.</returns>
    internal static Point GetContainingCell(FixedVector2 position) => new(
        GetContainingCellCoordinate(position.X, MapTile.WidthInPixels),
        GetContainingCellCoordinate(position.Y, MapTile.HeightInPixels));

    /// <summary>
    /// Resolves a navigation cell to its exact deterministic world anchor.
    /// </summary>
    /// <param name="cell">The navigation cell.</param>
    /// <returns>The tile-grid world position.</returns>
    internal static FixedVector2 GetWorldPosition(Point cell) => FixedVector2.FromPixels(
        checked(cell.X * MapTile.WidthInPixels),
        checked(cell.Y * MapTile.HeightInPixels));

    /// <summary>
    /// Gets the square tile bounds occupied by a unit at one anchor cell.
    /// </summary>
    /// <param name="anchor">The unit anchor cell.</param>
    /// <param name="sizeInTiles">The footprint width and height.</param>
    /// <returns>The tile-coordinate footprint.</returns>
    internal static Rectangle GetFootprintBounds(Point anchor, int sizeInTiles)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sizeInTiles);
        int negativeExtent = sizeInTiles / 2;
        return new Rectangle(
            anchor.X - negativeExtent,
            anchor.Y - negativeExtent,
            sizeInTiles,
            sizeInTiles);
    }

    /// <summary>
    /// Gets whether a tile rectangle lies completely inside a map.
    /// </summary>
    /// <param name="map">The navigation map.</param>
    /// <param name="bounds">The tile-coordinate bounds.</param>
    /// <returns>Whether all cells are inside the map.</returns>
    internal static bool IsInsideMap(GameMap map, Rectangle bounds)
    {
        ArgumentNullException.ThrowIfNull(map);
        int margin = map.HasHiddenBorder ? GameMap.HiddenBorderTiles : 0;
        return bounds.Left >= margin &&
            bounds.Top >= margin &&
            bounds.Right <= map.WidthInTiles - margin &&
            bounds.Bottom <= map.HeightInTiles - margin;
    }

    /// <summary>
    /// Rounds one non-negative fixed-point world coordinate to the nearest tile-grid anchor.
    /// </summary>
    /// <param name="coordinate">The world coordinate.</param>
    /// <param name="tileSize">The positive tile size in pixels.</param>
    /// <returns>The nearest cell coordinate.</returns>
    private static int GetNearestCellCoordinate(Fixed64 coordinate, int tileSize)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tileSize);
        long tileRaw = checked((long)tileSize * Fixed64.OneRaw);
        long rounded = checked(coordinate.RawValue + tileRaw / 2);
        return checked((int)(rounded / tileRaw));
    }

    /// <summary>
    /// Gets the tile-grid coordinate containing one non-negative world coordinate.
    /// </summary>
    /// <param name="coordinate">The world coordinate.</param>
    /// <param name="tileSize">The positive tile size in pixels.</param>
    /// <returns>The containing cell coordinate.</returns>
    private static int GetContainingCellCoordinate(Fixed64 coordinate, int tileSize)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tileSize);
        if (coordinate.RawValue < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(coordinate));
        }

        long tileRaw = checked((long)tileSize * Fixed64.OneRaw);
        return checked((int)(coordinate.RawValue / tileRaw));
    }
}
