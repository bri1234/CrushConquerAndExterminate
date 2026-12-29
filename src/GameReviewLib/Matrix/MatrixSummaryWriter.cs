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

using System.Globalization;
using System.Text;
using System.Text.Json;
using GameRecordingLib;

namespace GameReviewLib.Matrix;

/// <summary>Reads and writes matrix summaries as <c>summary.json</c> and <c>summary.md</c>.</summary>
public static class MatrixSummaryWriter
{
    /// <summary>Writes both files into a directory.</summary>
    /// <param name="directory">The matrix output directory.</param>
    /// <param name="summary">The summary.</param>
    public static void Write(string directory, MatrixSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        File.WriteAllText(Path.Combine(directory, "summary.json"), RecordingJson.Serialize(summary));
        File.WriteAllText(Path.Combine(directory, "summary.md"), ToMarkdown(summary));
    }

    /// <summary>Reads a summary written earlier, for example as a baseline.</summary>
    /// <param name="path">The <c>summary.json</c> file.</param>
    /// <returns>The summary.</returns>
    public static MatrixSummary Read(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<MatrixSummary>(File.ReadAllText(path), RecordingJson.Options)
                ?? throw new InvalidDataException($"The summary '{path}' is empty.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"The summary '{path}' cannot be read: {exception.Message}", exception);
        }
    }

    /// <summary>Formats a summary for people and AI reviewers.</summary>
    /// <param name="summary">The summary.</param>
    /// <returns>The Markdown text.</returns>
    public static string ToMarkdown(MatrixSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        var text = new StringBuilder();
        text.AppendLine("# Matrix review");
        text.AppendLine();
        text.AppendLine(CultureInfo.InvariantCulture,
            $"{summary.Runs.Count} runs, {summary.FailedRuns} failed, revision {summary.Revision ?? "unknown"}. " +
            $"Findings are triggers to investigate; see each run's review.md.");
        foreach (BotSummary bot in summary.Bots)
        {
            text.AppendLine();
            text.AppendLine(CultureInfo.InvariantCulture, $"## {bot.Bot} ({bot.Runs} runs)");
            text.AppendLine();
            text.AppendLine("| Check | Runs with findings | Assessed | Findings |");
            text.AppendLine("|---|---|---|---|");
            foreach (CheckRate check in bot.Checks.Where(check => check.RunsAssessed > 0))
            {
                text.AppendLine(CultureInfo.InvariantCulture,
                    $"| {check.Check} | {check.RunsWithFindings} | {check.RunsAssessed} | {check.Findings} |");
            }

            text.AppendLine();
            text.AppendLine("| Metric | Median | Worst |");
            text.AppendLine("|---|---|---|");
            foreach (MetricSummary metric in bot.Metrics)
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"| {metric.Metric} | {metric.Median:0.#} | {metric.Worst:0.#} |");
            }
        }

        if (summary.BaselinePath is not null)
        {
            text.AppendLine();
            text.AppendLine(CultureInfo.InvariantCulture, $"## Baseline comparison ({summary.BaselinePath})");
            text.AppendLine();
            text.AppendLine(summary.BaselineDifferences.Count == 0 ? "No changes." : "| Bot | Item | Baseline | Current | Regression |");
            if (summary.BaselineDifferences.Count > 0)
            {
                text.AppendLine("|---|---|---|---|---|");
            }

            foreach (BaselineDifference difference in summary.BaselineDifferences)
            {
                text.AppendLine(CultureInfo.InvariantCulture,
                    $"| {difference.Bot} | {difference.Item} | {difference.Baseline:0.###} | {difference.Current:0.###} | " +
                    $"{(difference.IsRegression ? "yes" : "no")} |");
            }
        }

        text.AppendLine();
        text.AppendLine("## Runs");
        text.AppendLine();
        text.AppendLine("| Run | Outcome | Ticks | Fired checks |");
        text.AppendLine("|---|---|---|---|");
        foreach (MatrixRunSummary run in summary.Runs)
        {
            string fired = run.Error is not null
                ? "error: " + run.Error.Replace("|", "\\|")
                : string.Join(", ", run.Players.SelectMany(player => player.Findings
                    .Select(entry => $"{entry.Key} {entry.Value}")));
            text.AppendLine(CultureInfo.InvariantCulture,
                $"| {run.RunId} | {run.Outcome ?? "-"} | {run.CompletedTicks} | {fired} |");
        }

        return text.ToString();
    }
}
