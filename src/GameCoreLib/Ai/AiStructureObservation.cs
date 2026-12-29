/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Enums;

namespace GameCoreLib.Ai;

/// <summary>
/// Captures the command-relevant state of one structure at the time of an AI decision.
/// </summary>
public sealed class AiStructureObservation : IAiObservation
{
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

    /// <summary>Gets the stable building-definition identifier.</summary>
    public int DefinitionId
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

    /// <summary>Gets the current structure lifecycle state.</summary>
    public StructureState State
    {
        get;
    }

    /// <summary>Gets the normalized construction progress.</summary>
    public Fixed64 ConstructionProgress
    {
        get;
    }

    /// <summary>Gets whether a completed switchable structure is active.</summary>
    public bool IsActive
    {
        get;
    }

    /// <summary>Gets the per-building upgrade level, or zero for other structures.</summary>
    public int UpgradeLevel
    {
        get;
    }

    /// <summary>Gets the unit-production rally point, when present.</summary>
    public FixedVector2? RallyPoint
    {
        get;
    }

    /// <summary>Gets the defensive tower's current target, when present.</summary>
    public Guid? TargetEntityId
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

    /// <summary>Gets the oil a delivery structure currently stores, or zero.</summary>
    public int OilContent
    {
        get;
    }

    /// <summary>Gets the number of active repair operations retained by this building.</summary>
    public int ActiveRepairOperationCount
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

    /// <summary>Creates one immutable structure observation.</summary>
    internal AiStructureObservation(
        Guid id,
        int ownerId,
        AiPlayerRelationship relationship,
        int definitionId,
        FixedVector2 position,
        int hitPoints,
        int maximumHitPoints,
        StructureState state,
        Fixed64 constructionProgress,
        bool isActive,
        int upgradeLevel,
        FixedVector2? rallyPoint,
        Guid? targetEntityId,
        int veteranRank,
        int armorPercent,
        int oilContent,
        int activeRepairOperationCount,
        int primaryAttackCooldownTicks,
        int secondaryAttackCooldownTicks,
        int firingTicks)
    {
        Id = id;
        OwnerId = ownerId;
        Relationship = relationship;
        DefinitionId = definitionId;
        Position = position;
        HitPoints = hitPoints;
        MaximumHitPoints = maximumHitPoints;
        State = state;
        ConstructionProgress = constructionProgress;
        IsActive = isActive;
        UpgradeLevel = upgradeLevel;
        RallyPoint = rallyPoint;
        TargetEntityId = targetEntityId;
        VeteranRank = veteranRank;
        ArmorPercent = armorPercent;
        OilContent = oilContent;
        ActiveRepairOperationCount = activeRepairOperationCount;
        PrimaryAttackCooldownTicks = primaryAttackCooldownTicks;
        SecondaryAttackCooldownTicks = secondaryAttackCooldownTicks;
        FiringTicks = firingTicks;
    }
}
