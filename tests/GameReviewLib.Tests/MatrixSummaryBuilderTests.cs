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

using GameReviewLib.Matrix;
using Xunit;

namespace GameReviewLib.Tests;

/// <summary>Verifies the aggregation of matrix runs and the comparison with a baseline.</summary>
public sealed class MatrixSummaryBuilderTests
{
    /// <summary>Verifies that check rates and metric medians are aggregated per bot.</summary>
    [Fact]
    public void RunsAreAggregatedPerBot()
    {
        MatrixRun[] runs = [Run("a", idleSourceFindings: 1, income: 400), Run("b", idleSourceFindings: 0, income: 600),
            new MatrixRun("c", "MLTI_02", 3, "spec", null, "dir", "IOException: disk full", null)];

        MatrixSummary summary = MatrixSummaryBuilder.Build(runs, "rev", null, null);

        Assert.Equal(1, summary.FailedRuns);
        BotSummary bot = Assert.Single(summary.Bots);
        Assert.Equal("argon/balanced", bot.Bot);
        CheckRate idle = bot.Checks.Single(check => check.Check == "IdleSource");
        Assert.Equal((1, 2, 0.5), (idle.RunsWithFindings, idle.RunsAssessed, idle.Rate!.Value));
        Assert.Equal(500, bot.Metrics.Single(metric => metric.Metric == "incomePerMinute").Median);
        Assert.Equal(400, bot.Metrics.Single(metric => metric.Metric == "incomePerMinute").Worst);
    }

    /// <summary>Verifies that a higher trigger rate and a clearly worse metric count as regressions.</summary>
    [Fact]
    public void WorseRatesAndMetricsAreRegressions()
    {
        MatrixSummary baseline = MatrixSummaryBuilder.Build([Run("a", 0, 600), Run("b", 0, 600)], "old", null, null);

        MatrixSummary current = MatrixSummaryBuilder.Build([Run("a", 1, 500), Run("b", 0, 520)], "new", baseline, "base");

        Assert.True(current.BaselineDifferences.Single(item => item.Item == "check:IdleSource").IsRegression);
        Assert.True(current.BaselineDifferences.Single(item => item.Item == "metric:incomePerMinute").IsRegression);
        Assert.Contains("Baseline comparison (base)", MatrixSummaryWriter.ToMarkdown(current));
    }

    /// <summary>Creates a successful run of Argon with one varying check and metric.</summary>
    /// <param name="runId">The run name.</param>
    /// <param name="idleSourceFindings">The findings of the idle-source check.</param>
    /// <param name="income">The income per minute.</param>
    /// <returns>The run.</returns>
    private static MatrixRun Run(string runId, int idleSourceFindings, double income)
    {
        CheckResult[] checks = TriggerEvaluator.CheckNames
            .Select(name => new CheckResult(name, "economy", "core", true, name == "IdleSource" ? idleSourceFindings : 0,
                null))
            .ToArray();
        var metrics = new PlayerMetrics(1000, 1500, (long)income * 10, income, new Dictionary<int, long>(), 10, 5, 3,
            0, 0, 20, 100, 0);
        var player = new PlayerReview(1, "remnants", "argon", "balanced", metrics, checks, []);
        var review = new ReviewReport(TriggerEvaluator.FormatVersion, "dir", "MLTI_02", 1, "rev", "undecided", 12000,
            [player]);
        return new MatrixRun(runId, "MLTI_02", 1, "spec", null, "dir", null, review);
    }
}
