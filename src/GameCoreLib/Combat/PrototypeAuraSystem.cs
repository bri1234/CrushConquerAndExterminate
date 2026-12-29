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
using GameCoreLib.Production.Prototypes;

namespace GameCoreLib.Combat;

/// <summary>
/// Rebuilds the temporary effects the modular assemblies and support modules radiate.
/// </summary>
public sealed class PrototypeAuraSystem
{
    /// <summary>The radius of every aura assembly, in pixels.</summary>
    public const int AuraRadiusInPixels = 128;

    /// <summary>The damage reduction the armour module adds, in 256ths.</summary>
    public const int ArmorModuleBonus = 38;

    /// <summary>The damage bonus the berserker assembly adds per aura, in 256ths.</summary>
    public const int BerserkerBonus = 64;

    /// <summary>The largest damage bonus the berserker assembly builds up to, in 256ths.</summary>
    public const int BerserkerBonusLimit = 128;

    /// <summary>The damage reduction the shield assembly adds per aura, in 256ths.</summary>
    public const int ShieldBonus = 51;

    /// <summary>The largest damage reduction the shield assembly builds up to, in 256ths.</summary>
    public const int ShieldBonusLimit = 102;

    /// <summary>The largest number of entities one aura reaches.</summary>
    private const int MaximumTargetsPerAura = 400;

    private readonly GameMap _map;
    private readonly List<(MobileEntity Carrier, PrototypeConfiguration Configuration)> _carriers = [];
    private CombatTickIndex? _index;

    /// <summary>
    /// Creates an aura pass for one map.
    /// </summary>
    /// <param name="map">The map whose entities carry and receive the effects.</param>
    public PrototypeAuraSystem(GameMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        _map = map;
    }

    /// <summary>
    /// Clears and rebuilds the temporary effects of one simulation tick.
    /// </summary>
    public void AdvanceTick()
    {
        _carriers.Clear();
        foreach (GameEntity entity in _map.Entities)
        {
            if (entity is not DamageableEntity { IsDestroyed: false } living)
            {
                continue;
            }

            living.TemporaryAttackBonus = 0;
            living.TemporaryArmorBonus = 0;
            living.IsHiddenFromEnemyMinimap = false;
            if (living is MobileEntity carrier &&
                SupportModules.TryGetConfiguration(carrier, out PrototypeConfiguration configuration))
            {
                _carriers.Add((carrier, configuration));
            }
        }

        // The armour module adds without a limit and the shield up to one, so the order of the
        // carriers changes the result. Only the few carriers need it, not every entity on the map.
        _carriers.Sort((left, right) => left.Carrier.Id.CompareTo(right.Carrier.Id));
        foreach ((MobileEntity carrier, PrototypeConfiguration configuration) in _carriers)
        {
            ApplyCarrier(carrier, configuration);
        }
    }

    /// <summary>
    /// Applies the effects of one modular vehicle.
    /// </summary>
    /// <param name="carrier">The modular vehicle radiating the effects.</param>
    /// <param name="configuration">The design the vehicle was built from.</param>
    private void ApplyCarrier(MobileEntity carrier, PrototypeConfiguration configuration)
    {
        if (configuration.HasSupportModule(PrototypeSupportModules.Armor))
        {
            carrier.TemporaryArmorBonus += ArmorModuleBonus;
        }

        if (configuration.HasSupportModule(PrototypeSupportModules.Stealth))
        {
            carrier.IsHiddenFromEnemyMinimap = true;
        }

        if (!PrototypeWeaponCatalog.TryGet(
                configuration.WeaponIndex,
                out PrototypeWeaponDefinition? weapon))
        {
            return;
        }

        switch (weapon.Role)
        {
            case PrototypeWeaponRole.Jammer:
                foreach (DamageableEntity target in EnumerateAuraTargets(carrier))
                {
                    target.IsHiddenFromEnemyMinimap = true;
                }

                break;

            case PrototypeWeaponRole.Berserker:
                foreach (DamageableEntity target in EnumerateAuraTargets(carrier))
                {
                    target.TemporaryAttackBonus = Math.Min(
                        BerserkerBonusLimit,
                        target.TemporaryAttackBonus + BerserkerBonus);
                }

                break;

            case PrototypeWeaponRole.Shield:
                foreach (DamageableEntity target in EnumerateAuraTargets(carrier))
                {
                    target.TemporaryArmorBonus = Math.Min(
                        ShieldBonusLimit,
                        target.TemporaryArmorBonus + ShieldBonus);
                }

                break;
        }
    }

    /// <summary>
    /// Gets every living entity one aura reaches, in a reproducible order.
    /// </summary>
    /// <param name="carrier">The vehicle at the centre of the aura.</param>
    /// <returns>The affected entities ordered by identifier.</returns>
    /// <remarks>
    /// The distance test is the one area damage uses: the target's own extent shortens the
    /// offset, so a large vehicle is reached as soon as its edge lies inside the radius.
    /// </remarks>
    private IEnumerable<DamageableEntity> EnumerateAuraTargets(MobileEntity carrier)
    {
        _index ??= new CombatTickIndex(_map);
        int tileRadius = (AuraRadiusInPixels + MapTile.WidthInPixels - 1) / MapTile.WidthInPixels + 2;
        return _index
            .EnumerateDamageable(CombatGeometry.ToTile(carrier.Position), tileRadius)
            .Distinct()
            .OrderBy(entity => entity.Id)
            .Where(entity =>
                !entity.IsDestroyed &&
                AttackEvaluator.IsAttackable(entity, out CombatDefinition definition) &&
                SplashDamage.IsWithinRadius(
                    carrier.Position,
                    entity.Position,
                    AuraRadiusInPixels,
                    definition.SizeClass))
            .Take(MaximumTargetsPerAura);
    }
}
