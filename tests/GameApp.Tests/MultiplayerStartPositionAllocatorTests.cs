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
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies deterministic multiplayer start-position assignment modes.
/// </summary>
public sealed class MultiplayerStartPositionAllocatorTests
{
    /// <summary>
    /// Uses each occupied participant's configured position in custom mode.
    /// </summary>
    [Fact]
    public void CustomModeUsesLobbyAssignments()
    {
        MultiplayerLobbyPlayer[] players =
        [
            CreatePlayer(1, teamId: 1, startPosition: 3),
            CreatePlayer(2, teamId: 2, startPosition: 1),
        ];

        IReadOnlyDictionary<int, int> assignments = MultiplayerStartPositionAllocator.Assign(
            players,
            CreatePositions(4),
            MultiplayerStartPositionMode.Custom,
            randomSeed: 7);

        Assert.Equal(3, assignments[1]);
        Assert.Equal(1, assignments[2]);
    }

    /// <summary>
    /// Produces an equal unique random assignment on peers using the same seed.
    /// </summary>
    [Fact]
    public void RandomModeIsDeterministicAndUnique()
    {
        MultiplayerLobbyPlayer[] players =
        [
            CreatePlayer(1, teamId: 1, startPosition: 1),
            CreatePlayer(2, teamId: 2, startPosition: 2),
            CreatePlayer(3, teamId: 3, startPosition: 3),
        ];

        IReadOnlyDictionary<int, int> first = MultiplayerStartPositionAllocator.Assign(
            players,
            CreatePositions(8),
            MultiplayerStartPositionMode.Random,
            randomSeed: 1234);
        IReadOnlyDictionary<int, int> second = MultiplayerStartPositionAllocator.Assign(
            players,
            CreatePositions(8),
            MultiplayerStartPositionMode.Random,
            randomSeed: 1234);

        Assert.Equal(first.OrderBy(assignment => assignment.Key), second.OrderBy(assignment => assignment.Key));
        Assert.Equal(players.Length, first.Values.Distinct().Count());
    }

    /// <summary>
    /// Places members of equal teams in the two closest available position pairs.
    /// </summary>
    [Fact]
    public void GroupModeMinimizesDistancesWithinTeams()
    {
        MultiplayerLobbyPlayer[] players =
        [
            CreatePlayer(1, teamId: 1, startPosition: 1),
            CreatePlayer(2, teamId: 1, startPosition: 2),
            CreatePlayer(3, teamId: 2, startPosition: 3),
            CreatePlayer(4, teamId: 2, startPosition: 4),
        ];
        StartPosition[] positions =
        [
            new() { PosX = 0, PosY = 0 },
            new() { PosX = 10, PosY = 0 },
            new() { PosX = 1000, PosY = 0 },
            new() { PosX = 1010, PosY = 0 },
        ];

        IReadOnlyDictionary<int, int> assignments = MultiplayerStartPositionAllocator.Assign(
            players,
            positions,
            MultiplayerStartPositionMode.Group,
            randomSeed: 55);

        Assert.Equal(10, GetDistance(positions, assignments[1], assignments[2]));
        Assert.Equal(10, GetDistance(positions, assignments[3], assignments[4]));
    }

    /// <summary>
    /// Creates one occupied lobby participant.
    /// </summary>
    /// <param name="slotId">The one-based lobby slot.</param>
    /// <param name="teamId">The one-based team identifier.</param>
    /// <param name="startPosition">The one-based custom start position.</param>
    /// <returns>The initialized participant.</returns>
    private static MultiplayerLobbyPlayer CreatePlayer(
        int slotId,
        int teamId,
        int startPosition) =>
        new(
            slotId,
            MultiplayerLobbyPlayerType.Ai,
            teamId,
            GameSpriteFaction.Remnants,
            colorIndex: slotId - 1,
            playerName: $"CPU {slotId}",
            isConnected: true,
            startPosition: startPosition);

    /// <summary>
    /// Creates horizontally distributed map start positions.
    /// </summary>
    /// <param name="count">The number of positions to create.</param>
    /// <returns>The generated positions.</returns>
    private static StartPosition[] CreatePositions(int count) =>
        Enumerable.Range(0, count)
            .Select(index => new StartPosition { PosX = index * 100, PosY = 0 })
            .ToArray();

    /// <summary>
    /// Calculates the absolute horizontal distance between two assigned positions.
    /// </summary>
    /// <param name="positions">The available map positions.</param>
    /// <param name="first">The first one-based position identifier.</param>
    /// <param name="second">The second one-based position identifier.</param>
    /// <returns>The horizontal distance in pixels.</returns>
    private static int GetDistance(
        IReadOnlyList<StartPosition> positions,
        int first,
        int second) =>
        Math.Abs(positions[first - 1].PosX - positions[second - 1].PosX);
}
