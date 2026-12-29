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
using GameCoreLib.Multiplayer;
using GameCoreLib.Navigation;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies deterministic unit data, pathfinding, formations, and movement resolution.
/// </summary>
public sealed class UnitNavigationTests
{
    /// <summary>Existing overlap at a producer exit must not prevent the fractional steps needed to leave it.</summary>
    [Fact]
    public void OverlappingInfantryAndExtractorCanSeparate()
    {
        var map = new GameMap(64, 48);
        var extractor = CreateUnit(45, 9, 19, 1);
        extractor.Position = FixedVector2.FromPixels(296, 608);
        var infantry = CreateInfantry(9, 18, 2);
        infantry.Position = FixedVector2.FromPixels(280, 568);
        map.AddEntity(extractor);
        map.AddEntity(infantry);
        var extractorStart = extractor.Position;
        var infantryStart = infantry.Position;
        extractor.AssignDestination(CellPosition(25, 32));
        infantry.AssignDestination(CellPosition(9, 14));
        var movement = new UnitMovementSystem(map);
        for (int tick = 0; tick < 600; tick++)
        {
            movement.AdvanceTick();
        }
        Assert.NotEqual(extractorStart, extractor.Position);
        Assert.NotEqual(infantryStart, infantry.Position);
        Assert.Equal(infantry.Destination, infantry.Position);
        Assert.False(UnitOccupancyFootprint.GetTileBounds(UnitDefinitionCatalog.Get(extractor.DefinitionId), extractor.Position)
            .Intersects(UnitOccupancyFootprint.GetTileBounds(UnitDefinitionCatalog.Get(infantry.DefinitionId), infantry.Position)));
    }

    /// <summary>
    /// Verifies movement values loaded directly from the embedded entity data.
    /// </summary>
    [Fact]
    public void UnitDefinitionsContainOriginalMovementValues()
    {
        UnitDefinition infantry = UnitDefinitionCatalog.Get(6);
        UnitDefinition amphibious = UnitDefinitionCatalog.Get(52);
        UnitDefinition aircraft = UnitDefinitionCatalog.Get(124);

        Assert.Equal(45, infantry.MovementSpeed);
        Assert.Equal(UnitMovementType.Troop, infantry.MovementType);
        Assert.Equal(5, infantry.MovementMask);
        Assert.Equal(UnitMovementType.Amphibious, amphibious.MovementType);
        Assert.Equal(3, amphibious.MovementMask);
        Assert.Equal(UnitMovementType.Air, aircraft.MovementType);
        Assert.Equal(7, aircraft.MovementMask);
    }

    /// <summary>
    /// Verifies that the occupied bounds include every blocked cell and exclude free rows.
    /// </summary>
    /// <remarks>
    /// The reserved rectangle of a building reaches as far up as its sprite is tall, while the
    /// mask marks the ground it rests on. Anything that asks where a building physically is —
    /// the pointer above all — uses the smaller rectangle.
    /// </remarks>
    [Fact]
    public void OccupiedBoundsHoldEveryBlockedCellOfEveryBuilding()
    {
        foreach (BuildingDefinition definition in BuildingDefinitionCatalog.All)
        {
            int definitionId = definition.Id;
            BuildingFootprint footprint = definition.Footprint;
            Rectangle occupied = footprint.OccupiedBounds;

            Assert.True(occupied.Width > 0 && occupied.Height > 0);
            Assert.True(
                occupied.Left >= 0 &&
                occupied.Top >= 0 &&
                occupied.Right <= footprint.WidthInTiles &&
                occupied.Bottom <= footprint.HeightInTiles,
                $"Building {definitionId} measures an area outside its own footprint.");

            for (int row = 0; row < footprint.HeightInTiles; row++)
            {
                for (int column = 0; column < footprint.WidthInTiles; column++)
                {
                    if (footprint.IsOccupiedCell(column, row))
                    {
                        Assert.True(
                            occupied.Contains(column, row),
                            $"Building {definitionId} blocks a cell outside its occupied area.");
                    }
                }
            }

            // Every row and column of the measured area carries at least one blocked cell,
            // which is what makes it the smallest such rectangle.
            for (int row = occupied.Top; row < occupied.Bottom; row++)
            {
                Assert.Contains(
                    Enumerable.Range(occupied.Left, occupied.Width),
                    column => footprint.IsOccupiedCell(column, row));
            }
        }
    }

