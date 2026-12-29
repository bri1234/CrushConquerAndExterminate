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

using GameApp.Simulation;
using GameCoreLib;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.SpriteFiles;
using GameApp.Multiplayer;

namespace GameApp.Networking;

/// <summary>
/// Encodes and decodes the small binary protocol used by the multiplayer slice.
/// </summary>
internal static class LockstepNetworkProtocol
{
    internal const int Version = 20;
    internal const int MaximumMapCount = 512;
    internal const int MaximumMapNameLength = 128;
    internal const int MaximumSnapshotSize = 8 * 1024 * 1024;
    internal const int MaximumPlayerNameLength = MultiplayerLobbyCodec.MaximumPlayerNameLength;

    /// <summary>
    /// Creates the compatibility handshake sent by the host.
    /// </summary>
    /// <param name="maps">The host's multiplayer map manifest.</param>
    /// <returns>The encoded handshake.</returns>
    internal static byte[] CreateWelcome(
        IReadOnlyList<MultiplayerMapIdentity>? maps = null)
    {
        maps ??= [];
        if (maps.Count > MaximumMapCount ||
            maps.Any(map => !IsValidMapIdentity(map)) ||
            maps.Select(map => map.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != maps.Count)
        {
            throw new ArgumentException("The multiplayer map manifest is invalid.", nameof(maps));
        }

        return CreateMessage(
        NetworkMessageType.Welcome,
        writer =>
        {
            writer.Write(Version);
            writer.Write(maps.Count);
            foreach (MultiplayerMapIdentity map in maps)
            {
                writer.Write(map.Name);
                writer.Write(map.Fingerprint);
            }
        });
    }

    /// <summary>
    /// Reads and validates the map manifest in a compatibility handshake.
    /// </summary>
    /// <param name="reader">The welcome-message payload reader.</param>
    /// <returns>The host's maps in selection order.</returns>
    internal static MultiplayerMapIdentity[] ReadMapManifest(BinaryReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        int count = reader.ReadInt32();
        if ((uint)count > MaximumMapCount)
        {
            throw new InvalidDataException("The multiplayer map manifest has an invalid size.");
        }

        var maps = new MultiplayerMapIdentity[count];
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int index = 0; index < count; index++)
        {
            maps[index] = new MultiplayerMapIdentity(reader.ReadString(), reader.ReadUInt64());
            if (!IsValidMapIdentity(maps[index]) || !names.Add(maps[index].Name))
            {
                throw new InvalidDataException("The multiplayer map manifest is invalid.");
            }
        }

        return maps;
    }

    /// <summary>
    /// Determines whether one wire-format map identity has valid fields.
    /// </summary>
    private static bool IsValidMapIdentity(MultiplayerMapIdentity map) =>
        !string.IsNullOrWhiteSpace(map.Name) &&
        map.Name.Length <= MaximumMapNameLength;

    /// <summary>
    /// Creates the canonical two-player lobby state.
    /// </summary>
    internal static byte[] CreateLobbyState(
        int hostSlot,
        int clientSlot,
        IReadOnlyList<MultiplayerLobbyPlayer> players,
        MultiplayerMatchOptions matchOptions)
    {
        ArgumentNullException.ThrowIfNull(players);
        ArgumentNullException.ThrowIfNull(matchOptions);
        if (players.Count != GameRules.MaximumPlayerCount ||
            (uint)(hostSlot - 1) >= GameRules.MaximumPlayerCount ||
            (uint)(clientSlot - 1) >= GameRules.MaximumPlayerCount || hostSlot == clientSlot ||
            players[hostSlot - 1].PlayerType != MultiplayerLobbyPlayerType.Human ||
            players[clientSlot - 1].PlayerType != MultiplayerLobbyPlayerType.Human ||
            players.Select(player => player.StartPosition).Distinct().Count() != players.Count)
        {
            throw new ArgumentException("The lobby requires two Human participants in eight slots.");
        }

        return CreateMessage(
            NetworkMessageType.LobbyState,
            writer =>
            {
                writer.Write((byte)hostSlot);
                writer.Write((byte)clientSlot);
                foreach (MultiplayerLobbyPlayer player in players)
                {
                    MultiplayerLobbyCodec.WriteLobbyPlayer(writer, player);
                }

                MultiplayerLobbyCodec.WriteMatchOptions(writer, matchOptions);
            });
    }

