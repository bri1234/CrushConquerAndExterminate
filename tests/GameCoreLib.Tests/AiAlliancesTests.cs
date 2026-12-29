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
using GameCoreLib.Ai.Support;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies how computer players answer the alliance offers of other players.
/// </summary>
public sealed class AiAlliancesTests
{
    /// <summary>The computer player that receives the offers.</summary>
    private const int ComputerPlayerId = 2;

    /// <summary>
    /// Shows an open offer to the addressed player and accepts it while an enemy remains.
    /// </summary>
    [Fact]
    public void AnOfferIsSeenAndAcceptedWhileAnEnemyRemains()
    {
        LockstepGameState state = CreateState(playerCount: 3);
        state.ApplyTick(1, [GameCommand.DeclareAlliance(1, 1, ComputerPlayerId)]);

        AiWorldView world = AiTestScenario.CreateWorldView(state, ComputerPlayerId);
        AiPlayerObservation offeringPlayer = world.Players.Single(player => player.PlayerId == 1);
        Assert.True(offeringPlayer.HasOfferedAlliance);
        Assert.False(offeringPlayer.IsAllianceDeclared);
        Assert.Equal(AiPlayerRelationship.Enemy, offeringPlayer.Relationship);

        (AiCommandIssuer issuer, List<GameCommand> accepted) = AiTestScenario.CreateIssuer(state, ComputerPlayerId);
        AiAlliances.AnswerOffers(world, issuer);

        GameCommand answer = Assert.Single(accepted);
        Assert.Equal(GameCommandKind.DeclareAlliance, answer.Kind);
        Assert.Equal(1, answer.DefinitionId);

        state.ApplyTick(2, accepted);
        Assert.True(state.Match.AreAllied(1, ComputerPlayerId));
        AiWorldView alliedWorld = AiTestScenario.CreateWorldView(state, ComputerPlayerId);
        Assert.Equal(AiPlayerRelationship.Allied, alliedWorld.GetRelationship(1));
    }

    /// <summary>
    /// Refuses an alliance of the last two survivors of a death match, which would not last.
    /// </summary>
    [Fact]
    public void AnAllianceThatWouldNotLastIsRefused()
    {
        LockstepGameState state = CreateState(playerCount: 2);
        state.ApplyTick(1, [GameCommand.DeclareAlliance(1, 1, ComputerPlayerId)]);

        AiWorldView world = AiTestScenario.CreateWorldView(state, ComputerPlayerId);
        AiPlayerObservation offeringPlayer = world.Players.Single(player => player.PlayerId == 1);

        Assert.True(offeringPlayer.HasOfferedAlliance);
        Assert.False(offeringPlayer.CanFormAlliance);
        Assert.False(AiAlliances.ShouldAccept(world, offeringPlayer));
    }

    /// <summary>
    /// Refuses an offer that would leave the computer player without any enemy.
    /// </summary>
    /// <remarks>
    /// In a match won by an alliance, allying with every computer player would otherwise end the
    /// match at once.
    /// </remarks>
    [Fact]
    public void AnOfferThatLeavesNoEnemyIsRefused()
    {
        LockstepGameState state = CreateState(playerCount: 3);
        state.ConfigureMatch(
            new Dictionary<int, int> { [1] = 1, [2] = 2, [3] = 2 },
            MultiplayerVictoryMode.AllyWin);
        state.ApplyTick(1, [GameCommand.DeclareAlliance(1, 1, ComputerPlayerId)]);

        AiWorldView world = AiTestScenario.CreateWorldView(state, ComputerPlayerId);
        AiPlayerObservation offeringPlayer = world.Players.Single(player => player.PlayerId == 1);

        Assert.True(offeringPlayer.CanFormAlliance);
        Assert.False(AiAlliances.ShouldAccept(world, offeringPlayer));
    }

    /// <summary>
    /// Leaves a standing alliance alone and answers nobody who has not offered one.
    /// </summary>
    [Fact]
    public void NothingIsSentWithoutAnOpenOffer()
    {
        LockstepGameState state = CreateState(playerCount: 3);
        state.ConfigureMatch(
            new Dictionary<int, int> { [1] = 1, [2] = 1, [3] = 3 },
            MultiplayerVictoryMode.AllyWin);

        AiWorldView world = AiTestScenario.CreateWorldView(state, ComputerPlayerId);
        (AiCommandIssuer issuer, List<GameCommand> accepted) = AiTestScenario.CreateIssuer(state, ComputerPlayerId);
        AiAlliances.AnswerOffers(world, issuer);

        Assert.Empty(accepted);
        Assert.True(world.Players.Single(player => player.PlayerId == 1).IsAllianceDeclared);
    }

    /// <summary>
    /// Reports alliances between two other players, which the lobby teams no longer describe.
    /// </summary>
    [Fact]
    public void AlliancesBetweenOtherPlayersAreVisible()
    {
        LockstepGameState state = CreateState(playerCount: 3);
        state.ApplyTick(1,
        [
            GameCommand.DeclareAlliance(1, 1, 3),
            GameCommand.DeclareAlliance(3, 1, 1),
        ]);

        AiWorldView world = AiTestScenario.CreateWorldView(state, ComputerPlayerId);

        Assert.True(world.AreAllied(1, 3));
        Assert.False(world.AreAllied(1, ComputerPlayerId));
        Assert.True(world.AreAllied(3, 3));
    }

    /// <summary>
    /// Creates a match in which every player owns one unit and therefore survives the first tick.
    /// </summary>
    /// <param name="playerCount">The number of players.</param>
    /// <returns>The prepared state.</returns>
    private static LockstepGameState CreateState(int playerCount)
    {
        LockstepGameState state = AiTestScenario.CreateState(playerCount);
        for (int playerId = 1; playerId <= playerCount; playerId++)
        {
            AiTestScenario.AddInfantry(
                state.Map,
                AiTestScenario.InfantryDefinitionId,
                playerId,
                8 * playerId,
                8,
                playerId);
        }

        return state;
    }
}
