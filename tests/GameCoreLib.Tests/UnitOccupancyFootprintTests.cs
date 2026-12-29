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


using System.Linq;
using GameCoreLib.Navigation;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies the area mobile entities block for each other.
/// </summary>
public sealed class UnitOccupancyFootprintTests
{
    /// <summary>
    /// Takes one of the four sub-cells of a tile for a unit of collision class zero.
    /// </summary>
    [Fact]
    public void ASubCellUnitTakesOneSubCell()
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(6);

        Assert.Equal(1, UnitOccupancyFootprint.GetOccupancyWeight(definition));
    }

    /// <summary>
    /// Takes the complete capacity of every covered tile for a whole-tile unit.
    /// </summary>
    /// <param name="definitionId">The unit definition identifier.</param>
    [Theory]
    [InlineData(51)]
    [InlineData(55)]
    public void AWholeTileUnitTakesTheCompleteTile(int definitionId)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(definitionId);

        Assert.Equal(
            UnitSubCell.SlotCount,
            UnitOccupancyFootprint.GetOccupancyWeight(definition));
    }

    /// <summary>
    /// Covers the square tile footprint of a unit around its world position.
    /// </summary>
    /// <param name="definitionId">The unit definition identifier.</param>
    /// <param name="expectedLeft">The expected left tile coordinate.</param>
    /// <param name="expectedTop">The expected top tile coordinate.</param>
    /// <param name="expectedSize">The expected tile width and height.</param>
    [Theory]
    [InlineData(6, 10, 20, 1)]
    [InlineData(51, 10, 20, 1)]
    [InlineData(55, 9, 19, 2)]
    public void TileBoundsCoverTheCompleteFootprint(
        int definitionId,
        int expectedLeft,
        int expectedTop,
        int expectedSize)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(definitionId);

        Rectangle bounds = UnitOccupancyFootprint.GetTileBounds(
            definition,
            UnitNavigationGrid.GetWorldPosition(new Point(10, 20)));

        Assert.Equal(
            new Rectangle(expectedLeft, expectedTop, expectedSize, expectedSize),
            bounds);
    }

    /// <summary>
    /// Derives the occupied sub-cell of a sub-cell unit from its own world position.
    /// </summary>
    /// <param name="slot">The sub-cell slot the unit stands in.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void AWorldPositionOccupiesTheSubCellItStandsIn(int slot)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(6);
        var cell = new Point(10, 20);

        (Point Cell, int OccupiedMask) tile = Assert.Single(
            UnitOccupancyFootprint.EnumerateTiles(
                definition,
                UnitSubCell.GetWorldPosition(cell, slot)));

        Assert.Equal(cell, tile.Cell);
        Assert.Equal(UnitSubCell.GetMaskBit(slot), tile.OccupiedMask);
    }

    /// <summary>
    /// Reports one partially occupied tile for a sub-cell unit.
    /// </summary>
    [Fact]
    public void ASubCellUnitPartiallyOccupiesOneTile()
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(6);

        (Point Cell, int OccupiedMask) tile = Assert.Single(
            UnitOccupancyFootprint.EnumerateTiles(definition, new Point(10, 20), slot: 3));

        Assert.Equal(new Point(10, 20), tile.Cell);
        Assert.Equal(UnitSubCell.GetMaskBit(3), tile.OccupiedMask);
    }

    /// <summary>
    /// Reports every tile of a whole-tile unit as completely occupied.
    /// </summary>
    [Fact]
    public void AWholeTileUnitCompletelyOccupiesEveryTile()
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(55);

        (Point Cell, int OccupiedMask)[] tiles = UnitOccupancyFootprint
            .EnumerateTiles(definition, new Point(10, 20), slot: 0)
            .ToArray();

        Assert.Equal(4, tiles.Length);
        Assert.All(tiles, tile => Assert.Equal(UnitSubCell.FullMask, tile.OccupiedMask));
        Assert.Equal(
            [
                new Point(9, 19),
                new Point(10, 19),
                new Point(9, 20),
                new Point(10, 20),
            ],
            tiles.Select(tile => tile.Cell));
    }

    /// <summary>
    /// Keeps a whole-tile unit indistinguishable from four sub-cell units on the same tile.
    /// </summary>
    /// <remarks>
    /// This is the rule that lets one occupancy model serve both collision classes: a tile
    /// holding four infantrymen blocks a vehicle exactly like a tile holding a vehicle.
    /// </remarks>
    [Fact]
    public void FourSubCellUnitsFillATileLikeAWholeTileUnit()
    {
        UnitDefinition subCellUnit = UnitDefinitionCatalog.Get(6);
        UnitDefinition wholeTileUnit = UnitDefinitionCatalog.Get(51);
        var cell = new Point(10, 20);

        int mask = 0;
        for (int slot = 0; slot < UnitSubCell.SlotCount; slot++)
        {
            mask |= UnitOccupancyFootprint
                .EnumerateTiles(subCellUnit, cell, slot)
                .Single()
                .OccupiedMask;
        }

        Assert.Equal(
            UnitOccupancyFootprint.EnumerateTiles(wholeTileUnit, cell, slot: 0)
                .Single()
                .OccupiedMask,
            mask);
    }
}
