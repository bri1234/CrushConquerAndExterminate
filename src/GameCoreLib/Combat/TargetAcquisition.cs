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
using GameCoreLib.Map;

namespace GameCoreLib.Combat;

/// <summary>
/// Picks a target for an armed entity that has no order of its own.
/// </summary>
/// <remarks>
/// The search covers a square tile window around the attacker whose radius is the smaller of
/// sight range and weapon range: an entity only looks for what it could actually shoot. Mobile
/// units take precedence over defensive towers. Regular buildings require an explicit player
/// order, and aircraft never acquire targets automatically.
/// </remarks>
public sealed class TargetAcquisition
{
    private readonly AttackEvaluator _evaluator;
    private readonly CombatTickIndex _index;
    private readonly Func<GameEntity, GameEntity, bool>? _isCandidateVisible;

    /// <summary>
    /// Creates a target search for one map state.
    /// </summary>
    /// <param name="map">The map holding the candidate targets.</param>
    /// <param name="evaluator">The evaluator deciding whether a candidate can be hit.</param>
    /// <remarks>
    /// The candidates are bucketed by tile once per tick, so that scanning a window costs a
    /// handful of dictionary lookups instead of a pass over every entity on the map.
    /// </remarks>
    public TargetAcquisition(GameMap map, AttackEvaluator evaluator)
        : this(map, evaluator, new CombatTickIndex(map), isCandidateVisible: null)
    {
    }

    /// <summary>
    /// Creates a target search sharing one combat tick index.
    /// </summary>
    /// <param name="map">The map holding the candidate targets.</param>
    /// <param name="evaluator">The evaluator deciding whether a candidate can be hit.</param>
    /// <param name="index">The shared spatial index of the combat tick.</param>
    /// <param name="isCandidateVisible">
    /// An optional visibility predicate receiving the attacker and candidate.
    /// </param>
    internal TargetAcquisition(
        GameMap map,
        AttackEvaluator evaluator,
        CombatTickIndex index,
        Func<GameEntity, GameEntity, bool>? isCandidateVisible = null)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(evaluator);
        ArgumentNullException.ThrowIfNull(index);
        _evaluator = evaluator;
        _index = index;
        _isCandidateVisible = isCandidateVisible;
    }

    /// <summary>
    /// Selects the target an idle attacker engages.
    /// </summary>
    /// <param name="attacker">The entity looking for a target.</param>
    /// <param name="definition">The attacker's combat definition.</param>
    /// <param name="weapon">The weapon that would be fired.</param>
    /// <returns>The chosen target, or <see langword="null"/> when nothing is reachable.</returns>
    public GameEntity? Select(
        GameEntity attacker,
        CombatDefinition definition,
        WeaponDefinition weapon) =>
        Select(attacker, definition, [weapon]);

    /// <summary>
    /// Selects a target reachable by at least one attack channel.
    /// </summary>
    /// <param name="attacker">The entity looking for a target.</param>
    /// <param name="definition">The attacker's combat definition.</param>
    /// <param name="weapons">The usable attack channels.</param>
    /// <returns>The chosen target, or <see langword="null"/>.</returns>
    internal GameEntity? Select(
        GameEntity attacker,
        CombatDefinition definition,
        IReadOnlyList<WeaponDefinition> weapons)
    {
        ArgumentNullException.ThrowIfNull(attacker);
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(weapons);

        if (attacker is Aircraft)
        {
            return null;
        }

        int radius = definition.TargetAcquisitionRangeInTiles;
        if (radius <= 0)
        {
            return null;
        }

        Point centre = CombatGeometry.ToTile(attacker.Position);
        DamageableEntity? unitTarget = null;
        DamageableEntity? towerTarget = null;
        int unitDistance = int.MaxValue;
        int towerDistance = int.MaxValue;

        foreach (DamageableEntity candidate in _index.EnumerateDamageable(centre, radius))
        {
            if (candidate.OwnerId <= 0 ||
                candidate.OwnerId == attacker.OwnerId ||
                ReferenceEquals(candidate, attacker) ||
                (_isCandidateVisible is not null && !_isCandidateVisible(attacker, candidate)) ||
                !IsAutomaticTarget(candidate) ||
                !AttackEvaluator.IsAttackable(candidate, out _) ||
                !CanAttackWithAnyWeapon(attacker, definition, weapons, candidate))
            {
                continue;
            }

            int distance = CombatGeometry.DistanceInPixels(
                attacker.Position,
                candidate.Position);
            if (candidate is Tower)
            {
                Replace(ref towerTarget, ref towerDistance, candidate, distance);
            }
            else
            {
                Replace(ref unitTarget, ref unitDistance, candidate, distance);
            }
        }

        // A tower is only remembered as a fallback and used when no mobile unit is in reach.
        return unitTarget ?? towerTarget;
    }

    /// <summary>
    /// Gets whether at least one weapon could fire at a candidate right now.
    /// </summary>
    /// <param name="attacker">The entity looking for a target.</param>
    /// <param name="definition">The attacker's combat definition.</param>
    /// <param name="weapons">The weapons that could be fired.</param>
    /// <param name="candidate">The prospective target.</param>
    /// <returns>Whether any weapon is ready to attack the candidate.</returns>
    private bool CanAttackWithAnyWeapon(
        GameEntity attacker,
        CombatDefinition definition,
        IReadOnlyList<WeaponDefinition> weapons,
        DamageableEntity candidate)
    {
        for (int index = 0; index < weapons.Count; index++)
        {
            if (_evaluator.Evaluate(attacker, definition, weapons[index], candidate) == AttackReadiness.Ready)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Gets whether an entity type may be selected without an explicit attack order.
    /// </summary>
    /// <param name="candidate">The prospective automatic target.</param>
    /// <returns>Whether the candidate is a mobile unit or defensive tower.</returns>
    internal static bool IsAutomaticTarget(GameEntity candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        return candidate is MobileEntity or Tower;
    }

    /// <summary>
    /// Keeps the nearer of two candidates, breaking ties by identifier.
    /// </summary>
    /// <param name="best">The candidate held so far.</param>
    /// <param name="bestDistance">The distance of the candidate held so far.</param>
    /// <param name="candidate">The candidate being offered.</param>
    /// <param name="distance">The distance of the offered candidate.</param>
    /// <remarks>
    /// The identifier breaks the tie because two equally distant targets must resolve the same
    /// way on every peer, which the scan order alone does not guarantee.
    /// </remarks>
    private static void Replace(
        ref DamageableEntity? best,
        ref int bestDistance,
        DamageableEntity candidate,
        int distance)
    {
        if (best is not null &&
            (distance, candidate.Id).CompareTo((bestDistance, best.Id)) >= 0)
        {
            return;
        }

        best = candidate;
        bestDistance = distance;
    }
}
