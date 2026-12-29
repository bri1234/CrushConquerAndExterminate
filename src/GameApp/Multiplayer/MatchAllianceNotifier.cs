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

using GameApp.Sidebar;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;

namespace GameApp.Multiplayer;

/// <summary>
/// Tells the local player when an alliance with somebody has changed.
/// </summary>
/// <remarks>
/// Alliances are simulation state and may change through a save, a recovery snapshot, or the
/// end of a death match as well as through a command, so the news is read from the difference
/// between two frames rather than from the commands. The first frame only sets the baseline:
/// alliances a match starts with are not news.
/// </remarks>
internal sealed class MatchAllianceNotifier
{
    private readonly Dictionary<int, GameSidebarAllianceStatus> _knownStatuses = [];
    private bool _hasBaseline;

    /// <summary>
    /// Compares the current alliances with the previous frame and reports every change.
    /// </summary>
    /// <param name="match">The current match state.</param>
    /// <param name="localPlayerId">The local player.</param>
    /// <param name="players">The lobby participants, which supply the names.</param>
    /// <param name="feed">Receives the news.</param>
    internal void Update(
        MultiplayerMatchState match,
        int localPlayerId,
        IReadOnlyList<MultiplayerLobbyPlayer> players,
        MatchMessageFeed feed)
    {
        ArgumentNullException.ThrowIfNull(feed);
        foreach (GameSidebarAllianceEntry entry in GameSidebarAllianceView.Create(match, localPlayerId, players))
        {
            if (_hasBaseline &&
                _knownStatuses.TryGetValue(entry.PlayerId, out GameSidebarAllianceStatus known) &&
                GetNews(known, entry.Status, entry.PlayerName) is string news)
            {
                feed.Add(news);
            }

            _knownStatuses[entry.PlayerId] = entry.Status;
        }

        _hasBaseline = true;
    }

    /// <summary>Forgets the baseline so that the next match starts without news.</summary>
    internal void Reset()
    {
        _knownStatuses.Clear();
        _hasBaseline = false;
    }

    /// <summary>
    /// Gets the line announcing one change of status.
    /// </summary>
    /// <param name="previous">The status of the previous frame.</param>
    /// <param name="current">The status of this frame.</param>
    /// <param name="playerName">The other player's name.</param>
    /// <returns>The line, or <see langword="null"/> when the change is not worth a line.</returns>
    private static string? GetNews(
        GameSidebarAllianceStatus previous,
        GameSidebarAllianceStatus current,
        string playerName)
    {
        if (previous == current)
        {
            return null;
        }

        return current switch
        {
            GameSidebarAllianceStatus.Allied => GameText.Format("Allied with {0}", playerName),
            GameSidebarAllianceStatus.OfferReceived => GameText.Format("{0} offers an alliance", playerName),
            GameSidebarAllianceStatus.None when previous == GameSidebarAllianceStatus.Allied =>
                GameText.Format("The alliance with {0} has ended", playerName),
            _ => null,
        };
    }
}
