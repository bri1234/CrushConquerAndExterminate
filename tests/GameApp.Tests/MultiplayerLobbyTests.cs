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
using GameAi.AiBotNeon;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using GameApp.Multiplayer;
using GameApp.Application;
using GameApp.Networking;
using GameCoreLib.Ai;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies the multiplayer lobby model and action routing.
/// </summary>
public sealed class MultiplayerLobbyTests
{
    /// <summary>
    /// Refuses a lobby state in which two humans share a color.
    /// </summary>
    [Fact]
    public void TwoHumansInOneColorAreRefused()
    {
        var hostLobby = new MultiplayerLobby(true, "Host");
        Assert.True(hostLobby.ConnectClient());
        hostLobby.ClientPlayer.ColorIndex = hostLobby.HostPlayer.ColorIndex;
        var clientLobby = new MultiplayerLobby(false, "Client");

        Assert.Throws<InvalidDataException>(() => clientLobby.ApplyCanonicalState(
            hostLobby.HostPlayer.SlotId,
            hostLobby.ClientPlayer.SlotId,
            hostLobby.Players.ToArray(),
            hostLobby.MatchOptions));
    }

    /// <summary>
    /// Keeps an AI in slot two while assigning a connecting client to slot three.
    /// </summary>
    [Fact]
    public void ClientUsesNextCanonicalEmptySlot()
    {
        int port = ReserveUdpPort();
        using MultiplayerSession host = MultiplayerSession.StartHost(port, "Host Player");
        host.CycleLobbyValue(2, MultiplayerLobbyField.Control, 1);

        using MultiplayerSession client = MultiplayerSession.StartClient(
            IPAddress.Loopback.ToString(),
            port,
            "Client Player");

        PumpUntil(
            () => host.ClientConnected && client.Phase == MultiplayerSessionPhase.Lobby,
            host,
            client);

        Assert.Equal(3, host.ClientSlot);
        Assert.Equal(3, client.ClientSlot);
        Assert.Equal(
            MultiplayerLobbyPlayerType.Ai,
            host.LobbyPlayers[1].PlayerType);
        Assert.Equal(
            MultiplayerLobbyPlayerType.Ai,
            client.LobbyPlayers[1].PlayerType);
    }

    /// <summary>
    /// Starts a match of computer players alone and refuses every local command.
    /// </summary>
    [Fact]
    public void ObservedHostStartsAnAiOnlyMatchWithoutCommands()
    {
        int port = ReserveUdpPort();
        using MultiplayerSession host = MultiplayerSession.StartHost(port, "Host Player");
        host.CycleLobbyValue(2, MultiplayerLobbyField.Control, 1);
        host.CycleLobbyValue(1, MultiplayerLobbyField.Control, 1);

        Assert.True(host.IsObserver);
        Assert.True(host.CanStartGame);
        Assert.DoesNotContain(
            host.LobbyPlayers,
            player => player.PlayerType == MultiplayerLobbyPlayerType.Human);

        host.StartGame();

        Assert.Equal(MultiplayerSessionPhase.Playing, host.Phase);
        Assert.Null(host.Commands);
        Assert.Equal(1, host.LocalPlayerId);
    }

    /// <summary>
    /// Keeps a client out of a lobby the host only watches.
    /// </summary>
    [Fact]
    public void ObservedLobbyRejectsAJoiningClient()
    {
        int port = ReserveUdpPort();
        using MultiplayerSession host = MultiplayerSession.StartHost(port, "Host Player");
        host.CycleLobbyValue(2, MultiplayerLobbyField.Control, 1);
        host.CycleLobbyValue(1, MultiplayerLobbyField.Control, 1);

        using MultiplayerSession client = MultiplayerSession.StartClient(
            IPAddress.Loopback.ToString(),
            port,
            "Client Player");

        PumpFor(TimeSpan.FromSeconds(2), host, client);

        Assert.False(host.ClientConnected);
        Assert.True(host.IsObserver);
        Assert.Equal(MultiplayerSessionPhase.Lobby, host.Phase);
    }

    /// <summary>
    /// Starts a host lobby from the configuration the previous session ended with.
    /// </summary>
    /// <remarks>
    /// The player name is the exception. It comes from the connection screen of this run, not
    /// from the file, because it is what the person hosting just typed in.
    /// </remarks>
    [Fact]
    public void HostLobbyStartsFromTheRememberedConfiguration()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "cce-lobby-session-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var store = new MultiplayerLobbyStore(Path.Combine(directory, "lobby.json"));
            using MultiplayerSession first = MultiplayerSession.StartHost(
                ReserveUdpPort(),
                "First Host",
                ["MLTI_01", "MLTI_02"]);
            first.CycleLobbyValue(2, MultiplayerLobbyField.Control, 1);
            first.ChangeMatchOption(MultiplayerMatchOption.FogOfWar, 1);
            first.ChangeMatchOption(MultiplayerMatchOption.MapSelection, 1);
            store.Save(first.LobbyPlayers, first.MatchOptions);

