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

using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;

namespace GameCoreLib.Multiplayer;

/// <summary>
/// Tracks deterministic player elimination and current alliances for one match.
/// </summary>
public sealed class MultiplayerMatchState
{
    private readonly Dictionary<int, MultiplayerPlayerState> _players;
    private readonly IReadOnlyDictionary<int, MultiplayerPlayerState> _readOnlyPlayers;

    /// <summary>Gets the victory rule selected for the match.</summary>
    public MultiplayerVictoryMode VictoryMode
    {
        get;
    }

    /// <summary>Gets player states indexed by player identifier.</summary>
    public IReadOnlyDictionary<int, MultiplayerPlayerState> Players => _readOnlyPlayers;

    /// <summary>Gets whether the victory condition has been reached.</summary>
    public bool IsComplete
    {
        get; private set;
    }

    /// <summary>Gets the winning team identifier after match completion.</summary>
    public int? WinningTeamId
    {
        get; private set;
    }

    /// <summary>Gets the surviving players belonging to the winning player or alliance.</summary>
    public IReadOnlyList<int> WinningPlayerIds => IsComplete
        ? _players.Values
            .Where(player => !player.IsEliminated)
            .Select(player => player.PlayerId)
            .Order()
            .ToArray()
        : [];

    /// <summary>
    /// Creates a match state using the configured team of every player.
    /// </summary>
    /// <param name="teamIds">The exact player-to-team mapping for the match.</param>
    /// <param name="victoryMode">The selected victory rule.</param>
    internal MultiplayerMatchState(
        IReadOnlyDictionary<int, int> teamIds,
        MultiplayerVictoryMode victoryMode)
        : this(CreatePlayersOnTeams(teamIds), victoryMode)
    {
    }

    /// <summary>
    /// Restores a match state from canonical participant values.
    /// </summary>
    /// <param name="players">The restored player states.</param>
    /// <param name="victoryMode">The restored victory rule.</param>
    internal MultiplayerMatchState(
        IEnumerable<MultiplayerPlayerState> players,
        MultiplayerVictoryMode victoryMode,
        bool isComplete = false,
        int? winningTeamId = null)
    {
        ArgumentNullException.ThrowIfNull(players);
        if (!Enum.IsDefined(victoryMode))
        {
            throw new ArgumentOutOfRangeException(nameof(victoryMode));
        }

        MultiplayerPlayerState[] states = players.OrderBy(player => player.PlayerId).ToArray();
        if (states.Length is < 1 or > GameRules.MaximumPlayerCount ||
            states.Select(player => player.PlayerId).Distinct().Count() != states.Length)
        {
            throw new ArgumentException(
                "Match players must use unique identifiers from one through eight.",
                nameof(players));
        }

        VictoryMode = victoryMode;
        _players = states.ToDictionary(player => player.PlayerId);
        _readOnlyPlayers = _players.AsReadOnly();
        RestoreCompletion(isComplete, winningTeamId);
    }

    /// <summary>
    /// Gets whether two players have both declared an alliance with each other.
    /// </summary>
    /// <param name="firstPlayerId">The first owner identifier.</param>
    /// <param name="secondPlayerId">The second owner identifier.</param>
    /// <returns>Whether the owners are the same player or current allies.</returns>
    public bool AreAllied(int firstPlayerId, int secondPlayerId)
    {
        if (firstPlayerId == secondPlayerId)
        {
            return firstPlayerId > 0;
        }

        return _players.TryGetValue(firstPlayerId, out MultiplayerPlayerState? first) &&
            _players.TryGetValue(secondPlayerId, out MultiplayerPlayerState? second) &&
            first.HasDeclaredAlliance(secondPlayerId) &&
            second.HasDeclaredAlliance(firstPlayerId);
    }

    /// <summary>
    /// Gets whether one player has declared an alliance with another, answered or not.
    /// </summary>
    /// <param name="playerId">The declaring player.</param>
    /// <param name="otherPlayerId">The player the declaration addresses.</param>
    /// <returns>Whether the declaration stands.</returns>
    public bool HasDeclaredAlliance(int playerId, int otherPlayerId) =>
        _players.TryGetValue(playerId, out MultiplayerPlayerState? player) &&
        _players.ContainsKey(otherPlayerId) &&
        player.HasDeclaredAlliance(otherPlayerId);

