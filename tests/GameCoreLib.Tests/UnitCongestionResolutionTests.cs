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
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Navigation;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies deterministic dependency, deadlock, backtracking, and traffic-cost resolution.
/// </summary>
public sealed class UnitCongestionResolutionTests
{
    /// <summary>
    /// Advances a complete convoy after its leading unit vacates the requested cell.
    /// </summary>
    [Fact]
    public void VacatedCellDependenciesAdvanceFrontToBackInOneTick()
    {
        var map = new GameMap(12, 10);
        MobileEntity rear = CreateInfantry(2, 5, 1);
        MobileEntity middle = CreateInfantry(3, 5, 2);
        MobileEntity front = CreateInfantry(4, 5, 3);
        MobileEntity[] units = [rear, middle, front];
        foreach (MobileEntity unit in units)
        {
            map.AddEntity(unit);
        }

        UnitMovementIntention?[] intentions =
        [
            CreateCellStep(3, 5),
            CreateCellStep(4, 5),
            CreateCellStep(5, 5),
        ];

        new UnitMovementConflictResolver(new UnitNavigationMap(map)).Resolve(units, intentions);

        Assert.Equal(new Point(3, 5), UnitNavigationGrid.GetCell(rear.Position));
        Assert.Equal(new Point(4, 5), UnitNavigationGrid.GetCell(middle.Position));
        Assert.Equal(new Point(5, 5), UnitNavigationGrid.GetCell(front.Position));
        Assert.All(units, unit => Assert.Equal(0, unit.BlockedMovementTicks));
    }

    /// <summary>
    /// Waits through a transient head-on cycle of whole-tile units before it detours one.
    /// </summary>
    [Fact]
    public void HeadOnCycleWaitsBeforeAssigningLateralDetour()
    {
        var map = new GameMap(12, 10);
        MobileEntity winner = CreateVehicle(4, 5, 1);
        MobileEntity yielding = CreateVehicle(5, 5, 2);
        winner.AssignDestination(CellPosition(10, 5));
        yielding.AssignDestination(CellPosition(1, 5));
        winner.SetNavigationPath([CellPosition(5, 5)]);
        yielding.SetNavigationPath([CellPosition(4, 5)]);
        map.AddEntity(winner);
        map.AddEntity(yielding);

        var resolver = new UnitMovementConflictResolver(new UnitNavigationMap(map));
        for (int attempt = 0; attempt < 9; attempt++)
        {
            resolver.Resolve(
                [winner, yielding],
                [CreateCellStep(5, 5), CreateCellStep(4, 5)]);
            Assert.Equal(
                new Point(4, 5),
                UnitNavigationGrid.GetCell(Assert.Single(yielding.NavigationPath)));
        }

        resolver.Resolve(
            [winner, yielding],
            [CreateCellStep(5, 5), CreateCellStep(4, 5)]);

        Assert.Equal(10, winner.BlockedMovementTicks);
        Assert.Equal(10, yielding.BlockedMovementTicks);
        Assert.Equal(CellPosition(1, 5), yielding.Destination);
        Assert.NotEmpty(yielding.NavigationPath);
        Assert.NotEqual(5, UnitNavigationGrid.GetCell(yielding.NavigationPath[^1]).Y);
    }

    /// <summary>
    /// Lets whole-tile members of one formation wait longer before changing their route.
    /// </summary>
    [Fact]
    public void SameMovementGroupWaitsBeforeDetouring()
    {
        var map = new GameMap(12, 10);
        MobileEntity winner = CreateVehicle(4, 5, 1);
        MobileEntity yielding = CreateVehicle(5, 5, 2);
        winner.AssignGroupDestination(CellPosition(10, 5), movementGroupId: 17);
        yielding.AssignGroupDestination(CellPosition(1, 5), movementGroupId: 17);
        winner.SetNavigationPath([CellPosition(5, 5)]);
        yielding.SetNavigationPath([CellPosition(4, 5)]);
        map.AddEntity(winner);
        map.AddEntity(yielding);
        var resolver = new UnitMovementConflictResolver(new UnitNavigationMap(map));

        for (int attempt = 0; attempt < 19; attempt++)
        {
            resolver.Resolve(
                [winner, yielding],
                [CreateCellStep(5, 5), CreateCellStep(4, 5)]);
        }

        Assert.Equal(new Point(4, 5), UnitNavigationGrid.GetCell(
            Assert.Single(yielding.NavigationPath)));
        resolver.Resolve(
            [winner, yielding],
            [CreateCellStep(5, 5), CreateCellStep(4, 5)]);
        Assert.NotEqual(5, UnitNavigationGrid.GetCell(yielding.NavigationPath[^1]).Y);
        Assert.Equal(CellPosition(1, 5), yielding.Destination);
    }

