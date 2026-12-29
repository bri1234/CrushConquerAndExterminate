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
using GameApp.Simulation;
using GameApp.Saves;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies the save-game container round-trip and its rejection of unusable files.
/// </summary>
public sealed class GameSaveCodecTests
{
    /// <summary>
    /// Verifies that every stored field returns unchanged.
    /// </summary>
    [Fact]
    public void SaveRoundTripsEveryField()
    {
        GameSaveDocument document = CreateDocument();
        document = document with
        {
            Header = document.Header with
            {
                Speed = SimulationSpeed.Quadruple
            },
            AiStates = new Dictionary<int, string> { [3] = "{\"permittedMemory\":true}" }
        };

        GameSaveDocument restored = GameSaveCodec.Deserialize(GameSaveCodec.Serialize(document));

        Assert.Equal(document.AiStates, restored.AiStates);
        Assert.Equal(document.Header.SavedAtUtc, restored.Header.SavedAtUtc);
        Assert.Equal(SimulationSpeed.Quadruple, restored.Header.Speed);
        Assert.Equal(document.Header.Kind, restored.Header.Kind);
        Assert.Equal(document.Header.Label, restored.Header.Label);
        Assert.Equal(document.Header.MapSelection, restored.Header.MapSelection);
        Assert.Equal(document.Header.CurrentTick, restored.Header.CurrentTick);
        Assert.Equal(document.Header.LocalPlayerId, restored.Header.LocalPlayerId);
        Assert.Equal(document.Header.HostSlot, restored.Header.HostSlot);
        Assert.Equal(document.Header.ClientSlot, restored.Header.ClientSlot);
        Assert.Equal(document.Snapshot.ToArray(), restored.Snapshot.ToArray());
        Assert.Equal(
            document.Header.MatchOptions.VictoryMode,
            restored.Header.MatchOptions.VictoryMode);
        Assert.Equal(
            document.Header.MatchOptions.BunkersEnabled,
            restored.Header.MatchOptions.BunkersEnabled);
        Assert.Equal(
            document.Header.Players.Select(player => player.ColorIndex),
            restored.Header.Players.Select(player => player.ColorIndex));
        Assert.Equal(
            document.Header.Players.Select(player => player.Faction),
            restored.Header.Players.Select(player => player.Faction));
        Assert.Equal(
            document.Header.Players.Select(player => player.PlayerName),
            restored.Header.Players.Select(player => player.PlayerName));
        Assert.Equal("test-ai", restored.Header.Players[2].AiSelection?.FactoryId);
        Assert.Equal("defensive", restored.Header.Players[2].AiSelection?.ConfigurationId);
    }

    /// <summary>A declared AI payload must be complete even if its shorter bytes form valid JSON.</summary>
    [Fact]
    public void TruncatedAiPayloadIsRejected()
    {
        byte[] content = GameSaveCodec.Serialize(CreateDocument());
        Assert.Equal((byte)'{', content[^2]);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(content.AsSpan(content.Length - 6, 4), 3);
        Assert.Throws<InvalidDataException>(() => GameSaveCodec.Deserialize(content));
    }

    /// <summary>Previous containers are rejected without maintaining backward compatibility.</summary>
    [Fact]
    public void Version3SaveIsRejected()
    {
        var document = CreateDocument();
        byte[] content = GameSaveCodec.Serialize(document);
        using var stream = new MemoryStream(content);
        GameSaveCodec.ReadHeader(stream);
        int speedOffset = (int)stream.Position - 1;
        byte[] version3 = [.. content.AsSpan(0, speedOffset), .. content.AsSpan(speedOffset + 1)];
        version3[4] = 3;
        Assert.Throws<InvalidDataException>(() => GameSaveCodec.Deserialize(version3));
    }

    /// <summary>Rejects old AI-selection layouts instead of guessing the saved implementation.</summary>
    [Fact]
    public void LegacySaveIsRejected()
    {
        GameSaveDocument document = CreateDocument();

        Assert.Throws<InvalidDataException>(() => GameSaveCodec.Deserialize(SerializeLegacyVersion2(document)));
    }

    /// <summary>
    /// Verifies that the description can be read without the simulation state.
    /// </summary>
    /// <remarks>
    /// Listing saves reads every file in the directory. Stopping after the header is what keeps
    /// that cheap once ten autosaves of a large match are on disk.
    /// </remarks>
    [Fact]
    public void HeaderCanBeReadWithoutTheState()
    {
        GameSaveDocument document = CreateDocument();
        using var stream = new MemoryStream(GameSaveCodec.Serialize(document));

        GameSaveHeader header = GameSaveCodec.ReadHeader(stream);

        Assert.Equal(document.Header.Label, header.Label);
        Assert.Equal(document.Header.MapSelection, header.MapSelection);
        Assert.True(stream.Position < stream.Length);
    }

    /// <summary>
    /// Verifies that the match duration follows from the stored tick.
    /// </summary>
    [Fact]
    public void HeaderReportsTheMatchDuration()
    {
        GameSaveHeader header = CreateHeader() with
        {
            CurrentTick = GameRules.TicksPerSecond * 185,
        };

        Assert.Equal(TimeSpan.FromSeconds(185), header.MatchDuration);
    }

