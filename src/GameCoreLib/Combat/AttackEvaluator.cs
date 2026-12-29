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

using GameCoreLib.Entity;
using GameCoreLib.Multiplayer;

namespace GameCoreLib.Combat;

/// <summary>
/// Decides whether one entity may fire at another right now.
/// </summary>
public sealed class AttackEvaluator
{
    /// <summary>
    /// The distance in pixels subtracted when the target is a building.
    /// </summary>
    /// <remarks>
    /// A building is measured from its centre, so without this correction a unit standing at
    /// its wall would count as one tile further away than it is.
    /// </remarks>
    internal const int BuildingDistanceCorrection = 32;

    private readonly LineOfSight _lineOfSight;
    private readonly MultiplayerMatchState? _match;

    /// <summary>
    /// Creates an evaluator for one map state.
    /// </summary>
    /// <param name="lineOfSight">The line-of-sight test of the current tick.</param>
    /// <param name="match">The optional current team relationships.</param>
    public AttackEvaluator(LineOfSight lineOfSight, MultiplayerMatchState? match = null)
    {
        ArgumentNullException.ThrowIfNull(lineOfSight);
        _lineOfSight = lineOfSight;
        _match = match;
    }

    /// <summary>
    /// Determines whether an attacker may fire one weapon at a target.
    /// </summary>
    /// <param name="attacker">The entity that would fire.</param>
    /// <param name="definition">The attacker's combat definition.</param>
    /// <param name="weapon">The weapon that would be fired.</param>
    /// <param name="target">The prospective target.</param>
    /// <returns>Why the attack is or is not possible.</returns>
    public AttackReadiness Evaluate(
        GameEntity attacker,
        CombatDefinition definition,
        WeaponDefinition weapon,
        GameEntity target)
    {
        ArgumentNullException.ThrowIfNull(attacker);
        ArgumentNullException.ThrowIfNull(target);
        return EvaluateFromPosition(
            attacker.Position,
            attacker.OwnerId,
            definition,
            weapon,
            AttackTarget.FromEntity(target),
            allowAlliedTarget: false);
    }

    /// <summary>
    /// Determines whether an attacker may fire one weapon at a resolved target.
    /// </summary>
    /// <param name="attacker">The entity that would fire.</param>
    /// <param name="definition">The attacker's combat definition.</param>
    /// <param name="weapon">The weapon that would be fired.</param>
    /// <param name="target">What the attack is aimed at.</param>
    /// <returns>Why the attack is or is not possible.</returns>
    internal AttackReadiness Evaluate(
        GameEntity attacker,
        CombatDefinition definition,
        WeaponDefinition weapon,
        AttackTarget target)
    {
        ArgumentNullException.ThrowIfNull(attacker);
        return EvaluateFromPosition(
            attacker.Position,
            attacker.OwnerId,
            definition,
            weapon,
            target,
            allowAlliedTarget: false);
    }

    /// <summary>
    /// Determines whether an explicitly ordered attack may fire one weapon at a target.
    /// </summary>
    /// <param name="attacker">The entity that received the attack order.</param>
    /// <param name="definition">The attacker's combat definition.</param>
    /// <param name="weapon">The weapon that would be fired.</param>
    /// <param name="target">The explicitly ordered target.</param>
    /// <returns>Why the attack is or is not possible.</returns>
    internal AttackReadiness EvaluateOrderedAttack(
        GameEntity attacker,
        CombatDefinition definition,
        WeaponDefinition weapon,
        AttackTarget target)
    {
        ArgumentNullException.ThrowIfNull(attacker);
        return EvaluateFromPosition(
            attacker.Position,
            attacker.OwnerId,
            definition,
            weapon,
            target,
            allowAlliedTarget: true);
    }

    /// <summary>
    /// Determines whether an owner could fire one weapon from a prospective position.
    /// </summary>
    /// <param name="attackerPosition">The prospective firing position.</param>
    /// <param name="attackerOwnerId">The owner of the prospective attacker.</param>
    /// <param name="definition">The attacker's combat definition.</param>
    /// <param name="weapon">The weapon being evaluated.</param>
    /// <param name="target">The prospective target.</param>
    /// <param name="allowAlliedTarget">Whether an explicit order may target an allied entity.</param>
    /// <returns>Why the attack is or is not possible.</returns>
    internal AttackReadiness EvaluateFromPosition(
        FixedVector2 attackerPosition,
        int attackerOwnerId,
        CombatDefinition definition,
        WeaponDefinition weapon,
        AttackTarget target,
        bool allowAlliedTarget = false)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(weapon);

