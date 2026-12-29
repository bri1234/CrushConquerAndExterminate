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
using GameCoreLib.Production;

namespace GameCoreLib.Economy;

/// <summary>
/// Advances automatic and player-directed tanker travel, queuing, docking, and oil transfer.
/// </summary>
internal sealed class TankerSystem
{
    private const int MaximumBlockedTargetTicks = 30;

    /// <summary>
    /// The Manhattan distance to the approach cell below which a tanker must own the entrance.
    /// </summary>
    private const int QueueEntryDistanceInTiles = 5;

    private readonly GameMap _map;
    private readonly IReadOnlyDictionary<int, PlayerProductionState> _players;
    private readonly DockingPositionResolver _dockingResolver;
    private readonly DockingWaitingSlotResolver _waitingSlotResolver;
    private readonly TankerRouteAssignmentPlanner _routePlanner;
    private int _tick;

    /// <summary>
    /// Creates the deterministic tanker system for one gameplay state.
    /// </summary>
    /// <param name="map">The map containing tankers and compatible structures.</param>
    /// <param name="players">The active player economy states.</param>
    /// <param name="currentTick">The completed simulation tick, used to order queue tickets.</param>
    internal TankerSystem(
        GameMap map,
        IReadOnlyDictionary<int, PlayerProductionState> players,
        int currentTick)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(players);
        ArgumentOutOfRangeException.ThrowIfNegative(currentTick);
        _map = map;
        _players = players;
        _dockingResolver = new DockingPositionResolver(map);
        _waitingSlotResolver = new DockingWaitingSlotResolver(map);
        _routePlanner = new TankerRouteAssignmentPlanner(map, _dockingResolver);
        _tick = currentTick;
    }

    /// <summary>
    /// Advances every living tanker once against the rebuilt docking state of this tick.
    /// </summary>
    internal void AdvanceTick()
    {
        _tick = checked(_tick + 1);
        Vehicle[] allTankers = _map.Entities
            .OfType<Vehicle>()
            .Where(vehicle => vehicle.IsTanker)
            .OrderBy(vehicle => vehicle.Id)
            .ToArray();
        if (allTankers.Length == 0)
        {
            return;
        }

        Dictionary<Guid, Building> buildings = _map.Entities
            .OfType<Building>()
            .ToDictionary(building => building.Id);
        Vehicle[] tankers = allTankers
            .Where(vehicle => !vehicle.IsDestroyed && !vehicle.IsDormant &&
                // A repair order supersedes the tanker's shuttle orders.
                vehicle.RepairBayState == RepairBayState.None)
            .ToArray();
        _routePlanner.BeginTick();
        var registry = new TankerDockingRegistry(tankers);
        foreach (Vehicle tanker in allTankers)
        {
            DropUnusableShuttleHalves(tanker, buildings, registry);
        }

        if (tankers.Length == 0)
        {
            return;
        }

        ReserveEntrancesOfApproachingTankers(tankers, buildings, registry);
        foreach (Vehicle tanker in tankers)
        {
            AdvanceTanker(tanker, buildings, registry);
        }
    }

    /// <summary>
    /// Forgets every shuttle half whose structure is still there but can no longer serve.
    /// </summary>
    /// <param name="tanker">The tanker owning the shuttle.</param>
    /// <param name="buildings">The structures of this tick indexed by identifier.</param>
    /// <param name="registry">The docking state of this tick.</param>
    /// <remarks>
    /// A structure that is recycled or destroyed keeps its entity while its phases play out, so
    /// it stops being a usable half long before it disappears. Only
    /// <see cref="TankerRouteAssignmentPlanner.EnsureShuttle"/> revised the halves before, and
    /// that runs when a tanker goes idle — a tanker busy on its other leg therefore carried a
    /// dead reference for the whole recycling or destruction sequence, which
    /// <c>GameLevelArchiveData</c> rejects on every host tick. A half whose structure has
    /// vanished outright stays: that case is deliberately tolerated and the planner replaces it
    /// when the tanker next asks for work.
    /// </remarks>
    private static void DropUnusableShuttleHalves(
        Vehicle tanker,
        IReadOnlyDictionary<Guid, Building> buildings,
        TankerDockingRegistry registry)
    {
        foreach ((Guid? shuttleHalf, bool powerStation) in new[]
        {
            (tanker.AutomaticOilExtractorId, false),
            (tanker.AutomaticPowerStationId, true),
        })
        {
            if (shuttleHalf is not Guid structureId ||
                !buildings.TryGetValue(structureId, out Building? structure))
            {
                continue;
            }

            if (!TankerTargetPolicy.IsCompatible(tanker, structure) ||
                TankerTargetPolicy.IsPowerStation(tanker, structure) != powerStation)
            {
                TankerRouteAssignmentPlanner.DropStructure(tanker, structureId, registry);
            }
        }
    }

    /// <summary>
    /// Grants every free entrance to the tanker that reached its docking area first.
    /// </summary>
    /// <remarks>
    /// The docking state is rebuilt from the tanker states every tick and can only seed the
    /// tankers that are physically inside a structure. Without this pass the entrance would be
    /// decided anew every tick by the iteration order, and the tanker with the smallest identifier
    /// would take it from whoever approached first. The arrival ticket, which the tanker keeps for
    /// as long as it holds the target, restores that order for travelling and queued tankers
    /// alike.
    /// </remarks>
    /// <param name="tankers">The living tankers in a deterministic order.</param>
    /// <param name="buildings">The structures of this tick indexed by identifier.</param>
    /// <param name="registry">The docking state of this tick.</param>
    private void ReserveEntrancesOfApproachingTankers(
        IEnumerable<Vehicle> tankers,
        IReadOnlyDictionary<Guid, Building> buildings,
        TankerDockingRegistry registry)
    {
        var candidates = new List<(Vehicle Tanker, Guid TargetId)>();
        foreach (Vehicle tanker in tankers)
        {
            if (tanker.TankerTargetEntityId is not Guid targetId ||
                !buildings.ContainsKey(targetId))
            {
                continue;
            }

            if (tanker.IsWaitingForStructure)
            {
                // Only the head of a queue may take the entrance; granting it to any other queued
                // tanker would hold it for someone who never drives in.
                if (registry.IsQueueHead(targetId, tanker.Id))
                {
                    candidates.Add((tanker, targetId));
                }

                continue;
            }

            if (tanker.TankerState is not TankerState.TravellingToOilExtractor and
                    not TankerState.TravellingToPowerStation ||
                !_dockingResolver.TryResolveActiveTarget(
                    tanker,
                    buildings[targetId],
                    out DockingPositions positions) ||
                DockingApproach.GetManhattanDistance(
                    UnitNavigationGrid.GetCell(tanker.Position),
                    UnitNavigationGrid.GetCell(positions.ApproachPosition)) >=
                    QueueEntryDistanceInTiles)
            {
                continue;
            }

            if (tanker.TankerQueueTicket == 0)
            {
                tanker.AssignTankerQueueTicket(_tick);
            }

            candidates.Add((tanker, targetId));
        }

        foreach ((Vehicle tanker, Guid targetId) in candidates
            .OrderBy(candidate => candidate.Tanker.TankerQueueTicket)
            .ThenBy(candidate => candidate.Tanker.Id))
        {
            registry.TryOccupy(targetId, tanker.Id);
        }
    }

    /// <summary>
    /// Advances one tanker through its current phase.
    /// </summary>
    /// <param name="tanker">The living tanker.</param>
    /// <param name="buildings">The structures of this tick indexed by identifier.</param>
    /// <param name="registry">The docking state of this tick.</param>
    private void AdvanceTanker(
        Vehicle tanker,
        IReadOnlyDictionary<Guid, Building> buildings,
        TankerDockingRegistry registry)
    {
        if (tanker.TankerControlMode == TankerControlMode.ManualPosition)
        {
            AdvanceManualPosition(tanker);
            return;
        }

        Building? target = ResolveCurrentTarget(tanker, buildings);
        if (target is null && tanker.TankerState is
                TankerState.LeavingOilExtractor or
                TankerState.LeavingPowerStation)
        {
            AdvanceLeaving(tanker, buildings, registry);
            return;
        }

        if (target is null && TryStartEmergencyExit(tanker, buildings))
        {
            return;
        }

        if (target is null && tanker.TankerState != TankerState.Idle)
        {
            ReleaseEntrance(tanker, registry);
            tanker.ResetTankerAutomation();
        }

        if (tanker.TankerState == TankerState.Idle)
        {
            StartNextLeg(tanker, buildings, registry);
            return;
        }

        AdvanceActiveTanker(tanker, target!, buildings, registry);
    }

    /// <summary>
    /// Parks a tanker after it reaches a free position selected by the player.
    /// </summary>
    /// <param name="tanker">The manually controlled tanker.</param>
    private static void AdvanceManualPosition(Vehicle tanker)
    {
        if (tanker.TankerState == TankerState.MovingToManualPosition &&
            tanker.Position == tanker.Destination)
        {
            tanker.ParkTanker();
        }
    }

    /// <summary>
    /// Sends an idle tanker to the next half of its shuttle, choosing one when it has none.
    /// </summary>
    /// <param name="tanker">The idle tanker.</param>
    /// <param name="buildings">The structures of this tick indexed by identifier.</param>
    /// <param name="registry">The docking state of this tick.</param>
    private void StartNextLeg(
        Vehicle tanker,
        IReadOnlyDictionary<Guid, Building> buildings,
        TankerDockingRegistry registry)
    {
        _routePlanner.EnsureShuttle(tanker, buildings, registry);

        // A full tanker delivers. A partly filled one tops up first, unless no oil extractor is
        // left at all, in which case it delivers what it carries instead of standing still.
        bool needsPowerStation = tanker.TankContent == Vehicle.MaximumTankerContent ||
            tanker.TankContent > 0 && tanker.AutomaticOilExtractorId is null;
        Guid? targetId = needsPowerStation
            ? tanker.AutomaticPowerStationId
            : tanker.AutomaticOilExtractorId;
        if (targetId is not Guid structureId)
        {
            ClearEntranceWhileIdle(tanker, buildings, registry);
            return;
        }

        if (!buildings.TryGetValue(structureId, out Building? structure) ||
            !TankerTargetPolicy.IsCompatible(tanker, structure) ||
            TankerTargetPolicy.IsPowerStation(tanker, structure) != needsPowerStation ||
            !_dockingResolver.TryResolve(tanker, structure, out DockingPositions positions))
        {
            TankerRouteAssignmentPlanner.DropStructure(tanker, structureId, registry);
            ClearEntranceWhileIdle(tanker, buildings, registry);
            return;
        }

        tanker.AssignTankerRoute(
            needsPowerStation
                ? TankerState.TravellingToPowerStation
                : TankerState.TravellingToOilExtractor,
            structure.Id,
            positions.ApproachPosition);
    }

    /// <summary>
    /// Sends an idle tanker without work off the entrance it has just driven out of.
    /// </summary>
    /// <remarks>
    /// A leaving route always ends on the approach cell. A tanker that finds no further work there
    /// would keep that cell for itself and lock out the whole queue of the structure.
    /// </remarks>
    /// <param name="tanker">The idle tanker.</param>
    /// <param name="buildings">The structures of this tick indexed by identifier.</param>
    /// <param name="registry">The docking state of this tick.</param>
    private void ClearEntranceWhileIdle(
        Vehicle tanker,
        IReadOnlyDictionary<Guid, Building> buildings,
        TankerDockingRegistry registry)
    {
        if (tanker.Position != tanker.Destination)
        {
            return;
        }

        foreach (Guid? shuttleHalf in new[]
        {
            tanker.AutomaticOilExtractorId,
            tanker.AutomaticPowerStationId,
        })
        {
            if (shuttleHalf is not Guid structureId ||
                !buildings.TryGetValue(structureId, out Building? structure) ||
                !_dockingResolver.TryResolveActiveTarget(
                    tanker,
                    structure,
                    out DockingPositions positions) ||
                !DockingWaitingSlotResolver.IsBlockingEntrance(tanker, positions))
            {
                continue;
            }

            IReadOnlySet<Guid> waitingTankers = registry.GetWaitingUnits(structureId);
            FixedVector2? waitingPosition = _waitingSlotResolver.Resolve(
                tanker,
                structure,
                positions,
                waitingTankers.Count,
                waitingTankers);
            if (waitingPosition is FixedVector2 destination)
            {
                tanker.AssignDestination(destination);
            }

            return;
        }
    }

    /// <summary>
    /// Advances a tanker that retains a valid target structure.
    /// </summary>
    /// <param name="tanker">The active tanker.</param>
    /// <param name="target">The compatible target structure.</param>
    /// <param name="buildings">The structures of this tick indexed by identifier.</param>
    /// <param name="registry">The docking state of this tick.</param>
    private void AdvanceActiveTanker(
        Vehicle tanker,
        Building target,
        IReadOnlyDictionary<Guid, Building> buildings,
        TankerDockingRegistry registry)
    {
        if (tanker.PendingTankerTargetEntityId.HasValue ||
            tanker.PendingTankerDestination.HasValue)
        {
            if (tanker.TankerState is not TankerState.LeavingOilExtractor and
                not TankerState.LeavingPowerStation &&
                !TryStartExit(tanker, target))
            {
                ReleaseEntrance(tanker, registry);
                tanker.ResetTankerAutomation();
            }
            else if (tanker.TankerState is
                TankerState.LeavingOilExtractor or
                TankerState.LeavingPowerStation)
            {
                AdvanceLeaving(tanker, buildings, registry);
            }

            return;
        }

        bool isTravelling = tanker.TankerState is
            TankerState.TravellingToOilExtractor or
            TankerState.TravellingToPowerStation;
        bool positionsResolved = isTravelling
            ? _dockingResolver.TryResolve(tanker, target, out DockingPositions positions)
            : _dockingResolver.TryResolveActiveTarget(tanker, target, out positions);
        if (!positionsResolved)
        {
            ReleaseEntrance(tanker, registry);
            tanker.ResetTankerAutomation();
            return;
        }

        switch (tanker.TankerState)
        {
            case TankerState.TravellingToOilExtractor:
            case TankerState.TravellingToPowerStation:
                AdvanceNormalTravel(tanker, target, positions, registry);
                break;
            case TankerState.WaitingForOilExtractor:
            case TankerState.WaitingForPowerStation:
                AdvanceWaiting(tanker, target, positions, registry);
                break;
            case TankerState.BackingIntoOilExtractor:
            case TankerState.BackingIntoPowerStation:
                AdvanceBacking(tanker, target, positions);
                break;
            case TankerState.Loading:
                AdvanceLoading(tanker, target, positions);
                break;
            case TankerState.Unloading:
                AdvanceUnloading(tanker, target, positions);
                break;
            case TankerState.LeavingOilExtractor:
            case TankerState.LeavingPowerStation:
                AdvanceLeaving(tanker, buildings, registry);
                break;
            default:
                throw new InvalidOperationException(
                    $"Tanker {tanker.Id} has unsupported active state {tanker.TankerState}.");
        }
    }

    /// <summary>
    /// Moves a tanker to the approach cell, queuing it when another tanker owns the entrance.
    /// </summary>
    /// <param name="tanker">The travelling tanker.</param>
    /// <param name="target">The target structure.</param>
    /// <param name="positions">The resolved docking positions.</param>
    /// <param name="registry">The docking state of this tick.</param>
    private void AdvanceNormalTravel(
        Vehicle tanker,
        Building target,
        DockingPositions positions,
        TankerDockingRegistry registry)
    {
        if (tanker.BlockedMovementTicks >= MaximumBlockedTargetTicks)
        {
            // The entrance stays unreachable. Drop this half of the shuttle so the planner picks
            // another structure instead of leaving the tanker without any work.
            ReleaseEntrance(tanker, registry);
            TankerRouteAssignmentPlanner.DropStructure(tanker, target.Id, registry);
            tanker.ResetTankerAutomation();
            return;
        }

        Point tankerCell = UnitNavigationGrid.GetCell(tanker.Position);
        Point approachCell = UnitNavigationGrid.GetCell(positions.ApproachPosition);
        if (DockingApproach.GetManhattanDistance(tankerCell, approachCell) < QueueEntryDistanceInTiles &&
            !registry.TryOccupy(target.Id, tanker.Id))
        {
            EnterWaitingQueue(tanker, target, positions, registry);
            return;
        }

        if (tanker.Position != positions.ApproachPosition)
        {
            if (tanker.Destination != positions.ApproachPosition)
            {
                tanker.AssignTankerRoute(
                    tanker.TankerState,
                    target.Id,
                    positions.ApproachPosition);
            }

            return;
        }

        TankerState backingState = tanker.TankerState == TankerState.TravellingToOilExtractor
            ? TankerState.BackingIntoOilExtractor
            : TankerState.BackingIntoPowerStation;
        if (!DockingApproach.AlignForBacking(tanker, positions.DockPosition))
        {
            return;
        }

        tanker.AssignTankerDockingRoute(
            backingState,
            target.Id,
            [positions.DockPosition]);
    }

    /// <summary>
    /// Keeps a queued tanker on its waiting slot until it heads the queue and the entrance is free.
    /// </summary>
    /// <param name="tanker">The waiting tanker.</param>
    /// <param name="target">The target structure.</param>
    /// <param name="positions">The resolved docking positions.</param>
    /// <param name="registry">The docking state of this tick.</param>
    private void AdvanceWaiting(
        Vehicle tanker,
        Building target,
        DockingPositions positions,
        TankerDockingRegistry registry)
    {
        if (registry.IsQueueHead(target.Id, tanker.Id) &&
            registry.TryOccupy(target.Id, tanker.Id))
        {
            registry.Dequeue(target.Id, tanker.Id);
            tanker.AssignTankerRoute(
                TankerTargetPolicy.IsPowerStation(tanker, target)
                    ? TankerState.TravellingToPowerStation
                    : TankerState.TravellingToOilExtractor,
                target.Id,
                positions.ApproachPosition);
            return;
        }

        // Only re-resolve the slot once the tanker stands still, so moving up in the queue never
        // interrupts a slot approach that is already running.
        if (tanker.Position == tanker.Destination)
        {
            EnterWaitingQueue(tanker, target, positions, registry);
        }
    }

    /// <summary>
    /// Appends a tanker to the waiting queue of a structure and sends it to its waiting slot.
    /// </summary>
    /// <param name="tanker">The tanker that has to wait.</param>
    /// <param name="target">The occupied target structure.</param>
    /// <param name="positions">The resolved docking positions.</param>
    /// <param name="registry">The docking state of this tick.</param>
    private void EnterWaitingQueue(
        Vehicle tanker,
        Building target,
        DockingPositions positions,
        TankerDockingRegistry registry)
    {
        int queueTicket = tanker.TankerQueueTicket > 0 ? tanker.TankerQueueTicket : _tick;
        registry.Enqueue(target.Id, tanker.Id, queueTicket);
        int slotIndex = Math.Max(0, registry.GetQueuePosition(target.Id, tanker.Id));
        FixedVector2? waitingPosition = _waitingSlotResolver.Resolve(
            tanker,
            target,
            positions,
            slotIndex,
            registry.GetWaitingUnits(target.Id));
        tanker.AssignTankerWaitingRoute(
            TankerTargetPolicy.IsPowerStation(tanker, target),
            target.Id,
            waitingPosition,
            queueTicket);
    }

    /// <summary>
    /// Completes the scripted backwards docking move and starts the stationary transfer.
    /// </summary>
    /// <param name="tanker">The backing tanker.</param>
    /// <param name="target">The target structure.</param>
    /// <param name="positions">The resolved docking positions.</param>
    private static void AdvanceBacking(
        Vehicle tanker,
        Building target,
        DockingPositions positions)
    {
        if (tanker.Position != positions.DockPosition)
        {
            if (tanker.Destination != positions.DockPosition)
            {
                tanker.AssignTankerDockingRoute(
                    tanker.TankerState,
                    target.Id,
                    [positions.DockPosition]);
            }

            return;
        }

        if (tanker.TankerState == TankerState.BackingIntoOilExtractor)
        {
            if (tanker.TankContent < Vehicle.MaximumTankerContent)
            {
                tanker.BeginTankerLoading();
            }
            else
            {
                BeginLeaving(tanker, target, positions);
            }
        }
        else if (tanker.TankContent > 0)
        {
            tanker.BeginTankerUnloading(
                UpgradeEffectResolver.GetOilConversionFactor(target.UpgradeLevel));
        }
        else
        {
            BeginLeaving(tanker, target, positions);
        }
    }

    /// <summary>Waits for loading to start, then transfers the oil due on the 30-Hz clock.</summary>
    /// <param name="tanker">The stationary loading tanker.</param>
    /// <param name="target">The docked oil extractor.</param>
    /// <param name="positions">The target's retained docking positions.</param>
    private void AdvanceLoading(
        Vehicle tanker,
        Building target,
        DockingPositions positions)
    {
        int steps = tanker.AdvanceTankerLoadingDelay(TankerTiming.GetTransferSteps(_tick));
        if (steps == 0)
        {
            return;
        }

        int requested = Math.Min(steps, Vehicle.MaximumTankerContent - tanker.TankContent);

        int extracted = target.ExtractOil(requested);
        if (extracted == 0)
        {
            BeginLeaving(tanker, target, positions);
            return;
        }

        tanker.LoadOil(extracted);
        if (tanker.TankContent == Vehicle.MaximumTankerContent)
        {
            BeginLeaving(tanker, target, positions);
        }
    }

    /// <summary>Pays a resource packet on the global 32-step payment grid.</summary>
    /// <param name="tanker">The stationary unloading tanker.</param>
    /// <param name="target">The docked power station.</param>
    /// <param name="positions">The target's retained docking positions.</param>
    private void AdvanceUnloading(
        Vehicle tanker,
        Building target,
        DockingPositions positions)
    {
        if (!_players.TryGetValue(tanker.OwnerId, out PlayerProductionState? player))
        {
            BeginLeaving(tanker, target, positions);
            return;
        }

        if (!TankerTiming.IsPaymentTick(_tick))
        {
            return;
        }

        int resources = tanker.UnloadResources();
        if (resources > 0)
        {
            player.AddResources(resources);
        }

        if (tanker.TankerUnloadResources == 0)
        {
            BeginLeaving(tanker, target, positions);
        }
    }

    /// <summary>
    /// Starts the explicit forward route from the docking point back to the approach cell.
    /// </summary>
    /// <param name="tanker">The tanker leaving its target.</param>
    /// <param name="target">The docked structure.</param>
    /// <param name="positions">The target's docking positions.</param>
    private static void BeginLeaving(
        Vehicle tanker,
        Building target,
        DockingPositions positions)
    {
        TankerState leavingState = TankerTargetPolicy.IsPowerStation(tanker, target)
            ? TankerState.LeavingPowerStation
            : TankerState.LeavingOilExtractor;
        tanker.AssignTankerDockingRoute(
            leavingState,
            target.Id,
            [positions.ApproachPosition]);
    }

    /// <summary>
    /// Releases the entrance once the tanker has completely cleared the building footprint.
    /// </summary>
    /// <param name="tanker">The tanker following an explicit leaving route.</param>
    /// <param name="buildings">The structures of this tick indexed by identifier.</param>
    /// <param name="registry">The docking state of this tick.</param>
    private static void AdvanceLeaving(
        Vehicle tanker,
        IReadOnlyDictionary<Guid, Building> buildings,
        TankerDockingRegistry registry)
    {
        if (tanker.Position != tanker.Destination)
        {
            return;
        }

        // The entrance becomes free exactly here, which lets the head of the queue drive in.
        ReleaseEntrance(tanker, registry);
        if (tanker.PendingTankerTargetEntityId is Guid pendingTargetId)
        {
            if (buildings.TryGetValue(pendingTargetId, out Building? pendingTarget) &&
                TankerTargetPolicy.IsCompatible(tanker, pendingTarget))
            {
                tanker.StartQueuedManualTankerTarget(
                    TankerTargetPolicy.IsPowerStation(tanker, pendingTarget));
            }
            else
            {
                tanker.ResetTankerAutomation();
            }
        }
        else if (tanker.PendingTankerDestination.HasValue)
        {
            tanker.StartQueuedManualTankerMovement();
        }
        else
        {
            tanker.ResetTankerAutomation();
        }
    }

    /// <summary>
    /// Removes a tanker from the entrance and from the waiting queue of its current target.
    /// </summary>
    /// <param name="tanker">The tanker giving up its target.</param>
    /// <param name="registry">The docking state of this tick.</param>
    private static void ReleaseEntrance(Vehicle tanker, TankerDockingRegistry registry)
    {
        if (tanker.TankerTargetEntityId is Guid targetId)
        {
            registry.Release(targetId, tanker.Id);
            registry.Dequeue(targetId, tanker.Id);
        }
    }

    /// <summary>
    /// Starts a safe exit when a target structure becomes inoperable during docking or transfer.
    /// </summary>
    /// <param name="tanker">The tanker whose current target became invalid.</param>
    /// <param name="buildings">The structures of this tick indexed by identifier.</param>
    /// <returns>Whether a retained structure supplied an exit route.</returns>
    private bool TryStartEmergencyExit(
        Vehicle tanker,
        IReadOnlyDictionary<Guid, Building> buildings)
    {
        return tanker.IsDockingAtStructure &&
            tanker.TankerTargetEntityId is Guid targetId &&
            buildings.TryGetValue(targetId, out Building? retainedTarget) &&
            TryStartExit(tanker, retainedTarget);
    }

    /// <summary>
    /// Starts the shortest safe route from the current docking phase to the approach cell.
    /// </summary>
    /// <param name="tanker">The tanker leaving its current structure.</param>
    /// <param name="retainedTarget">The retained structure used to resolve the exit.</param>
    /// <returns>Whether the exit route could be assigned.</returns>
    private bool TryStartExit(Vehicle tanker, Building retainedTarget)
    {
        if (!_dockingResolver.TryResolveActiveTarget(
                tanker,
                retainedTarget,
                out DockingPositions positions))
        {
            return false;
        }

        TankerState leavingState = tanker.RequiresPowerStationTarget
            ? TankerState.LeavingPowerStation
            : TankerState.LeavingOilExtractor;
        tanker.AssignTankerDockingRoute(
            leavingState,
            retainedTarget.Id,
            [positions.ApproachPosition]);
        return true;
    }

    /// <summary>
    /// Resolves and validates the structure currently targeted by an active tanker.
    /// </summary>
    /// <param name="tanker">The active tanker.</param>
    /// <param name="buildings">The structures of this tick indexed by identifier.</param>
    /// <returns>The compatible structure, or <see langword="null"/> after it became invalid.</returns>
    private static Building? ResolveCurrentTarget(
        Vehicle tanker,
        IReadOnlyDictionary<Guid, Building> buildings)
    {
        if (tanker.TankerTargetEntityId is not Guid targetId ||
            tanker.TankerState == TankerState.Idle ||
            !buildings.TryGetValue(targetId, out Building? building) ||
            !TankerTargetPolicy.IsCompatible(tanker, building) ||
            TankerTargetPolicy.IsPowerStation(tanker, building) != tanker.RequiresPowerStationTarget)
        {
            return null;
        }

        return building;
    }
}
