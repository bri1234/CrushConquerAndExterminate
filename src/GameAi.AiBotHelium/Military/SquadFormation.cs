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

using GameAi.AiBotHelium.Knowledge;
using GameCoreLib.Combat;

namespace GameAi.AiBotHelium.Military;

/// <summary>Forms a new squad from members of another squad.</summary>
internal static class SquadFormation
{
    /// <summary>The number of members a squad of the balance mode has at least.</summary>
    public const int BalanceModeMinimumSize = 4;

    /// <summary>Forms a new squad from the members of a source squad.</summary>
    /// <param name="source">The squad the members come from, usually the reserve.</param>
    /// <param name="enemyForces">The enemy profile the squad is formed against.</param>
    /// <param name="movementMask">The movement bits a member must share.</param>
    /// <param name="percent">The share of the source to take, or 0 for the balance mode.</param>
    /// <param name="enemyWeightPercent">The share of the hostile damage that counts in the balance mode.</param>
    /// <param name="members">The values of every own unit of the decision.</param>
    /// <returns>The new squad, or null when no member fits.</returns>
    public static Squad? Form(Squad source, CombatProfile enemyForces, int movementMask, int percent, int enemyWeightPercent,
        IReadOnlyDictionary<Guid, SquadMember> members)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(enemyForces);
        ArgumentNullException.ThrowIfNull(members);

        if (source.Count == 0)
        {
            return null;
        }

        var squad = new Squad(keepsWhenEmpty: false);
        var forces = new CombatProfile();
        int size = Math.Max(1, percent * source.Count / 100);
        while (percent == 0 || squad.Count < size)
        {
            if (TakeBest(source, enemyForces, movementMask, members) is not SquadMember member)
            {
                break;
            }

            squad.Add(member.Id);
            member.AddTo(forces);
            if (percent == 0 && squad.Count >= BalanceModeMinimumSize &&
                ForceComparison.Compare(forces, enemyForces, enemyWeightPercent) >= 0)
            {
                break;
            }
        }

        if (squad.Count == 0)
        {
            return null;
        }

        squad.Forces = forces;
        return squad;
    }

    /// <summary>Removes the member best suited to counter the enemy profile.</summary>
    /// <param name="source">The squad the member comes from.</param>
    /// <param name="enemyForces">The enemy profile.</param>
    /// <param name="movementMask">The movement bits the member must share.</param>
    /// <param name="members">The values of every own unit of the decision.</param>
    /// <returns>The removed member, or null when none fits; on a tie the earlier member.</returns>
    public static SquadMember? TakeBest(Squad source, CombatProfile enemyForces, int movementMask,
        IReadOnlyDictionary<Guid, SquadMember> members)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(enemyForces);
        ArgumentNullException.ThrowIfNull(members);

        SquadMember? best = null;
        long bestValue = 0;
        foreach (Guid unitId in source.Members)
        {
            if (!members.TryGetValue(unitId, out SquadMember member) || (member.MovementMask & movementMask) == 0)
            {
                continue;
            }

            long value = GetCounterValue(member, enemyForces);
            if (best is null || value > bestValue)
            {
                best = member;
                bestValue = value;
            }
        }

        if (best is SquadMember taken)
        {
            source.Remove(taken.Id);
        }

        return best;
    }

    /// <summary>Rates how well a unit counters an enemy profile.</summary>
    /// <param name="member">The unit.</param>
    /// <param name="enemyForces">The enemy profile.</param>
    /// <returns>The counter value; larger is better.</returns>
    public static long GetCounterValue(SquadMember member, CombatProfile enemyForces)
    {
        ArgumentNullException.ThrowIfNull(enemyForces);

        Effectiveness ability = member.Effectiveness;
        long coverage = 0;
        for (int index = 0; index < Effectiveness.ClassCount; index++)
        {
            coverage += (long)ability[(DamageClass)index] * enemyForces.GetHitPoints((DamageClass)index);
        }

        long need = Math.Max(enemyForces.HitPointSum, 1);
        long threat = Math.Max(enemyForces.GetDamage(member.TargetClass), 1);
        return coverage / need * member.HitPoints / threat;
    }
}
