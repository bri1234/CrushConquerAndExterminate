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

using GameCoreLib.Ai;
using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Multiplayer.Lobby;

/// <summary>
/// Describes one participant displayed in an eight-slot multiplayer lobby.
/// </summary>
public sealed class MultiplayerLobbyPlayer
{
    /// <summary>Gets the one-based lobby slot identifier.</summary>
    public int SlotId
    {
        get; internal set;
    }

    /// <summary>Gets whether the participant is controlled by a human or the computer.</summary>
    public MultiplayerLobbyPlayerType PlayerType
    {
        get; internal set;
    }

    /// <summary>Gets the selected computer-player implementation for an AI slot.</summary>
    public PlayerAiSelection? AiSelection
    {
        get; internal set;
    }

    /// <summary>Gets the one-based team identifier.</summary>
    public int TeamId
    {
        get; internal set;
    }

    /// <summary>Gets the one-based custom start-position identifier.</summary>
    public int StartPosition
    {
        get; internal set;
    }

    /// <summary>Gets the participant's faction.</summary>
    public GameSpriteFaction Faction
    {
        get; internal set;
    }

    /// <summary>Gets the zero-based player-color index.</summary>
    public int ColorIndex
    {
        get; internal set;
    }

    /// <summary>Gets the participant name shown in the lobby.</summary>
    public string PlayerName
    {
        get; internal set;
    }

    /// <summary>Gets whether the participant is available for the match.</summary>
    public bool IsConnected
    {
        get; internal set;
    }

    /// <summary>Gets or sets whether the human participant is ready.</summary>
    public bool IsReady
    {
        get; internal set;
    }

    /// <summary>
    /// Creates one validated lobby participant.
    /// </summary>
    /// <param name="slotId">The one-based lobby slot identifier.</param>
    /// <param name="playerType">Whether the participant is human or computer controlled.</param>
    /// <param name="teamId">The one-based team identifier.</param>
    /// <param name="faction">The selected faction.</param>
    /// <param name="colorIndex">The zero-based player-color index.</param>
    /// <param name="playerName">The displayed participant name.</param>
    /// <param name="isConnected">Whether the participant is available for the match.</param>
    /// <param name="isReady">Whether the human participant is ready.</param>
    /// <param name="startPosition">The optional one-based custom start position.</param>
    /// <param name="aiSelection">
    /// The implementation selected for an AI slot. Legacy callers default to the shipped AI.
    /// </param>
    public MultiplayerLobbyPlayer(
        int slotId,
        MultiplayerLobbyPlayerType playerType,
        int teamId,
        GameSpriteFaction faction,
        int colorIndex,
        string playerName,
        bool isConnected,
        bool isReady = false,
        int? startPosition = null,
        PlayerAiSelection? aiSelection = null)
    {
        if ((uint)(slotId - 1) >= GameRules.MaximumPlayerCount)
        {
            throw new ArgumentOutOfRangeException(nameof(slotId));
        }

        if ((uint)(teamId - 1) >= GameRules.MaximumPlayerCount)
        {
            throw new ArgumentOutOfRangeException(nameof(teamId));
        }

        int selectedStartPosition = startPosition ?? slotId;
        if ((uint)(selectedStartPosition - 1) >= GameRules.MaximumPlayerCount)
        {
            throw new ArgumentOutOfRangeException(nameof(startPosition));
        }

        if (faction is not GameSpriteFaction.Remnants and
            not GameSpriteFaction.Ashborn and
            not GameSpriteFaction.Mechanoids)
        {
            throw new ArgumentOutOfRangeException(nameof(faction));
        }

        if ((uint)colorIndex >= GameRules.PlayerColorCount)
        {
            throw new ArgumentOutOfRangeException(nameof(colorIndex));
        }

        ArgumentNullException.ThrowIfNull(playerName);
        if (playerType != MultiplayerLobbyPlayerType.Empty && string.IsNullOrWhiteSpace(playerName))
        {
            throw new ArgumentException("An occupied lobby slot requires a player name.", nameof(playerName));
        }

        SlotId = slotId;
        PlayerType = playerType;
        AiSelection = playerType == MultiplayerLobbyPlayerType.Ai
            ? aiSelection ?? PlayerAiSelection.LegacyDefault
            : null;
        TeamId = teamId;
        StartPosition = selectedStartPosition;
        Faction = faction;
        ColorIndex = colorIndex;
        PlayerName = playerName;
        IsConnected = isConnected;
        IsReady = isReady;
    }
}