    /// <summary>
    /// Anchors the occupied area of a building to the same grid as its complete footprint.
    /// </summary>
    [Fact]
    public void OccupiedTileBoundsSitInsideTheCompleteFootprint()
    {
        BuildingFootprint footprint = BuildingDefinitionCatalog.Get(72).Footprint;

        Rectangle complete = footprint.GetTileBounds(10, 10);
        Rectangle occupied = footprint.GetOccupiedTileBounds(10, 10);

        Assert.Equal(new Rectangle(8, 8, 4, 5), complete);
        Assert.Equal(new Rectangle(8, 10, 4, 2), occupied);
    }

    /// <summary>Infantry and vehicles may cross unoccupied cells within a building footprint.</summary>
    [Fact]
    public void FreeBuildingFootprintCellsStayPassable()
    {
        var map = new GameMap(16, 16);
        BuildingDefinition buildingDefinition = BuildingDefinitionCatalog.Get(75);
        var building = new Building(
            CellPosition(5, 5),
            buildingDefinition.MaximumHitPoints,
            ownerId: 1,
            buildingDefinition.Id,
            buildingDefinition.SpriteId);
        building.RestorePersistentState(new Guid("00000000-0000-0000-0000-000000000175"));
        map.AddEntity(building);
        BuildingFootprint footprint = buildingDefinition.Footprint;
        Rectangle bounds = footprint.GetTileBounds(5, 5);
        var navigationMap = new UnitNavigationMap(map);
        UnitDefinition infantry = UnitDefinitionCatalog.Get(6);
        UnitDefinition vehicle = UnitDefinitionCatalog.Get(51);

        for (int relativeRow = 0; relativeRow < footprint.HeightInTiles; relativeRow++)
        {
            for (int relativeColumn = 0; relativeColumn < footprint.WidthInTiles; relativeColumn++)
            {
                var cell = new Point(bounds.Left + relativeColumn, bounds.Top + relativeRow);
                bool expectedPassable = !footprint.IsOccupiedCell(relativeColumn, relativeRow);

                Assert.Equal(
                    expectedPassable,
                    navigationMap.IsCellPassable(infantry, cell));
                Assert.Equal(
                    expectedPassable,
                    navigationMap.IsCellPassable(vehicle, cell));
            }
        }

        Assert.Contains(
            Enumerable.Range(bounds.Left, bounds.Width),
            column => navigationMap.IsCellPassable(infantry, new Point(column, bounds.Bottom - 1)));
    }

    /// <summary>
    /// Verifies that gameplay pathfinding routes around the complete footprint of a static structure.
    /// </summary>
    [Fact]
    public void PathfinderAvoidsBuildingFootprint()
    {
        var map = new GameMap(12, 12);
        BuildingDefinition buildingDefinition = BuildingDefinitionCatalog.Get(75);
        var building = new Building(
            CellPosition(5, 5),
            buildingDefinition.MaximumHitPoints,
            ownerId: 1,
            buildingDefinition.Id,
            buildingDefinition.SpriteId);
        building.RestorePersistentState(new Guid("00000000-0000-0000-0000-000000000075"));
        map.AddEntity(building);
        Infantry unit = CreateInfantry(2, 5, 1);
        map.AddEntity(unit);

        IUnitPathfinder pathfinder = UnitPathfinderFactory.Create(map);
        IReadOnlyList<FixedVector2> path = pathfinder.FindPath(unit, new Point(9, 5));
        Rectangle buildingBounds = buildingDefinition.Footprint.GetTileBounds(5, 5);

        Assert.NotEmpty(path);
        Assert.DoesNotContain(path, waypoint =>
            buildingBounds.Contains(UnitNavigationGrid.GetCell(waypoint)));
        Assert.Equal(new Point(9, 5), UnitNavigationGrid.GetCell(path[^1]));
    }

