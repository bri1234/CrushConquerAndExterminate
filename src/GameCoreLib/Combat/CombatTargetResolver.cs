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

using GameCoreLib.Actions;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;

namespace GameCoreLib.Combat;

/// <summary>Resolves visible targets and redirects blocked attacks to legal obstacles.</summary>
internal sealed class CombatTargetResolver(GameMap map, MultiplayerMatchState? match, FogOfWarState? fogOfWar)
{
    /// <summary>
    /// Resolves the actual target of one geometrically ready attack channel.
    /// </summary>
    /// <param name="channelIndex">The zero-based attack channel.</param>
    /// <param name="attacker">The firing entity.</param>
    /// <param name="definition">The attacker's combat definition.</param>
    /// <param name="weapon">The channel weapon.</param>
    /// <param name="target">The intended target.</param>
    /// <param name="evaluator">The current attack evaluator.</param>
    /// <returns>A ready channel, or <see langword="null"/>.</returns>
    internal static (int ChannelIndex, WeaponDefinition Weapon, AttackTarget Target)? ResolveAttackChannel(
        int channelIndex,
        DamageableEntity attacker,
        CombatDefinition definition,
        WeaponDefinition weapon,
        AttackTarget target,
        AttackEvaluator evaluator)
    {
        // A forced attack may fire at what an unordered one would spare, and one aimed at bare
        // ground is forced by definition.
        bool isOrderedAttack = attacker switch
        {
            MobileEntity { PendingActionKind: UnitActionKind.Attack } unit =>
                !target.HasEntity || unit.TargetEntityId == target.EntityId,
            Tower tower => target.HasEntity
                ? tower.OrderedTargetEntityId == target.EntityId
                : tower.AttackGroundPosition == target.Position,
            _ => false,
        };
        AttackReadiness readiness = isOrderedAttack
            ? evaluator.EvaluateOrderedAttack(attacker, definition, weapon, target)
            : evaluator.Evaluate(attacker, definition, weapon, target);
        if (readiness == AttackReadiness.Ready)
        {
            return (channelIndex, weapon, target);
        }

        if (readiness == AttackReadiness.BlockedLineOfSight &&
            evaluator.TryRedirectToBlocker(attacker, weapon, target, out DamageableEntity? blocker))
        {
            return (channelIndex, weapon, AttackTarget.FromEntity(blocker!));
        }

        return null;
    }

    /// <summary>
    /// Drops a target reference whose entity the shot just destroyed.
    /// </summary>
    /// <param name="attacker">The entity that fired.</param>
    /// <param name="target">The entity it fired at.</param>
    /// <remarks>
    /// A shot can kill within the tick that fired it. Waiting for the next tick to notice
    /// would leave the attacker pointing at an entity that no longer exists, which is a state
    /// no save game and no snapshot may contain.
    /// </remarks>
    internal static void ReleaseDeadTarget(DamageableEntity attacker, AttackTarget target)
    {
        // A piece of ground cannot die, so an order on one stands until the player replaces it.
        if (target.Entity is not GameEntity entity || AttackEvaluator.IsAttackable(entity, out _))
        {
            return;
        }

        switch (attacker)
        {
            case Tower tower:
                tower.TargetEntityId = null;
                if (tower.OrderedTargetEntityId == entity.Id)
                {
                    tower.ClearAttackOrder();
                }
                break;

            case MobileEntity { PendingActionKind: UnitActionKind.Attack } unit:
                unit.CancelActionAndMovement();
                break;
        }
    }

