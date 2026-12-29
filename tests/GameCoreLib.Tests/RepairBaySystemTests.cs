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
using GameCoreLib.Docking;
using GameCoreLib.Economy;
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
/// Verifies the repair-bay order: approach, queuing, docking, repair, and return.
/// </summary>
public sealed class RepairBaySystemTests
{
    /// <summary>
    /// Drives a damaged vehicle into the repair bay and restores it to full hit points.
    /// </summary>
    [Fact]
    public void DamagedVehicleDocksAndIsRepaired()
    {
        var map = new GameMap(48, 48);
        Building repairBay = CreateBuilding(96, TilePosition(24, 24), ownerId: 1, idValue: 10);
        map.AddEntity(repairBay);
        Vehicle vehicle = CreateVehicle(54, TilePosition(20, 30), ownerId: 1, idValue: 1);
        map.AddEntity(vehicle);
        vehicle.ApplyDamage(vehicle.MaximumHitPoints / 2);
        Assert.True(new DockingPositionResolver(map).TryResolve(
            vehicle,
            repairBay,
            out DockingPositions positions));

        StartRepairOrder(vehicle, repairBay, positions);
        RepairBaySystem system = CreateSystem(map);
        bool docked = false;
        for (int tick = 0; tick < 2000 && vehicle.RepairBayState != RepairBayState.None; tick++)
        {
            new UnitMovementSystem(map).AdvanceTick();
            system.AdvanceTick();
            docked |= vehicle.RepairBayState == RepairBayState.Repairing;
        }

        Assert.True(docked, "The vehicle must enter the repair bay.");
        Assert.Equal(vehicle.MaximumHitPoints, vehicle.HitPoints);
        Assert.Equal(RepairBayState.None, vehicle.RepairBayState);
    }

    /// <summary>
    /// Reverses into the pixel-exact docking point of the Remnants repair bay.
    /// </summary>
    [Fact]
    public void VehicleReachesTheDockPosition()
    {
        var map = new GameMap(48, 48);
        Building repairBay = CreateBuilding(96, TilePosition(24, 24), ownerId: 1, idValue: 10);
        map.AddEntity(repairBay);
        Vehicle vehicle = CreateVehicle(54, TilePosition(20, 30), ownerId: 1, idValue: 1);
        map.AddEntity(vehicle);
        vehicle.ApplyDamage(vehicle.MaximumHitPoints / 2);
        Assert.True(new DockingPositionResolver(map).TryResolve(
            vehicle,
            repairBay,
            out DockingPositions positions));

        StartRepairOrder(vehicle, repairBay, positions);
        RepairBaySystem system = CreateSystem(map);
        for (int tick = 0; tick < 2000 && vehicle.RepairBayState != RepairBayState.Repairing; tick++)
        {
            new UnitMovementSystem(map).AdvanceTick();
            system.AdvanceTick();
        }

        Assert.Equal(RepairBayState.Repairing, vehicle.RepairBayState);
        Assert.Equal(positions.DockPosition, vehicle.Position);
    }

    /// <summary>
    /// Returns to the cell the vehicle stood on when it accepted the order.
    /// </summary>
    [Fact]
    public void RepairedVehicleReturnsToItsOriginCell()
    {
        var map = new GameMap(48, 48);
        Building repairBay = CreateBuilding(96, TilePosition(24, 24), ownerId: 1, idValue: 10);
        map.AddEntity(repairBay);
        Vehicle vehicle = CreateVehicle(54, TilePosition(20, 32), ownerId: 1, idValue: 1);
        map.AddEntity(vehicle);
        vehicle.ApplyDamage(vehicle.MaximumHitPoints / 2);
        Point originCell = UnitNavigationGrid.GetCell(vehicle.Position);
        Assert.True(new DockingPositionResolver(map).TryResolve(
            vehicle,
            repairBay,
            out DockingPositions positions));

        StartRepairOrder(vehicle, repairBay, positions);
        RepairBaySystem system = CreateSystem(map);
        bool returned = false;
        for (int tick = 0; tick < 4000 && vehicle.RepairBayState != RepairBayState.None; tick++)
        {
            new UnitMovementSystem(map).AdvanceTick();
            system.AdvanceTick();
            returned |= vehicle.RepairBayState == RepairBayState.ReturningToOrigin;
        }

        Assert.True(returned, "The vehicle must drive back after the repair.");
        Assert.Equal(originCell, UnitNavigationGrid.GetCell(vehicle.Position));
    }