    /// <summary>
    /// Verifies that a moving vehicle plans a new route when a building is placed on its route.
    /// </summary>
    /// <remarks>
    /// Argon placed a repair bay on the tile a new tanker was driving to; the tanker kept its old
    /// route, drove into the construction site and stayed trapped there for the rest of the match.
    /// </remarks>
    [Fact]
    public void MovingVehicleAvoidsABuildingPlacedOnItsRoute()
    {
        var map = new GameMap(20, 12);
        MobileEntity vehicle = CreateUnit(53, 2, 5, 1);
        map.AddEntity(vehicle);
        vehicle.AssignDestination(CellPosition(16, 5));
        var movement = new UnitMovementSystem(map);
        movement.AdvanceTick();

        BuildingDefinition buildingDefinition = BuildingDefinitionCatalog.Get(75);
        var building = new Building(
            CellPosition(9, 5),
            buildingDefinition.MaximumHitPoints,
            ownerId: 1,
            buildingDefinition.Id,
            buildingDefinition.SpriteId);
        building.RestorePersistentState(new Guid("00000000-0000-0000-0000-000000000275"));
        map.AddEntity(building);
        Rectangle bounds = buildingDefinition.Footprint.GetTileBounds(9, 5);

        for (int tick = 0; tick < 1200 && vehicle.Position != vehicle.Destination; tick++)
        {
            movement.AdvanceTick();
            Point cell = UnitNavigationGrid.GetCell(vehicle.Position);
            Assert.False(
                bounds.Contains(cell) &&
                buildingDefinition.Footprint.IsOccupiedCell(cell.X - bounds.Left, cell.Y - bounds.Top),
                $"The vehicle entered the building at {cell} in tick {tick}.");
        }

        Assert.Equal(new Point(16, 5), UnitNavigationGrid.GetCell(vehicle.Position));
    }

    /// <summary>
    /// Verifies that gameplay pathfinding prefers a safe detour over an enemy firing area.
    /// </summary>
    [Fact]
    public void PathfinderAvoidsEnemyThreatWhenSafeRouteExists()
    {
        var map = new GameMap(20, 15);
        MobileEntity unit = CreateUnit(
            definitionId: 6,
            column: 1,
            row: 7,
            entityIndex: 1);
        MobileEntity enemy = UnitFactory.Create(
            UnitDefinitionCatalog.Get(6),
            CellPosition(10, 7),
            ownerId: 2,
            CreateEntityId(2),
            armorUpgradeLevel: 0);
        map.AddEntity(unit);
        map.AddEntity(enemy);

        IUnitPathfinder pathfinder = UnitPathfinderFactory.Create(map);
        IReadOnlyList<FixedVector2> path = pathfinder.FindPath(unit, new Point(18, 7));
        var threatMap = new PlayerThreatMap(map, unit.OwnerId);

        Assert.NotEmpty(path);
        Assert.Equal(new Point(18, 7), UnitNavigationGrid.GetCell(path[^1]));
        Assert.DoesNotContain(path, waypoint =>
            threatMap.GetThreat(UnitNavigationGrid.GetCell(waypoint)) > 0);
    }

    /// <summary>
    /// Verifies that an owned armed unit does not create pathfinding cost for its owner.
    /// </summary>
    [Fact]
    public void PathfinderDoesNotAvoidFriendlyAttackRange()
    {
        var map = new GameMap(20, 15);
        MobileEntity unit = CreateUnit(
            definitionId: 6,
            column: 1,
            row: 7,
            entityIndex: 1);
        map.AddEntity(unit);
        map.AddEntity(CreateUnit(
            definitionId: 6,
            column: 10,
            row: 7,
            entityIndex: 2));

        IUnitPathfinder pathfinder = UnitPathfinderFactory.Create(map);
        IReadOnlyList<FixedVector2> path = pathfinder.FindPath(unit, new Point(18, 7));

        Assert.NotEmpty(path);
        Assert.All(path, waypoint => Assert.Equal(7, UnitNavigationGrid.GetCell(waypoint).Y));
    }

