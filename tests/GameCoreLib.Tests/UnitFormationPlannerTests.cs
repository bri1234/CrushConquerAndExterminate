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

using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Navigation;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies deterministic and collision-safe formation placement.
/// </summary>
public sealed class UnitFormationPlannerTests
{
    /// <summary>
    /// Assigns identical whole-tile units in the established distance, row, and column order.
    /// </summary>
    [Fact]
    public void IdenticalUnitsUseStableNearestCandidateOrder()
    {
        var map = new GameMap(20, 20);
        MobileEntity[] units = Enumerable.Range(1, 5)
            .Select(index => CreateUnit(51, index, 1, index))
            .ToArray();
        foreach (MobileEntity unit in units)
        {
            map.AddEntity(unit);
        }

        IReadOnlyList<UnitMoveTarget> targets = UnitFormationPlanner.CreateTargets(
            map,
            units,
            CellPosition(10, 10));

        Assert.Equal(
            [
                new Point(10, 10),
                new Point(10, 9),
                new Point(9, 10),
                new Point(11, 10),
                new Point(10, 11),
            ],
            targets.Select(target => UnitNavigationGrid.GetCell(target.Destination)));
    }

    /// <summary>
    /// Fills all four sub-cells of a destination tile before moving the formation outward.
    /// </summary>
    [Fact]
    public void SubCellUnitsShareOneDestinationTile()
    {
        var map = new GameMap(20, 20);
        MobileEntity[] units = Enumerable.Range(1, 5)
            .Select(index => CreateUnit(6, index, 1, index))
            .ToArray();
        foreach (MobileEntity unit in units)
        {
            map.AddEntity(unit);
        }

        IReadOnlyList<UnitMoveTarget> targets = UnitFormationPlanner.CreateTargets(
            map,
            units,
            CellPosition(10, 10));

        Assert.Equal(
            [
                new Point(10, 10),
                new Point(10, 10),
                new Point(10, 10),
                new Point(10, 10),
                new Point(10, 9),
            ],
            targets.Select(target => UnitNavigationGrid.GetCell(target.Destination)));
        Assert.Equal(
            UnitSubCell.SlotCount,
            targets.Take(UnitSubCell.SlotCount)
                .Select(target => UnitSubCell.GetSlot(target.Destination))
                .Distinct()
                .Count());
    }

    /// <summary>
    /// Keeps stationary unselected units reserved while selected units leave their current cells.
    /// </summary>
    [Fact]
    public void UnselectedUnitBlocksItsCurrentFormationCell()
    {
        var map = new GameMap(20, 20);
        MobileEntity selected = CreateUnit(51, 2, 2, 1);
        MobileEntity unselected = CreateUnit(51, 10, 10, 2);
        map.AddEntity(selected);
        map.AddEntity(unselected);

        UnitMoveTarget target = Assert.Single(UnitFormationPlanner.CreateTargets(
            map,
            [selected],
            CellPosition(10, 10)));

        Assert.Equal(new Point(10, 9), UnitNavigationGrid.GetCell(target.Destination));
    }

    /// <summary>
    /// Keeps the destination of an unselected unit on its way reserved, so that a group sent to
    /// the same point after it does not receive the cell it is still driving to.
    /// </summary>
    [Fact]
    public void UnselectedUnitOnItsWayBlocksItsDestinationCell()
    {
        var map = new GameMap(20, 20);
        MobileEntity selected = CreateUnit(51, 2, 2, 1);
        MobileEntity driving = CreateUnit(51, 4, 2, 2);
        driving.AssignDestination(CellPosition(10, 10));
        map.AddEntity(selected);
        map.AddEntity(driving);

        UnitMoveTarget target = Assert.Single(UnitFormationPlanner.CreateTargets(
            map,
            [selected],
            CellPosition(10, 10)));

        Assert.Equal(new Point(10, 9), UnitNavigationGrid.GetCell(target.Destination));
    }

