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
using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Multiplayer.Lobby;

/// <summary>
/// Owns the canonical players and configurable rules of one multiplayer lobby.
/// </summary>
public sealed class MultiplayerLobby
{
    /// <summary>The value of a color reservation that excludes no color.</summary>
    private const int NoReservedColor = -1;

    private readonly MultiplayerLobbyPlayer[] _players;
    private readonly IReadOnlyList<MultiplayerLobbyPlayer> _readOnlyPlayers;
    private readonly IReadOnlyList<string> _availableMapNames;
    private readonly IReadOnlyList<PlayerAiOption> _availableAiOptions;
    private readonly bool _acceptsRemoteClient;
    private string _hostHumanName;

    /// <summary>Gets the host participant.</summary>
    public MultiplayerLobbyPlayer HostPlayer
    {
        get; private set;
    }

    /// <summary>Gets the client participant or its disconnected placeholder.</summary>
    public MultiplayerLobbyPlayer ClientPlayer
    {
        get; private set;
    }

    /// <summary>Gets all canonical lobby slots.</summary>
    public IReadOnlyList<MultiplayerLobbyPlayer> Players => _readOnlyPlayers;

    /// <summary>Gets the configurable match rules.</summary>
    public MultiplayerMatchOptions MatchOptions
    {
        get; private set;
    }

    /// <summary>Gets the computer players an AI slot can be switched to.</summary>
    public IReadOnlyList<PlayerAiOption> AvailableAiOptions => _availableAiOptions;

    /// <summary>Gets whether a remote human client is connected.</summary>
    public bool ClientConnected =>
        ClientPlayer.PlayerType == MultiplayerLobbyPlayerType.Human &&
        ClientPlayer.IsConnected;

    /// <summary>Gets whether the host watches computer players instead of taking part.</summary>
    /// <remarks>
    /// The host slot is the only one a person can hand over to the computer. Doing so leaves
    /// nobody playing, so the local endpoint keeps the slot as its point of view and stops
    /// issuing commands. Only a host without a connected client can be in this state.
    /// </remarks>
    public bool IsHostObserving =>
        HostPlayer.PlayerType != MultiplayerLobbyPlayerType.Human;

    /// <summary>Gets whether at least two slots are occupied.</summary>
    public bool HasEnoughPlayers =>
        _players.Count(player => player.PlayerType != MultiplayerLobbyPlayerType.Empty) >= 2;

    /// <summary>
    /// Creates the default lobby for a host or client process.
    /// </summary>
    /// <param name="localIsHost">Whether the local process owns the lobby.</param>
    /// <param name="localPlayerName">The local player's display name.</param>
    /// <param name="availableMapNames">The selectable map names.</param>
    /// <param name="availableAiOptions">
    /// The selectable computer players. An empty list leaves every AI slot on its stored
    /// selection, which is what a process without registered factories has to do.
    /// </param>
    /// <param name="acceptsRemoteClient">
    /// Whether a person can still join this lobby, which reserves a color for them.
    /// </param>
    public MultiplayerLobby(
        bool localIsHost,
        string localPlayerName,
        IReadOnlyList<string>? availableMapNames = null,
        IReadOnlyList<PlayerAiOption>? availableAiOptions = null,
        bool acceptsRemoteClient = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(localPlayerName);
        _acceptsRemoteClient = acceptsRemoteClient;
        _availableMapNames = availableMapNames?.ToArray() ?? [];
        _availableAiOptions = availableAiOptions?.ToArray() ?? [];
        _players = CreateDefaultPlayers();
        _readOnlyPlayers = Array.AsReadOnly(_players);
        HostPlayer = _players[0];
        HostPlayer.PlayerType = MultiplayerLobbyPlayerType.Human;
        HostPlayer.PlayerName = localIsHost ? localPlayerName : "Host";
        HostPlayer.IsConnected = true;
        _hostHumanName = HostPlayer.PlayerName;

        if (localIsHost)
        {
            MultiplayerLobbyPlayer defaults = _players[1];
            ClientPlayer = new MultiplayerLobbyPlayer(
                defaults.SlotId,
                MultiplayerLobbyPlayerType.Human,
                defaults.TeamId,
                defaults.Faction,
                defaults.ColorIndex,
                "Client",
                false);
        }
        else
        {
            ClientPlayer = _players[1];
            ClientPlayer.PlayerType = MultiplayerLobbyPlayerType.Human;
            ClientPlayer.PlayerName = localPlayerName;
        }

        MatchOptions = new MultiplayerMatchOptions
        {
            MapSelection = DefaultMapSelection,
        };
    }

