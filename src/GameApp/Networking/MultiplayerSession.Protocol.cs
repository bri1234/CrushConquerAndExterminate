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
using GameCoreLib;
using GameApp.Multiplayer;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;
using Microsoft.Extensions.Logging;

namespace GameApp.Networking;

/// <summary>
/// Implements the LiteNetLib callbacks and the wire-protocol message handling
/// of <see cref="MultiplayerSession"/>.
/// </summary>
internal sealed partial class MultiplayerSession
{
    /// <summary>
    /// Initializes host or client state after LiteNetLib establishes a peer.
    /// </summary>
    private void OnPeerConnected()
    {
        _logger.LogInformation("Multiplayer peer connected to {Role} session", Role);
        if (IsHost)
        {
            // A resumed match already knows which slot the returning person owns, and their
            // units carry that slot identifier. Handing them the next free slot instead would
            // give them an army that belongs to nobody.
            bool accepted = IsResumePending
                ? _lobby.ReconnectClient(_lobby.ClientPlayer.SlotId)
                : _lobby.ConnectClient();
            if (!accepted)
            {
                _transport.Disconnect();
                return;
            }
        }
        else
        {
            _lobby.SetClientConnection(true);
        }
        if (IsHost)
        {
            StatusText = IsResumePending
                ? GameText.Format("{0} rejoined - ready to continue", _lobby.ClientPlayer.PlayerName)
                : "Client connected - configure the lobby";
            SendToRemote(LockstepNetworkProtocol.CreateWelcome(_availableMaps));
        }
        else
        {
            StatusText = "Connected - validating session";
        }
    }

    /// <summary>
    /// Handles a lost peer and ends an active match cleanly.
    /// </summary>
    private void OnPeerDisconnected(string reason)
    {
        if (_isDisposed)
        {
            return;
        }

        _logger.LogWarning(
            "Multiplayer peer disconnected from {Role} session: {Reason}",
            Role,
            reason);

        ForgetResumingClient();
        if (IsHost)
        {
            // A resumed match keeps the departed participant's slot: it identifies the army
            // that is still standing on the map, and they are expected back.
            if (IsResumePending)
            {
                _lobby.SuspendClient();
            }
            else
            {
                _lobby.DisconnectClient();
            }
        }
        else
        {
            _lobby.SetClientConnection(false);
        }
        if (IsHost && Phase == MultiplayerSessionPhase.Lobby)
        {
            StatusText = "Client disconnected - waiting for another client";
            return;
        }

        Phase = MultiplayerSessionPhase.Disconnected;
        StatusText = GameText.Format("Connection ended: {0}", reason);
    }

    /// <summary>
    /// Dispatches one reliable ordered application message.
    /// </summary>
    private void OnNetworkReceive(byte[] packet)
    {
        try
        {
            (NetworkMessageType type, BinaryReader reader) = LockstepNetworkProtocol.Open(packet);
            using (reader)
            {
                ProcessMessage(type, reader);
                LockstepNetworkProtocol.EnsureConsumed(reader);
            }
        }
        catch (Exception exception) when (
            exception is InvalidDataException or EndOfStreamException or IOException or
            ArgumentException or InvalidOperationException or OverflowException)
        {
            _logger.LogWarning(exception, "Received invalid multiplayer protocol data");
            FailProtocol(exception.Message);
        }
    }

    /// <summary>
    /// Records a socket error without mutating deterministic game state.
    /// </summary>
    private void OnNetworkError(string error)
    {
        _logger.LogError("Multiplayer network error: {NetworkError}", error);
        StatusText = error;
    }