    /// <summary>
    /// Verifies that threat increases cost without making a threatened destination impassable.
    /// </summary>
    [Fact]
    public void PathfinderStillReachesThreatenedTarget()
    {
        var map = new GameMap(15, 15);
        MobileEntity unit = CreateUnit(
            definitionId: 6,
            column: 1,
            row: 7,
            entityIndex: 1);
        map.AddEntity(unit);
        map.AddEntity(UnitFactory.Create(
            UnitDefinitionCatalog.Get(6),
            CellPosition(10, 7),
            ownerId: 2,
            CreateEntityId(2),
            armorUpgradeLevel: 0));

        IUnitPathfinder pathfinder = UnitPathfinderFactory.Create(map);
        IReadOnlyList<FixedVector2> path = pathfinder.FindPath(unit, new Point(10, 7));

        Assert.NotEmpty(path);
        Assert.Equal(new Point(10, 7), UnitNavigationGrid.GetCell(path[^1]));
    }

    /// <summary>
    /// Verifies constant fixed-point speed on a diagonal route.
    /// </summary>
    [Fact]
    public void DiagonalMovementUsesDefinitionSpeedWithoutAxisAcceleration()
    {
        var map = new GameMap(12, 12);
        Infantry unit = CreateInfantry(2, 2, 1);
        unit.BodyAngle = 0x60;
        map.AddEntity(unit);
        unit.AssignDestination(CellPosition(8, 8));

        new UnitMovementSystem(map).AdvanceTick();

        double velocityX = unit.Velocity.X.RawValue / (double)Fixed64.OneRaw;
        double velocityY = unit.Velocity.Y.RawValue / (double)Fixed64.OneRaw;
        double speed = Math.Sqrt(velocityX * velocityX + velocityY * velocityY);
        Assert.Equal(velocityX, velocityY, precision: 9);
        Assert.Equal(
            42.1875 / GameRules.TicksPerSecond,
            speed,
            precision: 8);
        Assert.Equal(3, unit.Direction);
    }

    /// <summary>
    /// Keeps a vehicle facing in the direction of its final accepted movement step.
    /// </summary>
    [Fact]
    public void StoppedVehicleKeepsLastMovementDirection()
    {
        var map = new GameMap(12, 12);
        MobileEntity vehicle = CreateUnit(definitionId: 54, column: 2, row: 2, entityIndex: 1);
        map.AddEntity(vehicle);
        vehicle.AssignDestination(CellPosition(4, 2));
        var movement = new UnitMovementSystem(map);

        for (int tick = 0; tick < 100 && vehicle.Position != vehicle.Destination; tick++)
        {
            movement.AdvanceTick();
        }

        Assert.Equal(vehicle.Destination, vehicle.Position);
        Assert.Equal(FixedVector2.Zero, vehicle.Velocity);
        Assert.Equal(2, vehicle.Direction);
    }

    /// <summary>
    /// Verifies stable, non-overlapping formation assignments for differently sized units.
    /// </summary>
    [Fact]
    public void FormationTargetsDoNotOverlap()
    {
        var map = new GameMap(20, 20);
        MobileEntity large = CreateUnit(definitionId: 63, column: 2, row: 2, entityIndex: 1);
        MobileEntity small = CreateUnit(definitionId: 6, column: 3, row: 2, entityIndex: 2);
        map.AddEntity(large);
        map.AddEntity(small);

        IReadOnlyList<UnitMoveTarget> targets = UnitFormationPlanner.CreateTargets(
            map,
            [small, large],
            CellPosition(10, 10));

        Assert.Equal([large.Id, small.Id], targets.Select(target => target.UnitId));
        Rectangle largeBounds = GetTargetFootprint(targets[0], large);
        Rectangle smallBounds = GetTargetFootprint(targets[1], small);
        Assert.False(largeBounds.Intersects(smallBounds));
    }