    /// <summary>
    /// Creates a request to update the client's configurable lobby values.
    /// </summary>
    internal static byte[] CreateLobbyUpdate(
        GameSpriteFaction faction,
        int color,
        bool ready,
        string playerName)
    {
        if (!IsValidPlayerName(playerName))
        {
            throw new ArgumentException("The lobby player name is invalid.", nameof(playerName));
        }

        return CreateMessage(
            NetworkMessageType.LobbyUpdate,
            writer =>
            {
                writer.Write((byte)faction);
                writer.Write((byte)color);
                writer.Write(ready);
                writer.Write(playerName);
            });
    }

    /// <summary>
    /// Creates a request to cycle one editable lobby value.
    /// </summary>
    /// <param name="slotId">The participant's one-based lobby slot.</param>
    /// <param name="field">The value to cycle.</param>
    /// <param name="direction">One to increment or minus one to decrement.</param>
    /// <returns>The encoded request.</returns>
    internal static byte[] CreateLobbySlotUpdate(
        int slotId,
        MultiplayerLobbyField field,
        int direction)
    {
        if ((uint)(slotId - 1) >= GameRules.MaximumPlayerCount)
        {
            throw new ArgumentOutOfRangeException(nameof(slotId));
        }

        if (!Enum.IsDefined(field))
        {
            throw new ArgumentOutOfRangeException(nameof(field));
        }

        if (direction is not -1 and not 1)
        {
            throw new ArgumentOutOfRangeException(nameof(direction));
        }

        return CreateMessage(
            NetworkMessageType.LobbySlotUpdate,
            writer =>
            {
                writer.Write((byte)slotId);
                writer.Write((byte)field);
                writer.Write((sbyte)direction);
            });
    }

    /// <summary>
    /// Creates a match-start message containing the initial authoritative state.
    /// </summary>
    internal static byte[] CreateStartGame(LockstepGameState state) => CreateSnapshotMessage(
        NetworkMessageType.StartGame,
        state);

    /// <summary>
    /// Creates a message containing one client-issued game command.
    /// </summary>
    internal static byte[] CreateClientCommand(GameCommand command) => CreateMessage(
        NetworkMessageType.ClientCommand,
        writer => WriteCommand(writer, command));

    /// <summary>
    /// Creates the host's canonical command batch for one simulation tick.
    /// </summary>
    internal static byte[] CreateTickBatch(int tick, IReadOnlyList<GameCommand> commands) =>
        CreateMessage(
            NetworkMessageType.TickBatch,
            writer =>
            {
                writer.Write(tick);
                writer.Write(commands.Count);
                foreach (GameCommand command in commands)
                {
                    WriteCommand(writer, command);
                }
            });

    /// <summary>
    /// Creates a completed-tick state hash message.
    /// </summary>
    internal static byte[] CreateStateHash(int tick, ulong hash) => CreateMessage(
        NetworkMessageType.StateHash,
        writer =>
        {
            writer.Write(tick);
            writer.Write(hash);
        });

    /// <summary>
    /// Creates a client snapshot request after detecting a desynchronization.
    /// </summary>
    internal static byte[] CreateSnapshotRequest(int tick, ulong clientHash) => CreateMessage(
        NetworkMessageType.SnapshotRequest,
        writer =>
        {
            writer.Write(tick);
            writer.Write(clientHash);
        });

    /// <summary>
    /// Creates an authoritative host snapshot response.
    /// </summary>
    internal static byte[] CreateStateSnapshot(LockstepGameState state) => CreateSnapshotMessage(
        NetworkMessageType.StateSnapshot,
        state);

