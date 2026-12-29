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

using GameCoreLib.Ai;
using GameCoreLib.Combat;

namespace GameAi.AiBotHelium.Knowledge;

/// <summary>Aggregates effectiveness and hit points by target class.</summary>
internal sealed class CombatProfile
{
    private readonly int[] _damage = new int[Effectiveness.ClassCount];
    private readonly int[] _hitPoints = new int[Effectiveness.ClassCount];

    /// <summary>Gets the damage against all classes together.</summary>
    public int DamageSum
    {
        get;
        private set;
    }

    /// <summary>Gets the hit points per hundred of all own classes together.</summary>
    public int HitPointSum
    {
        get;
        private set;
    }

    /// <summary>Gets the summed effectiveness against one target class.</summary>
    /// <param name="targetClass">The class being attacked.</param>
    /// <returns>The damage against that class.</returns>
    public int GetDamage(DamageClass targetClass) => _damage[(int)targetClass];

    /// <summary>Gets the summed hit points per hundred of the objects of one class.</summary>
    /// <param name="ownClass">The class the objects belong to.</param>
    /// <returns>The hit points of that class.</returns>
    public int GetHitPoints(DamageClass ownClass) => _hitPoints[(int)ownClass];

    /// <summary>Adds one object.</summary>
    /// <param name="effectiveness">The effectiveness of the object.</param>
    /// <param name="ownClass">The target class the object belongs to.</param>
    /// <param name="maximumHitPoints">The maximum hit points of the object.</param>
    public void Add(Effectiveness effectiveness, DamageClass ownClass, int maximumHitPoints)
    {
        ArgumentNullException.ThrowIfNull(effectiveness);

        for (int index = 0; index < Effectiveness.ClassCount; index++)
        {
            _damage[index] += effectiveness[(DamageClass)index];
        }

        DamageSum += effectiveness.Sum;

        int hitPoints = maximumHitPoints / 100;
        _hitPoints[(int)ownClass] += hitPoints;
        HitPointSum += hitPoints;
    }

    /// <summary>Adds one observed mobile unit.</summary>
    /// <param name="unit">The observed unit.</param>
    public void AddUnit(AiMobileObservation unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        Add(Effectiveness.ForUnit(unit), DefinitionTraits.GetTargetClass(unit.DefinitionId, DamageClass.Vehicle), unit.MaximumHitPoints);
    }

    /// <summary>Adds one observed structure.</summary>
    /// <param name="structure">The observed structure.</param>
    public void AddStructure(AiStructureObservation structure)
    {
        ArgumentNullException.ThrowIfNull(structure);
        Add(
            Effectiveness.ForStructure(structure),
            DefinitionTraits.GetTargetClass(structure.DefinitionId, DamageClass.Building),
            structure.MaximumHitPoints);
    }

    /// <summary>Adds all values of another profile.</summary>
    /// <param name="other">The profile to add.</param>
    public void Add(CombatProfile other)
    {
        ArgumentNullException.ThrowIfNull(other);

        for (int index = 0; index < Effectiveness.ClassCount; index++)
        {
            _damage[index] += other._damage[index];
            _hitPoints[index] += other._hitPoints[index];
        }

        DamageSum += other.DamageSum;
        HitPointSum += other.HitPointSum;
    }

    /// <summary>Creates a copy whose damage and hit points are each scaled to the range 1 to 257.</summary>
    /// <returns>The normalised profile.</returns>
    public CombatProfile CreateNormalized()
    {
        var normalized = new CombatProfile();
        int maximumDamage = _damage.Max();
        int maximumHitPoints = _hitPoints.Max() + 1;
        for (int index = 0; index < Effectiveness.ClassCount; index++)
        {
            normalized._damage[index] = maximumDamage > 0 ? (int)(_damage[index] * 256L / maximumDamage) + 1 : 0;
            normalized._hitPoints[index] = (int)((_hitPoints[index] + 1) * 256L / maximumHitPoints) + 1;
        }

        normalized.DamageSum = normalized._damage.Sum();
        normalized.HitPointSum = normalized._hitPoints.Sum();
        return normalized;
    }
}
