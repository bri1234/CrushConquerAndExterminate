/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using System.Collections.Concurrent;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Combat;
using GameCoreLib.Enums;

namespace GameAi.AiBotArgon.Perception;

/// <summary>Estimates fighting strength and weapon damage from combat definitions.</summary>
/// <remarks>
/// The strength of one fighter is the square root of its hit points times its damage rate against vehicles. By
/// Lanchester's square law, the fighting value of a group is the square of the sum of these strengths, so two groups
/// compare by their sums and the strengths can simply be added. A sortie compares its squad with the enemies around it
/// by <see cref="CombatForce"/> instead, which rates every weapon by the engine's firing cycle against the class and
/// armor of its targets.
/// </remarks>
internal static class CombatPower
{
    /// <summary>The length of continuous fire over which a damage rate is measured.</summary>
    private const int RateIntervalTicks = 10 * GameRules.TicksPerSecond;

    /// <summary>The best damage of every combat definition by target class and air, computed once.</summary>
    /// <remarks>
    /// The camp defense rates every pair of defender and target in every decision, while the weapons of a combat
    /// definition never change. The definitions are the catalogs' own, so they are kept by reference. The balance of
    /// the match is part of the key, because it decides the damage.
    /// </remarks>
    private static readonly ConcurrentDictionary<
        (CombatBalance Balance, CombatDefinition Combat, DamageClass TargetClass, bool IsAirborne), int>
        BestDamages = new();

    /// <summary>The damage rates of every combat definition by target class and air, computed once.</summary>
    private static readonly ConcurrentDictionary<
        (CombatBalance Balance, CombatDefinition Combat, DamageClass TargetClass, bool IsAirborne),
        (int Total, int Area, int AreaRadius)> DamageRates = new();

    /// <summary>Estimates the strength of an observed unit against ground or air targets.</summary>
    /// <param name="unit">The observed unit.</param>
    /// <param name="againstAir">Whether the strength against aircraft is requested.</param>
    /// <returns>The strength, or zero when the unit cannot damage such targets.</returns>
    internal static int Of(AiMobileObservation unit, bool againstAir) =>
        CombatLoadoutResolver.TryResolve(unit.DefinitionId, unit.PrototypeConfigurationWord,
            out CombatDefinition? combat)
            ? Of(combat, unit.HitPoints, againstAir) : 0;

    /// <summary>Estimates the strength of an observed structure against ground or air targets.</summary>
    /// <param name="structure">The observed structure.</param>
    /// <param name="againstAir">Whether the strength against aircraft is requested.</param>
    /// <returns>The strength, or zero when the structure cannot damage such targets.</returns>
    internal static int Of(AiStructureObservation structure, bool againstAir) =>
        structure.State == StructureState.Operational &&
        CombatDefinitionCatalog.TryGet(structure.DefinitionId, out CombatDefinition? combat)
            ? Of(combat, structure.HitPoints, againstAir) : 0;

    /// <summary>Estimates the strength of a remembered unit with the hit points it had when last seen.</summary>
    /// <param name="unit">The remembered unit.</param>
    /// <param name="againstAir">Whether the strength against aircraft is requested.</param>
    /// <returns>The strength, or zero when the unit cannot damage such targets.</returns>
    internal static int Of(RememberedUnit unit, bool againstAir) =>
        CombatLoadoutResolver.TryResolve(unit.DefinitionId, unit.PrototypeConfigurationWord,
            out CombatDefinition? combat)
            ? Of(combat, unit.HitPoints, againstAir) : 0;

    /// <summary>Estimates the strength of a remembered structure with the hit points it had when last seen.</summary>
    /// <param name="structure">The remembered structure.</param>
    /// <param name="againstAir">Whether the strength against aircraft is requested.</param>
    /// <returns>The strength, or zero when the structure cannot damage such targets.</returns>
    internal static int Of(RememberedStructure structure, bool againstAir) =>
        structure.Armament is { } combat ? Of(combat, structure.HitPoints, againstAir) : 0;

