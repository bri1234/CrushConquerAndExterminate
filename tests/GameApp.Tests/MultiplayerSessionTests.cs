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

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using GameApp.Multiplayer;
using GameApp.Networking;
using GameApp.Saves;
using GameApp.Simulation;
using GameCoreLib.Entity;
using GameCoreLib.Ai;
using GameCoreLib.Enums;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Map;
using GameCoreLib.Navigation;
using GameCoreLib.Numerics;
using GameCoreLib.SpriteFiles;
using GameCoreLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies the complete localhost LiteNetLib lockstep and recovery path.
/// </summary>
[Trait("Category", "LongRunning")]
public sealed class MultiplayerSessionTests
{
    /// <summary>
    /// Disconnects a client before lobby use when the selected map content differs.
    /// </summary>
    [Fact]
    public void SelectedMapFingerprintMismatchIsRejected()
    {
        int port = ReserveUdpPort();
        string[] mapNames = ["MLTI_01"];
        using MultiplayerSession host = MultiplayerSession.StartHost(
            port,
            "Host Player",
            mapNames,
            [new MultiplayerMapIdentity("MLTI_01", 1)]);
        using MultiplayerSession client = MultiplayerSession.StartClient(
            IPAddress.Loopback.ToString(),
            port,
            "Client Player",
            mapNames,
            [new MultiplayerMapIdentity("MLTI_01", 2)]);

        PumpUntil(
            () => client.Phase == MultiplayerSessionPhase.Disconnected,
            host,
            client,
            advanceSimulation: false);

        Assert.Contains("differs", client.StatusText, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Starts the command-line debug match with one Human and one AI participant.
    /// </summary>
    [Fact]
    public void DebugMatchStartsImmediatelyWithOneAi()
    {
        int port = ReserveUdpPort();
        using MultiplayerSession host = MultiplayerSession.StartHost(
            port,
            "Debug Player",
            ["MLTI_01", "MLTI_02", "MLTI_03"]);
        host.ChangeMatchOption(MultiplayerMatchOption.Resources, direction: 1);
        int startingResources = host.MatchOptions.Resources;

        host.StartDebugMatchWithAi();

        Assert.Equal(MultiplayerSessionPhase.Playing, host.Phase);
        Assert.Equal("MLTI_02", host.MatchOptions.MapSelection);
        Assert.Equal(GameSpriteFaction.Mechanoids, host.HostFaction);
        Assert.Equal(
            2,
            host.LobbyPlayers.Count(
                player => player.PlayerType != MultiplayerLobbyPlayerType.Empty));
        Assert.Single(
            host.LobbyPlayers,
            player => player.PlayerType == MultiplayerLobbyPlayerType.Ai);
        Assert.NotNull(host.State);
        Assert.Empty(host.State.Map.Entities);
        Assert.Equal(2, host.State.Production.Players.Count);
        Assert.All(
            host.State.Production.Players.Values,
            player => Assert.Equal(startingResources, player.Resources));

        GameLevel level = CreateLevelWithStartPositions();
        host.AttachGameplayLevel(level);

        Assert.Equal(2, level.Players.Count);
        Assert.Equal(8, level.Map.Entities.Count);
        Assert.All(host.State.Production.Players.Keys, playerId =>
            Assert.Contains(level.Players, player => player.Id == playerId));
    }

    /// <summary>Starts a regular or debug match after restoring an AI implementation that was removed.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RestoredRemovedBotDoesNotPreventMatchStart(bool debugStart)
    {
        using MultiplayerSession host = MultiplayerSession.StartHost(
            ReserveUdpPort(), "Host", ["MLTI_02"]);
        MultiplayerLobbySlotDefaults[] slots = Enumerable.Range(0, GameRules.MaximumPlayerCount)
            .Select(index => index == 1
                ? new MultiplayerLobbySlotDefaults(MultiplayerLobbyPlayerType.Ai,
                    AiSelection: new PlayerAiSelection("basic", "obsolete-preset"))
                : new MultiplayerLobbySlotDefaults())
            .ToArray();
        host.RestoreLobbyDefaults(slots, new MultiplayerMatchOptions { MapSelection = "MLTI_02" });

        if (debugStart)
        {
            host.StartDebugMatchWithAi();
        }
        else
        {
            host.StartGame();
        }
        host.AttachGameplayLevel(CreateLevelWithStartPositions());

        Assert.Equal(MultiplayerSessionPhase.Playing, host.Phase);
        Assert.Equal(PlayerAiSelection.LegacyDefaultFactoryId, host.LobbyPlayers[1].AiSelection?.FactoryId);
        Assert.Null(host.LobbyPlayers[1].AiSelection?.ConfigurationId);
        Assert.NotNull(host.State);
        Assert.NotEmpty(host.State.Map.Entities);
    }

    /// <summary>
    /// Applies the lobby oil-deposit option when the gameplay map is attached.
    /// </summary>
    [Fact]
    public void OilDepositOptionInitializesGameplaySources()
    {
        int port = ReserveUdpPort();
        using MultiplayerSession host = MultiplayerSession.StartHost(
            port,
            "Debug Player",
            ["MLTI_01", "MLTI_02", "MLTI_03"]);
        host.ChangeMatchOption(MultiplayerMatchOption.OilDeposits, direction: -1);
        host.StartDebugMatchWithAi();
        GameLevel level = CreateLevelWithStartPositions();
        var source = new OilPatch(FixedVector2.FromPixels(1600, 1600), ownerId: 0, spriteId: 16);
        level.Map.AddEntity(source);

        host.AttachGameplayLevel(level);

        Assert.Equal(MultiplayerOilDeposits.Low, host.MatchOptions.OilDeposits);
        Assert.Equal(OilPatch.LowOilContent, source.OilContent);
        Assert.False(source.IsOilUnlimited);
    }

    /// <summary>
    /// Stops a moving AI unit when the sole human host opens the synchronized popup.
    /// </summary>
    [Fact]
    public void HostPopupPauseStopsAiMovement()
    {
        int port = ReserveUdpPort();
        using MultiplayerSession host = MultiplayerSession.StartHost(
            port,
            "Debug Player",
            ["MLTI_01", "MLTI_02", "MLTI_03"]);
        host.StartDebugMatchWithAi();
        host.AttachGameplayLevel(CreateLevelWithStartPositions());

        int aiPlayerId = host.LobbyPlayers.Single(
            player => player.PlayerType == MultiplayerLobbyPlayerType.Ai).SlotId;
        Vehicle aiVehicle = host.State!.Map.Entities
            .OfType<Vehicle>()
            .First(vehicle => vehicle.OwnerId == aiPlayerId);
        FixedVector2 initialPosition = aiVehicle.Position;
        var moveCommand = new GameCommand(
            aiPlayerId,
            sequence: 1,
            aiVehicle.Id,
            FixedVector2.FromPixels(
                (int)initialPosition.X.ToSingle() + 320,
                (int)initialPosition.Y.ToSingle()));
        host.State.ApplyTick(host.State.CurrentTick + 1, [moveCommand]);
        for (int index = 0;
             index < GameRules.TicksPerSecond && aiVehicle.Position == initialPosition;
             index++)
        {
            host.State.ApplyTick(host.State.CurrentTick + 1, []);
        }

        Assert.NotEqual(initialPosition, aiVehicle.Position);

        host.RequestMatchPause(isPaused: true);
        FixedVector2 pausedPosition = aiVehicle.Position;
        int pausedTick = host.State.CurrentTick;
        for (int index = 0; index < GameRules.TicksPerSecond; index++)
        {
            host.Update(TimeSpan.FromSeconds(1d / GameRules.TicksPerSecond));
        }

        Assert.True(host.IsMatchPaused);
        Assert.Equal(host.LocalPlayerId, host.PausedByPlayerId);
        Assert.Equal(pausedTick, host.State.CurrentTick);
        Assert.Equal(pausedPosition, aiVehicle.Position);
    }

    /// <summary>
    /// Applies custom Human and AI start-position selections when attaching the gameplay map.
    /// </summary>
    [Fact]
    public void CustomStartPositionsDetermineStartingForceLocations()
    {
        int port = ReserveUdpPort();
        using MultiplayerSession host = MultiplayerSession.StartHost(port, "Host Player");
        host.CycleLobbyValue(2, MultiplayerLobbyField.Control, 1);
        host.CycleLobbyValue(1, MultiplayerLobbyField.StartPosition, 1);
        host.ChangeMatchOption(MultiplayerMatchOption.StartPositions, -1);

        host.StartGame();
        host.AttachGameplayLevel(CreateLevelWithStartPositions());

        Assert.NotNull(host.State);
        Vehicle humanHeadquarters = host.State.Map.Entities
            .OfType<Vehicle>()
            .Single(vehicle => vehicle.OwnerId == 1 && vehicle.DefinitionId is >= 42 and <= 44);
        Vehicle aiHeadquarters = host.State.Map.Entities
            .OfType<Vehicle>()
            .Single(vehicle => vehicle.OwnerId == 2 && vehicle.DefinitionId is >= 42 and <= 44);
        Assert.Equal(960f, humanHeadquarters.Position.X.ToSingle());
        Assert.Equal(320f, aiHeadquarters.Position.X.ToSingle());
        Assert.Equal(960, host.LocalStartPosition?.PosX);
        Assert.Equal(320, host.LocalStartPosition?.PosY);
    }

    /// <summary>
    /// Keeps the other orders of a group when the state refuses one of them.
    /// </summary>
    /// <remarks>
    /// The interface selects by ownership, not by what each unit happens to be busy with, so a
    /// group order regularly carries one the simulation declines. Stopping a tanker that is
    /// docking is the everyday case, and it is declined on purpose. That single order is
    /// dropped; the ones beside it still have to arrive, and the match must not notice at all.
    /// </remarks>
    [Fact]
    public void RefusedOrderInAGroupDoesNotCostTheOtherUnitsTheirs()
    {
        int port = ReserveUdpPort();
        using MultiplayerSession host = MultiplayerSession.StartHost(port, "Host Player");
        host.CycleLobbyValue(2, MultiplayerLobbyField.Control, 1);
        host.StartGame();
        host.AttachGameplayLevel(CreateLevelWithStartPositions());

        Assert.NotNull(host.State);
        Vehicle headquarters = FindHeadquarters(host.State, ownerId: 1);

        // Far enough that the unit is still under way when the stop arrives, so the stop is
        // what ends the movement rather than the destination being reached.
        var destination = FixedVector2.FromPixels(
            (int)headquarters.Position.X.ToSingle() + 1024,
            (int)headquarters.Position.Y.ToSingle());

        host.Commands?.SubmitMoves([
            new UnitMoveTarget(headquarters.Id, destination),
            new UnitMoveTarget(Guid.NewGuid(), destination),
        ]);
        for (int tick = 0;
             tick < GameRules.TicksPerSecond * 2 && headquarters.Velocity == FixedVector2.Zero;
             tick++)
        {
            AdvanceHostTicks(host, 1);
        }

        Assert.NotEqual(FixedVector2.Zero, headquarters.Velocity);

        // One identifier the state cannot act on any more, the way a selection holds a unit
        // that just died or a tanker that is docking.
        host.Commands?.SubmitMovementStops([headquarters.Id, Guid.NewGuid()]);
        AdvanceHostTicks(host, 2);

        Assert.Equal(MultiplayerSessionPhase.Playing, host.Phase);
        Assert.Equal(FixedVector2.Zero, headquarters.Velocity);
        Assert.Equal(headquarters.Position, headquarters.Destination);
    }

    /// <summary>
    /// Keeps a client in the match when its order no longer fits the host's state.
    /// </summary>
    /// <remarks>
    /// A client chooses its orders against the state of one round trip ago, so the host
    /// regularly receives one whose target has died in the meantime. That is ordinary timing
    /// rather than a protocol violation, and answering it with a disconnect would cost the
    /// player the match over a click that was correct when they made it. The command stream
    /// has to survive it too: whatever the client sends next must still be accepted.
    /// </remarks>
    [Fact]
    public void ClientKeepsTheMatchWhenAnOrderNoLongerFitsTheHostState()
    {
        int port = ReserveUdpPort();
        using MultiplayerSession host = MultiplayerSession.StartHost(port, "Host Player");
        using MultiplayerSession client = MultiplayerSession.StartClient(
            IPAddress.Loopback.ToString(),
            port,
            "Client Player");

        PumpUntil(
            () => host.Phase == MultiplayerSessionPhase.Lobby &&
                client.Phase == MultiplayerSessionPhase.Lobby,
            host,
            client,
            advanceSimulation: false);
        PumpUntil(() => host.CanStartGame, host, client, advanceSimulation: false);
        host.StartGame();
        PumpUntil(
            () => client.Phase == MultiplayerSessionPhase.Playing,
            host,
            client,
            advanceSimulation: false);

        host.AttachGameplayLevel(CreateLevelWithStartPositions());
        client.AttachGameplayLevel(CreateLevelWithStartPositions());

        Assert.NotNull(host.State);
        Vehicle clientHeadquarters = FindHeadquarters(host.State, ownerId: 2);
        client.Commands?.SubmitMovementStops([Guid.NewGuid()]);

        int refusedAtTick = host.State.CurrentTick;
        PumpUntil(
            () => host.State?.CurrentTick > refusedAtTick + GameRules.TicksPerSecond,
            host,
            client,
            advanceSimulation: true);

        Assert.Equal(MultiplayerSessionPhase.Playing, host.Phase);
        Assert.Equal(MultiplayerSessionPhase.Playing, client.Phase);

        // The refused command still consumed its sequence number, so the next one has to be
        // accepted on its own merits instead of being read as a replay.
        client.Commands?.SubmitMoves([
            new UnitMoveTarget(
                clientHeadquarters.Id,
                FixedVector2.FromPixels(
                    (int)clientHeadquarters.Position.X.ToSingle() + 128,
                    (int)clientHeadquarters.Position.Y.ToSingle())),
        ]);
        PumpUntil(
            () => clientHeadquarters.Velocity != FixedVector2.Zero,
            host,
            client,
            advanceSimulation: true);

        PumpUntil(
            () => host.State?.CurrentTick == client.State?.CurrentTick,
            host,
            client,
            advanceSimulation: false);
        Assert.Equal(GameStateHasher.Compute(host.State!), GameStateHasher.Compute(client.State!));

        client.Dispose();
        PumpHostUntil(() => host.Phase == MultiplayerSessionPhase.Disconnected, host);
    }

    /// <summary>
    /// Runs alliances and messages between two real endpoints: offer, answer, end, and a line in
    /// both directions, with both simulations still agreeing afterwards.
    /// </summary>
    [Fact]
    public void TwoHumansFormAnAllianceAndExchangeMessages()
    {
        int port = ReserveUdpPort();
        using MultiplayerSession host = MultiplayerSession.StartHost(port, "Host Player");
        using MultiplayerSession client = MultiplayerSession.StartClient(
            IPAddress.Loopback.ToString(),
            port,
            "Client Player");

        PumpUntil(
            () => host.Phase == MultiplayerSessionPhase.Lobby &&
                client.Phase == MultiplayerSessionPhase.Lobby,
            host,
            client,
            advanceSimulation: false);

        // A third player keeps the death match from dissolving the alliance of the last two.
        host.CycleLobbyValue(3, MultiplayerLobbyField.Control, 1);
        PumpUntil(() => host.CanStartGame, host, client, advanceSimulation: false);
        host.StartGame();
        PumpUntil(
            () => client.Phase == MultiplayerSessionPhase.Playing,
            host,
            client,
            advanceSimulation: false);
        host.AttachGameplayLevel(CreateLevelWithStartPositions());
        client.AttachGameplayLevel(CreateLevelWithStartPositions());

        Assert.True(host.CanSendMessages);
        Assert.True(client.CanSendMessages);
        Assert.Equal("Client Player", host.RemotePlayerName);
        Assert.Equal("Host Player", client.RemotePlayerName);

        string? received = null;
        client.SendChatMessage("hello from the client");
        PumpUntil(() => host.TryTakeChatMessage(out received), host, client, advanceSimulation: false);
        Assert.Equal("hello from the client", received);

        host.SendChatMessage("hello from the host");
        PumpUntil(() => client.TryTakeChatMessage(out received), host, client, advanceSimulation: false);
        Assert.Equal("hello from the host", received);

        int hostId = host.LocalPlayerId;
        int clientId = client.LocalPlayerId;
        Assert.False(host.State!.Match.AreAllied(hostId, clientId));

        host.Commands?.SubmitAllianceDeclaration(clientId);
        PumpUntil(
            () => client.State?.Match.HasDeclaredAlliance(hostId, clientId) == true,
            host,
            client,
            advanceSimulation: true);
        Assert.False(client.State!.Match.AreAllied(hostId, clientId));

        client.Commands?.SubmitAllianceDeclaration(hostId);
        PumpUntil(
            () => host.State?.Match.AreAllied(hostId, clientId) == true &&
                client.State?.Match.AreAllied(hostId, clientId) == true,
            host,
            client,
            advanceSimulation: true);

        client.Commands?.SubmitAllianceEnd(hostId);
        PumpUntil(
            () => host.State?.Match.AreAllied(hostId, clientId) == false &&
                client.State?.Match.AreAllied(hostId, clientId) == false,
            host,
            client,
            advanceSimulation: true);

        PumpUntil(
            () => host.State?.CurrentTick == client.State?.CurrentTick,
            host,
            client,
            advanceSimulation: false);
        Assert.Equal(GameStateHasher.Compute(host.State!), GameStateHasher.Compute(client.State!));
    }

    /// <summary>
    /// Advances a host endpoint by an exact number of simulation ticks.
    /// </summary>
    /// <param name="host">The host endpoint.</param>
    /// <param name="ticks">The number of ticks to advance.</param>
    /// <remarks>
    /// Feeding exactly one tick of elapsed time per call keeps the advance deterministic, which
    /// a wall-clock pump is not: a unit that is meant to be still travelling must not depend on
    /// how many iterations the test machine managed in a second.
    /// </remarks>
    private static void AdvanceHostTicks(MultiplayerSession host, int ticks)
    {
        var tickTime = TimeSpan.FromSeconds(1d / GameRules.TicksPerSecond);
        for (int index = 0; index < ticks; index++)
        {
            host.Update(tickTime);
        }
    }

    /// <summary>
    /// Finds the mobile headquarters of one player's starting force.
    /// </summary>
    /// <param name="state">The running match state.</param>
    /// <param name="ownerId">The owning player's lobby slot.</param>
    /// <returns>The player's mobile headquarters.</returns>
    private static Vehicle FindHeadquarters(LockstepGameState state, int ownerId) =>
        state.Map.Entities
            .OfType<Vehicle>()
            .Single(vehicle => vehicle.OwnerId == ownerId && vehicle.DefinitionId is >= 42 and <= 44);

    /// <summary>
    /// Verifies that a resumed match waits for its human participant and then continues.
    /// </summary>
    /// <remarks>
    /// A save records which slot a person controlled, and their units carry that slot
    /// identifier. The returning player therefore has to come back into exactly that slot, and
    /// the match must not advance a single tick before they are there.
    /// </remarks>
    [Fact]
    public void ResumedMatchWaitsForTheSavedHumanAndContinues()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "cce-resume-lobby-" + Guid.NewGuid().ToString("N"));
        try
        {
            GameSaveDocument document = PlayAndSaveTwoHumanMatch(new GameSaveStore(directory));
            document = document with
            {
                Header = document.Header with
                {
                    Speed = SimulationSpeed.Double
                }
            };
            int savedClientSlot = document.Header.ClientSlot;
            int savedTick = document.Header.CurrentTick;

            int port = ReserveUdpPort();
            using MultiplayerSession host = MultiplayerSession.StartHost(
                port,
                "Host Player",
                [document.Header.MapSelection]);
            host.LoadSave(document, CreateLevelWithStartPositions());

            Assert.Equal(MultiplayerSessionPhase.Lobby, host.Phase);
            Assert.True(host.IsResumePending);
            Assert.True(host.IsWaitingForResumingClient);

            // Nothing may move while the match waits for the person who owns half of it.
            PumpHostFor(host, TimeSpan.FromMilliseconds(300));
            Assert.Equal(savedTick, host.State!.CurrentTick);

            using MultiplayerSession client = MultiplayerSession.StartClient(
                IPAddress.Loopback.ToString(),
                port,
                "Client Player",
                [document.Header.MapSelection]);
            PumpUntil(
                () => !host.IsWaitingForResumingClient,
                host,
                client,
                advanceSimulation: false);

            Assert.Equal(savedClientSlot, host.ClientSlot);
            Assert.Equal(savedTick, host.State.CurrentTick);

            host.StartResumedMatch();
            PumpUntil(
                () => client.Phase == MultiplayerSessionPhase.Playing && client.MatchSpeed == SimulationSpeed.Double,
                host,
                client,
                advanceSimulation: false);

            // The match screen attaches the level when it is entered.
            client.EnsureGameplayLevel(CreateLevelWithStartPositions());

            Assert.Equal(savedTick, client.State!.CurrentTick);
            Assert.Equal(SimulationSpeed.Double, host.MatchSpeed);
            Assert.Equal(SimulationSpeed.Double, client.MatchSpeed);
            Assert.Equal(
                GameStateHasher.Compute(host.State),
                GameStateHasher.Compute(client.State));

            PumpUntil(
                () => host.State?.CurrentTick >= savedTick + GameRules.TicksPerSecond,
                host,
                client,
                advanceSimulation: true);
            // Stop advancing the host so asynchronous delivery can bring the client to the same tick.
            PumpUntil(
                () => host.State?.CurrentTick == client.State?.CurrentTick,
                host,
                client,
                advanceSimulation: false);
            PumpUntil(
                () => host.LastStateHash != 0 && host.LastStateHash == client.LastStateHash,
                host,
                client,
                advanceSimulation: false);

            Assert.Equal(
                GameStateHasher.Compute(host.State!),
                GameStateHasher.Compute(client.State!));

            client.Dispose();
            PumpHostUntil(() => host.Phase == MultiplayerSessionPhase.Disconnected, host);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    /// <summary>
    /// Verifies that a reconnecting participant keeps the faction the save recorded.
    /// </summary>
    /// <remarks>
    /// A joining client publishes its own faction, colour, and name. Applying those to a
    /// resumed match would rename and recolour a participant whose units already exist, which
    /// desynchronises the match before its first tick.
    /// </remarks>
    [Fact]
    public void ResumedMatchIgnoresTheJoiningClientsLobbyValues()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "cce-resume-values-" + Guid.NewGuid().ToString("N"));
        try
        {
            GameSaveDocument document = PlayAndSaveTwoHumanMatch(new GameSaveStore(directory));
            GameSpriteFaction savedFaction = document.Header.Players[document.Header.ClientSlot - 1].Faction;
            int savedColor = document.Header.Players[document.Header.ClientSlot - 1].ColorIndex;

            int port = ReserveUdpPort();
            using MultiplayerSession host = MultiplayerSession.StartHost(
                port,
                "Host Player",
                [document.Header.MapSelection]);
            host.LoadSave(document, CreateLevelWithStartPositions());

            using MultiplayerSession client = MultiplayerSession.StartClient(
                IPAddress.Loopback.ToString(),
                port,
                "Someone Else",
                [document.Header.MapSelection]);
            PumpUntil(
                () => !host.IsWaitingForResumingClient,
                host,
                client,
                advanceSimulation: false);
            client.CycleLocalFaction();
            client.CycleLocalColor();
            PumpHostFor(host, TimeSpan.FromMilliseconds(200));

            Assert.Equal(savedFaction, host.ClientFaction);
            Assert.Equal(savedColor, host.ClientColor);

            // A participant who leaves again puts the match back into waiting rather than
            // ending it: they are expected to come back, and their army is still on the map.
            client.Dispose();
            PumpHostUntil(() => host.IsWaitingForResumingClient, host);

            Assert.True(host.IsResumePending);
            Assert.Equal(MultiplayerSessionPhase.Lobby, host.Phase);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    /// <summary>
    /// Verifies that a participant who drops out of a resume can come back into their slot.
    /// </summary>
    /// <remarks>
    /// Losing the connection while waiting must not free the slot. It identifies the army the
    /// save left standing on the map, so a freed slot would lock its owner out of their own
    /// match.
    /// </remarks>
    [Fact]
    public void ResumingParticipantCanRejoinAfterDroppingOut()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "cce-resume-rejoin-" + Guid.NewGuid().ToString("N"));
        try
        {
            GameSaveDocument document = PlayAndSaveTwoHumanMatch(new GameSaveStore(directory));
            int savedClientSlot = document.Header.ClientSlot;

            int port = ReserveUdpPort();
            using MultiplayerSession host = MultiplayerSession.StartHost(
                port,
                "Host Player",
                [document.Header.MapSelection]);
            host.LoadSave(document, CreateLevelWithStartPositions());

            using (MultiplayerSession first = MultiplayerSession.StartClient(
                IPAddress.Loopback.ToString(),
                port,
                "Client Player",
                [document.Header.MapSelection]))
            {
                PumpUntil(
                    () => !host.IsWaitingForResumingClient,
                    host,
                    first,
                    advanceSimulation: false);
            }

            PumpHostUntil(() => host.IsWaitingForResumingClient, host);

            using MultiplayerSession second = MultiplayerSession.StartClient(
                IPAddress.Loopback.ToString(),
                port,
                "Client Player",
                [document.Header.MapSelection]);
            PumpUntil(
                () => !host.IsWaitingForResumingClient,
                host,
                second,
                advanceSimulation: false);

            Assert.Equal(savedClientSlot, host.ClientSlot);
            Assert.Equal(
                MultiplayerLobbyPlayerType.Human,
                host.LobbyPlayers[savedClientSlot - 1].PlayerType);

            second.Dispose();
            PumpHostUntil(() => host.IsWaitingForResumingClient, host);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    /// <summary>
    /// Plays a short two-human match over real sockets and saves it.
    /// </summary>
    /// <param name="store">The store the save is written to.</param>
    /// <returns>The written save, read back from disk.</returns>
    private static GameSaveDocument PlayAndSaveTwoHumanMatch(GameSaveStore store)
    {
        int port = ReserveUdpPort();
        using MultiplayerSession host = MultiplayerSession.StartHost(port, "Host Player");
        using MultiplayerSession client = MultiplayerSession.StartClient(
            IPAddress.Loopback.ToString(),
            port,
            "Client Player");

        PumpUntil(
            () => host.Phase == MultiplayerSessionPhase.Lobby &&
                client.Phase == MultiplayerSessionPhase.Lobby,
            host,
            client,
            advanceSimulation: false);
        PumpUntil(() => host.CanStartGame, host, client, advanceSimulation: false);
        host.StartGame();
        PumpUntil(
            () => client.Phase == MultiplayerSessionPhase.Playing,
            host,
            client,
            advanceSimulation: false);
        host.AttachGameplayLevel(CreateLevelWithStartPositions());
        client.AttachGameplayLevel(CreateLevelWithStartPositions());
        PumpUntil(
            () => host.State?.CurrentTick >= GameRules.TicksPerSecond,
            host,
            client,
            advanceSimulation: true);

        return GameSaveStore.Read(store.Write(host.CreateSave(
            GameSaveKind.Manual,
            "Two human resume")));
    }

    /// <summary>
    /// Pumps a single host endpoint for a wall-clock duration.
    /// </summary>
    /// <param name="host">The host endpoint.</param>
    /// <param name="duration">The time to keep pumping.</param>
    private static void PumpHostFor(MultiplayerSession host, TimeSpan duration)
    {
        var tickTime = TimeSpan.FromSeconds(1d / GameRules.TicksPerSecond);
        var timer = Stopwatch.StartNew();
        while (timer.Elapsed < duration)
        {
            host.Update(tickTime);
            Thread.Sleep(2);
        }
    }

    /// <summary>
    /// Verifies that a failed host tick rewinds the match instead of ending it.
    /// </summary>
    /// <remarks>
    /// A tick applies its systems in sequence and advances its counter last, so a failure in the
    /// middle leaves the state unfinished and there is nothing safe to continue from. The host
    /// keeps the last completed second, which there is: the state it serialized for the previous
    /// hash. Returning to it costs the player that second instead of the whole match, and the
    /// client follows the host back because those ticks no longer exist.
    /// </remarks>
    [Fact]
    public void FailedHostTickRewindsTheMatchAndTakesTheClientAlong()
    {
        int port = ReserveUdpPort();
        using MultiplayerSession host = MultiplayerSession.StartHost(port, "Host Player");
        using MultiplayerSession client = MultiplayerSession.StartClient(
            IPAddress.Loopback.ToString(),
            port,
            "Client Player");

        PumpUntil(
            () => host.Phase == MultiplayerSessionPhase.Lobby &&
                client.Phase == MultiplayerSessionPhase.Lobby,
            host,
            client,
            advanceSimulation: false);
        PumpUntil(() => host.CanStartGame, host, client, advanceSimulation: false);
        host.StartGame();
        PumpUntil(
            () => client.Phase == MultiplayerSessionPhase.Playing,
            host,
            client,
            advanceSimulation: false);

        host.AttachGameplayLevel(CreateLevelWithStartPositions());
        client.AttachGameplayLevel(CreateLevelWithStartPositions());

        // Two hash intervals guarantee that a recovery snapshot exists and that the tick the
        // failure interrupts is well past it, so the rewind is visible in the tick counter.
        PumpUntil(
            () => host.State?.CurrentTick >= GameRules.TicksPerSecond + 5,
            host,
            client,
            advanceSimulation: true);
        int failedTick = host.State!.CurrentTick;

        host.InjectTickFailureForTesting();
        PumpUntil(
            () => host.RollbackRecoveryCount == 1,
            host,
            client,
            advanceSimulation: true);

        Assert.True(
            host.State!.CurrentTick < failedTick,
            $"The host stayed at tick {host.State.CurrentTick} instead of rewinding.");
        Assert.Equal(MultiplayerSessionPhase.Playing, host.Phase);

        PumpUntil(
            () => host.State?.CurrentTick >= failedTick + GameRules.TicksPerSecond,
            host,
            client,
            advanceSimulation: true);
        // Stop advancing the host so asynchronous delivery can bring the client to the same tick.
        PumpUntil(
            () => host.State?.CurrentTick == client.State?.CurrentTick,
            host,
            client,
            advanceSimulation: false);
        PumpUntil(
            () => host.LastStateHash != 0 && host.LastStateHash == client.LastStateHash,
            host,
            client,
            advanceSimulation: false);

        Assert.Equal(MultiplayerSessionPhase.Playing, client.Phase);
        Assert.Equal(GameStateHasher.Compute(host.State!), GameStateHasher.Compute(client.State!));

        client.Dispose();
        PumpHostUntil(() => host.Phase == MultiplayerSessionPhase.Disconnected, host);
    }

    /// <summary>
    /// Verifies that a recovered client keeps the terrain of the match it is playing.
    /// </summary>
    /// <remarks>
    /// A state snapshot carries entities and no terrain, so a client that adopts one rebuilds
    /// its map from nothing but open ground unless the terrain is put back. That map has no
    /// cliffs and no water: units cross what they must not cross, structures may be placed
    /// anywhere, and the next hash disagrees again, which asks for another snapshot. Recovery
    /// then loops while the game looks broken to the player.
    /// </remarks>
    [Fact]
    public void RecoveredClientKeepsTheMatchTerrain()
    {
        int port = ReserveUdpPort();
        using MultiplayerSession host = MultiplayerSession.StartHost(port, "Host Player");
        using MultiplayerSession client = MultiplayerSession.StartClient(
            IPAddress.Loopback.ToString(),
            port,
            "Client Player");

        PumpUntil(
            () => host.Phase == MultiplayerSessionPhase.Lobby && client.CanStartGame == false &&
                client.Phase == MultiplayerSessionPhase.Lobby,
            host,
            client,
            advanceSimulation: false);
        PumpUntil(() => host.CanStartGame, host, client, advanceSimulation: false);
        host.StartGame();
        PumpUntil(
            () => client.Phase == MultiplayerSessionPhase.Playing,
            host,
            client,
            advanceSimulation: false);

        host.AttachGameplayLevel(CreateLevelWithImpassableRidge());
        client.AttachGameplayLevel(CreateLevelWithImpassableRidge());
        Assert.Equal(
            TerrainAttribute.Impassable,
            client.State!.Map.Tiles[RidgeColumn, RidgeRow].Terrain);

        PumpUntil(
            () => client.State?.CurrentTick >= GameRules.TicksPerSecond,
            host,
            client,
            advanceSimulation: true);
        PumpUntil(
            () => host.LastStateHash != 0 && host.LastStateHash == client.LastStateHash,
            host,
            client,
            advanceSimulation: false);

        client.InjectLocalDesyncForTesting();
        PumpUntil(
            () => client.DesyncRecoveryCount == 1 && !client.IsRecoveringFromDesync,
            host,
            client,
            advanceSimulation: true);

        Assert.Equal(
            TerrainAttribute.Impassable,
            client.State!.Map.Tiles[RidgeColumn, RidgeRow].Terrain);
        Assert.Equal(
            host.State!.Map.Tiles[RidgeColumn, RidgeRow].TerrainTileId,
            client.State.Map.Tiles[RidgeColumn, RidgeRow].TerrainTileId);

        client.Dispose();
        PumpHostUntil(() => host.Phase == MultiplayerSessionPhase.Disconnected, host);
    }

    /// <summary>
    /// Connects two real UDP endpoints, runs lockstep, and recovers an injected desync.
    /// </summary>
    [Fact]
    public void ClientRecoversFromDesyncUsingHostSnapshot()
    {
        int port = ReserveUdpPort();
        using MultiplayerSession host = MultiplayerSession.StartHost(port, "Host Player");
        using MultiplayerSession client = MultiplayerSession.StartClient(
            IPAddress.Loopback.ToString(),
            port,
            "Client Player");

        PumpUntil(
            () => host.ClientConnected && client.Phase == MultiplayerSessionPhase.Lobby,
            host,
            client,
            advanceSimulation: false);

        host.EnableNetworkSimulation(100, 5);
        client.EnableNetworkSimulation(100, 5);
        host.SwapSlots();
        client.CycleLocalFaction();
        client.CycleLocalColor();
        PumpUntil(
            () => client.HostSlot == 2 && host.ClientFaction == client.ClientFaction &&
                host.ClientColor == client.ClientColor,
            host,
            client,
            advanceSimulation: false);
        Assert.Equal(8, client.LobbyPlayers.Count);
        Assert.Equal(Enumerable.Range(1, 8), client.LobbyPlayers.Select(player => player.SlotId));
        Assert.All(client.LobbyPlayers, player => Assert.InRange(player.TeamId, 1, 8));
        Assert.All(client.LobbyPlayers.Take(2), player =>
            Assert.Equal(MultiplayerLobbyPlayerType.Human, player.PlayerType));
        Assert.All(client.LobbyPlayers.Skip(2), player =>
            Assert.Equal(MultiplayerLobbyPlayerType.Empty, player.PlayerType));

        int clientStartPosition = client.LobbyPlayers
            .Single(player => player.SlotId == client.LocalPlayerId)
            .StartPosition;
        client.CycleLobbyValue(client.LocalPlayerId, MultiplayerLobbyField.StartPosition, 1);
        PumpUntil(
            () => host.LobbyPlayers.Single(player => player.SlotId == client.LocalPlayerId).StartPosition !=
                    clientStartPosition &&
                client.LobbyPlayers.Single(player => player.SlotId == client.LocalPlayerId).StartPosition !=
                    clientStartPosition,
            host,
            client,
            advanceSimulation: false);

        host.CycleLobbyValue(3, MultiplayerLobbyField.Control, 1);
        PumpUntil(
            () => client.LobbyPlayers.Single(player => player.SlotId == 3).PlayerType ==
                MultiplayerLobbyPlayerType.Ai,
            host,
            client,
            advanceSimulation: false);
        host.CycleLobbyValue(3, MultiplayerLobbyField.TeamId, -1);
        PumpUntil(
            () => host.LobbyPlayers.Single(player => player.SlotId == 3).TeamId == 2 &&
                client.LobbyPlayers.Single(player => player.SlotId == 3).TeamId == 2,
            host,
            client,
            advanceSimulation: false);

        host.CycleLobbyValue(8, MultiplayerLobbyField.Control, 1);
        PumpUntil(
            () => client.LobbyPlayers.Single(player => player.SlotId == 8).PlayerType ==
                MultiplayerLobbyPlayerType.Ai,
            host,
            client,
            advanceSimulation: false);
        host.CycleLobbyValue(8, MultiplayerLobbyField.TeamId, 1);
        PumpUntil(
            () => client.LobbyPlayers.Single(player => player.SlotId == 8).TeamId == 1,
            host,
            client,
            advanceSimulation: false);
        Assert.Equal(1, host.LobbyPlayers.Single(player => player.SlotId == 8).TeamId);

        host.CycleLobbyValue(8, MultiplayerLobbyField.TeamId, -1);
        PumpUntil(
            () => host.LobbyPlayers.Single(player => player.SlotId == 8).TeamId == 8 &&
                client.LobbyPlayers.Single(player => player.SlotId == 8).TeamId == 8,
            host,
            client,
            advanceSimulation: false);

        int remoteHumanTeamId = client.LobbyPlayers.Single(player => player.SlotId == 2).TeamId;
        client.CycleLobbyValue(2, MultiplayerLobbyField.TeamId, 1);
        Assert.Equal(remoteHumanTeamId, client.LobbyPlayers.Single(player => player.SlotId == 2).TeamId);

        host.ToggleLocalReady();
        client.ToggleLocalReady();
        PumpUntil(() => host.ClientReady, host, client, advanceSimulation: false);
        Assert.True(host.CanStartGame);

        host.StartGame();
        PumpUntil(
            () => client.Phase == MultiplayerSessionPhase.Playing,
            host,
            client,
            advanceSimulation: false);

        Assert.NotNull(host.State);
        Assert.NotNull(client.State);
        host.AttachGameplayLevel(CreateLevelWithStartPositions());
        client.AttachGameplayLevel(CreateLevelWithStartPositions());
        Assert.Equal(16, host.State.Map.Entities.Count);
        Assert.Equal(16, client.State.Map.Entities.Count);
        PumpUntil(
            () => client.State?.CurrentTick >= GameRules.TicksPerSecond,
            host,
            client,
            advanceSimulation: true);
        PumpUntil(
            () => host.LastStateHash != 0 && host.LastStateHash == client.LastStateHash,
            host,
            client,
            advanceSimulation: false);

        client.InjectLocalDesyncForTesting();
        PumpUntil(
            () => client.DesyncRecoveryCount == 1 && !client.IsRecoveringFromDesync,
            host,
            client,
            advanceSimulation: true);
        PumpUntil(
            () => host.State?.CurrentTick == client.State?.CurrentTick,
            host,
            client,
            advanceSimulation: false);

        Assert.NotNull(host.State);
        Assert.NotNull(client.State);
        Assert.Equal(GameStateHasher.Compute(host.State), GameStateHasher.Compute(client.State));

        client.Dispose();
        PumpHostUntil(() => host.Phase == MultiplayerSessionPhase.Disconnected, host);
    }

    /// <summary>A host can accept another player after a peer leaves the ordinary lobby.</summary>
    [Fact]
    public void DisconnectedLobbySlotCanBeReused()
    {
        int port = ReserveUdpPort();
        using MultiplayerSession host = MultiplayerSession.StartHost(port, "Host Player");
        string address = IPAddress.Loopback.ToString();
        using (MultiplayerSession first = MultiplayerSession.StartClient(address, port, "First"))
        {
            PumpUntil(() => host.ClientConnected && first.Phase == MultiplayerSessionPhase.Lobby,
                host, first, advanceSimulation: false);
        }

        PumpHostUntil(() => !host.ClientConnected, host);
        Assert.Equal(MultiplayerSessionPhase.Lobby, host.Phase);
        Assert.False(host.CanStartGame);

        using MultiplayerSession second = MultiplayerSession.StartClient(address, port, "Second");
        PumpUntil(() => host.ClientConnected && second.Phase == MultiplayerSessionPhase.Lobby,
            host, second, advanceSimulation: false);
        Assert.True(host.CanStartGame);
    }

    /// <summary>
    /// Synchronizes a client-owned options pause and stops host simulation until that client resumes.
    /// </summary>
    [Fact]
    public void ClientPopupPauseStopsAndResumesAllPeers()
    {
        int port = ReserveUdpPort();
        using MultiplayerSession host = MultiplayerSession.StartHost(port, "Host Player");
        using MultiplayerSession client = MultiplayerSession.StartClient(
            IPAddress.Loopback.ToString(),
            port,
            "Client Player");

        PumpUntil(
            () => host.ClientConnected && client.Phase == MultiplayerSessionPhase.Lobby,
            host,
            client,
            advanceSimulation: false);
        host.ToggleLocalReady();
        client.ToggleLocalReady();
        PumpUntil(() => host.ClientReady, host, client, advanceSimulation: false);
        host.StartGame();
        PumpUntil(
            () => client.Phase == MultiplayerSessionPhase.Playing,
            host,
            client,
            advanceSimulation: false);

        host.AttachGameplayLevel(CreateLevelWithStartPositions());
        client.AttachGameplayLevel(CreateLevelWithStartPositions());
        Vehicle movingVehicle = host.State!.Map.Entities
            .OfType<Vehicle>()
            .First(vehicle => vehicle.OwnerId == host.LocalPlayerId);
        FixedVector2 initialPosition = movingVehicle.Position;
        host.Commands?.SubmitMoves(
            [new UnitMoveTarget(
                movingVehicle.Id,
                FixedVector2.FromPixels(
                    (int)initialPosition.X.ToSingle() + 320,
                    (int)initialPosition.Y.ToSingle()))]);
        PumpUntil(
            () => movingVehicle.Position != initialPosition,
            host,
            client,
            advanceSimulation: true);

        client.RequestMatchPause(isPaused: true);
        PumpUntil(
            () => host.IsMatchPaused && client.IsMatchPaused,
            host,
            client,
            advanceSimulation: false);

        host.SetMatchSpeed(SimulationSpeed.Quadruple);
        PumpUntil(() => client.MatchSpeed == SimulationSpeed.Quadruple, host, client, advanceSimulation: false);
        client.SetMatchSpeed(SimulationSpeed.Half);
        Assert.Equal(SimulationSpeed.Quadruple, host.MatchSpeed);
        Assert.Equal(SimulationSpeed.Quadruple, client.MatchSpeed);

        Assert.Equal(client.LocalPlayerId, host.PausedByPlayerId);
        Assert.Equal(client.LocalPlayerId, client.PausedByPlayerId);
        var hostDialogs = new MatchDialogController();
        var clientDialogs = new MatchDialogController();
        Assert.True(hostDialogs.SynchronizePause(true, host.IsMatchPaused));
        Assert.True(clientDialogs.SynchronizePause(true, client.IsMatchPaused));
        hostDialogs.ConfirmEnd(true);
        clientDialogs.ShowPopup(false);
        Assert.Equal(MatchDialog.Confirmation, hostDialogs.Active(false));
        Assert.Equal(MatchDialog.None, clientDialogs.Active(false));

        int pausedTick = host.State!.CurrentTick;
        FixedVector2 pausedPosition = movingVehicle.Position;
        for (int index = 0; index < GameRules.TicksPerSecond; index++)
        {
            host.Update(TimeSpan.FromSeconds(1d / GameRules.TicksPerSecond));
            client.Update(TimeSpan.Zero);
        }

        Assert.Equal(pausedTick, host.State.CurrentTick);
        Assert.Equal(pausedTick, client.State!.CurrentTick);
        Assert.Equal(pausedPosition, movingVehicle.Position);

        host.RequestMatchPause(isPaused: false);
        Assert.True(host.IsMatchPaused);

        client.RequestMatchPause(isPaused: false);
        PumpUntil(
            () => !host.IsMatchPaused && !client.IsMatchPaused,
            host,
            client,
            advanceSimulation: false);
        Assert.True(hostDialogs.SynchronizePause(true, host.IsMatchPaused));
        Assert.True(clientDialogs.SynchronizePause(true, client.IsMatchPaused));
        Assert.Equal(MatchDialog.None, hostDialogs.Active(false));
        Assert.False(clientDialogs.IsPaused);

        PumpUntil(
            () => host.State.CurrentTick > pausedTick && client.State!.CurrentTick > pausedTick,
            host,
            client,
            advanceSimulation: true);
    }

    /// <summary>
    /// Maps the three editable lobby columns to their corresponding fields.
    /// </summary>
    [Fact]
    public void EditableLobbyCellHitTestingMapsRowsAndColumns()
    {
        var viewport = new Viewport(0, 0, 1280, 720);

        Assert.Equal(
            (3, MultiplayerLobbyField.TeamId),
            MultiplayerLobbyRenderer.GetLobbyEditableCell(viewport, new Point(200, 190), 1f));
        Assert.Equal(
            (1, MultiplayerLobbyField.TeamId),
            MultiplayerLobbyRenderer.GetLobbyEditableCell(viewport, new Point(200, 120), 1f));
        Assert.Equal(
            (3, MultiplayerLobbyField.Faction),
            MultiplayerLobbyRenderer.GetLobbyEditableCell(viewport, new Point(350, 190), 1f));
        Assert.Equal(
            (3, MultiplayerLobbyField.Color),
            MultiplayerLobbyRenderer.GetLobbyEditableCell(viewport, new Point(550, 190), 1f));
        Assert.Equal(
            (3, MultiplayerLobbyField.Control),
            MultiplayerLobbyRenderer.GetLobbyEditableCell(viewport, new Point(100, 190), 1f));
        Assert.Equal(
            (3, MultiplayerLobbyField.Ai),
            MultiplayerLobbyRenderer.GetLobbyEditableCell(viewport, new Point(900, 190), 1f));
        Assert.Equal(
            (3, MultiplayerLobbyField.StartPosition),
            MultiplayerLobbyRenderer.GetLobbyEditableCell(viewport, new Point(1100, 190), 1f));

        // The player-name column is the only one a click cannot edit.
        Assert.Null(MultiplayerLobbyRenderer.GetLobbyEditableCell(viewport, new Point(700, 190), 1f));
    }

    /// <summary>
    /// Creates a deterministic gameplay level with all eight multiplayer start positions.
    /// </summary>
    /// <returns>The initialized level.</returns>
    /// <summary>The column of the impassable ridge used by the terrain recovery test.</summary>
    private const int RidgeColumn = 50;

    /// <summary>The row of the impassable ridge used by the terrain recovery test.</summary>
    private const int RidgeRow = 40;

    /// <summary>
    /// Creates the standard level with one impassable ridge that recovery has to preserve.
    /// </summary>
    /// <returns>The prepared level.</returns>
    private static GameLevel CreateLevelWithImpassableRidge()
    {
        GameLevel level = CreateLevelWithStartPositions();
        for (int column = RidgeColumn; column < RidgeColumn + 8; column++)
        {
            level.Map.Tiles[column, RidgeRow] = new MapTile
            {
                Terrain = TerrainAttribute.Impassable,
                TerrainTileId = 7,
            };
        }

        return level;
    }

    private static GameLevel CreateLevelWithStartPositions()
    {
        var level = new GameLevel(new GameMap(100, 100));
        for (int index = 0; index < GameRules.MaximumPlayerCount; index++)
        {
            level.AddStartPosition(new StartPosition
            {
                PosX = 320 + index % 4 * 640,
                PosY = 320 + index / 4 * 1280,
            });
        }

        return level;
    }

    /// <summary>
    /// The time a pumped condition may take before it counts as a hung endpoint.
    /// </summary>
    /// <remarks>
    /// This detects a hang; it does not assert a speed. The pumping loops sleep between
    /// iterations, so the number of network round trips they manage per second depends on what
    /// else the machine is doing - and the whole test assembly runs in parallel around them. A
    /// budget close to the runtime of a healthy pass therefore fails on load rather than on
    /// behaviour, so it is set far above it: a genuinely stuck endpoint never finishes anyway.
    /// </remarks>
    private static readonly TimeSpan PumpTimeout = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Pumps both endpoints until a condition becomes true or the test times out.
    /// </summary>
    /// <param name="condition">The completion condition.</param>
    /// <param name="host">The host endpoint.</param>
    /// <param name="client">The client endpoint.</param>
    /// <param name="advanceSimulation">Whether to provide one tick of host elapsed time per iteration.</param>
    private static void PumpUntil(
        Func<bool> condition,
        MultiplayerSession host,
        MultiplayerSession client,
        bool advanceSimulation)
    {
        var timeout = Stopwatch.StartNew();
        while (!condition())
        {
            if (timeout.Elapsed > PumpTimeout)
            {
                throw new TimeoutException(
                    $"Multiplayer condition timed out. Host: {host.StatusText}; Client: {client.StatusText}");
            }

            host.Update(advanceSimulation
                ? TimeSpan.FromSeconds(1d / GameRules.TicksPerSecond)
                : TimeSpan.Zero);
            client.Update(TimeSpan.Zero);
            Thread.Sleep(2);
        }
    }

    /// <summary>
    /// Pumps only the host until it observes a remote disconnect.
    /// </summary>
    /// <param name="condition">The completion condition.</param>
    /// <param name="host">The host endpoint.</param>
    private static void PumpHostUntil(Func<bool> condition, MultiplayerSession host)
    {
        var timeout = Stopwatch.StartNew();
        while (!condition())
        {
            if (timeout.Elapsed > PumpTimeout)
            {
                throw new TimeoutException($"Host disconnect condition timed out: {host.StatusText}");
            }

            host.Update(TimeSpan.Zero);
            Thread.Sleep(2);
        }
    }

    /// <summary>
    /// Reserves and releases an ephemeral local UDP port for the test host.
    /// </summary>
    /// <returns>The available UDP port.</returns>
    private static int ReserveUdpPort()
    {
        using var socket = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)socket.Client.LocalEndPoint!).Port;
    }
}
