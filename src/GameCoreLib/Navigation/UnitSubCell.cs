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


using System.Numerics;
using GameCoreLib.Map;

namespace GameCoreLib.Navigation;

/// <summary>
/// Converts between the four sub-cells of a map tile, their slot indexes, and world positions.
/// </summary>
internal static class UnitSubCell
{
    /// <summary>The number of sub-cells one map tile is divided into.</summary>
    internal const int SlotCount = 4;

    /// <summary>The slot index reported when a tile has no free sub-cell left.</summary>
    internal const int NoFreeSlot = SlotCount;

    /// <summary>The occupancy mask of a tile whose sub-cells are all taken.</summary>
    internal const int FullMask = (1 << SlotCount) - 1;

    /// <summary>The number of sub-cells along one tile axis.</summary>
    internal const int SubCellsPerTileAxis = 2;

    /// <summary>The square edge length of one sub-cell in world pixels.</summary>
    internal const int SizeInPixels = MapTile.WidthInPixels / SubCellsPerTileAxis;

    private const int OffsetInPixels = SizeInPixels / 2;

    /// <summary>Gets each sub-cell's tile quadrant in fill order.</summary>
    private static readonly Point[] Quadrants =
    [
        new(0, 0),
        new(1, 1),
        new(1, 0),
        new(0, 1),
    ];

    /// <summary>
    /// Gets the world position of one sub-cell of a navigation cell.
    /// </summary>
    /// <param name="cell">The navigation cell containing the sub-cell.</param>
    /// <param name="slot">The sub-cell slot index.</param>
    /// <returns>The deterministic world position of the sub-cell.</returns>
    internal static FixedVector2 GetWorldPosition(Point cell, int slot)
    {
        Point quadrant = GetQuadrant(slot);
        return FixedVector2.FromPixels(
            checked(cell.X * MapTile.WidthInPixels + GetPixelOffset(quadrant.X)),
            checked(cell.Y * MapTile.HeightInPixels + GetPixelOffset(quadrant.Y)));
    }

    /// <summary>
    /// Gets the sub-cell grid coordinate of one sub-cell of a navigation cell.
    /// </summary>
    /// <param name="cell">The navigation cell containing the sub-cell.</param>
    /// <param name="slot">The sub-cell slot index.</param>
    /// <returns>The coordinate on the sub-cell grid.</returns>
    internal static Point GetSubCell(Point cell, int slot)
    {
        Point quadrant = GetQuadrant(slot);
        return new Point(
            checked(cell.X * SubCellsPerTileAxis + quadrant.X),
            checked(cell.Y * SubCellsPerTileAxis + quadrant.Y));
    }

    /// <summary>
    /// Gets the sub-cell grid coordinate a world position stands in.
    /// </summary>
    /// <param name="position">The world position of a sub-cell entity.</param>
    /// <returns>The coordinate on the sub-cell grid.</returns>
    internal static Point GetSubCell(FixedVector2 position) =>
        GetSubCell(UnitNavigationGrid.GetCell(position), GetSlot(position));

    /// <summary>
    /// Gets the sub-cell slot a world position stands in.
    /// </summary>
    /// <remarks>
    /// A position exactly on the tile anchor belongs to the first slot, which keeps entities
    /// placed on plain tile anchors by a level file inside the sub-cell model.
    /// </remarks>
    /// <param name="position">The world position of a sub-cell entity.</param>
    /// <returns>The slot index between zero and <see cref="SlotCount"/> exclusive.</returns>
    internal static int GetSlot(FixedVector2 position)
    {
        FixedVector2 anchor = UnitNavigationGrid.GetWorldPosition(
            UnitNavigationGrid.GetCell(position));
        bool isRight = position.X.RawValue > anchor.X.RawValue;
        bool isBottom = position.Y.RawValue > anchor.Y.RawValue;
        return (isRight, isBottom) switch
        {
            (false, false) => 0,
            (true, true) => 1,
            (true, false) => 2,
            (false, true) => 3,
        };
    }

    /// <summary>
    /// Gets whether a world position sits exactly on the center of one sub-cell.
    /// </summary>
    /// <remarks>
    /// Routes are calculated on tile anchors, which are the corners between four tiles and
    /// therefore never a sub-cell center. This separates a waypoint that still has to claim
    /// a sub-cell from one that already stands for a claimed sub-cell.
    /// </remarks>
    /// <param name="position">The world position to test.</param>
    /// <returns>Whether the position is a sub-cell center.</returns>
    internal static bool IsAligned(FixedVector2 position) =>
        position == GetWorldPosition(UnitNavigationGrid.GetCell(position), GetSlot(position));

    /// <summary>
    /// Gets the occupancy mask bit of one sub-cell slot.
    /// </summary>
    /// <param name="slot">The sub-cell slot index.</param>
    /// <returns>The single bit representing the slot in an occupancy mask.</returns>
    internal static int GetMaskBit(int slot)
    {
        ValidateSlot(slot);
        return 1 << slot;
    }

    /// <summary>
    /// Selects the sub-cell a new entity takes in a partially occupied tile.
    /// </summary>
    /// <param name="occupiedMask">The mask of currently occupied sub-cells.</param>
    /// <returns>The lowest free slot index, or <see cref="NoFreeSlot"/> when the tile is full.</returns>
    internal static int SelectFreeSlot(int occupiedMask)
    {
        if ((occupiedMask & ~FullMask) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(occupiedMask));
        }

        int freeMask = ~occupiedMask & FullMask;
        return freeMask == 0 ? NoFreeSlot : BitOperations.TrailingZeroCount(freeMask);
    }

    /// <summary>
    /// Gets the tile quadrant one sub-cell slot sits in.
    /// </summary>
    /// <param name="slot">The sub-cell slot index.</param>
    /// <returns>The quadrant, whose components are zero or one.</returns>
    private static Point GetQuadrant(int slot)
    {
        ValidateSlot(slot);
        return Quadrants[slot];
    }

    /// <summary>
    /// Gets the offset of one quadrant from its tile anchor along a single axis.
    /// </summary>
    /// <param name="quadrant">The zero or one quadrant component.</param>
    /// <returns>The signed pixel offset from the tile anchor.</returns>
    private static int GetPixelOffset(int quadrant) =>
        quadrant == 0 ? -OffsetInPixels : OffsetInPixels;

    /// <summary>
    /// Validates that a slot index addresses an existing sub-cell.
    /// </summary>
    /// <param name="slot">The slot index to validate.</param>
    private static void ValidateSlot(int slot)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(slot);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(slot, SlotCount);
    }
}
