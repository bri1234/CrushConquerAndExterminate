/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Combat;

namespace GameCoreLib.Ai;

/// <summary>Identifies whether an attack evaluation could be performed legally.</summary>
public enum AiAttackEvaluationStatus
{
    /// <summary>The attacker and target were legal observations and channels were evaluated.</summary>
    Available,

    /// <summary>The attacker is not a living owned combat entity.</summary>
    AttackerUnavailable,

    /// <summary>The target is not currently visible and attackable.</summary>
    TargetUnavailable,

    /// <summary>The attacker has no usable attack channel.</summary>
    AttackerUnarmed,

    /// <summary>The requested ground position lies outside the map.</summary>
    PositionOutsideMap,

    /// <summary>Unseen intermediate tiles prevent a fog-safe line-of-sight answer.</summary>
    LineOfSightUnknown,
}

/// <summary>Describes the readiness of one attack channel.</summary>
public readonly struct AiAttackChannelEvaluation
{
    /// <summary>Gets the zero-based channel index.</summary>
    public int ChannelIndex
    {
        get;
    }

    /// <summary>Gets the stable weapon identifier.</summary>
    public int WeaponId
    {
        get;
    }

    /// <summary>Gets the geometric and targeting readiness.</summary>
    public AttackReadiness Readiness
    {
        get;
    }

    /// <summary>Gets the remaining ticks before this channel may fire.</summary>
    public int CooldownTicks
    {
        get;
    }

    /// <summary>Gets whether this channel could fire during the current combat tick.</summary>
    public bool CanFireNow => Readiness == AttackReadiness.Ready && CooldownTicks == 0;

    /// <summary>Creates one immutable channel evaluation.</summary>
    /// <param name="channelIndex">The zero-based channel index.</param>
    /// <param name="weaponId">The stable weapon identifier.</param>
    /// <param name="readiness">The targeting readiness.</param>
    /// <param name="cooldownTicks">The remaining cooldown.</param>
    internal AiAttackChannelEvaluation(
        int channelIndex,
        int weaponId,
        AttackReadiness readiness,
        int cooldownTicks)
    {
        ChannelIndex = channelIndex;
        WeaponId = weaponId;
        Readiness = readiness;
        CooldownTicks = cooldownTicks;
    }
}

/// <summary>
/// Contains a fog-of-war-safe evaluation of every usable weapon channel against one target.
/// </summary>
public sealed class AiAttackEvaluation
{
    /// <summary>Gets whether the evaluation could be performed.</summary>
    public AiAttackEvaluationStatus Status
    {
        get;
    }

    /// <summary>Gets the channel results in channel order.</summary>
    public IReadOnlyList<AiAttackChannelEvaluation> Channels
    {
        get;
    }

    /// <summary>Gets whether the simulation would accept an attack order for this pair.</summary>
    public bool CanIssueOrder
    {
        get;
    }

    /// <summary>Gets whether at least one channel can damage the target from some position.</summary>
    public bool CanDamageTarget => Channels.Any(channel =>
        channel.Readiness is not AttackReadiness.WrongDomain and
            not AttackReadiness.InvalidTarget);

    /// <summary>Gets whether at least one channel can fire immediately.</summary>
    public bool CanFireNow => Channels.Any(channel => channel.CanFireNow);

    /// <summary>Creates one immutable attack evaluation.</summary>
    /// <param name="status">Whether evaluation was possible.</param>
    /// <param name="channels">The channel results.</param>
    /// <param name="canIssueOrder">Whether an explicit order is valid.</param>
    internal AiAttackEvaluation(
        AiAttackEvaluationStatus status,
        IEnumerable<AiAttackChannelEvaluation> channels,
        bool canIssueOrder)
    {
        ArgumentNullException.ThrowIfNull(channels);
        Status = status;
        Channels = Array.AsReadOnly(channels.ToArray());
        CanIssueOrder = canIssueOrder;
    }
}
