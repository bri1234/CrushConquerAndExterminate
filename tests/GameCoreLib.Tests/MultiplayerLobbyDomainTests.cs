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
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies multiplayer lobby rules without networking or graphics.
/// </summary>
public sealed class MultiplayerLobbyDomainTests
{
    /// <summary>Stores a factory and configuration independently for each AI slot.</summary>
    [Fact]
    public void AiSlotKeepsItsExplicitSelection()
    {
        var lobby = new MultiplayerLobby(true, "Host");
        lobby.ChangePlayerValue(2, MultiplayerLobbyField.Control, 1);

        lobby.SetAiSelection(2, new PlayerAiSelection("test-ai", "aggressive"));

        Assert.Equal("test-ai", lobby.Players[1].AiSelection?.FactoryId);
        Assert.Equal("aggressive", lobby.Players[1].AiSelection?.ConfigurationId);
        Assert.Null(lobby.HostPlayer.AiSelection);
    }

    /// <summary>Cycles an AI slot through the registered computer players in both directions.</summary>
    [Fact]
    public void AiSlotCyclesThroughTheAvailableComputerPlayers()
    {
        MultiplayerLobby lobby = CreateLobbyWithAiOptions();
        lobby.ChangePlayerValue(2, MultiplayerLobbyField.Control, 1);

        lobby.ChangePlayerValue(2, MultiplayerLobbyField.Ai, 1);
        PlayerAiSelection? second = lobby.Players[1].AiSelection;
        lobby.ChangePlayerValue(2, MultiplayerLobbyField.Ai, 1);
        PlayerAiSelection? third = lobby.Players[1].AiSelection;
        lobby.ChangePlayerValue(2, MultiplayerLobbyField.Ai, 1);
        PlayerAiSelection? wrapped = lobby.Players[1].AiSelection;
        lobby.ChangePlayerValue(2, MultiplayerLobbyField.Ai, -1);

        Assert.Equal("cycle-test-b", second?.FactoryId);
        Assert.Null(second?.ConfigurationId);
        Assert.Equal("cycle-test-c", third?.FactoryId);
        Assert.Equal("calm", third?.ConfigurationId);
        Assert.Equal(PlayerAiSelection.LegacyDefaultFactoryId, wrapped?.FactoryId);
        Assert.Equal("cycle-test-c", lobby.Players[1].AiSelection?.FactoryId);
    }

    /// <summary>Restricts the computer-player selection to host-owned AI slots.</summary>
    [Fact]
    public void OnlyTheHostEditsTheComputerPlayerOfAnAiSlot()
    {
        MultiplayerLobby lobby = CreateLobbyWithAiOptions();
        lobby.ChangePlayerValue(2, MultiplayerLobbyField.Control, 1);

        Assert.True(lobby.CanEdit(localIsHost: true, 2, MultiplayerLobbyField.Ai));
        Assert.False(lobby.CanEdit(localIsHost: false, 2, MultiplayerLobbyField.Ai));
        Assert.False(lobby.CanEdit(localIsHost: true, 1, MultiplayerLobbyField.Ai));
        Assert.False(lobby.CanEdit(localIsHost: true, 3, MultiplayerLobbyField.Ai));
        Assert.False(new MultiplayerLobby(true, "Host")
            .CanEdit(localIsHost: true, 2, MultiplayerLobbyField.Ai));
        Assert.Throws<InvalidDataException>(() =>
            lobby.ChangePlayerValue(1, MultiplayerLobbyField.Ai, 1));
    }

    /// <summary>Starts at the first option when the stored selection is no longer offered.</summary>
    [Fact]
    public void UnknownStoredSelectionCyclesToTheFirstOption()
    {
        MultiplayerLobby lobby = CreateLobbyWithAiOptions();
        lobby.ChangePlayerValue(2, MultiplayerLobbyField.Control, 1);
        lobby.SetAiSelection(2, new PlayerAiSelection("removed-test-ai", "gone"));

        lobby.ChangePlayerValue(2, MultiplayerLobbyField.Ai, 1);

        Assert.Equal(
            PlayerAiSelection.LegacyDefaultFactoryId,
            lobby.Players[1].AiSelection?.FactoryId);
    }