    /// <summary>
    /// Lets the winner of a head-on cycle keep its route while the loser drives its detour.
    /// </summary>
    /// <remarks>
    /// The detour is assigned in the tick the blockage reaches its threshold, and the next tick
    /// is a replanning tick for both units. Replanning both used to throw the detour away and
    /// send the winner sideways as well, usually to the same side as the loser.
    /// </remarks>
    [Fact]
    public void HeadOnCycleWinnerKeepsItsRouteWhileTheLoserYields()
    {
        var map = new GameMap(12, 10);
        MobileEntity winner = CreateVehicle(4, 5, 1);
        MobileEntity yielding = CreateVehicle(5, 5, 2);
        winner.BodyAngle = 0x40;
        yielding.BodyAngle = 0xC0;
        winner.AssignDestination(CellPosition(10, 5));
        yielding.AssignDestination(CellPosition(1, 5));
        winner.SetNavigationPath([CellPosition(5, 5)]);
        yielding.SetNavigationPath([CellPosition(4, 5)]);
        map.AddEntity(winner);
        map.AddEntity(yielding);
        var resolver = new UnitMovementConflictResolver(new UnitNavigationMap(map));
        for (int attempt = 0; attempt < 10; attempt++)
        {
            resolver.Resolve(
                [winner, yielding],
                [CreateCellStep(5, 5), CreateCellStep(4, 5)]);
        }

        FixedVector2[] detour = yielding.NavigationPath.ToArray();
        Assert.Equal(winner.Id, yielding.YieldingToEntityId);

        new UnitMovementSystem(map).AdvanceTick();

        Assert.Equal([CellPosition(5, 5)], winner.NavigationPath);
        Assert.Equal(detour, yielding.NavigationPath);
        Assert.Equal(winner.Id, yielding.YieldingToEntityId);
    }

    /// <summary>
    /// Finds an escape route for a two-tile vehicle that stands in the winner's corridor.
    /// </summary>
    /// <remarks>
    /// Every first step of a two-tile vehicle still overlaps the corridor it has to leave, so
    /// the escape route has to be allowed to cross it.
    /// </remarks>
    [Fact]
    public void TwoTileVehicleFindsDetourOutOfTheWinnersCorridor()
    {
        var map = new GameMap(16, 12);
        MobileEntity winner = CreateLargeVehicle(5, 6, 1);
        MobileEntity yielding = CreateLargeVehicle(7, 6, 2);
        winner.AssignDestination(CellPosition(14, 6));
        yielding.AssignDestination(CellPosition(1, 6));
        winner.SetNavigationPath(Enumerable.Range(6, 6).Select(column => CellPosition(column, 6)));
        yielding.SetNavigationPath(Enumerable.Range(1, 5).Select(column => CellPosition(6 - column, 6)));
        for (int tick = 0; tick < 10; tick++)
        {
            yielding.RegisterBlockedMovement();
        }

        map.AddEntity(winner);
        map.AddEntity(yielding);

        bool assigned = new CongestionDetourPlanner(new UnitNavigationMap(map)).TryAssignDetour(
            yielding,
            winner,
            [winner, yielding],
            new HashSet<Point>());

        Assert.True(assigned);
        Assert.Equal(winner.Id, yielding.YieldingToEntityId);
        Rectangle escape = UnitNavigationGrid.GetFootprintBounds(
            UnitNavigationGrid.GetCell(yielding.NavigationPath[^1]),
            sizeInTiles: 2);
        Rectangle corridor = UnitNavigationGrid.GetFootprintBounds(new Point(5, 6), sizeInTiles: 2);
        Assert.True(escape.Bottom <= corridor.Top || escape.Top >= corridor.Bottom);
    }

