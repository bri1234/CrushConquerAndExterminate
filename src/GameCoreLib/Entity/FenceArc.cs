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

namespace GameCoreLib.Entity;

/// <summary>
/// Represents the electric arc an energy fence holds towards one of its neighbours.
/// </summary>
public sealed class FenceArc
{
    /// <summary>The number of ticks between two damage sweeps.</summary>
    public const int DamageIntervalTicks = 14;

    /// <summary>The number of ticks the arc stays off after the last own unit has left.</summary>
    public const int RearmDelayTicks = 20;

    /// <summary>Gets the identifier of the pylon at the other end.</summary>
    public Guid PartnerId
    {
        get;
    }

    /// <summary>Gets whether an own or allied unit currently keeps the arc switched off.</summary>
    public bool IsSuppressed
    {
        get; private set;
    }

    /// <summary>Gets the ticks left before a switched-off arc comes back.</summary>
    public int RemainingRearmTicks
    {
        get; private set;
    }

    /// <summary>Gets the ticks left before the next damage sweep.</summary>
    public int RemainingDamageTicks
    {
        get; private set;
    }

    /// <summary>
    /// Creates an arc towards one neighbouring pylon.
    /// </summary>
    /// <param name="partnerId">The identifier of the pylon at the other end.</param>
    public FenceArc(Guid partnerId)
    {
        if (partnerId == Guid.Empty)
        {
            throw new ArgumentException("An arc needs a partner pylon.", nameof(partnerId));
        }

        PartnerId = partnerId;
        RemainingDamageTicks = DamageIntervalTicks;
    }

    /// <summary>
    /// Advances the arc by one deterministic simulation tick.
    /// </summary>
    /// <param name="alliedUnitPresent">Whether an own or allied unit stands between the pylons.</param>
    /// <returns>Whether the arc damages everything between the pylons in this tick.</returns>
    internal bool AdvanceTick(bool alliedUnitPresent)
    {
        if (alliedUnitPresent)
        {
            IsSuppressed = true;
            RemainingRearmTicks = RearmDelayTicks;
        }
        else if (IsSuppressed && --RemainingRearmTicks <= 0)
        {
            IsSuppressed = false;
            RemainingRearmTicks = 0;
        }

        if (--RemainingDamageTicks > 0)
        {
            return false;
        }

        RemainingDamageTicks = DamageIntervalTicks;
        return !IsSuppressed;
    }

    /// <summary>
    /// Restores the counters read from persisted state.
    /// </summary>
    /// <param name="isSuppressed">Whether the arc was switched off.</param>
    /// <param name="remainingRearmTicks">The ticks left before it comes back.</param>
    /// <param name="remainingDamageTicks">The ticks left before the next damage sweep.</param>
    internal void RestoreState(bool isSuppressed, int remainingRearmTicks, int remainingDamageTicks)
    {
        if ((uint)remainingRearmTicks > RearmDelayTicks)
        {
            throw new ArgumentOutOfRangeException(nameof(remainingRearmTicks));
        }

        if (remainingDamageTicks <= 0 || remainingDamageTicks > DamageIntervalTicks)
        {
            throw new ArgumentOutOfRangeException(nameof(remainingDamageTicks));
        }

        if (isSuppressed && remainingRearmTicks == 0)
        {
            throw new ArgumentException(
                "A switched-off arc needs a remaining delay.",
                nameof(remainingRearmTicks));
        }

        IsSuppressed = isSuppressed;
        RemainingRearmTicks = remainingRearmTicks;
        RemainingDamageTicks = remainingDamageTicks;
    }
}