    /// <summary>
    /// Determines whether the local endpoint may edit one player field.
    /// </summary>
    /// <param name="localIsHost">Whether the local endpoint is the host.</param>
    /// <param name="slotId">The one-based slot identifier.</param>
    /// <param name="field">The field to edit.</param>
    /// <returns>Whether the edit is permitted.</returns>
    public bool CanEdit(bool localIsHost, int slotId, MultiplayerLobbyField field)
    {
        if (!Enum.IsDefined(field) || (uint)(slotId - 1) >= GameRules.MaximumPlayerCount)
        {
            return false;
        }

        bool isHumanSlot = (slotId == HostPlayer.SlotId && !IsHostObserving) ||
            (ClientConnected && slotId == ClientPlayer.SlotId);
        if (field == MultiplayerLobbyField.Control)
        {
            // The host may hand their own slot to the computer to watch a match they do not
            // play, but only while nobody else is in the lobby: a connected client expects a
            // human counterpart, and the lobby state exchanged with them cannot describe one
            // that is missing.
            return localIsHost && (slotId == HostPlayer.SlotId
                ? !ClientConnected
                : !isHumanSlot);
        }

        if (field == MultiplayerLobbyField.StartPosition)
        {
            return _players[slotId - 1].PlayerType != MultiplayerLobbyPlayerType.Empty &&
                (localIsHost || slotId == ClientPlayer.SlotId && ClientConnected);
        }

        if (field == MultiplayerLobbyField.Ai)
        {
            return localIsHost &&
                _availableAiOptions.Count > 1 &&
                _players[slotId - 1].PlayerType == MultiplayerLobbyPlayerType.Ai;
        }

        int localPlayerId = localIsHost ? HostPlayer.SlotId : ClientPlayer.SlotId;
        return (slotId == localPlayerId && (localIsHost || ClientConnected)) ||
            (localIsHost && !isHumanSlot &&
                _players[slotId - 1].PlayerType == MultiplayerLobbyPlayerType.Ai);
    }

    /// <summary>
    /// Changes one host-owned match option.
    /// </summary>
    /// <param name="option">The option to change.</param>
    /// <param name="direction">One to advance or minus one to go back.</param>
    /// <returns>Whether the option changed.</returns>
    public bool ChangeMatchOption(MultiplayerMatchOption option, int direction) =>
        MatchOptions.Change(option, direction, _availableMapNames);

    /// <summary>
    /// Cycles the selected faction of the local participant.
    /// </summary>
    /// <param name="localIsHost">Whether the local participant is the host.</param>
    /// <remarks>An observing host has no participant of their own and changes nothing.</remarks>
    public void CycleLocalFaction(bool localIsHost)
    {
        if (localIsHost && IsHostObserving)
        {
            return;
        }

        MultiplayerLobbyPlayer player = localIsHost ? HostPlayer : ClientPlayer;
        player.Faction = CycleFaction(player.Faction, 1);
        player.IsReady = false;
    }

    /// <summary>
    /// Cycles the selected color of the local participant.
    /// </summary>
    /// <param name="localIsHost">Whether the local participant is the host.</param>
    /// <remarks>An observing host has no participant of their own and changes nothing.</remarks>
    public void CycleLocalColor(bool localIsHost)
    {
        if (localIsHost && IsHostObserving)
        {
            return;
        }

        MultiplayerLobbyPlayer player = localIsHost ? HostPlayer : ClientPlayer;
        int unavailable = localIsHost ? ClientPlayer.ColorIndex : HostPlayer.ColorIndex;
        int next = player.ColorIndex;
        do
        {
            next = (next + 1) % GameRules.PlayerColorCount;
        }
        while (ClientConnected && next == unavailable);

        player.ColorIndex = next;
        player.IsReady = false;
    }

    /// <summary>
    /// Toggles the ready state of the local participant when available.
    /// </summary>
    /// <param name="localIsHost">Whether the local participant is the host.</param>
    /// <returns>Whether the ready state changed.</returns>
    /// <remarks>An observing host has no participant of their own and changes nothing.</remarks>
    public bool ToggleLocalReady(bool localIsHost)
    {
        MultiplayerLobbyPlayer player = localIsHost ? HostPlayer : ClientPlayer;
        if (localIsHost ? IsHostObserving : !ClientConnected)
        {
            return false;
        }

        player.IsReady = !player.IsReady;
        return true;
    }

    /// <summary>
    /// Exchanges the host and client slots.
    /// </summary>
    /// <returns>Whether the players were swapped.</returns>
    public bool SwapHumanSlots()
    {
        if (!ClientConnected)
        {
            return false;
        }

        SwapSlots(HostPlayer, ClientPlayer);
        HostPlayer.IsReady = false;
        ClientPlayer.IsReady = false;
        return true;
    }