    /// <summary>
    /// Verifies that a file which is not a save game is rejected.
    /// </summary>
    [Fact]
    public void ForeignFileIsRejected()
    {
        Assert.Throws<InvalidDataException>(
            () => GameSaveCodec.Deserialize(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }));
    }

    /// <summary>
    /// Verifies that a truncated save is rejected instead of restoring half a match.
    /// </summary>
    [Fact]
    public void TruncatedSaveIsRejected()
    {
        byte[] content = GameSaveCodec.Serialize(CreateDocument());

        Assert.Throws<InvalidDataException>(
            () => GameSaveCodec.Deserialize(content.AsSpan(0, content.Length - 4)));
    }

    /// <summary>
    /// Verifies that trailing bytes are rejected.
    /// </summary>
    [Fact]
    public void SaveWithTrailingDataIsRejected()
    {
        byte[] content = GameSaveCodec.Serialize(CreateDocument());

        Assert.Throws<InvalidDataException>(
            () => GameSaveCodec.Deserialize([.. content, 0]));
    }

    /// <summary>
    /// Verifies that a save written by another format version is rejected, not migrated.
    /// </summary>
    [Fact]
    public void ForeignFormatVersionIsRejected()
    {
        byte[] content = GameSaveCodec.Serialize(CreateDocument());
        content[4] = (byte)(GameSaveCodec.Version + 1);

        InvalidDataException failure = Assert.Throws<InvalidDataException>(
            () => GameSaveCodec.Deserialize(content));

        Assert.Contains("format version", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies that a description without a label is refused while writing.
    /// </summary>
    [Fact]
    public void SaveWithoutLabelIsRefused()
    {
        var document = new GameSaveDocument(CreateHeader() with
        {
            Label = "  "
        }, new byte[] { 1 });

        Assert.Throws<ArgumentException>(() => GameSaveCodec.Serialize(document));
    }

    /// <summary>Creates a complete save with a recognisable state payload.</summary>
    /// <returns>The created save.</returns>
    internal static GameSaveDocument CreateDocument() =>
        new(CreateHeader(), Enumerable.Range(0, 256).Select(value => (byte)value).ToArray());

    /// <summary>Creates a valid save description.</summary>
    /// <returns>The created description.</returns>
    internal static GameSaveHeader CreateHeader() =>
        new(
            new DateTimeOffset(2026, 8, 29, 12, 30, 0, TimeSpan.Zero),
            GameSaveKind.Manual,
            "Test Save",
            "MLTI_02",
            CurrentTick: 4321,
            LocalPlayerId: 1,
            HostSlot: 1,
            ClientSlot: 2,
            CreatePlayers(),
            new MultiplayerMatchOptions
            {
                MapSelection = "MLTI_02",
                BunkersEnabled = true,
                VictoryMode = MultiplayerVictoryMode.DeathMatch,
            });

    /// <summary>Creates the eight canonical lobby slots with two humans and one computer.</summary>
    /// <returns>The created participants.</returns>
    private static MultiplayerLobbyPlayer[] CreatePlayers()
    {
        GameSpriteFaction[] factions =
        [
            GameSpriteFaction.Remnants,
            GameSpriteFaction.Ashborn,
            GameSpriteFaction.Mechanoids,
        ];
        var players = new MultiplayerLobbyPlayer[GameRules.MaximumPlayerCount];
        for (int index = 0; index < players.Length; index++)
        {
            (MultiplayerLobbyPlayerType type, string name) = index switch
            {
                0 => (MultiplayerLobbyPlayerType.Human, "Host Player"),
                1 => (MultiplayerLobbyPlayerType.Human, "Client Player"),
                2 => (MultiplayerLobbyPlayerType.Ai, "Computer"),
                _ => (MultiplayerLobbyPlayerType.Empty, string.Empty),
            };
            players[index] = new MultiplayerLobbyPlayer(
                index + 1,
                type,
                index + 1,
                factions[index % factions.Length],
                index,
                name,
                type == MultiplayerLobbyPlayerType.Human,
                isReady: type == MultiplayerLobbyPlayerType.Human,
                startPosition: index + 1,
                aiSelection: type == MultiplayerLobbyPlayerType.Ai
                    ? new PlayerAiSelection("test-ai", "defensive")
                    : null);
        }

        return players;
    }

    /// <summary>Writes the previous save layout, which had no per-slot AI selection.</summary>
    private static byte[] SerializeLegacyVersion2(GameSaveDocument document)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        GameSaveHeader header = document.Header;
        writer.Write(0x4753_4343u);
        writer.Write(2);
        writer.Write(header.SavedAtUtc.UtcTicks);
        writer.Write((byte)header.Kind);
        writer.Write(header.Label);
        writer.Write(header.MapSelection);
        writer.Write(header.CurrentTick);
        writer.Write((byte)header.LocalPlayerId);
        writer.Write((byte)header.HostSlot);
        writer.Write((byte)header.ClientSlot);
        foreach (MultiplayerLobbyPlayer player in header.Players)
        {
            MultiplayerLobbyCodec.WriteLobbyPlayer(writer, player, includesAiSelection: false);
        }

        MultiplayerLobbyCodec.WriteMatchOptions(writer, header.MatchOptions);
        writer.Write(document.Snapshot.Length);
        writer.Write(document.Snapshot.Span);
        return stream.ToArray();
    }
}