    /// <summary>
    /// Routes a decoded message to its phase-specific handler.
    /// </summary>
    private void ProcessMessage(NetworkMessageType type, BinaryReader reader)
    {
        switch (type)
        {
            case NetworkMessageType.Welcome:
                ProcessWelcome(reader);
                break;
            case NetworkMessageType.LobbyState:
                ProcessLobbyState(reader);
                break;
            case NetworkMessageType.LobbyUpdate:
                ProcessLobbyUpdate(reader);
                break;
            case NetworkMessageType.LobbySlotUpdate:
                ProcessLobbySlotUpdate(reader);
                break;
            case NetworkMessageType.StartGame:
                ProcessStartGame(reader);
                break;
            case NetworkMessageType.ClientCommand:
                ProcessClientCommand(reader);
                break;
            case NetworkMessageType.TickBatch:
                ProcessTickBatch(reader);
                break;
            case NetworkMessageType.StateHash:
                ProcessStateHash(reader);
                break;
            case NetworkMessageType.SnapshotRequest:
                ProcessSnapshotRequest(reader);
                break;
            case NetworkMessageType.StateSnapshot:
                ProcessStateSnapshot(reader);
                break;
            case NetworkMessageType.MatchPauseRequest:
                ProcessMatchPauseRequest(reader);
                break;
            case NetworkMessageType.MatchSpeedState:
                ProcessMatchSpeedState(reader);
                break;
            case NetworkMessageType.MatchPauseState:
                ProcessMatchPauseState(reader);
                break;
            case NetworkMessageType.ChatMessage:
                _receivedChatMessages.Enqueue(LockstepNetworkProtocol.ReadChatMessage(reader));
                break;
            default:
                throw new InvalidDataException("The network message is not supported.");
        }
    }

    /// <summary>
    /// Validates the host's protocol and complete multiplayer-map manifest.
    /// </summary>
    private void ProcessWelcome(BinaryReader reader)
    {
        if (IsHost || reader.ReadInt32() != LockstepNetworkProtocol.Version)
        {
            throw new InvalidDataException("The host uses an incompatible protocol.");
        }

        MultiplayerMapIdentity[] hostMaps = LockstepNetworkProtocol.ReadMapManifest(reader);
        _remoteMaps = hostMaps.ToDictionary(
            map => map.Name,
            map => map.Fingerprint,
            StringComparer.OrdinalIgnoreCase);

        StatusText = "Compatible session - waiting for lobby slot";
        SendClientLobbyUpdate();
    }

    /// <summary>
    /// Applies the canonical lobby state received from the host.
    /// </summary>
    private void ProcessLobbyState(BinaryReader reader)
    {
        if (IsHost)
        {
            throw new InvalidDataException("A client cannot publish lobby state.");
        }

        var lobbyState = LockstepNetworkProtocol.ReadLobbyState(reader);
        ValidateSelectedMap(lobbyState.MatchOptions.MapSelection);
        _lobby.ApplyCanonicalState(
            lobbyState.HostSlot,
            lobbyState.ClientSlot,
            lobbyState.Players,
            lobbyState.MatchOptions);

        if (Phase != MultiplayerSessionPhase.Playing)
        {
            Phase = MultiplayerSessionPhase.Lobby;
            StatusText = HostReady && ClientReady
                ? "Both players ready - waiting for host"
                : "Choose your team, faction and color. The host starts the match.";
        }

    }

    /// <summary>
    /// Ensures that the currently selected host map exists locally with identical level data.
    /// </summary>
    /// <param name="mapName">The host's selected map name.</param>
    private void ValidateSelectedMap(string mapName)
    {
        if (_remoteMaps.Count == 0 && _availableMaps.Count == 0)
        {
            return;
        }

        MultiplayerMapIdentity? localMap = null;
        foreach (MultiplayerMapIdentity candidate in _availableMaps)
        {
            if (string.Equals(candidate.Name, mapName, StringComparison.OrdinalIgnoreCase))
            {
                localMap = candidate;
                break;
            }
        }

        if (localMap is null ||
            !_remoteMaps.TryGetValue(mapName, out ulong remoteFingerprint) ||
            localMap.Value.Fingerprint != remoteFingerprint)
        {
            throw new InvalidDataException(
                $"The selected multiplayer map '{mapName}' differs between host and client.");
        }
    }