    /// <summary>
    /// Restores three hit points per tick at upgrade level zero and ten at level five.
    /// </summary>
    /// <param name="upgradeLevel">The upgrade level of the repair bay.</param>
    /// <param name="expectedFirstTick">The hit points restored by the first repair tick.</param>
    [Theory]
    [InlineData(0, 3)]
    [InlineData(1, 4)]
    [InlineData(5, 10)]
    public void RepairRateFollowsTheUpgradeLevel(int upgradeLevel, int expectedFirstTick)
    {
        var map = new GameMap(48, 48);
        Building repairBay = CreateBuilding(96, TilePosition(24, 24), ownerId: 1, idValue: 10);
        for (int level = 0; level < upgradeLevel; level++)
        {
            repairBay.IncreaseUpgradeLevel(maximumTechnologyLevel: 5);
        }

        map.AddEntity(repairBay);
        Assert.Equal(upgradeLevel, repairBay.UpgradeLevel);

        Vehicle vehicle = CreateVehicle(54, TilePosition(20, 30), ownerId: 1, idValue: 1);
        map.AddEntity(vehicle);
        vehicle.ApplyDamage(vehicle.MaximumHitPoints / 2);
        Assert.True(new DockingPositionResolver(map).TryResolve(
            vehicle,
            repairBay,
            out DockingPositions positions));

        vehicle.AssignRepairBayOrigin(UnitNavigationGrid.GetCell(vehicle.Position));
        vehicle.AssignRepairBayRoute(
            RepairBayState.BackingIntoRepairBay,
            repairBay.Id,
            positions.DockPosition);
        vehicle.PlaceAt(positions.DockPosition);
        RepairBaySystem system = CreateSystem(map);

        // The first tick completes the docking move, the second one is the first repair tick.
        system.AdvanceTick();
        Assert.Equal(RepairBayState.Repairing, vehicle.RepairBayState);
        int before = vehicle.HitPoints;
        system.AdvanceTick();

        Assert.Equal(expectedFirstTick, vehicle.HitPoints - before);
    }

    /// <summary>
    /// Serves two vehicles one after another without ever sharing the entrance.
    /// </summary>
    [Fact]
    public void QueuedVehiclesDockOneAfterAnother()
    {
        var map = new GameMap(48, 48);
        Building repairBay = CreateBuilding(96, TilePosition(24, 24), ownerId: 1, idValue: 10);
        map.AddEntity(repairBay);
        Vehicle first = CreateVehicle(54, TilePosition(20, 30), ownerId: 1, idValue: 1);
        Vehicle second = CreateVehicle(54, TilePosition(18, 30), ownerId: 1, idValue: 2);
        map.AddEntity(first);
        map.AddEntity(second);
        first.ApplyDamage(first.MaximumHitPoints / 2);
        second.ApplyDamage(second.MaximumHitPoints / 2);
        Assert.True(new DockingPositionResolver(map).TryResolve(
            first,
            repairBay,
            out DockingPositions positions));

        StartRepairOrder(first, repairBay, positions);
        StartRepairOrder(second, repairBay, positions);
        RepairBaySystem system = CreateSystem(map);
        bool secondWaited = false;
        bool secondRepaired = false;
        for (int tick = 0; tick < 6000 && !secondRepaired; tick++)
        {
            new UnitMovementSystem(map).AdvanceTick();
            system.AdvanceTick();
            Assert.False(
                first.IsDockingAtRepairBay && second.IsDockingAtRepairBay,
                "Two vehicles must never occupy one repair bay at the same time.");
            secondWaited |= second.RepairBayState == RepairBayState.WaitingForRepairBay;
            secondRepaired |= second.RepairBayState == RepairBayState.Repairing;
        }

        Assert.True(secondWaited, "The second vehicle must wait for the occupied repair bay.");
        Assert.True(secondRepaired, "The second vehicle must be served after the first one.");
        Assert.Equal(first.MaximumHitPoints, first.HitPoints);
    }