    /// <summary>Estimates the strength of a combat definition with the given hit points.</summary>
    /// <param name="combat">The combat values of the fighter.</param>
    /// <param name="hitPoints">The fighter's current or maximum hit points.</param>
    /// <param name="againstAir">Whether the strength against aircraft is requested.</param>
    /// <returns>The strength, or zero when the fighter cannot damage such targets.</returns>
    internal static int Of(CombatDefinition combat, int hitPoints, bool againstAir)
    {
        int rate = DamageRate(combat, againstAir ? DamageClass.Aircraft : DamageClass.Vehicle, againstAir);
        return rate == 0 ? 0 : Math.Max(1, (int)Math.Sqrt((long)Math.Max(1, hitPoints) * rate));
    }

    /// <summary>Estimates the damage of the best weapon during ten seconds of continuous fire, by reload and fire delay.</summary>
    /// <param name="combat">The combat values of the attacker.</param>
    /// <param name="targetClass">The damage class of the target.</param>
    /// <param name="isAirborneTarget">Whether the target is flying.</param>
    /// <returns>The damage, or zero when no weapon can engage the target.</returns>
    /// <remarks>
    /// The rate leaves out the firing animations, so it is off by a factor of 0.13 (Sentry Gun) to 3.7 (Flamer)
    /// against the engine (<see cref="FiringRate"/>). The camp defense, the unit choice and the attack decision were
    /// calibrated with it from A6 to B7 and keep it: with the rate of the firing cycle in all of them, B8's camps lost
    /// three of 24 runs against Helium before their first attack, which B7 played to the timeout.
    /// </remarks>
    internal static int DamageRate(CombatDefinition combat, DamageClass targetClass, bool isAirborneTarget)
    {
        if (!combat.IsArmed || !combat.HasUsableRange)
        {
            return 0;
        }

        int shots = Math.Max(1, combat.ShotsPerVolley);
        int cycleTicks = Math.Max(1, (shots - 1) * combat.FireDelayTicks + combat.ReloadTicks);
        return BestDamage(combat, targetClass, isAirborneTarget) * shots * RateIntervalTicks / cycleTicks;
    }

    /// <summary>Estimates the damage during ten seconds of continuous fire, as the engine fires.</summary>
    /// <param name="combat">The combat values of the attacker.</param>
    /// <param name="targetClass">The damage class of the target.</param>
    /// <param name="isAirborneTarget">Whether the target is flying.</param>
    /// <returns>The damage before the target's armor, or zero when no weapon can engage the target.</returns>
    /// <remarks>
    /// Every shot of a volley plays a firing animation, followed by the fire delay or, after the last shot, the reload
    /// (<see cref="CycleTicks"/>). An animation launches a projectile from every muzzle of its frames; a turret fires
    /// all its channels from one animation, any other definition its first channel. A shot that rolls for accuracy
    /// hits with the shooter's accuracy out of 256, and a weapon that destroys itself deals its damage once. Measured
    /// in B8 against the combat system, the rate is within 10 % for most definitions, the Machine Gunner within 20 %.
    /// </remarks>
    internal static int FiringRate(CombatDefinition combat, DamageClass targetClass, bool isAirborneTarget) =>
        Rates(combat, targetClass, isAirborneTarget).Total;

    /// <summary>Gets the part of <see cref="FiringRate"/> that area weapons deal, and their largest radius.</summary>
    /// <param name="combat">The combat values of the attacker.</param>
    /// <param name="targetClass">The damage class of the target.</param>
    /// <param name="isAirborneTarget">Whether the target is flying.</param>
    /// <returns>
    /// The damage per ten seconds of the weapons whose every impact damages an area, and the radius in pixels; an
    /// area weapon damages every target within it fully (<see cref="SplashDamage"/>).
    /// </returns>
    internal static (int Rate, int RadiusInPixels) AreaFiringRate(CombatDefinition combat, DamageClass targetClass,
        bool isAirborneTarget)
    {
        (_, int area, int radius) = Rates(combat, targetClass, isAirborneTarget);
        return (area, radius);
    }

