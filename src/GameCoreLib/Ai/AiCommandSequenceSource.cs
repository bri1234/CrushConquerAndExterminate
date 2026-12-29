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
/// Hands out the strictly increasing per-player command sequence numbers of computer players.
/// </summary>
/// <remarks>
/// Every player slot counts on its own, because the host orders a tick batch by player and then
/// by sequence, and because a construction site derives its identifier from both values. Numbers
/// are consumed even for commands the state later rejects; gaps are harmless, reuse would not be.
/// </remarks>
internal sealed class AiCommandSequenceSource
{
    private readonly Dictionary<int, uint> _sequencesByPlayerId = [];

    /// <summary>
    /// Consumes and returns the next sequence number of one player.
    /// </summary>
    /// <param name="playerId">The player slot issuing a command.</param>
    /// <returns>The sequence number to stamp on that command.</returns>
    internal uint Next(int playerId)
    {
        uint sequence = checked(Peek(playerId) + 1);
        _sequencesByPlayerId[playerId] = sequence;
        return sequence;
    }

    /// <summary>
    /// Returns the most recently consumed sequence number of one player.
    /// </summary>
    /// <param name="playerId">The player slot to inspect.</param>
    /// <returns>The last consumed number, or zero before the first command.</returns>
    internal uint Peek(int playerId) =>
        _sequencesByPlayerId.TryGetValue(playerId, out uint sequence) ? sequence : 0;

    /// <summary>Continues a player's sequence after a number already used, as in a resumed match.</summary>
    /// <param name="playerId">The player slot.</param>
    /// <param name="sequence">The highest sequence already used.</param>
    internal void ContinueAfter(int playerId, uint sequence) =>
        _sequencesByPlayerId[playerId] = Math.Max(Peek(playerId), sequence);
}