    /// <summary>
    /// Leaves the current cell of an unselected unit that has arrived reserved only once, so that
    /// its destination, which equals its position, takes no second footprint.
    /// </summary>
    [Fact]
    public void ArrivedSubCellUnitReservesOnlyItsOwnSubCell()
    {
        var map = new GameMap(20, 20);
        MobileEntity selected = CreateUnit(6, 2, 2, 1);
        MobileEntity arrived = CreateUnit(6, 10, 10, 2);
        arrived.AssignDestination(CellPosition(10, 10));
        map.AddEntity(selected);
        map.AddEntity(arrived);

        UnitMoveTarget target = Assert.Single(UnitFormationPlanner.CreateTargets(
            map,
            [selected],
            CellPosition(10, 10)));

        Assert.Equal(new Point(10, 10), UnitNavigationGrid.GetCell(target.Destination));
    }

    /// <summary>
    /// Leaves the remaining sub-cells of an unselected sub-cell unit's tile usable.
    /// </summary>
    [Fact]
    public void UnselectedSubCellUnitBlocksOnlyItsOwnSubCell()
    {
        var map = new GameMap(20, 20);
        MobileEntity selected = CreateUnit(6, 2, 2, 1);
        MobileEntity unselected = CreateUnit(6, 10, 10, 2);
        map.AddEntity(selected);
        map.AddEntity(unselected);

        UnitMoveTarget target = Assert.Single(UnitFormationPlanner.CreateTargets(
            map,
            [selected],
            CellPosition(10, 10)));

        Assert.Equal(new Point(10, 10), UnitNavigationGrid.GetCell(target.Destination));
        Assert.NotEqual(
            UnitSubCell.GetSlot(unselected.Position),
            UnitSubCell.GetSlot(target.Destination));
    }

    /// <summary>
    /// Places aircraft on their own landing cells because they touch down next to ground units.
    /// </summary>
    [Fact]
    public void AircraftFormationsUseTheGroundOccupancyLayer()
    {
        var map = new GameMap(20, 20);
        MobileEntity ground = CreateUnit(6, 2, 2, 1);
        MobileEntity aircraft = CreateUnit(124, 3, 2, 2);
        map.AddEntity(ground);
        map.AddEntity(aircraft);

        IReadOnlyList<UnitMoveTarget> targets = UnitFormationPlanner.CreateTargets(
            map,
            [ground, aircraft],
            CellPosition(10, 10));

        Assert.Equal(2, targets.Count);
        Assert.Distinct(targets.Select(target => target.Destination));
        Assert.Contains(
            targets,
            target => UnitNavigationGrid.GetCell(target.Destination) == new Point(10, 10));
    }

    /// <summary>
    /// Places a large homogeneous selection without duplicate target sub-cells.
    /// </summary>
    [Fact]
    public void LargeFormationAssignsEveryUnitOnce()
    {
        const int UnitCount = 256;
        var map = new GameMap(64, 64);
        MobileEntity[] units = Enumerable.Range(1, UnitCount)
            .Select(index => CreateUnit(
                6,
                (index - 1) % 32,
                (index - 1) / 32,
                index))
            .ToArray();
        foreach (MobileEntity unit in units)
        {
            map.AddEntity(unit);
        }

        IReadOnlyList<UnitMoveTarget> targets = UnitFormationPlanner.CreateTargets(
            map,
            units,
            CellPosition(32, 32));

        Assert.Equal(UnitCount, targets.Count);
        Assert.Equal(UnitCount, targets.Select(target => target.UnitId).Distinct().Count());
        Assert.Equal(
            UnitCount,
            targets.Select(target => target.Destination).Distinct().Count());
    }

    /// <summary>
    /// Creates one catalog unit at an exact cell with a stable identity.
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
            CreateEntityId(entityIndex),
            armorUpgradeLevel: 0);

    /// <summary>
    /// Converts a tile-grid cell to its exact world position.
    /// </summary>
    /// <param name="column">The cell column.</param>
    /// <param name="row">The cell row.</param>
    /// <returns>The exact deterministic world position.</returns>
    private static FixedVector2 CellPosition(int column, int row) =>
        FixedVector2.FromPixels(
            column * MapTile.WidthInPixels,
            row * MapTile.HeightInPixels);

    /// <summary>
    /// Creates a stable non-empty entity identifier.
    /// </summary>
    /// <param name="index">The positive identity suffix.</param>
    /// <returns>The deterministic entity identifier.</returns>
    private static Guid CreateEntityId(int index) =>
        new($"00000000-0000-0000-0000-{index:000000000000}");
}
