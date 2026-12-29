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

using System.Diagnostics.CodeAnalysis;
using GameCoreLib.Combat;
using GameCoreLib.Actions;
using GameCoreLib.Ai;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.SpriteFiles;
using GameCoreLib.Map;
using GameCoreLib.Navigation;
using GameCoreLib.Production;
using GameApp.Saves;
using GameApp.Simulation;
using GameCoreLib;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using GameApp.Multiplayer;

namespace GameApp.Networking;

/// <summary>
/// Coordinates the two-player lobby, LiteNetLib transport, and deterministic lockstep match.
/// </summary>
/// <remarks>
/// A local session is a host whose transport is never started: it owns the same lobby and the
/// same match, and nobody can reach it.
/// </remarks>
internal sealed partial class MultiplayerSession : IDisposable
{
    internal const int DefaultPort = 9050;

    private const string ConnectionKey = "CCE-Lockstep-1";
    private const string DebugMultiplayerMapName = "MLTI_02";
    private const int DebugBuildingSpeedMultiplier = 10;
    private readonly MultiplayerTransport _transport;
    private readonly LockstepMatchController _match;
    private readonly MultiplayerLobby _lobby;
    private readonly Queue<string> _receivedChatMessages = new();
    private readonly IReadOnlyList<string> _availableMapNames;
    private readonly IReadOnlyList<MultiplayerMapIdentity> _availableMaps;
    private IReadOnlyDictionary<string, ulong> _remoteMaps =
        new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);
    private readonly ILogger<MultiplayerSession> _logger;
    private bool _isDisposed;
    private bool _isResumingClientInLobby;

    /// <summary>Gets whether this process owns the lobby and sequences the match.</summary>
    internal bool IsHost => Role is MultiplayerSessionRole.Host or MultiplayerSessionRole.Local;

    /// <summary>Gets whether this session runs on this machine without a network endpoint.</summary>
    internal bool IsLocal => Role == MultiplayerSessionRole.Local;

    /// <summary>Gets the local endpoint role.</summary>
    internal MultiplayerSessionRole Role
    {
        get;
    }

    /// <summary>Gets the current connection or match phase.</summary>
    internal MultiplayerSessionPhase Phase
    {
        get; private set;
    }

    /// <summary>Gets the latest user-facing network status.</summary>
    internal string StatusText
    {
        get; private set;
    }

    /// <summary>Gets whether the second participant is connected.</summary>
    internal bool ClientConnected =>
        _lobby.ClientConnected;

    /// <summary>Gets whether a second human takes part in the running match to write to.</summary>
    internal bool CanSendMessages => !IsLocal && ClientConnected && Phase == MultiplayerSessionPhase.Playing;

    /// <summary>Gets the local human player's name.</summary>
    internal string LocalPlayerName => IsHost ? _lobby.HostPlayer.PlayerName : _lobby.ClientPlayer.PlayerName;

    /// <summary>Gets the other human player's name.</summary>
    internal string RemotePlayerName => IsHost ? _lobby.ClientPlayer.PlayerName : _lobby.HostPlayer.PlayerName;

    /// <summary>
    /// Sends one message to the other human player.
    /// </summary>
    /// <param name="text">The message text.</param>
    /// <remarks>
    /// A message is not simulation state: it travels beside the command stream and is neither
    /// hashed nor saved.
    /// </remarks>
    internal void SendChatMessage(string text)
    {
        if (CanSendMessages)
        {
            _transport.Send(LockstepNetworkProtocol.CreateChatMessage(text));
        }
    }

    /// <summary>
    /// Takes the oldest message received from the other human player.
    /// </summary>
    /// <param name="text">Receives the message text.</param>
    /// <returns>Whether a message was waiting.</returns>
    internal bool TryTakeChatMessage([NotNullWhen(true)] out string? text) =>
        _receivedChatMessages.TryDequeue(out text);

    /// <summary>Gets the host participant's selected player slot.</summary>
    internal int HostSlot => _lobby.HostPlayer.SlotId;

    /// <summary>Gets the host participant's selected faction.</summary>
    internal GameSpriteFaction HostFaction => _lobby.HostPlayer.Faction;

    /// <summary>Gets the host participant's selected color.</summary>
    internal int HostColor => _lobby.HostPlayer.ColorIndex;

    /// <summary>Gets whether the host participant is ready.</summary>
    internal bool HostReady => _lobby.HostPlayer.IsReady;

    /// <summary>Gets the client participant's selected player slot.</summary>
    internal int ClientSlot => _lobby.ClientPlayer.SlotId;

    /// <summary>Gets the client participant's selected faction.</summary>
    internal GameSpriteFaction ClientFaction => _lobby.ClientPlayer.Faction;

    /// <summary>Gets the client participant's selected color.</summary>
    internal int ClientColor => _lobby.ClientPlayer.ColorIndex;

    /// <summary>Gets whether the client participant is ready.</summary>
    internal bool ClientReady => _lobby.ClientPlayer.IsReady;

    /// <summary>Gets the player slot controlled by the local process.</summary>
    internal int LocalPlayerId => IsHost ? HostSlot : ClientSlot;

    /// <summary>Gets whether the local process only watches a match of computer players.</summary>
    /// <remarks>
    /// The host can hand their own lobby slot to a computer player, which leaves nobody playing
    /// locally. The slot stays the point of view of the camera, the sidebar, and the fog of war,
    /// so the match is watched through it - but nothing may be commanded in its name.
    /// </remarks>
    internal bool IsObserver => IsHost && _lobby.IsHostObserving;

    /// <summary>Gets the current deterministic game state while a match is active.</summary>
    internal LockstepGameState? State => _match.State;

    /// <summary>Gets the local player's assigned map start position after level attachment.</summary>
    internal StartPosition? LocalStartPosition => _match.LocalStartPosition;

    /// <summary>Gets the most recently calculated local state hash.</summary>
    internal ulong LastStateHash => _match.LastStateHash;

    /// <summary>Gets the number of snapshot recoveries initiated by this client.</summary>
    internal int DesyncRecoveryCount => _match.DesyncRecoveryCount;

    /// <summary>Gets the number of simulation failures this host recovered by rolling back.</summary>
    internal int RollbackRecoveryCount => _match.RollbackRecoveryCount;

    /// <summary>Gets whether this client is waiting for an authoritative snapshot.</summary>
    internal bool IsRecoveringFromDesync => _match.IsRecoveringFromDesync;

    /// <summary>Gets whether the host has paused the active match.</summary>
    internal bool IsMatchPaused => _match.IsPaused;

    /// <summary>Gets the authoritative session simulation speed.</summary>
    internal SimulationSpeed MatchSpeed => _match.Speed;

    /// <summary>Changes a running match's speed only on its host.</summary>
    internal void SetMatchSpeed(SimulationSpeed speed)
    {
        if (IsHost && Phase == MultiplayerSessionPhase.Playing)
        {
            _match.SetSpeed(speed);
        }
    }


    /// <summary>Gets the human player who opened the synchronized options dialog.</summary>
    internal int? PausedByPlayerId => _match.PausedByPlayerId;

    /// <summary>Gets the eight participants displayed in stable lobby-slot order.</summary>
    internal IReadOnlyList<MultiplayerLobbyPlayer> LobbyPlayers => _lobby.Players;

    /// <summary>Gets the computer players an AI slot can be switched to.</summary>
    internal IReadOnlyList<PlayerAiOption> AvailableAiOptions => _lobby.AvailableAiOptions;

    /// <summary>Gets the rules displayed in the Match Options section.</summary>
    internal MultiplayerMatchOptions MatchOptions => _lobby.MatchOptions;

    /// <summary>
    /// Changes one match option when the local endpoint owns the lobby.
    /// </summary>
    /// <param name="option">The selected match option.</param>
    /// <param name="direction">One to select the next value or minus one for the previous value.</param>
    internal void ChangeMatchOption(MultiplayerMatchOption option, int direction)
    {
        if (!IsHost || !IsLobbyEditable)
        {
            return;
        }

        if (_lobby.ChangeMatchOption(option, direction))
        {
            BroadcastLobbyState();
        }
    }

    /// <summary>Gets the latest measured round-trip time to the remote endpoint.</summary>
    internal int RoundTripTime => _transport.RoundTripTime;

    /// <summary>Applies a map from the host catalog in a single lobby update.</summary>
    internal void SelectLobbyMap(string name)
    {
        if (!IsHost || !IsLobbyEditable || !_availableMapNames.Contains(name)) return;

        MatchOptions.MapSelection = name;
        BroadcastLobbyState();
    }

    /// <summary>Gets whether the host can start a match with at least two occupied slots.</summary>
    internal bool CanStartGame =>
        IsHost && !IsResumePending && _lobby.HasEnoughPlayers;

    /// <summary>
    /// Gets whether the lobby is still open for configuration.
    /// </summary>
    /// <remarks>
    /// A restored match sits in the lobby phase while it waits for its participants, but every
    /// value the lobby holds is already part of the running simulation. Editing one would
    /// desynchronise the match before it resumes its first tick.
    /// </remarks>
    private bool IsLobbyEditable =>
        Phase == MultiplayerSessionPhase.Lobby && !IsResumePending;

    /// <summary>
    /// Determines whether the local participant may edit one lobby field.
    /// </summary>
    /// <param name="slotId">The participant's one-based lobby slot.</param>
    /// <param name="field">The field to edit.</param>
    /// <returns><see langword="true"/> when the local endpoint owns the requested edit.</returns>
    internal bool CanEditLobbyField(int slotId, MultiplayerLobbyField field)
    {
        if (!IsLobbyEditable || !Enum.IsDefined(field))
        {
            return false;
        }

        return _lobby.CanEdit(IsHost, slotId, field);
    }

    /// <summary>Changes the selected implementation of one host-owned AI slot.</summary>
    /// <param name="slotId">The one-based lobby slot identifier.</param>
    /// <param name="selection">The factory and optional configuration to select.</param>
    internal void SetAiSelection(int slotId, PlayerAiSelection selection)
    {
        ArgumentNullException.ThrowIfNull(selection);
        if (!IsHost || !IsLobbyEditable ||
            !_lobby.CanEdit(IsHost, slotId, MultiplayerLobbyField.TeamId))
        {
            return;
        }

        _lobby.SetAiSelection(slotId, selection);
        BroadcastLobbyState();
    }

    /// <summary>
    /// Creates and configures one host or client network endpoint.
    /// </summary>
    /// <param name="role">The endpoint role.</param>
    /// <param name="localPlayerName">The local participant's validated display name.</param>
    /// <param name="availableMapNames">The loaded multiplayer map names in selection order.</param>
    /// <param name="availableMaps">The loaded multiplayer map identities in selection order.</param>
    /// <param name="logger">The logger for session lifecycle and network errors.</param>
    /// <param name="debugMode">Whether the host enables debug gameplay features.</param>
    /// <param name="flowFieldsEnabled">Whether the host enables group flow fields.</param>
    private MultiplayerSession(
        MultiplayerSessionRole role,
        string localPlayerName,
        IReadOnlyList<string>? availableMapNames,
        IReadOnlyList<MultiplayerMapIdentity>? availableMaps,
        ILogger<MultiplayerSession> logger,
        bool debugMode,
        bool flowFieldsEnabled)
    {
        ArgumentNullException.ThrowIfNull(logger);
        if (!LockstepNetworkProtocol.IsValidPlayerName(localPlayerName))
        {
            throw new ArgumentException("The player name is invalid.", nameof(localPlayerName));
        }

        Role = role;
        _logger = logger;
        _availableMapNames = availableMapNames?.ToArray() ?? [];
        _availableMaps = CreateMapManifest(_availableMapNames, availableMaps);
        _lobby = new MultiplayerLobby(
            IsHost,
            localPlayerName,
            _availableMapNames,
            PlayerAiCatalog.CreateOptions(),
            acceptsRemoteClient: !IsLocal);
        Phase = IsHost
            ? MultiplayerSessionPhase.Lobby
            : MultiplayerSessionPhase.Connecting;
        StatusText = IsHost
            ? "Waiting for a client"
            : "Connecting to host";
        _transport = new MultiplayerTransport(
            IsHost,
            ConnectionKey,
            () => Phase == MultiplayerSessionPhase.Lobby &&
                !ClientConnected &&
                !_lobby.IsHostObserving &&
                _lobby.FindNextEmptyClientSlot() is not null,
            IsHost ? localPlayerName : null);
        _transport.Connected += OnPeerConnected;
        _transport.Disconnected += OnPeerDisconnected;
        _transport.PacketReceived += OnNetworkReceive;
        _transport.NetworkError += OnNetworkError;
        _match = new LockstepMatchController(
            IsHost,
            SendToRemote,
            status => StatusText = status,
            debugMode ? DebugBuildingSpeedMultiplier : 1,
            debugMode,
            flowFieldsEnabled,
            logger);
    }

    /// <summary>
    /// Starts a two-player host on the specified UDP port.
    /// </summary>
    /// <param name="port">The local UDP port.</param>
    /// <param name="playerName">The local host player's display name.</param>
    /// <param name="availableMapNames">The loaded multiplayer map names in selection order.</param>
    /// <returns>The running host session.</returns>
    internal static MultiplayerSession StartHost(
        int port,
        string playerName,
        IReadOnlyList<string>? availableMapNames = null,
        IReadOnlyList<MultiplayerMapIdentity>? availableMaps = null)
    {
        return StartHost(
            port,
            playerName,
            availableMapNames,
            NullLogger<MultiplayerSession>.Instance,
            debugMode: false,
            flowFieldsEnabled: true,
            availableMaps);
    }

    /// <summary>
    /// Starts a two-player host on the specified UDP port and records its lifecycle.
    /// </summary>
    /// <param name="port">The local UDP port.</param>
    /// <param name="playerName">The local host player's display name.</param>
    /// <param name="availableMapNames">The loaded multiplayer map names in selection order.</param>
    /// <param name="logger">The logger for session lifecycle and network errors.</param>
    /// <param name="debugMode">Whether to enable accelerated building and debug unit deployment.</param>
    /// <param name="flowFieldsEnabled">Whether to enable group flow fields in the hosted match.</param>
    /// <param name="availableMaps">The loaded multiplayer map identities in selection order.</param>
    /// <returns>The running host session.</returns>
    internal static MultiplayerSession StartHost(
        int port,
        string playerName,
        IReadOnlyList<string>? availableMapNames,
        ILogger<MultiplayerSession> logger,
        bool debugMode = false,
        bool flowFieldsEnabled = true,
        IReadOnlyList<MultiplayerMapIdentity>? availableMaps = null)
    {
        ValidatePort(port);
        ArgumentNullException.ThrowIfNull(logger);
        var session = new MultiplayerSession(
            MultiplayerSessionRole.Host,
            playerName,
            availableMapNames,
            availableMaps,
            logger,
            debugMode,
            flowFieldsEnabled);
        if (!session._transport.StartHost(port))
        {
            session.Dispose();
            throw new InvalidOperationException($"Could not bind UDP port {port}.");
        }

        session.StatusText = GameText.Format("Hosting on UDP port {0}", port);
        logger.LogInformation("Started multiplayer host on UDP port {Port}", port);
        return session;
    }

    /// <summary>
    /// Starts a session that plays on this machine and opens no network endpoint.
    /// </summary>
    /// <param name="playerName">The local player's display name.</param>
    /// <param name="availableMapNames">The loaded map names in selection order.</param>
    /// <param name="logger">The logger for the session lifecycle, if any.</param>
    /// <param name="debugMode">Whether to enable accelerated building and debug unit deployment.</param>
    /// <param name="flowFieldsEnabled">Whether to enable group flow fields in the match.</param>
    /// <param name="availableMaps">The loaded map identities in selection order.</param>
    /// <returns>The session, waiting in its lobby.</returns>
    internal static MultiplayerSession StartLocal(
        string playerName,
        IReadOnlyList<string>? availableMapNames = null,
        ILogger<MultiplayerSession>? logger = null,
        bool debugMode = false,
        bool flowFieldsEnabled = true,
        IReadOnlyList<MultiplayerMapIdentity>? availableMaps = null)
    {
        ILogger<MultiplayerSession> sessionLogger = logger ?? NullLogger<MultiplayerSession>.Instance;
        var session = new MultiplayerSession(
            MultiplayerSessionRole.Local,
            playerName,
            availableMapNames,
            availableMaps,
            sessionLogger,
            debugMode,
            flowFieldsEnabled);
        session.StatusText = "Click a table cell or match option to change it";
        sessionLogger.LogInformation("Started local session without a network endpoint");
        return session;
    }

    /// <summary>
    /// Connects a client to a host name or IP address.
    /// </summary>
    /// <param name="host">The host name or IP address.</param>
    /// <param name="port">The remote UDP port.</param>
    /// <param name="playerName">The local client's display name.</param>
    /// <param name="availableMapNames">The loaded multiplayer map names in selection order.</param>
    /// <returns>The connecting client session.</returns>
    internal static MultiplayerSession StartClient(
        string host,
        int port,
        string playerName,
        IReadOnlyList<string>? availableMapNames = null,
        IReadOnlyList<MultiplayerMapIdentity>? availableMaps = null)
    {
        return StartClient(
            host,
            port,
            playerName,
            availableMapNames,
            NullLogger<MultiplayerSession>.Instance,
            availableMaps);
    }

    /// <summary>
    /// Connects a client to a host name or IP address and records its lifecycle.
    /// </summary>
    /// <param name="host">The host name or IP address.</param>
    /// <param name="port">The remote UDP port.</param>
    /// <param name="playerName">The local client's display name.</param>
    /// <param name="availableMapNames">The loaded multiplayer map names in selection order.</param>
    /// <param name="logger">The logger for session lifecycle and network errors.</param>
    /// <param name="availableMaps">The loaded multiplayer map identities in selection order.</param>
    /// <returns>The connecting client session.</returns>
    internal static MultiplayerSession StartClient(
        string host,
        int port,
        string playerName,
        IReadOnlyList<string>? availableMapNames,
        ILogger<MultiplayerSession> logger,
        IReadOnlyList<MultiplayerMapIdentity>? availableMaps = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(host);
        ValidatePort(port);
        ArgumentNullException.ThrowIfNull(logger);
        var session = new MultiplayerSession(
            MultiplayerSessionRole.Client,
            playerName,
            availableMapNames,
            availableMaps,
            logger,
            debugMode: false,
            flowFieldsEnabled: true);
        if (!session._transport.StartClient(host, port))
        {
            session.Dispose();
            throw new InvalidOperationException("Could not start the local UDP endpoint.");
        }

        session.StatusText = GameText.Format("Connecting to {0}:{1}", host, port);
        logger.LogInformation(
            "Started multiplayer client connection to {Host}:{Port}",
            host,
            port);
        return session;
    }

    /// <summary>
    /// Creates and validates the local compatibility manifest.
    /// </summary>
    private static IReadOnlyList<MultiplayerMapIdentity> CreateMapManifest(
        IReadOnlyList<string> mapNames,
        IReadOnlyList<MultiplayerMapIdentity>? maps)
    {
        if (maps is null)
        {
            return mapNames.Select(name => new MultiplayerMapIdentity(name, 0)).ToArray();
        }

        if (maps.Count != mapNames.Count || maps.Where((map, index) =>
                !string.Equals(map.Name, mapNames[index], StringComparison.OrdinalIgnoreCase)).Any())
        {
            throw new ArgumentException(
                "The multiplayer map identities do not match the available map names.",
                nameof(maps));
        }

        return maps.ToArray();
    }

    /// <summary>
    /// Polls network events and advances host-owned simulation ticks.
    /// </summary>
    /// <param name="elapsed">The elapsed frame time.</param>
    internal void Update(TimeSpan elapsed)
    {
        ThrowIfDisposed();
        _transport.PollEvents();

        if (!IsHost || Phase != MultiplayerSessionPhase.Playing || State is null)
        {
            return;
        }

        _match.Update(elapsed);
    }

    /// <summary>
    /// Applies the lobby configuration a previous session ended with.
    /// </summary>
    /// <param name="slots">The remembered configuration of all eight slots.</param>
    /// <param name="matchOptions">The remembered match rules.</param>
    /// <remarks>
    /// Only a fresh host lobby takes them. A client is given the host's lobby, and a restored
    /// save carries the lobby the match was started with, so overwriting either with what this
    /// machine last configured would replace state that belongs to the running match.
    /// </remarks>
    internal void RestoreLobbyDefaults(
        IReadOnlyList<MultiplayerLobbySlotDefaults> slots,
        MultiplayerMatchOptions matchOptions)
    {
        if (!IsHost || !IsLobbyEditable)
        {
            return;
        }

        _lobby.RestoreDefaults(slots, matchOptions);
    }

    /// <summary>
    /// Gives a lobby that has nobody to play against one computer player.
    /// </summary>
    /// <remarks>
    /// A local session has no other way to fill a slot, so it must not open on a Start Game
    /// button that does nothing. A remembered lobby with opponents stays as it was.
    /// </remarks>
    internal void EnsureLobbyOpponent()
    {
        if (IsHost && IsLobbyEditable)
        {
            _lobby.EnsureOpponent();
        }
    }

    /// <summary>
    /// Cycles the local participant through all playable factions.
    /// </summary>
    internal void CycleLocalFaction()
    {
        if (!IsLobbyEditable)
        {
            return;
        }

        _lobby.CycleLocalFaction(IsHost);
        PublishLocalLobbyChange();
    }

    /// <summary>
    /// Cycles the local participant through available player colors.
    /// </summary>
    internal void CycleLocalColor()
    {
        if (!IsLobbyEditable)
        {
            return;
        }

        _lobby.CycleLocalColor(IsHost);
        PublishLocalLobbyChange();
    }

    /// <summary>
    /// Toggles the local participant's ready state.
    /// </summary>
    internal void ToggleLocalReady()
    {
        if (!IsLobbyEditable)
        {
            return;
        }

        if (_lobby.ToggleLocalReady(IsHost))
        {
            PublishLocalLobbyChange();
        }
    }

    /// <summary>
    /// Swaps the two participant slots while retaining faction and color choices.
    /// </summary>
    internal void SwapSlots()
    {
        if (!IsHost || !IsLobbyEditable || !ClientConnected)
        {
            return;
        }

        if (_lobby.SwapHumanSlots())
        {
            BroadcastLobbyState();
        }
    }

    /// <summary>
    /// Requests a one-step value change for an editable lobby participant.
    /// </summary>
    /// <param name="slotId">The participant's one-based lobby slot.</param>
    /// <param name="field">The value to cycle.</param>
    /// <param name="direction">One to increment or minus one to decrement.</param>
    internal void CycleLobbyValue(int slotId, MultiplayerLobbyField field, int direction)
    {
        if (!IsLobbyEditable ||
            (uint)(slotId - 1) >= GameRules.MaximumPlayerCount ||
            !Enum.IsDefined(field) ||
            direction is not -1 and not 1)
        {
            return;
        }

        if (!CanEditLobbyField(slotId, field))
        {
            return;
        }

        if (IsHost)
        {
            _lobby.ChangePlayerValue(slotId, field, direction);
            BroadcastLobbyState();
        }
        else if (ClientConnected)
        {
            SendToRemote(LockstepNetworkProtocol.CreateLobbySlotUpdate(slotId, field, direction));
        }
    }

    /// <summary>
    /// Starts the deterministic match with at least two occupied slots.
    /// </summary>
    internal void StartGame()
    {
        if (!CanStartGame)
        {
            StatusText = IsHost
                ? "At least two lobby slots must be occupied"
                : "Only the host can start the match";
            return;
        }

        PlayerProductionState[] activePlayers = LobbyPlayers
            .Where(player => player.PlayerType != MultiplayerLobbyPlayerType.Empty)
            .Select(player => PlayerAiCatalog.CreateProductionState(
                player.SlotId,
                player.Faction,
                MatchOptions.Resources,
                MatchOptions.MaximumTechLevel,
                player.PlayerType == MultiplayerLobbyPlayerType.Ai ? player.AiSelection : null,
                MatchOptions.AiSkill))
            .ToArray();
        if (!TryLoadCombatBalance(out CombatBalance combatBalance))
        {
            return;
        }

        _match.StartHost(activePlayers, MatchOptions.FogOfWar, combatBalance);
        Phase = MultiplayerSessionPhase.Playing;
        StatusText = "Match running";
    }

    /// <summary>Gets or sets the host's optional combat balance file.</summary>
    /// <remarks>
    /// Only the host reads it. A client receives the host's values with the start snapshot and
    /// needs no file of its own.
    /// </remarks>
    internal string? CombatBalancePath
    {
        get; set;
    }

    /// <summary>
    /// Reads the host's combat balance file, when one exists.
    /// </summary>
    /// <param name="combatBalance">Receives the balance of the match.</param>
    /// <returns>False if the specified balance file cannot be used to start the match.</returns>
    private bool TryLoadCombatBalance(out CombatBalance combatBalance)
    {
        combatBalance = CombatBalance.Default;
        if (CombatBalancePath is not string path || !File.Exists(path))
        {
            return true;
        }

        try
        {
            combatBalance = CombatBalanceFile.Load(path);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or
            UnauthorizedAccessException)
        {
            _logger.LogError(exception, "Could not read the combat balance file {CombatBalancePath}", path);
            StatusText = $"{CombatBalanceFile.FileName}: {exception.Message}";
            return false;
        }

        if (!combatBalance.IsDefault)
        {
            _logger.LogInformation("Playing with the combat balance from {CombatBalancePath}", path);
        }

        return true;
    }

    /// <summary>
    /// Builds a save game from the running match.
    /// </summary>
    /// <param name="kind">What is creating the save.</param>
    /// <param name="label">The player-facing name of the save.</param>
    /// <returns>The save game, ready to be written.</returns>
    /// <remarks>
    /// Only a host can save. A client holds the same state, but resuming means owning the
    /// simulation, and the recovery snapshots an automatic save reuses exist on the host alone.
    /// An automatic save takes the newest of those, which is at most one second old and costs
    /// nothing to produce; a save the player asked for serializes the current moment.
    /// </remarks>
    internal GameSaveDocument CreateSave(GameSaveKind kind, string label)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        if (!IsHost || Phase != MultiplayerSessionPhase.Playing || State is null)
        {
            throw new InvalidOperationException("Only a running host match can be saved.");
        }

        var aiStates = _match.SaveAiStates();
        byte[] snapshot;
        int savedTick;
        if (kind == GameSaveKind.Autosave && aiStates.Count == 0 && _match.TryGetLatestSnapshot(out int tick, out byte[] recent))
        {
            snapshot = recent;
            savedTick = tick;
        }
        else
        {
            snapshot = _match.CreateSnapshot();
            savedTick = State.CurrentTick;
        }

        var header = new GameSaveHeader(
            DateTimeOffset.UtcNow,
            kind,
            label,
            MatchOptions.MapSelection,
            savedTick,
            LocalPlayerId,
            HostSlot,
            ClientSlot,
            LobbyPlayers.ToArray(),
            MatchOptions)
        {
            Speed = MatchSpeed
        };
        return new GameSaveDocument(header, snapshot) { AiStates = aiStates };
    }

    /// <summary>
    /// Restores the lobby and the running match of a save game on this host.
    /// </summary>
    /// <param name="document">The save game to resume.</param>
    /// <param name="level">The loaded level named by the save.</param>
    /// <remarks>
    /// The lobby is restored first so that participants, factions, colours, teams, and rules are
    /// the ones the match was started with, and the simulation is then restored on top of them.
    /// </remarks>
    internal void LoadSave(GameSaveDocument document, GameLevel level)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(level);
        if (!IsHost)
        {
            throw new InvalidOperationException("Only a host can resume a save game.");
        }

        GameSaveHeader header = document.Header;
        _lobby.RestoreSavedMatch(
            header.HostSlot,
            header.ClientSlot,
            header.Players.ToArray(),
            header.MatchOptions);
        _match.RestoreHostMatch(
            document.Snapshot.Span,
            level,
            header.Players,
            header.MatchOptions,
            header.LocalPlayerId,
            header.Speed,
            document.AiStates);
        IsGameplayLevelAttached = true;
        IsResumePending = true;
        _isResumingClientInLobby = false;

        // The match stays in the lobby phase while it waits. That is not only a display state:
        // simulation ticks only run in the playing phase, so the restored match is frozen at the
        // tick it was saved at until every participant is back.
        Phase = MultiplayerSessionPhase.Lobby;
        StatusText = IsWaitingForResumingClient
            ? GameText.Format("Waiting for {0} to rejoin", _lobby.ClientPlayer.PlayerName)
            : GameText.Format("Ready to continue \"{0}\"", header.Label);
    }

    /// <summary>Gets whether a restored match is waiting to be continued.</summary>
    internal bool IsResumePending
    {
        get; private set;
    }

    /// <summary>
    /// Gets whether the resumed match still expects a human participant to reconnect.
    /// </summary>
    /// <remarks>
    /// The save records which slots a person controlled. A match against computer players alone
    /// can continue at once; one with a second human cannot, because their units would otherwise
    /// be left standing while the simulation runs on.
    /// </remarks>
    internal bool IsWaitingForResumingClient =>
        IsResumePending &&
        _lobby.ClientPlayer.PlayerType == MultiplayerLobbyPlayerType.Human &&
        (!_lobby.ClientPlayer.IsConnected || !_isResumingClientInLobby);

    /// <summary>
    /// Records that the joining participant completed its lobby handshake.
    /// </summary>
    /// <remarks>
    /// A connected socket is not yet a participant. The client only accepts the match state
    /// once it has the canonical lobby, so continuing at the moment the peer appears would
    /// send the restored match into a client that is still validating the session.
    /// </remarks>
    internal void MarkResumingClientInLobby() => _isResumingClientInLobby = true;

    /// <summary>
    /// Forgets a joining participant that left before the match continued.
    /// </summary>
    internal void ForgetResumingClient() => _isResumingClientInLobby = false;

    /// <summary>Gets the name of the participant the resumed match is waiting for.</summary>
    internal string ResumingClientName => _lobby.ClientPlayer.PlayerName;

    /// <summary>
    /// Continues a restored match and publishes its state to a reconnected participant.
    /// </summary>
    internal void StartResumedMatch()
    {
        if (!IsHost || !IsResumePending || State is null)
        {
            throw new InvalidOperationException("No restored match is waiting to be continued.");
        }

        if (IsWaitingForResumingClient)
        {
            StatusText = GameText.Format("Waiting for {0} to rejoin", _lobby.ClientPlayer.PlayerName);
            return;
        }

        _match.PublishResumedMatch();
        IsResumePending = false;
        Phase = MultiplayerSessionPhase.Playing;
        StatusText = "Match running";
    }

    /// <summary>
    /// Selects the debug map, adds one computer-controlled participant, and starts the match.
    /// </summary>
    internal void StartDebugMatchWithAi()
    {
        if (!IsHost || !IsLobbyEditable)
        {
            throw new InvalidOperationException(
                "A debug match can only be started by a host in the lobby.");
        }

        string debugMapName = _availableMapNames.FirstOrDefault(
            mapName => string.Equals(
                mapName,
                DebugMultiplayerMapName,
                StringComparison.OrdinalIgnoreCase))
            ?? _availableMapNames.FirstOrDefault()
            ?? throw new InvalidOperationException("No multiplayer maps are loaded.");

        _lobby.ConfigureDebugMatch(debugMapName);
        StartGame();
    }

    /// <summary>
    /// Gets the command submission bound to the local player while a match is running.
    /// </summary>
    /// <value>The handle, or <see langword="null"/> outside a running match.</value>
    /// <remarks>
    /// Every command this application issues is issued by the local player, so the slot is
    /// bound once here instead of being handed to each call. A caller that gets nothing back
    /// has no running match to command, which is the same answer the individual methods used
    /// to give by quietly doing nothing. An observer is the second such case: the slot they
    /// watch belongs to a computer player, and taking it over from the outside would make the
    /// match they wanted to watch no longer one between computer players.
    /// </remarks>
    internal MatchCommands? Commands =>
        Phase == MultiplayerSessionPhase.Playing && !IsObserver
            ? new MatchCommands(_match.LocalCommands, LocalPlayerId)
            : null;

    /// <summary>
    /// Attaches the selected gameplay level to the deterministic production state.
    /// </summary>
    /// <param name="level">The level loaded identically by all peers.</param>
    internal void AttachGameplayLevel(GameLevel level)
    {
        _match.AttachGameplayLevel(level, LobbyPlayers, MatchOptions, LocalPlayerId);
        IsGameplayLevelAttached = true;
    }

    /// <summary>
    /// Gets whether the gameplay level of this match has already been attached.
    /// </summary>
    /// <remarks>
    /// A resumed save arrives with its level in place, because the save carries every entity and
    /// only needed the terrain added. Attaching again would reconfigure the match rules of a
    /// simulation that is already running and create a second starting force.
    /// </remarks>
    internal bool IsGameplayLevelAttached
    {
        get; private set;
    }

    /// <summary>
    /// Attaches the gameplay level unless this match already carries one.
    /// </summary>
    /// <param name="level">The level loaded identically by all peers.</param>
    /// <remarks>
    /// Both ways into a match go through here, so the difference between a fresh start and a
    /// resumed save is a named state rather than an assumption held by the calling screen.
    /// </remarks>
    internal void EnsureGameplayLevel(GameLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        if (IsGameplayLevelAttached)
        {
            return;
        }

        AttachGameplayLevel(level);
    }

    /// <summary>
    /// Enables LiteNetLib's debug latency and packet-loss simulation.
    /// </summary>
    /// <param name="roundTripLatency">The simulated round-trip latency in milliseconds.</param>
    /// <param name="packetLossPercent">The simulated packet loss percentage.</param>
    internal void EnableNetworkSimulation(int roundTripLatency, int packetLossPercent)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(roundTripLatency);
        if ((uint)packetLossPercent > 100u)
        {
            throw new ArgumentOutOfRangeException(nameof(packetLossPercent));
        }

        _transport.ConfigureSimulation(roundTripLatency, packetLossPercent);
    }

    /// <summary>
    /// Makes the next host tick fail so that rollback recovery can be exercised.
    /// </summary>
    internal void InjectTickFailureForTesting()
    {
        if (!IsHost || Phase != MultiplayerSessionPhase.Playing)
        {
            return;
        }

        _match.InjectTickFailure();
    }

    /// <summary>
    /// Corrupts the local client's resources so the next hash exchange exercises snapshot recovery.
    /// </summary>
    internal void InjectLocalDesyncForTesting()
    {
        if (IsHost || Phase != MultiplayerSessionPhase.Playing)
        {
            return;
        }

        _match.InjectLocalDesync(LocalPlayerId);
    }

    /// <summary>
    /// Requests that the host pauses or resumes the active match for the local human player.
    /// </summary>
    /// <param name="isPaused">Whether the synchronized options dialog should pause the match.</param>
    internal void RequestMatchPause(bool isPaused)
    {
        if (Phase == MultiplayerSessionPhase.Playing)
        {
            _match.RequestPause(LocalPlayerId, isPaused);
        }
    }

    /// <summary>
    /// Stops the UDP endpoint and releases its background resources.
    /// </summary>
    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        _logger.LogInformation(
            "Stopping multiplayer session with role {Role} in phase {Phase}",
            Role,
            Phase);
        _transport.Dispose();
    }

    /// <summary>
    /// Validates a UDP port number.
    /// </summary>
    private static void ValidatePort(int port)
    {
        if ((uint)(port - 1) >= ushort.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(port));
        }
    }

    /// <summary>
    /// Throws when an operation targets a disposed session.
    /// </summary>
    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
    }
}