    /// <summary>
    /// Sends a vehicle back out when its repair bay is destroyed while it is docked.
    /// </summary>
    [Fact]
    public void DestroyedRepairBayReleasesTheDockedVehicle()
    {
        var map = new GameMap(48, 48);
        Building repairBay = CreateBuilding(96, TilePosition(24, 24), ownerId: 1, idValue: 10);
        map.AddEntity(repairBay);
        Vehicle vehicle = CreateVehicle(54, TilePosition(20, 30), ownerId: 1, idValue: 1);
        map.AddEntity(vehicle);
        vehicle.ApplyDamage(vehicle.MaximumHitPoints / 2);
        Assert.True(new DockingPositionResolver(map).TryResolve(
            vehicle,
            repairBay,
            out DockingPositions positions));

        StartRepairOrder(vehicle, repairBay, positions);
        RepairBaySystem system = CreateSystem(map);
        for (int tick = 0; tick < 2000 && vehicle.RepairBayState != RepairBayState.Repairing; tick++)
        {
            new UnitMovementSystem(map).AdvanceTick();
            system.AdvanceTick();
        }

        Assert.Equal(RepairBayState.Repairing, vehicle.RepairBayState);
        repairBay.ApplyDamage(repairBay.MaximumHitPoints);
        for (int tick = 0; tick < 2000 && vehicle.RepairBayState != RepairBayState.None; tick++)
        {
            new UnitMovementSystem(map).AdvanceTick();
            system.AdvanceTick();
        }

        Assert.Equal(RepairBayState.None, vehicle.RepairBayState);
        Assert.NotEqual(positions.DockPosition, vehicle.Position);
    }

    /// <summary>
    /// Lets a new order take effect only after the vehicle has left the repair bay.
    /// </summary>
    /// <remarks>
    /// A docked vehicle stands on the blocking cells of the building and cannot path out of them,
    /// so the new destination has to wait for the scripted exit.
    /// </remarks>
    [Fact]
    public void NewOrderDuringRepairLeavesTheBuildingFirst()
    {
        var map = new GameMap(48, 48);
        Building repairBay = CreateBuilding(96, TilePosition(24, 24), ownerId: 1, idValue: 10);
        map.AddEntity(repairBay);
        Vehicle vehicle = CreateVehicle(54, TilePosition(20, 30), ownerId: 1, idValue: 1);
        map.AddEntity(vehicle);
        vehicle.ApplyDamage(vehicle.MaximumHitPoints / 2);
        Assert.True(new DockingPositionResolver(map).TryResolve(
            vehicle,
            repairBay,
            out DockingPositions positions));

        StartRepairOrder(vehicle, repairBay, positions);
        RepairBaySystem system = CreateSystem(map);
        for (int tick = 0; tick < 2000 && vehicle.RepairBayState != RepairBayState.Repairing; tick++)
        {
            new UnitMovementSystem(map).AdvanceTick();
            system.AdvanceTick();
        }

        Assert.Equal(RepairBayState.Repairing, vehicle.RepairBayState);
        int hitPointsWhenCancelled = vehicle.HitPoints;

        // This is what an applied move command does: assign the destination, then suspend.
        FixedVector2 target = TilePosition(12, 40);
        vehicle.AssignDestination(target);
        vehicle.CancelRepairBayOrder();

        for (int tick = 0; tick < 2000 && vehicle.Position != target; tick++)
        {
            new UnitMovementSystem(map).AdvanceTick();
            system.AdvanceTick();
        }

        Assert.Equal(RepairBayState.None, vehicle.RepairBayState);
        Assert.Equal(target, vehicle.Position);
        Assert.Equal(hitPointsWhenCancelled, vehicle.HitPoints);
    }