    /// <summary>Creates a host lobby offering three deterministic computer players.</summary>
    /// <returns>The lobby under test.</returns>
    private static MultiplayerLobby CreateLobbyWithAiOptions() =>
        new(
            true,
            "Host",
            ["MAP A"],
            [
                new PlayerAiOption(
                    new PlayerAiSelection(PlayerAiSelection.LegacyDefaultFactoryId),
                    "Basic"),
                new PlayerAiOption(new PlayerAiSelection("cycle-test-b"), "Test B"),
                new PlayerAiOption(
                    new PlayerAiSelection("cycle-test-c", "calm"),
                    "Test C / Calm"),
            ]);

    /// <summary>Uses the documented fallback when legacy slot data only says AI.</summary>
    [Fact]
    public void LegacyAiSlotUsesDefaultSelection()
    {
        var lobby = new MultiplayerLobby(true, "Host", ["MAP A"]);
        MultiplayerLobbySlotDefaults[] slots = Enumerable.Range(0, GameRules.MaximumPlayerCount)
            .Select(index => new MultiplayerLobbySlotDefaults(
                index == 1 ? MultiplayerLobbyPlayerType.Ai : null))
            .ToArray();

        lobby.RestoreDefaults(slots, new MultiplayerMatchOptions { MapSelection = "MAP A" });

        Assert.Equal(
            PlayerAiSelection.LegacyDefaultFactoryId,
            lobby.Players[1].AiSelection?.FactoryId);
    }

    /// <summary>Replaces removed remembered bots, including the observer's own AI slot.</summary>
    [Theory]
    [InlineData(1, "basic")]
    [InlineData(2, "basic")]
    [InlineData(2, "removed-test-ai")]
    public void RestoredRemovedAiUsesAvailableDefault(int slotId, string factoryId)
    {
        MultiplayerLobby lobby = CreateLobbyWithAiOptions();
        var slots = new MultiplayerLobbySlotDefaults[GameRules.MaximumPlayerCount];
        slots[slotId - 1] = new(MultiplayerLobbyPlayerType.Ai, TeamId: 3,
            AiSelection: new PlayerAiSelection(factoryId, "obsolete-preset"));

        lobby.RestoreDefaults(slots, new MultiplayerMatchOptions { MapSelection = "MAP A" });

        MultiplayerLobbyPlayer player = lobby.Players[slotId - 1];
        Assert.Equal(MultiplayerLobbyPlayerType.Ai, player.PlayerType);
        Assert.Equal(3, player.TeamId);
        Assert.Equal(PlayerAiSelection.LegacyDefaultFactoryId, player.AiSelection?.FactoryId);
        Assert.Null(player.AiSelection?.ConfigurationId);
        Assert.Equal(slotId == 1, lobby.IsHostObserving);
    }

    /// <summary>Keeps known factories and their opaque configurations, even outside the offered preset list.</summary>
    [Theory]
    [InlineData("cycle-test-c", "calm")]
    [InlineData("CYCLE-TEST-C", "custom-genome")]
    public void RestoredAvailableAiRetainsItsConfiguration(string factoryId, string configurationId)
    {
        MultiplayerLobby lobby = CreateLobbyWithAiOptions();
        var selection = new PlayerAiSelection(factoryId, configurationId);
        var slots = new MultiplayerLobbySlotDefaults[GameRules.MaximumPlayerCount];
        slots[1] = new(MultiplayerLobbyPlayerType.Ai, AiSelection: selection);

        lobby.RestoreDefaults(slots, new MultiplayerMatchOptions { MapSelection = "MAP A" });

        Assert.Same(selection, lobby.Players[1].AiSelection);
    }

    /// <summary>Uses the first offered option when the shipped default is unavailable.</summary>
    [Fact]
    public void RestoredRemovedAiFallsBackToAnOfferedOption()
    {
        var available = new PlayerAiSelection("custom-factory", "valid-preset");
        var lobby = new MultiplayerLobby(true, "Host", ["MAP A"], [new PlayerAiOption(available, "Custom")]);
        var slots = new MultiplayerLobbySlotDefaults[GameRules.MaximumPlayerCount];
        slots[1] = new(MultiplayerLobbyPlayerType.Ai, AiSelection: new PlayerAiSelection("basic"));

        lobby.RestoreDefaults(slots, new MultiplayerMatchOptions { MapSelection = "MAP A" });

        Assert.Same(available, lobby.Players[1].AiSelection);
    }

