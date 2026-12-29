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
using GameCoreLib.Multiplayer;

namespace GameApp.Networking;

/// <summary>Owns match snapshots, state hashes, and authoritative recovery for one peer.</summary>
internal sealed class MatchStateRecovery
{
    /// <summary>The number of recent host snapshots kept for rollback recovery.</summary>
    private const int RecoverySnapshotCount = 3;

    /// <summary>
    /// The number of rollbacks without a completed tick in between after which the host stops
    /// trying. A failure that survives a rollback repeats deterministically, and replaying it
    /// forever would freeze the match instead of reporting it.
    /// </summary>
    private const int MaximumConsecutiveRollbacks = 3;

    private readonly bool _isHost;
    private readonly Action<byte[]> _send;
    private readonly Action<string> _setStatus;
    private readonly Action _discardPendingTick;
    private readonly Dictionary<int, ulong> _hostHashes = [];
    private readonly Queue<(int Tick, byte[] Snapshot)> _recoverySnapshots = new();
    private int _consecutiveRollbacks;

    /// <summary>Gets the current authoritative or locally simulated match state.</summary>
    internal LockstepGameState? State
    {
        get; private set;
    }

    /// <summary>Gets the most recently calculated local state hash.</summary>
    internal ulong LastStateHash
    {
        get; private set;
    }

    /// <summary>Gets the number of snapshot requests caused by desynchronization or simulation failure.</summary>
    internal int DesyncRecoveryCount
    {
        get; private set;
    }

    /// <summary>Gets whether this client is waiting for an authoritative snapshot.</summary>
    internal bool IsRecoveringFromDesync
    {
        get; private set;
    }

    /// <summary>Gets the number of host ticks recovered by rolling back.</summary>
    internal int RollbackRecoveryCount
    {
        get; private set;
    }

    /// <summary>Connects recovery to peer messages, status reporting, and discarded tick work.</summary>
    internal MatchStateRecovery(bool isHost, Action<byte[]> send, Action<string> setStatus, Action discardPendingTick)
    {
        _isHost = isHost;
        _send = send;
        _setStatus = setStatus;
        _discardPendingTick = discardPendingTick;
    }

    /// <summary>Installs an initial or saved state and clears the preceding match's recovery history.</summary>
    internal void Initialize(LockstepGameState state)
    {
        State = state;
        _hostHashes.Clear();
        _recoverySnapshots.Clear();
        _consecutiveRollbacks = 0;
        RollbackRecoveryCount = 0;
        LastStateHash = 0;
        DesyncRecoveryCount = 0;
        IsRecoveringFromDesync = false;
    }

    /// <summary>Resets the repeated-failure limit after a completed host tick.</summary>
    internal void RecordSuccessfulTick() => _consecutiveRollbacks = 0;

