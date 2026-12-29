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
using GameCoreLib;
using GameCoreLib.Multiplayer.Lobby;

namespace GameApp.Saves;

/// <summary>
/// Reads and writes the binary save-game container.
/// </summary>
/// <remarks>
/// The layout puts the header before the state so that <see cref="ReadHeader"/> can describe a
/// save without restoring it. The current layout requires host AI state after the simulation
/// snapshot. Older layouts are unsupported; CCS/CCE version identifiers are unchanged.
/// </remarks>
internal static class GameSaveCodec
{
    /// <summary>The file signature, "CCSG" in little-endian byte order.</summary>
    private const uint Magic = 0x4753_4343;

    /// <summary>The current container identifier; incompatible layouts are rejected without version migration.</summary>
    internal const int Version = 5;

    /// <summary>The file-name extension of a save game.</summary>
    internal const string FileExtension = ".ccsg";

    /// <summary>The greatest accepted label length.</summary>
    internal const int MaximumLabelLength = 64;

    /// <summary>The greatest accepted state size.</summary>
    private const int MaximumSnapshotSize = 64 * 1024 * 1024;

    /// <summary>
    /// Encodes one complete save game.
    /// </summary>
    /// <param name="document">The save to encode.</param>
    /// <returns>The complete file content.</returns>
    internal static byte[] Serialize(GameSaveDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        ValidateHeader(document.Header, static message => new ArgumentException(message));
        if (document.Snapshot.Length is 0 or > MaximumSnapshotSize)
        {
            throw new ArgumentException("The save game state has an invalid size.", nameof(document));
        }

        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        WriteHeader(writer, document.Header);
        writer.Write(document.Snapshot.Length);
        writer.Write(document.Snapshot.Span);
        byte[] aiStates = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(document.AiStates);
        if (aiStates.Length > 4 * 1024 * 1024) throw new InvalidDataException("Saved AI state is too large.");
        writer.Write(aiStates.Length);
        writer.Write(aiStates);
        return stream.ToArray();
    }

    /// <summary>
    /// Decodes one complete save game.
    /// </summary>
    /// <param name="content">The complete file content.</param>
    /// <returns>The decoded save.</returns>
    internal static GameSaveDocument Deserialize(ReadOnlySpan<byte> content)
    {
        try
        {
            using var stream = new MemoryStream(content.ToArray(), writable: false);
            using var reader = new BinaryReader(stream);
            GameSaveHeader header = ReadHeaderCore(reader);
            int snapshotLength = reader.ReadInt32();
            if (snapshotLength is <= 0 or > MaximumSnapshotSize)
            {
                throw new InvalidDataException("The save game state has an invalid size.");
            }

            byte[] snapshot = reader.ReadBytes(snapshotLength);
            if (snapshot.Length != snapshotLength)
            {
                throw new InvalidDataException("The save game state is incomplete.");
            }

            int aiLength = reader.ReadInt32();
            if (aiLength is < 2 or > 4 * 1024 * 1024) throw new InvalidDataException("Invalid saved AI state size.");
            byte[] aiBytes = reader.ReadBytes(aiLength);
            if (aiBytes.Length != aiLength) throw new InvalidDataException("The saved AI state is incomplete.");
            var aiStates = System.Text.Json.JsonSerializer.Deserialize<Dictionary<int, string>>(aiBytes)
                ?? throw new InvalidDataException("Missing saved AI state.");
            if (aiStates.Any(pair => pair.Key <= 0 || pair.Key > GameCoreLib.GameRules.MaximumPlayerCount || pair.Value is null))
                throw new InvalidDataException("Invalid saved AI player.");
            if (stream.Position != stream.Length)
            {
                throw new InvalidDataException("The save game contains trailing data.");
            }

            return new GameSaveDocument(header, snapshot) { AiStates = aiStates };
        }
        catch (Exception exception) when (
            exception is EndOfStreamException or IOException or ArgumentException or
                OverflowException or FormatException or System.Text.Json.JsonException)
        {
            throw new InvalidDataException("The save game is invalid or incomplete.", exception);
        }
    }

