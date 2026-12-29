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

namespace GameCoreLib.Entity;

/// <summary>
/// Contains the repair-bay state and operations of <see cref="Vehicle"/>.
/// </summary>
public sealed partial class Vehicle
{
    /// <summary>The fixed-point scale the repair accumulator counts in.</summary>
    internal const int RepairAccumulatorScale = 256;

    /// <summary>
    /// Gets the current phase of a vehicle sent to a repair bay.
    /// </summary>
    public RepairBayState RepairBayState
    {
        get; private set;
    }

    /// <summary>
    /// Gets the repair bay this vehicle is currently driving to, waiting for, or standing in.
    /// </summary>
    public Guid? RepairBayEntityId
    {
        get; private set;
    }

    /// <summary>
    /// Gets the cell this vehicle stood on when it accepted its repair order.
    /// </summary>
    public Point? RepairBayOriginCell
    {
        get; private set;
    }

    /// <summary>
    /// Gets the arrival ticket ordering this vehicle in the waiting queue of its repair bay.
    /// </summary>
    internal int RepairBayQueueTicket
    {
        get; private set;
    }

    /// <summary>
    /// Gets the fraction of a hit point carried between two repair ticks, scaled by 256.
    /// </summary>
    internal int RepairAccumulator
    {
        get; private set;
    }

    /// <summary>
    /// Gets whether a new order has replaced the repair order that is still being left.
    /// </summary>
    internal bool IsRepairBayOrderCancelled
    {
        get; private set;
    }

    /// <summary>
    /// Gets the destination of the new order, held back until the vehicle is out of the building.
    /// </summary>
    internal FixedVector2? PendingRepairBayDestination
    {
        get; private set;
    }

    /// <summary>
    /// Gets whether this vehicle currently holds the entrance of its repair bay.
    /// </summary>
    internal bool IsDockingAtRepairBay => RepairBayState is
        RepairBayState.BackingIntoRepairBay or
        RepairBayState.Repairing or
        RepairBayState.LeavingRepairBay;

    /// <summary>
    /// Gets whether this vehicle waits in the queue of its repair bay.
    /// </summary>
    internal bool IsWaitingForRepairBay => RepairBayState == RepairBayState.WaitingForRepairBay;

    /// <summary>
    /// Gets whether this vehicle follows a scripted route through the repair bay footprint.
    /// </summary>
    /// <remarks>
    /// Such a route crosses cells the navigation map calls blocked, exactly like the tanker
    /// docking route, and must therefore never be replanned or detoured around.
    /// </remarks>
    internal bool IsUsingExplicitRepairBayRoute => IsDockingAtRepairBay;

    /// <summary>
    /// Gets whether this vehicle follows any scripted route through a structure footprint.
    /// </summary>
    internal bool IsUsingExplicitDockingRoute =>
        IsUsingExplicitTankerRoute || IsUsingExplicitRepairBayRoute;

    /// <summary>
    /// Sends this vehicle towards the approach cell of a repair bay.
    /// </summary>
    /// <param name="state">The travelling, backing, or leaving phase to enter.</param>
    /// <param name="repairBayEntityId">The non-empty repair bay identifier.</param>
    /// <param name="destination">The destination of this leg.</param>
    internal void AssignRepairBayRoute(
        RepairBayState state,
        Guid repairBayEntityId,
        FixedVector2 destination)
    {
        if (state is not RepairBayState.TravellingToRepairBay and
            not RepairBayState.BackingIntoRepairBay and
            not RepairBayState.LeavingRepairBay)
        {
            throw new ArgumentOutOfRangeException(nameof(state));
        }

        if (repairBayEntityId == Guid.Empty)
        {
            throw new ArgumentException(
                "The repair bay identifier must not be empty.",
                nameof(repairBayEntityId));
        }

        // A route to the same repair bay keeps the arrival ticket, so a vehicle that is promoted
        // out of the queue and pushed back into it later keeps the place it queued for.
        if (RepairBayEntityId != repairBayEntityId)
        {
            RepairBayQueueTicket = 0;
        }

        RepairBayState = state;
        RepairBayEntityId = repairBayEntityId;
        AssignDestination(destination);
    }

    /// <summary>
    /// Assigns the scripted route that enters or leaves the repair bay footprint.
    /// </summary>
    /// <param name="state">The backing or leaving phase represented by the route.</param>
    /// <param name="repairBayEntityId">The non-empty repair bay identifier.</param>
    /// <param name="waypoints">The non-empty route ending at its final destination.</param>
    internal void AssignRepairBayDockingRoute(
        RepairBayState state,
        Guid repairBayEntityId,
        IEnumerable<FixedVector2> waypoints)
    {
        ArgumentNullException.ThrowIfNull(waypoints);
        if (state is not RepairBayState.BackingIntoRepairBay and
            not RepairBayState.LeavingRepairBay)
        {
            throw new ArgumentOutOfRangeException(nameof(state));
        }

        FixedVector2[] route = waypoints.ToArray();
        if (route.Length == 0)
        {
            throw new ArgumentException(
                "A repair bay docking route must contain a waypoint.",
                nameof(waypoints));
        }

        AssignRepairBayRoute(state, repairBayEntityId, route[^1]);
        SetNavigationPath(route);
    }