    /// <summary>
    /// Applies one authoritative player-field change.
    /// </summary>
    /// <param name="slotId">The one-based slot identifier.</param>
    /// <param name="field">The field to change.</param>
    /// <param name="direction">One to advance or minus one to go back.</param>
    public void ChangePlayerValue(int slotId, MultiplayerLobbyField field, int direction)
    {
        if ((uint)(slotId - 1) >= GameRules.MaximumPlayerCount)
        {
            throw new InvalidDataException("The lobby update references an unknown slot.");
        }

        if (!Enum.IsDefined(field) || direction is not -1 and not 1)
        {
            throw new InvalidDataException("The lobby update value or direction is invalid.");
        }

        if (field == MultiplayerLobbyField.Control)
        {
            ChangeSlotControl(slotId);
            return;
        }

        if (field == MultiplayerLobbyField.StartPosition)
        {
            MultiplayerLobbyPlayer startPositionPlayer = _players[slotId - 1];
            if (startPositionPlayer.PlayerType == MultiplayerLobbyPlayerType.Empty)
            {
                throw new InvalidDataException("An empty lobby slot has no editable start position.");
            }

            ChangeStartPosition(startPositionPlayer, direction);
            return;
        }

        if (field == MultiplayerLobbyField.Ai)
        {
            MultiplayerLobbyPlayer aiPlayer = _players[slotId - 1];
            if (aiPlayer.PlayerType != MultiplayerLobbyPlayerType.Ai)
            {
                throw new InvalidDataException(
                    "Only a computer-controlled slot has a selectable computer player.");
            }

            CycleAiSelection(aiPlayer, direction);
            return;
        }

        if (slotId == HostPlayer.SlotId && !IsHostObserving)
        {
            int reservedColor = _acceptsRemoteClient ? ClientPlayer.ColorIndex : NoReservedColor;
            ChangeHumanValue(HostPlayer, reservedColor, field, direction);
            return;
        }

        if (ClientConnected && slotId == ClientPlayer.SlotId)
        {
            ChangeHumanValue(ClientPlayer, HostPlayer.ColorIndex, field, direction);
            return;
        }

        MultiplayerLobbyPlayer player = _players[slotId - 1];
        if (player.PlayerType != MultiplayerLobbyPlayerType.Ai)
        {
            throw new InvalidDataException("An empty lobby slot has no editable player values.");
        }

        switch (field)
        {
            case MultiplayerLobbyField.TeamId:
                player.TeamId = CycleNumber(player.TeamId, GameRules.MaximumPlayerCount, direction);
                break;
            case MultiplayerLobbyField.Faction:
                player.Faction = CycleFaction(player.Faction, direction);
                break;
            case MultiplayerLobbyField.Color:
                player.ColorIndex = CycleNumber(
                    player.ColorIndex + 1,
                    GameRules.PlayerColorCount,
                    direction) - 1;
                break;
        }
    }

    /// <summary>Changes the implementation selected for one computer-controlled slot.</summary>
    /// <param name="slotId">The one-based lobby slot identifier.</param>
    /// <param name="selection">The factory and optional configuration to select.</param>
    public void SetAiSelection(int slotId, PlayerAiSelection selection)
    {
        ArgumentNullException.ThrowIfNull(selection);
        if ((uint)(slotId - 1) >= GameRules.MaximumPlayerCount)
        {
            throw new ArgumentOutOfRangeException(nameof(slotId));
        }

        MultiplayerLobbyPlayer player = _players[slotId - 1];
        if (player.PlayerType != MultiplayerLobbyPlayerType.Ai)
        {
            throw new InvalidOperationException(
                "A computer-player selection can only be assigned to an AI slot.");
        }

        player.AiSelection = selection;
        player.IsReady = false;
    }

    /// <summary>
    /// Assigns the remote client to the first empty canonical slot.
    /// </summary>
    /// <returns>Whether a slot was available.</returns>
    /// <remarks>
    /// A lobby the host only watches takes no client. The canonical lobby state a client is
    /// sent describes two human participants, and an observing host is not one of them.
    /// </remarks>
    public bool ConnectClient()
    {
        int? slotId = IsHostObserving ? null : FindNextEmptyClientSlot();
        if (!slotId.HasValue)
        {
            return false;
        }

        MovePlayer(ClientPlayer, slotId.Value);
        ClientPlayer.PlayerType = MultiplayerLobbyPlayerType.Human;
        ClientPlayer.PlayerName = "Client";
        ClientPlayer.IsConnected = true;
        return true;
    }

    /// <summary>
    /// Restores the participants of a save game and marks every remote one as absent.
    /// </summary>
    /// <param name="hostSlot">The slot of the person resuming the match.</param>
    /// <param name="clientSlot">The slot reserved for the joining participant.</param>
    /// <param name="players">The eight participants the save recorded.</param>
    /// <param name="matchOptions">The rules the match was started with.</param>
    /// <remarks>
    /// A save records who played, not who is reachable now. Their connection flags describe a
    /// session that no longer exists, so restoring them unchanged would report a participant as
    /// present who has not even been asked to rejoin.
    /// </remarks>
    public void RestoreSavedMatch(
        int hostSlot,
        int clientSlot,
        MultiplayerLobbyPlayer[] players,
        MultiplayerMatchOptions matchOptions)
    {
        ApplyCanonicalState(hostSlot, clientSlot, players, matchOptions);
        foreach (MultiplayerLobbyPlayer player in _players)
        {
            bool isResumingHost = player.SlotId == hostSlot;
            player.IsConnected = isResumingHost;
            player.IsReady = isResumingHost;
        }
    }

