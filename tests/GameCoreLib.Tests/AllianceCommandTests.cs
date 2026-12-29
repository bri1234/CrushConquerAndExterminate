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
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies alliances changing during a match: both sides have to agree, either side can end
/// them, and everything that reads them follows.
/// </summary>
public sealed class AllianceCommandTests
{
    /// <summary>The lobby teams still are where a match's alliances come from.</summary>
    [Fact]
    public void PlayersOnOneTeamStartAllied()
    {
        LockstepGameState state = CreateState(MultiplayerVictoryMode.DeathMatch, (1, 1), (2, 1), (3, 2));

        Assert.True(state.Match.AreAllied(1, 2));
        Assert.True(state.Match.HasDeclaredAlliance(1, 2));
        Assert.False(state.Match.AreAllied(1, 3));
        Assert.False(state.Match.HasDeclaredAlliance(1, 3));
    }

    /// <summary>One declaration is an offer, and only the answer makes it an alliance.</summary>
    [Fact]
    public void AnAllianceNeedsBothPlayers()
    {
        LockstepGameState state = CreateState(MultiplayerVictoryMode.DeathMatch, (1, 1), (2, 2), (3, 3));
        AddGunners(state, 1, 2, 3);

        state.ApplyTick(1, [GameCommand.DeclareAlliance(1, 1, otherPlayerId: 2)]);

        Assert.True(state.Match.HasDeclaredAlliance(1, 2));
        Assert.False(state.Match.HasDeclaredAlliance(2, 1));
        Assert.False(state.Match.AreAllied(1, 2));

        state.ApplyTick(2, [GameCommand.DeclareAlliance(2, 1, otherPlayerId: 1)]);

        Assert.True(state.Match.AreAllied(1, 2));
        Assert.True(state.Match.AreAllied(2, 1));
        Assert.False(state.Match.AreAllied(1, 3));
    }

    /// <summary>Ending an alliance takes both declarations, so renewing it needs both again.</summary>
    [Fact]
    public void EitherPlayerEndsAnAllianceForBoth()
    {
        LockstepGameState state = CreateState(MultiplayerVictoryMode.DeathMatch, (1, 1), (2, 1), (3, 2));
        AddGunners(state, 1, 2, 3);

        state.ApplyTick(1, [GameCommand.EndAlliance(2, 1, otherPlayerId: 1)]);

        Assert.False(state.Match.AreAllied(1, 2));
        Assert.False(state.Match.HasDeclaredAlliance(1, 2));
        Assert.False(state.Match.HasDeclaredAlliance(2, 1));

        state.ApplyTick(2, [GameCommand.DeclareAlliance(1, 1, otherPlayerId: 2)]);

        Assert.False(state.Match.AreAllied(1, 2));
    }

    /// <summary>An offer can be taken back before it has been answered.</summary>
    [Fact]
    public void AnUnansweredOfferCanBeWithdrawn()
    {
        LockstepGameState state = CreateState(MultiplayerVictoryMode.DeathMatch, (1, 1), (2, 2));
        AddGunners(state, 1, 2);

        state.ApplyTick(1, [GameCommand.DeclareAlliance(1, 1, otherPlayerId: 2)]);
        state.ApplyTick(2, [GameCommand.EndAlliance(1, 2, otherPlayerId: 2)]);

        Assert.False(state.Match.HasDeclaredAlliance(1, 2));
    }

    /// <summary>An alliance command must address another player who is still in the match.</summary>
    [Fact]
    public void AllianceCommandsNeedAnotherActivePlayer()
    {
        LockstepGameState state = CreateState(MultiplayerVictoryMode.DeathMatch, (1, 1), (2, 2), (3, 3));
        Vehicle[] gunners = AddGunners(state, 1, 2, 3);
        state.Map.RemoveEntity(gunners[2]);
        state.ApplyTick(1, []);
        Assert.True(state.Match.IsEliminated(3));

        Assert.True(state.IsCommandValid(GameCommand.DeclareAlliance(1, 1, otherPlayerId: 2)));
        Assert.True(state.IsCommandValid(GameCommand.EndAlliance(1, 1, otherPlayerId: 2)));
        Assert.False(state.IsCommandValid(GameCommand.DeclareAlliance(1, 1, otherPlayerId: 1)));
        Assert.False(state.IsCommandValid(GameCommand.DeclareAlliance(1, 1, otherPlayerId: 3)));
        Assert.False(state.IsCommandValid(GameCommand.DeclareAlliance(1, 1, otherPlayerId: 4)));
        Assert.False(state.IsCommandValid(GameCommand.DeclareAlliance(1, 1, otherPlayerId: 0)));
        Assert.False(state.IsCommandValid(GameCommand.DeclareAlliance(3, 1, otherPlayerId: 1)));
    }

