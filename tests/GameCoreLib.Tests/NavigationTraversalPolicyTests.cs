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
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Navigation;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies shared traversal retries, obstacle classification, and threat costs.
/// </summary>
public sealed class NavigationTraversalPolicyTests
{
    /// <summary>
    /// Verifies that moving and stationary mobile blockers are relaxed in separate retry stages.
    /// </summary>
    [Fact]
    public void MobileObstacleTypesUseProgressiveRetryStages()
    {
        var map = new GameMap(10, 10);
        MobileEntity unit = CreateUnit(definitionId: 6, ownerId: 1, column: 2, row: 2);
        map.AddEntity(unit);
        var navigationMap = new UnitNavigationMap(map);
        UnitDefinition definition = UnitDefinitionCatalog.Get(unit.DefinitionId);
        PlayerThreatMap threatMap = navigationMap.GetThreatMap(unit.OwnerId);
        var movingObstacle = new Dictionary<Point, NavigationMoveType>
        {
            [new Point(3, 2)] = NavigationMoveType.MovingBlock,
        };
        var stationaryObstacle = new Dictionary<Point, NavigationMoveType>
        {
            [new Point(3, 2)] = NavigationMoveType.TemporaryBlock,
        };

        NavigationTraversalProfile initial = NavigationTraversalProfileResolver.Create(
            unit,
            definition);
        Assert.Null(navigationMap.EvaluateTraversal(
            definition,
            new Point(2, 2),
            new Point(3, 2),
            initial,
            threatMap,
            movingObstacle));

        RegisterBlockedTicks(unit, 10);
        NavigationTraversalProfile firstRetry = NavigationTraversalProfileResolver.Create(
            unit,
            definition);
        NavigationTraversalResult movingResult = Assert.IsType<NavigationTraversalResult>(
            navigationMap.EvaluateTraversal(
                definition,
                new Point(2, 2),
                new Point(3, 2),
                firstRetry,
                threatMap,
                movingObstacle));
        Assert.Equal(NavigationMoveType.MovingBlock, movingResult.MoveType);
        Assert.Null(navigationMap.EvaluateTraversal(
            definition,
            new Point(2, 2),
            new Point(3, 2),
            firstRetry,
            threatMap,
            stationaryObstacle));

        RegisterBlockedTicks(unit, 10);
        NavigationTraversalProfile secondRetry = NavigationTraversalProfileResolver.Create(
            unit,
            definition);
        NavigationTraversalResult stationaryResult = Assert.IsType<NavigationTraversalResult>(
            navigationMap.EvaluateTraversal(
                definition,
                new Point(2, 2),
                new Point(3, 2),
                secondRetry,
                threatMap,
                stationaryObstacle));
        Assert.Equal(NavigationMoveType.TemporaryBlock, stationaryResult.MoveType);
        Assert.True(stationaryResult.AdditionalCost > movingResult.AdditionalCost);
    }

    /// <summary>
    /// Verifies that an enemy structure is recognized as destroyable but remains blocked
    /// until combat-aware path actions are implemented.
    /// </summary>
    [Fact]
    public void ArmedUnitClassifiesEnemyStructureAsDestroyableWithoutCrossingIt()
    {
        var map = new GameMap(12, 12);
        MobileEntity unit = CreateUnit(definitionId: 6, ownerId: 1, column: 2, row: 5);
        BuildingDefinition buildingDefinition = BuildingDefinitionCatalog.Get(75);
        var building = new Building(
            CellPosition(5, 5),
            buildingDefinition.MaximumHitPoints,
            ownerId: 2,
            buildingDefinition.Id,
            buildingDefinition.SpriteId);
        map.AddEntity(unit);
        map.AddEntity(building);
        var navigationMap = new UnitNavigationMap(map);
        UnitDefinition definition = UnitDefinitionCatalog.Get(unit.DefinitionId);
        PlayerThreatMap threatMap = navigationMap.GetThreatMap(unit.OwnerId);
        NavigationTraversalProfile profile = NavigationTraversalProfileResolver.Create(
            unit,
            definition);

        Assert.Equal(
            NavigationMoveType.Destroyable,
            navigationMap.EvaluateAnchor(
                definition,
                new Point(5, 5),
                profile));
        Assert.Null(navigationMap.EvaluateTraversal(
            definition,
            new Point(4, 5),
            new Point(5, 5),
            profile,
            threatMap));
    }