    /// <summary>Encodes host-selected regular match pacing outside the deterministic snapshot.</summary>
    internal static byte[] CreateMatchSpeedState(SimulationSpeed speed)
    {
        if (!SimulationSpeeds.IsAllowed(speed))
        {
            throw new ArgumentOutOfRangeException(nameof(speed));
        }

        return CreateMessage(NetworkMessageType.MatchSpeedState, writer => writer.Write((byte)speed));
    }

    /// <summary>Rejects undefined values and arena-only speeds received over the match protocol.</summary>
    internal static SimulationSpeed ReadMatchSpeedState(BinaryReader reader)
    {
        var speed = (SimulationSpeed)reader.ReadByte();
        if (!SimulationSpeeds.IsAllowed(speed))
        {
            throw new InvalidDataException("Invalid match speed.");
        }

        return speed;
    }

    /// <summary>
    /// Creates a client request to pause or resume the active match.
    /// </summary>
    /// <param name="isPaused">Whether the match should be paused.</param>
    /// <returns>The encoded request.</returns>
    internal static byte[] CreateMatchPauseRequest(bool isPaused) => CreateMessage(
        NetworkMessageType.MatchPauseRequest,
        writer => writer.Write(isPaused));

    /// <summary>
    /// Creates the host's canonical match pause state.
    /// </summary>
    /// <param name="isPaused">Whether the match is paused.</param>
    /// <param name="pausedByPlayerId">The initiating human player, or no player when resumed.</param>
    /// <returns>The encoded pause state.</returns>
    internal static byte[] CreateMatchPauseState(bool isPaused, int? pausedByPlayerId)
    {
        if (isPaused != pausedByPlayerId.HasValue ||
            pausedByPlayerId is not null &&
            (uint)(pausedByPlayerId.Value - 1) >= GameRules.MaximumPlayerCount)
        {
            throw new ArgumentException("The match pause owner is invalid.", nameof(pausedByPlayerId));
        }

        return CreateMessage(
            NetworkMessageType.MatchPauseState,
            writer =>
            {
                writer.Write(isPaused);
                writer.Write((byte)(pausedByPlayerId ?? 0));
            });
    }

    /// <summary>
    /// Creates one message from a human player to the other.
    /// </summary>
    /// <param name="text">The message text.</param>
    /// <returns>The encoded network message.</returns>
    internal static byte[] CreateChatMessage(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return CreateMessage(NetworkMessageType.ChatMessage, writer => writer.Write(text));
    }

    /// <summary>
    /// Reads one message, cut down to the length the message line allows.
    /// </summary>
    /// <param name="reader">The message reader positioned behind the message type.</param>
    /// <returns>The message text, which may still hold characters the font cannot draw.</returns>
    internal static string ReadChatMessage(BinaryReader reader)
    {
        string text = reader.ReadString();
        return text.Length <= MatchChatInput.MaximumLength ? text : text[..MatchChatInput.MaximumLength];
    }

    /// <summary>
    /// Reads and validates the host's canonical match pause state.
    /// </summary>
    /// <param name="reader">The pause-state payload reader.</param>
    /// <returns>Whether the match is paused and the optional initiating player.</returns>
    internal static (bool IsPaused, int? PausedByPlayerId) ReadMatchPauseState(BinaryReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        bool isPaused = reader.ReadBoolean();
        int pausedByPlayerId = reader.ReadByte();
        if (isPaused != (pausedByPlayerId != 0) ||
            pausedByPlayerId != 0 &&
            (uint)(pausedByPlayerId - 1) >= GameRules.MaximumPlayerCount)
        {
            throw new InvalidDataException("The match pause state is invalid.");
        }

        return (isPaused, isPaused ? pausedByPlayerId : null);
    }

