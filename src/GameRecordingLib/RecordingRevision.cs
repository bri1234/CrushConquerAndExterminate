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

namespace GameRecordingLib;

/// <summary>Determines the source revision that a recording was made with.</summary>
public static class RecordingRevision
{
    /// <summary>
    /// Asks git for the current commit and marks uncommitted changes.
    /// </summary>
    /// <remarks>
    /// The assemblies do not carry the commit, so the working directory of the process decides.
    /// A recording made outside a checkout simply has no revision.
    /// </remarks>
    /// <returns>The commit hash, followed by <c>-dirty</c> with local changes, or <see langword="null"/>.</returns>
    public static string? TryDetect()
    {
        string? commit = RunGit("rev-parse HEAD");
        if (string.IsNullOrWhiteSpace(commit))
        {
            return null;
        }

        string? changes = RunGit("status --porcelain --untracked-files=no");
        return string.IsNullOrWhiteSpace(changes) ? commit.Trim() : commit.Trim() + "-dirty";
    }

    /// <summary>Runs one git command and returns its standard output.</summary>
    /// <param name="arguments">The git arguments.</param>
    /// <returns>The output, or <see langword="null"/> when git is unavailable or fails.</returns>
    private static string? RunGit(string arguments)
    {
        try
        {
            using Process? process = Process.Start(new ProcessStartInfo("git", arguments)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            });
            if (process is null)
            {
                return null;
            }

            string output = process.StandardOutput.ReadToEnd();
            return process.WaitForExit(5000) && process.ExitCode == 0 ? output : null;
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or
            InvalidOperationException or IOException)
        {
            return null;
        }
    }
}