    /// <summary>
    /// Verifies that two separately ordered units come to rest in different sub-cells.
    /// </summary>
    /// <remarks>
    /// Both orders request the same cell and are planned independently, so both units are
    /// assigned the same sub-cell. The unit that arrives second finds the assigned sub-cell
    /// taken and claims a free one instead.
    /// </remarks>
    [Fact]
    public void SeparateOrdersToOneCellRestInDifferentSubCells()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(1, 42);
        Infantry first = CreateInfantry(2, 3, 1);
        Infantry second = CreateInfantry(4, 3, 2);
        state.Map.AddEntity(first);
        state.Map.AddEntity(second);
        GameCommand[] commands =
        [
            new(1, 1, first.Id, CellPosition(3, 3)),
            new(1, 2, second.Id, CellPosition(3, 3)),
        ];

        for (int tick = 1; tick <= 60; tick++)
        {
            state.ApplyTick(tick, tick == 1 ? commands : []);
        }

        Assert.Equal(first.Destination, first.Position);
        Assert.Equal(second.Destination, second.Position);
        Assert.Equal(new Point(3, 3), UnitNavigationGrid.GetCell(first.Position));
        Assert.Equal(new Point(3, 3), UnitNavigationGrid.GetCell(second.Position));
        Assert.NotEqual(
            UnitSubCell.GetSubCell(first.Position),
            UnitSubCell.GetSubCell(second.Position));
    }

    /// <summary>
    /// Verifies that an active route participates in snapshot recovery and hashing.
    /// </summary>
    [Fact]
    public void NavigationRouteSurvivesSnapshotRecovery()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(1, 42);
        Infantry unit = CreateInfantry(2, 2, 1);
        state.Map.AddEntity(unit);
        state.ApplyTick(1, [new GameCommand(1, 1, unit.Id, CellPosition(9, 9))]);

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));
        MobileEntity restoredUnit = Assert.Single(restored.Map.Entities.OfType<MobileEntity>());

        Assert.Equal(unit.Destination, restoredUnit.Destination);
        Assert.Equal(unit.Velocity, restoredUnit.Velocity);
        Assert.Equal(unit.NavigationPath, restoredUnit.NavigationPath);
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>
    /// Verifies that movement stores only a short route window for moving units.
    /// </summary>
    [Fact]
    public void MovementStoresShortNavigationLookAhead()
    {
        var map = new GameMap(40, 10);
        Infantry unit = CreateInfantry(2, 5, 1);
        map.AddEntity(unit);
        unit.AssignDestination(CellPosition(35, 5));

        new UnitMovementSystem(map).AdvanceTick();

        Assert.NotEmpty(unit.NavigationPath);
        Assert.True(unit.NavigationPath.Count <= 12);
        Assert.NotEqual(unit.Destination, unit.NavigationPath[^1]);
    }

    /// <summary>
    /// Verifies that exhausting successive look-ahead windows still reaches the final target.
    /// </summary>
    [Fact]
    public void MovementReplansAfterEachLookAheadWindow()
    {
        var map = new GameMap(40, 10);
        Infantry unit = CreateInfantry(2, 5, 1);
        map.AddEntity(unit);
        FixedVector2 target = UnitSubCell.GetWorldPosition(new Point(35, 5), slot: 0);
        unit.AssignDestination(target);
        var movement = new UnitMovementSystem(map);

        for (int tick = 0; tick < 800 && unit.Position != target; tick++)
        {
            movement.AdvanceTick();
        }

        Assert.Equal(target, unit.Position);
        Assert.Empty(unit.NavigationPath);
    }

    /// <summary>
    /// Covers the last pixels of a route that ends inside the unit's own tile.
    /// </summary>
    /// <remarks>
    /// Paths are planned between tile anchors, so the grid has nothing left to plan once a unit
    /// stands in the tile of its destination. Without a direct final step the unit would count
    /// blocked ticks forever a few pixels short of the place everything else waits for it at.
    /// </remarks>
    [Fact]
    public void VehicleCoversTheLastPixelsInsideItsOwnTile()
    {
        var map = new GameMap(16, 16);
        FixedVector2 destination = CellPosition(6, 6);
        MobileEntity vehicle = UnitFactory.Create(
            UnitDefinitionCatalog.Get(54),
            FixedVector2.FromPixels(6 * MapTile.WidthInPixels, (6 * MapTile.HeightInPixels) - 3),
            ownerId: 1,
            CreateEntityId(1),
            armorUpgradeLevel: 0);
        map.AddEntity(vehicle);
        vehicle.AssignDestination(destination);
        var movement = new UnitMovementSystem(map);

        for (int tick = 0; tick < 60 && vehicle.Position != destination; tick++)
        {
            movement.AdvanceTick();
        }

        Assert.Equal(destination, vehicle.Position);
        Assert.Equal(0, vehicle.BlockedMovementTicks);
    }

    /// <summary>
    /// Walks an infantry unit onto a sub-cell of the tile it already stands in.
    /// </summary>
    /// <remarks>
    /// A tile anchor is not a sub-cell position, so the arrival slot the movement system claims
    /// becomes the accepted destination. That is what lets the systems waiting for an exact
    /// arrival see one.
    /// </remarks>
    [Fact]
    public void InfantryReachesASubCellInsideItsOwnTile()
    {
        var map = new GameMap(16, 16);
        Infantry unit = CreateInfantry(column: 6, row: 6, entityIndex: 1);
        map.AddEntity(unit);
        unit.AssignDestination(
            FixedVector2.FromPixels(
                6 * MapTile.WidthInPixels,
                (6 * MapTile.HeightInPixels) + 5));
        var movement = new UnitMovementSystem(map);

        for (int tick = 0; tick < 60 && unit.Position != unit.Destination; tick++)
        {
            movement.AdvanceTick();
        }

        Assert.Equal(unit.Destination, unit.Position);
        Assert.Equal(new Point(6, 6), UnitNavigationGrid.GetCell(unit.Position));
        Assert.Equal(0, unit.BlockedMovementTicks);
    }

    /// <summary>
    /// Turns a standing vehicle in place before it starts to drive.
    /// </summary>
    [Fact]
    public void StandingVehicleTurnsInPlaceBeforeMoving()
    {
        var map = new GameMap(16, 16);
        MobileEntity vehicle = CreateUnit(definitionId: 54, column: 6, row: 6, entityIndex: 1);
        map.AddEntity(vehicle);
        FixedVector2 startPosition = vehicle.Position;
        vehicle.AssignDestination(CellPosition(6, 12));
        var movement = new UnitMovementSystem(map);
        int anglePerTick = UnitTurning.GetAnglePerTick(UnitDefinitionCatalog.Get(54));

        movement.AdvanceTick();

        Assert.Equal(0x00 + anglePerTick, vehicle.BodyAngle);
        Assert.Equal(startPosition, vehicle.Position);
        Assert.Equal(FixedVector2.Zero, vehicle.Velocity);
        Assert.Equal(0, vehicle.BlockedMovementTicks);

        int turningTicks = 1;
        for (; turningTicks < 40 && vehicle.Velocity == FixedVector2.Zero; turningTicks++)
        {
            movement.AdvanceTick();
            if (vehicle.Velocity == FixedVector2.Zero)
            {
                Assert.Equal(startPosition, vehicle.Position);
            }
        }

        Assert.True(turningTicks > 1);
        Assert.NotEqual(FixedVector2.Zero, vehicle.Velocity);
        Assert.True(vehicle.Velocity.Y > Fixed64.Zero);

        for (int tick = 0; tick < 10 && vehicle.BodyAngle != 0x80; tick++)
        {
            movement.AdvanceTick();
        }

        Assert.Equal(0x80, vehicle.BodyAngle);
        Assert.Equal(4, vehicle.Direction);
    }

    /// <summary>
    /// Turns a faster vehicle in fewer ticks than a slower one.
    /// </summary>
    [Fact]
    public void FasterVehiclesTurnInFewerTicks()
    {
        int fastTicks = CountTurnTicksForReversal(definitionId: 51, entityIndex: 2);
        int slowTicks = CountTurnTicksForReversal(definitionId: 48, entityIndex: 3);

        Assert.True(fastTicks < slowTicks);
    }

    /// <summary>
    /// Flies a curve instead of turning on the spot when an aircraft reverses course.
    /// </summary>
    [Fact]
    public void AircraftFliesCurveInsteadOfTurningInPlace()
    {
        var map = new GameMap(32, 32);
        var aircraft = (Aircraft)CreateUnit(definitionId: 124, column: 16, row: 16, entityIndex: 1);
        aircraft.RestoreFlightState(
            AircraftFlightState.Flying,
            AircraftFlightRules.CruiseHeight,
            flightStateElapsedTicks: 0);
        aircraft.ApplyRotation(0x00);
        map.AddEntity(aircraft);
        FixedVector2 startPosition = aircraft.Position;
        FixedVector2 destination = CellPosition(16, 24);
        aircraft.AssignDestination(destination);
        var movement = new UnitMovementSystem(map);

        movement.AdvanceTick();

        Assert.NotEqual(FixedVector2.Zero, aircraft.Velocity);
        Assert.True(aircraft.Position.Y < startPosition.Y);

        bool leavesTheDirectLine = false;
        for (int tick = 1; tick < 400 && aircraft.Position != destination; tick++)
        {
            movement.AdvanceTick();
            leavesTheDirectLine |= aircraft.Position.X != startPosition.X;
            if (aircraft.Position != destination)
            {
                Assert.NotEqual(FixedVector2.Zero, aircraft.Velocity);
            }
        }

        Assert.True(leavesTheDirectLine);
        Assert.Equal(destination, aircraft.Position);
    }

    /// <summary>
    /// Counts the ticks one vehicle needs to reverse its heading before it drives.
    /// </summary>
    /// <param name="definitionId">The vehicle definition to move.</param>
    /// <param name="entityIndex">The stable test identity.</param>
    /// <returns>The number of ticks spent turning in place.</returns>
    private static int CountTurnTicksForReversal(int definitionId, int entityIndex)
    {
        var map = new GameMap(16, 16);
        MobileEntity vehicle = CreateUnit(definitionId, column: 6, row: 6, entityIndex);
        map.AddEntity(vehicle);
        vehicle.AssignDestination(CellPosition(6, 12));
        var movement = new UnitMovementSystem(map);
        int ticks = 0;
        while (ticks < 200 && vehicle.Velocity == FixedVector2.Zero)
        {
            movement.AdvanceTick();
            ticks++;
        }

        return ticks;
    }

    /// <summary>
    /// Creates one infantry unit at an exact cell with a stable identity.
    /// </summary>
    private static Infantry CreateInfantry(int column, int row, int entityIndex)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(6);
        var unit = new Infantry(
            CellPosition(column, row),
            definition.MaximumHitPoints,
            ownerId: 1,
            definition.DefinitionId,
            definition.SpriteId);
        unit.RestorePersistentState(CreateEntityId(entityIndex));
        return unit;
    }

    /// <summary>
    /// Creates one catalog unit at an exact cell with a stable identity.
    /// </summary>
    private static MobileEntity CreateUnit(int definitionId, int column, int row, int entityIndex)
    {
        return UnitFactory.Create(
            UnitDefinitionCatalog.Get(definitionId),
            CellPosition(column, row),
            ownerId: 1,
            CreateEntityId(entityIndex),
            armorUpgradeLevel: 0);
    }

    /// <summary>
    /// Gets one assigned unit's square navigation footprint.
    /// </summary>
    private static Rectangle GetTargetFootprint(UnitMoveTarget target, MobileEntity unit) =>
        UnitNavigationGrid.GetFootprintBounds(
            UnitNavigationGrid.GetCell(target.Destination),
            UnitDefinitionCatalog.Get(unit.DefinitionId).NavigationSizeInTiles);

    /// <summary>
    /// Converts a tile-grid cell to its exact world position.
    /// </summary>
    private static FixedVector2 CellPosition(int column, int row) =>
        FixedVector2.FromPixels(
            column * MapTile.WidthInPixels,
            row * MapTile.HeightInPixels);

    /// <summary>
    /// Creates a stable non-empty entity identifier for a test unit.
    /// </summary>
    private static Guid CreateEntityId(int index) =>
        new($"00000000-0000-0000-0000-{index:000000000000}");
}