    /// <summary>Preserves opaque selections when a process was not given an AI catalog.</summary>
    [Fact]
    public void RestoringWithoutAiOptionsDoesNotGuessWhichFactoryExists()
    {
        var lobby = new MultiplayerLobby(true, "Host", ["MAP A"]);
        var selection = new PlayerAiSelection("remote-factory", "custom-genome");
        var slots = new MultiplayerLobbySlotDefaults[GameRules.MaximumPlayerCount];
        slots[1] = new(MultiplayerLobbyPlayerType.Ai, AiSelection: selection);

        lobby.RestoreDefaults(slots, new MultiplayerMatchOptions { MapSelection = "MAP A" });

        Assert.Same(selection, lobby.Players[1].AiSelection);
    }

    /// <summary>
    /// Assigns a client to the first empty slot without replacing an AI.
    /// </summary>
    [Fact]
    public void ConnectClientSkipsOccupiedAiSlot()
    {
        var lobby = new MultiplayerLobby(true, "Host");
        lobby.ChangePlayerValue(2, MultiplayerLobbyField.Control, 1);

        Assert.True(lobby.ConnectClient());

        Assert.Equal(3, lobby.ClientPlayer.SlotId);
        Assert.Equal(MultiplayerLobbyPlayerType.Ai, lobby.Players[1].PlayerType);
    }

    /// <summary>
    /// Keeps both human colors distinct when applying client-owned values.
    /// </summary>
    [Fact]
    public void ApplyClientValuesResolvesDuplicateHumanColor()
    {
        var lobby = new MultiplayerLobby(true, "Host");
        Assert.True(lobby.ConnectClient());

        lobby.ApplyClientValues(
            lobby.ClientPlayer.Faction,
            lobby.HostPlayer.ColorIndex,
            true,
            "Client");

        Assert.NotEqual(lobby.HostPlayer.ColorIndex, lobby.ClientPlayer.ColorIndex);
        Assert.True(lobby.ClientPlayer.IsReady);
    }

    /// <summary>
    /// Allows the host to edit AI values while rejecting empty slots.
    /// </summary>
    [Fact]
    public void CanEditDistinguishesAiAndEmptySlots()
    {
        var lobby = new MultiplayerLobby(true, "Host");
        lobby.ChangePlayerValue(2, MultiplayerLobbyField.Control, 1);

        Assert.True(lobby.CanEdit(true, 2, MultiplayerLobbyField.TeamId));
        Assert.False(lobby.CanEdit(true, 3, MultiplayerLobbyField.TeamId));
        Assert.False(lobby.CanEdit(false, 2, MultiplayerLobbyField.TeamId));
    }

    /// <summary>
    /// Hands the host slot to a computer player and takes it back with the original name.
    /// </summary>
    [Fact]
    public void HostSlotTogglesBetweenPlayingAndObserving()
    {
        var lobby = new MultiplayerLobby(true, "Host");

        lobby.ChangePlayerValue(1, MultiplayerLobbyField.Control, 1);

        Assert.True(lobby.IsHostObserving);
        Assert.Equal(MultiplayerLobbyPlayerType.Ai, lobby.HostPlayer.PlayerType);
        Assert.Equal("CPU 1", lobby.HostPlayer.PlayerName);
        Assert.True(lobby.HostPlayer.IsConnected);

        lobby.ChangePlayerValue(1, MultiplayerLobbyField.Control, 1);

        Assert.False(lobby.IsHostObserving);
        Assert.Equal(MultiplayerLobbyPlayerType.Human, lobby.HostPlayer.PlayerType);
        Assert.Equal("Host", lobby.HostPlayer.PlayerName);
    }

    /// <summary>
    /// Opens the host's own control cell only while nobody else is in the lobby.
    /// </summary>
    [Fact]
    public void HostControlIsEditableOnlyWithoutAConnectedClient()
    {
        var lobby = new MultiplayerLobby(true, "Host");

        Assert.True(lobby.CanEdit(true, 1, MultiplayerLobbyField.Control));
        Assert.False(lobby.CanEdit(false, 1, MultiplayerLobbyField.Control));

        Assert.True(lobby.ConnectClient());

        Assert.False(lobby.CanEdit(true, 1, MultiplayerLobbyField.Control));
        Assert.False(lobby.CanEdit(true, lobby.ClientPlayer.SlotId, MultiplayerLobbyField.Control));
    }