    /// <summary>
    /// Determines what an attacker is currently shooting at.
    /// </summary>
    /// <param name="attacker">The entity looking for its target.</param>
    /// <param name="definition">The attacker's combat definition.</param>
    /// <param name="weapons">The weapons that could be fired.</param>
    /// <param name="evaluator">The current attack evaluator.</param>
    /// <param name="acquisition">The current target search.</param>
    /// <returns>The current target, or <see langword="null"/> when there is none.</returns>
    internal AttackTarget? ResolveTarget(
        DamageableEntity attacker,
        CombatDefinition definition,
        IReadOnlyList<WeaponDefinition> weapons,
        AttackEvaluator evaluator,
        TargetAcquisition acquisition)
    {
        if (attacker is MobileEntity unit)
        {
            if (unit.PendingActionKind is null)
            {
                // An idle unit defends itself, but never leaves its position to do so.
                GameEntity? defended = acquisition.Select(unit, definition, weapons);
                return defended is null ? null : AttackTarget.FromEntity(defended);
            }

            if (unit.PendingActionKind != UnitActionKind.Attack)
            {
                return null;
            }

            // A forced attack on a piece of ground has nothing that could go away under it.
            if (unit.AttackGroundPosition is FixedVector2 groundPosition)
            {
                return AttackTarget.OnGround(groundPosition);
            }

            if (unit.TargetEntityId is not Guid orderedId)
            {
                return null;
            }

            GameEntity? ordered = FindEntity(orderedId);
            if (ordered is null ||
                !AttackEvaluator.IsAttackable(ordered, out _) ||
                !IsVisibleTo(unit, ordered))
            {
                // The order outlived its target; drop it so the unit becomes idle again.
                unit.CancelActionAndMovement();
                return null;
            }

            return AttackTarget.FromEntity(ordered);
        }

        if (attacker is not Tower tower)
        {
            return null;
        }

        if (ResolveTowerAttackOrder(tower, definition, weapons, evaluator) is AttackTarget orderedTarget)
        {
            tower.TargetEntityId = orderedTarget.Entity?.Id;
            return orderedTarget;
        }

        GameEntity? current = tower.TargetEntityId is Guid targetId ? FindEntity(targetId) : null;
        if (current is not null &&
            IsVisibleTo(tower, current) &&
            TargetAcquisition.IsAutomaticTarget(current) &&
            AttackEvaluator.IsAttackable(current, out _) &&
            weapons.Any(weapon =>
                evaluator.Evaluate(tower, definition, weapon, current) == AttackReadiness.Ready ||
                evaluator.TryRedirectToBlocker(
                    tower,
                    weapon,
                    AttackTarget.FromEntity(current),
                    out _)))
        {
            return AttackTarget.FromEntity(current);
        }

        GameEntity? acquired = acquisition.Select(tower, definition, weapons);
        tower.TargetEntityId = acquired?.Id;
        return acquired is null ? null : AttackTarget.FromEntity(acquired);
    }

    /// <summary>
    /// Gives a fireable player order priority without losing it during automatic targeting.
    /// </summary>
    /// <param name="tower">The tower carrying the order.</param>
    /// <param name="definition">The tower's combat definition.</param>
    /// <param name="weapons">The supported weapons.</param>
    /// <param name="evaluator">The current range and sight-line evaluator.</param>
    /// <returns>The ordered target when a weapon can fire, otherwise <see langword="null"/>.</returns>
    private AttackTarget? ResolveTowerAttackOrder(
        Tower tower,
        CombatDefinition definition,
        IReadOnlyList<WeaponDefinition> weapons,
        AttackEvaluator evaluator)
    {
        AttackTarget target;
        if (tower.AttackGroundPosition is FixedVector2 groundPosition)
        {
            target = AttackTarget.OnGround(groundPosition);
        }
        else if (tower.OrderedTargetEntityId is Guid targetId)
        {
            GameEntity? entity = FindEntity(targetId);
            if (entity is null || !AttackEvaluator.IsAttackable(entity, out _) || !IsVisibleTo(tower, entity))
            {
                tower.ClearAttackOrder();
                return null;
            }

            target = AttackTarget.FromEntity(entity);
        }
        else
        {
            return null;
        }

        foreach (WeaponDefinition weapon in weapons)
        {
            AttackReadiness readiness = evaluator.EvaluateOrderedAttack(tower, definition, weapon, target);
            if (readiness == AttackReadiness.Ready ||
                (readiness == AttackReadiness.BlockedLineOfSight &&
                 evaluator.TryRedirectToBlocker(tower, weapon, target, out _)))
            {
                return target;
            }
        }

        return null;
    }

    /// <summary>
    /// Determines whether an attacker may perceive one candidate under fog of war.
    /// </summary>
    /// <param name="attacker">The observing attacker.</param>
    /// <param name="candidate">The prospective target.</param>
    /// <returns>Whether target selection may use the candidate.</returns>
    internal bool IsVisibleTo(GameEntity attacker, GameEntity candidate) =>
        fogOfWar is null ||
        match is null ||
        fogOfWar.IsEntityVisible(attacker.OwnerId, candidate, match);

    /// <summary>
    /// Finds one entity of the map by identifier.
    /// </summary>
    /// <param name="id">The entity identifier to look up.</param>
    /// <returns>The entity, or <see langword="null"/> when it is gone.</returns>
    private GameEntity? FindEntity(Guid id) =>
        map.TryGetEntity(id, out GameEntity? entity) ? entity : null;
}
