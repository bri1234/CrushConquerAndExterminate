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

using GameCoreLib.Docking;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Navigation;

namespace GameCoreLib.Economy;

/// <summary>
/// Advances vehicles ordered into a repair bay through queuing, docking, repair, and return.
/// </summary>
internal sealed class RepairBaySystem
{
    /// <summary>
    /// The Manhattan distance to the approach cell below which a vehicle must own the entrance.
    /// </summary>
    private const int QueueEntryDistanceInTiles = 7;

    /// <summary>The blocked ticks after which an unreachable repair bay is given up.</summary>
    private const int MaximumBlockedTargetTicks = 30;

    /// <summary>Repair accumulation steps per second.</summary>
    private const int OriginalTicksPerSecond = 30;

    /// <summary>Offset added to the repair bay upgrade level.</summary>
    private const int RepairRateLevelOffset = 2;

    private readonly GameMap _map;
    private readonly DockingPositionResolver _dockingResolver;
    private readonly DockingWaitingSlotResolver _waitingSlotResolver;
    private int _tick;

    /// <summary>
    /// Creates the deterministic repair-bay system for one gameplay state.
    /// </summary>
    /// <param name="map">The map containing vehicles and repair bays.</param>
    /// <param name="currentTick">The completed simulation tick, used to order queue tickets.</param>
    internal RepairBaySystem(GameMap map, int currentTick)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentOutOfRangeException.ThrowIfNegative(currentTick);
        _map = map;
        _dockingResolver = new DockingPositionResolver(map);
        _waitingSlotResolver = new DockingWaitingSlotResolver(map);
        _tick = currentTick;
    }

    /// <summary>
    /// Advances every vehicle with a repair order once against the rebuilt docking state.
    /// </summary>
    internal void AdvanceTick()
    {
        _tick = checked(_tick + 1);
        Vehicle[] ordered = _map.Entities
            .OfType<Vehicle>()
            .Where(vehicle => vehicle.RepairBayState != RepairBayState.None)
            .OrderBy(vehicle => vehicle.Id)
            .ToArray();

        // A vehicle that died on the way or inside the bay frees the entrance immediately.
        foreach (Vehicle vehicle in ordered.Where(vehicle => vehicle.IsDestroyed))
        {
            vehicle.ResetRepairBay();
        }

        Vehicle[] vehicles = ordered.Where(vehicle => !vehicle.IsDestroyed).ToArray();
        if (vehicles.Length != 0)
        {
            Dictionary<Guid, Building> buildings = _map.Entities
                .OfType<Building>()
                .ToDictionary(building => building.Id);
            var registry = new DockingQueueRegistry(CreateClaims(vehicles));
            ReserveEntrancesOfApproachingVehicles(vehicles, buildings, registry);
            foreach (Vehicle vehicle in vehicles)
            {
                AdvanceVehicle(vehicle, buildings, registry);
            }
        }

        UpdateRepairBayAnimations(vehicles);
    }

    /// <summary>
    /// Marks the repair bays that service a docked vehicle at the end of this tick.
    /// </summary>
    /// <param name="vehicles">The living ordered vehicles after this tick.</param>
    private void UpdateRepairBayAnimations(IEnumerable<Vehicle> vehicles)
    {
        var servicingRepairBayIds = new HashSet<Guid>();
        foreach (Vehicle vehicle in vehicles)
        {
            if (vehicle.RepairBayState == RepairBayState.Repairing &&
                vehicle.RepairBayEntityId is Guid repairBayId)
            {
                servicingRepairBayIds.Add(repairBayId);
            }
        }

        foreach (Building repairBay in _map.Entities.OfType<Building>().Where(
            building => building.IsRepairBay))
        {
            repairBay.SetRepairingVehicle(servicingRepairBayIds.Contains(repairBay.Id));
        }
    }

    /// <summary>
    /// Turns the repair phase of every ordered vehicle into a shared docking claim.
    /// </summary>
    /// <param name="vehicles">The living ordered vehicles in a deterministic order.</param>
    /// <returns>One claim per vehicle that currently holds or awaits an entrance.</returns>
    private static List<DockingClaim> CreateClaims(IEnumerable<Vehicle> vehicles)
    {
        var claims = new List<DockingClaim>();
        foreach (Vehicle vehicle in vehicles)
        {
            if (vehicle.RepairBayEntityId is not Guid repairBayId ||
                (!vehicle.IsDockingAtRepairBay && !vehicle.IsWaitingForRepairBay))
            {
                continue;
            }

            claims.Add(new DockingClaim(
                repairBayId,
                vehicle.Id,
                vehicle.IsDockingAtRepairBay,
                vehicle.RepairBayQueueTicket));
        }

        return claims;
    }

    /// <summary>
    /// Grants the entrance to the vehicles that have arrived at the docking area.
    /// </summary>
    /// <remarks>
    /// Reserving before any vehicle moves keeps the outcome independent of the iteration order:
    /// the arrival ticket decides who enters, not who happens to be advanced first.
    /// </remarks>
    /// <param name="vehicles">The living ordered vehicles.</param>
    /// <param name="buildings">The structures of this tick indexed by identifier.</param>
    /// <param name="registry">The docking state of this tick.</param>
    private void ReserveEntrancesOfApproachingVehicles(
        IEnumerable<Vehicle> vehicles,
        IReadOnlyDictionary<Guid, Building> buildings,
        DockingQueueRegistry registry)
    {
        var candidates = new List<(Vehicle Vehicle, Guid RepairBayId)>();
        foreach (Vehicle vehicle in vehicles)
        {
            if (vehicle.RepairBayEntityId is not Guid repairBayId ||
                !buildings.TryGetValue(repairBayId, out Building? repairBay))
            {
                continue;
            }

            if (vehicle.IsWaitingForRepairBay)
            {
                // Only the head of a queue may take the entrance; granting it to any other queued
                // vehicle would hold it for someone who never drives in.
                if (registry.IsQueueHead(repairBayId, vehicle.Id))
                {
                    candidates.Add((vehicle, repairBayId));
                }

                continue;
            }

            if (vehicle.RepairBayState != RepairBayState.TravellingToRepairBay ||
                !_dockingResolver.TryResolveActiveTarget(
                    vehicle,
                    repairBay,
                    out DockingPositions positions) ||
                DockingApproach.GetManhattanDistance(
                    UnitNavigationGrid.GetCell(vehicle.Position),
                    UnitNavigationGrid.GetCell(positions.ApproachPosition)) >=
                    QueueEntryDistanceInTiles)
            {
                continue;
            }

            candidates.Add((vehicle, repairBayId));
        }

        foreach ((Vehicle vehicle, Guid repairBayId) in candidates
            .OrderBy(candidate => candidate.Vehicle.RepairBayQueueTicket)
            .ThenBy(candidate => candidate.Vehicle.Id))
        {
            registry.TryOccupy(repairBayId, vehicle.Id);
        }
    }

    /// <summary>
    /// Advances one vehicle through its current repair phase.
    /// </summary>
    /// <param name="vehicle">The living ordered vehicle.</param>
    /// <param name="buildings">The structures of this tick indexed by identifier.</param>
    /// <param name="registry">The docking state of this tick.</param>
    private void AdvanceVehicle(
        Vehicle vehicle,
        IReadOnlyDictionary<Guid, Building> buildings,
        DockingQueueRegistry registry)
    {
        if (vehicle.RepairBayState == RepairBayState.ReturningToOrigin)
        {
            AdvanceReturn(vehicle);
            return;
        }

        Building? repairBay = vehicle.RepairBayEntityId is Guid repairBayId
            ? buildings.GetValueOrDefault(repairBayId)
            : null;
        if (vehicle.IsRepairBayOrderCancelled ||
            repairBay is null ||
            !RepairBayPolicy.IsUsable(repairBay, vehicle.OwnerId))
        {
            AbandonRepairBay(vehicle, repairBay, registry);
            return;
        }

        bool isTravelling = vehicle.RepairBayState == RepairBayState.TravellingToRepairBay;
        bool positionsResolved = isTravelling
            ? _dockingResolver.TryResolve(vehicle, repairBay, out DockingPositions positions)
            : _dockingResolver.TryResolveActiveTarget(vehicle, repairBay, out positions);
        if (!positionsResolved)
        {
            AbandonRepairBay(vehicle, repairBay, registry);
            return;
        }

        switch (vehicle.RepairBayState)
        {
            case RepairBayState.TravellingToRepairBay:
                AdvanceTravel(vehicle, repairBay, positions, registry);
                break;
            case RepairBayState.WaitingForRepairBay:
                AdvanceWaiting(vehicle, repairBay, positions, registry);
                break;
            case RepairBayState.BackingIntoRepairBay:
                AdvanceBacking(vehicle, repairBay, positions);
                break;
            case RepairBayState.Repairing:
                AdvanceRepairing(vehicle, repairBay, positions);
                break;
            case RepairBayState.LeavingRepairBay:
                AdvanceLeaving(vehicle, registry);
                break;
            default:
                throw new InvalidOperationException(
                    $"Vehicle {vehicle.Id} has unsupported repair state {vehicle.RepairBayState}.");
        }
    }

    /// <summary>
    /// Moves a vehicle to the approach cell, queuing it when another vehicle owns the entrance.
    /// </summary>
    /// <param name="vehicle">The travelling vehicle.</param>
    /// <param name="repairBay">The target repair bay.</param>
    /// <param name="positions">The resolved docking positions.</param>
    /// <param name="registry">The docking state of this tick.</param>
    private void AdvanceTravel(
        Vehicle vehicle,
        Building repairBay,
        DockingPositions positions,
        DockingQueueRegistry registry)
    {
        if (vehicle.BlockedMovementTicks >= MaximumBlockedTargetTicks)
        {
            // The entrance stays unreachable. Send the vehicle back instead of leaving it stuck
            // in front of an obstacle for the rest of the match.
            ReleaseEntrance(vehicle, registry);
            BeginReturn(vehicle);
            return;
        }

        Point vehicleCell = UnitNavigationGrid.GetCell(vehicle.Position);
        Point approachCell = UnitNavigationGrid.GetCell(positions.ApproachPosition);
        if (DockingApproach.GetManhattanDistance(vehicleCell, approachCell) <
                QueueEntryDistanceInTiles &&
            !registry.TryOccupy(repairBay.Id, vehicle.Id))
        {
            EnterWaitingQueue(vehicle, repairBay, positions, registry);
            return;
        }

        if (vehicle.Position != positions.ApproachPosition)
        {
            if (vehicle.Destination != positions.ApproachPosition)
            {
                vehicle.AssignRepairBayRoute(
                    RepairBayState.TravellingToRepairBay,
                    repairBay.Id,
                    positions.ApproachPosition);
            }

            return;
        }

        if (!DockingApproach.AlignForBacking(vehicle, positions.DockPosition))
        {
            return;
        }

        vehicle.AssignRepairBayDockingRoute(
            RepairBayState.BackingIntoRepairBay,
            repairBay.Id,
            [positions.DockPosition]);
    }

    /// <summary>
    /// Keeps a queued vehicle on its waiting slot until it heads the queue and the entrance is free.
    /// </summary>
    /// <param name="vehicle">The waiting vehicle.</param>
    /// <param name="repairBay">The target repair bay.</param>
    /// <param name="positions">The resolved docking positions.</param>
    /// <param name="registry">The docking state of this tick.</param>
    private void AdvanceWaiting(
        Vehicle vehicle,
        Building repairBay,
        DockingPositions positions,
        DockingQueueRegistry registry)
    {
        if (registry.IsQueueHead(repairBay.Id, vehicle.Id) &&
            registry.TryOccupy(repairBay.Id, vehicle.Id))
        {
            registry.Dequeue(repairBay.Id, vehicle.Id);
            vehicle.AssignRepairBayRoute(
                RepairBayState.TravellingToRepairBay,
                repairBay.Id,
                positions.ApproachPosition);
            return;
        }

        // Only re-resolve the slot once the vehicle stands still, so moving up in the queue never
        // interrupts a slot approach that is already running.
        if (vehicle.Position == vehicle.Destination)
        {
            EnterWaitingQueue(vehicle, repairBay, positions, registry);
        }
    }

    /// <summary>
    /// Appends a vehicle to the waiting queue of a repair bay and sends it to its waiting slot.
    /// </summary>
    /// <param name="vehicle">The vehicle that has to wait.</param>
    /// <param name="repairBay">The occupied repair bay.</param>
    /// <param name="positions">The resolved docking positions.</param>
    /// <param name="registry">The docking state of this tick.</param>
    private void EnterWaitingQueue(
        Vehicle vehicle,
        Building repairBay,
        DockingPositions positions,
        DockingQueueRegistry registry)
    {
        int queueTicket = vehicle.RepairBayQueueTicket > 0 ? vehicle.RepairBayQueueTicket : _tick;
        registry.Enqueue(repairBay.Id, vehicle.Id, queueTicket);
        int slotIndex = Math.Max(0, registry.GetQueuePosition(repairBay.Id, vehicle.Id));
        FixedVector2? waitingPosition = _waitingSlotResolver.Resolve(
            vehicle,
            repairBay,
            positions,
            slotIndex,
            registry.GetWaitingUnits(repairBay.Id));
        vehicle.AssignRepairBayWaitingRoute(repairBay.Id, waitingPosition, queueTicket);
    }

    /// <summary>
    /// Completes the scripted backwards docking move and starts the repair.
    /// </summary>
    /// <param name="vehicle">The backing vehicle.</param>
    /// <param name="repairBay">The target repair bay.</param>
    /// <param name="positions">The resolved docking positions.</param>
    private static void AdvanceBacking(
        Vehicle vehicle,
        Building repairBay,
        DockingPositions positions)
    {
        if (vehicle.Position != positions.DockPosition)
        {
            if (vehicle.Destination != positions.DockPosition)
            {
                vehicle.AssignRepairBayDockingRoute(
                    RepairBayState.BackingIntoRepairBay,
                    repairBay.Id,
                    [positions.DockPosition]);
            }

            return;
        }

        vehicle.BeginRepairing();
    }

    /// <summary>
    /// Restores the hit points of one repair tick and starts the exit once the vehicle is whole.
    /// </summary>
    /// <param name="vehicle">The stationary vehicle inside the repair bay.</param>
    /// <param name="repairBay">The repair bay currently servicing it.</param>
    /// <param name="positions">The retained docking positions.</param>
    private static void AdvanceRepairing(
        Vehicle vehicle,
        Building repairBay,
        DockingPositions positions)
    {
        if (vehicle.HitPoints < vehicle.MaximumHitPoints)
        {
            vehicle.ApplyRepair(GetScaledRepairPerTick(repairBay));
        }

        if (vehicle.HitPoints < vehicle.MaximumHitPoints)
        {
            return;
        }

        vehicle.AssignRepairBayDockingRoute(
            RepairBayState.LeavingRepairBay,
            repairBay.Id,
            [positions.ApproachPosition]);
    }

    /// <summary>
    /// Releases the entrance once the vehicle has completely cleared the building footprint.
    /// </summary>
    /// <param name="vehicle">The vehicle following an explicit leaving route.</param>
    /// <param name="registry">The docking state of this tick.</param>
    private static void AdvanceLeaving(Vehicle vehicle, DockingQueueRegistry registry)
    {
        if (vehicle.Position != vehicle.Destination)
        {
            return;
        }

        // The entrance becomes free exactly here, which lets the head of the queue drive in.
        ReleaseEntrance(vehicle, registry);
        BeginReturn(vehicle);
    }

    /// <summary>
    /// Ends the repair order once the vehicle is home or can no longer get there.
    /// </summary>
    /// <param name="vehicle">The returning vehicle.</param>
    private static void AdvanceReturn(Vehicle vehicle)
    {
        if (vehicle.Position == vehicle.Destination ||
            vehicle.BlockedMovementTicks >= MaximumBlockedTargetTicks)
        {
            FinishRepairOrder(vehicle);
        }
    }

    /// <summary>
    /// Gives up a repair bay that is gone or can no longer be reached.
    /// </summary>
    /// <remarks>
    /// A vehicle that already stands inside the building first drives back out. It occupies the
    /// blocking cells of the footprint there, so simply stopping would strand it inside.
    /// </remarks>
    /// <param name="vehicle">The vehicle whose repair bay became unusable.</param>
    /// <param name="repairBay">The retained repair bay, when the entity still exists.</param>
    /// <param name="registry">The docking state of this tick.</param>
    private void AbandonRepairBay(
        Vehicle vehicle,
        Building? repairBay,
        DockingQueueRegistry registry)
    {
        if (vehicle.IsDockingAtRepairBay &&
            repairBay is not null &&
            _dockingResolver.TryResolveActiveTarget(
                vehicle,
                repairBay,
                out DockingPositions positions))
        {
            if (vehicle.RepairBayState != RepairBayState.LeavingRepairBay)
            {
                vehicle.AssignRepairBayDockingRoute(
                    RepairBayState.LeavingRepairBay,
                    repairBay.Id,
                    [positions.ApproachPosition]);
                return;
            }

            AdvanceLeaving(vehicle, registry);
            return;
        }

        ReleaseEntrance(vehicle, registry);
        BeginReturn(vehicle);
    }

    /// <summary>
    /// Sends a vehicle back to its remembered origin cell, or ends the order without one.
    /// </summary>
    /// <param name="vehicle">The vehicle that has finished at the repair bay.</param>
    private static void BeginReturn(Vehicle vehicle)
    {
        if (vehicle.RepairBayOriginCell is not Point originCell)
        {
            FinishRepairOrder(vehicle);
            return;
        }

        vehicle.BeginReturnToOrigin(UnitNavigationGrid.GetWorldPosition(originCell));
    }

    /// <summary>
    /// Clears the repair order and lets a tanker resume its shuttle.
    /// </summary>
    /// <param name="vehicle">The vehicle whose repair order has ended.</param>
    private static void FinishRepairOrder(Vehicle vehicle)
    {
        if (vehicle.IsRepairBayOrderCancelled)
        {
            // The new order was held back while the vehicle drove out; hand it its destination
            // back now. Its action and target survived on the unit untouched.
            FixedVector2? pendingDestination = vehicle.PendingRepairBayDestination;
            vehicle.ResetRepairBay();
            if (pendingDestination is FixedVector2 destination)
            {
                vehicle.AssignDestination(destination);
            }

            return;
        }

        vehicle.ResetRepairBay();
        if (vehicle.IsTanker)
        {
            vehicle.ResetTankerAutomation();
        }
    }

    /// <summary>
    /// Removes a vehicle from the entrance and from the waiting queue of its repair bay.
    /// </summary>
    /// <param name="vehicle">The vehicle giving up its repair bay.</param>
    /// <param name="registry">The docking state of this tick.</param>
    private static void ReleaseEntrance(Vehicle vehicle, DockingQueueRegistry registry)
    {
        if (vehicle.RepairBayEntityId is Guid repairBayId)
        {
            registry.Release(repairBayId, vehicle.Id);
            registry.Dequeue(repairBayId, vehicle.Id);
        }
    }

    /// <summary>
    /// Gets the hit points one repair tick adds, scaled by the fixed-point accumulator scale.
    /// </summary>
    /// <param name="repairBay">The repair bay servicing the vehicle.</param>
    /// <returns>The scaled hit points of one tick.</returns>
    private static int GetScaledRepairPerTick(Building repairBay) =>
        checked((repairBay.UpgradeLevel + RepairRateLevelOffset) *
            Vehicle.RepairAccumulatorScale *
            OriginalTicksPerSecond /
            GameRules.TicksPerSecond);
}