        // Bare ground belongs to nobody and can always be shot at; only an entity has an owner
        // to be allied with and a state that can put it out of reach.
        if (target.Entity is GameEntity targetEntity &&
            ((!allowAlliedTarget && AreAllied(attackerOwnerId, targetEntity.OwnerId)) ||
             !IsAttackable(targetEntity, out _)))
        {
            return AttackReadiness.InvalidTarget;
        }

        if (!IsDomainAllowed(weapon, target))
        {
            return AttackReadiness.WrongDomain;
        }

        int distance = CombatGeometry.DistanceInPixels(attackerPosition, target.Position);
        if (target.TargetClass == DamageClass.Building)
        {
            distance = Math.Max(0, distance - BuildingDistanceCorrection);
        }

        if (distance > definition.MaximumRangeInPixels)
        {
            return AttackReadiness.TooFar;
        }

        if (distance < definition.MinimumRangeInPixels)
        {
            return AttackReadiness.TooClose;
        }

        return _lineOfSight.IsClear(attackerPosition, target.Position, weapon.Flags, target.Entity)
            ? AttackReadiness.Ready
            : AttackReadiness.BlockedLineOfSight;
    }

    /// <summary>
    /// Gets whether two owners are the same player or current allies.
    /// </summary>
    /// <param name="firstOwnerId">The first entity owner.</param>
    /// <param name="secondOwnerId">The second entity owner.</param>
    /// <returns>Whether combat treats the owners as allied.</returns>
    internal bool AreAllied(int firstOwnerId, int secondOwnerId) =>
        _match?.AreAllied(firstOwnerId, secondOwnerId) ??
        firstOwnerId > 0 && firstOwnerId == secondOwnerId;

    /// <summary>
    /// Resolves a blocking fence for a weapon whose shots stop at intervening objects.
    /// </summary>
    /// <param name="attacker">The firing entity.</param>
    /// <param name="weapon">The weapon being fired.</param>
    /// <param name="target">The intended target.</param>
    /// <param name="blocker">Receives the blocking fence or building.</param>
    /// <returns>Whether a living object in the way receives the shot instead.</returns>
    internal bool TryRedirectToBlocker(
        GameEntity attacker,
        WeaponDefinition weapon,
        AttackTarget target,
        out DamageableEntity? blocker)
    {
        blocker = null;
        if (!_lineOfSight.TryGetBlockingObject(
                attacker.Position,
                target.Position,
                weapon.Flags,
                target.Entity,
                out StructureEntity? structure) ||
            structure is null ||
            !IsAttackable(structure, out _))
        {
            return false;
        }

        blocker = structure;
        return true;
    }

    /// <summary>
    /// Determines whether an entity can be shot at all.
    /// </summary>
    /// <param name="target">The prospective target.</param>
    /// <param name="definition">Receives the target's combat definition.</param>
    /// <returns>Whether the entity is a living, damageable target with combat data.</returns>
    public static bool IsAttackable(
        GameEntity target,
        out CombatDefinition definition)
    {
        definition = null!;
        if (target is not DamageableEntity { IsDestroyed: false })
        {
            return false;
        }

        if (target is StructureEntity { State: Enums.StructureState.Destroying })
        {
            return false;
        }

        int definitionId = target switch
        {
            MobileEntity unit => unit.DefinitionId,
            StructureEntity structure => structure.DefinitionId,
            _ => -1,
        };

        return definitionId >= 0 &&
            CombatDefinitionCatalog.TryGet(definitionId, out definition!);
    }

    /// <summary>
    /// Determines whether a weapon may engage a target in its domain.
    /// </summary>
    /// <param name="weapon">The weapon being fired.</param>
    /// <param name="target">The prospective target.</param>
    /// <returns>Whether ground and air rules allow the shot.</returns>
    /// <remarks>
    /// Without <see cref="WeaponFlags.CanTargetAir"/> anything off the ground is unattackable,
    /// and with <see cref="WeaponFlags.AirTargetsOnly"/> anything on it is.
    /// </remarks>
    internal static bool IsDomainAllowed(WeaponDefinition weapon, AttackTarget target)
    {
        // Ground is never airborne, so a weapon built only for aircraft refuses to shoot at it.
        if (weapon.Flags.HasFlag(WeaponFlags.AirTargetsOnly))
        {
            return target.IsAirborne;
        }

        return !target.IsAirborne || weapon.Flags.HasFlag(WeaponFlags.CanTargetAir);
    }
}
