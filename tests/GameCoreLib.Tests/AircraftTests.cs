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
/// Verifies the deterministic takeoff, cruise, and landing cycle of aircraft.
/// </summary>
public sealed class AircraftTests
{
    /// <summary>The catalog definition of the Remnants fighter.</summary>
    private const int FighterDefinitionId = 124;

    /// <summary>Keep paths, landings and turning aircraft in the camera area after restoring a match.</summary>
    [Fact]
    public void MatchBorderExcludesGroundPathsAndAircraft()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 11);
        state.Map.HasHiddenBorder = true;
        GameMap map = GameStateSnapshotCodec.Deserialize(GameStateSnapshotCodec.Serialize(state)).Map;
        var navigation = new UnitNavigationMap(map);
        UnitDefinition infantry = UnitDefinitionCatalog.Get(6);
        Assert.False(navigation.IsCellPassable(infantry, new Point(1, 5)));
        Assert.True(navigation.IsCellPassable(infantry, new Point(2, 5)));
        Assert.False(navigation.IsCellPassable(infantry, new Point(5, map.HeightInTiles - 2)));
        Assert.False(navigation.IsLandingCellAvailable(UnitDefinitionCatalog.Get(124), new Point(5, 1)));

        Aircraft fighter = CreateAircraft(2, 6);
        map.AddEntity(fighter);
        fighter.RestoreFlightState(AircraftFlightState.Flying, AircraftFlightRules.CruiseHeight, 0);
        fighter.ApplyRotation(0xc0);
        fighter.AssignDestination(CellPosition(0, 0));
        for (int tick = 0; tick < 40; tick++)
        {
            new UnitMovementSystem(map).AdvanceTick();
            Assert.True(fighter.Position.X >= CellPosition(2, 2).X);
            Assert.True(fighter.Position.Y >= CellPosition(2, 2).Y);
        }
    }

    /// <summary>
    /// Rejects negative heights and inconsistent restored flight state.
    /// </summary>
    [Fact]
    public void HeightIsValidated()
    {
        Aircraft aircraft = CreateAircraft(6, 6);

        Assert.Equal(AircraftFlightState.Parked, aircraft.FlightState);
        Assert.False(aircraft.IsAirborne);
        Assert.Equal(Fixed64.Zero, aircraft.Height);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            aircraft.RestoreFlightState(
                AircraftFlightState.Flying,
                Fixed64.FromInt32(-1),
                flightStateElapsedTicks: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            aircraft.RestoreFlightState(
                AircraftFlightState.Flying,
                Fixed64.FromInt32(64),
                flightStateElapsedTicks: -1));
    }

    /// <summary>
    /// Preserves height, flight stage, and stage clock through a state snapshot.
    /// </summary>
    [Fact]
    public void FlightStateSurvivesSnapshotRoundTrip()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, 42);
        state.AttachGameplayMap(new GameMap(16, 16));
        Aircraft aircraft = CreateAircraft(6, 6);
        aircraft.RestoreFlightState(
            AircraftFlightState.Landing,
            Fixed64.FromInt32(48),
            flightStateElapsedTicks: 3);
        aircraft.ApplyRotation(0x60);
        state.Map.AddEntity(aircraft);

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));
        Aircraft restoredAircraft = Assert.Single(restored.Map.Entities.OfType<Aircraft>());

        Assert.Equal(aircraft.Height, restoredAircraft.Height);
        Assert.Equal(aircraft.BodyAngle, restoredAircraft.BodyAngle);
        Assert.Equal(AircraftFlightState.Landing, restoredAircraft.FlightState);
        Assert.Equal(3, restoredAircraft.FlightStateElapsedTicks);
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>
    /// Takes off, cruises to the ordered cell, and lands there again.
    /// </summary>
    [Fact]
    public void MoveOrderRunsCompleteFlightCycle()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(1, 42);
        Aircraft aircraft = CreateAircraft(6, 6);
        state.Map.AddEntity(aircraft);
        FixedVector2 destination = CellPosition(20, 14);

        var observedStates = new List<AircraftFlightState>();
        Fixed64 maximumHeight = Fixed64.Zero;
        for (int tick = 1; tick <= 400; tick++)
        {
            state.ApplyTick(
                tick,
                tick == 1 ? [new GameCommand(1, 1, aircraft.Id, destination)] : []);
            if (observedStates.Count == 0 || observedStates[^1] != aircraft.FlightState)
            {
                observedStates.Add(aircraft.FlightState);
            }

            if (aircraft.Height > maximumHeight)
            {
                maximumHeight = aircraft.Height;
            }

            if (observedStates.Count == 4 && aircraft.FlightState == AircraftFlightState.Parked)
            {
                break;
            }
        }

        Assert.Equal(
            [
                AircraftFlightState.TakingOff,
                AircraftFlightState.Flying,
                AircraftFlightState.Landing,
                AircraftFlightState.Parked,
            ],
            observedStates);
        Assert.Equal(AircraftFlightRules.CruiseHeight, maximumHeight);
        Assert.Equal(Fixed64.Zero, aircraft.Height);
        Assert.Equal(destination, aircraft.Position);
        Assert.Contains(
            aircraft.BodyAngle,
            new[] { AircraftFlightRules.SouthEastLandingAngle, AircraftFlightRules.SouthWestLandingAngle });
    }

    /// <summary>
    /// Holds the drawn direction of an aircraft steady while it crosses the map diagonally.
    /// </summary>
    /// <remarks>
    /// An aircraft travels along its body angle. Rounding that step to one of the sixteen drawn
    /// directions would take it off the straight line to its waypoint, which turns the bearing
    /// back across the rounding boundary and flips the sprite between two neighbouring
    /// directions on every single tick.
    /// </remarks>
    [Fact]
    public void DiagonalFlightKeepsItsDrawnDirection()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(1, 42);
        Aircraft aircraft = CreateAircraft(5, 5);
        state.Map.AddEntity(aircraft);
        state.ApplyTick(
            1,
            [new GameCommand(1, 1, aircraft.Id, CellPosition(48, 33))]);

        var directions = new List<int>();
        for (int tick = 2; tick <= 600; tick++)
        {
            state.ApplyTick(tick, []);
            if (aircraft.FlightState == AircraftFlightState.Flying)
            {
                directions.Add(KkndDirectionAngle.ToSixteenDirection(aircraft.BodyAngle));
            }
        }

        int changes = directions.Where((direction, index) =>
            index > 0 && direction != directions[index - 1]).Count();

        Assert.NotEmpty(directions);
        Assert.True(
            changes <= 2,
            $"The drawn direction changed {changes} times over {directions.Count} cruise ticks.");
    }

    /// <summary>
    /// Recovers every tick of the flight cycle from a state snapshot.
    /// </summary>
    [Fact]
    public void EveryFlightCycleTickSurvivesSnapshotRecovery()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(1, 42);
        Aircraft aircraft = CreateAircraft(6, 6);
        state.Map.AddEntity(aircraft);

        for (int tick = 1; tick <= 400; tick++)
        {
            state.ApplyTick(
                tick,
                tick == 1 ? [new GameCommand(1, 1, aircraft.Id, CellPosition(12, 10))] : []);

            LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
                GameStateSnapshotCodec.Serialize(state));
            Aircraft restoredAircraft = Assert.Single(restored.Map.Entities.OfType<Aircraft>());

            Assert.Equal(aircraft.FlightState, restoredAircraft.FlightState);
            Assert.Equal(aircraft.Height, restoredAircraft.Height);
            Assert.Equal(aircraft.FlightStateElapsedTicks, restoredAircraft.FlightStateElapsedTicks);
            Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
            if (tick > 1 && aircraft.FlightState == AircraftFlightState.Parked)
            {
                return;
            }
        }

        Assert.Fail("The aircraft did not complete its flight cycle.");
    }

    /// <summary>
    /// Keeps an aircraft on the ground while it climbs to its cruise height.
    /// </summary>
    [Fact]
    public void AircraftDoesNotTranslateBeforeItReachesCruiseHeight()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(1, 42);
        Aircraft aircraft = CreateAircraft(6, 6);
        state.Map.AddEntity(aircraft);
        FixedVector2 start = aircraft.Position;
        int takeoffTicks = 0;

        for (int tick = 1; tick <= 400; tick++)
        {
            state.ApplyTick(
                tick,
                tick == 1 ? [new GameCommand(1, 1, aircraft.Id, CellPosition(20, 6))] : []);
            if (aircraft.FlightState != AircraftFlightState.TakingOff)
            {
                break;
            }

            takeoffTicks++;
            Assert.Equal(start, aircraft.Position);
            Assert.Equal(FixedVector2.Zero, aircraft.Velocity);
        }

        Assert.Equal(AircraftFlightState.Flying, aircraft.FlightState);
        Assert.True(takeoffTicks > 0);
    }

    /// <summary>
    /// Replaces a destination that forbids landing with the closest cell that permits it.
    /// </summary>
    [Fact]
    public void LandingUsesTheClosestCellThatSupportsVehicles()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(1, 42);
        FillTerrain(state.Map, new Rectangle(18, 12, 5, 5), TerrainAttribute.DeepWater);
        Aircraft aircraft = CreateAircraft(6, 6);
        state.Map.AddEntity(aircraft);

        state.ApplyTick(1, [new GameCommand(1, 1, aircraft.Id, CellPosition(20, 14))]);

        Point landingCell = UnitNavigationGrid.GetCell(aircraft.Destination);
        Assert.False(new Rectangle(18, 12, 5, 5).Contains(landingCell));
        Assert.Equal(
            TerrainAttribute.Open,
            state.Map.Tiles[landingCell.X, landingCell.Y].Terrain);

        // Three cells north is the closest cell outside the water, and the search
        // resolves the four equally close candidates by the smallest row.
        Assert.Equal(new Point(20, 11), landingCell);
    }

    /// <summary>
    /// Occupies the ground while parked, climbing, and descending, but not while cruising.
    /// </summary>
    [Fact]
    public void GroundOccupancyFollowsTheFlightStage()
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(FighterDefinitionId);
        var map = new GameMap(32, 32);
        Aircraft aircraft = CreateAircraft(6, 6);
        map.AddEntity(aircraft);
        var navigationMap = new UnitNavigationMap(map);

        Assert.Equal(AircraftFlightState.Parked, aircraft.FlightState);
        Assert.True(UnitOccupancyLayerResolver.OccupiesGround(aircraft, definition));
        Assert.False(navigationMap.IsLandingCellAvailable(
            definition,
            new Point(6, 6),
            CreateOccupiedCells(map)));

        // A starting aircraft keeps its cells during the first part of the climb.
        aircraft.RestoreFlightState(
            AircraftFlightState.TakingOff,
            AircraftFlightRules.GroundOccupancyReleaseHeight - Fixed64.FromRaw(1),
            flightStateElapsedTicks: 0);
        Assert.True(UnitOccupancyLayerResolver.OccupiesGround(aircraft, definition));

        aircraft.RestoreFlightState(
            AircraftFlightState.TakingOff,
            AircraftFlightRules.GroundOccupancyReleaseHeight,
            flightStateElapsedTicks: 0);
        Assert.False(UnitOccupancyLayerResolver.OccupiesGround(aircraft, definition));

        aircraft.RestoreFlightState(
            AircraftFlightState.Flying,
            AircraftFlightRules.CruiseHeight,
            flightStateElapsedTicks: 0);
        Assert.False(UnitOccupancyLayerResolver.OccupiesGround(aircraft, definition));
        Assert.True(navigationMap.IsLandingCellAvailable(
            definition,
            new Point(6, 6),
            CreateOccupiedCells(map)));

        // The landing cells are claimed when the approach begins, not at touchdown.
        aircraft.RestoreFlightState(
            AircraftFlightState.Landing,
            AircraftFlightRules.CruiseHeight,
            flightStateElapsedTicks: 0);
        Assert.True(UnitOccupancyLayerResolver.OccupiesGround(aircraft, definition));
        Assert.False(navigationMap.IsLandingCellAvailable(
            definition,
            new Point(6, 6),
            CreateOccupiedCells(map)));
    }

    /// <summary>
    /// Flies one straight leg across terrain a ground unit would have to route around.
    /// </summary>
    [Fact]
    public void AirborneAircraftFliesOneStraightLeg()
    {
        var barrier = new Rectangle(12, 0, 3, 32);
        LockstepGameState state = LockstepGameState.CreateInitialState(1, 42);
        FillTerrain(state.Map, barrier, TerrainAttribute.DeepWater);
        Aircraft aircraft = CreateAircraft(6, 6);
        state.Map.AddEntity(aircraft);
        FixedVector2 destination = CellPosition(20, 6);

        bool crossedTheBarrier = false;
        int routedTicks = 0;
        for (int tick = 1; tick <= 400; tick++)
        {
            state.ApplyTick(
                tick,
                tick == 1 ? [new GameCommand(1, 1, aircraft.Id, destination)] : []);
            if (aircraft.FlightState == AircraftFlightState.Flying)
            {
                crossedTheBarrier |= barrier.Contains(
                    UnitNavigationGrid.GetCell(aircraft.Position));
            }

            // The route stays one leg to the destination instead of a searched sequence
            // of cells, which is what lets the aircraft ignore the water. It is empty on
            // the arrival tick, where the movement system consumes the last waypoint.
            if (aircraft.NavigationPath.Count > 0)
            {
                Assert.Equal(new[] { aircraft.Destination }, aircraft.NavigationPath);
                routedTicks++;
            }

            if (tick > 1 && aircraft.FlightState == AircraftFlightState.Parked)
            {
                break;
            }
        }

        Assert.True(routedTicks > 0, "The aircraft never held a route.");
        Assert.True(crossedTheBarrier, "The aircraft did not cross the water.");
        Assert.Equal(destination, aircraft.Position);
    }

    /// <summary>
    /// Lets two cruising aircraft cover the same cells without blocking each other.
    /// </summary>
    [Fact]
    public void CruisingAircraftDoNotBlockEachOther()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(1, 42);
        Aircraft first = CreateAircraft(6, 6, entityIndex: 1);
        Aircraft second = CreateAircraft(6, 6, entityIndex: 2);
        state.Map.AddEntity(first);
        state.Map.AddEntity(second);
        foreach (Aircraft aircraft in new[] { first, second })
        {
            aircraft.RestoreFlightState(
                AircraftFlightState.Flying,
                AircraftFlightRules.CruiseHeight,
                flightStateElapsedTicks: 0);
        }

        FixedVector2 start = first.Position;
        FixedVector2 destination = CellPosition(20, 6);
        int sharedTicks = 0;
        for (int tick = 1; tick <= 40; tick++)
        {
            state.ApplyTick(
                tick,
                tick == 1
                    ? [
                        new GameCommand(1, 1, first.Id, destination),
                        new GameCommand(1, 1, second.Id, destination),
                    ]
                    : []);
            if (first.FlightState != AircraftFlightState.Flying ||
                second.FlightState != AircraftFlightState.Flying)
            {
                break;
            }

            Assert.Equal(first.Position, second.Position);
            Assert.Equal(0, first.BlockedMovementTicks);
            Assert.Equal(0, second.BlockedMovementTicks);
            sharedTicks++;
        }

        Assert.True(sharedTicks > 0, "The aircraft never cruised together.");
        Assert.NotEqual(start, first.Position);
    }

    /// <summary>
    /// Diverts the second aircraft when the first one claims the requested landing site.
    /// </summary>
    [Fact]
    public void TwoAircraftOrderedToOneCellLandOnDifferentCells()
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(FighterDefinitionId);
        LockstepGameState state = LockstepGameState.CreateInitialState(1, 42);
        Aircraft first = CreateAircraft(6, 6, entityIndex: 1);
        Aircraft second = CreateAircraft(6, 10, entityIndex: 2);
        state.Map.AddEntity(first);
        state.Map.AddEntity(second);
        FixedVector2 destination = CellPosition(20, 14);

        for (int tick = 1; tick <= 1200; tick++)
        {
            state.ApplyTick(
                tick,
                tick == 1
                    ? [
                        new GameCommand(1, 1, first.Id, destination),
                        new GameCommand(1, 1, second.Id, destination),
                    ]
                    : []);
            if (first.FlightState == AircraftFlightState.Parked &&
                second.FlightState == AircraftFlightState.Parked)
            {
                break;
            }
        }

        Assert.Equal(AircraftFlightState.Parked, first.FlightState);
        Assert.Equal(AircraftFlightState.Parked, second.FlightState);
        Assert.False(
            UnitOccupancyFootprint.GetTileBounds(definition, first.Position).Intersects(
                UnitOccupancyFootprint.GetTileBounds(definition, second.Position)),
            "Two parked aircraft must not share a cell.");
    }

    /// <summary>
    /// Sends a group of aircraft to landing cells instead of unreachable water.
    /// </summary>
    [Fact]
    public void FormationTargetsOfAircraftAreLandingCells()
    {
        var map = new GameMap(32, 32);
        FillTerrain(map, new Rectangle(18, 12, 5, 5), TerrainAttribute.DeepWater);
        Aircraft first = CreateAircraft(4, 4, entityIndex: 1);
        Aircraft second = CreateAircraft(4, 6, entityIndex: 2);
        map.AddEntity(first);
        map.AddEntity(second);

        IReadOnlyList<UnitMoveTarget> targets = UnitFormationPlanner.CreateTargets(
            map,
            [first, second],
            CellPosition(20, 14));

        Assert.Equal(2, targets.Count);
        Assert.Distinct(targets.Select(target => target.Destination));
        foreach (UnitMoveTarget target in targets)
        {
            Point cell = UnitNavigationGrid.GetCell(target.Destination);
            Assert.Equal(TerrainAttribute.Open, map.Tiles[cell.X, cell.Y].Terrain);
        }
    }

    /// <summary>
    /// Collects the ground cells occupied by units of one map.
    /// </summary>
    /// <param name="map">The map containing the units.</param>
    /// <returns>The blocked ground cells.</returns>
    private static IReadOnlySet<Point> CreateOccupiedCells(GameMap map)
    {
        var cells = new HashSet<Point>();
        foreach (MobileEntity unit in map.Entities.OfType<MobileEntity>())
        {
            UnitDefinition definition = UnitDefinitionCatalog.Get(unit.DefinitionId);
            if (!UnitOccupancyLayerResolver.OccupiesGround(unit, definition))
            {
                continue;
            }

            Rectangle footprint = UnitNavigationGrid.GetFootprintBounds(
                UnitNavigationGrid.GetCell(unit.Position),
                definition.NavigationSizeInTiles);
            for (int row = footprint.Top; row < footprint.Bottom; row++)
            {
                for (int column = footprint.Left; column < footprint.Right; column++)
                {
                    cells.Add(new Point(column, row));
                }
            }
        }

        return cells;
    }

    /// <summary>
    /// Replaces the terrain of one rectangular map area.
    /// </summary>
    /// <param name="map">The map to modify.</param>
    /// <param name="area">The modified cell area.</param>
    /// <param name="terrain">The applied terrain attribute.</param>
    private static void FillTerrain(GameMap map, Rectangle area, TerrainAttribute terrain)
    {
        for (int row = area.Top; row < area.Bottom; row++)
        {
            for (int column = area.Left; column < area.Right; column++)
            {
                map.Tiles[column, row].Terrain = terrain;
            }
        }
    }

    /// <summary>
    /// Creates one parked aircraft at an exact cell with a stable identity.
    /// </summary>
    /// <param name="column">The anchor cell column.</param>
    /// <param name="row">The anchor cell row.</param>
    /// <param name="entityIndex">The stable identity index.</param>
    /// <returns>The parked aircraft.</returns>
    private static Aircraft CreateAircraft(int column, int row, int entityIndex = 1) =>
        (Aircraft)UnitFactory.Create(
            UnitDefinitionCatalog.Get(FighterDefinitionId),
            CellPosition(column, row),
            ownerId: 1,
            new Guid($"00000000-0000-0000-0000-{entityIndex:000000000000}"),
            armorUpgradeLevel: 0);

    /// <summary>
    /// Converts a tile-grid cell to its exact world position.
    /// </summary>
    /// <param name="column">The cell column.</param>
    /// <param name="row">The cell row.</param>
    /// <returns>The world position of the cell anchor.</returns>
    private static FixedVector2 CellPosition(int column, int row) =>
        FixedVector2.FromPixels(
            column * MapTile.WidthInPixels,
            row * MapTile.HeightInPixels);
}