    /// <summary>Gets the ticks of one volley: its firing animations, the fire delays between them and the reload.</summary>
    /// <param name="combat">The combat values of the attacker.</param>
    /// <returns>The positive length of a volley.</returns>
    internal static int CycleTicks(CombatDefinition combat)
    {
        int shots = Math.Max(1, combat.ShotsPerVolley);
        return Math.Max(1, shots * MuzzleCatalog.GetFiringDurationTicks(combat.DefinitionId, 0) +
            (shots - 1) * combat.FireDelayTicks + combat.ReloadTicks);
    }

    /// <summary>Gets the projectiles one volley launches: every firing animation from every muzzle of its channels.</summary>
    /// <param name="combat">The combat values of the attacker.</param>
    /// <returns>The positive number of projectiles per <see cref="CycleTicks"/>.</returns>
    internal static int ShotsPerCycle(CombatDefinition combat)
    {
        int channels = combat.HasTurret ? combat.WeaponIds.Count : 1;
        int projectiles = 0;
        for (int channel = 0; channel < channels; channel++)
        {
            projectiles += MuzzleCatalog.GetFiringAnimation(combat.DefinitionId, channel) is FiringAnimation animation
                ? Math.Max(1, animation.ShotCount) : 1;
        }

        return Math.Max(1, combat.ShotsPerVolley) * Math.Max(1, projectiles);
    }

    /// <summary>Gets the cached damage rates of a definition against a target.</summary>
    private static (int Total, int Area, int AreaRadius) Rates(CombatDefinition combat, DamageClass targetClass,
        bool isAirborneTarget) =>
        combat.IsArmed && combat.HasUsableRange
            ? DamageRates.GetOrAdd((AiCombatBalance.Current, combat, targetClass, isAirborneTarget),
                key => ComputeRates(key.Balance, key.Combat, key.TargetClass, key.IsAirborne))
            : default;

    /// <summary>Computes the damage during ten seconds of continuous fire, all of it and that of area weapons.</summary>
    private static (int Total, int Area, int AreaRadius) ComputeRates(CombatBalance balance, CombatDefinition combat,
        DamageClass targetClass, bool isAirborneTarget)
    {
        WeaponDefinition[] weapons = [.. combat.WeaponIds.Select(WeaponCatalog.Get)];
        int channels = combat.HasTurret ? weapons.Length : 1;
        long damage = 0;
        long area = 0;
        int radius = 0;
        for (int channel = 0; channel < channels; channel++)
        {
            WeaponDefinition weapon = weapons[channel];
            if (!CanEngage(weapon, isAirborneTarget))
            {
                continue;
            }

            int projectiles = MuzzleCatalog.GetFiringAnimation(combat.DefinitionId, channel) is FiringAnimation animation
                ? Math.Max(1, animation.ShotCount) : 1;
            int accuracy = weapon.RollsForAccuracy
                ? Math.Min(VeterancyTables.FractionScale - 1, combat.Accuracy) : VeterancyTables.FractionScale;
            long channelDamage = (long)balance.GetBaseDamage(weapon.WeaponId, targetClass) * projectiles * accuracy /
                VeterancyTables.FractionScale;
            damage += channelDamage;
            if (weapon.AlwaysDamagesArea)
            {
                area += channelDamage;
                radius = Math.Max(radius, weapon.SplashRadiusInPixels);
            }
        }

        if (weapons[0].Kind == ProjectileKind.SelfDestruct)
        {
            return ((int)damage, (int)area, radius);
        }

        int cycleTicks = CycleTicks(combat);
        int shots = Math.Max(1, combat.ShotsPerVolley);
        return ((int)(damage * shots * RateIntervalTicks / cycleTicks), (int)(area * shots * RateIntervalTicks / cycleTicks),
            radius);
    }

