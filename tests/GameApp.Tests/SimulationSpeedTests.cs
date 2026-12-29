/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/
using GameApp.Networking;
using GameApp.Simulation;
using GameApp.UI;
using GameCoreLib.Combat;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace GameApp.Tests;

/// <summary>Checks pacing, authoritative networking, pause boundaries, and deterministic tick results.</summary>
public sealed class SimulationSpeedTests
{
    /// <summary>All six speeds advance the same gameplay ticks per simulated second across fractional frames.</summary>
    [Theory]
    [InlineData(1, 10)]
    [InlineData(2, 20)]
    [InlineData(4, 40)]
    [InlineData(8, 80)]
    [InlineData(16, 160)]
    [InlineData(32, 320)]
    public void ClockScalesRealTimeWithExactRemainders(int speed, int expectedTicks)
    {
        var clock = new SimulationClock(arena: true) { Speed = (SimulationSpeed)speed };
        int ticks = 0;
        for (int frame = 0; frame < 1000; frame++)
        {
            ticks += clock.TakeTicks(TimeSpan.FromMilliseconds(1), 20);
        }

        Assert.Equal(expectedTicks, ticks);
    }

    /// <summary>A speed change preserves fractional progress; recovery discards it and stalls remain bounded.</summary>
    [Fact]
    public void SpeedChangesAndStallsDoNotCreateUnboundedCatchUp()
    {
        var clock = new SimulationClock();
        Assert.Equal(0, clock.TakeTicks(TimeSpan.FromMilliseconds(25), 5));
        clock.Speed = SimulationSpeed.Half;
        Assert.Equal(1, clock.TakeTicks(TimeSpan.FromMilliseconds(50), 5));
        clock.Speed = SimulationSpeed.Quadruple;
        Assert.Equal(5, clock.TakeTicks(TimeSpan.MaxValue, 5));
        Assert.InRange(clock.TakeTicks(TimeSpan.Zero, 5), 0, 1);
        Assert.Equal(0, clock.TakeTicks(TimeSpan.Zero, 5));
        clock.TakeTicks(TimeSpan.FromMilliseconds(1), 5);
        clock.ResetElapsed();
        Assert.Equal(SimulationSpeed.Quadruple, clock.Speed);
        Assert.Equal(0, clock.TakeTicks(TimeSpan.Zero, 5));
    }

    /// <summary>Regular matches reject arena-only speeds and unsupported values before ticking or encoding.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(16)]
    [InlineData(32)]
    [InlineData(255)]
    public void RegularPacingRejectsUnsupportedValues(int value)
    {
        var speed = (SimulationSpeed)value;
        Assert.Throws<ArgumentOutOfRangeException>(() => new SimulationClock().Speed = speed);
        Assert.Throws<ArgumentOutOfRangeException>(() => LockstepNetworkProtocol.CreateMatchSpeedState(speed));
        using var reader = new BinaryReader(new MemoryStream([(byte)value]));
        Assert.Throws<InvalidDataException>(() => LockstepNetworkProtocol.ReadMatchSpeedState(reader));
    }

    /// <summary>Host and client agree at each speed while the client never schedules its own elapsed-time ticks.</summary>
    [Theory]
    [InlineData(1, 10)]
    [InlineData(2, 20)]
    [InlineData(4, 40)]
    [InlineData(8, 80)]
    public void HostSpeedControlsTicksAndClientReceivesIdenticalState(int value, int expectedTicks)
    {
        var packets = new List<byte[]>();
        var host = new LockstepMatchController(true, packets.Add, _ => { });
        host.StartHost(LockstepGameState.CreateInitialState(2, 7).Production.Players.Values, MultiplayerFogOfWarMode.Off);
        var client = new LockstepMatchController(false, _ => { }, _ => { });
        Deliver(client, Assert.Single(packets));
        packets.Clear();
        var reference = GameStateSnapshotCodec.Deserialize(host.CreateSnapshot());
        host.SetSpeed((SimulationSpeed)value);
        for (int frame = 0; frame < 100; frame++)
        {
            host.Update(TimeSpan.FromMilliseconds(10));
        }

        foreach (byte[] packet in packets)
        {
            Deliver(client, packet);
        }

        client.Update(TimeSpan.FromHours(1));
        for (int tick = 1; tick <= expectedTicks; tick++)
        {
            reference.ApplyTick(tick, []);
        }

        Assert.Equal(expectedTicks, host.State!.CurrentTick);
        Assert.Equal((SimulationSpeed)value, client.Speed);
        Assert.Equal(GameStateSnapshotCodec.Serialize(reference), host.CreateSnapshot());
        Assert.Equal(host.CreateSnapshot(), client.CreateSnapshot());
        Assert.Throws<InvalidDataException>(() => client.SetSpeed(SimulationSpeed.Normal));
        using var reader = new BinaryReader(new MemoryStream([(byte)SimulationSpeed.Normal]));
        Assert.Throws<InvalidDataException>(() => host.ProcessSpeedState(reader));
    }