    /// <summary>
    /// Validates and applies a client's requested lobby changes.
    /// </summary>
    private void ProcessLobbyUpdate(BinaryReader reader)
    {
        if (!IsHost || Phase != MultiplayerSessionPhase.Lobby)
        {
            throw new InvalidDataException("Lobby updates are only accepted by a host in the lobby.");
        }

        var faction = (GameSpriteFaction)reader.ReadByte();
        int requestedColor = reader.ReadByte();
        bool ready = reader.ReadBoolean();
        string playerName = reader.ReadString();
        if (!LockstepNetworkProtocol.IsPlayableFaction(faction) ||
            (uint)requestedColor >= GameRules.PlayerColorCount ||
            !LockstepNetworkProtocol.IsValidPlayerName(playerName))
        {
            throw new InvalidDataException("The client requested invalid lobby options.");
        }

        // A resumed match takes none of these values. Faction, colour, and team are already
        // part of the running simulation, and letting a reconnecting client overwrite them
        // would desynchronise the match before its first tick. The canonical lobby still goes
        // back, so the client sees the participants the save recorded.
        if (IsResumePending)
        {
            // The handshake is what makes the peer a participant: only now does the client hold
            // the canonical lobby it needs to accept the restored match state.
            MarkResumingClientInLobby();
        }
        else
        {
            _lobby.ApplyClientValues(faction, requestedColor, ready, playerName);
        }

        BroadcastLobbyState();
    }

    /// <summary>
    /// Applies a client's editable-slot request to the authoritative host lobby.
    /// </summary>
    /// <param name="reader">The request payload reader.</param>
    private void ProcessLobbySlotUpdate(BinaryReader reader)
    {
        if (!IsHost || Phase != MultiplayerSessionPhase.Lobby || IsResumePending)
        {
            throw new InvalidDataException("Lobby slot updates are only accepted by a host in the lobby.");
        }

        int slotId = reader.ReadByte();
        var field = (MultiplayerLobbyField)reader.ReadByte();
        int direction = reader.ReadSByte();
        if (slotId != ClientSlot || field == MultiplayerLobbyField.Control)
        {
            throw new InvalidDataException("A client can only edit its own lobby participant.");
        }

        _lobby.ChangePlayerValue(slotId, field, direction);
        BroadcastLobbyState();
    }

    /// <summary>
    /// Starts the client simulation from the host's authoritative initial snapshot.
    /// </summary>
    private void ProcessStartGame(BinaryReader reader)
    {
        if (IsHost || Phase != MultiplayerSessionPhase.Lobby)
        {
            throw new InvalidDataException("The match start message is not valid in this phase.");
        }

        int[] expectedPlayerIds = LobbyPlayers
            .Where(player => player.PlayerType != MultiplayerLobbyPlayerType.Empty)
            .Select(player => player.SlotId)
            .ToArray();
        _match.StartClient(reader, expectedPlayerIds);

        Phase = MultiplayerSessionPhase.Playing;
        StatusText = "Match running";
    }

    /// <summary>
    /// Queues a valid client command for the host's next tick.
    /// </summary>
    private void ProcessClientCommand(BinaryReader reader)
    {
        if (!IsHost || Phase != MultiplayerSessionPhase.Playing || State is null)
        {
            throw new InvalidDataException("A client command is not valid in this phase.");
        }

        _match.ProcessClientCommand(reader, ClientSlot);
    }

    /// <summary>
    /// Applies one host-sequenced tick on a client.
    /// </summary>
    private void ProcessTickBatch(BinaryReader reader)
    {
        if (IsHost || Phase != MultiplayerSessionPhase.Playing || State is null)
        {
            throw new InvalidDataException("A tick batch is not valid in this phase.");
        }

        _match.ProcessTickBatch(reader);
    }

    /// <summary>
    /// Compares a remote state hash with the corresponding local hash.
    /// </summary>
    private void ProcessStateHash(BinaryReader reader)
    {
        if (Phase != MultiplayerSessionPhase.Playing || State is null)
        {
            throw new InvalidDataException("A state hash is not valid in this phase.");
        }

        _match.ProcessStateHash(reader);
    }

