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
using GameCoreLib.Multiplayer;

namespace GameCoreLib.Headless;

/// <summary>
/// Watches a headless match from outside the simulation, for example to record it.
/// </summary>
/// <remarks>
/// An observer only reads. It must never change the state, the computer players, or the
/// commands, so that a match with and without observer reaches the same state hash.
/// </remarks>
public interface IMatchObserver
{
    /// <summary>Gets the receiver of transient simulation events, or <see langword="null"/>.</summary>
    ISimulationEventSink? SimulationEvents => null;

    /// <summary>Gets the receiver of computer-player diagnostics, or <see langword="null"/>.</summary>
    /// <remarks>It already receives the records of the preparation, before <see cref="OnStarted"/>.</remarks>
    IAiDiagnosticsSink? AiDiagnostics => null;

    /// <summary>Called once when the match is ready for its first tick.</summary>
    /// <param name="match">The prepared match.</param>
    void OnStarted(HeadlessMatch match);

    /// <summary>Called after every applied tick.</summary>
    /// <param name="match">The match whose <see cref="HeadlessMatch.CurrentTick"/> was just applied.</param>
    /// <param name="commands">The commands of the tick in authoritative order, valid or not.</param>
    void OnTickApplied(HeadlessMatch match, IReadOnlyList<GameCommand> commands);
}
