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

using GameCoreLib.Economy;

namespace GameCoreLib.Entity;

/// <summary>
/// Contains the oil-tanker state and operations of <see cref="Vehicle"/>.
/// Only the faction-specific tanker definitions use these members.
/// </summary>
public sealed partial class Vehicle
{
    /// <summary>The maximum oil load of a tanker.</summary>
    public const int MaximumTankerContent = 400;

    /// <summary>
    /// Gets whether this vehicle is a faction-specific oil tanker.
    /// </summary>
    public bool IsTanker => TankerTargetPolicy.IsTankerDefinition(DefinitionId);

    /// <summary>
    /// Gets the current oil content of a tanker from zero through 400.
    /// Non-tanker vehicles always contain zero.
    /// </summary>
    public int TankContent
    {
        get; private set;
    }

    /// <summary>
    /// Gets the current movement or delivery phase of a tanker.
    /// Non-tanker vehicles always remain idle.
    /// </summary>
    public TankerState TankerState
    {
        get; private set;
    }

    /// <summary>
    /// Gets whether this tanker is operating automatically or following a player command.
    /// </summary>
    public TankerControlMode TankerControlMode
    {
        get; private set;
    }

    /// <summary>
    /// Gets the oil extractor or power station currently targeted by this tanker.
    /// </summary>
    public Guid? TankerTargetEntityId
    {
        get; private set;
    }

    /// <summary>
    /// Gets the oil extractor half of the shuttle this tanker repeats until it changes.
    /// </summary>
    public Guid? AutomaticOilExtractorId
    {
        get; private set;
    }

    /// <summary>
    /// Gets the power station half of the shuttle this tanker repeats until it changes.
    /// </summary>
    public Guid? AutomaticPowerStationId
    {
        get; private set;
    }

    /// <summary>
    /// Gets the tick this tanker reached the docking area of its current target, or zero.
    /// </summary>
    internal int TankerQueueTicket
    {
        get; private set;
    }

    /// <summary>
    /// Gets the player-selected structure that the tanker will approach after leaving its current structure.
    /// </summary>
    internal Guid? PendingTankerTargetEntityId
    {
        get; private set;
    }

    /// <summary>
    /// Gets the player-selected destination that the tanker will approach after leaving its structure.
    /// </summary>
    internal FixedVector2? PendingTankerDestination
    {
        get; private set;
    }

    /// <summary>
    /// Gets the 16.16 conversion factor captured when the current unloading operation began.
    /// </summary>
    internal int TankerOilConversionFactor
    {
        get; private set;
    }

    /// <summary>
    /// Gets the unpaid 16.16 resource credit from oil already consumed during unloading.
    /// </summary>
    internal int TankerConversionRemainder
    {
        get; private set;
    }

    /// <summary>Gets the remaining 30 Hz steps before loading starts.</summary>
    internal int TankerLoadingDelaySteps
    {
        get; private set;
    }

    /// <summary>Gets the resources still payable from the current unloading operation.</summary>
    internal int TankerUnloadResources
    {
        get; private set;
    }

    /// <summary>
    /// Gets whether the tanker is using an explicit route through its reserved structure.
    /// </summary>
    internal bool IsUsingExplicitTankerRoute => TankerState is
        TankerState.BackingIntoOilExtractor or
        TankerState.BackingIntoPowerStation or
        TankerState.LeavingOilExtractor or
        TankerState.LeavingPowerStation;

    /// <summary>
    /// Gets whether the tanker must be depth-grouped with its reserved structure.
    /// </summary>
    internal bool IsDockingAtStructure => TankerState is
        TankerState.BackingIntoOilExtractor or
        TankerState.Loading or
        TankerState.LeavingOilExtractor or
        TankerState.BackingIntoPowerStation or
        TankerState.Unloading or
        TankerState.LeavingPowerStation;

    /// <summary>
    /// Gets whether the tanker is queued at a structure that another tanker occupies.
    /// </summary>
    internal bool IsWaitingForStructure => TankerState is
        TankerState.WaitingForOilExtractor or
        TankerState.WaitingForPowerStation;

    /// <summary>
    /// Gets whether the current target state requires a power station instead of an oil extractor.
    /// </summary>
    internal bool RequiresPowerStationTarget => TankerState is
        TankerState.TravellingToPowerStation or
        TankerState.WaitingForPowerStation or
        TankerState.BackingIntoPowerStation or
        TankerState.Unloading or
        TankerState.LeavingPowerStation;

