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
using GameCoreLib;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies how a client match controller answers host messages during snapshot recovery.
/// </summary>
public sealed class LockstepMatchControllerTests
{
    /// <summary>
    /// Keeps a recovering client in the match while the host keeps announcing hashes.
    /// </summary>
    /// <remarks>
    /// A client that asked for a snapshot stops applying ticks, so its counter stands still
    /// while the host advances and keeps announcing one hash per second. Those hashes name a
    /// tick this client has deliberately not reached, and the session used to end over the
    /// first of them - inside the very window that exists to bring the client back.
    /// </remarks>
    [Fact]
    public void RecoveringClientIgnoresHostHashesUntilItsSnapshotArrives()
    {
        LockstepGameState hostState = LockstepGameState.CreateInitialState(2, randomSeed: 7);
        LockstepMatchController client = CreateStartedClient(hostState);

        // A hash the client cannot match puts it into recovery: it asks for a snapshot and
        // stops applying ticks from here on.
        Deliver(client, LockstepNetworkProtocol.CreateStateHash(0, UnmatchableHash));

        Assert.True(client.IsRecoveringFromDesync);
        Assert.Equal(1, client.DesyncRecoveryCount);

        // The host does not stand still while the snapshot travels.
        Deliver(
            client,
            LockstepNetworkProtocol.CreateStateHash(GameRules.TicksPerSecond, UnmatchableHash));
        Deliver(
            client,
            LockstepNetworkProtocol.CreateStateHash(GameRules.TicksPerSecond * 2, UnmatchableHash));

        // Ignored, not answered: a second request would ask for what is already on its way.
        Assert.True(client.IsRecoveringFromDesync);
        Assert.Equal(1, client.DesyncRecoveryCount);

        hostState.ApplyTick(1, []);
        Deliver(client, LockstepNetworkProtocol.CreateStateSnapshot(hostState));

        Assert.False(client.IsRecoveringFromDesync);
        Assert.Equal(hostState.CurrentTick, client.State!.CurrentTick);
    }

    /// <summary>
    /// Still refuses a hash for an unreached tick outside snapshot recovery.
    /// </summary>
    /// <remarks>
    /// Recovery is the one reason the two counters may legitimately drift apart. Outside it the
    /// host and the client walk the same ordered message stream, so a hash for a tick the
    /// client never reached means the stream itself is wrong and the session has to end.
    /// </remarks>
    [Fact]
    public void HashForAnUnreachedTickEndsASessionThatIsNotRecovering()
    {
        LockstepGameState hostState = LockstepGameState.CreateInitialState(2, randomSeed: 7);
        LockstepMatchController client = CreateStartedClient(hostState);

        Assert.False(client.IsRecoveringFromDesync);
        Assert.Throws<InvalidDataException>(() => Deliver(
            client,
            LockstepNetworkProtocol.CreateStateHash(GameRules.TicksPerSecond, UnmatchableHash)));
    }

    /// <summary>Consumes and drops tick batches whose commands no longer fit the state being recovered.</summary>
    [Fact]
    public void RecoveringClientDropsTickBatchesUntilTheSnapshotArrives()
    {
        LockstepGameState hostState = LockstepGameState.CreateInitialState(2, randomSeed: 7);
        LockstepMatchController client = CreateStartedClient(hostState);
        Deliver(client, LockstepNetworkProtocol.CreateStateHash(0, UnmatchableHash));

        Deliver(client, LockstepNetworkProtocol.CreateTickBatch(
            1, [GameCommand.StopMovement(1, 1, Guid.NewGuid())]));

        Assert.Equal(0, client.State!.CurrentTick);
        Assert.Equal(1, client.DesyncRecoveryCount);

        hostState.ApplyTick(1, []);
        Deliver(client, LockstepNetworkProtocol.CreateStateSnapshot(hostState));
        Deliver(client, LockstepNetworkProtocol.CreateTickBatch(2, []));
        hostState.ApplyTick(2, []);

        Assert.Equal(GameStateHasher.Compute(hostState), GameStateHasher.Compute(client.State));
    }

    /// <summary>Keeps command numbering across recovery and facade instances, resetting only for a new match.</summary>
    [Fact]
    public void LocalCommandSequenceSurvivesRecoveryButRestartsForANewMatch()
    {
        var sent = new List<byte[]>();
        var client = new LockstepMatchController(false, sent.Add, _ => { });
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 7);
        byte[] initialSnapshot = LockstepNetworkProtocol.CreateStartGame(state);
        Deliver(client, initialSnapshot);
        var commands = new MatchCommands(client.LocalCommands, playerId: 2);

        commands.SubmitMovementStops([Guid.NewGuid()]);
        Deliver(client, LockstepNetworkProtocol.CreateStateSnapshot(state));
        new MatchCommands(client.LocalCommands, playerId: 2).SubmitMovementStops([Guid.NewGuid()]);
        commands.SubmitMovementStops([Guid.NewGuid()]);
        Deliver(client, initialSnapshot);
        commands.SubmitMovementStops([Guid.NewGuid()]);

