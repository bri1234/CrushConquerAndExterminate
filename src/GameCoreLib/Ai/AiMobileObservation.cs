/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Actions;
using GameCoreLib.Entity;
using GameCoreLib.Production;

namespace GameCoreLib.Ai;

/// <summary>
/// Captures the command-relevant state of one mobile entity at the time of an AI decision.
/// </summary>
public sealed class AiMobileObservation : IAiObservation
{
    /// <summary>Gets whether the unit waits for level activation.</summary>
    public bool IsDormant => ActivationTick.HasValue;

    /// <summary>Gets the owned dormant unit's activation deadline.</summary>
    public int? ActivationTick { get; }

    /// <summary>Gets whether enemy sight may activate this owned dormant unit.</summary>
    public bool WakeOnEnemySight { get; }

    /// <summary>Gets whether this bomber is returning to base or reloading on the ground.</summary>
    public bool IsServicingBomber { get; }

    /// <inheritdoc />
    public Guid Id
    {
        get;
    }

    /// <summary>Gets the owning player identifier.</summary>
    public int OwnerId
    {
        get;
    }

    /// <summary>Gets the owner's relationship to the observer.</summary>
    public AiPlayerRelationship Relationship
    {
        get;
    }

    /// <summary>Gets the stable unit-definition identifier.</summary>
    public int DefinitionId
    {
        get;
    }

    /// <summary>Gets the produced unit kind.</summary>
    public ProductionProductKind Kind
    {
        get;
    }

    /// <inheritdoc />
    public FixedVector2 Position
    {
        get;
    }

    /// <summary>Gets the current hit points.</summary>
    public int HitPoints
    {
        get;
    }

    /// <summary>Gets the maximum hit points.</summary>
    public int MaximumHitPoints
    {
        get;
    }

    /// <summary>Gets the current movement destination.</summary>
    public FixedVector2 Destination
    {
        get;
    }

    /// <summary>Gets whether the unit is still following its protected producer-exit path.</summary>
    public bool IsLeavingProducer
    {
        get;
    }

    /// <summary>Gets whether the unit is committed to a pending self-destruct sequence.</summary>
    public bool IsPreparingSuicide
    {
        get;
    }

    /// <summary>Gets the pending action, when present.</summary>
    public UnitActionKind? PendingActionKind
    {
        get;
    }

    /// <summary>Gets the pending entity target, when present.</summary>
    public Guid? TargetEntityId
    {
        get;
    }

    /// <summary>Gets the pending forced ground-attack point, when present.</summary>
    public FixedVector2? AttackGroundPosition
    {
        get;
    }

    /// <summary>Gets the remaining explicit route stops in execution order.</summary>
    public IReadOnlyList<FixedVector2> RouteWaypoints
    {
        get;
    }

    /// <summary>Gets the non-zero route identifier, or zero without a route.</summary>
    public uint RoutePathId
    {
        get;
    }

    /// <summary>Gets the carrying transport, when loaded.</summary>
    public Guid? ContainerEntityId
    {
        get;
    }

    /// <summary>Gets whether this transporter has a pending unload request.</summary>
    public bool IsUnloadRequested
    {
        get;
    }

    /// <summary>Gets whether the unit transports oil between economy structures.</summary>
    public bool IsOilTanker
    {
        get;
    }

    /// <summary>Gets the tanker's currently assigned structure, when present.</summary>
    public Guid? TankerTargetEntityId
    {
        get;
    }

    /// <summary>Gets the tanker's current delivery phase, or null for other or hostile units.</summary>
    public TankerState? TankerState
    {
        get;
    }

    /// <summary>Gets the tanker's current control mode, or null for other or hostile units.</summary>
    public TankerControlMode? TankerControlMode
    {
        get;
    }

    /// <summary>Gets the oil-extractor half of the tanker's automatic shuttle, when present.</summary>
    public Guid? TankerOilExtractorId
    {
        get;
    }

    /// <summary>Gets the power-station half of the tanker's automatic shuttle, when present.</summary>
    public Guid? TankerPowerStationId
    {
        get;
    }

    /// <summary>Gets the current repair-bay phase, or none without an observable repair order.</summary>
    public RepairBayState RepairBayState
    {
        get;
    }

    /// <summary>Gets the repair bay assigned to the unit, when present.</summary>
    public Guid? RepairBayEntityId
    {
        get;
    }

    /// <summary>Gets the ticks for which movement has failed to make progress.</summary>
    public int BlockedMovementTicks
    {
        get;
    }

    /// <summary>Gets the armor upgrade captured when the unit was produced.</summary>
    public int ArmorUpgradeLevel
    {
        get;
    }