    /// <summary>Hashes a completed tick, retaining the host's serialized state for rollback and autosave.</summary>
    internal void PublishStateHash()
    {
        int tick = State!.CurrentTick;
        if (_isHost)
        {
            // Serialize once for both the hash exchange and the recovery buffer.
            byte[] snapshot = GameStateSnapshotCodec.Serialize(State);
            LastStateHash = GameStateHasher.ComputeFromSnapshot(snapshot);
            StoreRecoverySnapshot(tick, snapshot);
            _hostHashes[tick] = LastStateHash;
            foreach (int oldTick in _hostHashes.Keys.Where(value => value < tick - 100).ToArray())
            {
                _hostHashes.Remove(oldTick);
            }
        }
        else
        {
            LastStateHash = GameStateHasher.Compute(State);
        }

        _send(LockstepNetworkProtocol.CreateStateHash(tick, LastStateHash));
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
    internal bool TryGetLatestSnapshot(out int tick, out byte[] snapshot)
    {
        if (_recoverySnapshots.Count == 0)
        {
            tick = 0;
            snapshot = [];
            return false;
        }

        (tick, snapshot) = _recoverySnapshots.Last();
        return true;
    }

    /// <summary>
    /// Serializes the current state for a save the player asked for.
    /// </summary>
    /// <returns>The canonical snapshot bytes.</returns>
    /// <remarks>
    /// A deliberate save serializes now rather than reusing the newest recovery snapshot, so
    /// that saving captures the moment the player chose. It costs a few milliseconds against a
    /// fifty millisecond tick budget.
    /// </remarks>
    internal byte[] CreateSnapshot() => GameStateSnapshotCodec.Serialize(
        State ?? throw new InvalidOperationException("A save game requires an active match state."));

    /// <summary>
    /// Asks the host for an authoritative state after the local simulation failed.
    /// </summary>
    /// <param name="tick">The tick that could not be applied.</param>
    /// <param name="exception">The failure that interrupted the tick.</param>
    /// <remarks>
    /// A client cannot roll itself back, because it keeps no snapshots of its own, but it can
    /// ask the one peer that does. Until the answer arrives the client stops applying ticks.
    /// This is the same machinery a hash mismatch uses; only the trigger differs.
    /// </remarks>
    internal void RequestRecoverySnapshot(int tick, Exception exception)
    {
        IsRecoveringFromDesync = true;
        DesyncRecoveryCount++;
        _setStatus(
            $"Simulation error at tick {tick} ({RuntimeFailurePolicy.Describe(exception)}); " +
            "requesting host snapshot");
        _send(LockstepNetworkProtocol.CreateSnapshotRequest(tick, LastStateHash));
    }

    /// <summary>
    /// Compares a remote state hash with the corresponding local hash.
    /// </summary>
    /// <param name="reader">The state-hash payload reader.</param>
    internal void ProcessStateHash(BinaryReader reader)
    {
        if (State is null)
        {
            throw new InvalidDataException("A state hash requires an active match.");
        }

        int tick = reader.ReadInt32();
        ulong remoteHash = reader.ReadUInt64();
        if (_isHost)
        {
            if (_hostHashes.TryGetValue(tick, out ulong hostHash) && hostHash != remoteHash)
            {
                _setStatus($"Client hash differs at tick {tick}; awaiting snapshot request");
            }

            return;
        }

        if (IsRecoveringFromDesync)
        {
            // A client waiting for its snapshot stops applying ticks, so its counter stands
            // still while the host keeps advancing and keeps announcing hashes. Those hashes
            // describe a tick this client has deliberately not reached, and answering them
            // with a protocol error would end the match in the very window that exists to
            // save it. Tick batches are dropped here for the same reason; this is that window
            // seen from the other message.
            return;
        }

        if (tick != State.CurrentTick)
        {
            throw new InvalidDataException("The host hash does not match the current client tick.");
        }

        ulong localHash = GameStateHasher.Compute(State);
        LastStateHash = localHash;
        if (localHash == remoteHash)
        {
            _setStatus($"Hash verified at tick {tick}");
            return;
        }

        IsRecoveringFromDesync = true;
        DesyncRecoveryCount++;
        _setStatus($"Desync at tick {tick}; requesting host snapshot");
        _send(LockstepNetworkProtocol.CreateSnapshotRequest(tick, localHash));
    }

    /// <summary>
    /// Responds to a desynchronized client with the host's current state.
    /// </summary>
    internal void ProcessSnapshotRequest(BinaryReader reader)
    {
        int detectedTick = reader.ReadInt32();
        _ = reader.ReadUInt64();
        _send(LockstepNetworkProtocol.CreateStateSnapshot(State!));
        _setStatus($"Sent recovery snapshot for desync detected at tick {detectedTick}");
    }

    /// <summary>
    /// Replaces a desynchronized client's local state with the host snapshot.
    /// </summary>
    internal void ProcessStateSnapshot(BinaryReader reader)
    {

        // An unrequested snapshot is accepted as well. The host sends one after it rolled its
        // own simulation back, and that snapshot is deliberately older than the client state:
        // the ticks the client still holds no longer exist. The host is authoritative, so the
        // client follows it backwards rather than refusing and leaving the match.
        int previousTick = State!.CurrentTick;
        bool wasRequested = IsRecoveringFromDesync;
        AdoptState(LockstepNetworkProtocol.ReadSnapshot(reader));
        LastStateHash = GameStateHasher.Compute(State!);
        IsRecoveringFromDesync = false;
        _discardPendingTick();
        _setStatus(wasRequested
            ? $"Recovered from host snapshot at tick {State!.CurrentTick}"
            : $"Followed the host back from tick {previousTick} to tick {State!.CurrentTick}");
    }

    /// <summary>
    /// Restores the most recent intact host state after a failed tick and republishes it.
    /// </summary>
    /// <param name="exception">The failure that interrupted the tick.</param>
    /// <remarks>
    /// A tick applies eight systems in sequence and only then advances its counter, so a failure
    /// in the middle leaves entities half advanced and the tick unfinished. Continuing from that
    /// state is not safe, but the last completed second is, and the host owns an intact copy of
    /// it. Restoring that copy costs the player the current second instead of the match. The
    /// same snapshot goes to every client, because the host has just rewritten history and the
    /// clients hold ticks that no longer exist.
    /// </remarks>
    internal void RollBackAfterTickFailure(Exception exception)
    {
        if (_recoverySnapshots.Count == 0 ||
            ++_consecutiveRollbacks > MaximumConsecutiveRollbacks)
        {
            throw new MatchSimulationException(
                "The simulation failed and could not be restored from a recent state.",
                exception);
        }

        (int tick, byte[] snapshot) = _recoverySnapshots.Last();
        try
        {
            AdoptState(GameStateSnapshotCodec.Deserialize(snapshot));
        }
        catch (Exception restoreException) when (
            RuntimeFailurePolicy.IsRecoverable(restoreException))
        {
            // A snapshot that cannot be restored is worthless, and the next one is older and
            // built by the same code. Reporting the original failure is more useful than
            // reporting the one that happened while trying to hide it.
            throw new MatchSimulationException(
                "The simulation failed and its recovery state could not be restored.",
                exception);
        }

        // Everything queued for the discarded ticks is gone with them. Keeping the commands
        // would replay exactly the input that just failed.
        _discardPendingTick();
        RollbackRecoveryCount++;
        _send(LockstepNetworkProtocol.CreateStateSnapshot(State!));
        _setStatus($"Recovered the match by returning to tick {tick}");
    }

    /// <summary>
    /// Adds one host snapshot to the rollback buffer and discards the oldest.
    /// </summary>
    /// <param name="tick">The tick the snapshot was taken after.</param>
    /// <param name="snapshot">The canonical snapshot bytes.</param>
    private void StoreRecoverySnapshot(int tick, byte[] snapshot)
    {
        _recoverySnapshots.Enqueue((tick, snapshot));
        while (_recoverySnapshots.Count > RecoverySnapshotCount)
        {
            _recoverySnapshots.Dequeue();
        }
    }

    /// <summary>
    /// Replaces the current state with a restored one and gives it the match terrain back.
    /// </summary>
    /// <param name="restored">The state restored from a snapshot.</param>
    /// <remarks>
    /// A snapshot carries entities but no terrain, because terrain is written once when the
    /// level is loaded and never changes afterwards. Without this step a restored state runs on
    /// a map of nothing but open ground, where units cross water and cliffs and every later
    /// hash disagrees again.
    /// </remarks>
    private void AdoptState(LockstepGameState restored)
    {
        ArgumentNullException.ThrowIfNull(restored);
        if (State is not null)
        {
            restored.Map.CopyTerrainFrom(State.Map);

            // Only now is the terrain final, so only now may navigation start caching it.
            restored.Map.EnableNavigationCache();
        }

        State = restored;
    }
}
