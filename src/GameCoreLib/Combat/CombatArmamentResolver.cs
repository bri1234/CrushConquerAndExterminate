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

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using GameCoreLib.Entity;

namespace GameCoreLib.Combat;

/// <summary>Resolves the supported weapon channels once for each combat definition.</summary>
internal static class CombatArmamentResolver
{
    /// <summary>
    /// The projectile families this system cannot fire yet.
    /// </summary>
    /// <remarks>
    /// Only the family that is never fired regularly remains. The energy fences carry such a
    /// descriptor and use its damage values for their arcs, which <see cref="FenceArcSystem"/>
    /// applies; the Orion X has no state machine behind it at all.
    /// </remarks>
    /// <summary>Checks target eligibility before issuing an order, independently of firing range.</summary>
    internal static bool CanEngage(DamageableEntity unit, GameEntity target)
    {
        if (!TryGetArmaments(unit, out _, out var weapons))
        {
            return false;
        }

        AttackTarget attackTarget = AttackTarget.FromEntity(target);
        return weapons.Any(weapon => AttackEvaluator.IsDomainAllowed(weapon, attackTarget));
    }

    private static readonly HashSet<ProjectileKind> UnsupportedKinds = [ProjectileKind.None];

    /// <summary>The supported weapons of every combat definition, resolved once per definition.</summary>
    /// <remarks>
    /// Combat definitions come from fixed catalogs, so their weapons never change. Every armed
    /// entity asks for them in every tick, which used to rebuild the list each time.
    /// </remarks>
    private static readonly ConditionalWeakTable<CombatDefinition, WeaponDefinition[]> SupportedWeapons = new();

    /// <summary>
    /// Gets the combat definition and primary weapon of an entity that can fire.
    /// </summary>
    /// <param name="attacker">The entity to inspect.</param>
    /// <param name="definition">Receives the combat definition.</param>
    /// <param name="weapon">Receives the primary weapon.</param>
    /// <returns>Whether the entity has a usable weapon.</returns>
    internal static bool TryGetArmament(
        DamageableEntity attacker,
        [NotNullWhen(true)] out CombatDefinition? definition,
        [NotNullWhen(true)] out WeaponDefinition? weapon)
    {
        if (!TryGetArmaments(attacker, out definition, out IReadOnlyList<WeaponDefinition>? weapons))
        {
            weapon = null;
            return false;
        }

        weapon = weapons[0];
        return true;
    }

    /// <summary>
    /// Gets every usable attack channel of an entity.
    /// </summary>
    /// <param name="attacker">The entity to inspect.</param>
    /// <param name="definition">Receives its combat definition.</param>
    /// <param name="weapons">Receives the supported weapons in channel order.</param>
    /// <returns>Whether at least one usable channel exists.</returns>
    /// <remarks>
    /// The values come from <see cref="CombatLoadoutResolver"/> rather than straight from the
    /// definition table, so a modular vehicle fights with the assembly it was built with.
    /// </remarks>
    internal static bool TryGetArmaments(
        DamageableEntity attacker,
        [NotNullWhen(true)] out CombatDefinition? definition,
        [NotNullWhen(true)] out IReadOnlyList<WeaponDefinition>? weapons)
    {
        definition = null;
        weapons = null;

        if (attacker is not (MobileEntity or Tower) ||
            !CombatLoadoutResolver.TryResolve(attacker, out definition) ||
            !definition.IsArmed ||
            !definition.HasUsableRange)
        {
            definition = null;
            return false;
        }

        if (attacker is StructureEntity { State: not Enums.StructureState.Operational })
        {
            definition = null;
            return false;
        }

        WeaponDefinition[] supported = SupportedWeapons.GetValue(definition, ResolveSupportedWeapons);
        if (supported.Length == 0)
        {
            definition = null;
            return false;
        }

        weapons = supported;
        return true;
    }

    /// <summary>
    /// Resolves the weapons of one combat definition that the simulation can fire.
    /// </summary>
    /// <param name="definition">The combat definition.</param>
    /// <returns>The supported weapons in channel order.</returns>
    private static WeaponDefinition[] ResolveSupportedWeapons(CombatDefinition definition) =>
        definition.WeaponIds
            .Select(WeaponCatalog.Get)
            .Where(candidate => !UnsupportedKinds.Contains(candidate.Kind))
            .ToArray();
}
