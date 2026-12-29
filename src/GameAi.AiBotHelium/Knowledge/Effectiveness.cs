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

using System.Collections.Concurrent;
using GameCoreLib.Ai;
using GameCoreLib.Combat;
using GameCoreLib.Enums;
using GameCoreLib.Production.Prototypes;

namespace GameAi.AiBotHelium.Knowledge;

/// <summary>Stores a combatant's damage rate against each target class.</summary>
internal sealed class Effectiveness
{
    /// <summary>The number of target classes, one per <see cref="DamageClass"/> value.</summary>
    public const int ClassCount = 5;

    /// <summary>Aircraft firing cycle in combat steps.</summary>
    private const int AircraftCycleSteps = 30;

    /// <summary>Accuracy factor for a mounted weapon in units of 1/256.</summary>
    private const int ModularWeaponAccuracy = 256;

    /// <summary>The neutral vector of everything that does not fight; declared first for the static initialisation.</summary>
    private static readonly Effectiveness UnarmedVector = new(1, 1, 1, 1, 1);

    /// <summary>The vectors of all catalog definitions per combat balance, calculated once per balance.</summary>
    private static readonly ConcurrentDictionary<CombatBalance, IReadOnlyDictionary<int, Effectiveness>>
        DefinitionVectors = new();

    /// <summary>The vectors of modular vehicles by balance, chassis and mounted weapon, calculated on first use.</summary>
    private static readonly ConcurrentDictionary<
        (CombatBalance Balance, int DefinitionId, int WeaponIndex), Effectiveness> PrototypeVectors = new();

    private readonly int[] _values;

    /// <summary>Creates one vector.</summary>
    /// <param name="infantry">The non-negative value against infantry.</param>
    /// <param name="vehicle">The non-negative value against vehicles.</param>
    /// <param name="beast">The non-negative value against beasts.</param>
    /// <param name="building">The non-negative value against buildings.</param>
    /// <param name="aircraft">The non-negative value against aircraft.</param>
    public Effectiveness(int infantry, int vehicle, int beast, int building, int aircraft)
        : this([infantry, vehicle, beast, building, aircraft])
    {
    }

