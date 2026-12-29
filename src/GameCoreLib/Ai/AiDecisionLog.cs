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

namespace GameCoreLib.Ai;

/// <summary>
/// Lets a computer player explain its decisions to an optional diagnostics sink.
/// </summary>
/// <remarks>
/// Every decision receives a log through <see cref="AiWorldView.Decisions"/>. Without a sink the
/// log is disabled and <see cref="Record"/> does nothing, so a caller that would have to compute
/// extra values first checks <see cref="IsEnabled"/>. Logging must never change a decision.
/// </remarks>
public sealed class AiDecisionLog
{
    private static readonly IReadOnlyDictionary<string, object?> NoValues =
        new Dictionary<string, object?>();

    private readonly IAiDiagnosticsSink? _sink;
    private readonly int _playerId;
    private readonly int _tick;

    /// <summary>Gets the log that discards every record.</summary>
    public static AiDecisionLog Disabled { get; } = new(null, 0, 0);

    /// <summary>
    /// Creates a log that forwards the decisions of one player call to a sink.
    /// </summary>
    /// <param name="sink">The receiver of the records, or <see langword="null"/> to discard them.</param>
    /// <param name="playerId">The deciding player slot.</param>
    /// <param name="tick">The tick whose commands the decisions belong to.</param>
    public AiDecisionLog(IAiDiagnosticsSink? sink, int playerId, int tick)
    {
        _sink = sink;
        _playerId = playerId;
        _tick = tick;
    }

    /// <summary>Gets whether records reach a sink.</summary>
    public bool IsEnabled => _sink is not null;

    /// <summary>
    /// Records one decision with its reason.
    /// </summary>
    /// <param name="source">The deciding component, for example a manager name.</param>
    /// <param name="decision">A short stable name of the decision.</param>
    /// <param name="reason">Why the component decided this way.</param>
    /// <param name="subjectId">The entity or request the decision is about.</param>
    /// <param name="targetId">The entity the decision points to.</param>
    /// <param name="values">Named inputs and results of the decision.</param>
    public void Record(string source, string decision, string reason, Guid? subjectId = null,
        Guid? targetId = null, IReadOnlyDictionary<string, object?>? values = null)
    {
        _sink?.OnDecision(new AiDecisionRecord(_tick, _playerId, source, decision, reason, subjectId,
            targetId, values ?? NoValues));
    }
}
