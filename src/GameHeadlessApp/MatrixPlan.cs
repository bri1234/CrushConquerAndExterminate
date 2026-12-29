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

using System.Text.Json;
using GameRecordingLib;

namespace GameHeadlessApp;

/// <summary>
/// The content of a matrix plan file: which matches to play, record, and review.
/// </summary>
/// <remarks>
/// Every combination of map, participants, start positions, and seed becomes one run. Relative
/// paths are resolved against the directory of the plan file.
/// </remarks>
internal sealed record MatrixPlan
{
    /// <summary>Gets the directory that receives one subdirectory per run and the summary.</summary>
    public required string Output { get; init; }

    /// <summary>Gets the maps to play.</summary>
    public required IReadOnlyList<string> Maps { get; init; }

    /// <summary>Gets the seeds to play.</summary>
    public required IReadOnlyList<int> Seeds { get; init; }

    /// <summary>Gets the participant specifications in the command-line form.</summary>
    public IReadOnlyList<string> Players { get; init; } = ["1:remnants:normal,2:ashborn:normal"];

    /// <summary>Gets the start-position assignments; <see langword="null"/> entries use the seed shuffle.</summary>
    public IReadOnlyList<string?> StartPositions { get; init; } = [null];

    /// <summary>Gets the tick limit of every run.</summary>
    public int MaxTicks { get; init; } = 23000;

    /// <summary>Gets the ticks between two recorded samples.</summary>
    public int SampleIntervalTicks { get; init; } = MatchRecorderOptions.DefaultSampleIntervalTicks;

    /// <summary>Gets the ticks with an additional snapshot.</summary>
    public IReadOnlyList<int> SnapshotTicks { get; init; } = [];

    /// <summary>Gets the number of runs played at the same time.</summary>
    public int Workers { get; init; } = Math.Max(1, Environment.ProcessorCount / 2);

    /// <summary>Gets the thresholds file, or <see langword="null"/> for the defaults.</summary>
    public string? Thresholds
    {
        get; init;
    }

    /// <summary>Gets the summary of an earlier matrix to compare with, or <see langword="null"/>.</summary>
    public string? Baseline
    {
        get; init;
    }

    /// <summary>Gets the match rules of every run.</summary>
    public HeadlessMatchRules Rules { get; init; } = new();

    /// <summary>
    /// Reads and validates a plan file and resolves its relative paths.
    /// </summary>
    /// <param name="path">The plan file.</param>
    /// <returns>The plan with absolute paths.</returns>
    internal static MatrixPlan Load(string path)
    {
        MatrixPlan plan;
        try
        {
            plan = JsonSerializer.Deserialize<MatrixPlan>(File.ReadAllText(path), RecordingJson.Options)
                ?? throw new InvalidDataException($"The matrix plan '{path}' is empty.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"The matrix plan '{path}' is invalid: {exception.Message}", exception);
        }

        if (plan.Maps.Count == 0 || plan.Seeds.Count == 0 || plan.Players.Count == 0 || plan.StartPositions.Count == 0)
        {
            throw new InvalidDataException(
                $"The matrix plan '{path}' needs at least one map, seed, participant list, and start-position entry.");
        }

        if (plan.MaxTicks <= 0 || plan.SampleIntervalTicks <= 0 || plan.Workers <= 0)
        {
            throw new InvalidDataException($"The matrix plan '{path}' needs positive tick limits and workers.");
        }

        string baseDirectory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        return plan with
        {
            Output = Path.GetFullPath(plan.Output, baseDirectory),
            Thresholds = plan.Thresholds is null ? null : Path.GetFullPath(plan.Thresholds, baseDirectory),
            Baseline = plan.Baseline is null ? null : Path.GetFullPath(plan.Baseline, baseDirectory),
        };
    }

    /// <summary>Lists every combination of the plan as one run.</summary>
    /// <returns>The runs in a stable order.</returns>
    internal IEnumerable<MatrixRunPlan> EnumerateRuns()
    {
        foreach (string map in Maps)
        {
            for (int playersIndex = 0; playersIndex < Players.Count; playersIndex++)
            {
                for (int startIndex = 0; startIndex < StartPositions.Count; startIndex++)
                {
                    foreach (int seed in Seeds)
                    {
                        yield return new MatrixRunPlan($"{map}-p{playersIndex + 1}-s{startIndex + 1}-seed{seed}",
                            map, Players[playersIndex], StartPositions[startIndex], seed);
                    }
                }
            }
        }
    }
}

/// <summary>One run of a matrix plan.</summary>
/// <param name="RunId">The stable run name, also the directory name.</param>
/// <param name="MapName">The map.</param>
/// <param name="Players">The participant specification.</param>
/// <param name="StartPositions">The start-position assignment, or <see langword="null"/> for the seed shuffle.</param>
/// <param name="Seed">The match seed.</param>
internal sealed record MatrixRunPlan(string RunId, string MapName, string Players, string? StartPositions, int Seed);