    /// <summary>
    /// Opens a received packet and reads its message discriminator.
    /// </summary>
    internal static (NetworkMessageType Type, BinaryReader Reader) Open(byte[] packet)
    {
        ArgumentNullException.ThrowIfNull(packet);
        var reader = new BinaryReader(new MemoryStream(packet, writable: false));
        if (reader.BaseStream.Length == 0)
        {
            reader.Dispose();
            throw new InvalidDataException("The network message is empty.");
        }

        var type = (NetworkMessageType)reader.ReadByte();
        if (!Enum.IsDefined(type))
        {
            reader.Dispose();
            throw new InvalidDataException("The network message type is unknown.");
        }

        return (type, reader);
    }

    /// <summary>
    /// Reads and validates a complete canonical lobby state.
    /// </summary>
    /// <param name="reader">The lobby-state payload reader.</param>
    /// <returns>The host slot, client slot, eight players, and match options.</returns>
    internal static (
        int HostSlot,
        int ClientSlot,
        MultiplayerLobbyPlayer[] Players,
        MultiplayerMatchOptions MatchOptions) ReadLobbyState(
        BinaryReader reader)
    {
        int hostSlot = reader.ReadByte();
        int clientSlot = reader.ReadByte();
        if ((uint)(hostSlot - 1) >= GameRules.MaximumPlayerCount ||
            (uint)(clientSlot - 1) >= GameRules.MaximumPlayerCount ||
            hostSlot == clientSlot)
        {
            throw new InvalidDataException("The lobby assigns invalid Human slots.");
        }

        var players = new MultiplayerLobbyPlayer[GameRules.MaximumPlayerCount];
        for (int index = 0; index < players.Length; index++)
        {
            players[index] = MultiplayerLobbyCodec.ReadLobbyPlayer(reader, index + 1);
        }

        if (players[hostSlot - 1].PlayerType != MultiplayerLobbyPlayerType.Human ||
            players[clientSlot - 1].PlayerType != MultiplayerLobbyPlayerType.Human ||
            players.Where((_, index) => index != hostSlot - 1 && index != clientSlot - 1)
                .Any(player => player.PlayerType == MultiplayerLobbyPlayerType.Human) ||
            players.Select(player => player.StartPosition).Distinct().Count() != players.Length)
        {
            throw new InvalidDataException("The lobby contains unexpected Human participants.");
        }

        MultiplayerMatchOptions matchOptions = ReadLobbyMatchOptions(reader);
        return (hostSlot, clientSlot, players, matchOptions);
    }

    /// <summary>
    /// Reads and validates the complete Match Options model from a lobby-state message.
    /// </summary>
    /// <param name="reader">The lobby-state payload reader.</param>
    /// <returns>The reconstructed Match Options model.</returns>
    internal static MultiplayerMatchOptions ReadLobbyMatchOptions(BinaryReader reader) =>
        MultiplayerLobbyCodec.ReadMatchOptions(reader);

    /// <summary>
    /// Reads one game command from a message.
    /// </summary>
    internal static GameCommand ReadCommand(BinaryReader reader)
    {
        int playerId = reader.ReadInt32();
        uint sequence = reader.ReadUInt32();
        GameCommandKind kind = (GameCommandKind)reader.ReadByte();
        if (!Enum.IsDefined(kind))
        {
            throw new InvalidDataException("The game command contains an invalid kind.");
        }

        byte[] identifierBytes = reader.ReadBytes(16);
        if (identifierBytes.Length != 16)
        {
            throw new InvalidDataException("The game command contains an incomplete unit identifier.");
        }

        Guid unitId = new(identifierBytes);
        long xRaw = reader.ReadInt64();
        long yRaw = reader.ReadInt64();
        int definitionId = reader.ReadInt32();
        Guid? targetEntityId = null;
        if (reader.ReadBoolean())
        {
            byte[] targetIdentifierBytes = reader.ReadBytes(16);
            if (targetIdentifierBytes.Length != 16)
            {
                throw new InvalidDataException("The game command contains an incomplete target identifier.");
            }

            targetEntityId = new Guid(targetIdentifierBytes);
        }

        int quantity = reader.ReadInt32();
        int prototypeDesignSlot = reader.ReadInt32();
        int prototypeConfigurationWord = reader.ReadInt32();
        uint movementGroupId = reader.ReadUInt32();
        return new GameCommand(
            playerId,
            sequence,
            kind,
            unitId,
            FixedVector2.FromRaw(xRaw, yRaw),
            definitionId,
            targetEntityId,
            quantity,
            prototypeDesignSlot,
            prototypeConfigurationWord,
            movementGroupId);
    }