    /// <summary>
    /// Queues this vehicle at an occupied repair bay and sends it to its waiting slot.
    /// </summary>
    /// <param name="repairBayEntityId">The non-empty repair bay identifier.</param>
    /// <param name="waitingPosition">
    /// The waiting slot outside the entrance lane, or <see langword="null"/> to stop in place
    /// when the map offers no free slot.
    /// </param>
    /// <param name="queueTicket">The positive arrival ticket ordering the queue.</param>
    internal void AssignRepairBayWaitingRoute(
        Guid repairBayEntityId,
        FixedVector2? waitingPosition,
        int queueTicket)
    {
        if (repairBayEntityId == Guid.Empty)
        {
            throw new ArgumentException(
                "The repair bay identifier must not be empty.",
                nameof(repairBayEntityId));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(queueTicket);
        RepairBayState = RepairBayState.WaitingForRepairBay;
        RepairBayEntityId = repairBayEntityId;
        RepairBayQueueTicket = queueTicket;
        if (waitingPosition is not FixedVector2 slot)
        {
            CompleteMovement();
        }
        else if (Destination != slot)
        {
            AssignDestination(slot);
        }
    }

    /// <summary>
    /// Remembers the cell this vehicle returns to once its repair is finished.
    /// </summary>
    /// <param name="originCell">The cell the vehicle stood on when it accepted the order.</param>
    internal void AssignRepairBayOrigin(Point originCell) => RepairBayOriginCell = originCell;

    /// <summary>
    /// Stops this vehicle inside the repair bay and starts the hit-point transfer.
    /// </summary>
    internal void BeginRepairing()
    {
        EnsureRepairBayTarget();
        RepairBayState = RepairBayState.Repairing;
        RepairAccumulator = 0;
        CompleteMovement();
    }

    /// <summary>
    /// Restores hit points from one repair tick and carries the remaining fraction.
    /// </summary>
    /// <param name="scaledAmount">The non-negative hit points of this tick, scaled by 256.</param>
    /// <returns>The whole hit points actually restored.</returns>
    internal int ApplyRepair(int scaledAmount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(scaledAmount);
        if (RepairBayState != RepairBayState.Repairing)
        {
            throw new InvalidOperationException("The vehicle is not being repaired.");
        }

        int accumulated = checked(RepairAccumulator + scaledAmount);
        int restored = RestoreHitPoints(accumulated / RepairAccumulatorScale);
        RepairAccumulator = accumulated % RepairAccumulatorScale;
        return restored;
    }

    /// <summary>
    /// Sends this repaired vehicle back to the cell it started from.
    /// </summary>
    /// <param name="destination">The world position of the remembered origin cell.</param>
    internal void BeginReturnToOrigin(FixedVector2 destination)
    {
        RepairBayState = RepairBayState.ReturningToOrigin;
        RepairBayEntityId = null;
        RepairBayQueueTicket = 0;
        RepairAccumulator = 0;
        AssignDestination(destination);
    }

    /// <summary>
    /// Replaces the repair order with a new one, letting the vehicle leave the building first.
    /// </summary>
    internal void CancelRepairBayOrder()
    {
        if (!IsDockingAtRepairBay)
        {
            ResetRepairBay();
            return;
        }

        IsRepairBayOrderCancelled = true;
        PendingRepairBayDestination = Destination;

        // The vehicle now follows the new order instead of going back where it came from.
        RepairBayOriginCell = null;
    }

    /// <summary>
    /// Ends every repair-bay activity without moving the vehicle.
    /// </summary>
    internal void ResetRepairBay()
    {
        RepairBayState = RepairBayState.None;
        RepairBayEntityId = null;
        RepairBayOriginCell = null;
        RepairBayQueueTicket = 0;
        RepairAccumulator = 0;
        IsRepairBayOrderCancelled = false;
        PendingRepairBayDestination = null;
    }

    /// <summary>
    /// Restores the complete deterministic repair-bay state.
    /// </summary>
    /// <param name="state">The persisted repair phase.</param>
    /// <param name="repairBayEntityId">The persisted repair bay, when active.</param>
    /// <param name="originCell">The persisted origin cell, when one was remembered.</param>
    /// <param name="queueTicket">The persisted queue ticket, or zero outside a queue.</param>
    /// <param name="repairAccumulator">The persisted fraction of a hit point.</param>
    /// <param name="isOrderCancelled">Whether a new order waits for the vehicle to drive out.</param>
    /// <param name="pendingDestination">The destination of that new order, when one waits.</param>
    internal void RestoreRepairBayState(
        RepairBayState state,
        Guid? repairBayEntityId,
        Point? originCell,
        int queueTicket,
        int repairAccumulator,
        bool isOrderCancelled,
        FixedVector2? pendingDestination)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(queueTicket);
        ArgumentOutOfRangeException.ThrowIfNegative(repairAccumulator);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(
            repairAccumulator,
            RepairAccumulatorScale);
        if (!isOrderCancelled && pendingDestination is not null)
        {
            throw new ArgumentException(
                "Only a cancelled repair order can hold a pending destination.",
                nameof(pendingDestination));
        }

        RepairBayState = state;
        RepairBayEntityId = repairBayEntityId;
        RepairBayOriginCell = originCell;
        RepairBayQueueTicket = queueTicket;
        RepairAccumulator = repairAccumulator;
        IsRepairBayOrderCancelled = isOrderCancelled;
        PendingRepairBayDestination = pendingDestination;
    }

    /// <summary>
    /// Throws when this vehicle has no repair bay assigned.
    /// </summary>
    private void EnsureRepairBayTarget()
    {
        if (RepairBayEntityId is null)
        {
            throw new InvalidOperationException("The vehicle has no repair bay target.");
        }
    }
}
