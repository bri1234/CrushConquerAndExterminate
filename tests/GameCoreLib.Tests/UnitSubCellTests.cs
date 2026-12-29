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


using System;
using GameCoreLib.Navigation;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies sub-cell geometry and slot selection.</summary>
public sealed class UnitSubCellTests
{
    /// <summary>
    /// Places the four sub-cells on the quadrant centers of their tile.
    /// </summary>
    /// <param name="slot">The sub-cell slot index.</param>
    /// <param name="expectedX">The expected horizontal world pixel coordinate.</param>
    /// <param name="expectedY">The expected vertical world pixel coordinate.</param>
    [Theory]
    [InlineData(0, 312, 632)]
    [InlineData(1, 328, 648)]
    [InlineData(2, 328, 632)]
    [InlineData(3, 312, 648)]
    public void SubCellsSitOnTheQuadrantCentersOfTheirTile(int slot, int expectedX, int expectedY)
    {
        FixedVector2 position = UnitSubCell.GetWorldPosition(new Point(10, 20), slot);

        Assert.Equal(FixedVector2.FromPixels(expectedX, expectedY), position);
    }

    /// <summary>
    /// Reports the slot a sub-cell world position stands in.
    /// </summary>
    /// <param name="slot">The sub-cell slot index.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void SlotsSurviveTheRoundTripThroughAWorldPosition(int slot)
    {
        var cell = new Point(10, 20);

        FixedVector2 position = UnitSubCell.GetWorldPosition(cell, slot);

        Assert.Equal(slot, UnitSubCell.GetSlot(position));
    }

    /// <summary>
    /// Keeps every sub-cell position inside the navigation cell it belongs to.
    /// </summary>
    /// <remarks>
    /// This is what allows the sub-cell offset to live in the entity position itself: every
    /// consumer that rounds a position to its nearest navigation cell keeps working. The
    /// first tile is included because its first sub-cell has negative world coordinates.
    /// </remarks>
    /// <param name="column">The navigation cell column.</param>
    /// <param name="row">The navigation cell row.</param>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(10, 20)]
    [InlineData(127, 63)]
    public void SubCellPositionsRoundBackToTheirNavigationCell(int column, int row)
    {
        var cell = new Point(column, row);

        for (int slot = 0; slot < UnitSubCell.SlotCount; slot++)
        {
            Assert.Equal(cell, UnitNavigationGrid.GetCell(UnitSubCell.GetWorldPosition(cell, slot)));
        }
    }

    /// <summary>
    /// Reports the first slot for an entity standing exactly on a tile anchor.
    /// </summary>
    [Fact]
    public void ATileAnchorBelongsToTheFirstSubCell()
    {
        FixedVector2 anchor = UnitNavigationGrid.GetWorldPosition(new Point(10, 20));

        Assert.Equal(0, UnitSubCell.GetSlot(anchor));
    }

    /// <summary>Verifies sub-cell selection for each occupancy mask.</summary>
    /// <param name="occupiedMask">The mask of currently occupied sub-cells.</param>
    /// <param name="expectedSlot">Expected slot for the supplied occupancy mask.</param>
    [Theory]
    [InlineData(0x0, 0)]
    [InlineData(0x1, 1)]
    [InlineData(0x2, 0)]
    [InlineData(0x3, 2)]
    [InlineData(0x4, 0)]
    [InlineData(0x5, 1)]
    [InlineData(0x6, 0)]
    [InlineData(0x7, 3)]
    [InlineData(0x8, 0)]
    [InlineData(0x9, 1)]
    [InlineData(0xA, 0)]
    [InlineData(0xB, 2)]
    [InlineData(0xC, 0)]
    [InlineData(0xD, 1)]
    [InlineData(0xE, 0)]
    [InlineData(0xF, UnitSubCell.NoFreeSlot)]
    public void SlotSelectionMatchesTheOriginalTable(int occupiedMask, int expectedSlot)
    {
        Assert.Equal(expectedSlot, UnitSubCell.SelectFreeSlot(occupiedMask));
    }

    /// <summary>
    /// Represents every sub-cell by its own bit in an occupancy mask.
    /// </summary>
    [Fact]
    public void EverySubCellOwnsOneMaskBit()
    {
        int mask = 0;
        for (int slot = 0; slot < UnitSubCell.SlotCount; slot++)
        {
            mask |= UnitSubCell.GetMaskBit(slot);
        }

        Assert.Equal(UnitSubCell.FullMask, mask);
    }

    /// <summary>
    /// Rejects slot indexes and occupancy masks that address no sub-cell.
    /// </summary>
    [Fact]
    public void OutOfRangeSlotsAndMasksAreRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => UnitSubCell.GetMaskBit(-1));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => UnitSubCell.GetMaskBit(UnitSubCell.SlotCount));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => UnitSubCell.GetWorldPosition(Point.Zero, UnitSubCell.SlotCount));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => UnitSubCell.SelectFreeSlot(UnitSubCell.FullMask + 1));
    }
}