    /// <summary>
    /// Restores or changes the current deterministic tanker content.
    /// </summary>
    /// <param name="tankContent">The oil content from zero through 400.</param>
    internal void RestoreTankContent(int tankContent)
    {
        if ((uint)tankContent > MaximumTankerContent || !IsTanker && tankContent != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(tankContent));
        }

        TankContent = tankContent;
    }

    /// <summary>
    /// Stores the two structures the automatic shuttle of this tanker alternates between.
    /// </summary>
    /// <param name="oilExtractorId">The oil extractor, or <see langword="null"/> when unknown.</param>
    /// <param name="powerStationId">The power station, or <see langword="null"/> when unknown.</param>
    internal void AssignTankerShuttle(Guid? oilExtractorId, Guid? powerStationId)
    {
        EnsureTanker();
        if (oilExtractorId == Guid.Empty || powerStationId == Guid.Empty)
        {
            throw new ArgumentException("A shuttle structure identifier must not be empty.");
        }

        AutomaticOilExtractorId = oilExtractorId;
        AutomaticPowerStationId = powerStationId;
    }

    /// <summary>
    /// Assigns one travel, backing, or leaving route to a targeted structure.
    /// </summary>
    /// <param name="state">The travelling, backing, or leaving state represented by the route.</param>
    /// <param name="targetEntityId">The non-empty target structure identifier.</param>
    /// <param name="destination">The deterministic route destination.</param>
    internal void AssignTankerRoute(
        TankerState state,
        Guid targetEntityId,
        FixedVector2 destination)
    {
        EnsureTanker();
        if (state is not TankerState.TravellingToOilExtractor and
            not TankerState.BackingIntoOilExtractor and
            not TankerState.LeavingOilExtractor and
            not TankerState.TravellingToPowerStation and
            not TankerState.BackingIntoPowerStation and
            not TankerState.LeavingPowerStation)
        {
            throw new ArgumentOutOfRangeException(nameof(state));
        }

        if (targetEntityId == Guid.Empty)
        {
            throw new ArgumentException("The tanker target identifier must not be empty.", nameof(targetEntityId));
        }

        // A route to the same structure keeps the arrival ticket, so a tanker that is promoted out
        // of the queue and pushed back into it later keeps the place it originally queued for.
        if (TankerTargetEntityId != targetEntityId)
        {
            TankerQueueTicket = 0;
        }

        TankerState = state;
        TankerTargetEntityId = targetEntityId;
        TankerOilConversionFactor = 0;
        TankerConversionRemainder = 0;
        TankerLoadingDelaySteps = 0;
        TankerUnloadResources = 0;
        AssignDestination(destination);
    }

    /// <summary>
    /// Records the tick this tanker reached the docking area of its current target.
    /// </summary>
    /// <param name="queueTicket">The positive arrival ticket.</param>
    internal void AssignTankerQueueTicket(int queueTicket)
    {
        EnsureTankerTarget();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(queueTicket);
        TankerQueueTicket = queueTicket;
    }

    /// <summary>
    /// Assigns an explicit route that may enter or leave the target footprint.
    /// </summary>
    /// <param name="state">The backing or leaving state represented by the route.</param>
    /// <param name="targetEntityId">The non-empty target structure identifier.</param>
    /// <param name="waypoints">The non-empty route ending at its final destination.</param>
    internal void AssignTankerDockingRoute(
        TankerState state,
        Guid targetEntityId,
        IEnumerable<FixedVector2> waypoints)
    {
        ArgumentNullException.ThrowIfNull(waypoints);
        if (state is not TankerState.BackingIntoOilExtractor and
            not TankerState.BackingIntoPowerStation and
            not TankerState.LeavingOilExtractor and
            not TankerState.LeavingPowerStation)
        {
            throw new ArgumentOutOfRangeException(nameof(state));
        }

        FixedVector2[] route = waypoints.ToArray();
        if (route.Length == 0)
        {
            throw new ArgumentException("A tanker docking route must contain a waypoint.", nameof(waypoints));
        }

        AssignTankerRoute(state, targetEntityId, route[^1]);
        SetNavigationPath(route);
    }

    /// <summary>
    /// Queues this tanker at an occupied structure and sends it to its waiting slot.
    /// </summary>
    /// <param name="powerStation">Whether the tanker waits for a power station.</param>
    /// <param name="targetEntityId">The non-empty target structure identifier.</param>
    /// <param name="waitingPosition">
    /// The waiting slot outside the entrance lane, or <see langword="null"/> to stop in place
    /// when the map offers no free slot.
    /// </param>
    /// <param name="queueTicket">The positive arrival ticket ordering the queue.</param>
    internal void AssignTankerWaitingRoute(
        bool powerStation,
        Guid targetEntityId,
        FixedVector2? waitingPosition,
        int queueTicket)
    {
        EnsureTanker();
        if (targetEntityId == Guid.Empty)
        {
            throw new ArgumentException("The tanker target identifier must not be empty.", nameof(targetEntityId));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(queueTicket);
        TankerState = powerStation
            ? TankerState.WaitingForPowerStation
            : TankerState.WaitingForOilExtractor;
        TankerTargetEntityId = targetEntityId;
        TankerQueueTicket = queueTicket;
        TankerOilConversionFactor = 0;
        TankerConversionRemainder = 0;
        TankerLoadingDelaySteps = 0;
        TankerUnloadResources = 0;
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
    /// Replaces the current activity with one player-selected compatible structure target.
    /// </summary>
    /// <remarks>
    /// The selected structure also replaces the matching half of the automatic shuttle, so the
    /// tanker keeps alternating with the new target until the player selects another one.
    /// </remarks>
    /// <param name="targetEntityId">The non-empty target structure identifier.</param>
    /// <param name="powerStation">Whether the target is a power station.</param>
    internal void AssignManualTankerTarget(Guid targetEntityId, bool powerStation)
    {
        EnsureTanker();
        if (targetEntityId == Guid.Empty)
        {
            throw new ArgumentException("The tanker target identifier must not be empty.", nameof(targetEntityId));
        }

        if (TankerTargetEntityId != targetEntityId)
        {
            TankerQueueTicket = 0;
        }

        TankerControlMode = TankerControlMode.Automatic;
        TankerState = powerStation
            ? TankerState.TravellingToPowerStation
            : TankerState.TravellingToOilExtractor;
        TankerTargetEntityId = targetEntityId;
        if (powerStation)
        {
            AutomaticPowerStationId = targetEntityId;
        }
        else
        {
            AutomaticOilExtractorId = targetEntityId;
        }

        PendingTankerTargetEntityId = null;
        PendingTankerDestination = null;
        TankerOilConversionFactor = 0;
        TankerConversionRemainder = 0;
        TankerLoadingDelaySteps = 0;
        TankerUnloadResources = 0;
        CompleteMovement();
    }

    /// <summary>
    /// Replaces the current activity with movement to a player-selected map position.
    /// </summary>
    /// <param name="destination">The deterministic movement destination.</param>
    internal void AssignManualTankerDestination(FixedVector2 destination)
    {
        EnsureTanker();
        TankerControlMode = TankerControlMode.ManualPosition;
        TankerState = TankerState.MovingToManualPosition;
        TankerTargetEntityId = null;
        AutomaticOilExtractorId = null;
        AutomaticPowerStationId = null;
        PendingTankerTargetEntityId = null;
        PendingTankerDestination = null;
        TankerQueueTicket = 0;
        TankerOilConversionFactor = 0;
        TankerConversionRemainder = 0;
        TankerLoadingDelaySteps = 0;
        TankerUnloadResources = 0;
        AssignDestination(destination);
    }

    /// <summary>
    /// Queues a player-selected map position until the tanker has safely left its structure.
    /// </summary>
    /// <param name="destination">The deterministic movement destination.</param>
    internal void QueueManualTankerDestination(FixedVector2 destination)
    {
        EnsureTanker();
        if (!IsDockingAtStructure)
        {
            throw new InvalidOperationException("Only a docking tanker can queue a movement destination.");
        }

        PendingTankerTargetEntityId = null;
        PendingTankerDestination = destination;
    }

    /// <summary>
    /// Queues a player-selected structure until the tanker has safely left its current structure.
    /// </summary>
    /// <param name="targetEntityId">The non-empty compatible structure identifier.</param>
    /// <param name="powerStation">Whether the queued target is a power station.</param>
    internal void QueueManualTankerTarget(Guid targetEntityId, bool powerStation)
    {
        EnsureTanker();
        if (!IsDockingAtStructure)
        {
            throw new InvalidOperationException("Only a docking tanker can queue a structure target.");
        }

        if (targetEntityId == Guid.Empty)
        {
            throw new ArgumentException("The tanker target identifier must not be empty.", nameof(targetEntityId));
        }

        TankerControlMode = TankerControlMode.Automatic;
        if (powerStation)
        {
            AutomaticPowerStationId = targetEntityId;
        }
        else
        {
            AutomaticOilExtractorId = targetEntityId;
        }

        PendingTankerTargetEntityId = targetEntityId;
        PendingTankerDestination = null;
    }

    /// <summary>
    /// Starts travel to the structure queued while the tanker was docking.
    /// </summary>
    /// <param name="powerStation">Whether the queued target is a power station.</param>
    internal void StartQueuedManualTankerTarget(bool powerStation)
    {
        EnsureTanker();
        Guid targetEntityId = PendingTankerTargetEntityId
            ?? throw new InvalidOperationException("The tanker has no queued structure target.");
        bool explicitRoute = TankerControlMode == TankerControlMode.ExplicitRoute;
        AssignManualTankerTarget(targetEntityId, powerStation);
        SetExplicitTankerRoute(explicitRoute);
    }

    /// <summary>
    /// Starts movement to the destination queued while the tanker was docking.
    /// </summary>
    internal void StartQueuedManualTankerMovement()
    {
        EnsureTanker();
        if (PendingTankerDestination is not FixedVector2 destination)
        {
            throw new InvalidOperationException("The tanker has no queued movement destination.");
        }

        AssignManualTankerDestination(destination);
    }

    /// <summary>
    /// Stops the tanker at its current position until the player gives another command.
    /// </summary>
    internal void ParkTanker()
    {
        EnsureTanker();
        TankerControlMode = TankerControlMode.ManualPosition;
        TankerState = TankerState.Parked;
        TankerTargetEntityId = null;
        AutomaticOilExtractorId = null;
        AutomaticPowerStationId = null;
        PendingTankerTargetEntityId = null;
        PendingTankerDestination = null;
        TankerQueueTicket = 0;
        TankerOilConversionFactor = 0;
        TankerConversionRemainder = 0;
        TankerLoadingDelaySteps = 0;
        TankerUnloadResources = 0;
        CompleteMovement();
    }

    /// <summary>
    /// Starts loading at the currently targeted oil extractor.
    /// </summary>
    internal void BeginTankerLoading()
    {
        EnsureTankerTarget();
        if (TankContent >= MaximumTankerContent)
        {
            throw new InvalidOperationException("A full tanker cannot begin loading.");
        }

        TankerState = TankerState.Loading;
        TankerOilConversionFactor = 0;
        TankerConversionRemainder = 0;
        TankerLoadingDelaySteps = TankerTiming.LoadingDelaySteps;
        TankerUnloadResources = 0;
        CompleteMovement();
    }

    /// <summary>Consumes the loading delay and returns steps available for actual oil transfer.</summary>
    internal int AdvanceTankerLoadingDelay(int steps)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(steps);
        int waiting = Math.Min(steps, TankerLoadingDelaySteps);
        TankerLoadingDelaySteps -= waiting;
        return steps - waiting;
    }

    /// <summary>
    /// Starts unloading with the power station's captured 16.16 conversion factor.
    /// </summary>
    /// <param name="oilConversionFactor">The positive 16.16 resource factor.</param>
    internal void BeginTankerUnloading(int oilConversionFactor)
    {
        EnsureTankerTarget();
        if (TankContent <= 0)
        {
            throw new InvalidOperationException("An empty tanker cannot begin unloading.");
        }

        ValidateOilConversionFactor(oilConversionFactor);
        TankerState = TankerState.Unloading;
        TankerOilConversionFactor = oilConversionFactor;
        TankerConversionRemainder = 0;
        TankerLoadingDelaySteps = 0;
        TankerUnloadResources = OilConversion.Convert(TankContent, oilConversionFactor, 0).Resources;
        CompleteMovement();
    }

    /// <summary>
    /// Adds extracted oil to a tanker that is currently loading.
    /// </summary>
    /// <param name="amount">The positive amount that fits in the remaining capacity.</param>
    internal void LoadOil(int amount)
    {
        EnsureTanker();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);
        if (TankerState != TankerState.Loading || amount > MaximumTankerContent - TankContent)
        {
            throw new InvalidOperationException("The tanker cannot accept the requested oil amount.");
        }

        TankContent += amount;
    }

    /// <summary>
    /// Pays one packet, consuming the oil required to fund it without applying the bonus twice.
    /// </summary>
    /// <remarks>
    /// A partially consumed oil unit is debited immediately. Its unused credit funds the next
    /// packet; interrupting the operation discards that credit rather than duplicating paid oil.
    /// </remarks>
    /// <returns>The resources paid, at most one packet.</returns>
    internal int UnloadResources()
    {
        EnsureTanker();
        if (TankerState != TankerState.Unloading || TankerUnloadResources <= 0)
        {
            throw new InvalidOperationException("The tanker cannot unload the requested oil amount.");
        }

        int resources = Math.Min(TankerTiming.ResourcesPerPayment, TankerUnloadResources);
        long needed = (long)resources * 65536 - TankerConversionRemainder;
        int oil = checked((int)Math.Max(0, (needed + TankerOilConversionFactor - 1) / TankerOilConversionFactor));
        TankContent -= oil;
        TankerConversionRemainder = checked((int)((long)TankerConversionRemainder +
            (long)oil * TankerOilConversionFactor - (long)resources * 65536));
        TankerUnloadResources -= resources;
        return resources;
    }

    /// <summary>
    /// Releases the current structure and returns the tanker to its waiting state.
    /// </summary>
    /// <remarks>
    /// The assigned shuttle is kept. Only the current leg is dropped, so the tanker resumes the
    /// same pair of structures as soon as they are usable again.
    /// </remarks>
    internal void ResetTankerAutomation()
    {
        EnsureTanker();
        if (TankerControlMode != TankerControlMode.ExplicitRoute)
        {
            TankerControlMode = TankerControlMode.Automatic;
        }

        TankerState = TankerState.Idle;
        TankerTargetEntityId = null;
        PendingTankerTargetEntityId = null;
        PendingTankerDestination = null;
        TankerQueueTicket = 0;
        TankerOilConversionFactor = 0;
        TankerConversionRemainder = 0;
        TankerLoadingDelaySteps = 0;
        TankerUnloadResources = 0;
        CompleteMovement();
    }

    /// <summary>Controls whether an unavailable shuttle endpoint may be selected automatically.</summary>
    internal void SetExplicitTankerRoute(bool enabled)
    {
        EnsureTanker();
        TankerControlMode = enabled ? TankerControlMode.ExplicitRoute : TankerControlMode.Automatic;
    }

    /// <summary>
    /// Restores the complete deterministic tanker state.
    /// </summary>
    /// <param name="controlMode">The persisted automatic or manual control mode.</param>
    /// <param name="state">The persisted delivery phase.</param>
    /// <param name="targetEntityId">The persisted target structure, when active.</param>
    /// <param name="oilExtractorId">The persisted oil extractor half of the shuttle.</param>
    /// <param name="powerStationId">The persisted power station half of the shuttle.</param>
    /// <param name="queueTicket">The persisted queue ticket, or zero outside a queue.</param>
    /// <param name="pendingTargetEntityId">The structure queued while leaving, when present.</param>
    /// <param name="pendingDestination">The destination queued while leaving a structure, when present.</param>
    /// <param name="oilConversionFactor">The captured unloading factor.</param>
    /// <param name="conversionRemainder">The unpaid 16.16 resource credit from consumed oil.</param>
    /// <param name="loadingDelaySteps">The remaining loading delay.</param>
    /// <param name="unloadResources">The resources still payable during unloading.</param>
    internal void RestoreTankerAutomation(
        TankerControlMode controlMode,
        TankerState state,
        Guid? targetEntityId,
        Guid? oilExtractorId,
        Guid? powerStationId,
        int queueTicket,
        Guid? pendingTargetEntityId,
        FixedVector2? pendingDestination,
        int oilConversionFactor,
        int conversionRemainder,
        int loadingDelaySteps,
        int unloadResources)
    {
        EnsureTanker();
        if (!Enum.IsDefined(controlMode) ||
            !Enum.IsDefined(state) ||
            targetEntityId == Guid.Empty ||
            oilExtractorId == Guid.Empty ||
            powerStationId == Guid.Empty ||
            pendingTargetEntityId == Guid.Empty ||
            queueTicket < 0 ||
            conversionRemainder < 0 ||
            (uint)loadingDelaySteps > TankerTiming.LoadingDelaySteps ||
            state != TankerState.Loading && loadingDelaySteps != 0)
        {
            throw new ArgumentException("The persisted tanker automation state is invalid.");
        }

        bool isManualPosition = controlMode == TankerControlMode.ManualPosition;
        bool isStructureState = state is
            TankerState.TravellingToOilExtractor or
            TankerState.WaitingForOilExtractor or
            TankerState.BackingIntoOilExtractor or
            TankerState.Loading or
            TankerState.LeavingOilExtractor or
            TankerState.TravellingToPowerStation or
            TankerState.WaitingForPowerStation or
            TankerState.BackingIntoPowerStation or
            TankerState.Unloading or
            TankerState.LeavingPowerStation;
        bool isDockingState = state is
            TankerState.BackingIntoOilExtractor or
            TankerState.Loading or
            TankerState.LeavingOilExtractor or
            TankerState.BackingIntoPowerStation or
            TankerState.Unloading or
            TankerState.LeavingPowerStation;
        if (controlMode is TankerControlMode.Automatic or TankerControlMode.ExplicitRoute &&
                (state == TankerState.Idle
                    ? targetEntityId.HasValue
                    : !isStructureState || !targetEntityId.HasValue) ||
            isManualPosition &&
                (state is not TankerState.MovingToManualPosition and not TankerState.Parked ||
                 targetEntityId.HasValue ||
                 oilExtractorId.HasValue ||
                 powerStationId.HasValue) ||
            queueTicket > 0 && !targetEntityId.HasValue ||
            (pendingTargetEntityId.HasValue || pendingDestination.HasValue) && !isDockingState ||
            pendingTargetEntityId.HasValue && pendingDestination.HasValue)
        {
            throw new ArgumentException("The persisted tanker control mode and state do not match.");
        }

        bool isUnloading = state == TankerState.Unloading;
        if (isUnloading)
        {
            ValidateOilConversionFactor(oilConversionFactor);
            if (conversionRemainder >= oilConversionFactor || unloadResources <= 0 ||
                unloadResources != OilConversion.Convert(TankContent, oilConversionFactor, conversionRemainder).Resources)
            {
                throw new ArgumentException("The unloading resource buffer must match the remaining oil and credit.");
            }
        }
        else if (oilConversionFactor != 0 || conversionRemainder != 0 || unloadResources != 0)
        {
            throw new ArgumentException("Only an unloading tanker may contain conversion state.");
        }

        if (state == TankerState.Loading && TankContent >= MaximumTankerContent)
        {
            throw new ArgumentException("A loading tanker must have free capacity.");
        }

        TankerControlMode = controlMode;
        TankerState = state;
        TankerTargetEntityId = targetEntityId;
        AutomaticOilExtractorId = oilExtractorId;
        AutomaticPowerStationId = powerStationId;
        TankerQueueTicket = queueTicket;
        PendingTankerTargetEntityId = pendingTargetEntityId;
        PendingTankerDestination = pendingDestination;
        TankerOilConversionFactor = oilConversionFactor;
        TankerConversionRemainder = conversionRemainder;
        TankerLoadingDelaySteps = loadingDelaySteps;
        TankerUnloadResources = unloadResources;
    }

    /// <summary>
    /// Ensures that this vehicle supports tanker-specific operations.
    /// </summary>
    private void EnsureTanker()
    {
        if (!IsTanker)
        {
            throw new InvalidOperationException("Only a tanker vehicle supports oil delivery.");
        }
    }

    /// <summary>
    /// Ensures that this tanker currently owns a target structure.
    /// </summary>
    private void EnsureTankerTarget()
    {
        EnsureTanker();
        if (TankerTargetEntityId is null)
        {
            throw new InvalidOperationException("The tanker has no reserved structure target.");
        }
    }

    /// <summary>
    /// Validates one of the power-station 16.16 oil conversion factors.
    /// </summary>
    /// <param name="oilConversionFactor">The factor to validate.</param>
    private static void ValidateOilConversionFactor(int oilConversionFactor)
    {
        bool isKnownFactor = Enumerable.Range(
                0,
                GameCoreLib.Production.UpgradeEffectResolver.MaximumUpgradeLevel + 1)
            .Any(level =>
                GameCoreLib.Production.UpgradeEffectResolver.GetOilConversionFactor(level) ==
                oilConversionFactor);
        if (!isKnownFactor)
        {
            throw new ArgumentOutOfRangeException(nameof(oilConversionFactor));
        }
    }
}