    /// <summary>
    /// Lets two opposing two-tile vehicles of one formation pass each other in open terrain.
    /// </summary>
    /// <remarks>
    /// Units of one formation do not see each other's routes as traffic, so both used to dodge
    /// to the same side in the same tick and meet again one row further on, forever.
    /// </remarks>
    [Fact]
    public void OpposingTwoTileVehiclesOfOneGroupPassEachOther()
    {
        var map = new GameMap(40, 40);
        MobileEntity eastbound = CreateLargeVehicle(16, 20, 1);
        MobileEntity westbound = CreateLargeVehicle(20, 20, 2);
        eastbound.BodyAngle = 0x40;
        westbound.BodyAngle = 0xC0;
        FixedVector2 eastTarget = CellPosition(34, 20);
        FixedVector2 westTarget = CellPosition(4, 20);
        eastbound.AssignGroupDestination(eastTarget, movementGroupId: 17);
        westbound.AssignGroupDestination(westTarget, movementGroupId: 17);
        map.AddEntity(eastbound);
        map.AddEntity(westbound);
        var movement = new UnitMovementSystem(map);

        for (int tick = 0;
             tick < 2500 && (eastbound.Position != eastTarget || westbound.Position != westTarget);
             tick++)
        {
            movement.AdvanceTick();
        }

        Assert.Equal(eastTarget, eastbound.Position);
        Assert.Equal(westTarget, westbound.Position);
    }

    /// <summary>
    /// Lets two opposing vehicles pass in a two-lane corridor where only one side is free.
    /// </summary>
    /// <remarks>
    /// Both vehicles drive in the lower lane, so both can only dodge into the upper one. When
    /// both did, they blocked each other there and swapped back and forth between the lanes.
    /// </remarks>
    [Fact]
    public void OpposingVehiclesPassWhereOnlyOneSideIsFree()
    {
        var map = new GameMap(40, 40);
        BlockOutsideCorridor(map, firstColumn: 8, lastColumn: 31, topRow: 19, bottomRow: 20);
        MobileEntity eastbound = CreateVehicle(16, 20, 1);
        MobileEntity westbound = CreateVehicle(18, 20, 2);
        eastbound.BodyAngle = 0x40;
        westbound.BodyAngle = 0xC0;
        FixedVector2 eastTarget = CellPosition(34, 20);
        FixedVector2 westTarget = CellPosition(4, 20);
        eastbound.AssignDestination(eastTarget);
        map.AddEntity(eastbound);
        map.AddEntity(westbound);
        var movement = new UnitMovementSystem(map);

        for (int tick = 0;
             tick < 2500 && (eastbound.Position != eastTarget || westbound.Position != westTarget);
             tick++)
        {
            if (tick == 5)
            {
                // The later order shifts the two blocked-tick counters against each other.
                westbound.AssignDestination(westTarget);
            }

            movement.AdvanceTick();
        }

        Assert.Equal(eastTarget, eastbound.Position);
        Assert.Equal(westTarget, westbound.Position);
    }

    /// <summary>
    /// Keeps an original destination when dynamic units make it temporarily unreachable.
    /// </summary>
    [Fact]
    public void DynamicRepathDoesNotReplaceOriginalDestination()
    {
        var map = new GameMap(12, 10);
        MobileEntity moving = CreateInfantry(2, 5, 1);
        MobileEntity blocker = CreateInfantry(7, 5, 2);
        FixedVector2 destination = blocker.Position;
        moving.AssignDestination(destination);
        for (int tick = 0; tick < 10; tick++)
        {
            moving.RegisterBlockedMovement();
        }

        map.AddEntity(moving);
        map.AddEntity(blocker);

        new UnitMovementSystem(map).AdvanceTick();

        Assert.Equal(destination, moving.Destination);
    }

    /// <summary>
    /// Lets two opposing whole-tile units pass in open terrain and reach their destinations.
    /// </summary>
    [Fact]
    public void OpposingUnitsPassAndReachOriginalDestinations()
    {
        var map = new GameMap(16, 12);
        MobileEntity eastbound = CreateVehicle(4, 6, 1);
        MobileEntity westbound = CreateVehicle(7, 6, 2);
        eastbound.BodyAngle = 0x40;
        westbound.BodyAngle = 0xC0;
        FixedVector2 eastTarget = CellPosition(12, 6);
        FixedVector2 westTarget = CellPosition(1, 6);
        eastbound.AssignDestination(eastTarget);
        westbound.AssignDestination(westTarget);
        map.AddEntity(eastbound);
        map.AddEntity(westbound);
        var movement = new UnitMovementSystem(map);
        bool usedSideStep = false;

        for (int tick = 0;
             tick < 800 && (eastbound.Position != eastTarget || westbound.Position != westTarget);
             tick++)
        {
            movement.AdvanceTick();
            usedSideStep |= UnitNavigationGrid.GetCell(eastbound.Position).Y != 6 ||
                UnitNavigationGrid.GetCell(westbound.Position).Y != 6;
        }

        Assert.True(usedSideStep);
        Assert.Equal(eastTarget, eastbound.Position);
        Assert.Equal(westTarget, westbound.Position);
    }

