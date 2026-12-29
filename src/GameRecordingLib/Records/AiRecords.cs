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

using System.Text.Json.Serialization;
using GameCoreLib.Ai;

namespace GameRecordingLib.Records;

/// <summary>The base of every line in <c>ai.jsonl</c>; the <c>type</c> property names the line kind.</summary>
/// <param name="Tick">The tick whose commands the line belongs to.</param>
/// <param name="PlayerId">The computer player slot.</param>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(AiDecisionLine), "decision")]
[JsonDerivedType(typeof(AiThinkLine), "think")]
public abstract record AiLine([property: JsonPropertyOrder(-1)] int Tick, [property: JsonPropertyOrder(-1)] int PlayerId);

/// <summary>One decision line of <c>ai.jsonl</c>.</summary>
/// <remarks>After reading, the values are <see cref="System.Text.Json.JsonElement"/> instances.</remarks>
public sealed record AiDecisionLine(int Tick, int PlayerId, string Source, string Decision, string Reason,
    Guid? SubjectId, Guid? TargetId, IReadOnlyDictionary<string, object?> Values) : AiLine(Tick, PlayerId)
{
    /// <summary>Copies a decision record into its line form.</summary>
    /// <param name="record">The record to copy.</param>
    /// <returns>The line to write.</returns>
    internal static AiDecisionLine From(AiDecisionRecord record) =>
        new(record.Tick, record.PlayerId, record.Source, record.Decision, record.Reason, record.SubjectId,
            record.TargetId, record.Values);
}

/// <summary>One measurement line of <c>ai.jsonl</c>.</summary>
public sealed record AiThinkLine(int Tick, int PlayerId, AiThinkPhase Phase, long ElapsedMicroseconds,
    int AcceptedCommands, int RejectedCommands, int BudgetExhaustedCommands, int RemainingBudget, bool Failed)
    : AiLine(Tick, PlayerId)
{
    /// <summary>Copies a think record into its line form.</summary>
    /// <param name="record">The record to copy.</param>
    /// <returns>The line to write.</returns>
    internal static AiThinkLine From(AiThinkRecord record) =>
        new(record.Tick, record.PlayerId, record.Phase, record.ElapsedMicroseconds, record.AcceptedCommands,
            record.RejectedCommands, record.BudgetExhaustedCommands, record.RemainingBudget, record.Failed);
}
