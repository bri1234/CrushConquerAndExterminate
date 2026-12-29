/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Entity;

namespace GameCoreLib.Combat;

/// <summary>
/// Describes what one attack is aimed at, which is either an entity or a point of the map.
/// </summary>
/// <remarks>
/// The firing path needs four things from what it shoots at: where it is, how large it is, how
/// high it is, and which identifier the shot carries. An entity answers all four, and so does a
/// piece of ground an explicitly forced attack was pointed at.
/// </remarks>
public readonly struct AttackTarget
{
    /// <summary>Creates a target from its resolved parts.</summary>
    /// <param name="entity">The targeted entity, or <see langword="null"/> for a point.</param>
    /// <param name="position">The point the attack is aimed at.</param>
    /// <param name="sizeClass">The size class used by scatter and the blast test.</param>
    /// <param name="targetClass">The damage class the attack resolves against.</param>
    /// <param name="heightInPixels">The height the attack arrives at.</param>
    private AttackTarget(
        GameEntity? entity,
        FixedVector2 position,
        int sizeClass,
        DamageClass targetClass,
        int heightInPixels)
    {
        Entity = entity;
        Position = position;
        SizeClass = sizeClass;
        TargetClass = targetClass;
        HeightInPixels = heightInPixels;
    }

    /// <summary>Gets the targeted entity, or <see langword="null"/> for a piece of ground.</summary>
    public GameEntity? Entity
    {
        get;
    }

    /// <summary>Gets the point the attack is aimed at, in world pixels.</summary>
    public FixedVector2 Position
    {
        get;
    }

    /// <summary>Gets the size class used by scatter and the blast test.</summary>
    public int SizeClass
    {
        get;
    }

    /// <summary>Gets the damage class the attack resolves against.</summary>
    public DamageClass TargetClass
    {
        get;
    }

    /// <summary>Gets the height the attack arrives at, in pixels.</summary>
    public int HeightInPixels
    {
        get;
    }

    /// <summary>Gets whether the attack is aimed at an entity rather than at the ground.</summary>
    public bool HasEntity => Entity is not null;

    /// <summary>Gets the identifier a shot at this target carries, empty for a piece of ground.</summary>
    public Guid EntityId => Entity?.Id ?? Guid.Empty;

    /// <summary>Gets the owner of the target, or zero for a piece of ground.</summary>
    public int OwnerId => Entity?.OwnerId ?? 0;

    /// <summary>Gets whether the target is an aircraft off the ground.</summary>
    public bool IsAirborne => Entity is Aircraft { IsAirborne: true };

    /// <summary>Aims one attack at an entity.</summary>
    /// <param name="entity">The entity being shot at.</param>
    /// <returns>The resolved target.</returns>
    public static AttackTarget FromEntity(GameEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        AttackEvaluator.IsAttackable(entity, out CombatDefinition definition);
        return new AttackTarget(
            entity,
            entity.Position,
            definition?.SizeClass ?? 0,
            definition?.TargetClass ?? DamageClass.Infantry,
            entity is Aircraft aircraft ? CombatGeometry.ToPixels(aircraft.Height) : 0);
    }

    /// <summary>Aims one attack at a point of the map.</summary>
    /// <param name="position">The point being shot at.</param>
    /// <returns>The resolved target.</returns>
    /// <remarks>
    /// Bare ground is as small and as low as a target gets, so it takes the tightest scatter
    /// and the smallest blast deduction the tables offer.
    /// </remarks>
    public static AttackTarget OnGround(FixedVector2 position) =>
        new(null, position, sizeClass: 0, DamageClass.Infantry, heightInPixels: 0);
}
