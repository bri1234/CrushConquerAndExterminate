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
using GameCoreLib.Entity;
using GameCoreLib.Production.Prototypes;

namespace GameCoreLib.Combat;

/// <summary>
/// Resolves the combat values one entity actually fights with.
/// </summary>
public static class CombatLoadoutResolver
{
    private static readonly IReadOnlyDictionary<(int DefinitionId, int WeaponIndex), CombatDefinition>
        PrototypeLoadouts = Load();

    /// <summary>
    /// Gets the combat values of one entity.
    /// </summary>
    /// <param name="entity">The entity whose loadout is requested.</param>
    /// <param name="definition">Receives the effective combat definition.</param>
    /// <returns><see langword="true"/> when the entity has combat values at all.</returns>
    public static bool TryResolve(
        GameEntity entity,
        [NotNullWhen(true)] out CombatDefinition? definition)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return entity switch
        {
            MobileEntity unit =>
                TryResolve(unit.DefinitionId, unit.PrototypeConfigurationWord, out definition),
            StructureEntity structure =>
                CombatDefinitionCatalog.TryGet(structure.DefinitionId, out definition),
            _ => NotArmed(out definition),
        };
    }

    /// <summary>
    /// Gets the combat values of one entity definition and prototype configuration.
    /// </summary>
    /// <param name="definitionId">The stable entity-definition identifier.</param>
    /// <param name="prototypeConfigurationWord">The configuration word, or zero.</param>
    /// <param name="definition">Receives the effective combat definition.</param>
    /// <returns><see langword="true"/> when the combination has combat values.</returns>
    /// <remarks>
    /// A configuration word that does not fit its chassis is dropped rather than repaired.
    /// The plain chassis values then apply, which leaves the vehicle unarmed instead of
    /// letting a malformed word decide what it shoots with.
    /// </remarks>
    public static bool TryResolve(
        int definitionId,
        int prototypeConfigurationWord,
        [NotNullWhen(true)] out CombatDefinition? definition)
    {
        if (prototypeConfigurationWord != 0 &&
            PrototypeRuntimeResolver.TryResolve(
                definitionId,
                prototypeConfigurationWord,
                out PrototypeConfiguration configuration,
                out _) &&
            PrototypeLoadouts.TryGetValue(
                (definitionId, configuration.WeaponIndex),
                out CombatDefinition? loadout))
        {
            definition = loadout;
            return true;
        }

        return CombatDefinitionCatalog.TryGet(definitionId, out definition);
    }

    /// <summary>
    /// Gets the upper assembly one entity carries.
    /// </summary>
    /// <param name="entity">The entity to inspect.</param>
    /// <param name="weapon">Receives the mounted upper-assembly definition.</param>
    /// <returns><see langword="true"/> when the entity is a modular vehicle.</returns>
    /// <remarks>
    /// The roles that are not weapons need their own range and timing too, and they read
    /// them from the same definition the offensive channels are built from.
    /// </remarks>
    public static bool TryGetUpperAssembly(
        GameEntity entity,
        [NotNullWhen(true)] out PrototypeWeaponDefinition? weapon)
    {
        ArgumentNullException.ThrowIfNull(entity);
        weapon = null;
        return entity is MobileEntity unit &&
            TryGetUpperAssembly(unit.DefinitionId, unit.PrototypeConfigurationWord, out weapon);
    }

    /// <summary>
    /// Gets the upper assembly one definition carries in a given modular configuration.
    /// </summary>
    /// <param name="definitionId">The stable unit-definition identifier.</param>
    /// <param name="prototypeConfigurationWord">The configuration word, or zero.</param>
    /// <param name="weapon">Receives the mounted upper-assembly definition.</param>
    /// <returns><see langword="true"/> when the combination is a modular vehicle.</returns>
    public static bool TryGetUpperAssembly(
        int definitionId,
        int prototypeConfigurationWord,
        [NotNullWhen(true)] out PrototypeWeaponDefinition? weapon)
    {
        weapon = null;
        return prototypeConfigurationWord != 0 &&
            PrototypeRuntimeResolver.TryResolve(
                definitionId,
                prototypeConfigurationWord,
                out _,
                out weapon);
    }

    /// <summary>Reports that an entity has no combat values.</summary>
    /// <param name="definition">Receives <see langword="null"/>.</param>
    /// <returns>Always <see langword="false"/>.</returns>
    private static bool NotArmed(out CombatDefinition? definition)
    {
        definition = null;
        return false;
    }

    /// <summary>
    /// Builds the combat values of every chassis and upper-assembly combination.
    /// </summary>
    /// <returns>The loadouts keyed by chassis definition and weapon index.</returns>
    private static IReadOnlyDictionary<(int, int), CombatDefinition> Load()
    {
        var loadouts = new Dictionary<(int, int), CombatDefinition>();
        foreach (PrototypeWeaponDefinition weapon in PrototypeWeaponCatalog.All)
        {
            if (weapon.WeaponId is int weaponId && !WeaponCatalog.TryGet(weaponId, out _))
            {
                throw new InvalidDataException(
                    $"Prototype upper assembly {weapon.WeaponIndex} refers to unknown " +
                    $"weapon {weaponId}.");
            }

            foreach (int definitionId in PrototypeChassisResolver.AllDefinitionIds)
            {
                if (PrototypeChassisResolver.GetFactionColumn(definitionId) !=
                    weapon.WeaponIndex % PrototypeModuleCatalog.FactionVariantCount)
                {
                    continue;
                }

                loadouts.Add(
                    (definitionId, weapon.WeaponIndex),
                    CreateLoadout(CombatDefinitionCatalog.Get(definitionId), weapon));
            }
        }

        return loadouts;
    }

    /// <summary>
    /// Combines one chassis definition with one upper assembly.
    /// </summary>
    /// <param name="chassis">The combat values of the bare chassis.</param>
    /// <param name="weapon">The mounted upper assembly.</param>
    /// <returns>The combat values of the assembled vehicle.</returns>
    /// <remarks>
    /// The chassis keeps everything that describes the vehicle as a target, and the assembly
    /// supplies everything that describes it as an attacker. Only the offensive role adds an
    /// attack channel: a transporter, a repair arm or a radar dish sits on the same kind of
    /// mount but never fires.
    /// </remarks>
    private static CombatDefinition CreateLoadout(
        CombatDefinition chassis,
        PrototypeWeaponDefinition weapon) =>
        new(
            chassis.DefinitionId,
            chassis.TargetClass,
            chassis.DefaultBaseArmor,
            chassis.Accuracy,
            chassis.SightRangeInTiles,
            weapon.MinimumRangeInPixels,
            weapon.MaximumRangeInPixels,
            weapon.ShotsPerVolley,
            weapon.RawFireDelay,
            weapon.RawReloadTime,
            chassis.SizeClass,
            hasTurret: true,
            chassis.ExcludedFromStatistics,
            chassis.IsShootThrough,
            weapon.WeaponId is int weaponId ? [weaponId] : []);
}
