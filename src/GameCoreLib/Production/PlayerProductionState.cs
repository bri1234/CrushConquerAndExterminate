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

using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Production;

/// <summary>
/// Stores mutable economy and combat records for one player.
/// </summary>
public sealed class PlayerProductionState
{
    /// <summary>Gets the percentage applied to production prices and recycling refunds.</summary>
    public int ProductionCostPercent { get; }

    /// <summary>Gets the percentage of the base duration used for production.</summary>
    public int ProductionTimePercent { get; }

    /// <summary>Gets the owning player identifier.</summary>
    public int PlayerId
    {
        get;
    }

    /// <summary>Gets the player's production faction.</summary>
    public GameSpriteFaction Faction
    {
        get;
    }

    /// <summary>Gets the currently available resource units.</summary>
    public int Resources
    {
        get; private set;
    }

    /// <summary>Gets cumulative resource income, excluding starting funds and refunds.</summary>
    public long EarnedResources
    {
        get; private set;
    }

    /// <summary>Gets the maximum technology level allowed by the match.</summary>
    public int MaximumTechnologyLevel
    {
        get;
    }

    /// <summary>Gets how many enemy entities this player has destroyed.</summary>
    /// <remarks>
    /// The score table lives with the player rather than with the combat system because it
    /// outlives every entity involved and has to survive a snapshot like any other state.
    /// </remarks>
    public int Kills
    {
        get; private set;
    }

    /// <summary>Gets how many of this player's own entities were destroyed.</summary>
    public int Losses
    {
        get; private set;
    }

    /// <summary>Gets how many of this player's own entities it destroyed.</summary>
    public int FriendlyFireKills
    {
        get; private set;
    }

    /// <summary>Gets how many of this player's units were crushed under a vehicle.</summary>
    public int CrushedLosses
    {
        get; private set;
    }

    /// <summary>
    /// Records that this player destroyed one entity.
    /// </summary>
    /// <param name="isFriendlyFire">Whether the destroyed entity was this player's own.</param>
    internal void RecordKill(bool isFriendlyFire)
    {
        if (isFriendlyFire)
        {
            FriendlyFireKills = checked(FriendlyFireKills + 1);
            return;
        }

        Kills = checked(Kills + 1);
    }

    /// <summary>
    /// Records that this player lost one entity.
    /// </summary>
    /// <param name="wasCrushed">Whether the entity was run over rather than shot.</param>
    internal void RecordLoss(bool wasCrushed)
    {
        Losses = checked(Losses + 1);
        if (wasCrushed)
        {
            CrushedLosses = checked(CrushedLosses + 1);
        }
    }

    /// <summary>
    /// Restores the score table read from persisted state.
    /// </summary>
    /// <param name="kills">The non-negative number of enemy entities destroyed.</param>
    /// <param name="losses">The non-negative number of own entities lost.</param>
    /// <param name="friendlyFireKills">The non-negative number of own entities destroyed.</param>
    /// <param name="crushedLosses">The non-negative number of own units run over.</param>
    internal void RestoreCombatRecord(
        int kills,
        int losses,
        int friendlyFireKills,
        int crushedLosses)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(kills);
        ArgumentOutOfRangeException.ThrowIfNegative(losses);
        ArgumentOutOfRangeException.ThrowIfNegative(friendlyFireKills);
        ArgumentOutOfRangeException.ThrowIfNegative(crushedLosses);
        Kills = kills;
        Losses = losses;
        FriendlyFireKills = friendlyFireKills;
        CrushedLosses = crushedLosses;
    }

    /// <summary>
    /// Creates an initial player production state.
    /// </summary>
    public PlayerProductionState(
        int playerId,
        GameSpriteFaction faction,
        int resources,
        int maximumTechnologyLevel = UpgradeEffectResolver.MaximumUpgradeLevel,
        int productionCostPercent = 100,
        int productionTimePercent = 100)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(playerId);
        if (faction is not GameSpriteFaction.Remnants and
            not GameSpriteFaction.Ashborn and
            not GameSpriteFaction.Mechanoids)
        {
            throw new ArgumentOutOfRangeException(nameof(faction));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(resources);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(productionCostPercent);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(productionTimePercent);
        if (maximumTechnologyLevel is < 1 or > UpgradeEffectResolver.MaximumUpgradeLevel)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumTechnologyLevel));
        }

        PlayerId = playerId;
        Faction = faction;
        Resources = resources;
        MaximumTechnologyLevel = maximumTechnologyLevel;
        ProductionCostPercent = productionCostPercent;
        ProductionTimePercent = productionTimePercent;
    }

    /// <summary>Scales a base production price, preserving zero and charging at least one for paid products.</summary>
    public int GetProductionCost(int baseCost)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(baseCost);
        return baseCost == 0 ? 0 : Math.Max(1, checked((int)((long)baseCost * ProductionCostPercent / 100)));
    }

    /// <summary>Scales a base production duration, rounding down to at least one second.</summary>
    public int GetProductionTimeSeconds(int baseTimeSeconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(baseTimeSeconds);
        return Math.Max(1, checked((int)((long)baseTimeSeconds * ProductionTimePercent / 100)));
    }

    /// <summary>
    /// Credits the player account, counting income but not returned production funds.
    /// </summary>
    /// <param name="amount">The non-negative credit.</param>
    /// <param name="isIncome">Whether the resource statistic should count this credit.</param>
    public void AddResources(int amount, bool isIncome = true)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        int resources = checked(Resources + amount);
        long earnedResources = checked(EarnedResources + (isIncome ? amount : 0));
        Resources = resources;
        EarnedResources = earnedResources;
    }

    /// <summary>Restores cumulative credits without counting the saved balance as new income.</summary>
    internal void RestoreEarnedResources(long earnedResources)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(earnedResources);
        EarnedResources = earnedResources;
    }

    /// <summary>
    /// Attempts to debit one resource unit during a production step.
    /// </summary>
    /// <returns><see langword="true"/> when the resource was available.</returns>
    internal bool TryDebitResource()
    {
        if (Resources == 0)
        {
            return false;
        }

        Resources--;
        return true;
    }

    /// <summary>Restores persisted resources.</summary>
    internal void Restore(int resources)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(resources);
        Resources = resources;
    }
}