        Assert.Equal(new uint[] { 1, 2, 3, 1 }, sent.Select(ReadClientCommand).Select(command => command.Sequence));
        Assert.All(sent.Select(ReadClientCommand), command => Assert.Equal(2, command.PlayerId));
    }

    /// <summary>Reports a failed host tick when no intact snapshot is available.</summary>
    [Fact]
    public void HostFailureBeforeItsFirstSnapshotCannotRollBack()
    {
        LockstepMatchController host = CreateStartedHost();
        host.InjectTickFailure();

        Assert.Throws<MatchSimulationException>(() => host.Update(TimeSpan.FromMilliseconds(50)));
        Assert.Equal(0, host.RollbackRecoveryCount);
    }

    /// <summary>Stops repeated failures but grants a new rollback budget after a completed tick.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RepeatedRollbackRequiresACompletedTickToResetItsLimit(bool completeTick)
    {
        LockstepMatchController host = CreateStartedHost();
        for (int tick = 0; tick < GameRules.TicksPerSecond; tick++)
        {
            host.Update(TimeSpan.FromMilliseconds(50));
        }

        Assert.True(host.TryGetLatestSnapshot(out int savedTick, out byte[] snapshot));
        Assert.Equal(GameRules.TicksPerSecond, savedTick);
        for (int attempt = 0; attempt < 3; attempt++)
        {
            host.InjectTickFailure();
            host.Update(TimeSpan.FromMilliseconds(50));
            Assert.Equal(savedTick, host.State!.CurrentTick);
            Assert.Equal(snapshot, host.CreateSnapshot());
        }

        Assert.Equal(3, host.RollbackRecoveryCount);
        if (completeTick)
        {
            host.Update(TimeSpan.FromMilliseconds(50));
            Assert.Equal(savedTick + 1, host.State!.CurrentTick);
        }

        host.InjectTickFailure();
        if (completeTick)
        {
            host.Update(TimeSpan.FromMilliseconds(50));
            Assert.Equal(4, host.RollbackRecoveryCount);
        }
        else
        {
            Assert.Throws<MatchSimulationException>(() => host.Update(TimeSpan.FromMilliseconds(50)));
            Assert.Equal(3, host.RollbackRecoveryCount);
        }
    }

    /// <summary>Creates a host with a deterministic economy and no network transport.</summary>
    private static LockstepMatchController CreateStartedHost()
    {
        var host = new LockstepMatchController(true, _ => { }, _ => { });
        host.StartHost(
            LockstepGameState.CreateInitialState(2, randomSeed: 7).Production.Players.Values,
            MultiplayerFogOfWarMode.Off);
        return host;
    }

    /// <summary>Reads an emitted local command and verifies that its packet is fully consumed.</summary>
    private static GameCommand ReadClientCommand(byte[] packet)
    {
        (NetworkMessageType type, BinaryReader reader) = LockstepNetworkProtocol.Open(packet);
        using (reader)
        {
            Assert.Equal(NetworkMessageType.ClientCommand, type);
            GameCommand command = LockstepNetworkProtocol.ReadCommand(reader);
            LockstepNetworkProtocol.EnsureConsumed(reader);
            return command;
        }
    }

    /// <summary>A hash no reachable local state can produce.</summary>
    private const ulong UnmatchableHash = 0xDEAD_BEEF_DEAD_BEEFUL;

    /// <summary>
    /// Creates a client controller that has accepted the host's initial snapshot.
    /// </summary>
    /// <param name="hostState">The state the host starts the match from.</param>
    /// <returns>The started client controller.</returns>
    private static LockstepMatchController CreateStartedClient(LockstepGameState hostState)
    {
        var client = new LockstepMatchController(
            isHost: false,
            send: _ => { },
            setStatus: _ => { });
        Deliver(client, LockstepNetworkProtocol.CreateStartGame(hostState));
        Assert.NotNull(client.State);
        Assert.Equal(hostState.CurrentTick, client.State.CurrentTick);
        return client;
    }

    /// <summary>
    /// Hands one encoded host message to a client controller the way the session does.
    /// </summary>
    /// <param name="client">The client controller receiving the message.</param>
    /// <param name="packet">The encoded message.</param>
    /// <remarks>
    /// The payload is read to its end even for a message the controller decides to ignore,
    /// which is what <see cref="LockstepNetworkProtocol.EnsureConsumed"/> pins down here: a
    /// handler that returns early without consuming its own bytes would fail the session just
    /// as surely as the exception it avoided.
    /// </remarks>
    private static void Deliver(LockstepMatchController client, byte[] packet)
    {
        (NetworkMessageType type, BinaryReader reader) = LockstepNetworkProtocol.Open(packet);
        using (reader)
        {
            switch (type)
            {
                case NetworkMessageType.StartGame:
                    client.StartClient(reader, [1, 2]);
                    break;
                case NetworkMessageType.StateHash:
                    client.ProcessStateHash(reader);
                    break;
                case NetworkMessageType.StateSnapshot:
                    client.ProcessStateSnapshot(reader);
                    break;
                case NetworkMessageType.TickBatch:
                    client.ProcessTickBatch(reader);
                    break;
                default:
                    throw new InvalidOperationException($"Unsupported test message {type}.");
            }

            LockstepNetworkProtocol.EnsureConsumed(reader);
        }
    }
}
