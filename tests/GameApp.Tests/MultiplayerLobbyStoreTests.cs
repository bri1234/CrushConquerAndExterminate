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

using GameApp.Application;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies that the lobby a host configured survives a restart of the application.
/// </summary>
public sealed class MultiplayerLobbyStoreTests
{
    /// <summary>
    /// Restores every remembered slot value and match rule unchanged.
    /// </summary>
    [Fact]
    public void LobbyRoundTripPreservesSlotsAndMatchOptions()
    {
        string directory = CreateTemporaryDirectory();
        try
        {
            var store = new MultiplayerLobbyStore(
                Path.Combine(directory, "nested", "lobby.json"));
            var lobby = new MultiplayerLobby(true, "Host", ["MAP A", "MAP B"]);
            lobby.ChangePlayerValue(2, MultiplayerLobbyField.Control, 1);
            lobby.SetAiSelection(2, new PlayerAiSelection("test-ai", "rush"));
            lobby.SetAiSelection(2, new PlayerAiSelection("test-ai", "economic"));
            lobby.ChangePlayerValue(2, MultiplayerLobbyField.TeamId, 1);
            lobby.ChangePlayerValue(1, MultiplayerLobbyField.StartPosition, 1);
            lobby.ChangeMatchOption(MultiplayerMatchOption.FogOfWar, 1);
            lobby.ChangeMatchOption(MultiplayerMatchOption.MapSelection, 1);

            store.Save(lobby.Players, lobby.MatchOptions);

            Assert.True(store.TryLoad(
                out IReadOnlyList<MultiplayerLobbySlotDefaults> slots,
                out MultiplayerMatchOptions matchOptions));
            Assert.Equal(GameRules.MaximumPlayerCount, slots.Count);
            for (int index = 0; index < slots.Count; index++)
            {
                MultiplayerLobbyPlayer expected = lobby.Players[index];
                Assert.Equal(expected.PlayerType, slots[index].Control);
                Assert.Equal(expected.TeamId, slots[index].TeamId);
                Assert.Equal(expected.Faction, slots[index].Faction);
                Assert.Equal(expected.ColorIndex, slots[index].ColorIndex);
                Assert.Equal(expected.StartPosition, slots[index].StartPosition);
                Assert.Equal(expected.AiSelection?.FactoryId, slots[index].AiSelection?.FactoryId);
                Assert.Equal(
                    expected.AiSelection?.ConfigurationId,
                    slots[index].AiSelection?.ConfigurationId);
                Assert.Equal(expected.AiSelection?.FactoryId, slots[index].AiSelection?.FactoryId);
                Assert.Equal(
                    expected.AiSelection?.ConfigurationId,
                    slots[index].AiSelection?.ConfigurationId);
            }

            Assert.Equal(lobby.MatchOptions.FogOfWar, matchOptions.FogOfWar);
            Assert.Equal(lobby.MatchOptions.MapSelection, matchOptions.MapSelection);
            Assert.Equal(lobby.MatchOptions.Resources, matchOptions.Resources);
            Assert.Equal(lobby.MatchOptions.AiSkill, matchOptions.AiSkill);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// Reports no remembered lobby when the file was never written.
    /// </summary>
    [Fact]
    public void MissingLobbyFileRemembersNothing()
    {
        string directory = CreateTemporaryDirectory();
        try
        {
            var store = new MultiplayerLobbyStore(Path.Combine(directory, "lobby.json"));

            Assert.False(store.TryLoad(out _, out _));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// Refuses a document that does not describe all eight slots.
    /// </summary>
    /// <remarks>
    /// A shorter list gives no way to tell which slot a value belonged to, so the file is
    /// dropped as a whole instead of being guessed at.
    /// </remarks>
    [Fact]
    public void LobbyWithoutEightSlotsIsRefused()
    {
        string directory = CreateTemporaryDirectory();
        try
        {
            string path = Path.Combine(directory, "lobby.json");
            File.WriteAllText(path, "{\"players\":[{\"control\":\"Ai\"}]}");

            Assert.False(new MultiplayerLobbyStore(path).TryLoad(out _, out _));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// Leaves an unreadable value unset instead of failing the whole file.
    /// </summary>
    [Fact]
    public void UnreadableValuesFallBackOnTheirOwn()
    {
        string directory = CreateTemporaryDirectory();
        try
        {
            string path = Path.Combine(directory, "lobby.json");
            string slots = string.Join(
                ',',
                Enumerable.Repeat(
                    "{\"control\":\"Overlord\",\"teamId\":99,\"faction\":\"Aliens\"," +
                    "\"colorIndex\":-1,\"startPosition\":0}",
                    GameRules.MaximumPlayerCount));
            File.WriteAllText(
                path,
                "{\"players\":[" + slots + "]," +
                "\"matchOptions\":{\"resources\":12345,\"aiSkill\":\"Godlike\"," +
                "\"maximumTechLevel\":42,\"fogOfWar\":\"Off\"}}");

            Assert.True(new MultiplayerLobbyStore(path).TryLoad(
                out IReadOnlyList<MultiplayerLobbySlotDefaults> restored,
                out MultiplayerMatchOptions matchOptions));

            var defaults = new MultiplayerMatchOptions();
            Assert.All(restored, slot =>
            {
                Assert.Null(slot.Control);
                Assert.Null(slot.Faction);
                Assert.Equal(99, slot.TeamId);
                Assert.Equal(-1, slot.ColorIndex);
                Assert.Equal(0, slot.StartPosition);
            });
            Assert.Equal(defaults.Resources, matchOptions.Resources);
            Assert.Equal(defaults.AiSkill, matchOptions.AiSkill);
            Assert.Equal(defaults.MaximumTechLevel, matchOptions.MaximumTechLevel);
            Assert.Equal(MultiplayerFogOfWarMode.Off, matchOptions.FogOfWar);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// Stores the lobby beside the application settings.
    /// </summary>
    [Fact]
    public void LobbyLivesBesideTheSettingsFile()
    {
        string settingsPath = GameSettingsStore.GetDefaultFilePath("settings.json");

        string lobbyPath = MultiplayerLobbyStore.CreateDefault().FilePath;

        Assert.Equal(Path.GetDirectoryName(settingsPath), Path.GetDirectoryName(lobbyPath));
        Assert.Equal("lobby.json", Path.GetFileName(lobbyPath));
    }

    /// <summary>
    /// Keeps the single-player lobby apart from the one configured for hosting.
    /// </summary>
    [Fact]
    public void SinglePlayerLobbyHasItsOwnFile()
    {
        string lobbyPath = MultiplayerLobbyStore.CreateDefault().FilePath;

        string singlePlayerPath = MultiplayerLobbyStore.CreateDefaultSinglePlayer().FilePath;

        Assert.Equal(Path.GetDirectoryName(lobbyPath), Path.GetDirectoryName(singlePlayerPath));
        Assert.NotEqual(lobbyPath, singlePlayerPath);
    }

    /// <summary>
    /// Creates an empty directory for one test.
    /// </summary>
    /// <returns>The created directory path.</returns>
    private static string CreateTemporaryDirectory()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "cce-lobby-store-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }
}
