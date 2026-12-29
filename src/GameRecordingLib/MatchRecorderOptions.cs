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

namespace GameRecordingLib;

/// <summary>
/// Configures what a <see cref="MatchRecorder"/> writes and where.
/// </summary>
public sealed class MatchRecorderOptions
{
    /// <summary>The default number of ticks between two time-series samples (10 s of game time).</summary>
    public const int DefaultSampleIntervalTicks = 200;

    /// <summary>Gets the directory that receives the recording files; it is created when missing.</summary>
    public required string OutputDirectory
    {
        get; init;
    }

    /// <summary>Gets the number of ticks between two time-series samples.</summary>
    public int SampleIntervalTicks { get; init; } = DefaultSampleIntervalTicks;

    /// <summary>Gets the ticks at which a full snapshot is written in addition to the first and last tick.</summary>
    public IReadOnlyCollection<int> SnapshotTicks { get; init; } = [];

    /// <summary>Gets the source revision written to the setup file, or <see langword="null"/> when unknown.</summary>
    public string? Revision
    {
        get; init;
    }
}