    /// <summary>
    /// Lets the host configure the computer player that took their slot over.
    /// </summary>
    [Fact]
    public void ObservedHostSlotIsEditedAsAComputerPlayer()
    {
        var lobby = new MultiplayerLobby(true, "Host");
        lobby.ChangePlayerValue(1, MultiplayerLobbyField.Control, 1);
        int teamId = lobby.HostPlayer.TeamId;

        Assert.True(lobby.CanEdit(true, 1, MultiplayerLobbyField.TeamId));
        lobby.ChangePlayerValue(1, MultiplayerLobbyField.TeamId, 1);

        Assert.NotEqual(teamId, lobby.HostPlayer.TeamId);

        lobby.CycleLocalFaction(true);
        lobby.CycleLocalColor(true);

        Assert.False(lobby.ToggleLocalReady(true));
        Assert.False(lobby.HostPlayer.IsReady);
    }

    /// <summary>
    /// Starts a match between computer players alone and refuses a joining client.
    /// </summary>
    [Fact]
    public void ObservedLobbyRunsOnComputerPlayersAndTakesNoClient()
    {
        var lobby = new MultiplayerLobby(true, "Host");
        lobby.ChangePlayerValue(1, MultiplayerLobbyField.Control, 1);
        lobby.ChangePlayerValue(2, MultiplayerLobbyField.Control, 1);

        Assert.True(lobby.HasEnoughPlayers);
        Assert.DoesNotContain(
            lobby.Players,
            player => player.PlayerType == MultiplayerLobbyPlayerType.Human);
        Assert.False(lobby.ConnectClient());
    }

    /// <summary>
    /// Swaps unique custom start positions for Human and AI participants.
    /// </summary>
    [Fact]
    public void StartPositionsCanBeChangedForHumanAndAiPlayers()
    {
        var lobby = new MultiplayerLobby(true, "Host");
        lobby.ChangePlayerValue(2, MultiplayerLobbyField.Control, 1);

        Assert.True(lobby.CanEdit(true, 1, MultiplayerLobbyField.StartPosition));
        Assert.True(lobby.CanEdit(true, 2, MultiplayerLobbyField.StartPosition));
        Assert.False(lobby.CanEdit(true, 3, MultiplayerLobbyField.StartPosition));

        lobby.ChangePlayerValue(1, MultiplayerLobbyField.StartPosition, 1);

        Assert.Equal(2, lobby.Players[0].StartPosition);
        Assert.Equal(1, lobby.Players[1].StartPosition);
        Assert.Equal(8, lobby.Players.Select(player => player.StartPosition).Distinct().Count());
    }

    /// <summary>
    /// Applies a remembered lobby and derives the names and connection flags itself.
    /// </summary>
    [Fact]
    public void RestoreDefaultsAppliesRememberedSlotsAndOptions()
    {
        var lobby = new MultiplayerLobby(true, "Host", ["MAP A", "MAP B"]);

        lobby.RestoreDefaults(
            [
                new MultiplayerLobbySlotDefaults(
                    MultiplayerLobbyPlayerType.Human,
                    3,
                    GameSpriteFaction.Ashborn,
                    5,
                    2),
                new MultiplayerLobbySlotDefaults(
                    MultiplayerLobbyPlayerType.Ai,
                    3,
                    GameSpriteFaction.Mechanoids,
                    6,
                    1),
                .. CreateEmptySlots(3, GameRules.MaximumPlayerCount),
            ],
            new MultiplayerMatchOptions
            {
                MapSelection = "MAP B",
                FogOfWar = MultiplayerFogOfWarMode.Off,
                Resources = 10000,
            });

        Assert.Equal(MultiplayerLobbyPlayerType.Human, lobby.HostPlayer.PlayerType);
        Assert.Equal("Host", lobby.HostPlayer.PlayerName);
        Assert.Equal(3, lobby.HostPlayer.TeamId);
        Assert.Equal(GameSpriteFaction.Ashborn, lobby.HostPlayer.Faction);
        Assert.Equal(5, lobby.HostPlayer.ColorIndex);
        Assert.Equal(2, lobby.HostPlayer.StartPosition);
        Assert.True(lobby.HostPlayer.IsConnected);
        Assert.False(lobby.HostPlayer.IsReady);

        Assert.Equal(MultiplayerLobbyPlayerType.Ai, lobby.Players[1].PlayerType);
        Assert.Equal("CPU 2", lobby.Players[1].PlayerName);
        Assert.True(lobby.Players[1].IsConnected);
        Assert.Equal(1, lobby.Players[1].StartPosition);

        Assert.Equal("MAP B", lobby.MatchOptions.MapSelection);
        Assert.Equal(MultiplayerFogOfWarMode.Off, lobby.MatchOptions.FogOfWar);
        Assert.Equal(10000, lobby.MatchOptions.Resources);
    }

