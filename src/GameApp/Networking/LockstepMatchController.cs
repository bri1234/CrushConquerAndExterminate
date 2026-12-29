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
using GameApp.Simulation;
using GameCoreLib.Combat;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Production;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GameApp.Networking;

/// <summary>
/// Coordinates deterministic ticks, command acceptance, and state recovery for one peer.
/// </summary>
internal sealed class LockstepMatchController
{
    private const int HashIntervalTicks = GameRules.TicksPerSecond;
    private const int MaximumTicksPerUpdate = 5;

    private readonly MatchStateRecovery _recovery;
    private readonly bool _isHost;
    private readonly Action<byte[]> _send;
    private readonly Action<string> _setStatus;
    private readonly ILogger _logger;
    private readonly int _buildingSpeedMultiplier;
    private readonly bool _debugMode;
    private readonly bool _flowFieldsEnabled;
    private readonly List<GameCommand> _pendingCommands = [];
    private AiDirector? _aiDirector;

    private readonly SimulationClock _clock = new();

    /// <summary>Gets the host-selected wall-clock pacing, independent of simulation state.</summary>
    internal SimulationSpeed Speed => _clock.Speed;
    private uint _lastRemoteCommandSequence;
    private bool _isTickFailureInjected;

    /// <summary>Gets the shared local command sequencer used by player-bound facades.</summary>
    internal LocalMatchCommands LocalCommands
    {
        get;
    }

    /// <summary>Gets the current deterministic game state.</summary>
    internal LockstepGameState? State => _recovery.State;

    /// <summary>Gets the local player's assigned map start position.</summary>
    internal StartPosition? LocalStartPosition
    {
        get; private set;
    }

    /// <summary>Gets the most recently calculated local state hash.</summary>
    internal ulong LastStateHash => _recovery.LastStateHash;

    /// <summary>Gets the number of snapshot recoveries initiated by this client.</summary>
    internal int DesyncRecoveryCount => _recovery.DesyncRecoveryCount;

    /// <summary>Gets whether this client is waiting for an authoritative snapshot.</summary>
    internal bool IsRecoveringFromDesync => _recovery.IsRecoveringFromDesync;

    /// <summary>Gets the number of simulation failures this host recovered by rolling back.</summary>
    internal int RollbackRecoveryCount => _recovery.RollbackRecoveryCount;

    /// <summary>Gets whether the authoritative host has paused simulation ticks.</summary>
    internal bool IsPaused
    {
        get; private set;
    }

    /// <summary>Gets the human player who initiated the current pause.</summary>
    internal int? PausedByPlayerId
    {
        get; private set;
    }

    /// <summary>
    /// Creates the match controller for one host or client endpoint.
    /// </summary>
    /// <param name="isHost">Whether this endpoint owns simulation ticks.</param>
    /// <param name="send">Sends one encoded protocol message.</param>
    /// <param name="setStatus">Updates the session's user-facing status.</param>
    /// <param name="buildingSpeedMultiplier">
    /// The host-selected building construction and upgrade speed propagated in snapshots.
    /// </param>
    /// <param name="debugMode">Whether deterministic debug gameplay commands are enabled.</param>
    /// <param name="flowFieldsEnabled">Whether eligible group moves use flow fields.</param>
    /// <param name="logger">
    /// The optional logger recoverable computer-player failures are written to. A match without
    /// one runs exactly as before and reports nothing, which is what a test wants and what a
    /// shipped build must not do.
    /// </param>
    internal LockstepMatchController(
        bool isHost,
        Action<byte[]> send,
        Action<string> setStatus,
        int buildingSpeedMultiplier = 1,
        bool debugMode = false,
        bool flowFieldsEnabled = true,
        ILogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(send);
        ArgumentNullException.ThrowIfNull(setStatus);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(buildingSpeedMultiplier);
        _recovery = new MatchStateRecovery(isHost, send, setStatus, DiscardPendingTick);
        LocalCommands = new LocalMatchCommands(() => State, SubmitCommand);
        _isHost = isHost;
        _send = send;
        _setStatus = setStatus;
        _logger = logger ?? NullLogger.Instance;
        _buildingSpeedMultiplier = buildingSpeedMultiplier;
        _debugMode = debugMode;
        _flowFieldsEnabled = flowFieldsEnabled;
    }

