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

using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Perception;

/// <summary>What this player knows about the start position of one enemy.</summary>
public enum StartPositionStatus
{
    /// <summary>The start tile has not been visible yet and nothing of the enemy was seen near it.</summary>
    Unknown,

    /// <summary>A structure of the enemy, or a unit of it at a current position, was seen near the start.</summary>
    Occupied,

    /// <summary>The start tile was visible and nothing of the enemy was known near it at that time.</summary>
    Empty,
}

/// <summary>Describes the start position of one enemy and what is known about it.</summary>
/// <remarks>
/// A status that cannot be checked right now stays as it was last seen: an occupied start whose units
/// left sight stays occupied until its tile is visible again.
/// </remarks>
/// <param name="PlayerId">The enemy player who started here.</param>
/// <param name="Tile">The start tile.</param>
/// <param name="Status">What is known about the start.</param>
/// <param name="LastSeenTick">The last tick at which the start tile was visible, or null when it never was.</param>
public sealed record EnemyStartPosition(int PlayerId, Point Tile, StartPositionStatus Status, int? LastSeenTick);