    /// <summary>
    /// Gets whether a new alliance of two players would last.
    /// </summary>
    /// <param name="firstPlayerId">The first player.</param>
    /// <param name="secondPlayerId">The second player.</param>
    /// <returns>
    /// False when a death match would dissolve it at once, because every survivor would then be
    /// allied and a death match has only one winner.
    /// </returns>
    public bool CanFormAlliance(int firstPlayerId, int secondPlayerId)
    {
        if (VictoryMode != MultiplayerVictoryMode.DeathMatch)
        {
            return true;
        }

        int[] survivors = _players.Values
            .Where(player => !player.IsEliminated)
            .Select(player => player.PlayerId)
            .ToArray();
        for (int first = 0; first < survivors.Length; first++)
        {
            for (int second = first + 1; second < survivors.Length; second++)
            {
                bool isNewPair = survivors[first] == Math.Min(firstPlayerId, secondPlayerId) &&
                    survivors[second] == Math.Max(firstPlayerId, secondPlayerId);
                if (!isNewPair && !AreAllied(survivors[first], survivors[second]))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Records one player's declaration of an alliance with another.
    /// </summary>
    /// <param name="playerId">The declaring player.</param>
    /// <param name="otherPlayerId">The addressed player.</param>
    internal void DeclareAlliance(int playerId, int otherPlayerId) =>
        _players[playerId].DeclareAlliance(otherPlayerId);

    /// <summary>
    /// Ends the alliance of two players, including any unanswered declaration between them.
    /// </summary>
    /// <param name="firstPlayerId">The first player.</param>
    /// <param name="secondPlayerId">The second player.</param>
    /// <remarks>Both declarations go at once, so the other side has to agree again.</remarks>
    internal void EndAlliance(int firstPlayerId, int secondPlayerId)
    {
        _players[firstPlayerId].WithdrawAlliance(secondPlayerId);
        _players[secondPlayerId].WithdrawAlliance(firstPlayerId);
    }

    /// <summary>
    /// Gets whether one player has been eliminated from the match.
    /// </summary>
    /// <param name="playerId">The player identifier to inspect.</param>
    /// <returns>Whether the known player has been eliminated.</returns>
    public bool IsEliminated(int playerId) =>
        _players.TryGetValue(playerId, out MultiplayerPlayerState? player) && player.IsEliminated;

    /// <summary>
    /// Eliminates players without buildings or mobile units and updates death-match teams.
    /// </summary>
    /// <param name="map">The current deterministic gameplay map.</param>
    internal void Evaluate(GameMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        if (IsComplete)
        {
            return;
        }

        HashSet<int> ownersWithForces = map.Entities
            .Where(entity => entity is MobileEntity or StructureEntity)
            .OfType<DamageableEntity>()
            .Where(entity => !entity.IsDestroyed)
            .Select(entity => entity.OwnerId)
            .ToHashSet();

        foreach (MultiplayerPlayerState player in _players.Values)
        {
            if (!player.IsEliminated && !ownersWithForces.Contains(player.PlayerId))
            {
                player.Eliminate();
            }
        }

        MultiplayerPlayerState[] survivors = _players.Values
            .Where(player => !player.IsEliminated)
            .ToArray();
        bool areSurvivorsAllied = AreAllAllied(survivors);
        if (VictoryMode == MultiplayerVictoryMode.AllyWin)
        {
            if (survivors.Length > 0 && areSurvivorsAllied)
            {
                Complete(survivors[0].TeamId);
            }

            return;
        }

        if (survivors.Length == 1)
        {
            Complete(survivors[0].TeamId);
            return;
        }

        if (survivors.Length > 1 && areSurvivorsAllied)
        {
            foreach (MultiplayerPlayerState player in _players.Values)
            {
                player.SetTeam(player.PlayerId);
                player.WithdrawAllAlliances();
            }
        }
    }

    /// <summary>
    /// Creates the players of a new match and lets the members of every team declare their
    /// alliances with each other.
    /// </summary>
    /// <param name="teamIds">The exact player-to-team mapping for the match.</param>
    /// <returns>The new player states.</returns>
    private static IEnumerable<MultiplayerPlayerState> CreatePlayersOnTeams(
        IReadOnlyDictionary<int, int> teamIds)
    {
        ArgumentNullException.ThrowIfNull(teamIds);
        return teamIds.Select(pair =>
        {
            byte teamMates = 0;
            foreach ((int otherPlayerId, int otherTeamId) in teamIds)
            {
                if (otherPlayerId != pair.Key && otherTeamId == pair.Value)
                {
                    teamMates |= MultiplayerPlayerState.GetAllyBit(otherPlayerId);
                }
            }

            return new MultiplayerPlayerState(pair.Key, pair.Value, declaredAllies: teamMates);
        });
    }

    /// <summary>
    /// Gets whether every two of the given players are allied with each other.
    /// </summary>
    /// <param name="players">The players to inspect.</param>
    /// <returns>Whether no two of them are enemies, which also holds for fewer than two.</returns>
    private bool AreAllAllied(MultiplayerPlayerState[] players)
    {
        for (int first = 0; first < players.Length; first++)
        {
            for (int second = first + 1; second < players.Length; second++)
            {
                if (!AreAllied(players[first].PlayerId, players[second].PlayerId))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    /// Restores and validates completion fields read from a canonical snapshot.
    /// </summary>
    /// <param name="isComplete">Whether the match was complete.</param>
    /// <param name="winningTeamId">The persisted winning team identifier.</param>
    private void RestoreCompletion(bool isComplete, int? winningTeamId)
    {
        if (!isComplete)
        {
            if (winningTeamId.HasValue)
            {
                throw new ArgumentException("An active match cannot have a winning team.");
            }

            return;
        }

        if (winningTeamId is not int teamId ||
            (uint)(teamId - 1) >= GameRules.MaximumPlayerCount)
        {
            throw new ArgumentOutOfRangeException(nameof(winningTeamId));
        }

        MultiplayerPlayerState[] winners = _players.Values
            .Where(player => !player.IsEliminated)
            .ToArray();
        bool isValidWinner = VictoryMode switch
        {
            MultiplayerVictoryMode.DeathMatch =>
                winners.Length == 1 && winners[0].TeamId == teamId,
            MultiplayerVictoryMode.AllyWin =>
                winners.Length > 0 && winners[0].TeamId == teamId && AreAllAllied(winners),
            _ => false,
        };
        if (!isValidWinner)
        {
            throw new ArgumentException("The winning team does not match the surviving players.");
        }

        IsComplete = true;
        WinningTeamId = teamId;
    }

    /// <summary>Marks the match complete for the last surviving player or alliance.</summary>
    /// <param name="winningTeamId">The winning team identifier.</param>
    private void Complete(int winningTeamId)
    {
        IsComplete = true;
        WinningTeamId = winningTeamId;
    }
}
