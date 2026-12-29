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

using GameCoreLib.Headless;

namespace GameHeadlessApp;

/// <summary>Maps a match result to the process exit code this tool reports.</summary>
/// <remarks>
/// Whether an undecided match is a failure is a decision of this command-line tool, not of the
/// match: a training run that stops every match at a tick budget treats the same result as normal.
/// </remarks>
internal static class HeadlessExitCode
{
    /// <summary>The exit code of a match the victory condition decided.</summary>
    internal const int Decided = 0;

    /// <summary>The exit code of a match that hit the tick limit undecided.</summary>
    internal const int Undecided = 2;

    /// <summary>The exit code of a run whose replay reached a different state.</summary>
    internal const int Nondeterministic = 3;

    /// <summary>The exit code of a matrix in which at least one run failed.</summary>
    internal const int RunFailed = 4;

    /// <summary>
    /// Gets the exit code of one finished run.
    /// </summary>
    /// <param name="result">The final match result.</param>
    /// <returns>The process exit code.</returns>
    internal static int FromResult(HeadlessMatchResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.Outcome == HeadlessMatchOutcome.Decided ? Decided : Undecided;
    }
}
