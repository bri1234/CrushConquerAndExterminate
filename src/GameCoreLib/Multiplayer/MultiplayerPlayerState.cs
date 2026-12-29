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

namespace GameCoreLib.Multiplayer;

/// <summary>
/// Stores one player's deterministic team membership and elimination state.
/// </summary>
public sealed class MultiplayerPlayerState
{
    /// <summary>Gets the player identifier.</summary>
    public int PlayerId
    {
        get;
    }

    /// <summary>Gets the team the player started with.</summary>
    /// <remarks>
    /// A team only seeds the alliances of a match. Whether two players are allied right now is
    /// answered by <see cref="MultiplayerMatchState.AreAllied"/>.
    /// </remarks>
    public int TeamId
    {
        get; private set;
    }

    /// <summary>Gets the players this player has declared an alliance with, one bit per player.</summary>
    public byte DeclaredAllies
    {
        get; private set;
    }

    /// <summary>Gets whether the player has permanently left the active match.</summary>
    public bool IsEliminated
    {
        get; private set;
    }

    /// <summary>Gets the highest command sequence the simulation has applied for the player, or zero.</summary>
    /// <remarks>
    /// Production orders, construction sites, and movement groups take their identifiers from the command sequence, so
    /// whoever issues the player's commands after a resume continues after this number. Starting again at one repeated
    /// the identifiers of the first orders, and their products collided with the units those orders had produced.
    /// </remarks>
    public uint LastCommandSequence
    {
        get; private set;
    }

    /// <summary>
    /// Creates one player match state.
    /// </summary>
    /// <param name="playerId">The player identifier from one through eight.</param>
    /// <param name="teamId">The initial team identifier from one through eight.</param>
    /// <param name="isEliminated">Whether the player is already eliminated.</param>
    /// <param name="lastCommandSequence">The highest command sequence already applied for the player.</param>
    /// <param name="declaredAllies">The players this player has declared an alliance with, one bit per player.</param>
    internal MultiplayerPlayerState(
        int playerId,
        int teamId,
        bool isEliminated = false,
        uint lastCommandSequence = 0,
        byte declaredAllies = 0)
    {
        if ((uint)(playerId - 1) >= GameRules.MaximumPlayerCount)
        {
            throw new ArgumentOutOfRangeException(nameof(playerId));
        }

        if ((uint)(teamId - 1) >= GameRules.MaximumPlayerCount)
        {
            throw new ArgumentOutOfRangeException(nameof(teamId));
        }

        PlayerId = playerId;
        TeamId = teamId;
        IsEliminated = isEliminated;
        LastCommandSequence = lastCommandSequence;
        DeclaredAllies = declaredAllies;
    }

    /// <summary>Gets the bit of one player in <see cref="DeclaredAllies"/>.</summary>
    /// <param name="playerId">The player identifier from one through eight.</param>
    /// <returns>The mask with exactly the bit of that player set.</returns>
    internal static byte GetAllyBit(int playerId) => (byte)(1 << (playerId - 1));

    /// <summary>Gets whether this player has declared an alliance with another player.</summary>
    /// <param name="playerId">The other player.</param>
    /// <returns>Whether the declaration stands.</returns>
    internal bool HasDeclaredAlliance(int playerId) => (DeclaredAllies & GetAllyBit(playerId)) != 0;

    /// <summary>Declares an alliance with another player.</summary>
    /// <param name="playerId">The other player.</param>
    internal void DeclareAlliance(int playerId) => DeclaredAllies |= GetAllyBit(playerId);

    /// <summary>Withdraws the declaration of an alliance with another player.</summary>
    /// <param name="playerId">The other player.</param>
    internal void WithdrawAlliance(int playerId) => DeclaredAllies &= (byte)~GetAllyBit(playerId);

    /// <summary>Withdraws every declared alliance of this player.</summary>
    internal void WithdrawAllAlliances() => DeclaredAllies = 0;

    /// <summary>Records that the simulation applied a command of the player.</summary>
    /// <param name="sequence">The command's sequence.</param>
    internal void ApplyCommandSequence(uint sequence) => LastCommandSequence = Math.Max(LastCommandSequence, sequence);

    /// <summary>Marks the player as permanently eliminated.</summary>
    internal void Eliminate() => IsEliminated = true;

    /// <summary>Replaces the current team during a death-match alliance dissolution.</summary>
    /// <param name="teamId">The player's new individual team identifier.</param>
    internal void SetTeam(int teamId)
    {
        if ((uint)(teamId - 1) >= GameRules.MaximumPlayerCount)
        {
            throw new ArgumentOutOfRangeException(nameof(teamId));
        }

        TeamId = teamId;
    }
}
