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

using GameApp.UI;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies winner headings and final player-statistics rows.
/// </summary>
public sealed class MatchResultDialogViewTests
{
    /// <summary>Names a single winner and transfers every combat statistic.</summary>
    [Fact]
    public void DeathMatchShowsTheWinningPlayerAndStatistics()
    {
        LockstepGameState state = CreateState(
            MultiplayerVictoryMode.DeathMatch,
            (1, 1, "Alice"),
            (2, 2, "Bob"));
        state.Production.Players[1].RestoreCombatRecord(5, 2, 1, 0);
        state.Production.Players[1].AddResources(750);
        state.Production.Players[2].RestoreCombatRecord(3, 6, 0, 2);
        AddUnit(state.Map, playerId: 1, pixelX: 160);
        state.ApplyTick(1, []);

        MatchResultDialogView view = MatchResultDialogView.Create(
            state,
            CreateLobbyPlayers((1, 1, "Alice"), (2, 2, "Bob")));

        Assert.Equal("Alice wins", view.Title);
        Assert.Empty(view.Subtitle);
        Assert.Collection(
            view.Players,
            alice =>
            {
                Assert.Equal("Alice", alice.PlayerName);
                Assert.True(alice.IsWinner);
                Assert.Equal(5, alice.Kills);
                Assert.Equal(2, alice.Losses);
                Assert.Equal(1, alice.FriendlyFireKills);
                Assert.Equal(0, alice.CrushedLosses);
                Assert.Equal(750, alice.EarnedResources);
                Assert.Equal(6, alice.RankIndex);
                Assert.Equal("5. War Hero", alice.RankName);
            },
            bob =>
            {
                Assert.Equal("Bob", bob.PlayerName);
                Assert.False(bob.IsWinner);
                Assert.Equal(3, bob.Kills);
                Assert.Equal(6, bob.Losses);
                Assert.Equal(2, bob.CrushedLosses);
                Assert.Equal(1, bob.RankIndex);
                Assert.Equal("10. Pacifist", bob.RankName);
            });
    }

    /// <summary>Names the winning alliance and lists all surviving members.</summary>
    [Fact]
    public void AllyWinShowsTheWinningAllianceAndMembers()
    {
        LockstepGameState state = CreateState(
            MultiplayerVictoryMode.AllyWin,
            (1, 1, "Alice"),
            (2, 1, "Bob"),
            (3, 2, "CPU 3"));
        AddUnit(state.Map, playerId: 1, pixelX: 160);
        AddUnit(state.Map, playerId: 2, pixelX: 320);
        state.ApplyTick(1, []);

        MatchResultDialogView view = MatchResultDialogView.Create(
            state,
            CreateLobbyPlayers(
                (1, 1, "Alice"),
                (2, 1, "Bob"),
                (3, 2, "CPU 3")));

        Assert.Equal("Alliance 1 wins", view.Title);
        Assert.Equal("Alice, Bob", view.Subtitle);
        Assert.Equal([1, 2], view.Players.Where(player => player.IsWinner).Select(player => player.PlayerId));
    }

    /// <summary>Creates an empty configured state for the supplied lobby participants.</summary>
    /// <param name="victoryMode">The selected victory rule.</param>
    /// <param name="players">Player identifiers, teams, and names.</param>
    /// <returns>The configured state.</returns>
    private static LockstepGameState CreateState(
        MultiplayerVictoryMode victoryMode,
        params (int PlayerId, int TeamId, string Name)[] players)
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(
            players.Select(player => player.PlayerId),
            randomSeed: 42);
        state.ConfigureMatch(
            players.ToDictionary(player => player.PlayerId, player => player.TeamId),
            victoryMode);
        state.AttachGameplayMap(new GameMap(40, 40));
        return state;
    }

    /// <summary>Creates lobby display rows for the supplied participants.</summary>
    /// <param name="players">Player identifiers, teams, and names.</param>
    /// <returns>The occupied lobby rows.</returns>
    private static MultiplayerLobbyPlayer[] CreateLobbyPlayers(
        params (int PlayerId, int TeamId, string Name)[] players) =>
        players.Select(player => new MultiplayerLobbyPlayer(
            player.PlayerId,
            MultiplayerLobbyPlayerType.Human,
            player.TeamId,
            GameSpriteFaction.Remnants,
            colorIndex: player.PlayerId - 1,
            player.Name,
            isConnected: true)).ToArray();

    /// <summary>Adds one surviving armed unit for a player.</summary>
    /// <param name="map">The receiving map.</param>
    /// <param name="playerId">The owner identifier.</param>
    /// <param name="pixelX">The horizontal position.</param>
    private static void AddUnit(GameMap map, int playerId, int pixelX)
    {
        var unit = new Vehicle(
            FixedVector2.FromPixels(pixelX, 160),
            maximumHitPoints: 750,
            playerId,
            definitionId: 52,
            spriteId: 226);
        unit.RestorePersistentState(new Guid($"00000000-0000-0000-0000-{playerId:D12}"));
        map.AddEntity(unit);
    }
}
