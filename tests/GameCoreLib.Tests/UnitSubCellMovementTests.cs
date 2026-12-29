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
using System.Collections.Generic;
using System.Linq;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Navigation;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies that units of collision class zero really share tiles while they move.
/// </summary>
public sealed class UnitSubCellMovementTests
{
    private const int SubCellUnitDefinitionId = 6;
    private const int WholeTileUnitDefinitionId = 51;

    /// <summary>
    /// Lets four units that share tiles arrive in the four sub-cells of one tile.
    /// </summary>
    [Fact]
    public void FourSubCellUnitsArriveInOneTile()
    {
        var map = new GameMap(20, 20);
        MobileEntity[] units = CreateGroup(map, SubCellUnitDefinitionId, count: 5);

        MoveGroupTo(map, units, new Point(10, 10));

        Assert.All(units, unit => Assert.Equal(unit.Destination, unit.Position));
        MobileEntity[] sharedTile = units
            .Where(unit => UnitNavigationGrid.GetCell(unit.Position) == new Point(10, 10))
            .ToArray();
        Assert.Equal(UnitSubCell.SlotCount, sharedTile.Length);
        Assert.Equal(
            UnitSubCell.SlotCount,
            sharedTile.Select(unit => UnitSubCell.GetSlot(unit.Position)).Distinct().Count());
    }

    /// <summary>
    /// Keeps whole-tile units on one tile each, even when they are ordered onto one cell.
    /// </summary>
    [Fact]
    public void WholeTileUnitsNeverShareATile()
    {
        var map = new GameMap(20, 20);
        MobileEntity[] units = CreateGroup(map, WholeTileUnitDefinitionId, count: 5);

        MoveGroupTo(map, units, new Point(10, 10));

        Assert.Equal(
            units.Length,
            units.Select(unit => UnitNavigationGrid.GetCell(unit.Position)).Distinct().Count());
    }

    /// <summary>
    /// Keeps a whole-tile unit out of a tile that a single sub-cell unit stands in.
    /// </summary>
    [Fact]
    public void AWholeTileUnitCannotEnterAPartiallyOccupiedTile()
    {
        AssertUnitStaysOutOfOccupiedTile(
            standingDefinitionId: SubCellUnitDefinitionId,
            approachingDefinitionId: WholeTileUnitDefinitionId);
    }

    /// <summary>
    /// Keeps a sub-cell unit out of a tile that a whole-tile unit occupies completely.
    /// </summary>
    [Fact]
    public void ASubCellUnitCannotEnterACompletelyOccupiedTile()
    {
        AssertUnitStaysOutOfOccupiedTile(
            standingDefinitionId: WholeTileUnitDefinitionId,
            approachingDefinitionId: SubCellUnitDefinitionId);
    }

    /// <summary>
    /// Keeps sub-cell movement reproducible across two independent simulations.
    /// </summary>
    [Fact]
    public void SharedTileMovementStaysDeterministic()
    {
        ulong[] hashes = Enumerable.Range(0, 2).Select(_ => RunSharedTileScenario()).ToArray();

        Assert.Equal(hashes[0], hashes[1]);
    }

    /// <summary>
    /// Runs one deterministic scenario in which five units crowd onto a single tile.
    /// </summary>
    /// <returns>The state hash after the scenario.</returns>
    private static ulong RunSharedTileScenario()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(1, 42);
        var commands = new List<GameCommand>();
        for (int index = 0; index < 5; index++)
        {
            MobileEntity unit = CreateUnit(SubCellUnitDefinitionId, 2 + index, 2, index + 1);
            state.Map.AddEntity(unit);
            commands.Add(new GameCommand(1, 1, unit.Id, CellPosition(6, 6)));
        }

        for (int tick = 1; tick <= 120; tick++)
        {
            state.ApplyTick(tick, tick == 1 ? commands : []);
        }