    /// <summary>
    /// Creates and publishes the host's initial deterministic state.
    /// </summary>
    /// <param name="players">The active lobby players with production state.</param>
    /// <param name="fogOfWarMode">The selected fog-of-war rule.</param>
    /// <param name="combatBalance">The match's armor and damage settings, or the defaults.</param>
    internal void StartHost(
        IEnumerable<PlayerProductionState> players,
        MultiplayerFogOfWarMode fogOfWarMode,
        CombatBalance? combatBalance = null)
    {
        ArgumentNullException.ThrowIfNull(players);
        if (!_isHost)
        {
            throw new InvalidOperationException("Only a host can create the initial match state.");
        }

        LockstepGameState state = LockstepGameState.CreateInitialState(
            players,
            Random.Shared.Next(),
            _buildingSpeedMultiplier,
            _debugMode,
            _flowFieldsEnabled,
            fogOfWarMode);
        state.ConfigureCombatBalance(combatBalance ?? CombatBalance.Default);
        _recovery.Initialize(state);
        ResetTransientState();
        _send(LockstepNetworkProtocol.CreateStartGame(State!));
    }

    /// <summary>
    /// Starts the client from the host's authoritative initial snapshot.
    /// </summary>
    /// <param name="reader">The start-game payload reader.</param>
    /// <param name="expectedPlayerIds">The occupied canonical lobby slots.</param>
    internal void StartClient(BinaryReader reader, IEnumerable<int> expectedPlayerIds)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(expectedPlayerIds);
        if (_isHost)
        {
            throw new InvalidOperationException("A host cannot consume an initial client snapshot.");
        }

        LockstepGameState state = LockstepNetworkProtocol.ReadSnapshot(reader);
        int[] expected = expectedPlayerIds.Order().ToArray();
        int[] actual = state.Production.Players.Keys.Order().ToArray();

        // The tick is deliberately not required to be zero. A host that resumed a save game
        // starts its match somewhere in the middle, and a joining client has to accept that
        // state exactly as it is.
        if (state.CurrentTick < 0 || !actual.SequenceEqual(expected))
        {
            throw new InvalidDataException("The initial game state is invalid.");
        }