            using MultiplayerSession second = MultiplayerSession.StartHost(
                ReserveUdpPort(),
                "Second Host",
                ["MLTI_01", "MLTI_02"]);
            Assert.True(store.TryLoad(
                out IReadOnlyList<MultiplayerLobbySlotDefaults> slots,
                out MultiplayerMatchOptions matchOptions));
            second.RestoreLobbyDefaults(slots, matchOptions);

            Assert.Equal(
                MultiplayerLobbyPlayerType.Ai,
                second.LobbyPlayers[1].PlayerType);
            Assert.Equal("CPU 2", second.LobbyPlayers[1].PlayerName);
            Assert.Equal(first.MatchOptions.FogOfWar, second.MatchOptions.FogOfWar);
            Assert.Equal(first.MatchOptions.MapSelection, second.MatchOptions.MapSelection);
            Assert.Equal("Second Host", second.LobbyPlayers[0].PlayerName);
            Assert.True(second.CanStartGame);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// Routes match-option clicks through one enum while retaining fixed Unit Data.
    /// </summary>
    [Fact]
    public void MatchOptionsUseOneActionRoute()
    {
        var metrics = new UiMetrics(new Viewport(0, 0, 1280, 720), 1f);
        Assert.True(MultiplayerLobbyRenderer.TryGetLobbyOption(
            metrics,
            new Point(50, 420),
            out MultiplayerMatchOption resources));
        Assert.Equal(MultiplayerMatchOption.Resources, resources);
        Assert.True(MultiplayerLobbyRenderer.TryGetLobbyOption(
            metrics,
            new Point(400, 420),
            out MultiplayerMatchOption unitData));
        Assert.Equal(MultiplayerMatchOption.UnitData, unitData);

        int port = ReserveUdpPort();
        using MultiplayerSession host = MultiplayerSession.StartHost(port, "Host Player");
        int initialResources = host.MatchOptions.Resources;
        MultiplayerUnitDataMode initialUnitData = host.MatchOptions.UnitData;

        host.ChangeMatchOption(resources, 1);
        host.ChangeMatchOption(unitData, 1);

        Assert.NotEqual(initialResources, host.MatchOptions.Resources);
        Assert.Equal(initialUnitData, host.MatchOptions.UnitData);
    }

    /// <summary>
    /// Routes a click in the computer-player column to the AI field of that slot.
    /// </summary>
    [Fact]
    public void ComputerPlayerColumnRoutesToTheAiField()
    {
        var viewport = new Viewport(0, 0, 1280, 720);

        Assert.Equal(
            (2, MultiplayerLobbyField.Ai),
            MultiplayerLobbyRenderer.GetLobbyEditableCell(viewport, new Point(900, 143), 1f));
        Assert.Equal(
            (2, MultiplayerLobbyField.StartPosition),
            MultiplayerLobbyRenderer.GetLobbyEditableCell(viewport, new Point(1100, 143), 1f));
        Assert.Equal(
            (2, MultiplayerLobbyField.Faction),
            MultiplayerLobbyRenderer.GetLobbyEditableCell(viewport, new Point(250, 143), 1f));
    }

    /// <summary>
    /// Cycles the computer player of an AI slot from the lobby table.
    /// </summary>
    [Fact]
    public void HostCyclesTheComputerPlayerOfAnAiSlot()
    {
        int port = ReserveUdpPort();
        using MultiplayerSession host = MultiplayerSession.StartHost(port, "Host Player");
        host.CycleLobbyValue(2, MultiplayerLobbyField.Control, 1);
        MultiplayerLobbyPlayer slot = host.LobbyPlayers[1];
        // Start from a catalog entry: the placement-only legacy default is not a named behavior profile.
        slot.AiSelection = host.AvailableAiOptions.First(option => option.Selection.FactoryId == PlayerAiSelection.LegacyDefaultFactoryId).Selection;
        var original = slot.AiSelection;
        var view = new MultiplayerLobbyView(host);
        string defaultName = view.GetAiDisplayName(slot);

        host.CycleLobbyValue(2, MultiplayerLobbyField.Ai, 1);
        PlayerAiSelection? advanced = slot.AiSelection;
        string advancedName = view.GetAiDisplayName(slot);
        host.CycleLobbyValue(2, MultiplayerLobbyField.Ai, -1);

        Assert.True(host.AvailableAiOptions.Count > 1);
        Assert.True(view.CanEdit(2, MultiplayerLobbyField.Ai));
        Assert.False(view.CanEdit(1, MultiplayerLobbyField.Ai));
        Assert.NotEqual((original.FactoryId, original.ConfigurationId), (advanced?.FactoryId, advanced?.ConfigurationId));
        Assert.NotEqual(defaultName, advancedName);
        Assert.Equal((original.FactoryId, original.ConfigurationId), (slot.AiSelection?.FactoryId, slot.AiSelection?.ConfigurationId));
        Assert.Equal(defaultName, view.GetAiDisplayName(slot));
        Assert.NotEmpty(defaultName);
        Assert.Empty(view.GetAiDisplayName(host.LobbyPlayers[0]));
    }

