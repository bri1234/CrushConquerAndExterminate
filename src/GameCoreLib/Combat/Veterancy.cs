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
using GameCoreLib.Production.Prototypes;

namespace GameCoreLib.Combat;

/// <summary>
/// Promotes entities for the damage they deal and heals the ones that regenerate.
/// </summary>
/// <remarks>
/// Experience is the damage an entity has actually taken off enemies. Friendly fire earns
/// nothing, and once an entity reaches the highest rank it stops counting.
/// </remarks>
public static class Veterancy
{
    /// <summary>
    /// The number of hit points regenerated per rank, as a divisor of the maximum.
    /// </summary>
    private static readonly int[] RegenerationDenominatorByRank = [0, 4800, 2400];

    /// <summary>The denominator the self-repair vehicle module regenerates with.</summary>
    private const int SelfRepairModuleDenominator = 4000;

    /// <summary>The fixed-point scale the regeneration accumulator counts in.</summary>
    private const int RegenerationScale = 256;

    /// <summary>
    /// The definition that heals itself from the damage it deals.
    /// </summary>
    /// <remarks>
    /// Colossus is the only unit with this rule, and like the promotion itself it stops once the
    /// unit reaches the highest rank.
    /// </remarks>
    private const int SelfHealingDefinitionId = 148;

    /// <summary>
    /// Credits one attacker for the damage it dealt and promotes it when it earns a rank.
    /// </summary>
    /// <param name="attacker">The entity that dealt the damage.</param>
    /// <param name="target">The entity that took it.</param>
    /// <param name="effectiveDamage">The damage after armour, including overkill.</param>
    public static void CreditDamage(
        DamageableEntity attacker,
        DamageableEntity target,
        int effectiveDamage)
    {
        ArgumentNullException.ThrowIfNull(attacker);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentOutOfRangeException.ThrowIfNegative(effectiveDamage);

        if (effectiveDamage == 0 ||
            attacker.IsDestroyed ||
            attacker.OwnerId == target.OwnerId ||
            attacker.VeteranRank >= VeterancyTables.MaximumRank)
        {
            return;
        }

        attacker.Experience = checked(attacker.Experience + effectiveDamage);
        attacker.VeteranRank = Math.Clamp(
            attacker.Experience / attacker.MaximumHitPoints,
            0,
            VeterancyTables.MaximumRank);

        if (attacker is MobileEntity { DefinitionId: SelfHealingDefinitionId })
        {
            attacker.RestoreHitPoints(effectiveDamage / 4);
        }
    }

    /// <summary>
    /// Heals one idle entity by the share of a tick it has earned.
    /// </summary>
    /// <param name="entity">The entity that may regenerate.</param>
    /// <remarks>
    /// Only veteran infantry and vehicles carrying the self-repair module regenerate, and only
    /// while they are neither moving nor shooting. The accumulator carries the fraction of a
    /// hit point between ticks, so slow regeneration is not rounded away to nothing.
    /// </remarks>
    public static void Regenerate(DamageableEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (entity.IsDestroyed ||
            entity.HitPoints >= entity.MaximumHitPoints ||
            !IsIdle(entity))
        {
            entity.RegenerationAccumulator = 0;
            return;
        }

        int denominator = GetRegenerationDenominator(entity);
        if (denominator <= 0)
        {
            entity.RegenerationAccumulator = 0;
            return;
        }

        int accumulated = entity.RegenerationAccumulator +
            (entity.MaximumHitPoints * RegenerationScale / denominator);
        int healed = accumulated / RegenerationScale;
        entity.RegenerationAccumulator = accumulated % RegenerationScale;
        if (healed > 0)
        {
            entity.RestoreHitPoints(healed);
        }
    }

    /// <summary>
    /// Gets the regeneration divisor one entity heals with.
    /// </summary>
    /// <param name="entity">The entity to classify.</param>
    /// <returns>Zero when it does not regenerate; otherwise the positive divisor.</returns>
    private static int GetRegenerationDenominator(DamageableEntity entity)
    {
        if (entity is not MobileEntity unit)
        {
            return 0;
        }

        if (HasSelfRepairModule(unit))
        {
            return SelfRepairModuleDenominator;
        }

        // Only infantry regenerates from rank alone.
        if (unit.VeteranRank <= 0 ||
            !CombatDefinitionCatalog.TryGet(unit.DefinitionId, out CombatDefinition? definition) ||
            definition.TargetClass != DamageClass.Infantry)
        {
            return 0;
        }

        return RegenerationDenominatorByRank[unit.VeteranRank];
    }

    /// <summary>
    /// Determines whether one modular vehicle carries the self-repair module.
    /// </summary>
    /// <param name="unit">The unit to inspect.</param>
    /// <returns>Whether the module is part of its design.</returns>
    private static bool HasSelfRepairModule(MobileEntity unit) =>
        SupportModules.Has(unit, PrototypeSupportModules.SelfRepair);

    /// <summary>
    /// Determines whether one entity is doing nothing that would interrupt healing.
    /// </summary>
    /// <param name="entity">The entity to classify.</param>
    /// <returns>Whether it is standing still with no order and no shot pending.</returns>
    private static bool IsIdle(DamageableEntity entity) =>
        entity is MobileEntity
        {
            Velocity.X.RawValue: 0,
            Velocity.Y.RawValue: 0,
            PendingActionKind: null,
            AttackCooldownTicks: 0,
        };
}
