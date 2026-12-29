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

namespace GameReviewLib.Matrix;

/// <summary>One run of a matrix, as handed from the runner to the summary.</summary>
/// <param name="RunId">The stable run name, for example <c>MLTI_02-p1-s1-seed42</c>.</param>
/// <param name="MapName">The map.</param>
/// <param name="RandomSeed">The match seed.</param>
/// <param name="PlayerSpecification">The participants as given in the plan.</param>
/// <param name="StartPositions">The start-position assignment, or <see langword="null"/> for the seed shuffle.</param>
/// <param name="RecordingDirectory">The directory with the recording and the review.</param>
/// <param name="Error">The error of a failed run, or <see langword="null"/>.</param>
/// <param name="Review">The review of a successful run.</param>
public sealed record MatrixRun(string RunId, string MapName, int RandomSeed, string PlayerSpecification,
    string? StartPositions, string RecordingDirectory, string? Error, ReviewReport? Review);

/// <summary>The content of <c>summary.json</c>: the aggregated review of a matrix.</summary>
/// <param name="FormatVersion">The version of the summary format.</param>
/// <param name="Revision">The source revision of the runs, when known.</param>
/// <param name="CreatedUtc">The time the summary was written.</param>
/// <param name="FailedRuns">The runs that ended with an error.</param>
/// <param name="Runs">One line per run.</param>
/// <param name="Bots">The aggregation per bot and configuration.</param>
/// <param name="BaselinePath">The compared baseline summary, if any.</param>
/// <param name="BaselineDifferences">The changes against the baseline.</param>
public sealed record MatrixSummary(
    int FormatVersion,
    string? Revision,
    DateTime CreatedUtc,
    int FailedRuns,
    IReadOnlyList<MatrixRunSummary> Runs,
    IReadOnlyList<BotSummary> Bots,
    string? BaselinePath,
    IReadOnlyList<BaselineDifference> BaselineDifferences);

/// <summary>One run in the summary.</summary>
/// <param name="Outcome">The match outcome, or <see langword="null"/> for a failed run.</param>
/// <param name="Players">The reviewed computer players of the run.</param>
public sealed record MatrixRunSummary(string RunId, string MapName, int RandomSeed, string PlayerSpecification,
    string? StartPositions, string? Error, string? Outcome, int CompletedTicks, IReadOnlyList<RunPlayerSummary> Players);

/// <summary>One computer player of one run.</summary>
/// <param name="Bot">The bot and configuration, for example <c>argon/balanced</c>.</param>
/// <param name="Findings">The number of findings per check that fired.</param>
public sealed record RunPlayerSummary(int PlayerId, string Bot, PlayerMetrics Metrics,
    IReadOnlyDictionary<string, int> Findings);

/// <summary>The aggregation of every run of one bot and configuration.</summary>
public sealed record BotSummary(string Bot, int Runs, IReadOnlyList<CheckRate> Checks,
    IReadOnlyList<MetricSummary> Metrics);

/// <summary>How often one check fired across the runs.</summary>
/// <param name="RunsWithFindings">The runs in which the check fired at least once.</param>
/// <param name="RunsAssessed">The runs in which the check could run.</param>
/// <param name="Findings">The findings of all runs.</param>
/// <param name="Rate">The share of assessed runs with findings.</param>
public sealed record CheckRate(string Check, int RunsWithFindings, int RunsAssessed, int Findings, double? Rate);

/// <summary>One metric across the runs.</summary>
/// <param name="HigherIsBetter">Whether a larger value is better.</param>
/// <param name="Median">The median over the runs.</param>
/// <param name="Worst">The worst value of any run.</param>
public sealed record MetricSummary(string Metric, bool HigherIsBetter, double? Median, double? Worst, int Samples);

/// <summary>One change against the baseline.</summary>
/// <param name="Item">The check rate (<c>check:Name</c>) or metric median (<c>metric:Name</c>).</param>
/// <param name="IsRegression">Whether the change is worse beyond the tolerance.</param>
public sealed record BaselineDifference(string Bot, string Item, double? Baseline, double? Current, bool IsRegression);