    /// <summary>
    /// Lets two opposing units that share tiles pass each other inside their own tile row.
    /// </summary>
    /// <remarks>
    /// Whole-tile units have to side-step into a neighboring row to pass, which is what
    /// <see cref="OpposingUnitsPassAndReachOriginalDestinations"/> verifies. Units that share
    /// tiles dodge into another sub-cell row of the same tile row instead.
    /// </remarks>
    [Fact]
    public void OpposingSubCellUnitsPassInsideTheirOwnTileRow()
    {
        var map = new GameMap(16, 12);
        MobileEntity eastbound = CreateInfantry(4, 6, 1);
        MobileEntity westbound = CreateInfantry(7, 6, 2);
        eastbound.BodyAngle = 0x40;
        westbound.BodyAngle = 0xC0;
        FixedVector2 eastTarget = UnitSubCell.GetWorldPosition(new Point(12, 6), slot: 0);
        FixedVector2 westTarget = UnitSubCell.GetWorldPosition(new Point(1, 6), slot: 0);
        eastbound.AssignDestination(eastTarget);
        westbound.AssignDestination(westTarget);
        map.AddEntity(eastbound);
        map.AddEntity(westbound);
        var movement = new UnitMovementSystem(map);
        bool usedDifferentSubCellRows = false;
        bool leftTheTileRow = false;

        for (int tick = 0;
             tick < 800 && (eastbound.Position != eastTarget || westbound.Position != westTarget);
             tick++)
        {
            movement.AdvanceTick();
            usedDifferentSubCellRows |= UnitSubCell.GetSubCell(eastbound.Position).Y !=
                UnitSubCell.GetSubCell(westbound.Position).Y;
            leftTheTileRow |= UnitNavigationGrid.GetCell(eastbound.Position).Y != 6 ||
                UnitNavigationGrid.GetCell(westbound.Position).Y != 6;
        }

        Assert.Equal(eastTarget, eastbound.Position);
        Assert.Equal(westTarget, westbound.Position);
        Assert.True(usedDifferentSubCellRows);
        Assert.False(leftTheTileRow);
    }

    /// <summary>
    /// Makes A* prefer a free parallel lane over cells claimed by another unit's short route.
    /// </summary>
    [Fact]
    public void CongestionCostsPreferUnclaimedParallelRoute()
    {
        var map = new GameMap(16, 12);
        MobileEntity moving = CreateInfantry(2, 6, 1);
        MobileEntity traffic = CreateInfantry(11, 6, 2);
        traffic.SetNavigationPath(
            Enumerable.Range(4, 7).Select(column => CellPosition(column, 6)));
        map.AddEntity(moving);
        map.AddEntity(traffic);
        var navigationMap = new UnitNavigationMap(map);
        IReadOnlyDictionary<Point, int> congestion = UnitCongestionMap.Create(
            moving,
            [moving, traffic]);

        IReadOnlyList<FixedVector2> path = new AStarUnitPathfinder(navigationMap).FindPath(
            moving,
            new Point(13, 6),
            dynamicObstacles: null,
            congestion);

        Assert.NotEmpty(path);
        Assert.Contains(path, waypoint => UnitNavigationGrid.GetCell(waypoint).Y != 6);
        Assert.Equal(new Point(13, 6), UnitNavigationGrid.GetCell(path[^1]));
    }

    /// <summary>
    /// Produces identical state hashes while two peers resolve the same opposing traffic.
    /// </summary>
    [Fact]
    public void CongestionResolutionRemainsLockstepDeterministic()
    {
        LockstepGameState first = CreateOpposingState();
        LockstepGameState second = CreateOpposingState();
        Guid eastboundId = CreateEntityId(1);
        Guid westboundId = CreateEntityId(2);
        GameCommand[] commands =
        [
            new(1, 1, eastboundId, CellPosition(12, 6)),
            new(1, 2, westboundId, CellPosition(1, 6)),
        ];

        for (int tick = 1; tick <= 500; tick++)
        {
            IReadOnlyList<GameCommand> tickCommands = tick == 1 ? commands : [];
            first.ApplyTick(tick, tickCommands);
            second.ApplyTick(tick, tickCommands);
        }

        Assert.Equal(GameStateHasher.Compute(first), GameStateHasher.Compute(second));
        Assert.Equal(
            first.Map.Entities.OfType<MobileEntity>().Select(unit => unit.Position),
            second.Map.Entities.OfType<MobileEntity>().Select(unit => unit.Position));
    }