    /// <summary>The lobby offers Neon and displays its name when it is selected for an AI slot.</summary>
    [Fact]
    public void HostCanSelectNeonFromTheAiOptions()
    {
        using MultiplayerSession host = MultiplayerSession.StartHost(ReserveUdpPort(), "Host Player");
        host.CycleLobbyValue(2, MultiplayerLobbyField.Control, 1);
        MultiplayerLobbyPlayer slot = host.LobbyPlayers[1];

        Assert.Contains(host.AvailableAiOptions, option =>
            option.Selection.FactoryId == NeonPlayerAiFactory.FactoryId &&
            option.Selection.ConfigurationId is null && option.DisplayName == "Neon (prototype)");

        for (int step = 0; step < host.AvailableAiOptions.Count &&
            slot.AiSelection?.FactoryId != NeonPlayerAiFactory.FactoryId; step++)
        {
            host.CycleLobbyValue(2, MultiplayerLobbyField.Ai, 1);
        }

        Assert.Equal(NeonPlayerAiFactory.FactoryId, slot.AiSelection?.FactoryId);
        Assert.Null(slot.AiSelection?.ConfigurationId);
        Assert.Equal("Neon (prototype)", new MultiplayerLobbyView(host).GetAiDisplayName(slot));
    }

    /// <summary>
    /// Maps the center of a square level to the center of the minimap preview.
    /// </summary>
    [Fact]
    public void StartPositionUsesCenteredMinimapCoordinates()
    {
        var map = new GameMap(100, 100);
        var previewBounds = new Rectangle(20, 30, 214, 188);

        Point position = LobbyMapPreviewRenderer.GetStartPosition(
            map,
            new StartPosition { PosX = 1600, PosY = 1600 },
            previewBounds);

        Assert.Equal(previewBounds.Center, position);
    }

    /// <summary>
    /// Retains the minimap's vertical letterboxing when mapping a wide level's start positions.
    /// </summary>
    [Fact]
    public void StartPositionAccountsForMinimapLetterboxing()
    {
        var map = new GameMap(100, 50);
        var previewBounds = new Rectangle(0, 0, 214, 188);

        Point position = LobbyMapPreviewRenderer.GetStartPosition(
            map,
            new StartPosition { PosX = 0, PosY = 0 },
            previewBounds);

        Assert.Equal(new Point(0, 41), position);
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
    /// Pumps two endpoints for a fixed time to show that nothing happens.
    /// </summary>
    /// <param name="duration">How long both endpoints are advanced.</param>
    /// <param name="host">The host endpoint.</param>
    /// <param name="client">The client endpoint.</param>
    private static void PumpFor(
        TimeSpan duration,
        MultiplayerSession host,
        MultiplayerSession client)
    {
        var elapsed = Stopwatch.StartNew();
        while (elapsed.Elapsed < duration)
        {
            host.Update(TimeSpan.Zero);
            client.Update(TimeSpan.Zero);
            Thread.Sleep(2);
        }
    }

    /// <summary>
    /// Pumps two endpoints until a lobby condition becomes true.
    /// </summary>
    /// <param name="condition">The completion condition.</param>
    /// <param name="host">The host endpoint.</param>
    /// <param name="client">The client endpoint.</param>
    private static void PumpUntil(
        Func<bool> condition,
        MultiplayerSession host,
        MultiplayerSession client)
    {
        var timeout = Stopwatch.StartNew();
        while (!condition())
        {
            if (timeout.Elapsed > PumpTimeout)
            {
                throw new TimeoutException(
                    $"Lobby condition timed out. Host: {host.StatusText}; Client: {client.StatusText}");
            }

            host.Update(TimeSpan.Zero);
            client.Update(TimeSpan.Zero);
            Thread.Sleep(2);
        }
    }

    /// <summary>
    /// Reserves and releases an ephemeral local UDP port.
    /// </summary>
    /// <returns>The available UDP port.</returns>
    private static int ReserveUdpPort()
    {
        using var socket = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)socket.Client.LocalEndPoint!).Port;
    }
}
