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

using GameCoreLib.Combat;

namespace GameAi.AiBotHelium.Knowledge;

/// <summary>Compares forces by damage class for attacks, retreats and squad formation.</summary>
internal static class ForceComparison
{
    /// <summary>The enemy weight the air group compares with instead of the match weight.</summary>
    public const int AirGroupEnemyWeightPercent = 80;

    /// <summary>Threshold for switching to division before multiplication to limit intermediate values.</summary>
    private const int LargestDirectlyScaledValue = 100000;

    /// <summary>Compares own forces with hostile forces.</summary>
    /// <param name="own">The own profile.</param>
    /// <param name="hostile">The hostile profile.</param>
    /// <param name="enemyWeightPercent">The share of the hostile damage that counts.</param>
    /// <returns>A balance from −100 to 100 that is positive when the own side is stronger.</returns>
    /// <remarks>
    /// Count damage only against target classes present in the opposing force.
    /// </remarks>
    public static int Compare(CombatProfile own, CombatProfile hostile, int enemyWeightPercent)
    {
        ArgumentNullException.ThrowIfNull(own);
        ArgumentNullException.ThrowIfNull(hostile);
        ArgumentOutOfRangeException.ThrowIfNegative(enemyWeightPercent);

        if (hostile.HitPointSum == 0)
        {
            return own.HitPointSum >= 1 ? 100 : -100;
        }

        long ownStrength = 0;
        long hostileStrength = 0;
        for (int index = 0; index < Effectiveness.ClassCount; index++)
        {
            var targetClass = (DamageClass)index;
            if (hostile.GetHitPoints(targetClass) != 0)
            {
                ownStrength += own.GetDamage(targetClass);
            }

            if (own.GetHitPoints(targetClass) != 0)
            {
                hostileStrength += ScaleByWeight(hostile.GetDamage(targetClass), enemyWeightPercent);
            }
        }

        return (int)((ownStrength - hostileStrength) * 100 / (ownStrength + hostileStrength + 1));
    }

    /// <summary>Gets the enemy weight of a match: 80 % less 10 % per ally, limited to 0 to 100 %.</summary>
    /// <param name="allyCount">The number of allied players.</param>
    /// <returns>The share of hostile damage that counts in a comparison.</returns>
    public static int GetEnemyWeightPercent(int allyCount) => Math.Clamp(80 - (10 * allyCount), 0, 100);

    /// <summary>Scales one hostile value by the enemy weight.</summary>
    /// <param name="value">The hostile damage against one class.</param>
    /// <param name="enemyWeightPercent">The share that counts.</param>
    /// <returns>The scaled value.</returns>
    private static long ScaleByWeight(int value, int enemyWeightPercent) =>
        value <= LargestDirectlyScaledValue
            ? (long)value * enemyWeightPercent / 100
            : (long)(value / 100) * enemyWeightPercent;
}