    /// <summary>
    /// Marks the participant of one occupied slot as connected again.
    /// </summary>
    /// <param name="slotId">The one-based slot the returning participant belongs to.</param>
    /// <returns>Whether the slot could take the returning participant.</returns>
    /// <remarks>
    /// A resumed save is different from a fresh lobby: the returning person owns units,
    /// structures, and resources that carry their slot identifier, so they have to come back
    /// into exactly that slot. <see cref="ConnectClient"/> looks for a free slot instead, which
    /// is right when a lobby is being filled and wrong when a match is being continued.
    /// </remarks>
    public bool ReconnectClient(int slotId)
    {
        if ((uint)(slotId - 1) >= GameRules.MaximumPlayerCount)
        {
            return false;
        }

        MultiplayerLobbyPlayer player = _players[slotId - 1];
        if (player.PlayerType != MultiplayerLobbyPlayerType.Human || player.IsConnected)
        {
            return false;
        }

        player.IsConnected = true;
        player.IsReady = true;
        ClientPlayer = player;
        return true;
    }

    /// <summary>
    /// Marks the remote participant as absent while keeping their slot.
    /// </summary>
    /// <remarks>
    /// A resumed match must not free the slot when its participant drops out. The slot holds
    /// the identity their units, structures, and resources belong to, and
    /// <see cref="ReconnectClient"/> needs it to still be theirs when they come back.
    /// </remarks>
    public void SuspendClient()
    {
        ClientPlayer.IsConnected = false;
        ClientPlayer.IsReady = false;
    }

    /// <summary>
    /// Removes the remote client from the canonical host lobby.
    /// </summary>
    public void DisconnectClient()
    {
        ClientPlayer.IsConnected = false;
        ClientPlayer.IsReady = false;
        int clientSlot = ClientPlayer.SlotId;
        int clientStartPosition = ClientPlayer.StartPosition;
        _players[clientSlot - 1] = new MultiplayerLobbyPlayer(
            clientSlot,
            MultiplayerLobbyPlayerType.Empty,
            ClientPlayer.TeamId,
            ClientPlayer.Faction,
            ClientPlayer.ColorIndex,
            string.Empty,
            false,
            startPosition: clientStartPosition);
        ClientPlayer = new MultiplayerLobbyPlayer(
            clientSlot,
            MultiplayerLobbyPlayerType.Human,
            ClientPlayer.TeamId,
            ClientPlayer.Faction,
            ClientPlayer.ColorIndex,
            "Client",
            false,
            startPosition: clientStartPosition);
    }

    /// <summary>
    /// Updates the remote connection marker on a client-side lobby.
    /// </summary>
    /// <param name="connected">Whether the remote host connection is available.</param>
    public void SetClientConnection(bool connected)
    {
        ClientPlayer.IsConnected = connected;
        if (!connected)
        {
            ClientPlayer.IsReady = false;
        }
    }

    /// <summary>
    /// Replaces a client's optimistic lobby with the host's canonical state.
    /// </summary>
    /// <param name="hostSlot">The host slot.</param>
    /// <param name="clientSlot">The client slot.</param>
    /// <param name="players">The eight canonical players.</param>
    /// <param name="matchOptions">The canonical match options.</param>
    public void ApplyCanonicalState(
        int hostSlot,
        int clientSlot,
        MultiplayerLobbyPlayer[] players,
        MultiplayerMatchOptions matchOptions)
    {
        ArgumentNullException.ThrowIfNull(players);
        ArgumentNullException.ThrowIfNull(matchOptions);
        if (players.Length != GameRules.MaximumPlayerCount)
        {
            throw new ArgumentException("The canonical lobby must contain eight slots.", nameof(players));
        }
        if (players.Select(player => player.StartPosition).Distinct().Count() != players.Length)
        {
            throw new InvalidDataException("The canonical lobby assigns duplicate start positions.");
        }

        MultiplayerLobbyPlayer host = players[hostSlot - 1];
        MultiplayerLobbyPlayer client = players[clientSlot - 1];

        // The slot reserved for a client can hold a computer player, which may take any color.
        if (host.PlayerType == MultiplayerLobbyPlayerType.Human &&
            client.PlayerType == MultiplayerLobbyPlayerType.Human &&
            host.ColorIndex == client.ColorIndex)
        {
            throw new InvalidDataException("The lobby assigns duplicate Human colors.");
        }

        players.CopyTo(_players, 0);
        HostPlayer = _players[hostSlot - 1];
        ClientPlayer = _players[clientSlot - 1];
        MatchOptions = matchOptions;
    }