    /// <summary>
    /// Replaces every value a remembered lobby cannot supply with a fresh lobby's own.
    /// </summary>
    [Fact]
    public void RestoreDefaultsFallsBackPerValue()
    {
        var lobby = new MultiplayerLobby(true, "Host", ["MAP A", "MAP B"]);
        MultiplayerLobbySlotDefaults broken = new(
            MultiplayerLobbyPlayerType.Ai,
            TeamId: 99,
            Faction: null,
            ColorIndex: -1,
            StartPosition: null);

        lobby.RestoreDefaults(
            [broken, .. CreateEmptySlots(2, GameRules.MaximumPlayerCount)],
            new MultiplayerMatchOptions { MapSelection = "A MAP THAT IS GONE" });

        Assert.Equal(1, lobby.HostPlayer.TeamId);
        Assert.Equal(GameSpriteFaction.Remnants, lobby.HostPlayer.Faction);
        Assert.Equal(0, lobby.HostPlayer.ColorIndex);
        Assert.Equal("MAP A", lobby.MatchOptions.MapSelection);
    }

    /// <summary>
    /// Restores a host who left the lobby watching computer players.
    /// </summary>
    [Fact]
    public void RestoreDefaultsKeepsAnObservingHost()
    {
        var lobby = new MultiplayerLobby(true, "Host", ["MAP A"]);

        lobby.RestoreDefaults(
            [
                new MultiplayerLobbySlotDefaults(MultiplayerLobbyPlayerType.Ai),
                new MultiplayerLobbySlotDefaults(MultiplayerLobbyPlayerType.Ai),
                .. CreateEmptySlots(3, GameRules.MaximumPlayerCount),
            ],
            new MultiplayerMatchOptions { MapSelection = "MAP A" });

        Assert.True(lobby.IsHostObserving);
        Assert.Equal("CPU 1", lobby.HostPlayer.PlayerName);
        Assert.True(lobby.HasEnoughPlayers);
    }

    /// <summary>
    /// Empties a remembered human slot that is not the host's.
    /// </summary>
    /// <remarks>
    /// The file can be written while a client is connected. That person is not in this lobby,
    /// so their slot comes back free rather than occupied by somebody who is not there.
    /// </remarks>
    [Fact]
    public void RestoreDefaultsEmptiesARememberedClientSlot()
    {
        var lobby = new MultiplayerLobby(true, "Host", ["MAP A"]);

        lobby.RestoreDefaults(
            [
                new MultiplayerLobbySlotDefaults(MultiplayerLobbyPlayerType.Human),
                new MultiplayerLobbySlotDefaults(MultiplayerLobbyPlayerType.Human),
                .. CreateEmptySlots(3, GameRules.MaximumPlayerCount),
            ],
            new MultiplayerMatchOptions { MapSelection = "MAP A" });

        Assert.Equal(MultiplayerLobbyPlayerType.Human, lobby.HostPlayer.PlayerType);
        Assert.Equal(MultiplayerLobbyPlayerType.Empty, lobby.Players[1].PlayerType);
        Assert.Equal(string.Empty, lobby.Players[1].PlayerName);
        Assert.False(lobby.Players[1].IsConnected);
    }

    /// <summary>
    /// Drops remembered start positions that are not one permutation of the eight slots.
    /// </summary>
    [Fact]
    public void RestoreDefaultsRejectsDuplicateStartPositions()
    {
        var lobby = new MultiplayerLobby(true, "Host", ["MAP A"]);

        lobby.RestoreDefaults(
            Enumerable
                .Range(1, GameRules.MaximumPlayerCount)
                .Select(_ => new MultiplayerLobbySlotDefaults(StartPosition: 4))
                .ToArray(),
            new MultiplayerMatchOptions { MapSelection = "MAP A" });

        Assert.Equal(
            Enumerable.Range(1, GameRules.MaximumPlayerCount),
            lobby.Players.Select(player => player.StartPosition));
    }

    /// <summary>
    /// Ignores a remembered lobby that does not describe all eight slots.
    /// </summary>
    [Fact]
    public void RestoreDefaultsIgnoresAnIncompleteSlotList()
    {
        var lobby = new MultiplayerLobby(true, "Host", ["MAP A"]);

        lobby.RestoreDefaults(
            [new MultiplayerLobbySlotDefaults(MultiplayerLobbyPlayerType.Ai)],
            new MultiplayerMatchOptions { MapSelection = "MAP A" });

        Assert.Equal(MultiplayerLobbyPlayerType.Human, lobby.HostPlayer.PlayerType);
        Assert.False(lobby.HasEnoughPlayers);
    }

