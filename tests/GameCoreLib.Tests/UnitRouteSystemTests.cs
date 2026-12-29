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

using GameCoreLib.Actions;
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
/// Verifies the routes a player lays out with shift and the left mouse button.
/// </summary>
public sealed class UnitRouteSystemTests
{
    /// <summary>The Remnants machine gunner.</summary>
    private const int GunnerDefinitionId = 6;

    /// <summary>The identifier shared by the units of one route order.</summary>
    private const uint PathId = 7;

    /// <summary>The ticks one leg of a route is given to finish.</summary>
    private const int LegTickBudget = 400;

    /// <summary>
    /// Verifies that a unit drives its stops in order and comes to rest on the last one.
    /// </summary>
    [Fact]
    public void UnitDrivesEveryStopAndStopsOnTheLast()
    {
        LockstepGameState state = CreateState();
        MobileEntity unit = AddUnit(state.Map, 5, 5);
        Point[] stops = [new(5, 12), new(12, 12), new(12, 5)];
        AppendRoute(state, unit, stops);

        var reached = new List<Point>();
        foreach (Point stop in stops)
        {
            RunUntil(state, () => UnitCell(unit) == stop);
            reached.Add(UnitCell(unit));
        }

        // Nothing is left to hand over, so the unit stands still from here on.
        Point restingCell = UnitCell(unit);
        for (int tick = 0; tick < 40; tick++)
        {
            state.ApplyTick(state.CurrentTick + 1, []);
        }

        Assert.Equal(stops, reached);
        Assert.Equal(restingCell, UnitCell(unit));
        Assert.Empty(unit.RouteWaypoints);
        Assert.Equal(0u, unit.RoutePathId);
        Assert.Equal(unit.Position, unit.Destination);
    }

    /// <summary>
    /// Verifies that the stops are driven in the order they were clicked.
    /// </summary>
    /// <remarks>
    /// Reaching all three stops is not enough on its own: a unit that ignored the order would
    /// still pass them, so the corner between the first two has to be seen as well.
    /// </remarks>
    [Fact]
    public void StopsAreDrivenInTheOrderTheyWereGiven()
    {
        LockstepGameState state = CreateState();
        MobileEntity unit = AddUnit(state.Map, 5, 5);
        AppendRoute(state, unit, [new Point(5, 12), new Point(12, 12)]);

        // The first stop leaves the route on the tick after the unit has come to stand on it.
        RunUntil(state, () => UnitCell(unit) == new Point(5, 12));
        RunUntil(state, () => unit.RouteWaypoints.Count == 1);
        Assert.Equal(CellPosition(12, 12), unit.RouteWaypoints[0]);

        RunUntil(state, () => UnitCell(unit) == new Point(12, 12));
        RunUntil(state, () => unit.RouteWaypoints.Count == 0);
    }

    /// <summary>
    /// Verifies that the stop a unit is driving to stays part of its route.
    /// </summary>
    /// <remarks>
    /// The route is what the overlay draws. Handing the first stop over to the movement system
    /// and dropping it from the list at once would make a route of one stop invisible, and the
    /// first stop of a longer one would never be drawn at all.
    /// </remarks>
    [Fact]
    public void StopBeingDrivenToStaysPartOfTheRoute()
    {
        LockstepGameState state = CreateState();
        MobileEntity unit = AddUnit(state.Map, 5, 5);
        AppendRoute(state, unit, [new Point(5, 12)]);

        for (int tick = 0; tick < 5; tick++)
        {
            state.ApplyTick(state.CurrentTick + 1, []);
            Assert.Equal([CellPosition(5, 12)], unit.RouteWaypoints);
            Assert.Equal(PathId, unit.RoutePathId);
        }

        RunUntil(state, () => UnitCell(unit) == new Point(5, 12));
        RunUntil(state, () => unit.RouteWaypoints.Count == 0);

        Assert.Equal(0u, unit.RoutePathId);
    }

    /// <summary>
    /// Verifies that an ordinary move order throws the rest of the route away.
    /// </summary>
    [Fact]
    public void MoveOrderDropsTheRoute()
    {
        LockstepGameState state = CreateState();
        MobileEntity unit = AddUnit(state.Map, 5, 5);
        AppendRoute(state, unit, [new Point(5, 12), new Point(12, 12)]);

        state.ApplyTick(
            state.CurrentTick + 1,
            [new GameCommand(1, 50, unit.Id, CellPosition(20, 20))]);

        Assert.Empty(unit.RouteWaypoints);
        Assert.Equal(0u, unit.RoutePathId);
    }

    /// <summary>
    /// Verifies that a stop order throws the rest of the route away.
    /// </summary>
    [Fact]
    public void StopOrderDropsTheRoute()
    {
        LockstepGameState state = CreateState();
        MobileEntity unit = AddUnit(state.Map, 5, 5);
        AppendRoute(state, unit, [new Point(5, 12), new Point(12, 12)]);

        state.ApplyTick(
            state.CurrentTick + 1,
            [GameCommand.StopMovement(1, 50, unit.Id)]);

        Assert.Empty(unit.RouteWaypoints);
    }

    /// <summary>
    /// Verifies that an entity-targeted order replaces the route.
    /// </summary>
    [Fact]
    public void EntityOrderReplacesTheRoute()
    {
        LockstepGameState state = CreateState();
        MobileEntity unit = AddUnit(state.Map, 5, 5);
        AppendRoute(state, unit, [new Point(5, 12), new Point(12, 12)]);

        unit.AssignAction(UnitActionKind.Attack, Guid.NewGuid(), CellPosition(9, 9));

        Assert.Empty(unit.RouteWaypoints);
    }