        return GameStateHasher.Compute(state);
    }

    /// <summary>
    /// Verifies that one unit never enters the tile another unit already stands in.
    /// </summary>
    /// <param name="standingDefinitionId">The definition of the standing unit.</param>
    /// <param name="approachingDefinitionId">The definition of the approaching unit.</param>
    private static void AssertUnitStaysOutOfOccupiedTile(
        int standingDefinitionId,
        int approachingDefinitionId)
    {
        var occupiedCell = new Point(5, 5);
        var map = new GameMap(20, 20);
        MobileEntity standing = CreateUnit(standingDefinitionId, occupiedCell.X, occupiedCell.Y, 1);
        MobileEntity approaching = CreateUnit(approachingDefinitionId, 5, 9, 2);
        map.AddEntity(standing);
        map.AddEntity(approaching);
        approaching.AssignDestination(UnitNavigationGrid.GetWorldPosition(occupiedCell));
        var movement = new UnitMovementSystem(map);

        for (int tick = 0; tick < 200; tick++)
        {
            movement.AdvanceTick();
            Assert.NotEqual(occupiedCell, UnitNavigationGrid.GetCell(approaching.Position));
        }

        Assert.Equal(occupiedCell, UnitNavigationGrid.GetCell(standing.Position));
    }

    /// <summary>
    /// Creates one group of identical units in a row and adds it to a map.
    /// </summary>
    /// <param name="map">The map receiving the units.</param>
    /// <param name="definitionId">The shared unit definition identifier.</param>
    /// <param name="count">The number of units to create.</param>
    /// <returns>The created units.</returns>
    private static MobileEntity[] CreateGroup(GameMap map, int definitionId, int count)
    {
        MobileEntity[] units = Enumerable.Range(0, count)
            .Select(index => CreateUnit(definitionId, 2 + index, 2, index + 1))
            .ToArray();
        foreach (MobileEntity unit in units)
        {
            map.AddEntity(unit);
        }

        return units;
    }

    /// <summary>
    /// Assigns formation destinations around one cell and runs the group until it settles.
    /// </summary>
    /// <param name="map">The map containing the units.</param>
    /// <param name="units">The units to move.</param>
    /// <param name="cell">The requested formation center.</param>
    private static void MoveGroupTo(GameMap map, MobileEntity[] units, Point cell)
    {
        IReadOnlyList<UnitMoveTarget> targets = UnitFormationPlanner.CreateTargets(
            map,
            units,
            UnitNavigationGrid.GetWorldPosition(cell));
        Assert.Equal(units.Length, targets.Count);
        foreach (UnitMoveTarget target in targets)
        {
            units.Single(unit => unit.Id == target.UnitId).AssignDestination(target.Destination);
        }

        var movement = new UnitMovementSystem(map);
        for (int tick = 0;
             tick < 800 && units.Any(unit => unit.Position != unit.Destination);
             tick++)
        {
            movement.AdvanceTick();
        }
    }

    /// <summary>
    /// Creates one catalog unit at an exact navigation cell with a stable identity.
    /// </summary>
    /// <param name="definitionId">The unit definition identifier.</param>
    /// <param name="column">The initial cell column.</param>
    /// <param name="row">The initial cell row.</param>
    /// <param name="entityIndex">The stable test identity.</param>
    /// <returns>The created mobile entity.</returns>
    private static MobileEntity CreateUnit(
        int definitionId,
        int column,
        int row,
        int entityIndex) => UnitFactory.Create(
            UnitDefinitionCatalog.Get(definitionId),
            CellPosition(column, row),
            ownerId: 1,
            new Guid($"00000000-0000-0000-0000-{entityIndex:000000000000}"),
            armorUpgradeLevel: 0);

    /// <summary>
    /// Converts a navigation cell to its exact world position.
    /// </summary>
    /// <param name="column">The cell column.</param>
    /// <param name="row">The cell row.</param>
    /// <returns>The exact deterministic world position.</returns>
    private static FixedVector2 CellPosition(int column, int row) =>
        FixedVector2.FromPixels(
            column * MapTile.WidthInPixels,
            row * MapTile.HeightInPixels);
}
