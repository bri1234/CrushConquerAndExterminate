/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Actions;
using GameCoreLib.Entity;
using GameCoreLib.Map;

namespace GameCoreLib.Ai;

/// <summary>Identifies why an owned passenger can or cannot board an owned transporter.</summary>
public enum AiTransportBoardingStatus
{
    /// <summary>The passenger may board the transporter.</summary>
    CanBoard,

    /// <summary>The passenger does not identify a living owned mobile entity.</summary>
    PassengerUnavailable,

    /// <summary>The transporter does not identify a living owned transporter.</summary>
    TransporterUnavailable,

    /// <summary>The transporter cannot transfer passengers in its current flight state.</summary>
    TransporterNotReady,

    /// <summary>The passenger is an aircraft or otherwise cannot be transported.</summary>
    PassengerIncompatible,

    /// <summary>The transporter has insufficient free capacity.</summary>
    InsufficientCapacity,

    /// <summary>The passenger or transporter is already loaded.</summary>
    AlreadyLoaded,
}

/// <summary>Contains the current legally observable state of one owned transporter.</summary>
public sealed class AiTransportState
{
    /// <summary>Gets the transporter entity identifier.</summary>
    public Guid TransporterId
    {
        get;
    }

    /// <summary>Gets the total transport capacity.</summary>
    public int Capacity
    {
        get;
    }

    /// <summary>Gets the capacity currently occupied by passengers.</summary>
    public int UsedCapacity
    {
        get;
    }

    /// <summary>Gets the remaining transport capacity.</summary>
    public int FreeCapacity => Capacity - UsedCapacity;

    /// <summary>Gets whether passengers can enter or leave in the current state.</summary>
    public bool IsReadyToTransfer
    {
        get;
    }

    /// <summary>Gets the carried unit identifiers in deterministic order.</summary>
    public IReadOnlyList<Guid> PassengerIds
    {
        get;
    }

    /// <summary>Creates one immutable transport-state snapshot.</summary>
    /// <param name="transporterId">The transporter identifier.</param>
    /// <param name="capacity">The total capacity.</param>
    /// <param name="usedCapacity">The occupied capacity.</param>
    /// <param name="isReadyToTransfer">Whether transfers are currently possible.</param>
    /// <param name="passengerIds">The carried units in deterministic order.</param>
    internal AiTransportState(
        Guid transporterId,
        int capacity,
        int usedCapacity,
        bool isReadyToTransfer,
        IEnumerable<Guid> passengerIds)
    {
        ArgumentNullException.ThrowIfNull(passengerIds);
        TransporterId = transporterId;
        Capacity = capacity;
        UsedCapacity = usedCapacity;
        IsReadyToTransfer = isReadyToTransfer;
        PassengerIds = Array.AsReadOnly(passengerIds.ToArray());
    }
}

/// <summary>
/// Answers transport rules for owned observations without exposing live mobile entities.
/// </summary>
/// <remarks>
/// One instance is valid only during its synchronous <see cref="IPlayerAi.Think"/> call and must
/// not be retained or shared with another thread. Returned transport states are immutable and may
/// be retained.
/// </remarks>
public sealed class AiTransportQueries
{
    private readonly GameMap _map;
    private readonly int _playerId;
    private readonly AiDecisionScope _decisionScope;

    /// <summary>Creates the transport query service of one decision.</summary>
    /// <param name="map">The authoritative map.</param>
    /// <param name="playerId">The observing player.</param>
    /// <param name="decisionScope">The synchronous decision lifetime.</param>
    internal AiTransportQueries(GameMap map, int playerId, AiDecisionScope decisionScope)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(decisionScope);
        _map = map;
        _playerId = playerId;
        _decisionScope = decisionScope;
    }

    /// <summary>Gets the current state of one owned transporter.</summary>
    /// <param name="transporterId">The transporter identifier.</param>
    /// <returns>The transport state, or <see langword="null"/> when it is unavailable.</returns>
    public AiTransportState? GetState(Guid transporterId)
    {
        _decisionScope.EnsureActive();
        MobileEntity? transporter = FindOwnedUnit(transporterId);
        if (transporter is null)
        {
            return null;
        }

        int capacity = TransportSystem.GetCapacity(transporter);
        if (capacity <= 0)
        {
            return null;
        }

        IReadOnlyList<MobileEntity> passengers = TransportSystem.GetPassengers(_map, transporter);
        int usedCapacity = passengers.Sum(TransportSystem.GetTransportCost);
        return new AiTransportState(
            transporter.Id,
            capacity,
            usedCapacity,
            TransportSystem.IsReadyToTransfer(transporter),
            passengers.Select(passenger => passenger.Id));
    }

    /// <summary>Evaluates whether one owned unit may board one owned transporter now.</summary>
    /// <param name="passengerId">The prospective passenger.</param>
    /// <param name="transporterId">The prospective transporter.</param>
    /// <returns>The first rule preventing boarding, or <see cref="AiTransportBoardingStatus.CanBoard"/>.</returns>
    public AiTransportBoardingStatus EvaluateBoarding(Guid passengerId, Guid transporterId)
    {
        _decisionScope.EnsureActive();
        MobileEntity? passenger = FindOwnedUnit(passengerId);
        if (passenger is null)
        {
            return AiTransportBoardingStatus.PassengerUnavailable;
        }

        MobileEntity? transporter = FindOwnedUnit(transporterId);
        if (transporter is null || TransportSystem.GetCapacity(transporter) <= 0)
        {
            return AiTransportBoardingStatus.TransporterUnavailable;
        }

        if (passenger.IsLoaded || transporter.IsLoaded)
        {
            return AiTransportBoardingStatus.AlreadyLoaded;
        }

        if (!TransportSystem.IsReadyToTransfer(transporter))
        {
            return AiTransportBoardingStatus.TransporterNotReady;
        }

        if (passenger is Aircraft || passenger == transporter)
        {
            return AiTransportBoardingStatus.PassengerIncompatible;
        }

        if (TransportSystem.GetTransportCost(passenger) >
            TransportSystem.GetFreeCapacity(_map, transporter))
        {
            return AiTransportBoardingStatus.InsufficientCapacity;
        }

        return TransportSystem.CanCarry(_map, transporter, passenger)
            ? AiTransportBoardingStatus.CanBoard
            : AiTransportBoardingStatus.PassengerIncompatible;
    }

    /// <summary>Finds one living owned mobile entity.</summary>
    /// <param name="entityId">The entity identifier.</param>
    /// <returns>The entity, or <see langword="null"/> when unavailable.</returns>
    private MobileEntity? FindOwnedUnit(Guid entityId) => _map.Entities
        .OfType<MobileEntity>()
        .FirstOrDefault(unit =>
            unit.Id == entityId &&
            unit.OwnerId == _playerId &&
            !unit.IsDestroyed);
}