    /// <summary>
    /// An explicit attack order may aim at an ally, so without this a new partner would keep
    /// being shot at. Orders against anybody else are not touched.
    /// </summary>
    [Fact]
    public void AnAllianceCancelsAttackOrdersBetweenThePartners()
    {
        LockstepGameState state = CreateState(MultiplayerVictoryMode.DeathMatch, (1, 1), (2, 2), (3, 3));
        Vehicle[] gunners = AddGunners(state, 1, 2, 3);
        state.ApplyTick(1, [
            GameCommand.Attack(1, 1, gunners[0].Id, gunners[1].Id),
            GameCommand.Attack(3, 1, gunners[2].Id, gunners[1].Id),
        ]);
        Assert.Equal(gunners[1].Id, gunners[0].TargetEntityId);

        state.ApplyTick(2, [
            GameCommand.DeclareAlliance(1, 2, otherPlayerId: 2),
            GameCommand.DeclareAlliance(2, 1, otherPlayerId: 1),
        ]);

        Assert.Null(gunners[0].TargetEntityId);
        Assert.Equal(gunners[1].Id, gunners[2].TargetEntityId);
    }

    /// <summary>A forced attack on an ally ends the alliance.</summary>
    [Fact]
    public void AForcedAttackOnAnAllyEndsTheAlliance()
    {
        LockstepGameState state = CreateState(MultiplayerVictoryMode.DeathMatch, (1, 1), (2, 1), (3, 2));
        Vehicle[] gunners = AddGunners(state, 1, 2, 3);

        state.ApplyTick(1, [GameCommand.Attack(1, 1, gunners[0].Id, gunners[1].Id)]);

        Assert.False(state.Match.AreAllied(1, 2));
        Assert.Equal(gunners[1].Id, gunners[0].TargetEntityId);
    }

    /// <summary>An alliance formed during the match wins like one chosen in the lobby.</summary>
    [Fact]
    public void AllyWinAcceptsAnAllianceFormedDuringTheMatch()
    {
        LockstepGameState state = CreateState(MultiplayerVictoryMode.AllyWin, (1, 1), (2, 2), (3, 3));
        Vehicle[] gunners = AddGunners(state, 1, 2, 3);
        state.ApplyTick(1, [
            GameCommand.DeclareAlliance(1, 1, otherPlayerId: 2),
            GameCommand.DeclareAlliance(2, 1, otherPlayerId: 1),
        ]);
        Assert.False(state.Match.IsComplete);

        state.Map.RemoveEntity(gunners[2]);
        state.ApplyTick(2, []);

        Assert.True(state.Match.IsComplete);
        Assert.Equal([1, 2], state.Match.WinningPlayerIds);

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(GameStateSnapshotCodec.Serialize(state));
        Assert.True(restored.Match.IsComplete);
        Assert.Equal(state.Match.WinningTeamId, restored.Match.WinningTeamId);
    }

    /// <summary>Two survivors who are not allied keep fighting under the ally-win rule.</summary>
    [Fact]
    public void AllyWinWaitsWhileTheSurvivorsAreEnemies()
    {
        LockstepGameState state = CreateState(MultiplayerVictoryMode.AllyWin, (1, 1), (2, 1), (3, 2));
        Vehicle[] gunners = AddGunners(state, 1, 2, 3);
        state.ApplyTick(1, [GameCommand.EndAlliance(1, 1, otherPlayerId: 2)]);

        state.Map.RemoveEntity(gunners[2]);
        state.ApplyTick(2, []);

        Assert.False(state.Match.IsComplete);
    }

    /// <summary>A death match still has only one winner, whoever allied along the way.</summary>
    [Fact]
    public void DeathMatchDissolvesAnAllianceFormedDuringTheMatch()
    {
        LockstepGameState state = CreateState(MultiplayerVictoryMode.DeathMatch, (1, 1), (2, 2), (3, 3));
        Vehicle[] gunners = AddGunners(state, 1, 2, 3);
        state.ApplyTick(1, [
            GameCommand.DeclareAlliance(1, 1, otherPlayerId: 2),
            GameCommand.DeclareAlliance(2, 1, otherPlayerId: 1),
        ]);
        Assert.True(state.Match.AreAllied(1, 2));

        state.Map.RemoveEntity(gunners[2]);
        state.ApplyTick(2, []);

        Assert.False(state.Match.IsComplete);
        Assert.False(state.Match.AreAllied(1, 2));
        Assert.False(state.Match.HasDeclaredAlliance(1, 2));
    }

