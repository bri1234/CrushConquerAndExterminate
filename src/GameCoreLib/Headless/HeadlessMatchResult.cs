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

namespace GameCoreLib.Headless;

/// <summary>
/// Contains the immutable outcome, statistics, and reproduction data of one headless match.
/// </summary>
/// <remarks>
/// <para>
/// This is what a training run keeps. Everything needed to judge the match and to play it again
/// is here, so nothing outside the core has to reach into the running simulation state.
/// </para>
/// <para>
/// Like every record holding collections, two results compare their lists by identity rather
/// than by content. Two runs are compared through <see cref="StateHash"/>, which is the canonical
/// fingerprint of the whole simulation; the lists are compared element by element where a caller
/// wants to know what differs.
/// </para>
/// </remarks>
/// <param name="Outcome">Whether the victory condition decided the match.</param>
/// <param name="CompletedTicks">The number of completed simulation ticks.</param>
/// <param name="WinningTeamId">The winning team, or <see langword="null"/> without a decision.</param>
/// <param name="WinningPlayerIds">The winning player slots.</param>
/// <param name="StateHash">The canonical hash of the final deterministic state.</param>
/// <param name="Metadata">Everything a rerun of this match needs.</param>
/// <param name="Players">The final statistics of every participant.</param>
/// <param name="AiFailures">The recoverable computer-player failures observed during the run.</param>
/// <param name="DisabledPlayerIds">The slots disabled after repeated computer-player failures.</param>
public sealed record HeadlessMatchResult(
    HeadlessMatchOutcome Outcome,
    int CompletedTicks,
    int? WinningTeamId,
    IReadOnlyList<int> WinningPlayerIds,
    ulong StateHash,
    HeadlessMatchMetadata Metadata,
    IReadOnlyList<MatchPlayerStatistics> Players,
    IReadOnlyList<HeadlessAiFailure> AiFailures,
    IReadOnlyList<int> DisabledPlayerIds);
