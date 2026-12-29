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
/// Receives the diagnostic records of computer players while a match runs.
/// </summary>
/// <remarks>
/// The director and the computer players call the sink synchronously. An implementation must
/// only store or write the records; it must never feed anything back into a decision, so that a
/// match with and without diagnostics stays identical.
/// </remarks>
public interface IAiDiagnosticsSink
{
    /// <summary>Receives one decision a computer player explained.</summary>
    /// <param name="record">The decision and its reason.</param>
    void OnDecision(AiDecisionRecord record);

    /// <summary>Receives the measurements of one preparation or decision call.</summary>
    /// <param name="record">The duration and command counts of the call.</param>
    void OnThink(AiThinkRecord record);
}