    /// <summary>Creates one vector from its values in class order.</summary>
    /// <param name="values">The five non-negative values, owned by the new instance.</param>
    private Effectiveness(int[] values)
    {
        foreach (int value in values)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value, nameof(values));
        }

        _values = values;
        Sum = values.Sum();
    }

    /// <summary>Gets the neutral vector of objects that do not fight.</summary>
    public static Effectiveness Unarmed => UnarmedVector;

    /// <summary>Gets the sum of all five values.</summary>
    public int Sum
    {
        get;
    }

    /// <summary>Gets the value against one target class.</summary>
    /// <param name="targetClass">The class being attacked.</param>
    /// <returns>The damage rate against that class.</returns>
    public int this[DamageClass targetClass] => _values[(int)targetClass];

    /// <summary>Gets the vector of one catalog definition under the balance of the current decision.</summary>
    /// <param name="definitionId">The entity-definition identifier.</param>
    /// <returns>The vector, or <see cref="Unarmed"/> for an unknown definition.</returns>
    public static Effectiveness ForDefinition(int definitionId) =>
        DefinitionVectors
            .GetOrAdd(
                AiCombatBalance.Current,
                static balance => CombatDefinitionCatalog.All.ToDictionary(
                    definition => definition.DefinitionId,
                    definition => CreateForDefinition(balance, definition)))
            .GetValueOrDefault(definitionId, UnarmedVector);

    /// <summary>Gets the vector of one observed mobile unit.</summary>
    /// <param name="unit">The observed unit.</param>
    /// <returns>The vector of its definition, or of its mounted weapon for a modular vehicle.</returns>
    public static Effectiveness ForUnit(AiMobileObservation unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        return ForUnit(unit.DefinitionId, unit.PrototypeConfigurationWord);
    }

    /// <summary>Gets the vector of one unit definition and prototype configuration.</summary>
    /// <param name="definitionId">The unit-definition identifier.</param>
    /// <param name="prototypeConfigurationWord">The configuration word of a modular vehicle, or zero.</param>
    /// <returns>The vector of the definition, or of the mounted weapon for a modular vehicle.</returns>
    public static Effectiveness ForUnit(int definitionId, int prototypeConfigurationWord)
    {
        if (prototypeConfigurationWord != 0 &&
            PrototypeRuntimeResolver.TryResolve(
                definitionId,
                prototypeConfigurationWord,
                out _,
                out PrototypeWeaponDefinition? weapon))
        {
            return PrototypeVectors.GetOrAdd(
                (AiCombatBalance.Current, definitionId, weapon.WeaponIndex),
                static (key, mounted) => CreateForPrototype(key.Balance, key.DefinitionId, mounted),
                weapon);
        }

        return ForDefinition(definitionId);
    }

    /// <summary>Gets the vector of one observed structure.</summary>
    /// <param name="structure">The observed structure.</param>
    /// <returns>The vector of its definition, or <see cref="Unarmed"/> while it is not operational.</returns>
    public static Effectiveness ForStructure(AiStructureObservation structure)
    {
        ArgumentNullException.ThrowIfNull(structure);
        return structure.State == StructureState.Operational
            ? ForDefinition(structure.DefinitionId)
            : UnarmedVector;
    }

    /// <summary>Calculates the vector of one catalog definition.</summary>
    /// <param name="balance">The armour and damage values of the match.</param>
    /// <param name="definition">The combat values of the definition.</param>
    /// <returns>The calculated vector.</returns>
    private static Effectiveness CreateForDefinition(CombatBalance balance, CombatDefinition definition)
    {
        WeaponDefinition[] weapons = CombatDefinitionCatalog.GetWeapons(definition).ToArray();
        if (!IsCombatant(definition.DefinitionId, weapons))
        {
            return UnarmedVector;
        }

        FiringAnimation? animation = MuzzleCatalog.GetFiringAnimation(definition.DefinitionId, 0);
        int durationSteps = animation is FiringAnimation firing ? GetDurationSteps(firing) : 1;
        int cycleSteps = DefinitionTraits.IsAircraft(definition.DefinitionId)
            ? AircraftCycleSteps
            : GetCycleSteps(durationSteps, definition.RawFireDelay, definition.RawReloadTime, definition.ShotsPerVolley);
        int channelCount = definition.HasTurret ? weapons.Length : 1;

        var values = new int[ClassCount];
        for (int index = 0; index < ClassCount; index++)
        {
            var targetClass = (DamageClass)index;
            int damage = animation is null
                ? GetDamage(balance, weapons[0], targetClass)
                : SumAnimationDamage(balance, definition.DefinitionId, weapons, channelCount, targetClass);
            values[index] = Rate(definition.MaximumRangeInPixels, definition.Accuracy, damage, cycleSteps);
        }

        return new Effectiveness(values);
    }

    /// <summary>Calculates a modular vehicle's effectiveness from its mounted weapon.</summary>
    /// <param name="balance">The armour and damage values of the match.</param>
    /// <param name="definitionId">The chassis definition.</param>
    /// <param name="weapon">The mounted upper assembly.</param>
    /// <returns>The calculated vector, or <see cref="Unarmed"/> for an assembly without a weapon.</returns>
    private static Effectiveness CreateForPrototype(
        CombatBalance balance,
        int definitionId,
        PrototypeWeaponDefinition weapon)
    {
        if (weapon.WeaponId is not int weaponId ||
            MuzzleCatalog.GetPrototypeFiringAnimation(definitionId, weapon.WeaponIndex) is not FiringAnimation animation)
        {
            return UnarmedVector;
        }

        WeaponDefinition mounted = WeaponCatalog.Get(weaponId);
        int cycleSteps = GetCycleSteps(
            GetDurationSteps(animation),
            weapon.RawFireDelay,
            weapon.RawReloadTime,
            weapon.ShotsPerVolley);

        var values = new int[ClassCount];
        for (int index = 0; index < ClassCount; index++)
        {
            int damage = animation.ShotCount * GetDamage(balance, mounted, (DamageClass)index);
            values[index] = Rate(weapon.MaximumRangeInPixels, ModularWeaponAccuracy, damage, cycleSteps);
        }

        return new Effectiveness(values);
    }

    /// <summary>Determines whether weapons contribute to the rating of a definition.</summary>
    /// <param name="definitionId">The entity-definition identifier.</param>
    /// <param name="weapons">The weapons of its attack channels.</param>
    /// <returns>Whether the definition is armed, is no fence and does not attack by blowing itself up.</returns>
    private static bool IsCombatant(int definitionId, WeaponDefinition[] weapons) =>
        weapons.Length > 0 &&
        weapons[0].Kind != ProjectileKind.SelfDestruct &&
        !DefinitionTraits.IsFence(definitionId);

    /// <summary>Gets the damage one shot of a weapon deals to a class, or zero when it cannot hit that class.</summary>
    /// <param name="balance">The armour and damage values of the match.</param>
    /// <param name="weapon">The firing weapon.</param>
    /// <param name="targetClass">The class being attacked.</param>
    /// <returns>The base damage that counts for the rating.</returns>
    private static int GetDamage(CombatBalance balance, WeaponDefinition weapon, DamageClass targetClass)
    {
        bool canHit = targetClass == DamageClass.Aircraft
            ? weapon.Flags.HasFlag(WeaponFlags.CanTargetAir)
            : !weapon.Flags.HasFlag(WeaponFlags.AirTargetsOnly);
        return canHit ? balance.GetBaseDamage(weapon.WeaponId, targetClass) : 0;
    }

    /// <summary>Sums the damage of every shot one firing animation launches from the rated channels.</summary>
    /// <param name="balance">The armour and damage values of the match.</param>
    /// <param name="definitionId">The entity-definition identifier.</param>
    /// <param name="weapons">The weapons of all attack channels.</param>
    /// <param name="channelCount">The number of leading channels that count.</param>
    /// <param name="targetClass">The class being attacked.</param>
    /// <returns>The damage of one animation.</returns>
    private static int SumAnimationDamage(
        CombatBalance balance,
        int definitionId,
        WeaponDefinition[] weapons,
        int channelCount,
        DamageClass targetClass)
    {
        int damage = 0;
        for (int channel = 0; channel < channelCount; channel++)
        {
            if (MuzzleCatalog.GetFiringAnimation(definitionId, channel) is FiringAnimation animation)
            {
                damage += animation.ShotCount * GetDamage(balance, weapons[channel], targetClass);
            }
        }

        return damage;
    }

    /// <summary>Gets the length of one firing animation in combat steps.</summary>
    /// <param name="animation">The firing animation.</param>
    /// <returns>Roughly <c>frames · 2^31 / step</c>, calculated as <c>frames · 6000 / ((step &gt;&gt; 8) · 375 &gt;&gt; 19)</c>.</returns>
    private static int GetDurationSteps(FiringAnimation animation)
    {
        long divisor = Math.Max(1L, (((long)animation.FrameStep >> 8) * 375) >> 19);
        return (int)(animation.FrameCount * 6000L / divisor);
    }

    /// <summary>Gets the average duration of a volley shot in combat steps.</summary>
    /// <param name="durationSteps">The length of one firing animation.</param>
    /// <param name="fireDelay">The raw delay between the animations of a volley.</param>
    /// <param name="reloadTime">The raw pause after a volley.</param>
    /// <param name="shotsPerVolley">The number of animations in one volley.</param>
    /// <returns>The firing cycle.</returns>
    private static int GetCycleSteps(int durationSteps, int fireDelay, int reloadTime, int shotsPerVolley) =>
        (((durationSteps + fireDelay) * shotsPerVolley) + durationSteps + reloadTime) / (shotsPerVolley + 1);

    /// <summary>Weights the damage of one animation with range and accuracy and divides it by the cycle.</summary>
    /// <param name="rangeInPixels">The maximum weapon range.</param>
    /// <param name="accuracy">The hit threshold out of 256.</param>
    /// <param name="damage">The damage of one firing animation.</param>
    /// <param name="cycleSteps">Duration of the firing cycle in combat steps.</param>
    /// <returns>The damage rate, at least one.</returns>
    private static int Rate(int rangeInPixels, int accuracy, int damage, int cycleSteps)
    {
        long rate = (long)rangeInPixels * accuracy * damage / ((long)Math.Max(1, cycleSteps) << 9);
        return (int)Math.Clamp(rate, 1, int.MaxValue);
    }
}
