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
using GameRecordingLib;

namespace GameReviewLib;

/// <summary>Writes a review as <c>review.json</c> and <c>review.md</c>.</summary>
public static class ReviewReportWriter
{
    /// <summary>Writes both files into a directory.</summary>
    /// <param name="directory">The target directory, usually the recording directory.</param>
    /// <param name="report">The review.</param>
    public static void Write(string directory, ReviewReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        File.WriteAllText(Path.Combine(directory, "review.json"), RecordingJson.Serialize(report));
        File.WriteAllText(Path.Combine(directory, "review.md"), ToMarkdown(report));
    }

    /// <summary>Formats a review for people and AI reviewers.</summary>
    /// <param name="report">The review.</param>
    /// <returns>The Markdown text.</returns>
    public static string ToMarkdown(ReviewReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"# Review: {report.MapName}, seed {report.RandomSeed}");
        text.AppendLine();
        text.AppendLine(CultureInfo.InvariantCulture,
            $"Outcome {report.Outcome} after {report.CompletedTicks} ticks ({ReviewContext.Time(report.CompletedTicks)}), " +
            $"revision {report.Revision ?? "unknown"}. Findings are triggers to investigate, not verdicts; " +
            $"severities are preliminary.");
        foreach (PlayerReview player in report.Players)
        {
            AppendPlayer(text, player);
        }

        return text.ToString();
    }

    /// <summary>Appends the section of one player.</summary>
    /// <param name="text">The text being built.</param>
    /// <param name="player">The player review.</param>
    private static void AppendPlayer(StringBuilder text, PlayerReview player)
    {
        PlayerMetrics metrics = player.Metrics;
        text.AppendLine();
        text.AppendLine(CultureInfo.InvariantCulture,
            $"## Player {player.PlayerId}: {player.AiFactoryId}/{player.AiConfigurationId ?? "default"}, {player.Faction}");
        text.AppendLine();
        text.AppendLine(CultureInfo.InvariantCulture,
            $"First power station {FormatTick(metrics.FirstPowerStationTick)}, first delivery " +
            $"{FormatTick(metrics.FirstDeliveryTick)}, income {metrics.TotalIncome} ({metrics.IncomePerMinute:F0}/min), " +
            $"{metrics.Deliveries} deliveries, {metrics.StructuresCompleted} structures, {metrics.UnitsProduced} units, " +
            $"{metrics.Kills} kills, {metrics.Losses} losses, {metrics.AiDecisions} explained decisions, " +
            $"{metrics.AiFailures} AI failures.");
        text.AppendLine();
        if (player.Findings.Count == 0)
        {
            text.AppendLine("No trigger fired.");
        }
        else
        {
            text.AppendLine("| Severity | Check | Time | Summary |");
            text.AppendLine("|---|---|---|---|");
            foreach (TriggerFinding finding in player.Findings)
            {
                string time = ReviewContext.Time(finding.Tick) +
                    (finding.EndTick is int end && end != finding.Tick ? $"–{ReviewContext.Time(end)}" : string.Empty);
                text.AppendLine(CultureInfo.InvariantCulture,
                    $"| {finding.Severity} | {finding.Check} | {time} | {finding.Summary.Replace("|", "\\|")} |");
            }
        }

        CheckResult[] notAssessed = player.Checks.Where(check => !check.Assessed).ToArray();
        if (notAssessed.Length > 0)
        {
            text.AppendLine();
            text.AppendLine("Not assessed: " + string.Join("; ", notAssessed
                .Select(check => $"{check.Check} ({check.Level}, {check.NotAssessedReason})")) + ".");
        }
    }

    /// <summary>Formats an optional tick as game time.</summary>
    /// <param name="tick">The tick.</param>
    /// <returns>The time, or <c>never</c>.</returns>
    private static string FormatTick(int? tick) => tick is int value ? ReviewContext.Time(value) : "never";
}
