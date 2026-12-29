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

/// <summary>Aggregates the reviews of a matrix and compares them with a baseline.</summary>
public static class MatrixSummaryBuilder
{
    /// <summary>The version of the summary format.</summary>
    public const int FormatVersion = 1;

    /// <summary>The relative worsening of a metric median that counts as a regression.</summary>
    public const double MetricTolerance = 0.10;

    /// <summary>The metrics of the summary: name, selector, and whether higher is better.</summary>
    private static readonly (string Name, Func<PlayerMetrics, int, double> Value, bool HigherIsBetter)[] Metrics =
    [
        ("firstPowerStationTick", (metrics, lastTick) => metrics.FirstPowerStationTick ?? lastTick, false),
        ("firstDeliveryTick", (metrics, lastTick) => metrics.FirstDeliveryTick ?? lastTick, false),
        ("incomePerMinute", (metrics, _) => metrics.IncomePerMinute, true),
        ("totalIncome", (metrics, _) => metrics.TotalIncome, true),
        ("deliveries", (metrics, _) => metrics.Deliveries, true),
        ("structuresCompleted", (metrics, _) => metrics.StructuresCompleted, true),
        ("losses", (metrics, _) => metrics.Losses, false),
        ("aiFailures", (metrics, _) => metrics.AiFailures, false),
    ];

    /// <summary>
    /// Builds the summary of a matrix.
    /// </summary>
    /// <param name="runs">The finished runs.</param>
    /// <param name="revision">The source revision of the runs.</param>
    /// <param name="baseline">The summary of an earlier matrix to compare with, if any.</param>
    /// <param name="baselinePath">Where the baseline was read from.</param>
    /// <returns>The summary.</returns>
    public static MatrixSummary Build(IReadOnlyList<MatrixRun> runs, string? revision, MatrixSummary? baseline,
        string? baselinePath)
    {
        ArgumentNullException.ThrowIfNull(runs);
        MatrixRunSummary[] runSummaries = runs.OrderBy(run => run.RunId, StringComparer.Ordinal).Select(Summarize).ToArray();
        BotSummary[] bots = runSummaries
            .Zip(runs.OrderBy(run => run.RunId, StringComparer.Ordinal))
            .SelectMany(pair => (pair.Second.Review?.Players ?? []).Select(player => (Run: pair.First, Player: player)))
            .GroupBy(entry => BotName(entry.Player), StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => SummarizeBot(group.Key, group.ToArray()))
            .ToArray();
        return new MatrixSummary(FormatVersion, revision, DateTime.UtcNow, runs.Count(run => run.Error is not null),
            runSummaries, bots, baselinePath, baseline is null ? [] : Compare(baseline, bots));
    }

    /// <summary>Gets the name of a bot and configuration.</summary>
    /// <param name="player">The reviewed player.</param>
    /// <returns>For example <c>argon/balanced</c>.</returns>
    public static string BotName(PlayerReview player) =>
        $"{player.AiFactoryId}/{player.AiConfigurationId ?? "default"}";

    /// <summary>Summarizes one run.</summary>
    /// <param name="run">The run.</param>
    /// <returns>The run line.</returns>
    private static MatrixRunSummary Summarize(MatrixRun run) =>
        new(run.RunId, run.MapName, run.RandomSeed, run.PlayerSpecification, run.StartPositions, run.Error,
            run.Review?.Outcome, run.Review?.CompletedTicks ?? 0,
            (run.Review?.Players ?? []).Select(player => new RunPlayerSummary(player.PlayerId, BotName(player),
                player.Metrics, player.Checks.Where(check => check.Findings > 0)
                    .ToDictionary(check => check.Check, check => check.Findings))).ToArray());

    /// <summary>Aggregates every run of one bot.</summary>
    /// <param name="bot">The bot name.</param>
    /// <param name="entries">The runs with the reviewed player of this bot.</param>
    /// <returns>The bot summary.</returns>
    private static BotSummary SummarizeBot(string bot, (MatrixRunSummary Run, PlayerReview Player)[] entries)
    {
        CheckRate[] checks = TriggerEvaluator.CheckNames
            .Select(name =>
            {
                CheckResult[] results = entries
                    .Select(entry => entry.Player.Checks.First(check => check.Check == name))
                    .ToArray();
                int assessed = results.Count(result => result.Assessed);
                int withFindings = results.Count(result => result.Findings > 0);
                return new CheckRate(name, withFindings, assessed, results.Sum(result => result.Findings),
                    assessed == 0 ? null : Math.Round((double)withFindings / assessed, 3));
            })
            .ToArray();
        MetricSummary[] metrics = Metrics
            .Select(metric =>
            {
                double[] values = entries
                    .Select(entry => metric.Value(entry.Player.Metrics, entry.Run.CompletedTicks))
                    .Order()
                    .ToArray();
                return new MetricSummary(metric.Name, metric.HigherIsBetter, Median(values),
                    values.Length == 0 ? null : metric.HigherIsBetter ? values[0] : values[^1], values.Length);
            })
            .ToArray();
        return new BotSummary(bot, entries.Length, checks, metrics);
    }

    /// <summary>Compares the check rates and metric medians with the baseline.</summary>
    /// <param name="baseline">The earlier summary.</param>
    /// <param name="bots">The current bot summaries.</param>
    /// <returns>Every changed item, regressions marked.</returns>
    private static BaselineDifference[] Compare(MatrixSummary baseline, IEnumerable<BotSummary> bots)
    {
        var differences = new List<BaselineDifference>();
        foreach (BotSummary current in bots)
        {
            BotSummary? before = baseline.Bots.FirstOrDefault(bot => bot.Bot == current.Bot);
            if (before is null)
            {
                continue;
            }

            foreach (CheckRate rate in current.Checks)
            {
                double? previous = before.Checks.FirstOrDefault(check => check.Check == rate.Check)?.Rate;
                if (previous is double old && rate.Rate is double now && Math.Abs(now - old) > 1e-9)
                {
                    differences.Add(new BaselineDifference(current.Bot, "check:" + rate.Check, old, now, now > old));
                }
            }

            foreach (MetricSummary metric in current.Metrics)
            {
                double? previous = before.Metrics.FirstOrDefault(item => item.Metric == metric.Metric)?.Median;
                if (previous is double old && metric.Median is double now && Math.Abs(now - old) > 1e-9)
                {
                    double worsening = metric.HigherIsBetter ? old - now : now - old;
                    bool isRegression = worsening > Math.Max(Math.Abs(old) * MetricTolerance, 1e-9);
                    differences.Add(new BaselineDifference(current.Bot, "metric:" + metric.Metric, old, now, isRegression));
                }
            }
        }

        return differences.ToArray();
    }

    /// <summary>Gets the median of sorted values.</summary>
    /// <param name="sorted">The values in ascending order.</param>
    /// <returns>The median, or <see langword="null"/> without values.</returns>
    private static double? Median(double[] sorted)
    {
        if (sorted.Length == 0)
        {
            return null;
        }

        int middle = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
    }
}
