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


using System.Net;
using System.Net.Sockets;
using GameApp.Multiplayer;
using GameApp.Networking;
using GameApp.Saves;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Combat;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies the session behind "Start Single Player": the lobby and match of a host without a
/// network endpoint.
/// </summary>
public sealed class SinglePlayerSessionTests : IDisposable
{
    private const string MapName = "MLTI_02";

    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "cce-single-player-tests-" + Guid.NewGuid().ToString("N"));

    /// <summary>Removes the temporary save directory.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    /// <summary>A local session owns its lobby at once, because nobody has to connect.</summary>
    [Fact]
    public void LocalSessionOwnsItsLobby()
    {
        using MultiplayerSession session = MultiplayerSession.StartLocal("Player", [MapName]);

        session.Update(TimeSpan.FromMilliseconds(50));

        Assert.True(session.IsLocal);
        Assert.True(session.IsHost);
        Assert.Equal(MultiplayerSessionPhase.Lobby, session.Phase);
        Assert.False(session.ClientConnected);
    }

    /// <summary>A local match has nobody to write to, so its message button stays locked.</summary>
    [Fact]
    public void LocalMatchCannotSendMessages()
    {
        using MultiplayerSession session = StartMatch();

        Assert.False(session.CanSendMessages);

        session.SendChatMessage("nobody is listening");
        Assert.False(session.TryTakeChatMessage(out _));
    }

    /// <summary>A session reached over the network is not local.</summary>
    [Fact]
    public void HostSessionIsNotLocal()
    {
        using MultiplayerSession session = MultiplayerSession.StartHost(
            ReserveUdpPort(),
            "Player",
            [MapName]);

        Assert.True(session.IsHost);
        Assert.False(session.IsLocal);
    }

    /// <summary>A local match plays with the values of the combat balance file.</summary>
    [Fact]
    public void LocalMatchUsesTheCombatBalanceFile()
    {
        Directory.CreateDirectory(_directory);
        string path = Path.Combine(_directory, CombatBalanceFile.FileName);
        File.WriteAllText(path, """{ "definitions": [ { "id": 6, "armor": 64 } ] }""");
        using MultiplayerSession session = MultiplayerSession.StartLocal("Player", [MapName]);
        session.EnsureLobbyOpponent();
        session.CombatBalancePath = path;

        session.StartGame();

        Assert.NotNull(session.State);
        Assert.Equal(64, session.State.CombatBalance.GetBaseArmor(6));
    }

    /// <summary>
    /// A broken combat balance file keeps the match from starting and says why, instead of
    /// quietly playing with the default values.
    /// </summary>
    [Fact]
    public void BrokenCombatBalanceFileKeepsTheMatchFromStarting()
    {
        Directory.CreateDirectory(_directory);
        string path = Path.Combine(_directory, CombatBalanceFile.FileName);
        File.WriteAllText(path, """{ "definitions": [ { "id": 999, "armor": 1 } ] }""");
        using MultiplayerSession session = MultiplayerSession.StartLocal("Player", [MapName]);
        session.EnsureLobbyOpponent();
        session.CombatBalancePath = path;

        session.StartGame();

        Assert.Null(session.State);
        Assert.Equal(MultiplayerSessionPhase.Lobby, session.Phase);
        Assert.StartsWith(CombatBalanceFile.FileName, session.StatusText);
    }

    /// <summary>A fresh lobby offers a working Start Game button.</summary>
    [Fact]
    public void FreshLobbyGetsAComputerOpponent()
    {
        using MultiplayerSession session = MultiplayerSession.StartLocal("Player", [MapName]);
        Assert.False(session.CanStartGame);

        session.EnsureLobbyOpponent();

        Assert.True(session.CanStartGame);
        MultiplayerLobbyPlayer opponent = session.LobbyPlayers[1];
        Assert.Equal(MultiplayerLobbyPlayerType.Ai, opponent.PlayerType);
        Assert.Equal(PlayerAiSelection.LegacyDefaultFactoryId, opponent.AiSelection!.FactoryId);
    }

    /// <summary>A lobby that already has an opponent stays as the player configured it.</summary>
    [Fact]
    public void ConfiguredOpponentsStayUntouched()
    {
        using MultiplayerSession session = MultiplayerSession.StartLocal("Player", [MapName]);
        session.CycleLobbyValue(3, MultiplayerLobbyField.Control, 1);

        session.EnsureLobbyOpponent();

        Assert.Equal(MultiplayerLobbyPlayerType.Empty, session.LobbyPlayers[1].PlayerType);
        Assert.Equal(MultiplayerLobbyPlayerType.Ai, session.LobbyPlayers[2].PlayerType);
    }

    /// <summary>The lobby names itself and says what is missing when nobody can be fought.</summary>
    [Fact]
    public void LobbyExplainsAMissingOpponent()
    {
        using MultiplayerSession session = MultiplayerSession.StartLocal("Player", [MapName]);
        session.EnsureLobbyOpponent();
        var view = new MultiplayerLobbyView(session);
        Assert.Equal("SINGLE PLAYER SKIRMISH", view.Heading);
        Assert.Equal(session.StatusText, view.StatusText);

        session.CycleLobbyValue(2, MultiplayerLobbyField.Control, 1);

        Assert.False(view.CanStartGame);
        Assert.Equal("Add a computer player to start the match", view.StatusText);
    }

    /// <summary>The player can pick every color, as no client needs one to stay free.</summary>
    [Fact]
    public void PlayerCanTakeEveryColor()
    {
        using MultiplayerSession session = MultiplayerSession.StartLocal("Player", [MapName]);

        var colors = new HashSet<int>();
        for (int step = 0; step < GameRules.PlayerColorCount; step++)
        {
            session.CycleLobbyValue(1, MultiplayerLobbyField.Color, 1);
            colors.Add(session.LobbyPlayers[0].ColorIndex);
        }

        Assert.Equal(GameRules.PlayerColorCount, colors.Count);
    }

    /// <summary>A hosted lobby keeps the color of the client that can still join.</summary>
    [Fact]
    public void HostedLobbyStillReservesTheClientsColor()
    {
        var lobby = new MultiplayerLobby(true, "Host");

        for (int step = 0; step < GameRules.PlayerColorCount; step++)
        {
            lobby.ChangePlayerValue(1, MultiplayerLobbyField.Color, 1);
            Assert.NotEqual(lobby.ClientPlayer.ColorIndex, lobby.HostPlayer.ColorIndex);
        }
    }

    /// <summary>The match runs and takes commands without anything to connect to.</summary>
    [Fact]
    public void MatchRunsWithoutANetworkEndpoint()
    {
        using MultiplayerSession session = StartMatch();

        AdvanceTicks(session, GameRules.TicksPerSecond);

        Assert.Equal(MultiplayerSessionPhase.Playing, session.Phase);
        Assert.Equal(GameRules.TicksPerSecond, session.State!.CurrentTick);
        Assert.NotNull(session.Commands);
    }

    /// <summary>A saved skirmish continues in a new local session without waiting for anyone.</summary>
    [Fact]
    public void SavedMatchResumesWithoutANetworkEndpoint()
    {
        var store = new GameSaveStore(_directory);
        GameSaveDocument document;
        using (MultiplayerSession session = StartMatch())
        {
            AdvanceTicks(session, GameRules.TicksPerSecond);
            document = GameSaveStore.Read(store.Write(session.CreateSave(
                GameSaveKind.Manual,
                "Skirmish")));
        }

        Assert.False(document.Header.HasRemoteParticipant);

        using MultiplayerSession resumed = MultiplayerSession.StartLocal(
            "Player",
            [document.Header.MapSelection]);
        resumed.LoadSave(document, CreateLevel());
        Assert.False(resumed.IsWaitingForResumingClient);

        resumed.StartResumedMatch();
        AdvanceTicks(resumed, GameRules.TicksPerSecond);

        Assert.Equal(MultiplayerSessionPhase.Playing, resumed.Phase);
        Assert.Equal(GameRules.TicksPerSecond * 2, resumed.State!.CurrentTick);
    }

    /// <summary>A save with a second person still needs a network endpoint to resume.</summary>
    [Fact]
    public void SaveWithASecondHumanNamesTheRemoteParticipant()
    {
        var lobby = new MultiplayerLobby(true, "Host");
        Assert.True(lobby.ConnectClient());

        var header = new GameSaveHeader(
            DateTimeOffset.UtcNow,
            GameSaveKind.Manual,
            "Two humans",
            MapName,
            0,
            lobby.HostPlayer.SlotId,
            lobby.HostPlayer.SlotId,
            lobby.ClientPlayer.SlotId,
            lobby.Players,
            lobby.MatchOptions);

        Assert.True(header.HasRemoteParticipant);
    }

    /// <summary>
    /// Starts a match against the default computer opponent.
    /// </summary>
    /// <returns>The running session.</returns>
    private static MultiplayerSession StartMatch()
    {
        MultiplayerSession session = MultiplayerSession.StartLocal("Player", [MapName]);
        session.EnsureLobbyOpponent();
        session.StartGame();
        session.AttachGameplayLevel(CreateLevel());
        return session;
    }

    /// <summary>
    /// Advances a session by a number of simulation ticks.
    /// </summary>
    /// <param name="session">The running session.</param>
    /// <param name="ticks">The number of ticks to advance.</param>
    private static void AdvanceTicks(MultiplayerSession session, int ticks)
    {
        var tickTime = TimeSpan.FromSeconds(1d / GameRules.TicksPerSecond);
        for (int tick = 0; tick < ticks; tick++)
        {
            session.Update(tickTime);
        }
    }

    /// <summary>
    /// Reserves a free UDP port for one test session.
    /// </summary>
    /// <returns>The reserved port.</returns>
    private static int ReserveUdpPort()
    {
        using var probe = new UdpClient(0, AddressFamily.InterNetwork);
        return ((IPEndPoint)probe.Client.LocalEndPoint!).Port;
    }

    /// <summary>
    /// Creates an empty level with a start position for every slot.
    /// </summary>
    /// <returns>The prepared level.</returns>
    private static GameLevel CreateLevel()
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
}
