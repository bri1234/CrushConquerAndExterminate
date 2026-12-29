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

using GameCoreLib;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;

namespace GameApp.Networking;

/// <summary>
/// Assigns unique map start positions according to the selected multiplayer mode.
/// </summary>
internal static class MultiplayerStartPositionAllocator
{
    /// <summary>
    /// Assigns one one-based start-position identifier to every occupied lobby slot.
    /// </summary>
    /// <param name="players">The canonical lobby participants.</param>
    /// <param name="startPositions">The selected map's available start positions.</param>
    /// <param name="mode">The requested assignment mode.</param>
    /// <param name="randomSeed">The shared deterministic random seed.</param>
    /// <returns>A mapping from player identifier to one-based start-position identifier.</returns>
    internal static IReadOnlyDictionary<int, int> Assign(
        IReadOnlyList<MultiplayerLobbyPlayer> players,
        IReadOnlyList<StartPosition> startPositions,
        MultiplayerStartPositionMode mode,
        int randomSeed)
    {
        ArgumentNullException.ThrowIfNull(players);
        ArgumentNullException.ThrowIfNull(startPositions);
        if (!Enum.IsDefined(mode))
        {
            throw new ArgumentOutOfRangeException(nameof(mode));
        }

        MultiplayerLobbyPlayer[] activePlayers = players
            .Where(player => player.PlayerType != MultiplayerLobbyPlayerType.Empty)
            .OrderBy(player => player.SlotId)
            .ToArray();
        if (startPositions.Count > GameRules.MaximumPlayerCount ||
            activePlayers.Length == 0 ||
            activePlayers.Length > startPositions.Count)
        {
            throw new InvalidOperationException(
                "The selected map does not contain enough start positions for the active players.");
        }

        return mode switch
        {
            MultiplayerStartPositionMode.Custom => AssignCustom(activePlayers, startPositions.Count),
            MultiplayerStartPositionMode.Random => AssignRandom(
                activePlayers,
                startPositions.Count,
                randomSeed),
            MultiplayerStartPositionMode.Group => AssignGrouped(
                activePlayers,
                startPositions,
                randomSeed),
            _ => throw new ArgumentOutOfRangeException(nameof(mode)),
        };
    }

    /// <summary>
    /// Uses the unique custom assignments stored in the lobby.
    /// </summary>
    /// <param name="players">The occupied lobby participants.</param>
    /// <param name="startPositionCount">The number of positions supplied by the map.</param>
    /// <returns>The custom player-to-position mapping.</returns>
    private static IReadOnlyDictionary<int, int> AssignCustom(
        IReadOnlyList<MultiplayerLobbyPlayer> players,
        int startPositionCount)
    {
        if (players.Any(player => player.StartPosition > startPositionCount) ||
            players.Select(player => player.StartPosition).Distinct().Count() != players.Count)
        {
            throw new InvalidOperationException("The custom start-position assignments are invalid.");
        }

        return players.ToDictionary(player => player.SlotId, player => player.StartPosition);
    }

    /// <summary>
    /// Assigns a deterministic shuffled subset of all available positions.
    /// </summary>
    /// <param name="players">The occupied lobby participants.</param>
    /// <param name="startPositionCount">The number of positions supplied by the map.</param>
    /// <param name="randomSeed">The shared deterministic random seed.</param>
    /// <returns>The randomized player-to-position mapping.</returns>
    private static IReadOnlyDictionary<int, int> AssignRandom(
        IReadOnlyList<MultiplayerLobbyPlayer> players,
        int startPositionCount,
        int randomSeed)
    {
        int[] shuffledPositions = CreateShuffledPositions(startPositionCount, randomSeed);
        return players
            .Select((player, index) => (player.SlotId, StartPosition: shuffledPositions[index]))
            .ToDictionary(assignment => assignment.SlotId, assignment => assignment.StartPosition);
    }

