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

namespace GameCoreLib.Ai;

/// <summary>
/// Derives reproducible computer-player seeds from a match seed and player slot.
/// </summary>
public static class AiSeed
{
    /// <summary>
    /// Creates the deterministic seed of one computer-controlled player.
    /// </summary>
    /// <param name="matchSeed">The seed shared by the match.</param>
    /// <param name="playerId">The controlled player slot.</param>
    /// <returns>The reproducible seed of the computer player.</returns>
    public static int Create(int matchSeed, int playerId)
    {
        if ((uint)(playerId - 1) >= GameRules.MaximumPlayerCount)
        {
            throw new ArgumentOutOfRangeException(nameof(playerId));
        }

        return unchecked(matchSeed * 397 + playerId);
    }
}
