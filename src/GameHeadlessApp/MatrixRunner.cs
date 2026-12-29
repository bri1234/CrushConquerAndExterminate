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

using System.Collections.Concurrent;
using System.Diagnostics;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameRecordingLib;
using GameReviewLib;
using GameReviewLib.Matrix;

namespace GameHeadlessApp;

/// <summary>
/// Plays, records, and reviews every run of a matrix plan in parallel and writes the summary.
/// </summary>
internal static class MatrixRunner
{
    /// <summary>
    /// Runs a plan.
    /// </summary>
    /// <param name="options">The command line with the plan path and the installation directory.</param>
    /// <returns>The process exit code.</returns>
    internal static int Run(HeadlessCommandLineOptions options)
    {
        MatrixPlan plan = MatrixPlan.Load(options.MatrixPlanPath!);
        HeadlessMapCatalog maps = HeadlessMapCatalog.Open(options.InstallationDirectory);
        ReviewThresholds thresholds = ReviewThresholds.Load(plan.Thresholds ?? options.ThresholdsPath);
        MatrixSummary? baseline = plan.Baseline is not null && File.Exists(plan.Baseline)
            ? MatrixSummaryWriter.Read(plan.Baseline)
            : null;
        string? revision = RecordingRevision.TryDetect();
        MatrixRunPlan[] runs = plan.EnumerateRuns().ToArray();
        Directory.CreateDirectory(plan.Output);
        Console.WriteLine($"Matrix: {runs.Length} runs with {plan.Workers} workers into {plan.Output}");

        var results = new ConcurrentBag<MatrixRun>();
        var consoleLock = new object();
        int finished = 0;
        Parallel.ForEach(runs, new ParallelOptions { MaxDegreeOfParallelism = plan.Workers }, run =>
        {
            var stopwatch = Stopwatch.StartNew();
            MatrixRun result = RunOne(run, plan, maps, thresholds, revision);
            results.Add(result);
            lock (consoleLock)
            {
                finished++;
                Console.WriteLine($"[{finished}/{runs.Length}] {run.RunId}: {Describe(result)} " +
                    $"({stopwatch.Elapsed.TotalSeconds:F1} s)");
            }
        });

        MatrixSummary summary = MatrixSummaryBuilder.Build(results.ToArray(), revision, baseline,
            baseline is null ? null : plan.Baseline);
        MatrixSummaryWriter.Write(plan.Output, summary);
        int regressions = summary.BaselineDifferences.Count(difference => difference.IsRegression);
        Console.WriteLine($"Summary written to {Path.Combine(plan.Output, "summary.md")}; {summary.FailedRuns} failed runs" +
            (baseline is null ? "." : $", {regressions} regressions against the baseline."));
        if (plan.Baseline is not null && baseline is null)
        {
            Console.WriteLine($"The baseline {plan.Baseline} does not exist yet and was not compared.");
        }

        return summary.FailedRuns > 0 ? HeadlessExitCode.RunFailed : 0;
    }

    /// <summary>Plays, records, and reviews one run; a failure is reported instead of thrown.</summary>
    /// <param name="run">The run.</param>
    /// <param name="plan">The plan with the shared settings.</param>
    /// <param name="maps">The map catalog.</param>
    /// <param name="thresholds">The trigger thresholds.</param>
    /// <param name="revision">The source revision written to every recording.</param>
    /// <returns>The run with its review or its error.</returns>
    private static MatrixRun RunOne(MatrixRunPlan run, MatrixPlan plan, HeadlessMapCatalog maps,
        ReviewThresholds thresholds, string? revision)
    {
        string directory = Path.Combine(plan.Output, run.RunId);
        try
        {
            (string mapName, GameLevel level) = LoadMap(maps, run.MapName);
            IReadOnlyList<HeadlessPlayerSetup> players = HeadlessCommandLineOptions.ParsePlayers(run.Players);
            IReadOnlyDictionary<int, int>? starts = run.StartPositions is null
                ? null
                : HeadlessCommandLineOptions.ParseStartPositions(run.StartPositions, players);
            HeadlessMatchSetup setup = HeadlessMatchRunner.CreateSetup(mapName, level, players, starts, run.Seed,
                plan.Rules);
            using (var recorder = new MatchRecorder(new MatchRecorderOptions
            {
                OutputDirectory = directory,
                SampleIntervalTicks = plan.SampleIntervalTicks,
                SnapshotTicks = plan.SnapshotTicks,
                Revision = revision,
            }))
            {
                HeadlessMatch match = HeadlessMatch.Create(setup, recorder);
                HeadlessMatchRunner.RunPreparedMatch(match, plan.MaxTicks, plan.MaxTicks);
                recorder.Complete(match);
            }

            ReviewReport review = TriggerEvaluator.Evaluate(MatchRecording.Load(directory), thresholds);
            ReviewReportWriter.Write(directory, review);
            return new MatrixRun(run.RunId, run.MapName, run.Seed, run.Players, run.StartPositions, directory, null, review);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // One broken combination must not stop the other runs of the matrix.
            return new MatrixRun(run.RunId, run.MapName, run.Seed, run.Players, run.StartPositions, directory,
                $"{exception.GetType().Name}: {exception.Message}", null);
        }
    }

    /// <summary>Imports a map; the importer is not used from several threads at once.</summary>
    /// <param name="maps">The map catalog.</param>
    /// <param name="mapName">The map name.</param>
    /// <returns>The map name and its freshly imported level.</returns>
    private static (string Name, GameLevel Level) LoadMap(HeadlessMapCatalog maps, string mapName)
    {
        lock (maps)
        {
            return maps.Load(mapName);
        }
    }

    /// <summary>Describes a finished run in one line.</summary>
    /// <param name="run">The run.</param>
    /// <returns>The outcome and the number of findings, or the error.</returns>
    private static string Describe(MatrixRun run) =>
        run.Review is { } review
            ? $"{review.Outcome}, {review.Players.Sum(player => player.Findings.Count)} findings"
            : "error: " + run.Error;
}
