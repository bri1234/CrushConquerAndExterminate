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

using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;

namespace GameApp.Sidebar;

/// <summary>
/// Derives the tiles of the alliance strip from the match state.
/// </summary>
internal static class GameSidebarAllianceView
{
    /// <summary>
    /// Creates one tile for every other player still in the match.
    /// </summary>
    /// <param name="match">The current match state.</param>
    /// <param name="localPlayerId">The local player.</param>
    /// <param name="players">The lobby participants.</param>
    /// <returns>The tiles in slot order.</returns>
    internal static IReadOnlyList<GameSidebarAllianceEntry> Create(
        MultiplayerMatchState match,
        int localPlayerId,
        IReadOnlyList<MultiplayerLobbyPlayer> players)
    {
        ArgumentNullException.ThrowIfNull(match);
        ArgumentNullException.ThrowIfNull(players);
        var entries = new List<GameSidebarAllianceEntry>(players.Count);
        foreach (MultiplayerLobbyPlayer player in players)
        {
            if (player.SlotId == localPlayerId ||
                !match.Players.ContainsKey(player.SlotId) ||
                match.IsEliminated(player.SlotId))
            {
                continue;
            }

            entries.Add(new GameSidebarAllianceEntry(
                player.SlotId,
                player.PlayerName,
                player.Faction,
                player.ColorIndex,
                GetStatus(match, localPlayerId, player.SlotId),
                player.PlayerType == MultiplayerLobbyPlayerType.Ai,
                match.CanFormAlliance(localPlayerId, player.SlotId)));
        }

        return entries;
    }

    /// <summary>
    /// Reads where the local player stands with one other player.
    /// </summary>
    /// <param name="match">The current match state.</param>
    /// <param name="localPlayerId">The local player.</param>
    /// <param name="otherPlayerId">The other player.</param>
    /// <returns>The status of the two declarations.</returns>
    private static GameSidebarAllianceStatus GetStatus(
        MultiplayerMatchState match,
        int localPlayerId,
        int otherPlayerId)
    {
        bool localDeclared = match.HasDeclaredAlliance(localPlayerId, otherPlayerId);
        bool otherDeclared = match.HasDeclaredAlliance(otherPlayerId, localPlayerId);
        return (localDeclared, otherDeclared) switch
        {
            (true, true) => GameSidebarAllianceStatus.Allied,
            (true, false) => GameSidebarAllianceStatus.OfferSent,
            (false, true) => GameSidebarAllianceStatus.OfferReceived,
            _ => GameSidebarAllianceStatus.None,
        };
    }
}