    /// <summary>
    /// Applies the slot configuration and match rules a previous session ended with.
    /// </summary>
    /// <param name="slots">The remembered configuration of all eight slots.</param>
    /// <param name="matchOptions">The remembered match rules.</param>
    /// <remarks>
    /// <para>
    /// These values were written by an earlier run of the application, so nothing about them is
    /// guaranteed. Every unusable entry falls back to what a fresh lobby would have used, and a
    /// list that is not eight slots long is ignored altogether. The alternative - refusing the
    /// file - would cost the player every remembered value over a single bad one.
    /// </para>
    /// <para>
    /// Names and connection flags are derived rather than restored. They describe a session
    /// that has ended: the person hosting now carries the name they just entered, and a client
    /// who was present when the file was written is not present now.
    /// </para>
    /// </remarks>
    public void RestoreDefaults(
        IReadOnlyList<MultiplayerLobbySlotDefaults> slots,
        MultiplayerMatchOptions matchOptions)
    {
        ArgumentNullException.ThrowIfNull(slots);
        ArgumentNullException.ThrowIfNull(matchOptions);
        if (slots.Count != GameRules.MaximumPlayerCount || ClientConnected)
        {
            return;
        }

        MultiplayerLobbyPlayer[] defaults = CreateDefaultPlayers();
        int[] startPositions = ResolveRestoredStartPositions(slots, defaults);
        for (int index = 0; index < _players.Length; index++)
        {
            MultiplayerLobbyPlayer player = _players[index];
            MultiplayerLobbySlotDefaults slot = slots[index];
            MultiplayerLobbyPlayer fallback = defaults[index];
            player.PlayerType = ResolveRestoredControl(player.SlotId, slot.Control, fallback);
            player.AiSelection = player.PlayerType == MultiplayerLobbyPlayerType.Ai
                ? ResolveRestoredAiSelection(slot.AiSelection)
                : null;
            player.TeamId = IsValidSlotNumber(slot.TeamId) ? slot.TeamId!.Value : fallback.TeamId;
            player.Faction = IsPlayableFaction(slot.Faction) ? slot.Faction!.Value : fallback.Faction;
            player.ColorIndex = IsValidColorIndex(slot.ColorIndex)
                ? slot.ColorIndex!.Value
                : fallback.ColorIndex;
            player.StartPosition = startPositions[index];
            player.PlayerName = ResolveRestoredName(player);
            player.IsConnected = player.PlayerType != MultiplayerLobbyPlayerType.Empty;
            player.IsReady = false;
        }

        if (!_availableMapNames.Any(mapName => string.Equals(
                mapName,
                matchOptions.MapSelection,
                StringComparison.OrdinalIgnoreCase)))
        {
            // The remembered map can be gone: map files are loaded from the installation, and
            // that is not the same set it was when the file was written.
            matchOptions.MapSelection = DefaultMapSelection;
        }

        MatchOptions = matchOptions;
    }

    /// <summary>Replaces a removed remembered AI with an available default while retaining valid configurations.</summary>
    /// <param name="selection">The remembered factory and its optional configuration.</param>
    /// <returns>The selection to use in the restored lobby.</returns>
    /// <remarks>A lobby without factory information preserves selections for the owning process to resolve.</remarks>
    private PlayerAiSelection ResolveRestoredAiSelection(PlayerAiSelection? selection)
    {
        selection ??= PlayerAiSelection.LegacyDefault;
        if (_availableAiOptions.Count == 0 || _availableAiOptions.Any(option => string.Equals(
                option.Selection.FactoryId, selection.FactoryId, StringComparison.OrdinalIgnoreCase)))
        {
            return selection;
        }

        return _availableAiOptions.Any(option => string.Equals(
                option.Selection.FactoryId, PlayerAiSelection.LegacyDefaultFactoryId, StringComparison.OrdinalIgnoreCase))
            ? PlayerAiSelection.LegacyDefault
            : _availableAiOptions[0].Selection;
    }

    /// <summary>
    /// Applies validated client-owned values to the authoritative host lobby.
    /// </summary>
    /// <param name="faction">The requested faction.</param>
    /// <param name="colorIndex">The requested color.</param>
    /// <param name="ready">The requested ready state.</param>
    /// <param name="playerName">The requested player name.</param>
    public void ApplyClientValues(
        GameSpriteFaction faction,
        int colorIndex,
        bool ready,
        string playerName)
    {
        ClientPlayer.Faction = faction;
        ClientPlayer.ColorIndex = colorIndex == HostPlayer.ColorIndex
            ? (colorIndex + 1) % GameRules.PlayerColorCount
            : colorIndex;
        ClientPlayer.PlayerName = playerName;
        ClientPlayer.IsReady = ready;
    }