    /// <summary>
    /// Creates one exact one-cell movement intention.
    /// </summary>
    /// <param name="column">The target column.</param>
    /// <param name="row">The target row.</param>
    /// <returns>The deterministic translation intention.</returns>
    private static UnitMovementIntention CreateCellStep(int column, int row) => new(
        CellPosition(column, row),
        FixedVector2.FromPixels(MapTile.WidthInPixels, 0),
        ReachesWaypoint: false,
        BodyAngle: 0x40,
        IsRotationOnly: false);

    /// <summary>
    /// Creates a stable infantry unit at one exact navigation cell.
    /// </summary>
    /// <param name="column">The horizontal cell.</param>
    /// <param name="row">The vertical cell.</param>
    /// <param name="entityIndex">The stable entity identifier suffix.</param>
    /// <returns>The created unit.</returns>
    private static MobileEntity CreateInfantry(int column, int row, int entityIndex) =>
        UnitFactory.Create(
            UnitDefinitionCatalog.Get(6),
            CellPosition(column, row),
            ownerId: 1,
            CreateEntityId(entityIndex),
            armorUpgradeLevel: 0);

    /// <summary>
    /// Creates a stable whole-tile ground vehicle at one exact navigation cell.
    /// </summary>
    /// <param name="column">The horizontal cell.</param>
    /// <param name="row">The vertical cell.</param>
    /// <param name="entityIndex">The stable entity identifier suffix.</param>
    /// <returns>The created unit.</returns>
    private static MobileEntity CreateVehicle(int column, int row, int entityIndex) =>
        UnitFactory.Create(
            UnitDefinitionCatalog.Get(51),
            CellPosition(column, row),
            ownerId: 1,
            CreateEntityId(entityIndex),
            armorUpgradeLevel: 0);

    /// <summary>
    /// Creates a stable two-tile ground vehicle at one exact navigation cell.
    /// </summary>
    /// <param name="column">The horizontal cell.</param>
    /// <param name="row">The vertical cell.</param>
    /// <param name="entityIndex">The stable entity identifier suffix.</param>
    /// <returns>The created unit.</returns>
    private static MobileEntity CreateLargeVehicle(int column, int row, int entityIndex) =>
        UnitFactory.Create(
            UnitDefinitionCatalog.Get(42),
            CellPosition(column, row),
            ownerId: 1,
            CreateEntityId(entityIndex),
            armorUpgradeLevel: 0);

    /// <summary>
    /// Makes every tile outside one horizontal corridor impassable along its length.
    /// </summary>
    /// <param name="map">The map to change.</param>
    /// <param name="firstColumn">The first column of the corridor.</param>
    /// <param name="lastColumn">The last column of the corridor.</param>
    /// <param name="topRow">The first open row.</param>
    /// <param name="bottomRow">The last open row.</param>
    private static void BlockOutsideCorridor(
        GameMap map,
        int firstColumn,
        int lastColumn,
        int topRow,
        int bottomRow)
    {
        for (int column = firstColumn; column <= lastColumn; column++)
        {
            for (int row = 0; row < map.HeightInTiles; row++)
            {
                if (row < topRow || row > bottomRow)
                {
                    map.Tiles[column, row].Terrain = TerrainAttribute.Impassable;
                }
            }
        }
    }

    /// <summary>
    /// Creates a deterministic state containing two opposing infantry units.
    /// </summary>
    /// <returns>The initialized lockstep state.</returns>
    private static LockstepGameState CreateOpposingState()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(1, 42);
        MobileEntity eastbound = CreateInfantry(4, 6, 1);
        MobileEntity westbound = CreateInfantry(7, 6, 2);
        eastbound.BodyAngle = 0x40;
        westbound.BodyAngle = 0xC0;
        state.Map.AddEntity(eastbound);
        state.Map.AddEntity(westbound);
        return state;
    }

    /// <summary>
    /// Converts a navigation cell to its exact world position.
    /// </summary>
    /// <param name="column">The horizontal cell.</param>
    /// <param name="row">The vertical cell.</param>
    /// <returns>The exact world position.</returns>
    private static FixedVector2 CellPosition(int column, int row) =>
        FixedVector2.FromPixels(
            column * MapTile.WidthInPixels,
            row * MapTile.HeightInPixels);

    /// <summary>
    /// Creates one stable non-empty entity identifier.
    /// </summary>
    /// <param name="index">The numeric identifier suffix.</param>
    /// <returns>The stable identifier.</returns>
    private static Guid CreateEntityId(int index) =>
        new($"00000000-0000-0000-0000-{index:000000000000}");
}
