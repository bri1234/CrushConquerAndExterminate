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

namespace GameCoreLib.Combat;

/// <summary>
/// Provides the rank-dependent and upgrade-dependent combat bonuses.
/// </summary>
public static class VeterancyTables
{
    /// <summary>The highest reachable veteran rank.</summary>
    public const int MaximumRank = 2;

    /// <summary>The highest reachable faction weapons-upgrade level.</summary>
    public const int MaximumArmorUpgradeLevel = 5;

    /// <summary>The largest total damage reduction, at which no damage gets through.</summary>
    public const int MaximumArmorPercent = 100;

    /// <summary>The denominator of the damage and armour fractions.</summary>
    public const int FractionScale = 256;

    /// <summary>Extra damage in fractions of 256 per veteran rank.</summary>
    private static readonly int[] DamageBonusByRank = [0, 51, 102];

    /// <summary>Extra hit threshold per veteran rank, in fractions of 256.</summary>
    private static readonly int[] AccuracyBonusByRank = [0, 10, 20];

    /// <summary>Fire and reload delay reductions by rank, in percent.</summary>
    private static readonly int[] DelayReductionPercentByRank = [0, 15, 30];

    /// <summary>Fixed-point reductions applied before game-speed scaling.</summary>
    private static readonly int[] DelayReductionByRank = [0, 38, 76];

    /// <summary>Converts a raw delay, applying veterancy before integer game-speed scaling.</summary>
    public static int GetOriginalDelayTicks(int rawDelay, int rank)
    {
        return Math.Max(1, checked((int)(((long)GetOriginalDelaySteps(rawDelay, rank) * GameRules.TicksPerSecond + 15) / 30)));
    }

    /// <summary>Applies both integer truncations and returns unrounded 30-Hz steps.</summary>
    internal static int GetOriginalDelaySteps(int rawDelay, int rank)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rawDelay);
        long adjusted = rawDelay - ((long)rawDelay * DelayReductionByRank[ValidateRank(rank)] >> 8);
        return checked((int)(adjusted * 256 / 512 + 1));
    }

    /// <summary>
    /// Extra damage reduction in fractions of 256 per faction upgrade level.
    /// </summary>
    private static readonly int[] ArmorBonusByUpgradeLevel = [0, 15, 30, 46, 61, 76];

    /// <summary>Converts a non-negative fraction to the nearest whole percent.</summary>
    public static int ToPercent(int fraction) => checked((int)(((long)fraction * 100 + 128) / FractionScale));

    /// <summary>Gets the veteran damage bonus in fractions of 256.</summary>
    public static int GetDamageBonus(int rank) => DamageBonusByRank[ValidateRank(rank)];

    /// <summary>Gets the veteran hit-threshold bonus.</summary>
    public static int GetAccuracyBonus(int rank) => AccuracyBonusByRank[ValidateRank(rank)];

    /// <summary>
    /// Gets the extra damage a veteran of one rank deals, in percent.
    /// </summary>
    /// <param name="rank">The veteran rank from zero through <see cref="MaximumRank"/>.</param>
    /// <returns>The non-negative bonus in percent.</returns>
    public static int GetDamageBonusPercent(int rank) =>
        ToPercent(GetDamageBonus(rank));

    /// <summary>
    /// Gets the extra hit chance a veteran of one rank has, in percentage points.
    /// </summary>
    /// <param name="rank">The veteran rank from zero through <see cref="MaximumRank"/>.</param>
    /// <returns>The non-negative bonus in percentage points.</returns>
    public static int GetAccuracyBonusPercent(int rank) =>
        ToPercent(GetAccuracyBonus(rank));

    /// <summary>
    /// Gets how much shorter the fire and reload delays of one rank are, in percent.
    /// </summary>
    /// <param name="rank">The veteran rank from zero through <see cref="MaximumRank"/>.</param>
    /// <returns>The non-negative reduction in percent.</returns>
    public static int GetDelayReductionPercent(int rank) =>
        DelayReductionPercentByRank[ValidateRank(rank)];

    /// <summary>
    /// Gets the extra damage reduction of one faction upgrade level, in percentage points.
    /// </summary>
    /// <param name="upgradeLevel">
    /// The level from zero through <see cref="MaximumArmorUpgradeLevel"/>.
    /// </param>
    /// <returns>The non-negative bonus in percentage points.</returns>
    public static int GetArmorBonusPercent(int upgradeLevel)
        => ToPercent(GetArmorBonus(upgradeLevel));

    /// <summary>Gets the default armour-upgrade bonus in fractions of 256.</summary>
    public static int GetArmorBonus(int upgradeLevel)
    {
        if ((uint)upgradeLevel > MaximumArmorUpgradeLevel)
        {
            throw new ArgumentOutOfRangeException(nameof(upgradeLevel));
        }

        return ArmorBonusByUpgradeLevel[upgradeLevel];
    }

    /// <summary>
    /// Estimates a veteran delay from already converted ticks for existing AI callers.
    /// </summary>
    /// <param name="delayTicks">The positive base delay in simulation ticks.</param>
    /// <param name="rank">The veteran rank of the firing entity.</param>
    /// <returns>The shortened delay, never below one tick.</returns>
    /// <remarks>Not used by combat. Exact timing requires <see cref="GetOriginalDelayTicks"/>.</remarks>
    public static int GetDelayTicks(int delayTicks, int rank)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(delayTicks);
        return Math.Max(1, delayTicks - (delayTicks * GetDelayReductionPercent(rank) / 100));
    }

    /// <summary>
    /// Validates a veteran rank and returns it.
    /// </summary>
    /// <param name="rank">The rank to validate.</param>
    /// <returns>The validated rank.</returns>
    private static int ValidateRank(int rank)
    {
        if ((uint)rank > MaximumRank)
        {
            throw new ArgumentOutOfRangeException(nameof(rank));
        }

        return rank;
    }
}