    /// <summary>
    /// Verifies compatible infantry path reuse from an adjacent join cell.
    /// </summary>
    [Fact]
    public void InfantryCanReuseCompatiblePathSuffix()
    {
        var map = new GameMap(12, 12);
        MobileEntity source = CreateUnit(definitionId: 6, ownerId: 1, column: 2, row: 2);
        MobileEntity joining = CreateUnit(definitionId: 6, ownerId: 1, column: 2, row: 3);
        map.AddEntity(source);
        map.AddEntity(joining);
        var navigationMap = new UnitNavigationMap(map);
        var cache = new UnitNavigationPathCache();
        UnitDefinition definition = UnitDefinitionCatalog.Get(source.DefinitionId);
        var target = new Point(5, 2);
        FixedVector2[] path =
        [
            CellPosition(3, 2),
            CellPosition(4, 2),
            CellPosition(5, 2),
        ];

        cache.StorePath(source, definition, target, path);

        Assert.True(cache.TryGetPath(
            joining,
            definition,
            target,
            navigationMap,
            out IReadOnlyList<FixedVector2> reused));
        Assert.Equal(path, reused);
    }

    /// <summary>
    /// Verifies that redundant vehicle turns are collapsed only through a legal adjacent step.
    /// </summary>
    [Fact]
    public void VehiclePathFixerCollapsesRedundantTurn()
    {
        var map = new GameMap(12, 12);
        MobileEntity vehicle = CreateUnit(definitionId: 54, ownerId: 1, column: 2, row: 2);
        map.AddEntity(vehicle);
        var navigationMap = new UnitNavigationMap(map);
        FixedVector2[] path =
        [
            CellPosition(3, 2),
            CellPosition(3, 3),
            CellPosition(4, 3),
        ];

        IReadOnlyList<FixedVector2> fixedPath = VehicleNavigationPathFixer.Fix(
            navigationMap,
            vehicle,
            UnitDefinitionCatalog.Get(vehicle.DefinitionId),
            path);

        Assert.Equal([CellPosition(3, 3), CellPosition(4, 3)], fixedPath);
    }

    /// <summary>
    /// Advances the unit's deterministic blockage counter.
    /// </summary>
    /// <param name="unit">The unit to update.</param>
    /// <param name="count">The number of blocked ticks.</param>
    private static void RegisterBlockedTicks(MobileEntity unit, int count)
    {
        for (int index = 0; index < count; index++)
        {
            unit.RegisterBlockedMovement();
        }
    }

    /// <summary>
    /// Creates one catalog unit at an exact map cell.
    /// </summary>
    /// <param name="definitionId">The unit definition identifier.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="column">The map column.</param>
    /// <param name="row">The map row.</param>
    /// <returns>The initialized unit.</returns>
    private static MobileEntity CreateUnit(
        int definitionId,
        int ownerId,
        int column,
        int row) =>
        UnitFactory.Create(
            UnitDefinitionCatalog.Get(definitionId),
            CellPosition(column, row),
            ownerId,
            Guid.NewGuid(),
            armorUpgradeLevel: 0);

    /// <summary>
    /// Plans an armed prototype like a combat vehicle and an unarmed one like a careful transport.
    /// </summary>
    /// <param name="weaponIndex">The mounted upper assembly.</param>
    /// <param name="expectedCanAttack">Whether the assembly carries a usable weapon.</param>
    /// <param name="expectedThreatCost">The expected cost per threat level.</param>
    [Theory]
    [InlineData(18, true, 20)]
    [InlineData(0, false, 30)]
    [InlineData(6, false, 30)]
    public void PrototypeRouteFollowsItsAssembly(int weaponIndex, bool expectedCanAttack, int expectedThreatCost)
    {
        var configuration = new PrototypeConfiguration(PrototypeChassisSize.Small, weaponIndex);
        UnitDefinition definition = UnitDefinitionCatalog.Get(
            PrototypeChassisResolver.GetDefinitionId(GameSpriteFaction.Remnants, PrototypeChassisSize.Small));
        MobileEntity unit = UnitFactory.Create(
            definition,
            CellPosition(2, 2),
            ownerId: 1,
            Guid.NewGuid(),
            armorUpgradeLevel: 0,
            prototypeConfigurationWord: configuration.ToConfigurationWord());

        NavigationTraversalProfile profile = NavigationTraversalProfileResolver.Create(unit, definition);

        Assert.Equal(expectedCanAttack, profile.CanAttack);
        Assert.Equal(expectedThreatCost, profile.ThreatCostPerLevel);
    }

    /// <summary>
    /// Converts a tile-grid cell to its exact world position.
    /// </summary>
    /// <param name="column">The map column.</param>
    /// <param name="row">The map row.</param>
    /// <returns>The deterministic world position.</returns>
    private static FixedVector2 CellPosition(int column, int row) =>
        FixedVector2.FromPixels(
            column * MapTile.WidthInPixels,
            row * MapTile.HeightInPixels);
}