    /// <summary>
    /// Ends a cancelled repair order at once while the vehicle is still outside the building.
    /// </summary>
    [Fact]
    public void NewOrderBeforeDockingEndsTheRepairOrderImmediately()
    {
        var map = new GameMap(48, 48);
        Building repairBay = CreateBuilding(96, TilePosition(24, 24), ownerId: 1, idValue: 10);
        map.AddEntity(repairBay);
        Vehicle vehicle = CreateVehicle(54, TilePosition(8, 40), ownerId: 1, idValue: 1);
        map.AddEntity(vehicle);
        vehicle.ApplyDamage(vehicle.MaximumHitPoints / 2);
        Assert.True(new DockingPositionResolver(map).TryResolve(
            vehicle,
            repairBay,
            out DockingPositions positions));

        StartRepairOrder(vehicle, repairBay, positions);
        Assert.Equal(RepairBayState.TravellingToRepairBay, vehicle.RepairBayState);

        vehicle.CancelRepairBayOrder();

        Assert.Equal(RepairBayState.None, vehicle.RepairBayState);
        Assert.Null(vehicle.RepairBayEntityId);
        Assert.Null(vehicle.RepairBayOriginCell);
    }

    /// <summary>
    /// Carries a running repair order through a snapshot without changing the simulation.
    /// </summary>
    [Fact]
    public void RepairOrderSurvivesASnapshot()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(1, randomSeed: 7);
        Building repairBay = CreateBuilding(96, TilePosition(24, 24), ownerId: 1, idValue: 10);
        Vehicle vehicle = CreateVehicle(54, TilePosition(20, 30), ownerId: 1, idValue: 1);
        state.Map.AddEntity(repairBay);
        state.Map.AddEntity(vehicle);
        vehicle.ApplyDamage(vehicle.MaximumHitPoints / 2);

        GameCommand order = GameCommand.RepairVehicle(1, sequence: 1, vehicle.Id, repairBay.Id);
        Assert.True(state.IsCommandValid(order));
        state.ApplyTick(1, [order]);
        for (int tick = 2; tick <= 200 && vehicle.RepairBayState != RepairBayState.Repairing; tick++)
        {
            state.ApplyTick(tick, []);
        }

        Assert.Equal(RepairBayState.Repairing, vehicle.RepairBayState);

        // Snapshot in the middle of the repair, with a partial accumulator to carry across.
        int hitPointsWhenDocked = vehicle.HitPoints;
        int dockedTick = state.CurrentTick;
        for (int tick = dockedTick + 1; tick <= dockedTick + 5; tick++)
        {
            state.ApplyTick(tick, []);
        }

