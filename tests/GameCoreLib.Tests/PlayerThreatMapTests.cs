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

using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Navigation;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies player-specific deterministic threat evaluation.
/// </summary>
public sealed class PlayerThreatMapTests
{
    /// <summary>
    /// Verifies that threat ranges now come from the compiled weapon data.
    /// </summary>
    /// <remarks>
    /// The values replace the earlier placeholders of four, six, and five tiles per unit kind.
    /// They now differ per weapon rather than per unit kind: a dirt bike reaches four tiles
    /// while the fighter that shared its placeholder reaches eight.
    /// </remarks>
    [Fact]
    public void ThreatRangesComeFromTheWeaponData()
    {
        Assert.Equal(5, CombatRange.GetRangeInTiles(6));    // 176 px
        Assert.Equal(4, CombatRange.GetRangeInTiles(51));   // 128 px
        Assert.Equal(8, CombatRange.GetRangeInTiles(124));  // 256 px
        Assert.Equal(0, CombatRange.GetRangeInTiles(23));   // unarmed repair unit
        Assert.Equal(8, CombatRange.GetRangeInTiles(103));  // 256 px
        Assert.Equal(11, CombatRange.GetRangeInTiles(112)); // 352 px
        Assert.Equal(0, CombatRange.GetRangeInTiles(72));   // unarmed outpost
    }

    /// <summary>
    /// Verifies that only armed enemies contribute and overlapping ranges accumulate.
    /// </summary>
    [Fact]
    public void ThreatIsPlayerSpecificAndAdditive()
    {
        var map = new GameMap(20, 20);
        map.AddEntity(CreateUnit(definitionId: 6, ownerId: 1, column: 8, row: 8, entityIndex: 1));
        map.AddEntity(CreateUnit(definitionId: 6, ownerId: 2, column: 8, row: 8, entityIndex: 2));
        map.AddEntity(CreateUnit(definitionId: 51, ownerId: 2, column: 8, row: 8, entityIndex: 3));
        map.AddEntity(CreateUnit(definitionId: 23, ownerId: 2, column: 8, row: 8, entityIndex: 4));

        var playerOneThreat = new PlayerThreatMap(map, playerId: 1);
        var playerTwoThreat = new PlayerThreatMap(map, playerId: 2);

        Assert.Equal(2, playerOneThreat.GetThreat(new Point(8, 8)));
        Assert.Equal(1, playerTwoThreat.GetThreat(new Point(8, 8)));
    }

    /// <summary>
    /// Verifies that unit threat ends outside its circular firing range.
    /// </summary>
    /// <remarks>
    /// The machine gunner reaches five tiles, so the diagonal at four tiles in both axes lies
    /// outside its range even though each axis on its own would be within it.
    /// </remarks>
    [Fact]
    public void UnitThreatUsesEuclideanWeaponRange()
    {
        var map = new GameMap(20, 20);
        map.AddEntity(CreateUnit(definitionId: 6, ownerId: 2, column: 8, row: 8, entityIndex: 1));

        var threat = new PlayerThreatMap(map, playerId: 1);

        Assert.Equal(1, threat.GetThreat(new Point(13, 8)));
        Assert.Equal(0, threat.GetThreat(new Point(14, 8)));
        Assert.Equal(0, threat.GetThreat(new Point(12, 12)));
    }

    /// <summary>
    /// Verifies that tower range starts at the edge of the complete building footprint.
    /// </summary>
    [Fact]
    public void TowerThreatExtendsFromBuildingFootprint()
    {
        var map = new GameMap(30, 30);
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(103);
        StructureEntity tower = StructureFactory.Create(definition, CellPosition(10, 10), ownerId: 2);
        map.AddEntity(tower);
        Rectangle footprint = definition.Footprint.GetTileBounds(10, 10);
        int range = CombatRange.GetRangeInTiles(definition.Id);
        int row = Math.Clamp(10, footprint.Top, footprint.Bottom - 1);

        var threat = new PlayerThreatMap(map, playerId: 1);

        Assert.Equal(1, threat.GetThreat(new Point(footprint.Right - 1 + range, row)));
        Assert.Equal(0, threat.GetThreat(new Point(footprint.Right + range, row)));
    }

    /// <summary>
    /// Verifies that destroyed units and non-operational towers no longer threaten cells.
    /// </summary>
    [Fact]
    public void InactiveAttackersDoNotContributeThreat()
    {
        var map = new GameMap(20, 20);
        MobileEntity destroyedUnit = CreateUnit(
            definitionId: 6,
            ownerId: 2,
            column: 8,
            row: 8,
            entityIndex: 1);
        destroyedUnit.ApplyDamage(destroyedUnit.MaximumHitPoints);
        map.AddEntity(destroyedUnit);

        BuildingDefinition definition = BuildingDefinitionCatalog.Get(103);
        StructureEntity tower = StructureFactory.Create(definition, CellPosition(8, 8), ownerId: 2);
        tower.State = StructureState.Constructing;
        map.AddEntity(tower);

        var threat = new PlayerThreatMap(map, playerId: 1);

        Assert.Equal(0, threat.GetThreat(new Point(8, 8)));
    }

    /// <summary>
    /// Creates one catalog unit at an exact map cell.
    /// </summary>
    /// <param name="definitionId">The unit definition identifier.</param>
    /// <param name="ownerId">The owning player identifier.</param>
    /// <param name="column">The anchor column.</param>
    /// <param name="row">The anchor row.</param>
    /// <param name="entityIndex">The stable test entity index.</param>
    /// <returns>The created unit.</returns>
    private static MobileEntity CreateUnit(
        int definitionId,
        int ownerId,
        int column,
        int row,
        int entityIndex) =>
        UnitFactory.Create(
            UnitDefinitionCatalog.Get(definitionId),
            CellPosition(column, row),
            ownerId,
            new Guid($"00000000-0000-0000-0000-{entityIndex:000000000000}"),
            armorUpgradeLevel: 0);

    /// <summary>
    /// Converts a map cell to an exact deterministic world position.
    /// </summary>
    /// <param name="column">The tile column.</param>
    /// <param name="row">The tile row.</param>
    /// <returns>The matching world position.</returns>
    private static FixedVector2 CellPosition(int column, int row) =>
        FixedVector2.FromPixels(
            column * MapTile.WidthInPixels,
            row * MapTile.HeightInPixels);
}
