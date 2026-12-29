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
using GameApp.Networking;
using GameApp.Saves;
using GameApp.Simulation;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies that a saved match resumes exactly where it stopped.
/// </summary>
public sealed class SaveGameResumeTests : IDisposable
{
    private const int RidgeColumn = 40;
    private const int RidgeRow = 30;

    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "cce-resume-tests-" + Guid.NewGuid().ToString("N"));

    /// <summary>Removes the temporary save directory.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    /// <summary>
    /// Verifies that a resumed match holds the state, the tick, and the terrain of the save.
    /// </summary>
    /// <remarks>
    /// The state hash covers every entity, production order, resource, and statistic, so an
    /// equal hash is the whole simulation returning unchanged. The terrain is checked
    /// separately because it deliberately travels outside the save: it comes from the map the
    /// player owns, and a resumed match that lost it would let units cross water and cliffs.
    /// </remarks>
    [Fact]
    public void ResumedMatchRestoresStateTickAndTerrain()
    {
        var store = new GameSaveStore(_directory);
        ulong savedHash;
        int savedTick;
        GameSaveDocument document;

        using (MultiplayerSession host = StartHostMatch())
        {
            AdvanceTicks(host, GameRules.TicksPerSecond * 3);
            savedTick = host.State!.CurrentTick;
            savedHash = GameStateHasher.Compute(host.State);
            document = GameSaveStore.Read(store.Write(host.CreateSave(
                GameSaveKind.Manual,
                "Resume test")));
        }

        Assert.Equal(savedTick, document.Header.CurrentTick);

        using MultiplayerSession resumed = MultiplayerSession.StartHost(
            ReserveUdpPort(),
            "Host Player",
            [document.Header.MapSelection]);
        resumed.LoadSave(document, CreateLevel());
        resumed.StartResumedMatch();

        Assert.Equal(MultiplayerSessionPhase.Playing, resumed.Phase);
        Assert.Equal(savedTick, resumed.State!.CurrentTick);
        Assert.Equal(savedHash, GameStateHasher.Compute(resumed.State));
        Assert.Equal(
            TerrainAttribute.Impassable,
            resumed.State.Map.Tiles[RidgeColumn, RidgeRow].Terrain);

        AdvanceTicks(resumed, GameRules.TicksPerSecond);

        Assert.True(resumed.State.CurrentTick > savedTick);
    }

    /// <summary>Restores session pacing separately from the saved simulation and applies it only after resuming.</summary>
    [Fact]
    public void SaveRestoresSelectedSpeed()
    {
        using var host = StartHostMatch();
        host.SetMatchSpeed(SimulationSpeed.Quadruple);
        var document = GameSaveCodec.Deserialize(GameSaveCodec.Serialize(host.CreateSave(GameSaveKind.Manual, "Fast match")));
        using var resumed = MultiplayerSession.StartHost(ReserveUdpPort(), "Host Player", [document.Header.MapSelection]);
        resumed.LoadSave(document, CreateLevel());
        Assert.Equal(SimulationSpeed.Quadruple, resumed.MatchSpeed);
        int tick = resumed.State!.CurrentTick;
        resumed.Update(TimeSpan.FromSeconds(1));
        Assert.Equal(tick, resumed.State.CurrentTick);
        resumed.StartResumedMatch();
        resumed.Update(TimeSpan.FromMilliseconds(50));
        Assert.Equal(tick + 4, resumed.State.CurrentTick);
    }

    /// <summary>
    /// Verifies that the level the match is drawn from holds the restored entities.
    /// </summary>
    /// <remarks>
    /// A fresh match has the level and the state share one map object, and the renderer draws
    /// the level's. A resumed state used to keep the map that came out of its snapshot, so the
    /// simulation ran correctly on a map nobody drew while the player looked at an empty
    /// battlefield. Checking the state alone cannot see that, which is why this test looks at
    /// the level.
    /// </remarks>
    [Fact]
    public void ResumedLevelHoldsTheRestoredEntities()
    {
        var store = new GameSaveStore(_directory);
        GameSaveDocument document;
        int savedEntityCount;
        using (MultiplayerSession host = StartHostMatch())
        {
            AdvanceTicks(host, GameRules.TicksPerSecond);
            savedEntityCount = host.State!.Map.Entities.Count;
            document = GameSaveStore.Read(store.Write(host.CreateSave(
                GameSaveKind.Manual,
                "Visible entities")));
        }

        Assert.True(savedEntityCount > 0);

        GameLevel level = CreateLevel();
        using MultiplayerSession resumed = MultiplayerSession.StartHost(
            ReserveUdpPort(),
            "Host Player",
            [document.Header.MapSelection]);
        resumed.LoadSave(document, level);

        Assert.Same(level.Map, resumed.State!.Map);
        Assert.Equal(savedEntityCount, level.Map.Entities.Count);
        Assert.Equal(
            TerrainAttribute.Impassable,
            level.Map.Tiles[RidgeColumn, RidgeRow].Terrain);
    }

    /// <summary>
    /// Verifies that a resumed match keeps the restored entities after they were moved.
    /// </summary>
    /// <remarks>
    /// The check focuses on preserving the restored map and entity collection while simulation ticks
    /// continue. The armed starting units of this small level stand close enough to fight, and the seed
    /// of the debug match is random, so a unit can die in those twenty seconds. Only such a unit may be
    /// missing; counting it as lost made this test fail in about one run out of four.
    /// </remarks>
    [Fact]
    public void ResumedMatchKeepsRestoredEntitiesAfterTheMove()
    {
        var store = new GameSaveStore(_directory);
        GameSaveDocument document;
        using (MultiplayerSession host = StartHostMatch())
        {
            AdvanceTicks(host, GameRules.TicksPerSecond * 5);
            document = GameSaveStore.Read(store.Write(host.CreateSave(
                GameSaveKind.Manual,
                "Production")));
        }

        GameLevel level = CreateLevel();
        using MultiplayerSession resumed = MultiplayerSession.StartHost(
            ReserveUdpPort(),
            "Host Player",
            [document.Header.MapSelection]);
        resumed.LoadSave(document, level);
        resumed.StartResumedMatch();
        int entityCount = resumed.State!.Map.Entities.Count;
        int lossesBefore = CountLosses(resumed);
        AdvanceTicks(resumed, GameRules.TicksPerSecond * 20);

        Assert.Same(level.Map, resumed.State.Map);
        Assert.Equal(resumed.State.Map.Entities.Count, level.Map.Entities.Count);
        Assert.True(
            resumed.State.Map.Entities.Count >= entityCount - (CountLosses(resumed) - lossesBefore),
            "The resumed match lost entities while running.");
    }

    /// <summary>
    /// Counts the units all players of a session have lost in combat so far.
    /// </summary>
    /// <param name="session">The running session.</param>
    /// <returns>The sum of every player's losses.</returns>
    private static int CountLosses(MultiplayerSession session) =>
        session.State!.Production.Players.Values.Sum(player => player.Losses);

    /// <summary>
    /// Verifies that resuming does not create a second starting force.
    /// </summary>
    /// <remarks>
    /// The regular map attachment spawns every player's starting units. Reusing it for a save
    /// would put a fresh army next to the one the save already contains.
    /// </remarks>
    [Fact]
    public void ResumedMatchCreatesNoSecondStartingForce()
    {
        var store = new GameSaveStore(_directory);
        GameSaveDocument document;
        int savedEntityCount;

        using (MultiplayerSession host = StartHostMatch())
        {
            AdvanceTicks(host, GameRules.TicksPerSecond);
            savedEntityCount = host.State!.Map.Entities.Count;
            document = GameSaveStore.Read(store.Write(host.CreateSave(
                GameSaveKind.Autosave,
                "Entity count")));
        }

        using MultiplayerSession resumed = MultiplayerSession.StartHost(
            ReserveUdpPort(),
            "Host Player",
            [document.Header.MapSelection]);
        resumed.LoadSave(document, CreateLevel());

        Assert.Equal(savedEntityCount, resumed.State!.Map.Entities.Count);
    }

    /// <summary>
    /// Verifies that the resumed level knows every player, so the renderer finds their colours.
    /// </summary>
    [Fact]
    public void ResumedLevelKnowsEveryPlayer()
    {
        var store = new GameSaveStore(_directory);
        GameSaveDocument document;
        using (MultiplayerSession host = StartHostMatch())
        {
            AdvanceTicks(host, GameRules.TicksPerSecond);
            document = GameSaveStore.Read(store.Write(host.CreateSave(
                GameSaveKind.Manual,
                "Colours")));
        }

        GameLevel level = CreateLevel();
        using MultiplayerSession resumed = MultiplayerSession.StartHost(
            ReserveUdpPort(),
            "Host Player",
            [document.Header.MapSelection]);
        resumed.LoadSave(document, level);

        foreach (int playerId in resumed.State!.Production.Players.Keys)
        {
            GamePlayer levelPlayer = Assert.Single(
                level.Players,
                player => player.Id == playerId);
            Assert.Equal(
                document.Header.Players[playerId - 1].ColorIndex,
                levelPlayer.ColorIndex);
        }
    }

    /// <summary>
    /// Verifies that a save whose map is unavailable is refused with a readable reason.
    /// </summary>
    [Fact]
    public void SaveWithAnUnknownMapIsRefused()
    {
        var store = new GameSaveStore(_directory);
        GameSaveDocument document;
        using (MultiplayerSession host = StartHostMatch())
        {
            AdvanceTicks(host, GameRules.TicksPerSecond);
            document = GameSaveStore.Read(store.Write(host.CreateSave(
                GameSaveKind.Manual,
                "Missing map")));
        }

        // A level of different dimensions stands in for a map that is not the saved one.
        using MultiplayerSession resumed = MultiplayerSession.StartHost(
            ReserveUdpPort(),
            "Host Player",
            [document.Header.MapSelection]);

        Assert.Throws<ArgumentException>(
            () => resumed.LoadSave(document, new GameLevel(new GameMap(64, 64))));
    }

    /// <summary>
    /// Verifies that entering the match screen does not attach the level a second time.
    /// </summary>
    /// <remarks>
    /// This is the seam the first resume attempt broke on. The load path restored the state
    /// correctly and then handed over to the normal match entry, which attached the level again
    /// and reconfigured the rules of a simulation that was already running. Every part was
    /// tested on its own; the step between them was not.
    /// </remarks>
    [Fact]
    public void EnteringAResumedMatchDoesNotAttachTheLevelTwice()
    {
        var store = new GameSaveStore(_directory);
        GameSaveDocument document;
        using (MultiplayerSession host = StartHostMatch())
        {
            AdvanceTicks(host, GameRules.TicksPerSecond);
            document = GameSaveStore.Read(store.Write(host.CreateSave(
                GameSaveKind.Manual,
                "Second attach")));
        }

        using MultiplayerSession resumed = MultiplayerSession.StartHost(
            ReserveUdpPort(),
            "Host Player",
            [document.Header.MapSelection]);
        GameLevel level = CreateLevel();
        resumed.LoadSave(document, level);
        int entityCount = resumed.State!.Map.Entities.Count;
        int tick = resumed.State.CurrentTick;

        // This is what the match screen does when it is entered.
        resumed.EnsureGameplayLevel(level);

        Assert.Equal(entityCount, resumed.State.Map.Entities.Count);
        Assert.Equal(tick, resumed.State.CurrentTick);
        Assert.True(resumed.IsGameplayLevelAttached);
    }

    /// <summary>
    /// Verifies that a fresh match still attaches its level exactly once.
    /// </summary>
    [Fact]
    public void EnteringAFreshMatchAttachesTheLevelOnce()
    {
        using MultiplayerSession host = MultiplayerSession.StartHost(
            ReserveUdpPort(),
            "Host Player",
            ["MLTI_02"]);
        host.StartDebugMatchWithAi();
        GameLevel level = CreateLevel();

        host.EnsureGameplayLevel(level);
        int entityCount = host.State!.Map.Entities.Count;
        host.EnsureGameplayLevel(level);

        Assert.Equal(entityCount, host.State.Map.Entities.Count);
        Assert.True(host.IsGameplayLevelAttached);
    }

    /// <summary>
    /// Verifies that a restored match waits instead of running on.
    /// </summary>
    /// <remarks>
    /// Simulation ticks only run in the playing phase, so keeping the restored match in the
    /// lobby phase is what freezes it at the tick it was saved at.
    /// </remarks>
    [Fact]
    public void RestoredMatchStaysFrozenUntilItIsContinued()
    {
        var store = new GameSaveStore(_directory);
        GameSaveDocument document;
        using (MultiplayerSession host = StartHostMatch())
        {
            AdvanceTicks(host, GameRules.TicksPerSecond);
            document = GameSaveStore.Read(store.Write(host.CreateSave(
                GameSaveKind.Manual,
                "Frozen")));
        }

        using MultiplayerSession resumed = MultiplayerSession.StartHost(
            ReserveUdpPort(),
            "Host Player",
            [document.Header.MapSelection]);
        resumed.LoadSave(document, CreateLevel());

        Assert.Equal(MultiplayerSessionPhase.Lobby, resumed.Phase);
        Assert.True(resumed.IsResumePending);
        Assert.False(resumed.CanStartGame);

        AdvanceTicks(resumed, GameRules.TicksPerSecond * 3);

        Assert.Equal(document.Header.CurrentTick, resumed.State!.CurrentTick);

        resumed.StartResumedMatch();

        Assert.Equal(MultiplayerSessionPhase.Playing, resumed.Phase);
        Assert.False(resumed.IsResumePending);

        AdvanceTicks(resumed, GameRules.TicksPerSecond);

        Assert.True(resumed.State.CurrentTick > document.Header.CurrentTick);
    }

    /// <summary>
    /// Verifies that a match against computer players alone continues without waiting.
    /// </summary>
    [Fact]
    public void ComputerOnlyMatchContinuesWithoutWaiting()
    {
        var store = new GameSaveStore(_directory);
        GameSaveDocument document;
        using (MultiplayerSession host = StartHostMatch())
        {
            AdvanceTicks(host, GameRules.TicksPerSecond);
            document = GameSaveStore.Read(store.Write(host.CreateSave(
                GameSaveKind.Manual,
                "No humans")));
        }

        using MultiplayerSession resumed = MultiplayerSession.StartHost(
            ReserveUdpPort(),
            "Host Player",
            [document.Header.MapSelection]);
        resumed.LoadSave(document, CreateLevel());

        Assert.False(resumed.IsWaitingForResumingClient);
    }

    /// <summary>
    /// Verifies that a computer player may share the human's color without breaking the save.
    /// </summary>
    /// <remarks>
    /// The lobby lets every computer player take any color, and the slot reserved for a joining
    /// client can hold one. The rule against duplicates only concerns two humans.
    /// </remarks>
    [Fact]
    public void ComputerPlayerInTheHumansColorDoesNotBreakTheSave()
    {
        var store = new GameSaveStore(_directory);
        GameSaveDocument document;
        using (MultiplayerSession host = MultiplayerSession.StartHost(
            ReserveUdpPort(),
            "Host Player",
            ["MLTI_02"]))
        {
            host.CycleLobbyValue(2, MultiplayerLobbyField.Control, 1);
            host.CycleLobbyValue(2, MultiplayerLobbyField.Color, -1);
            Assert.Equal(host.LobbyPlayers[0].ColorIndex, host.LobbyPlayers[1].ColorIndex);
            host.StartGame();
            host.AttachGameplayLevel(CreateLevel());
            document = GameSaveStore.Read(store.Write(host.CreateSave(
                GameSaveKind.Manual,
                "Shared color")));
        }

        using MultiplayerSession resumed = MultiplayerSession.StartHost(
            ReserveUdpPort(),
            "Host Player",
            [document.Header.MapSelection]);
        resumed.LoadSave(document, CreateLevel());

        Assert.Equal(
            resumed.LobbyPlayers[0].ColorIndex,
            resumed.LobbyPlayers[1].ColorIndex);
    }

    /// <summary>Falls back to an AI's default when a saved preset is no longer available.</summary>
    [Fact]
    public void ResumedMatchFallsBackFromAnUnavailableAiPreset()
    {
        var store = new GameSaveStore(_directory);
        GameSaveDocument document;
        int randomSeed;
        using (MultiplayerSession host = StartHostMatch())
        {
            AdvanceTicks(host, GameRules.TicksPerSecond);
            randomSeed = host.State!.RandomSeed;
            document = GameSaveStore.Read(store.Write(host.CreateSave(
                GameSaveKind.Manual,
                "Removed AI preset")));
        }

        MultiplayerLobbyPlayer computer = document.Header.Players.Single(
            player => player.PlayerType == MultiplayerLobbyPlayerType.Ai);
        computer.AiSelection = new PlayerAiSelection(
            PresetPlayerAiFactory.FactoryId,
            "removed-preset");
        using MultiplayerSession resumed = MultiplayerSession.StartHost(
            ReserveUdpPort(),
            "Host Player",
            [document.Header.MapSelection]);

        resumed.LoadSave(document, CreateLevel());
        resumed.StartResumedMatch();
        int savedTick = resumed.State!.CurrentTick;
        AdvanceTicks(resumed, GameRules.TicksPerSecond);

        Assert.Equal(randomSeed, resumed.State.RandomSeed);
        Assert.True(resumed.State.CurrentTick > savedTick);
        PlayerAiSelection resolved = Assert.IsType<PlayerAiSelection>(
            resumed.LobbyPlayers.Single(
                player => player.PlayerType == MultiplayerLobbyPlayerType.Ai)
            .AiSelection);
        Assert.Equal(PresetPlayerAiFactory.FactoryId, resolved.FactoryId);
        Assert.Null(resolved.ConfigurationId);
    }

    /// <summary>
    /// Verifies that only a host can produce a save.
    /// </summary>
    [Fact]
    public void ClientCannotSave()
    {
        using MultiplayerSession client = MultiplayerSession.StartClient(
            IPAddress.Loopback.ToString(),
            ReserveUdpPort(),
            "Client Player",
            ["MLTI_02"]);

        Assert.Throws<InvalidOperationException>(
            () => client.CreateSave(GameSaveKind.Manual, "Nope"));
    }

    /// <summary>
    /// Starts a host match against one computer player on the test level.
    /// </summary>
    /// <returns>The running host session.</returns>
    private static MultiplayerSession StartHostMatch()
    {
        MultiplayerSession host = MultiplayerSession.StartHost(
            ReserveUdpPort(),
            "Host Player",
            ["MLTI_02"]);
        host.StartDebugMatchWithAi();
        host.AttachGameplayLevel(CreateLevel());
        return host;
    }

    /// <summary>
    /// Advances a host session by a number of simulation ticks.
    /// </summary>
    /// <param name="host">The running host session.</param>
    /// <param name="ticks">The number of ticks to advance.</param>
    private static void AdvanceTicks(MultiplayerSession host, int ticks)
    {
        var tickTime = TimeSpan.FromSeconds(1d / GameRules.TicksPerSecond);
        for (int tick = 0; tick < ticks; tick++)
        {
            host.Update(tickTime);
        }
    }

    /// <summary>
    /// Creates the test level with one impassable ridge in its terrain.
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

    /// <summary>
    /// Reserves a free UDP port for one test session.
    /// </summary>
    /// <returns>The reserved port.</returns>
    private static int ReserveUdpPort()
    {
        using var probe = new UdpClient(0, AddressFamily.InterNetwork);
        return ((IPEndPoint)probe.Client.LocalEndPoint!).Port;
    }
}