    /// <summary>Gets the modular prototype configuration, or zero.</summary>
    public int PrototypeConfigurationWord
    {
        get;
    }

    /// <summary>Gets the combat rank.</summary>
    public int VeteranRank
    {
        get;
    }

    /// <summary>Gets the resolved damage reduction in percent.</summary>
    public int ArmorPercent
    {
        get;
    }

    /// <summary>Gets the aircraft flight phase, or <see langword="null"/> for ground units.</summary>
    public AircraftFlightState? FlightState
    {
        get;
    }

    /// <summary>Gets the oil a tanker currently carries, or zero.</summary>
    public int TankContent
    {
        get;
    }

    /// <summary>Gets the primary attack channel's remaining cooldown.</summary>
    public int PrimaryAttackCooldownTicks
    {
        get;
    }

    /// <summary>Gets the secondary attack channel's remaining cooldown.</summary>
    public int SecondaryAttackCooldownTicks
    {
        get;
    }

    /// <summary>Gets the remaining ticks of the current firing animation.</summary>
    public int FiringTicks
    {
        get;
    }

    /// <summary>Gets whether this observation represents an aircraft off the ground.</summary>
    public bool IsAirborne => FlightState is not null and not AircraftFlightState.Parked;

    /// <summary>Creates one immutable mobile-entity observation.</summary>
    internal AiMobileObservation(
        Guid id,
        int ownerId,
        AiPlayerRelationship relationship,
        int definitionId,
        ProductionProductKind kind,
        FixedVector2 position,
        int hitPoints,
        int maximumHitPoints,
        FixedVector2 destination,
        bool isLeavingProducer,
        bool isPreparingSuicide,
        UnitActionKind? pendingActionKind,
        Guid? targetEntityId,
        FixedVector2? attackGroundPosition,
        IEnumerable<FixedVector2> routeWaypoints,
        uint routePathId,
        Guid? containerEntityId,
        bool isUnloadRequested,
        bool isOilTanker,
        Guid? tankerTargetEntityId,
        TankerState? tankerState,
        TankerControlMode? tankerControlMode,
        Guid? tankerOilExtractorId,
        Guid? tankerPowerStationId,
        RepairBayState repairBayState,
        Guid? repairBayEntityId,
        int blockedMovementTicks,
        int armorUpgradeLevel,
        int prototypeConfigurationWord,
        int veteranRank,
        int armorPercent,
        AircraftFlightState? flightState,
        int tankContent,
        int primaryAttackCooldownTicks,
        int secondaryAttackCooldownTicks,
        int firingTicks,
        int? activationTick = null,
        bool wakeOnEnemySight = false,
        bool isServicingBomber = false)
    {
        ArgumentNullException.ThrowIfNull(routeWaypoints);
        ActivationTick = activationTick;
        WakeOnEnemySight = wakeOnEnemySight;
        IsServicingBomber = isServicingBomber;
        Id = id;
        OwnerId = ownerId;
        Relationship = relationship;
        DefinitionId = definitionId;
        Kind = kind;
        Position = position;
        HitPoints = hitPoints;
        MaximumHitPoints = maximumHitPoints;
        Destination = destination;
        IsLeavingProducer = isLeavingProducer;
        IsPreparingSuicide = isPreparingSuicide;
        PendingActionKind = pendingActionKind;
        TargetEntityId = targetEntityId;
        AttackGroundPosition = attackGroundPosition;
        RouteWaypoints = Array.AsReadOnly(routeWaypoints.ToArray());
        RoutePathId = routePathId;
        ContainerEntityId = containerEntityId;
        IsUnloadRequested = isUnloadRequested;
        IsOilTanker = isOilTanker;
        TankerTargetEntityId = tankerTargetEntityId;
        TankerState = tankerState;
        TankerControlMode = tankerControlMode;
        TankerOilExtractorId = tankerOilExtractorId;
        TankerPowerStationId = tankerPowerStationId;
        RepairBayState = repairBayState;
        RepairBayEntityId = repairBayEntityId;
        BlockedMovementTicks = blockedMovementTicks;
        ArmorUpgradeLevel = armorUpgradeLevel;
        PrototypeConfigurationWord = prototypeConfigurationWord;
        VeteranRank = veteranRank;
        ArmorPercent = armorPercent;
        FlightState = flightState;
        TankContent = tankContent;
        PrimaryAttackCooldownTicks = primaryAttackCooldownTicks;
        SecondaryAttackCooldownTicks = secondaryAttackCooldownTicks;
        FiringTicks = firingTicks;
    }
}