    /// <summary>Gets the damage of one shot of the best weapon against a target, before armor.</summary>
    /// <param name="combat">The combat values of the attacker.</param>
    /// <param name="targetClass">The damage class of the target.</param>
    /// <param name="isAirborneTarget">Whether the target is flying.</param>
    /// <returns>The damage, or zero when no weapon can engage the target.</returns>
    internal static int ShotDamage(CombatDefinition combat, DamageClass targetClass, bool isAirborneTarget) =>
        combat.IsArmed && combat.HasUsableRange ? BestDamage(combat, targetClass, isAirborneTarget) : 0;

    /// <summary>Gets whether a combat definition has a weapon that can damage aircraft.</summary>
    /// <param name="combat">The combat values to inspect.</param>
    /// <returns>True when an air-capable weapon deals damage to aircraft.</returns>
    internal static bool CanDamageAir(CombatDefinition combat) =>
        combat.HasUsableRange && BestDamage(combat, DamageClass.Aircraft, isAirborneTarget: true) > 0;

    /// <summary>Estimates direct weapon damage of an attacker against an observed unit.</summary>
    /// <param name="attacker">The own unit.</param>
    /// <param name="target">The enemy unit.</param>
    /// <returns>The base damage of the best weapon, or zero when no weapon applies.</returns>
    internal static int DamageAgainst(AiMobileObservation attacker, AiMobileObservation target) =>
        CombatLoadoutResolver.TryResolve(attacker.DefinitionId, attacker.PrototypeConfigurationWord,
            out CombatDefinition? attack) &&
        CombatLoadoutResolver.TryResolve(target.DefinitionId, target.PrototypeConfigurationWord,
            out CombatDefinition? defense)
            ? BestDamage(attack, defense.TargetClass, target.IsAirborne) : 0;

    /// <summary>Estimates direct weapon damage of an attacker against an observed structure.</summary>
    /// <param name="attacker">The own unit.</param>
    /// <param name="target">The enemy structure.</param>
    /// <returns>The base damage of the best weapon, or zero when no weapon applies.</returns>
    internal static int DamageAgainst(AiMobileObservation attacker, AiStructureObservation target)
    {
        if (!CombatLoadoutResolver.TryResolve(attacker.DefinitionId, attacker.PrototypeConfigurationWord,
                out CombatDefinition? attack))
        {
            return 0;
        }

        DamageClass targetClass = CombatDefinitionCatalog.TryGet(target.DefinitionId, out CombatDefinition? defense)
            ? defense.TargetClass : DamageClass.Building;
        return BestDamage(attack, targetClass, isAirborneTarget: false);
    }

    /// <summary>Gets the highest base damage of a weapon that can engage the target.</summary>
    private static int BestDamage(CombatDefinition combat, DamageClass targetClass, bool isAirborneTarget) =>
        BestDamages.GetOrAdd((AiCombatBalance.Current, combat, targetClass, isAirborneTarget),
            key => ComputeBestDamage(key.Balance, key.Combat, key.TargetClass, key.IsAirborne));

    /// <summary>Computes the highest base damage of a weapon that can engage the target.</summary>
    private static int ComputeBestDamage(CombatBalance balance, CombatDefinition combat, DamageClass targetClass,
        bool isAirborneTarget) =>
        combat.WeaponIds.Select(WeaponCatalog.Get)
            .Where(weapon => CanEngage(weapon, isAirborneTarget))
            .Select(weapon => balance.GetBaseDamage(weapon.WeaponId, targetClass))
            .DefaultIfEmpty()
            .Max();

    /// <summary>Gets whether a weapon can fire at a flying or a ground target.</summary>
    private static bool CanEngage(WeaponDefinition weapon, bool isAirborneTarget) =>
        isAirborneTarget
            ? weapon.Flags.HasFlag(WeaponFlags.CanTargetAir)
            : !weapon.Flags.HasFlag(WeaponFlags.AirTargetsOnly);
}