        Assert.True(vehicle.HitPoints > hitPointsWhenDocked, "The repair must have begun.");

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));
        Vehicle restoredVehicle = restored.Map.Entities.OfType<Vehicle>()
            .Single(candidate => candidate.Id == vehicle.Id);
        Assert.Equal(vehicle.RepairBayState, restoredVehicle.RepairBayState);
        Assert.Equal(vehicle.RepairBayEntityId, restoredVehicle.RepairBayEntityId);
        Assert.Equal(vehicle.RepairBayOriginCell, restoredVehicle.RepairBayOriginCell);

        int snapshotTick = state.CurrentTick;
        for (int tick = snapshotTick + 1; tick <= snapshotTick + 200; tick++)
        {
            state.ApplyTick(tick, []);
            restored.ApplyTick(tick, []);
        }

        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>Accepts only damaged vehicles.</summary>
    [Fact]
    public void OnlyDamagedVehiclesAreAcceptedAsActors()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(1, randomSeed: 7);
        Building repairBay = CreateBuilding(96, TilePosition(24, 24), ownerId: 1, idValue: 10);
        state.Map.AddEntity(repairBay);

        Vehicle damaged = CreateVehicle(54, TilePosition(20, 30), ownerId: 1, idValue: 1);
        Vehicle undamaged = CreateVehicle(54, TilePosition(18, 30), ownerId: 1, idValue: 2);
        UnitDefinition infantryDefinition = UnitDefinitionCatalog.Get(8);
        var infantry = new Infantry(
            TilePosition(16, 30),
            infantryDefinition.MaximumHitPoints,
            ownerId: 1,
            infantryDefinition.DefinitionId,
            infantryDefinition.SpriteId);
        infantry.RestorePersistentState(CreateId(3));
        UnitDefinition aircraftDefinition = UnitDefinitionCatalog.Get(124);
        var aircraft = new Aircraft(
            TilePosition(14, 30),
            aircraftDefinition.MaximumHitPoints,
            ownerId: 1,
            aircraftDefinition.DefinitionId,
            aircraftDefinition.SpriteId);
        aircraft.RestorePersistentState(CreateId(4));
        state.Map.AddEntity(damaged);
        state.Map.AddEntity(undamaged);
        state.Map.AddEntity(infantry);
        state.Map.AddEntity(aircraft);
        damaged.ApplyDamage(damaged.MaximumHitPoints / 2);
        infantry.ApplyDamage(infantry.MaximumHitPoints / 2);
        aircraft.ApplyDamage(aircraft.MaximumHitPoints / 2);

        Assert.True(state.IsCommandValid(
            GameCommand.RepairVehicle(1, sequence: 1, damaged.Id, repairBay.Id)));
        Assert.False(state.IsCommandValid(
            GameCommand.RepairVehicle(1, sequence: 2, undamaged.Id, repairBay.Id)));
        Assert.False(state.IsCommandValid(
            GameCommand.RepairVehicle(1, sequence: 3, infantry.Id, repairBay.Id)));
        Assert.False(state.IsCommandValid(
            GameCommand.RepairVehicle(1, sequence: 4, aircraft.Id, repairBay.Id)));
    }

    /// <summary>
    /// Rejects a repair-bay order whose building is no repair bay or belongs to another player.
    /// </summary>
    [Fact]
    public void RepairOrderRequiresAnOwnedRepairBay()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 7);
        Building ownRepairBay = CreateBuilding(96, TilePosition(24, 24), ownerId: 1, idValue: 10);
        Building enemyRepairBay = CreateBuilding(96, TilePosition(36, 36), ownerId: 2, idValue: 11);
        Building powerStation = CreateBuilding(84, TilePosition(12, 12), ownerId: 1, idValue: 12);
        Vehicle vehicle = CreateVehicle(54, TilePosition(20, 30), ownerId: 1, idValue: 1);
        state.Map.AddEntity(ownRepairBay);
        state.Map.AddEntity(enemyRepairBay);
        state.Map.AddEntity(powerStation);
        state.Map.AddEntity(vehicle);
        vehicle.ApplyDamage(vehicle.MaximumHitPoints / 2);

        Assert.True(state.IsCommandValid(
            GameCommand.RepairVehicle(1, sequence: 1, vehicle.Id, ownRepairBay.Id)));
        Assert.False(state.IsCommandValid(
            GameCommand.RepairVehicle(1, sequence: 2, vehicle.Id, enemyRepairBay.Id)));
        Assert.False(state.IsCommandValid(
            GameCommand.RepairVehicle(1, sequence: 3, vehicle.Id, powerStation.Id)));
    }

    /// <summary>
    /// Lets a repaired tanker pick its shuttle up again instead of standing still.
    /// </summary>
    [Fact]
    public void RepairedTankerResumesItsAutomation()
    {
        var map = new GameMap(48, 48);
        Building repairBay = CreateBuilding(96, TilePosition(24, 24), ownerId: 1, idValue: 10);
        map.AddEntity(repairBay);
        Vehicle tanker = CreateVehicle(48, TilePosition(20, 30), ownerId: 1, idValue: 1);
        map.AddEntity(tanker);
        tanker.ApplyDamage(tanker.MaximumHitPoints / 2);
        tanker.ParkTanker();
        Assert.True(new DockingPositionResolver(map).TryResolve(
            tanker,
            repairBay,
            out DockingPositions positions));

        StartRepairOrder(tanker, repairBay, positions);
        RepairBaySystem system = CreateSystem(map);
        for (int tick = 0; tick < 4000 && tanker.RepairBayState != RepairBayState.None; tick++)
        {
            new UnitMovementSystem(map).AdvanceTick();
            system.AdvanceTick();
        }

        Assert.Equal(RepairBayState.None, tanker.RepairBayState);
        Assert.Equal(tanker.MaximumHitPoints, tanker.HitPoints);
        Assert.Equal(TankerControlMode.Automatic, tanker.TankerControlMode);
        Assert.Equal(TankerState.Idle, tanker.TankerState);
    }

    /// <summary>
    /// Runs the operating animation of the repair bay only while a docked vehicle is repaired.
    /// </summary>
    [Fact]
    public void RepairBayAnimatesOnlyWhileItRepairsAVehicle()
    {
        var map = new GameMap(48, 48);
        Building repairBay = CreateBuilding(96, TilePosition(24, 24), ownerId: 1, idValue: 10);
        map.AddEntity(repairBay);
        Vehicle vehicle = CreateVehicle(54, TilePosition(20, 30), ownerId: 1, idValue: 1);
        map.AddEntity(vehicle);
        vehicle.ApplyDamage(vehicle.MaximumHitPoints / 2);
        Assert.True(new DockingPositionResolver(map).TryResolve(
            vehicle,
            repairBay,
            out DockingPositions positions));

        StartRepairOrder(vehicle, repairBay, positions);
        RepairBaySystem system = CreateSystem(map);
        Assert.False(repairBay.IsRepairingVehicle);
        bool animatedWhileRepairing = false;
        for (int tick = 0; tick < 2000 && vehicle.RepairBayState != RepairBayState.None; tick++)
        {
            new UnitMovementSystem(map).AdvanceTick();
            system.AdvanceTick();
            Assert.Equal(
                vehicle.RepairBayState == RepairBayState.Repairing,
                repairBay.IsRepairingVehicle);
            animatedWhileRepairing |= repairBay.IsRepairingVehicle;
        }

        Assert.True(animatedWhileRepairing, "The repair bay must animate during the repair.");
        Assert.Equal(RepairBayState.None, vehicle.RepairBayState);
        Assert.False(repairBay.IsRepairingVehicle);
    }

    /// <summary>
    /// Stops the operating animation when the repaired vehicle dies inside the repair bay.
    /// </summary>
    [Fact]
    public void RepairBayStopsAnimatingWhenTheDockedVehicleDies()
    {
        var map = new GameMap(48, 48);
        Building repairBay = CreateBuilding(96, TilePosition(24, 24), ownerId: 1, idValue: 10);
        map.AddEntity(repairBay);
        Vehicle vehicle = CreateVehicle(54, TilePosition(20, 30), ownerId: 1, idValue: 1);
        map.AddEntity(vehicle);
        vehicle.ApplyDamage(vehicle.MaximumHitPoints / 2);
        Assert.True(new DockingPositionResolver(map).TryResolve(
            vehicle,
            repairBay,
            out DockingPositions positions));

        StartRepairOrder(vehicle, repairBay, positions);
        RepairBaySystem system = CreateSystem(map);
        for (int tick = 0; tick < 2000 && vehicle.RepairBayState != RepairBayState.Repairing; tick++)
        {
            new UnitMovementSystem(map).AdvanceTick();
            system.AdvanceTick();
        }

        Assert.True(repairBay.IsRepairingVehicle);
        vehicle.ApplyDamage(vehicle.HitPoints);
        system.AdvanceTick();

        Assert.True(vehicle.IsDestroyed);
        Assert.False(repairBay.IsRepairingVehicle);
    }

    /// <summary>Retains the new move destination when command execution interrupts a docked repair, including after recovery.</summary>
    [Fact]
    public void MoveCommandAfterSnapshotLeavesRepairBayBeforeContinuing()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(1, randomSeed: 7);
        Building repairBay = CreateBuilding(96, TilePosition(24, 24), ownerId: 1, idValue: 10);
        Vehicle vehicle = CreateVehicle(54, TilePosition(20, 30), ownerId: 1, idValue: 1);
        state.Map.AddEntity(repairBay);
        state.Map.AddEntity(vehicle);
        vehicle.ApplyDamage(vehicle.MaximumHitPoints / 2);
        state.ApplyTick(1, [GameCommand.RepairVehicle(1, 1, vehicle.Id, repairBay.Id)]);
        for (int tick = 2; tick <= 200 && vehicle.RepairBayState != RepairBayState.Repairing; tick++)
        {
            state.ApplyTick(tick, []);
        }

        Assert.Equal(RepairBayState.Repairing, vehicle.RepairBayState);
        int hitPoints = vehicle.HitPoints;
        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(GameStateSnapshotCodec.Serialize(state));
        Vehicle restoredVehicle = restored.Map.Entities.OfType<Vehicle>().Single(unit => unit.Id == vehicle.Id);
        FixedVector2 destination = TilePosition(12, 40);
        var move = new GameCommand(1, 2, vehicle.Id, destination);
        int nextTick = state.CurrentTick + 1;
        state.ApplyTick(nextTick, [move]);
        restored.ApplyTick(nextTick, [move]);

        for (int elapsed = 0; elapsed < 2000 && vehicle.Position != destination; elapsed++)
        {
            nextTick++;
            state.ApplyTick(nextTick, []);
            restored.ApplyTick(nextTick, []);
        }

        Assert.Equal(RepairBayState.None, vehicle.RepairBayState);
        Assert.Equal(destination, vehicle.Position);
        Assert.Equal(destination, restoredVehicle.Position);
        Assert.Equal(hitPoints, vehicle.HitPoints);
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>
    /// Starts one repair order the way the applied command does.
    /// </summary>
    private static void StartRepairOrder(
        Vehicle vehicle,
        Building repairBay,
        DockingPositions positions)
    {
        vehicle.AssignRepairBayOrigin(UnitNavigationGrid.GetCell(vehicle.Position));
        vehicle.AssignRepairBayRoute(
            RepairBayState.TravellingToRepairBay,
            repairBay.Id,
            positions.ApproachPosition);
    }

    /// <summary>
    /// Creates the repair-bay system for one map.
    /// </summary>
    private static RepairBaySystem CreateSystem(GameMap map) => new(map, currentTick: 0);

    /// <summary>
    /// Creates one vehicle with full hit points and deterministic identity.
    /// </summary>
    private static Vehicle CreateVehicle(
        int definitionId,
        FixedVector2 position,
        int ownerId,
        int idValue)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(definitionId);
        var vehicle = new Vehicle(
            position,
            definition.MaximumHitPoints,
            ownerId,
            definitionId,
            definition.SpriteId);
        vehicle.RestorePersistentState(CreateId(idValue));
        return vehicle;
    }

    /// <summary>
    /// Creates one operational normal building with deterministic identity.
    /// </summary>
    private static Building CreateBuilding(
        int definitionId,
        FixedVector2 position,
        int ownerId,
        int idValue)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
        var building = new Building(
            position,
            definition.MaximumHitPoints,
            ownerId,
            definitionId,
            definition.SpriteId);
        building.RestorePersistentState(CreateId(idValue));
        return building;
    }

    /// <summary>
    /// Returns the top-left world position of one map tile.
    /// </summary>
    private static FixedVector2 TilePosition(int column, int row) =>
        FixedVector2.FromPixels(
            column * MapTile.WidthInPixels,
            row * MapTile.HeightInPixels);

    /// <summary>
    /// Creates a deterministic non-empty identifier from a small integer.
    /// </summary>
    private static Guid CreateId(int value)
    {
        Span<byte> bytes = stackalloc byte[16];
        BitConverter.TryWriteBytes(bytes, value);
        bytes[15] = 9;
        return new Guid(bytes);
    }
}
