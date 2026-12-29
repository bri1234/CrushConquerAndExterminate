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

using System.Diagnostics;
using GameCoreLib.Multiplayer;
using GameCoreLib.Production;

namespace GameCoreLib.Ai;

/// <summary>
/// Drives every computer player of one match on the host.
/// </summary>
/// <remarks>
/// <para>
/// The director is the single place the match pipeline knows about. It is advanced once per host
/// tick, before the tick batch is collected, so that computer commands travel to the other peers
/// inside the same batch as the human ones. Nothing it holds is part of the simulation: no state
/// here reaches the state hash or a snapshot, and a client never runs it.
/// </para>
/// <para>
/// Decisions are spread as evenly across ticks as the think interval permits. A slot thinks only
/// on ticks matching its own offset. When there are more slots than distinct tick offsets, some
/// decisions necessarily share a tick.
/// </para>
/// </remarks>
public sealed class AiDirector
{
    /// <summary>
    /// The failures in consecutive decisions after which one faulty player is disabled.
    /// </summary>
    public const int MaximumConsecutiveFailures = 3;

    private readonly IPlayerAi[] _players;
    private readonly IReadOnlyList<IPlayerAi> _readOnlyPlayers;
    private readonly AiCommandSequenceSource _sequences = new();
    private readonly Action<PlayerAiFailure>? _reportFailure;
    private readonly IAiDiagnosticsSink? _diagnostics;
    private readonly Dictionary<int, int> _consecutiveFailures = [];
    private readonly HashSet<int> _disabledPlayerIds = [];

    /// <summary>Gets the computer players driven by this director.</summary>
    public IReadOnlyList<IPlayerAi> Players => _readOnlyPlayers;

    /// <summary>Captures host-only AI state at the same tick as the simulation save.</summary>
    public IReadOnlyDictionary<int, string> SavePlayerStates() => _players.OfType<IPersistentPlayerAi>()
        .ToDictionary(player => ((IPlayerAi)player).PlayerId, player => player.SaveState());

    /// <summary>Restores matching implementations before preparation, without silently dropping saved knowledge.</summary>
    public void RestorePlayerStates(IReadOnlyDictionary<int, string> states)
    {
        foreach (var player in _players.Where(player => player is IPersistentPlayerAi))
            if (!states.ContainsKey(player.PlayerId)) throw new InvalidDataException("Missing saved state for a persistent computer player.");
        foreach (var pair in states)
        {
            if (_players.SingleOrDefault(player => player.PlayerId == pair.Key) is not IPersistentPlayerAi player)
                throw new InvalidDataException("Saved AI state has no matching persistent computer player.");
            player.RestoreState(pair.Value);
        }
    }

    /// <summary>Gets a snapshot of player slots disabled after repeated recoverable failures.</summary>
    public IReadOnlySet<int> DisabledPlayerIds => _disabledPlayerIds.ToHashSet();

    /// <summary>
    /// Creates a director for a set of computer players.
    /// </summary>
    /// <param name="players">The computer players, each controlling a distinct slot.</param>
    /// <param name="reportFailure">
    /// An optional observer for recoverable implementation failures. An observer failure is
    /// contained by the same policy and never interrupts another computer player.
    /// </param>
    /// <param name="diagnostics">
    /// An optional receiver of decision explanations and per-call measurements.
    /// </param>
    public AiDirector(
        IEnumerable<IPlayerAi> players,
        Action<PlayerAiFailure>? reportFailure = null,
        IAiDiagnosticsSink? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(players);
        IPlayerAi[] playerArray = players.ToArray();
        if (playerArray.Any(player => player is null))
        {
            throw new ArgumentException("A computer player must not be null.", nameof(players));
        }

        _players = playerArray.OrderBy(player => player.PlayerId).ToArray();
        _readOnlyPlayers = Array.AsReadOnly(_players);
        if (_players.Select(player => player.PlayerId).Distinct().Count() != _players.Length)
        {
            throw new ArgumentException(
                "Every computer player must control a distinct slot.",
                nameof(players));
        }

        _reportFailure = reportFailure;
        _diagnostics = diagnostics;
    }

