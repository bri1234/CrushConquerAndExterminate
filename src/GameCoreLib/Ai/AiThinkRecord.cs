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

/// <summary>Identifies the kind of call a computer player handled.</summary>
public enum AiThinkPhase
{
    /// <summary>The one-time preparation before the first decision.</summary>
    Prepare,

    /// <summary>A regular decision that may issue commands.</summary>
    Think,
}

/// <summary>
/// Measures one preparation or decision call of a computer player.
/// </summary>
/// <remarks>
/// The elapsed time depends on the machine and must never be compared between runs as if it
/// were deterministic; the command counts are deterministic.
/// </remarks>
/// <param name="Tick">The tick whose commands the call produced.</param>
/// <param name="PlayerId">The computer player slot.</param>
/// <param name="Phase">Whether the call was the preparation or a decision.</param>
/// <param name="ElapsedMicroseconds">The wall-clock duration of the call.</param>
/// <param name="AcceptedCommands">The commands accepted for the tick.</param>
/// <param name="RejectedCommands">The commands rejected by the game rules or the command sink.</param>
/// <param name="BudgetExhaustedCommands">The commands refused because the budget was used up.</param>
/// <param name="RemainingBudget">The command budget left after the call.</param>
/// <param name="Failed">Whether the call ended with a contained exception.</param>
public sealed record AiThinkRecord(
    int Tick,
    int PlayerId,
    AiThinkPhase Phase,
    long ElapsedMicroseconds,
    int AcceptedCommands,
    int RejectedCommands,
    int BudgetExhaustedCommands,
    int RemainingBudget,
    bool Failed)
{
    /// <summary>Gets thread-local managed bytes allocated during the call; diagnostics only.</summary>
    public long AllocatedBytes { get; init; }
}