    /// <summary>
    /// Creates unset slot defaults for a range of slots.
    /// </summary>
    /// <param name="firstSlotId">The one-based slot to start at.</param>
    /// <param name="lastSlotId">The one-based slot to stop at.</param>
    /// <returns>The unset slot defaults.</returns>
    private static MultiplayerLobbySlotDefaults[] CreateEmptySlots(int firstSlotId, int lastSlotId) =>
        Enumerable
            .Range(firstSlotId, lastSlotId - firstSlotId + 1)
            .Select(_ => new MultiplayerLobbySlotDefaults())
            .ToArray();

    /// <summary>
    /// Cycles list-backed match options in both directions with wrap-around.
    /// </summary>
    [Fact]
    public void MatchOptionsChangeInBothDirections()
    {
        string[] mapNames = ["MAP A", "MAP B", "MAP C"];
        var options = new MultiplayerMatchOptions
        {
            Resources = 2000,
            AiSkill = MultiplayerAiSkill.Minimal,
            MaximumTechLevel = 1,
            OilDeposits = MultiplayerOilDeposits.Low,
            MapSelection = mapNames[0],
        };

        Assert.True(options.Change(MultiplayerMatchOption.Resources, -1, mapNames));
        Assert.Equal(500000, options.Resources);
        Assert.True(options.Change(MultiplayerMatchOption.Resources, 1, mapNames));
        Assert.Equal(2000, options.Resources);
        Assert.True(options.Change(MultiplayerMatchOption.AiSkill, -1, mapNames));
        Assert.Equal(MultiplayerAiSkill.Extreme, options.AiSkill);
        Assert.True(options.Change(MultiplayerMatchOption.MaximumTech, -1, mapNames));
        Assert.Equal(5, options.MaximumTechLevel);
        Assert.True(options.Change(MultiplayerMatchOption.OilDeposits, -1, mapNames));
        Assert.Equal(MultiplayerOilDeposits.Unlimited, options.OilDeposits);
        Assert.True(options.Change(MultiplayerMatchOption.MapSelection, -1, mapNames));
        Assert.Equal("MAP C", options.MapSelection);
        Assert.True(options.Change(MultiplayerMatchOption.StartPositions, -1, mapNames));
        Assert.Equal(MultiplayerStartPositionMode.Custom, options.StartPositions);
        Assert.True(options.Change(MultiplayerMatchOption.StartPositions, -1, mapNames));
        Assert.Equal(MultiplayerStartPositionMode.Group, options.StartPositions);
        Assert.True(options.Change(MultiplayerMatchOption.Bunkers, -1, mapNames));
        Assert.True(options.BunkersEnabled);
        Assert.True(options.Change(MultiplayerMatchOption.FogOfWar, -1, mapNames));
        Assert.Equal(MultiplayerFogOfWarMode.Explored, options.FogOfWar);
        Assert.True(options.Change(MultiplayerMatchOption.FogOfWar, -1, mapNames));
        Assert.Equal(MultiplayerFogOfWarMode.Off, options.FogOfWar);
        Assert.True(options.Change(MultiplayerMatchOption.FogOfWar, -1, mapNames));
        Assert.Equal(MultiplayerFogOfWarMode.LineOfSight, options.FogOfWar);
        Assert.True(options.Change(MultiplayerMatchOption.VictoryMode, -1, mapNames));
        Assert.Equal(MultiplayerVictoryMode.AllyWin, options.VictoryMode);
        Assert.True(options.Change(MultiplayerMatchOption.MapPreview, -1, mapNames));
        Assert.True(options.IsPreviewMapVisible);
    }

    /// <summary>
    /// Displays each fog-of-war mode with a concise description of its visibility rule.
    /// </summary>
    /// <param name="mode">The fog-of-war mode to display.</param>
    /// <param name="expected">The expected lobby value.</param>
    [Theory]
    [InlineData(MultiplayerFogOfWarMode.Off, "OFF")]
    [InlineData(MultiplayerFogOfWarMode.Explored, "EXPLORED")]
    [InlineData(MultiplayerFogOfWarMode.LineOfSight, "LINE OF SIGHT")]
    public void FogOfWarModesHaveDistinctDisplayValues(
        MultiplayerFogOfWarMode mode,
        string expected)
    {
        var options = new MultiplayerMatchOptions { FogOfWar = mode };

        Assert.Equal(expected, options.GetDisplayValue(MultiplayerMatchOption.FogOfWar));
    }
}
