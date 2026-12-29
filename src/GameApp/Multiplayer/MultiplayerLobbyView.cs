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

using GameApp.Networking;
using GameCoreLib.Ai;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;

namespace GameApp.Multiplayer;

/// <summary>
/// Provides read-only lobby data required by the renderer.
/// </summary>
internal sealed class MultiplayerLobbyView
{
    private readonly MultiplayerSession _session;

    /// <summary>Gets whether the local endpoint is the host.</summary>
    internal bool IsHost => _session.IsHost;

    /// <summary>Gets whether the host may start the match.</summary>
    internal bool CanStartGame => _session.CanStartGame;

    /// <summary>Gets the local player slot.</summary>
    internal int LocalPlayerId => _session.LocalPlayerId;

    /// <summary>Gets whether the local endpoint only watches computer players.</summary>
    internal bool IsObserver => _session.IsObserver;

    /// <summary>Gets the heading above the lobby table.</summary>
    internal string Heading
    {
        get
        {
            if (_session.IsLocal)
            {
                return "SINGLE PLAYER SKIRMISH";
            }

            return IsHost ? "MULTIPLAYER LOBBY - HOST" : "MULTIPLAYER LOBBY - CLIENT";
        }
    }

    /// <summary>Gets the current status text.</summary>
    /// <remarks>
    /// A lobby without a human participant explains itself, because the row marked as the local
    /// point of view is a computer player and would otherwise look like a mistake. A local lobby
    /// without an opponent says why its Start Game button is dimmed, because nobody can join it
    /// and only the player can change that.
    /// </remarks>
    internal string StatusText
    {
        get
        {
            if (_session.IsLocal && !_session.CanStartGame)
            {
                return "Add a computer player to start the match";
            }

            return _session.IsObserver
                ? "Watching computer players - no human participant"
                : _session.StatusText;
        }
    }

    /// <summary>Gets the canonical lobby players.</summary>
    internal IReadOnlyList<MultiplayerLobbyPlayer> Players => _session.LobbyPlayers;

    /// <summary>Gets the current match options.</summary>
    internal MultiplayerMatchOptions MatchOptions => _session.MatchOptions;

    /// <summary>
    /// Gets the display name of the computer player selected for one slot.
    /// </summary>
    /// <remarks>
    /// A selection this process does not offer, such as one restored from a save written with a
    /// different set of AI assemblies, is shown by its stored identifiers instead of silently
    /// looking like one of the registered ones.
    /// </remarks>
    /// <param name="player">The lobby slot to describe.</param>
    /// <returns>The name to draw, or an empty text for a slot without a computer player.</returns>
    internal string GetAiDisplayName(MultiplayerLobbyPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (player.PlayerType != MultiplayerLobbyPlayerType.Ai || player.AiSelection is null)
        {
            return string.Empty;
        }

        PlayerAiSelection selection = player.AiSelection;
        foreach (PlayerAiOption option in _session.AvailableAiOptions)
        {
            if (string.Equals(
                    option.Selection.FactoryId,
                    selection.FactoryId,
                    StringComparison.OrdinalIgnoreCase) &&
                string.Equals(
                    option.Selection.ConfigurationId,
                    selection.ConfigurationId,
                    StringComparison.Ordinal))
            {
                return option.DisplayName;
            }
        }

        return selection.ConfigurationId is null
            ? selection.FactoryId
            : $"{selection.FactoryId} / {selection.ConfigurationId}";
    }

    /// <summary>
    /// Creates a read-only rendering view of the active session.
    /// </summary>
    /// <param name="session">The active multiplayer session.</param>
    internal MultiplayerLobbyView(MultiplayerSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    /// <summary>
    /// Determines whether one player field is editable by the local endpoint.
    /// </summary>
    /// <param name="slotId">The player slot.</param>
    /// <param name="field">The lobby field.</param>
    /// <returns>Whether the field is editable.</returns>
    internal bool CanEdit(int slotId, MultiplayerLobbyField field) =>
        (field != MultiplayerLobbyField.StartPosition || MatchOptions.StartPositions == MultiplayerStartPositionMode.Custom) &&
        _session.CanEditLobbyField(slotId, field);
}
