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
using GameCoreLib.Production;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies the navigation footprints derived from the collision classes.</summary>
public sealed class UnitFootprintResolverTests
{
    /// <summary>
    /// Claims one sub-cell for every human infantryman and prisoner of collision class zero.
    /// </summary>
    /// <param name="definitionId">The entity-definition identifier.</param>
    [Theory]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(12)]
    [InlineData(13)]
    [InlineData(15)]
    [InlineData(16)]
    [InlineData(18)]
    [InlineData(19)]
    [InlineData(21)]
    [InlineData(22)]
    [InlineData(24)]
    [InlineData(25)]
    [InlineData(28)]
    [InlineData(29)]
    public void CollisionClassZeroClaimsOneSubCell(int definitionId)
    {
        Assert.Equal(
            new UnitFootprint(1, UnitFootprintKind.SubCell),
            UnitFootprintResolver.Resolve(definitionId));
    }

    /// <summary>
    /// Claims one complete tile for every entity of collision class one.
    /// </summary>
    /// <remarks>
    /// The robot infantry of the Mechanoids shares the infantry roles of the other factions
    /// but not their collision class, so four robots cannot stand on one tile.
    /// </remarks>
    /// <param name="definitionId">The entity-definition identifier.</param>
    [Theory]
    [InlineData(8)]
    [InlineData(11)]
    [InlineData(14)]
    [InlineData(17)]
    [InlineData(20)]
    [InlineData(23)]
    [InlineData(26)]
    [InlineData(27)]
    [InlineData(48)]
    [InlineData(51)]
    [InlineData(52)]
    [InlineData(53)]
    [InlineData(54)]
    [InlineData(58)]
    [InlineData(61)]
    [InlineData(65)]
    [InlineData(68)]
    public void CollisionClassOneClaimsOneCompleteTile(int definitionId)
    {
        Assert.Equal(
            new UnitFootprint(1, UnitFootprintKind.Tile),
            UnitFootprintResolver.Resolve(definitionId));
    }

    /// <summary>
    /// Claims a two-by-two tile block for every entity of collision class two.
    /// </summary>
    /// <param name="definitionId">The entity-definition identifier.</param>
    [Theory]
    [InlineData(42)]
    [InlineData(47)]
    [InlineData(55)]
    [InlineData(57)]
    [InlineData(62)]
    [InlineData(63)]
    [InlineData(64)]
    [InlineData(69)]
    [InlineData(71)]
    public void CollisionClassTwoClaimsFourCompleteTiles(int definitionId)
    {
        Assert.Equal(
            new UnitFootprint(2, UnitFootprintKind.Tile),
            UnitFootprintResolver.Resolve(definitionId));
    }

    /// <summary>
    /// Keeps the sprite-derived footprints of the entities without a known collision class.
    /// </summary>
    /// <param name="definitionId">The entity-definition identifier.</param>
    /// <param name="expectedSizeInTiles">The expected square footprint size.</param>
    [Theory]
    [InlineData(124, 2)]
    [InlineData(126, 1)]
    [InlineData(129, 3)]
    [InlineData(132, 4)]
    [InlineData(133, 1)]
    [InlineData(136, 2)]
    public void EntitiesWithoutACollisionClassKeepTheirSpriteFootprint(
        int definitionId,
        int expectedSizeInTiles)
    {
        Assert.Equal(
            new UnitFootprint(expectedSizeInTiles, UnitFootprintKind.Tile),
            UnitFootprintResolver.Resolve(definitionId));
    }

    /// <summary>
    /// Assigns a sub-cell footprint to exactly the units of the troop terrain class.
    /// </summary>
    [Fact]
    public void SubCellUnitsAreExactlyTheTroopTerrainUnits()
    {
        Assert.NotEmpty(UnitDefinitionCatalog.All);
        Assert.All(
            UnitDefinitionCatalog.All,
            definition => Assert.Equal(
                definition.MovementType == UnitMovementType.Troop,
                definition.FootprintKind == UnitFootprintKind.SubCell));
    }

    /// <summary>
    /// Keeps every sub-cell unit on a single tile.
    /// </summary>
    [Fact]
    public void SubCellUnitsOccupyASingleTile()
    {
        Assert.All(
            UnitDefinitionCatalog.All.Where(
                definition => definition.FootprintKind == UnitFootprintKind.SubCell),
            definition => Assert.Equal(1, definition.NavigationSizeInTiles));
    }
}