    /// <summary>
    /// Verifies that a route order is refused for anything but an owned unit on the map.
    /// </summary>
    [Fact]
    public void RouteOrderNeedsAnOwnedUnitAndAPositionOnTheMap()
    {
        LockstepGameState state = CreateState();
        MobileEntity unit = AddUnit(state.Map, 5, 5);
        MobileEntity foreignUnit = AddUnit(state.Map, 8, 8, ownerId: 2);

        Assert.False(state.IsCommandValid(
            GameCommand.AppendRouteWaypoint(1, 1, foreignUnit.Id, CellPosition(9, 9), PathId)));
        Assert.False(state.IsCommandValid(
            GameCommand.AppendRouteWaypoint(1, 1, Guid.NewGuid(), CellPosition(9, 9), PathId)));
        Assert.False(state.IsCommandValid(
            GameCommand.AppendRouteWaypoint(1, 1, unit.Id, CellPosition(500, 500), PathId)));
        Assert.False(state.IsCommandValid(
            GameCommand.AppendRouteWaypoint(1, 1, unit.Id, CellPosition(9, 9), pathId: 0)));
        Assert.True(state.IsCommandValid(
            GameCommand.AppendRouteWaypoint(1, 1, unit.Id, CellPosition(9, 9), PathId)));
    }

    /// <summary>
    /// Verifies that a route stops growing at its cap.
    /// </summary>
    [Fact]
    public void RouteStopsGrowingAtItsCap()
    {
        LockstepGameState state = CreateState();
        MobileEntity unit = AddUnit(state.Map, 5, 5);
        for (int index = 0; index < GameRules.MaximumRouteWaypointCount; index++)
        {
            unit.AppendRouteWaypoint(CellPosition(9, 9), PathId);
        }

        Assert.False(state.IsCommandValid(
            GameCommand.AppendRouteWaypoint(1, 1, unit.Id, CellPosition(9, 9), PathId)));
    }

    /// <summary>
    /// Verifies that an unfinished route survives a snapshot with the same hash.
    /// </summary>
    [Fact]
    public void RouteSurvivesASnapshotRoundTrip()
    {
        LockstepGameState state = CreateState();
        MobileEntity unit = AddUnit(state.Map, 5, 5);
        AppendRoute(state, unit, [new Point(5, 12), new Point(12, 12)]);

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));
        MobileEntity restoredUnit = restored.Map.Entities
            .OfType<MobileEntity>()
            .Single(candidate => candidate.Id == unit.Id);

        Assert.Equal(unit.RouteWaypoints, restoredUnit.RouteWaypoints);
        Assert.Equal(unit.RoutePathId, restoredUnit.RoutePathId);
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>Creates a lockstep state on an empty open map.</summary>
    /// <returns>The prepared state.</returns>
    private static LockstepGameState CreateState()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, 42);
        var map = new GameMap(40, 40);
        map.AssignRandomSeed(20260904);
        state.AttachGameplayMap(map);
        return state;
    }

    /// <summary>Sends one route order for every stop and lets the first tick apply it.</summary>
    /// <param name="state">The state receiving the commands.</param>
    /// <param name="unit">The unit whose route grows.</param>
    /// <param name="stops">The clicked stops in tile coordinates.</param>
    private static void AppendRoute(
        LockstepGameState state,
        MobileEntity unit,
        IReadOnlyList<Point> stops)
    {
        state.ApplyTick(
            state.CurrentTick + 1,
            stops
                .Select((stop, index) => GameCommand.AppendRouteWaypoint(
                    unit.OwnerId,
                    checked((uint)index + 1),
                    unit.Id,
                    CellPosition(stop.X, stop.Y),
                    PathId))
                .ToArray());
        Assert.Equal(stops.Count, unit.RouteWaypoints.Count);
    }

    /// <summary>Advances ticks until a condition holds or the budget runs out.</summary>
    /// <param name="state">The advanced state.</param>
    /// <param name="condition">The condition awaited after each tick.</param>
    private static void RunUntil(LockstepGameState state, Func<bool> condition)
    {
        int lastTick = state.CurrentTick + LegTickBudget;
        while (state.CurrentTick < lastTick)
        {
            state.ApplyTick(state.CurrentTick + 1, []);
            if (condition())
            {
                return;
            }
        }

        Assert.Fail($"The awaited state was not reached within {LegTickBudget} ticks.");
    }

    /// <summary>Adds one unit of one player at a tile position.</summary>
    /// <param name="map">The map receiving the unit.</param>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <returns>The added unit.</returns>
    private static MobileEntity AddUnit(GameMap map, int tileX, int tileY, int ownerId = 1)
    {
        MobileEntity unit = UnitFactory.Create(
            UnitDefinitionCatalog.Get(GunnerDefinitionId),
            CellPosition(tileX, tileY),
            ownerId,
            Guid.NewGuid(),
            armorUpgradeLevel: 0);
        map.AddEntity(unit);
        return unit;
    }

    /// <summary>Gets the tile a unit currently stands on.</summary>
    /// <param name="unit">The unit to locate.</param>
    /// <returns>The tile coordinates.</returns>
    private static Point UnitCell(MobileEntity unit) =>
        UnitNavigationGrid.GetCell(unit.Position);

    /// <summary>Converts a tile-grid cell to its exact world position.</summary>
    /// <param name="tileX">The cell column.</param>
    /// <param name="tileY">The cell row.</param>
    /// <returns>The world position of the cell anchor.</returns>
    private static FixedVector2 CellPosition(int tileX, int tileY) =>
        FixedVector2.FromPixels(
            tileX * MapTile.WidthInPixels,
            tileY * MapTile.HeightInPixels);
}