    /// <summary>
    /// Configures the local host and first empty slot for a debug match.
    /// </summary>
    /// <param name="mapName">The selected debug map.</param>
    public void ConfigureDebugMatch(string mapName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mapName);
        MatchOptions.MapSelection = mapName;
        HostPlayer.Faction = GameSpriteFaction.Mechanoids;
        MultiplayerLobbyPlayer aiPlayer = _players.FirstOrDefault(
            player => player.PlayerType == MultiplayerLobbyPlayerType.Empty)
            ?? throw new InvalidOperationException(
                "The debug match has no empty slot for an AI participant.");
        ChangePlayerValue(aiPlayer.SlotId, MultiplayerLobbyField.Control, 1);
    }

    /// <summary>
    /// Hands the first empty slot to a computer player unless another slot is already occupied.
    /// </summary>
    public void EnsureOpponent()
    {
        if (HasEnoughPlayers)
        {
            return;
        }

        MultiplayerLobbyPlayer emptySlot = _players.First(
            player => player.PlayerType == MultiplayerLobbyPlayerType.Empty);
        ChangeSlotControl(emptySlot.SlotId);
    }

    /// <summary>
    /// Finds the first empty slot available to a remote client.
    /// </summary>
    /// <returns>The one-based slot identifier, or <see langword="null"/>.</returns>
    public int? FindNextEmptyClientSlot()
    {
        for (int slotId = 1; slotId <= GameRules.MaximumPlayerCount; slotId++)
        {
            if (slotId != HostPlayer.SlotId &&
                _players[slotId - 1].PlayerType == MultiplayerLobbyPlayerType.Empty)
            {
                return slotId;
            }
        }

        return null;
    }

    /// <summary>
    /// Gets the map a lobby selects when no other choice is available.
    /// </summary>
    private string DefaultMapSelection =>
        _availableMapNames.Count > 0 ? _availableMapNames[0] : "NONE";

    /// <summary>
    /// Determines the control a restored slot receives.
    /// </summary>
    /// <param name="slotId">The one-based slot identifier.</param>
    /// <param name="control">The remembered control, if any.</param>
    /// <param name="fallback">The slot a fresh lobby would have created.</param>
    /// <returns>The control the slot is restored with.</returns>
    /// <remarks>
    /// Two states cannot come back. The host slot is never empty, because it stays the local
    /// endpoint's point of view even when a computer player took it over; and no other slot is
    /// human, because the client the file remembers is not connected to this lobby.
    /// </remarks>
    private MultiplayerLobbyPlayerType ResolveRestoredControl(
        int slotId,
        MultiplayerLobbyPlayerType? control,
        MultiplayerLobbyPlayer fallback)
    {
        MultiplayerLobbyPlayerType restored =
            control is { } value && Enum.IsDefined(value) ? value : fallback.PlayerType;
        if (restored == MultiplayerLobbyPlayerType.Ai)
        {
            return MultiplayerLobbyPlayerType.Ai;
        }

        return slotId == HostPlayer.SlotId
            ? MultiplayerLobbyPlayerType.Human
            : MultiplayerLobbyPlayerType.Empty;
    }

    /// <summary>
    /// Derives the displayed name of one restored slot from its control.
    /// </summary>
    /// <param name="player">The slot whose control has already been restored.</param>
    /// <returns>The name the slot is displayed under.</returns>
    private string ResolveRestoredName(MultiplayerLobbyPlayer player) => player.PlayerType switch
    {
        MultiplayerLobbyPlayerType.Human => _hostHumanName,
        MultiplayerLobbyPlayerType.Ai => $"CPU {player.SlotId}",
        _ => string.Empty,
    };

    /// <summary>
    /// Resolves the eight restored start positions, which have to stay one permutation.
    /// </summary>
    /// <param name="slots">The remembered slots.</param>
    /// <param name="defaults">The slots a fresh lobby would have created.</param>
    /// <returns>The start position of every slot in slot order.</returns>
    /// <remarks>
    /// Start positions are exchanged, never assigned twice: both the lobby state sent to a
    /// client and the lobby of a save reject duplicates. A remembered list that is not a
    /// permutation is therefore dropped as a whole rather than per slot.
    /// </remarks>
    private static int[] ResolveRestoredStartPositions(
        IReadOnlyList<MultiplayerLobbySlotDefaults> slots,
        MultiplayerLobbyPlayer[] defaults)
    {
        int[] restored = slots
            .Select((slot, index) => IsValidSlotNumber(slot.StartPosition)
                ? slot.StartPosition!.Value
                : defaults[index].StartPosition)
            .ToArray();
        return restored.Distinct().Count() == restored.Length
            ? restored
            : defaults.Select(player => player.StartPosition).ToArray();
    }

    /// <summary>
    /// Determines whether a remembered value names an existing lobby slot.
    /// </summary>
    /// <param name="value">The remembered value, if any.</param>
    /// <returns>Whether the value is one through eight.</returns>
    private static bool IsValidSlotNumber(int? value) =>
        value is { } number && (uint)(number - 1) < GameRules.MaximumPlayerCount;

    /// <summary>
    /// Determines whether a remembered value names an existing player color.
    /// </summary>
    /// <param name="value">The remembered value, if any.</param>
    /// <returns>Whether the value is a valid color index.</returns>
    private static bool IsValidColorIndex(int? value) =>
        value is { } index && (uint)index < GameRules.PlayerColorCount;

    /// <summary>
    /// Determines whether a remembered value names a playable faction.
    /// </summary>
    /// <param name="faction">The remembered faction, if any.</param>
    /// <returns>Whether the faction can be selected in the lobby.</returns>
    private static bool IsPlayableFaction(GameSpriteFaction? faction) =>
        faction is GameSpriteFaction.Remnants or
            GameSpriteFaction.Ashborn or
            GameSpriteFaction.Mechanoids;

    /// <summary>
    /// Creates canonical empty lobby slots.
    /// </summary>
    /// <returns>The default slots.</returns>
    private static MultiplayerLobbyPlayer[] CreateDefaultPlayers()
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
            players[index] = new MultiplayerLobbyPlayer(
                index + 1,
                MultiplayerLobbyPlayerType.Empty,
                index + 1,
                factions[index % factions.Length],
                index,
                string.Empty,
                false);
        }

        return players;
    }

    /// <summary>
    /// Toggles one slot between empty and AI control, or the host slot between playing and
    /// observing.
    /// </summary>
    /// <param name="slotId">The one-based slot identifier.</param>
    private void ChangeSlotControl(int slotId)
    {
        if (ClientConnected &&
            (slotId == HostPlayer.SlotId || slotId == ClientPlayer.SlotId))
        {
            throw new InvalidDataException(
                "A connected Human participant cannot be changed to an AI.");
        }

        if (slotId == HostPlayer.SlotId)
        {
            ChangeHostSlotControl();
            return;
        }

        MultiplayerLobbyPlayer player = _players[slotId - 1];
        bool enableAi = player.PlayerType == MultiplayerLobbyPlayerType.Empty;
        player.PlayerType = enableAi
            ? MultiplayerLobbyPlayerType.Ai
            : MultiplayerLobbyPlayerType.Empty;
        player.AiSelection = enableAi ? PlayerAiSelection.LegacyDefault : null;
        player.PlayerName = enableAi ? $"CPU {slotId}" : string.Empty;
        player.IsConnected = enableAi;
        player.IsReady = false;
    }

    /// <summary>
    /// Hands the host slot to a computer player or takes it back.
    /// </summary>
    /// <remarks>
    /// The host slot never becomes empty. It stays the local endpoint's point of view for the
    /// camera, the sidebar, and the fog of war, so a match without a human host is watched
    /// through the computer player that took the slot over.
    /// </remarks>
    private void ChangeHostSlotControl()
    {
        if (IsHostObserving)
        {
            HostPlayer.PlayerType = MultiplayerLobbyPlayerType.Human;
            HostPlayer.AiSelection = null;
            HostPlayer.PlayerName = _hostHumanName;
        }
        else
        {
            _hostHumanName = HostPlayer.PlayerName;
            HostPlayer.PlayerType = MultiplayerLobbyPlayerType.Ai;
            HostPlayer.AiSelection = PlayerAiSelection.LegacyDefault;
            HostPlayer.PlayerName = $"CPU {HostPlayer.SlotId}";
        }

        HostPlayer.IsConnected = true;
        HostPlayer.IsReady = false;
    }

    /// <summary>
    /// Exchanges the selected participant's custom start position with the adjacent assignment.
    /// </summary>
    /// <param name="player">The participant whose position changes.</param>
    /// <param name="direction">One to advance or minus one to go back.</param>
    private void ChangeStartPosition(MultiplayerLobbyPlayer player, int direction)
    {
        int nextPosition = CycleNumber(
            player.StartPosition,
            GameRules.MaximumPlayerCount,
            direction);
        MultiplayerLobbyPlayer other = _players.Single(
            candidate => candidate.StartPosition == nextPosition);
        other.StartPosition = player.StartPosition;
        player.StartPosition = nextPosition;
        player.IsReady = false;
        if (other.PlayerType != MultiplayerLobbyPlayerType.Empty)
        {
            other.IsReady = false;
        }
    }

    /// <summary>
    /// Advances one AI slot to the next or previous registered computer player.
    /// </summary>
    /// <remarks>
    /// A stored selection no process here offers any more, such as one restored from a save
    /// written with another build, starts the cycle at the first available option.
    /// </remarks>
    /// <param name="player">The computer-controlled slot.</param>
    /// <param name="direction">One to advance or minus one to go back.</param>
    private void CycleAiSelection(MultiplayerLobbyPlayer player, int direction)
    {
        if (_availableAiOptions.Count == 0)
        {
            return;
        }

        int currentIndex = player.AiSelection is null
            ? -1
            : IndexOfAiOption(player.AiSelection);
        int nextIndex = currentIndex < 0
            ? 0
            : (currentIndex + direction + _availableAiOptions.Count) % _availableAiOptions.Count;
        player.AiSelection = _availableAiOptions[nextIndex].Selection;
        player.IsReady = false;
    }

    /// <summary>Finds one selection in the available options.</summary>
    /// <param name="selection">The stored selection.</param>
    /// <returns>The zero-based option index, or minus one when it is not offered.</returns>
    private int IndexOfAiOption(PlayerAiSelection selection)
    {
        for (int index = 0; index < _availableAiOptions.Count; index++)
        {
            PlayerAiSelection option = _availableAiOptions[index].Selection;
            if (string.Equals(option.FactoryId, selection.FactoryId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(option.ConfigurationId, selection.ConfigurationId, StringComparison.Ordinal))
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>
    /// Changes one human-owned field and clears ready state.
    /// </summary>
    /// <param name="player">The player to change.</param>
    /// <param name="unavailableColor">The other human color.</param>
    /// <param name="field">The field to change.</param>
    /// <param name="direction">The cycle direction.</param>
    private static void ChangeHumanValue(
        MultiplayerLobbyPlayer player,
        int unavailableColor,
        MultiplayerLobbyField field,
        int direction)
    {
        player.TeamId = field == MultiplayerLobbyField.TeamId
            ? CycleNumber(player.TeamId, GameRules.MaximumPlayerCount, direction)
            : player.TeamId;
        player.Faction = field == MultiplayerLobbyField.Faction
            ? CycleFaction(player.Faction, direction)
            : player.Faction;
        player.ColorIndex = field == MultiplayerLobbyField.Color
            ? CycleHumanColor(player.ColorIndex, unavailableColor, direction)
            : player.ColorIndex;
        player.IsReady = false;
    }

    /// <summary>
    /// Moves one player into an empty canonical slot.
    /// </summary>
    /// <param name="player">The player to move.</param>
    /// <param name="targetSlot">The destination slot.</param>
    private void MovePlayer(MultiplayerLobbyPlayer player, int targetSlot)
    {
        MultiplayerLobbyPlayer target = _players[targetSlot - 1];
        if (ReferenceEquals(player, target))
        {
            return;
        }

        if (target.PlayerType != MultiplayerLobbyPlayerType.Empty)
        {
            throw new InvalidOperationException("The target lobby slot is occupied.");
        }

        int sourceIndex = Array.IndexOf(_players, player);
        if (sourceIndex >= 0)
        {
            _players[sourceIndex] = target;
            target.SlotId = sourceIndex + 1;
        }
        else
        {
            player.StartPosition = target.StartPosition;
        }

        _players[targetSlot - 1] = player;
        player.SlotId = targetSlot;
    }

    /// <summary>
    /// Exchanges two canonical lobby slots.
    /// </summary>
    /// <param name="first">The first player.</param>
    /// <param name="second">The second player.</param>
    private void SwapSlots(MultiplayerLobbyPlayer first, MultiplayerLobbyPlayer second)
    {
        int firstSlot = first.SlotId;
        int secondSlot = second.SlotId;
        _players[firstSlot - 1] = second;
        second.SlotId = firstSlot;
        _players[secondSlot - 1] = first;
        first.SlotId = secondSlot;
    }

    /// <summary>
    /// Cycles a human color while skipping an unavailable color.
    /// </summary>
    /// <param name="current">The current color.</param>
    /// <param name="unavailable">The unavailable color.</param>
    /// <param name="direction">The cycle direction.</param>
    /// <returns>The next available color.</returns>
    private static int CycleHumanColor(int current, int unavailable, int direction)
    {
        int next = current;
        do
        {
            next = CycleNumber(next + 1, GameRules.PlayerColorCount, direction) - 1;
        }
        while (next == unavailable);

        return next;
    }

    /// <summary>
    /// Cycles a one-based number through an inclusive range.
    /// </summary>
    /// <param name="value">The current value.</param>
    /// <param name="maximum">The inclusive maximum.</param>
    /// <param name="direction">The cycle direction.</param>
    /// <returns>The adjacent value.</returns>
    private static int CycleNumber(int value, int maximum, int direction) =>
        ((value - 1 + direction + maximum) % maximum) + 1;

    /// <summary>
    /// Cycles a playable faction in display order.
    /// </summary>
    /// <param name="faction">The current faction.</param>
    /// <param name="direction">The cycle direction.</param>
    /// <returns>The adjacent faction.</returns>
    private static GameSpriteFaction CycleFaction(GameSpriteFaction faction, int direction)
    {
        int index = faction switch
        {
            GameSpriteFaction.Remnants => 1,
            GameSpriteFaction.Ashborn => 2,
            GameSpriteFaction.Mechanoids => 3,
            _ => throw new InvalidDataException("The lobby faction is invalid."),
        };
        return CycleNumber(index, 3, direction) switch
        {
            1 => GameSpriteFaction.Remnants,
            2 => GameSpriteFaction.Ashborn,
            _ => GameSpriteFaction.Mechanoids,
        };
    }
}