    /// <summary>A death match cannot hold an alliance of everybody who is left.</summary>
    [Fact]
    public void DeathMatchRefusesAnAllianceOfAllSurvivors()
    {
        LockstepGameState deathMatch = CreateState(MultiplayerVictoryMode.DeathMatch, (1, 1), (2, 2), (3, 1));
        AddGunners(deathMatch, 1, 2, 3);
        deathMatch.ApplyTick(1, []);

        Assert.True(deathMatch.Match.CanFormAlliance(1, 2));

        LockstepGameState lastTwo = CreateState(MultiplayerVictoryMode.DeathMatch, (1, 1), (2, 2));
        AddGunners(lastTwo, 1, 2);
        lastTwo.ApplyTick(1, []);

        Assert.False(lastTwo.Match.CanFormAlliance(1, 2));

        LockstepGameState lastAlliance = CreateState(MultiplayerVictoryMode.DeathMatch, (1, 1), (2, 1), (3, 2));
        AddGunners(lastAlliance, 1, 2, 3);
        lastAlliance.ApplyTick(1, [GameCommand.DeclareAlliance(3, 1, otherPlayerId: 2)]);
        lastAlliance.ApplyTick(2, [GameCommand.DeclareAlliance(2, 1, otherPlayerId: 3)]);

        Assert.True(lastAlliance.Match.AreAllied(2, 3));
        Assert.False(lastAlliance.Match.CanFormAlliance(1, 3));

        LockstepGameState allyWin = CreateState(MultiplayerVictoryMode.AllyWin, (1, 1), (2, 2));
        AddGunners(allyWin, 1, 2);
        allyWin.ApplyTick(1, []);

        Assert.True(allyWin.Match.CanFormAlliance(1, 2));
    }

    /// <summary>Declarations are simulation state: they are saved, restored, and hashed.</summary>
    [Fact]
    public void DeclarationsSurviveASnapshotAndChangeTheHash()
    {
        LockstepGameState state = CreateState(MultiplayerVictoryMode.DeathMatch, (1, 1), (2, 2), (3, 3));
        AddGunners(state, 1, 2, 3);
        state.ApplyTick(1, []);
        ulong hashWithoutOffer = GameStateHasher.ComputeFromSnapshot(
            GameStateSnapshotCodec.Serialize(state));
        LockstepGameState twin = GameStateSnapshotCodec.Deserialize(GameStateSnapshotCodec.Serialize(state));

        state.Match.DeclareAlliance(1, 2);

        Assert.NotEqual(hashWithoutOffer, GameStateHasher.Compute(state));
        Assert.Equal(hashWithoutOffer, GameStateHasher.Compute(twin));

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(GameStateSnapshotCodec.Serialize(state));

        Assert.True(restored.Match.HasDeclaredAlliance(1, 2));
        Assert.False(restored.Match.HasDeclaredAlliance(2, 1));
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>
    /// Creates a state with an empty gameplay map and explicit teams.
    /// </summary>
    /// <param name="victoryMode">The selected victory rule.</param>
    /// <param name="players">Player and team identifier pairs.</param>
    /// <returns>The configured state.</returns>
    private static LockstepGameState CreateState(
        MultiplayerVictoryMode victoryMode,
        params (int PlayerId, int TeamId)[] players)
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(
            players.Select(player => player.PlayerId),
            randomSeed: 42);
        state.ConfigureMatch(
            players.ToDictionary(player => player.PlayerId, player => player.TeamId),
            victoryMode);
        return state;
    }

    /// <summary>
    /// Gives each of the players one armed vehicle so that nobody is eliminated at once.
    /// </summary>
    /// <param name="state">The receiving state.</param>
    /// <param name="playerIds">The owners.</param>
    /// <returns>The vehicles in the order of the owners.</returns>
    private static Vehicle[] AddGunners(LockstepGameState state, params int[] playerIds)
    {
        var gunners = new Vehicle[playerIds.Length];
        for (int index = 0; index < playerIds.Length; index++)
        {
            int playerId = playerIds[index];
            var vehicle = new Vehicle(
                FixedVector2.FromPixels(160 + 320 * index, 160),
                maximumHitPoints: 750,
                playerId,
                definitionId: 52,
                spriteId: 226);
            vehicle.RestorePersistentState(new Guid($"00000000-0000-0000-0000-{playerId:D12}"));
            state.Map.AddEntity(vehicle);
            gunners[index] = vehicle;
        }

        return gunners;
    }
}