    /// <summary>
    /// Reads and validates a length-prefixed game state snapshot.
    /// </summary>
    /// <param name="reader">The snapshot payload reader.</param>
    /// <returns>The restored deterministic game state.</returns>
    internal static LockstepGameState ReadSnapshot(BinaryReader reader)
    {
        int length = reader.ReadInt32();
        if (length <= 0 || length > MaximumSnapshotSize)
        {
            throw new InvalidDataException("The network snapshot size is invalid.");
        }

        byte[] snapshot = reader.ReadBytes(length);
        if (snapshot.Length != length)
        {
            throw new InvalidDataException("The network snapshot is incomplete.");
        }

        return GameStateSnapshotCodec.Deserialize(snapshot);
    }

    /// <summary>
    /// Ensures that a message contains no unparsed trailing bytes.
    /// </summary>
    internal static void EnsureConsumed(BinaryReader reader)
    {
        if (reader.BaseStream.Position != reader.BaseStream.Length)
        {
            throw new InvalidDataException("The network message contains trailing data.");
        }
    }

    /// <summary>
    /// Determines whether a faction can be selected by a player.
    /// </summary>
    internal static bool IsPlayableFaction(GameSpriteFaction faction) =>
        MultiplayerLobbyCodec.IsPlayableFaction(faction);

    /// <summary>
    /// Determines whether a player name is valid for the lobby protocol and font.
    /// </summary>
    /// <param name="playerName">The player name to validate.</param>
    /// <returns><see langword="true"/> when the name contains one through 24 supported characters.</returns>
    internal static bool IsValidPlayerName(string playerName) =>
        MultiplayerLobbyCodec.IsValidPlayerName(playerName);

    /// <summary>
    /// Creates a binary protocol message around a payload writer.
    /// </summary>
    private static byte[] CreateMessage(NetworkMessageType type, Action<BinaryWriter> writePayload)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((byte)type);
        writePayload(writer);
        return stream.ToArray();
    }

    /// <summary>
    /// Creates a length-prefixed snapshot protocol message.
    /// </summary>
    private static byte[] CreateSnapshotMessage(NetworkMessageType type, LockstepGameState state)
    {
        byte[] snapshot = GameStateSnapshotCodec.Serialize(state);
        return CreateMessage(
            type,
            writer =>
            {
                writer.Write(snapshot.Length);
                writer.Write(snapshot);
            });
    }

    /// <summary>
    /// Writes one game command in canonical field order.
    /// </summary>
    private static void WriteCommand(BinaryWriter writer, GameCommand command)
    {
        writer.Write(command.PlayerId);
        writer.Write(command.Sequence);
        writer.Write((byte)command.Kind);
        writer.Write(command.UnitId.ToByteArray());
        writer.Write(command.Destination.X.RawValue);
        writer.Write(command.Destination.Y.RawValue);
        writer.Write(command.DefinitionId);
        writer.Write(command.TargetEntityId.HasValue);
        if (command.TargetEntityId is Guid targetEntityId)
        {
            writer.Write(targetEntityId.ToByteArray());
        }

        writer.Write(command.Quantity);
        writer.Write(command.PrototypeDesignSlot);
        writer.Write(command.PrototypeConfigurationWord);
        writer.Write(command.MovementGroupId);
    }
}