        _recovery.Initialize(state);
        ResetTransientState();
        IsResumedMatch = state.CurrentTick > 0;
    }

    /// <summary>
    /// Advances host-owned simulation ticks for the elapsed frame time.
    /// </summary>
    /// <param name="elapsed">The elapsed frame time.</param>
    internal void Update(TimeSpan elapsed)
    {
        if (!_isHost || State is null || IsPaused || State.Match.IsComplete)
        {
            return;
        }

        int ticks = _clock.TakeTicks(elapsed, MaximumTicksPerUpdate);
        for (int index = 0; index < ticks && !State.Match.IsComplete; index++)
        {
            if (!TryAdvanceHostTick())
            {
                break;
            }
        }
    }

    /// <summary>
    /// Gets the newest recovery snapshot the host has taken, if any.
    /// </summary>
    /// <param name="tick">The tick the snapshot was taken after.</param>
    /// <param name="snapshot">The canonical snapshot bytes.</param>
    /// <returns>Whether a snapshot was available.</returns>
    /// <remarks>
    /// The autosave uses this instead of serializing again. The host already builds these bytes
    /// once a second for the state hash, so writing one of them to disk costs the file write
    /// alone. The newest is at most one second old, which is well inside what an autosave
    /// interval measured in minutes promises.
    /// </remarks>
    internal bool TryGetLatestSnapshot(out int tick, out byte[] snapshot) =>
        _recovery.TryGetLatestSnapshot(out tick, out snapshot);

    /// <summary>
    /// Serializes the current state for a save the player asked for.
    /// </summary>
    /// <returns>The canonical snapshot bytes.</returns>
    /// <remarks>
    /// A deliberate save serializes now rather than reusing the newest recovery snapshot, so
    /// that saving captures the moment the player chose. It costs a few milliseconds against a
    /// fifty millisecond tick budget.
    /// </remarks>
    internal byte[] CreateSnapshot() => _recovery.CreateSnapshot();

    /// <summary>
    /// Restores a host match from a save game and prepares it for its next tick.
    /// </summary>
    /// <param name="snapshot">The canonical snapshot bytes of the save.</param>
    /// <param name="level">The loaded level the match is played on.</param>
    /// <param name="lobbyPlayers">The participants the match was started with.</param>
    /// <param name="matchOptions">The rules the match was started with.</param>
    /// <param name="localPlayerId">The slot the resuming player controls.</param>
    /// <param name="speed">The session pacing saved with this match.</param>
    /// <remarks>
    /// The level supplies terrain only. Every entity, production order, resource, and statistic
    /// comes from the snapshot, so nothing here may create a starting force. Start positions are
    /// not stored in the save because the allocator derives them from the participants, the
    /// level, the mode, and the seed, all of which the save or the snapshot already carries.
    /// </remarks>
    internal void RestoreHostMatch(
        ReadOnlySpan<byte> snapshot,
        GameLevel level,
        IReadOnlyList<MultiplayerLobbyPlayer> lobbyPlayers,
        MultiplayerMatchOptions matchOptions,
        int localPlayerId,
        SimulationSpeed speed = SimulationSpeed.Normal,
        IReadOnlyDictionary<int, string>? aiStates = null)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(lobbyPlayers);
        ArgumentNullException.ThrowIfNull(matchOptions);
        if (!_isHost)
        {
            throw new InvalidOperationException("Only a host can resume a save game.");
        }

        _recovery.Initialize(GameStateSnapshotCodec.Deserialize(snapshot));
        ResetTransientState();
        _clock.Speed = speed;
        IsResumedMatch = true;
        AttachRestoredLevel(level, lobbyPlayers, matchOptions, localPlayerId, aiStates);

        // The restored state is deliberately not published yet. A human opponent recorded in
        // the save is not connected at this point, so the match waits in its resume lobby until
        // everyone who belongs to it is back.
    }

    /// <summary>
    /// Gets whether the current state came from a save game instead of a fresh start.
    /// </summary>
    /// <remarks>
    /// Both peers need this. The host sets it while restoring, and a client joining a resumed
    /// match learns it from the mid-match tick of its initial snapshot; without it, the client
    /// would run the fresh-start attachment over an already running simulation.
    /// </remarks>
    internal bool IsResumedMatch
    {
        get; private set;
    }

    /// <summary>
    /// Gives a restored state the terrain, the level players, and the participants it needs.
    /// </summary>
    /// <param name="level">The loaded level the match is played on.</param>
    /// <param name="lobbyPlayers">The participants the match was started with.</param>
    /// <param name="matchOptions">The rules the match was started with.</param>
    /// <param name="localPlayerId">The slot the local player controls.</param>
    /// <remarks>
    /// Applying this twice changes nothing: the terrain copy, the player list, and the start
    /// positions all produce the same result from the same inputs.
    /// </remarks>
    private void AttachRestoredLevel(
        GameLevel level,
        IReadOnlyList<MultiplayerLobbyPlayer> lobbyPlayers,
        MultiplayerMatchOptions matchOptions,
        int localPlayerId, IReadOnlyDictionary<int, string>? aiStates = null)
    {
        State!.AttachGameplayTerrain(level.Map);
        IReadOnlyDictionary<int, int> assignments = MultiplayerStartPositionAllocator.Assign(
            lobbyPlayers,
            level.StartPositions,
            matchOptions.StartPositions,
            State.RandomSeed);
        Dictionary<int, StartPosition> assignedPositions = assignments.ToDictionary(
            assignment => assignment.Key,
            assignment => level.StartPositions[assignment.Value - 1]);
        RestoreLevelPlayers(level, lobbyPlayers);
        LocalStartPosition = assignedPositions[localPlayerId];
        CreateAiDirector(lobbyPlayers, matchOptions, assignedPositions, aiStates);
    }

    /// <summary>
    /// Publishes the restored state so that a reconnected client joins the resumed match.
    /// </summary>
    internal void PublishResumedMatch()
    {
        if (!_isHost || State is null)
        {
            throw new InvalidOperationException("Only a host with a state can resume a match.");
        }

        _send(LockstepNetworkProtocol.CreateStartGame(State));
        _send(LockstepNetworkProtocol.CreateMatchSpeedState(Speed));
    }

    /// <summary>
    /// Rebuilds the level's player list so that the renderer finds every owner again.
    /// </summary>
    /// <param name="level">The level the resumed match is played on.</param>
    /// <param name="lobbyPlayers">The participants the match was started with.</param>
    /// <remarks>
    /// The colour index lives on the level's players, and the entity renderer picks the sprite
    /// palette from it. A resumed match whose level has no players draws nothing.
    /// </remarks>
    private void RestoreLevelPlayers(
        GameLevel level,
        IReadOnlyList<MultiplayerLobbyPlayer> lobbyPlayers)
    {
        foreach (PlayerProductionState productionPlayer in
                 State!.Production.Players.Values.OrderBy(player => player.PlayerId))
        {
            if (level.Players.Any(player => player.Id == productionPlayer.PlayerId))
            {
                continue;
            }

            MultiplayerLobbyPlayer lobbyPlayer = lobbyPlayers.Single(
                player => player.SlotId == productionPlayer.PlayerId);
            level.AddPlayer(new GamePlayer(
                productionPlayer.PlayerId,
                productionPlayer.Faction,
                lobbyPlayer.ColorIndex,
                productionPlayer.Resources,
                productionPlayer.MaximumTechnologyLevel));
        }
    }

    /// <summary>
    /// Attaches the selected gameplay level and assigns canonical player starts.
    /// </summary>
    internal void AttachGameplayLevel(
        GameLevel level,
        IReadOnlyList<MultiplayerLobbyPlayer> lobbyPlayers,
        MultiplayerMatchOptions matchOptions,
        int localPlayerId)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(lobbyPlayers);
        ArgumentNullException.ThrowIfNull(matchOptions);
        if (State is null)
        {
            throw new InvalidOperationException("A gameplay level requires an active game state.");
        }

        if (IsResumedMatch)
        {
            // A state that came from a save carries every entity and its match rules already.
            // Running the fresh-start path over it would reconfigure a simulation in progress
            // and place a second starting force beside the army the save holds.
            AttachRestoredLevel(level, lobbyPlayers, matchOptions, localPlayerId);
            return;
        }

        foreach (PlayerProductionState productionPlayer in
                 State.Production.Players.Values.OrderBy(player => player.PlayerId))
        {
            GamePlayer? levelPlayer = level.Players.FirstOrDefault(
                player => player.Id == productionPlayer.PlayerId);
            if (levelPlayer is not null)
            {
                if (levelPlayer.Faction != productionPlayer.Faction)
                {
                    throw new InvalidOperationException(
                        $"Level player {levelPlayer.Id} uses faction {levelPlayer.Faction}, " +
                        $"but the lobby selected {productionPlayer.Faction}.");
                }

                continue;
            }

            MultiplayerLobbyPlayer lobbyPlayer = lobbyPlayers.Single(
                player => player.SlotId == productionPlayer.PlayerId);
            level.AddPlayer(new GamePlayer(
                productionPlayer.PlayerId,
                productionPlayer.Faction,
                lobbyPlayer.ColorIndex,
                productionPlayer.Resources,
                productionPlayer.MaximumTechnologyLevel));
        }

        IReadOnlyDictionary<int, int> assignments = MultiplayerStartPositionAllocator.Assign(
            lobbyPlayers,
            level.StartPositions,
            matchOptions.StartPositions,
            State.RandomSeed);
        Dictionary<int, StartPosition> assignedPositions = assignments.ToDictionary(
            assignment => assignment.Key,
            assignment => level.StartPositions[assignment.Value - 1]);
        Dictionary<int, int> teamIds = lobbyPlayers
            .Where(player => State.Production.Players.ContainsKey(player.SlotId))
            .ToDictionary(player => player.SlotId, player => player.TeamId);
        State.ConfigureMatch(teamIds, matchOptions.VictoryMode);
        State.AttachGameplayMap(level.Map, assignedPositions, matchOptions.OilDeposits);
        LocalStartPosition = assignedPositions[localPlayerId];
        CreateAiDirector(lobbyPlayers, matchOptions, assignedPositions);
    }

    /// <summary>
    /// Queues a client command for the host's next tick, dropping what the state refuses.
    /// </summary>
    /// <param name="reader">The client-command payload reader.</param>
    /// <param name="clientPlayerId">The authenticated remote human player slot.</param>
    /// <remarks>
    /// Only the two conditions a correct peer can never produce end the session: a command in
    /// another player's name, and a sequence number that does not move forward. Whether the
    /// command still fits the simulation is a different question and not the client's fault.
    /// The client chose it against the state of one round trip ago, so a target that died in
    /// the meantime is ordinary timing, not a protocol violation - and disconnecting somebody
    /// for it costs them the match over a click that was correct when they made it.
    /// </remarks>
    internal void ProcessClientCommand(BinaryReader reader, int clientPlayerId)
    {
        RequireState(hostRequired: true, "A client command is not valid for this peer.");
        GameCommand command = LockstepNetworkProtocol.ReadCommand(reader);
        if (command.PlayerId != clientPlayerId ||
            command.Sequence <= _lastRemoteCommandSequence)
        {
            throw new InvalidDataException("The client command is invalid or out of sequence.");
        }

        _lastRemoteCommandSequence = command.Sequence;
        TryQueueCommand(command);
    }

    /// <summary>
    /// Applies one host-sequenced tick on a client.
    /// </summary>
    internal void ProcessTickBatch(BinaryReader reader)
    {
        RequireState(hostRequired: false, "A tick batch is not valid for this peer.");
        int tick = reader.ReadInt32();
        int count = reader.ReadInt32();
        if ((uint)count > GameRules.MaximumCommandsPerTick)
        {
            throw new InvalidDataException("The tick contains too many commands.");
        }

        var commands = new GameCommand[count];
        for (int index = 0; index < commands.Length; index++)
        {
            commands[index] = LockstepNetworkProtocol.ReadCommand(reader);

            // While a snapshot is pending the local state is not the one the host validated
            // these commands against, so judging them here would reject correct input.
            if (!IsRecoveringFromDesync && !State!.IsCommandValid(commands[index]))
            {
                throw new InvalidDataException("The tick contains an invalid command.");
            }
        }

        if (IsRecoveringFromDesync)
        {
            // The batch is read to completion and dropped. Applying it would build on a state
            // the host is about to replace anyway.
            return;
        }

        try
        {
            State!.ApplyTick(tick, commands);
        }
        catch (Exception exception) when (RuntimeFailurePolicy.IsRecoverable(exception))
        {
            _recovery.RequestRecoverySnapshot(tick, exception);
            return;
        }

        if (tick % HashIntervalTicks == 0)
        {
            _recovery.PublishStateHash();
        }
    }

    /// <summary>
    /// Compares a remote state hash with the corresponding local hash.
    /// </summary>
    /// <param name="reader">The state-hash payload reader.</param>
    internal void ProcessStateHash(BinaryReader reader) => _recovery.ProcessStateHash(reader);

    /// <summary>
    /// Responds to a desynchronized client with the host's current state.
    /// </summary>
    internal void ProcessSnapshotRequest(BinaryReader reader)
    {
        RequireState(hostRequired: true, "A snapshot request is not valid for this peer.");
        _recovery.ProcessSnapshotRequest(reader);
    }

    /// <summary>
    /// Replaces a desynchronized client's local state with the host snapshot.
    /// </summary>
    internal void ProcessStateSnapshot(BinaryReader reader)
    {
        RequireState(hostRequired: false, "A recovery snapshot is not valid for this peer.");
        _recovery.ProcessStateSnapshot(reader);
    }

    /// <summary>
    /// Makes the next host tick fail so that rollback recovery can be exercised.
    /// </summary>
    internal void InjectTickFailure()
    {
        if (!_isHost)
        {
            return;
        }

        _isTickFailureInjected = true;
    }

    /// <summary>
    /// Corrupts the local client's resources so the next hash exchange tests recovery.
    /// </summary>
    /// <param name="localPlayerId">The local human player's slot identifier.</param>
    internal void InjectLocalDesync(int localPlayerId)
    {
        if (_isHost || State is null)
        {
            return;
        }

        State.Production.Players[localPlayerId].AddResources(1);
        _setStatus("Local test desync injected; waiting for hash check");
    }

    /// <summary>
    /// Requests a host-authoritative pause-state change for the local human player.
    /// </summary>
    /// <param name="localPlayerId">The local human player's slot identifier.</param>
    /// <param name="isPaused">Whether the match should be paused.</param>
    internal void RequestPause(int localPlayerId, bool isPaused)
    {
        if (State is null)
        {
            return;
        }

        if (_isHost)
        {
            ApplyHostPauseRequest(localPlayerId, isPaused);
        }
        else
        {
            _send(LockstepNetworkProtocol.CreateMatchPauseRequest(isPaused));
        }
    }

    /// <summary>
    /// Processes a remote human player's pause-state request on the host.
    /// </summary>
    /// <param name="reader">The request payload reader.</param>
    /// <param name="clientPlayerId">The authenticated remote human player slot.</param>
    internal void ProcessPauseRequest(BinaryReader reader, int clientPlayerId)
    {
        RequireState(hostRequired: true, "A match pause request is not valid for this peer.");
        ApplyHostPauseRequest(clientPlayerId, reader.ReadBoolean());
    }

    /// <summary>
    /// Applies the host's canonical pause state on a client.
    /// </summary>
    /// <param name="reader">The pause-state payload reader.</param>
    internal void ProcessPauseState(BinaryReader reader)
    {
        RequireState(hostRequired: false, "A match pause state is not valid for this peer.");
        (IsPaused, PausedByPlayerId) = LockstepNetworkProtocol.ReadMatchPauseState(reader);
    }

    /// <summary>
    /// Submits a command through the role-appropriate path.
    /// </summary>
    private void SubmitCommand(GameCommand command)
    {
        if (State?.Match.IsComplete != false)
        {
            return;
        }

        if (_isHost)
        {
            TryQueueCommand(command);
        }
        else
        {
            _send(LockstepNetworkProtocol.CreateClientCommand(command));
        }
    }

    /// <summary>
    /// Advances the host simulation and publishes its canonical tick batch.
    /// </summary>
    private void AdvanceHostTick()
    {
        if (State is null)
        {
            return;
        }

        if (_isTickFailureInjected)
        {
            _isTickFailureInjected = false;
            throw new InvalidOperationException("Injected simulation failure for testing.");
        }

        int tick = checked(State.CurrentTick + 1);
        _aiDirector?.Advance(State, tick, TryQueueCommand);
        GameCommand[] commands = _pendingCommands
            .OrderBy(command => command.PlayerId)
            .ThenBy(command => command.Sequence)
            .ToArray();
        _pendingCommands.Clear();
        State.ApplyTick(tick, commands);
        _send(LockstepNetworkProtocol.CreateTickBatch(tick, commands));

        if (tick % HashIntervalTicks == 0)
        {
            _recovery.PublishStateHash();
        }
    }

    /// <summary>
    /// Advances one host tick and rolls the match back when the simulation fails.
    /// </summary>
    /// <returns>Whether the tick completed; a rollback stops processing the current frame.</returns>
    private bool TryAdvanceHostTick()
    {
        try
        {
            AdvanceHostTick();
            _recovery.RecordSuccessfulTick();
            return true;
        }
        catch (Exception exception) when (RuntimeFailurePolicy.IsRecoverable(exception))
        {
            _recovery.RollBackAfterTickFailure(exception);
            return false;
        }
    }

    /// <summary>
    /// Adds one command to the next host tick, dropping what the current state does not allow.
    /// </summary>
    /// <param name="command">The command to queue.</param>
    /// <returns>Whether the command was accepted for the next tick.</returns>
    /// <remarks>
    /// Validity belongs to a moment, not to a caller. A click is resolved against the frame it
    /// happened in, a client command arrives one round trip after the state it was chosen
    /// against, a computer player misjudges situations by design, and some orders are refused
    /// for a unit that is busy - stopping a tanker that is docking, for example. Escalating any
    /// of those would end a match over input that was reasonable when it was given. The tick
    /// already works this way: <see cref="LockstepGameState.ApplyTick"/> applies the commands it
    /// can and passes over the rest, so a command dropped here is one the tick would have
    /// dropped anyway, and every peer still computes the same state.
    /// </remarks>
    private bool TryQueueCommand(GameCommand command)
    {
        if (State is null || State.Match.IsComplete || !State.IsCommandValid(command))
        {
            return false;
        }

        if (_pendingCommands.Count >= GameRules.MaximumCommandsPerTick)
        {
            _setStatus("The next simulation tick already contains too many commands");
            return false;
        }

        _pendingCommands.Add(command);
        return true;
    }

    /// <summary>
    /// Applies one valid pause request and publishes the resulting canonical state.
    /// </summary>
    /// <param name="playerId">The requesting human player's slot.</param>
    /// <param name="isPaused">Whether the player requests a pause.</param>
    private void ApplyHostPauseRequest(int playerId, bool isPaused)
    {
        if (isPaused)
        {
            if (IsPaused)
            {
                return;
            }

            IsPaused = true;
            PausedByPlayerId = playerId;
        }
        else
        {
            if (!IsPaused || PausedByPlayerId != playerId)
            {
                return;
            }

            IsPaused = false;
            PausedByPlayerId = null;
        }

        _send(LockstepNetworkProtocol.CreateMatchPauseState(IsPaused, PausedByPlayerId));
    }

    /// <summary>Changes pacing on the authoritative host, including while paused, and informs clients.</summary>
    internal void SetSpeed(SimulationSpeed speed)
    {
        RequireState(hostRequired: true, "Only a running host can change match speed.");
        _clock.Speed = speed;
        _send(LockstepNetworkProtocol.CreateMatchSpeedState(speed));
    }

    /// <summary>Applies validated host pacing for display without independently scheduling client ticks.</summary>
    internal void ProcessSpeedState(BinaryReader reader)
    {
        RequireState(hostRequired: false, "Only a running client can receive match speed.");
        _clock.Speed = LockstepNetworkProtocol.ReadMatchSpeedState(reader);
    }

    /// <summary>Discards commands and elapsed time that belong to a state replaced during recovery.</summary>
    private void DiscardPendingTick()
    {
        _pendingCommands.Clear();
        _clock.ResetElapsed();
    }

    /// <summary>
    /// Clears per-match sequencing, tick work, and participant state after recovery was initialized.
    /// </summary>
    private void ResetTransientState()
    {
        LocalStartPosition = null;
        _aiDirector = null;
        _pendingCommands.Clear();
        IsResumedMatch = false;
        _clock.ResetElapsed();
        _clock.Speed = SimulationSpeed.Normal;
        LocalCommands.Reset();
        _lastRemoteCommandSequence = 0;
        IsPaused = false;
        PausedByPlayerId = null;
    }

    /// <summary>
    /// Requires an active state on the requested peer role.
    /// </summary>
    private void RequireState(bool hostRequired, string message)
    {
        if (_isHost != hostRequired || State is null)
        {
            throw new InvalidDataException(message);
        }
    }

    /// <summary>Captures AI commitments alongside a fresh simulation snapshot.</summary>
    internal IReadOnlyDictionary<int, string> SaveAiStates() =>
        _aiDirector?.SavePlayerStates() ?? new Dictionary<int, string>();

    /// <summary>
    /// Creates the computer players of every AI-controlled lobby slot on the host and lets them
    /// prepare the match before the first tick.
    /// </summary>
    /// <param name="lobbyPlayers">The complete lobby slot list.</param>
    /// <param name="matchOptions">The host-selected match options carrying the AI skill.</param>
    /// <param name="assignedPositions">The start position assigned to every active player.</param>
    private void CreateAiDirector(
        IReadOnlyList<MultiplayerLobbyPlayer> lobbyPlayers,
        MultiplayerMatchOptions matchOptions,
        IReadOnlyDictionary<int, StartPosition> assignedPositions,
        IReadOnlyDictionary<int, string>? aiStates = null)
    {
        _aiDirector = null;
        if (!_isHost || State is null)
        {
            return;
        }

        IPlayerAi[] computerPlayers = lobbyPlayers
            .Where(player =>
                player.PlayerType == MultiplayerLobbyPlayerType.Ai &&
                State.Production.Players.ContainsKey(player.SlotId))
            .Select(player => CreateAiPlayer(player, matchOptions, assignedPositions))
            .ToArray();
        if (computerPlayers.Length == 0 && aiStates?.Count > 0)
            throw new InvalidDataException("Saved AI state has no computer players.");
        if (computerPlayers.Length != 0)
        {
            _aiDirector = new AiDirector(computerPlayers, ReportAiFailure);
            if (aiStates is not null) _aiDirector.RestorePlayerStates(aiStates);
            _aiDirector.Prepare(State);
        }
    }

    /// <summary>
    /// Writes one contained computer-player failure to the log.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Without an observer the director's containment is complete and silent: a computer player
    /// that throws on every decision is disabled after three of them and stands still for the
    /// rest of the match, and nothing anywhere says which slot it was or why. That is the one
    /// failure mode a shipped build cannot afford to keep to itself, because the symptom a player
    /// reports â€” "the computer opponent stopped doing anything" â€” is indistinguishable from a bot
    /// that legitimately has nothing to do.
    /// </para>
    /// <para>
    /// The observer only records. Reacting to a failing player is the director's decision and it
    /// has already made it by the time this runs; an observer that threw would be contained by
    /// the same policy, which is why this stays as simple as it looks.
    /// </para>
    /// </remarks>
    /// <param name="failure">The failure the director contained.</param>
    private void ReportAiFailure(PlayerAiFailure failure)
    {
        if (failure.IsDisabled)
        {
            _logger.LogError(
                failure.Exception,
                "Computer player {PlayerId} was disabled after {FailureCount} failed decisions, "
                    + "the last at tick {Tick}.",
                failure.PlayerId,
                failure.ConsecutiveFailureCount,
                failure.Tick);
            return;
        }

        _logger.LogWarning(
            failure.Exception,
            "Computer player {PlayerId} failed to decide at tick {Tick} "
                + "({FailureCount} decisions in a row).",
            failure.PlayerId,
            failure.Tick,
            failure.ConsecutiveFailureCount);
    }

    /// <summary>Creates the explicitly selected implementation for one AI lobby slot.</summary>
    private IPlayerAi CreateAiPlayer(
        MultiplayerLobbyPlayer player,
        MultiplayerMatchOptions matchOptions,
        IReadOnlyDictionary<int, StartPosition> assignedPositions)
    {
        PlayerAiSelection selection = player.AiSelection
            ?? throw new InvalidDataException(
                $"AI slot {player.SlotId} has no computer-player selection.");
        var setup = new AiPlayerSetup(
            player.SlotId,
            State!.Production.Players[player.SlotId].Faction,
            matchOptions.AiSkill,
            assignedPositions[player.SlotId],
            AiSeed.Create(State.RandomSeed, player.SlotId),
            assignedPositions);
        if (IsResumedMatch)
        {
            IPlayerAi resumedPlayer = SavedPlayerAiResolver.Create(
                selection,
                setup,
                out PlayerAiSelection resolvedSelection);
            player.AiSelection = resolvedSelection;
            return resumedPlayer;
        }

        if (!PlayerAiCatalog.TryGet(selection.FactoryId, out _))
        {
            throw new InvalidOperationException(
                $"Cannot start AI slot {player.SlotId}: computer-player factory " +
                $"'{selection.FactoryId}' is not registered.");
        }

        try
        {
            return PlayerAiCatalog.Create(selection, setup);
        }
        catch (ArgumentException exception)
        {
            // A stored configuration the selected factory does not know must name the slot it
            // came from, rather than leaving a bare factory message for the player to interpret.
            throw new InvalidOperationException(
                $"Cannot start AI slot {player.SlotId}: computer-player factory " +
                $"'{selection.FactoryId}' rejected configuration " +
                $"'{selection.ConfigurationId ?? "<default>"}'.",
                exception);
        }
    }
}