    /// <summary>
    /// Responds to a desynchronized client with the host's current state.
    /// </summary>
    private void ProcessSnapshotRequest(BinaryReader reader)
    {
        if (!IsHost || Phase != MultiplayerSessionPhase.Playing || State is null)
        {
            throw new InvalidDataException("A snapshot request is not valid in this phase.");
        }

        _match.ProcessSnapshotRequest(reader);
    }

    /// <summary>
    /// Replaces the client's local state with an authoritative host snapshot.
    /// </summary>
    /// <remarks>
    /// A snapshot the client did not ask for is accepted too. The host sends one after it rolled
    /// its own simulation back, and refusing it would drop the client out of a match that is
    /// still running perfectly well on the host.
    /// </remarks>
    private void ProcessStateSnapshot(BinaryReader reader)
    {
        if (IsHost || Phase != MultiplayerSessionPhase.Playing || State is null)
        {
            throw new InvalidDataException("A recovery snapshot is not valid in this phase.");
        }

        _match.ProcessStateSnapshot(reader);
    }

    /// <summary>
    /// Applies a remote human player's pause request on the authoritative host.
    /// </summary>
    /// <param name="reader">The pause-request payload reader.</param>
    private void ProcessMatchPauseRequest(BinaryReader reader)
    {
        if (!IsHost || Phase != MultiplayerSessionPhase.Playing || State is null)
        {
            throw new InvalidDataException("A match pause request is not valid in this phase.");
        }

        _match.ProcessPauseRequest(reader, ClientSlot);
    }

    /// <summary>Accepts pacing changes only from the host during a running match.</summary>
    private void ProcessMatchSpeedState(BinaryReader reader)
    {
        if (IsHost || Phase != MultiplayerSessionPhase.Playing || State is null)
        {
            throw new InvalidDataException("A match speed state is not valid in this phase.");
        }

        _match.ProcessSpeedState(reader);
    }

    /// <summary>
    /// Applies the host's canonical pause state on a client.
    /// </summary>
    /// <param name="reader">The pause-state payload reader.</param>
    private void ProcessMatchPauseState(BinaryReader reader)
    {
        if (IsHost || Phase != MultiplayerSessionPhase.Playing || State is null)
        {
            throw new InvalidDataException("A match pause state is not valid in this phase.");
        }

        _match.ProcessPauseState(reader);
    }

    /// <summary>
    /// Sends the current canonical lobby state to the connected client.
    /// </summary>
    private void BroadcastLobbyState()
    {
        if (!IsHost || !ClientConnected)
        {
            return;
        }

        SendToRemote(LockstepNetworkProtocol.CreateLobbyState(
            HostSlot,
            ClientSlot,
            LobbyPlayers,
            MatchOptions));
    }

    /// <summary>
    /// Sends the client's optimistic lobby choices to the host.
    /// </summary>
    private void SendClientLobbyUpdate()
    {
        if (IsHost || !ClientConnected)
        {
            return;
        }

        SendToRemote(LockstepNetworkProtocol.CreateLobbyUpdate(
            ClientFaction,
            ClientColor,
            ClientReady,
            _lobby.ClientPlayer.PlayerName));
    }

    /// <summary>
    /// Publishes a local lobby change through the role-appropriate message.
    /// </summary>
    private void PublishLocalLobbyChange()
    {
        if (IsHost)
        {
            BroadcastLobbyState();
        }
        else
        {
            SendClientLobbyUpdate();
        }
    }

    /// <summary>
    /// Sends one application message over LiteNetLib's reliable ordered channel.
    /// </summary>
    private void SendToRemote(byte[] message)
    {
        _transport.Send(message);
    }

    /// <summary>
    /// Ends the session after invalid remote protocol data.
    /// </summary>
    private void FailProtocol(string reason)
    {
        StatusText = GameText.Format("Protocol error: {0}", reason);
        Phase = MultiplayerSessionPhase.Disconnected;
        _transport.Disconnect();
    }
}