    /// <summary>Paused time never accumulates, and a selected speed survives pause and rollback boundaries.</summary>
    [Fact]
    public void PauseRetainsSpeedWithoutAccumulatingPausedTime()
    {
        var host = new LockstepMatchController(true, _ => { }, _ => { });
        host.StartHost(LockstepGameState.CreateInitialState(2, 7).Production.Players.Values, MultiplayerFogOfWarMode.Off);
        host.Update(TimeSpan.FromMilliseconds(25));
        host.RequestPause(1, true);
        host.SetSpeed(SimulationSpeed.Quadruple);
        host.Update(TimeSpan.FromHours(1));
        Assert.Equal(0, host.State!.CurrentTick);
        host.RequestPause(1, false);
        host.Update(TimeSpan.FromMilliseconds(25));
        Assert.Equal(2, host.State.CurrentTick);
        Assert.Equal(SimulationSpeed.Quadruple, host.Speed);
    }

    /// <summary>Speed hotkeys require Ctrl, clamp at the mode's limits, and reset without changing map keys.</summary>
    [Fact]
    public void HotkeysRespectRegularAndArenaLimits()
    {
        var plus = new KeyboardEdge(new KeyboardState(Keys.LeftControl, Keys.OemPlus), new());
        Assert.Equal(SimulationSpeed.Quadruple, SimulationSpeedControls.Read(plus, SimulationSpeed.Quadruple));
        Assert.Equal(SimulationSpeed.Eight, SimulationSpeedControls.Read(plus, SimulationSpeed.Quadruple, arena: true));
        Assert.Equal(SimulationSpeed.Sixteen, SimulationSpeedControls.Read(plus, SimulationSpeed.Eight, arena: true));
        Assert.Equal(SimulationSpeed.Sixteen, SimulationSpeedControls.Read(plus, SimulationSpeed.Sixteen, arena: true));
        Assert.Null(SimulationSpeedControls.Read(new(new KeyboardState(Keys.OemPlus), new()), SimulationSpeed.Normal));
        Assert.Null(SimulationSpeedControls.Read(new(new KeyboardState(Keys.PageDown), new()), SimulationSpeed.Normal, arena: true));
        Assert.Equal(SimulationSpeed.Normal, SimulationSpeedControls.Read(
            new(new KeyboardState(Keys.LeftControl, Keys.Home), new()), SimulationSpeed.Sixteen, arena: true));
    }

    /// <summary>Processes the ordered host stream using the production decoders, rejecting trailing data.</summary>
    /// <summary>
    /// Hands the host's combat balance to the client with the start snapshot.
    /// </summary>
    /// <remarks>
    /// Only the host reads a balance file; a client that computed with its own values would
    /// desynchronize at the first hit.
    /// </remarks>
    [Fact]
    public void TheClientPlaysWithTheCombatBalanceOfTheHost()
    {
        var packets = new List<byte[]>();
        CombatBalance balance = CombatBalance.Default.WithBaseArmor(6, 64);
        var host = new LockstepMatchController(true, packets.Add, _ => { });
        host.StartHost(
            LockstepGameState.CreateInitialState(2, 7).Production.Players.Values,
            MultiplayerFogOfWarMode.Off,
            balance);
        var client = new LockstepMatchController(false, _ => { }, _ => { });

        Deliver(client, Assert.Single(packets));

        Assert.Equal(balance, host.State!.CombatBalance);
        Assert.Equal(balance, client.State!.CombatBalance);
        Assert.Equal(host.CreateSnapshot(), client.CreateSnapshot());
    }

    private static void Deliver(LockstepMatchController client, byte[] packet)
    {
        var (type, reader) = LockstepNetworkProtocol.Open(packet);
        using (reader)
        {
            switch (type)
            {
                case NetworkMessageType.StartGame:
                    client.StartClient(reader, [1, 2]);
                    break;
                case NetworkMessageType.MatchSpeedState:
                    client.ProcessSpeedState(reader);
                    break;
                case NetworkMessageType.TickBatch:
                    client.ProcessTickBatch(reader);
                    break;
                case NetworkMessageType.StateHash:
                    client.ProcessStateHash(reader);
                    break;
                default:
                    throw new InvalidOperationException($"Unexpected message {type}.");
            }
            LockstepNetworkProtocol.EnsureConsumed(reader);
        }
    }
}
