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
using GameCoreLib.Production;

namespace GameApp.UI;

/// <summary>
/// Describes the winner heading and final per-player statistics shown after a match.
/// </summary>
internal sealed class MatchResultDialogView
{
    /// <summary>Gets the player or alliance victory heading.</summary>
    internal string Title
    {
        get;
    }

    /// <summary>Gets the optional names of all members of the winning alliance.</summary>
    internal string Subtitle
    {
        get;
    }

    /// <summary>Gets final statistics in stable player order.</summary>
    internal IReadOnlyList<MatchResultPlayerRow> Players
    {
        get;
    }

    /// <summary>
    /// Creates the display data for one completed deterministic match.
    /// </summary>
    /// <param name="state">The completed match state.</param>
    /// <param name="lobbyPlayers">The lobby players supplying display names.</param>
    /// <returns>The complete result-dialog view.</returns>
    internal static MatchResultDialogView Create(
        LockstepGameState state,
        IReadOnlyList<MultiplayerLobbyPlayer> lobbyPlayers)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(lobbyPlayers);
        if (!state.Match.IsComplete || state.Match.WinningTeamId is not int winningTeamId)
        {
            throw new InvalidOperationException("A result view requires a completed match.");
        }

        Dictionary<int, MultiplayerLobbyPlayer> lobbyByPlayerId = lobbyPlayers
            .Where(player => state.Production.Players.ContainsKey(player.SlotId))
            .ToDictionary(player => player.SlotId);
        if (!state.Production.Players.Keys.All(lobbyByPlayerId.ContainsKey))
        {
            throw new ArgumentException(
                "Lobby players must cover every participant in the completed match.",
                nameof(lobbyPlayers));
        }

        HashSet<int> winnerIds = state.Match.WinningPlayerIds.ToHashSet();
        MatchResultPlayerRow[] rows = state.Production.Players.Values
            .OrderBy(player => player.PlayerId)
            .Select(player => CreateRow(player, lobbyByPlayerId[player.PlayerId], winnerIds))
            .ToArray();
        string[] winnerNames = rows
            .Where(row => row.IsWinner)
            .Select(row => row.PlayerName)
            .ToArray();
        string title = winnerNames.Length == 1
            ? GameText.Format("{0} wins", winnerNames[0])
            : GameText.Format("Alliance {0} wins", winningTeamId);
        string subtitle = winnerNames.Length > 1
            ? string.Join(", ", winnerNames)
            : string.Empty;
        return new MatchResultDialogView(title, subtitle, rows);
    }

    /// <summary>
    /// Creates the immutable display values of one statistics row.
    /// </summary>
    /// <param name="player">The player's final production and combat state.</param>
    /// <param name="lobbyPlayer">The corresponding lobby display data.</param>
    /// <param name="winnerIds">All winning player identifiers.</param>
    /// <returns>The prepared table row.</returns>
    private static MatchResultPlayerRow CreateRow(
        PlayerProductionState player,
        MultiplayerLobbyPlayer lobbyPlayer,
        IReadOnlySet<int> winnerIds) =>
        new(
            player.PlayerId,
            lobbyPlayer.PlayerName,
            winnerIds.Contains(player.PlayerId),
            player.Kills,
            player.Losses,
            player.FriendlyFireKills,
            player.CrushedLosses,
            player.EarnedResources,
            MatchRating.GetRankIndex(player.Kills, player.Losses),
            MatchRating.GetRankName(player.Faction, MatchRating.GetRankIndex(player.Kills, player.Losses)));

    /// <summary>
    /// Creates one complete result view.
    /// </summary>
    /// <param name="title">The victory heading.</param>
    /// <param name="subtitle">The optional alliance member names.</param>
    /// <param name="players">The final statistics rows.</param>
    private MatchResultDialogView(
        string title,
        string subtitle,
        IReadOnlyList<MatchResultPlayerRow> players)
    {
        Title = title;
        Subtitle = subtitle;
        Players = players;
    }
}

/// <summary>
/// Contains one player's final combat statistics for the result table.
/// </summary>
/// <param name="PlayerId">The stable player identifier.</param>
/// <param name="PlayerName">The lobby display name.</param>
/// <param name="IsWinner">Whether the player belongs to the winner.</param>
/// <param name="Kills">The number of enemy entities destroyed.</param>
/// <param name="Losses">The number of owned entities lost.</param>
/// <param name="FriendlyFireKills">The number of this player's own entities destroyed by it.</param>
/// <param name="CrushedLosses">The number of owned units run over.</param>
/// <param name="EarnedResources">Cumulative resource income, excluding starting funds and refunds.</param>
/// <param name="RankIndex">The multiplayer rating from zero through ten.</param>
/// <param name="RankName">The faction-specific rank label.</param>
internal readonly record struct MatchResultPlayerRow(
    int PlayerId,
    string PlayerName,
    bool IsWinner,
    int Kills,
    int Losses,
    int FriendlyFireKills,
    int CrushedLosses,
    long EarnedResources,
    int RankIndex,
    string RankName);