    /// <summary>
    /// Decodes only the description of a save game.
    /// </summary>
    /// <param name="stream">A readable stream positioned at the start of the file.</param>
    /// <returns>The decoded description.</returns>
    /// <remarks>
    /// Building a list of saves reads every file. Stopping after the header keeps that to a few
    /// hundred bytes per save instead of the complete match state.
    /// </remarks>
    internal static GameSaveHeader ReadHeader(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        try
        {
            using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
            return ReadHeaderCore(reader);
        }
        catch (Exception exception) when (
            exception is EndOfStreamException or IOException or ArgumentException or
                OverflowException or FormatException)
        {
            throw new InvalidDataException("The save game header is invalid.", exception);
        }
    }

    /// <summary>
    /// Writes the signature, the version, and the complete description.
    /// </summary>
    /// <param name="writer">The file writer.</param>
    /// <param name="header">The description to write.</param>
    private static void WriteHeader(BinaryWriter writer, GameSaveHeader header)
    {
        writer.Write(Magic);
        writer.Write(Version);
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
            MultiplayerLobbyCodec.WriteLobbyPlayer(writer, player);
        }

        MultiplayerLobbyCodec.WriteMatchOptions(writer, header.MatchOptions);
        writer.Write((byte)header.Speed);
    }

    /// <summary>
    /// Reads and validates the signature, the version, and the complete description.
    /// </summary>
    /// <param name="reader">The file reader.</param>
    /// <returns>The decoded description.</returns>
    private static GameSaveHeader ReadHeaderCore(BinaryReader reader)
    {
        if (reader.ReadUInt32() != Magic)
        {
            throw new InvalidDataException("The file is not a save game.");
        }

        int version = reader.ReadInt32();
        if (version != Version)
        {
            throw new InvalidDataException(
                $"The save game uses format version {version}, but this build reads version {Version}.");
        }

        long savedAtUtcTicks = reader.ReadInt64();
        if ((ulong)savedAtUtcTicks > (ulong)DateTimeOffset.MaxValue.UtcTicks)
        {
            throw new InvalidDataException("The save game timestamp is invalid.");
        }

        var kind = (GameSaveKind)reader.ReadByte();
        if (!Enum.IsDefined(kind))
        {
            throw new InvalidDataException("The save game kind is invalid.");
        }

        string label = reader.ReadString();
        string mapSelection = reader.ReadString();
        int currentTick = reader.ReadInt32();
        int localPlayerId = reader.ReadByte();
        int hostSlot = reader.ReadByte();
        int clientSlot = reader.ReadByte();
        var players = new MultiplayerLobbyPlayer[GameRules.MaximumPlayerCount];
        for (int index = 0; index < players.Length; index++)
        {
            players[index] = MultiplayerLobbyCodec.ReadLobbyPlayer(
                reader,
                index + 1,
                includesAiSelection: true);
        }

        var header = new GameSaveHeader(
            new DateTimeOffset(savedAtUtcTicks, TimeSpan.Zero),
            kind,
            label,
            mapSelection,
            currentTick,
            localPlayerId,
            hostSlot,
            clientSlot,
            players,
            MultiplayerLobbyCodec.ReadMatchOptions(reader))
        {
            Speed = (SimulationSpeed)reader.ReadByte(),
        };
        ValidateHeader(header, static message => new InvalidDataException(message));
        return header;
    }

    /// <summary>
    /// Validates the values a description carries outside the lobby encoding.
    /// </summary>
    /// <param name="header">The description to validate.</param>
    /// <param name="createException">Creates the context-specific validation exception.</param>
    private static void ValidateHeader(GameSaveHeader header, Func<string, Exception> createException)
    {
        if (!SimulationSpeeds.IsAllowed(header.Speed) ||
            header.Players.Count != GameRules.MaximumPlayerCount ||
            header.CurrentTick < 0 ||
            string.IsNullOrWhiteSpace(header.Label) ||
            header.Label.Length > MaximumLabelLength ||
            string.IsNullOrWhiteSpace(header.MapSelection) ||
            (uint)(header.LocalPlayerId - 1) >= GameRules.MaximumPlayerCount ||
            (uint)(header.HostSlot - 1) >= GameRules.MaximumPlayerCount ||
            (uint)(header.ClientSlot - 1) >= GameRules.MaximumPlayerCount ||
            header.HostSlot == header.ClientSlot)
        {
            throw createException("The save game description is invalid.");
        }
    }
}