    /// <summary>
    /// Lets every computer player prepare the match once before the first decision.
    /// </summary>
    /// <remarks>
    /// Hosts call this right after creating the director and before the first
    /// <see cref="Advance"/>, also when they resume a restored match. The players prepare one after
    /// another in slot order; a failure counts like a failed decision.
    /// </remarks>
    /// <param name="state">The authoritative host state before the next tick is applied.</param>
    public void Prepare(LockstepGameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.Match.IsComplete)
        {
            return;
        }

        foreach (IPlayerAi player in _players)
        {
            // A resumed match carries the sequences its commands have used; new identifiers must not repeat them.
            if (state.Match.Players.TryGetValue(player.PlayerId, out MultiplayerPlayerState? matchPlayer))
            {
                _sequences.ContinueAfter(player.PlayerId, matchPlayer.LastCommandSequence);
            }

            Run(player, state, state.CurrentTick, AiThinkPhase.Prepare, (world, _) =>
            {
                player.Prepare(world);
                return null;
            });
        }
    }

    /// <summary>
    /// Lets every computer player scheduled for this tick decide.
    /// </summary>
    /// <param name="state">The authoritative host state before the tick is applied.</param>
    /// <param name="tick">The tick the collected commands will be applied in.</param>
    /// <param name="submit">Adds one command to the pending host tick, reporting acceptance.</param>
    public void Advance(LockstepGameState state, int tick, Func<GameCommand, bool> submit)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(submit);
        if (state.Match.IsComplete)
        {
            return;
        }

        foreach (IPlayerAi player in _players)
        {
            if (IsScheduled(player, tick))
            {
                Run(player, state, tick, AiThinkPhase.Think, (world, decisionScope) =>
                {
                    var commands = new AiCommandIssuer(
                        state,
                        player.PlayerId,
                        _sequences,
                        submit,
                        Math.Max(0, player.Profile.CommandBudgetPerThink),
                        decisionScope);
                    player.Think(world, commands);
                    return commands;
                });
            }
        }
    }

    /// <summary>
    /// Hands one active player a view of the match and contains a failure of the call.
    /// </summary>
    /// <param name="player">The computer player to call.</param>
    /// <param name="state">The authoritative host state.</param>
    /// <param name="tick">The tick reported with a failure and with the diagnostic records.</param>
    /// <param name="phase">Whether the call prepares the player or lets it decide.</param>
    /// <param name="call">
    /// The player call, given the view and the scope that invalidates it afterwards. It returns
    /// the command issuer of a decision, or <see langword="null"/> for the preparation.
    /// </param>
    private void Run(IPlayerAi player, LockstepGameState state, int tick, AiThinkPhase phase,
        Func<AiWorldView, AiDecisionScope, AiCommandIssuer?> call)
    {
        if (_disabledPlayerIds.Contains(player.PlayerId) ||
            state.Match.IsEliminated(player.PlayerId) ||
            !state.Production.Players.TryGetValue(
                player.PlayerId,
                out PlayerProductionState? production))
        {
            return;
        }

        var decisionScope = new AiDecisionScope();
        AiDecisionLog decisions = _diagnostics is null
            ? AiDecisionLog.Disabled
            : new AiDecisionLog(_diagnostics, player.PlayerId, tick);
        long startTimestamp = _diagnostics is null ? 0 : Stopwatch.GetTimestamp();
        long startAllocation = _diagnostics is null ? 0 : GC.GetAllocatedBytesForCurrentThread();
        AiCommandIssuer? commands = null;
        bool failed = false;
        try
        {
            using AiCombatBalance.Scope balance = AiCombatBalance.Enter(state.CombatBalance);
            commands = call(new AiWorldView(state, production, decisionScope, decisions), decisionScope);
            _consecutiveFailures.Remove(player.PlayerId);
        }
        catch (Exception exception) when (!IsFatal(exception))
        {
            failed = true;
            RecordFailure(player.PlayerId, tick, exception);
        }
        finally
        {
            decisionScope.Invalidate();
        }

        ReportThink(player.PlayerId, tick, phase, startTimestamp, commands, failed, _diagnostics is null ? 0 : GC.GetAllocatedBytesForCurrentThread() - startAllocation);
    }

    /// <summary>
    /// Sends the measurements of one player call to the diagnostics sink, when one is attached.
    /// </summary>
    /// <param name="playerId">The called computer-player slot.</param>
    /// <param name="tick">The tick whose commands the call produced.</param>
    /// <param name="phase">Whether the call prepared the player or let it decide.</param>
    /// <param name="startTimestamp">The <see cref="Stopwatch"/> timestamp taken before the call.</param>
    /// <param name="commands">The command issuer of a completed decision, if any.</param>
    /// <param name="failed">Whether the call ended with a contained exception.</param>
    /// <remarks>A failed decision loses its issuer, so its command counts are reported as zero.</remarks>
    private void ReportThink(int playerId, int tick, AiThinkPhase phase, long startTimestamp,
        AiCommandIssuer? commands, bool failed, long allocatedBytes)
    {
        if (_diagnostics is null)
        {
            return;
        }

        long elapsedMicroseconds = (long)Stopwatch.GetElapsedTime(startTimestamp).TotalMicroseconds;
        _diagnostics.OnThink(new AiThinkRecord(
            tick,
            playerId,
            phase,
            elapsedMicroseconds,
            commands?.AcceptedCommandCount ?? 0,
            commands?.RejectedCommandCount ?? 0,
            commands?.BudgetExhaustedCommandCount ?? 0,
            commands?.RemainingBudget ?? 0,
            failed) { AllocatedBytes = allocatedBytes });
    }

    /// <summary>
    /// Records one contained failure and disables an implementation which repeatedly throws.
    /// </summary>
    /// <param name="playerId">The failing computer-player slot.</param>
    /// <param name="tick">The decision tick.</param>
    /// <param name="exception">The recoverable implementation exception.</param>
    private void RecordFailure(int playerId, int tick, Exception exception)
    {
        int count = _consecutiveFailures.GetValueOrDefault(playerId) + 1;
        _consecutiveFailures[playerId] = count;
        bool disabled = count >= MaximumConsecutiveFailures;
        if (disabled)
        {
            _disabledPlayerIds.Add(playerId);
        }

        if (_reportFailure is null)
        {
            return;
        }

        try
        {
            _reportFailure(new PlayerAiFailure(playerId, tick, exception, count, disabled));
        }
        catch (Exception observerException) when (!IsFatal(observerException))
        {
            // Diagnostics are optional and must not become another match failure boundary.
        }
    }

    /// <summary>Determines whether continuing in the current process would be unsafe.</summary>
    /// <param name="exception">The exception to classify.</param>
    /// <returns>Whether the failure must cross the player isolation boundary.</returns>
    private static bool IsFatal(Exception exception) =>
        exception is AccessViolationException or AppDomainUnloadedException or
            BadImageFormatException or CannotUnloadAppDomainException or OutOfMemoryException or
            StackOverflowException;

    /// <summary>
    /// Determines whether one computer player decides in the given tick.
    /// </summary>
    /// <param name="player">The computer player to schedule.</param>
    /// <param name="tick">The tick about to be applied.</param>
    /// <returns>Whether the player's decision is due.</returns>
    private static bool IsScheduled(IPlayerAi player, int tick)
    {
        int interval = Math.Max(1, player.Profile.ThinkIntervalTicks);
        return tick % interval == player.PlayerId % interval;
    }
}
