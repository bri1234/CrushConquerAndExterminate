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

namespace GameCoreLib.Navigation;

/// <summary>
/// Defines deterministic blockage and threat behavior for one pathfinding request.
/// </summary>
internal sealed class NavigationTraversalProfile
{
    /// <summary>Gets the moving player's identifier.</summary>
    internal int PlayerId
    {
        get;
    }

    /// <summary>Gets whether the moving unit can attack destroyable enemy obstacles.</summary>
    internal bool CanAttack
    {
        get;
    }

    /// <summary>Gets the highest blockage class accepted by this retry stage.</summary>
    internal NavigationMoveType MaximumMoveType
    {
        get;
    }

    /// <summary>Gets the weighted cost added for each level of field threat.</summary>
    internal int ThreatCostPerLevel
    {
        get;
    }

    /// <summary>
    /// Creates one validated traversal profile.
    /// </summary>
    /// <param name="playerId">The moving player's identifier.</param>
    /// <param name="canAttack">Whether destroyable enemy obstacles can be attacked.</param>
    /// <param name="maximumMoveType">The highest accepted blockage class.</param>
    /// <param name="threatCostPerLevel">The non-negative cost of one threat level.</param>
    internal NavigationTraversalProfile(
        int playerId,
        bool canAttack,
        NavigationMoveType maximumMoveType,
        int threatCostPerLevel)
    {
        if ((uint)(playerId - 1) >= GameRules.MaximumPlayerCount)
        {
            throw new ArgumentOutOfRangeException(nameof(playerId));
        }

        if (!Enum.IsDefined(maximumMoveType))
        {
            throw new ArgumentOutOfRangeException(nameof(maximumMoveType));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(threatCostPerLevel);
        PlayerId = playerId;
        CanAttack = canAttack;
        MaximumMoveType = maximumMoveType;
        ThreatCostPerLevel = threatCostPerLevel;
    }
}