    /// <summary>
    /// Finds the minimum total squared distance between members of equal teams.
    /// </summary>
    /// <param name="players">The occupied lobby participants.</param>
    /// <param name="startPositions">The positions supplied by the map.</param>
    /// <param name="randomSeed">The shared deterministic random seed used for tie-breaking.</param>
    /// <returns>The grouped player-to-position mapping.</returns>
    private static IReadOnlyDictionary<int, int> AssignGrouped(
        IReadOnlyList<MultiplayerLobbyPlayer> players,
        IReadOnlyList<StartPosition> startPositions,
        int randomSeed)
    {
        int[] candidates = CreateShuffledPositions(startPositions.Count, randomSeed);
        var current = new int[players.Count];
        var best = new int[players.Count];
        var used = new bool[startPositions.Count + 1];
        long bestScore = long.MaxValue;

        SearchGroupedAssignments(
            players,
            startPositions,
            candidates,
            current,
            best,
            used,
            playerIndex: 0,
            currentScore: 0,
            ref bestScore);

        return players
            .Select((player, index) => (player.SlotId, StartPosition: best[index]))
            .ToDictionary(assignment => assignment.SlotId, assignment => assignment.StartPosition);
    }

    /// <summary>
    /// Searches all distinct assignments while pruning candidates worse than the current optimum.
    /// </summary>
    /// <param name="players">The occupied lobby participants.</param>
    /// <param name="startPositions">The positions supplied by the map.</param>
    /// <param name="candidates">The deterministic candidate order.</param>
    /// <param name="current">The partial assignment being evaluated.</param>
    /// <param name="best">The best complete assignment found so far.</param>
    /// <param name="used">The one-based position usage flags.</param>
    /// <param name="playerIndex">The participant currently being assigned.</param>
    /// <param name="currentScore">The accumulated within-team distance score.</param>
    /// <param name="bestScore">The best complete score found so far.</param>
    private static void SearchGroupedAssignments(
        IReadOnlyList<MultiplayerLobbyPlayer> players,
        IReadOnlyList<StartPosition> startPositions,
        IReadOnlyList<int> candidates,
        int[] current,
        int[] best,
        bool[] used,
        int playerIndex,
        long currentScore,
        ref long bestScore)
    {
        if (playerIndex == players.Count)
        {
            bestScore = currentScore;
            current.CopyTo(best, 0);
            return;
        }

        foreach (int candidate in candidates)
        {
            if (used[candidate])
            {
                continue;
            }

            long score = currentScore;
            for (int previousIndex = 0; previousIndex < playerIndex; previousIndex++)
            {
                if (players[previousIndex].TeamId == players[playerIndex].TeamId)
                {
                    score = checked(score + GetSquaredDistance(
                        startPositions[current[previousIndex] - 1],
                        startPositions[candidate - 1]));
                }
            }

            if (score >= bestScore)
            {
                continue;
            }

            current[playerIndex] = candidate;
            used[candidate] = true;
            SearchGroupedAssignments(
                players,
                startPositions,
                candidates,
                current,
                best,
                used,
                playerIndex + 1,
                score,
                ref bestScore);
            used[candidate] = false;
        }
    }

    /// <summary>
    /// Calculates a squared Euclidean distance without floating-point arithmetic.
    /// </summary>
    /// <param name="first">The first map position.</param>
    /// <param name="second">The second map position.</param>
    /// <returns>The squared distance between both positions.</returns>
    private static long GetSquaredDistance(StartPosition first, StartPosition second)
    {
        long deltaX = (long)first.PosX - second.PosX;
        long deltaY = (long)first.PosY - second.PosY;
        return checked(deltaX * deltaX + deltaY * deltaY);
    }

    /// <summary>
    /// Creates a deterministic Fisher-Yates permutation of one-based position identifiers.
    /// </summary>
    /// <param name="count">The number of positions to permute.</param>
    /// <param name="randomSeed">The shared deterministic random seed.</param>
    /// <returns>The shuffled one-based position identifiers.</returns>
    private static int[] CreateShuffledPositions(int count, int randomSeed)
    {
        int[] positions = Enumerable.Range(1, count).ToArray();
        uint state = (uint)randomSeed ^ 0x9E37_79B9u;
        if (state == 0)
        {
            state = 0xA341_316Cu;
        }

        for (int index = positions.Length - 1; index > 0; index--)
        {
            int other = (int)(NextRandom(ref state) % (uint)(index + 1));
            (positions[index], positions[other]) = (positions[other], positions[index]);
        }

        return positions;
    }

    /// <summary>
    /// Advances one deterministic xorshift random state.
    /// </summary>
    /// <param name="state">The random state to advance.</param>
    /// <returns>The next deterministic unsigned value.</returns>
    private static uint NextRandom(ref uint state)
    {
        state ^= state << 13;
        state ^= state >> 17;
        state ^= state << 5;
        return state;
    }
}
