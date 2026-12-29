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

using GameCoreLib.Ai;
using GameCoreLib.Multiplayer.Lobby;
using GameRecordingLib.Records;
using Microsoft.Xna.Framework;

namespace GameReviewLib.Triggers;

/// <summary>The information and strategy checks.</summary>
internal static class InformationTriggers
{
    private const string Category = "information";

    /// <summary>One published status of an enemy start.</summary>
    /// <param name="Tick">The sampled tick.</param>
    /// <param name="PlayerId">The enemy player.</param>
    /// <param name="Tile">The start tile.</param>
    /// <param name="Status">The status: <c>Unknown</c>, <c>Occupied</c> or <c>Empty</c>.</param>
    /// <param name="LastSeenTick">The tick the start was last seen, or <see langword="null"/>.</param>
    private sealed record StartStatus(int Tick, int PlayerId, Point Tile, string Status, int? LastSeenTick);

    /// <summary>
    /// Fires when an enemy start is still unknown after <see cref="ReviewThresholds.ScoutingUnknownTicks"/>, and when
    /// the bot approves an attack near an enemy start that it last saw more than
    /// <see cref="ReviewThresholds.ScoutingStaleTicks"/> before.
    /// </summary>
    /// <remarks>
    /// The check reads the enemy start status a bot publishes as <c>WorldModel</c> entry <c>EnemyStart</c> and Argon's
    /// <c>ApproveAttack</c> decisions. Without fog of war every start is visible, so the check does not run.
    /// </remarks>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The outcome.</returns>
    internal static CheckOutcome Scouting(ReviewContext context)
    {
        if (context.Recording.Setup.Match.FogOfWarMode == MultiplayerFogOfWarMode.Off)
        {
            return CheckOutcome.NotAssessed("without fog of war every enemy start is visible");
        }

        StartStatus[] statuses = [.. ReadStarts(context)];
        if (statuses.Length == 0)
        {
            return CheckOutcome.NotAssessed("the bot publishes no enemy start status");
        }

        ReviewThresholds thresholds = context.Thresholds;
        var findings = new List<TriggerFinding>();
        foreach (IGrouping<int, StartStatus> start in statuses.GroupBy(status => status.PlayerId).OrderBy(group => group.Key))
        {
            int? knownTick = start.FirstOrDefault(status => status.Status != "Unknown")?.Tick;
            int end = knownTick ?? context.LastTick;
            if (end <= thresholds.ScoutingUnknownTicks)
            {
                continue;
            }

            Point tile = start.First().Tile;
            findings.Add(context.Finding("Scouting", Category,
                end >= thresholds.ScoutingMajorUnknownTicks ? TriggerSeverity.Major : TriggerSeverity.Minor,
                thresholds.ScoutingUnknownTicks, knownTick,
                knownTick is null
                    ? $"The start of player {start.Key} at {EconomyTriggers.Format(tile)} was still unknown at the end."
                    : $"The start of player {start.Key} at {EconomyTriggers.Format(tile)} was unknown until " +
                      $"{ReviewContext.Time(end)}.",
                new()
                {
                    ["enemyPlayerId"] = start.Key,
                    ["start"] = tile,
                    ["knownTick"] = knownTick,
                }));
        }

        foreach (AiDecisionLine approval in context.Decisions().Where(decision => decision.Decision == "ApproveAttack"))
        {
            if (RecordedValues.GetTile(approval.Values, "target") is not Point target ||
                statuses.Where(status => status.Tick <= approval.Tick &&
                        ReviewContext.Distance(status.Tile, target) <= thresholds.ScoutingStartRadiusTiles)
                    .LastOrDefault() is not { } status)
            {
                continue;
            }

            int age = approval.Tick - (status.LastSeenTick ?? 0);
            if (age <= thresholds.ScoutingStaleTicks)
            {
                continue;
            }

            findings.Add(context.Finding("Scouting", Category, TriggerSeverity.Minor, approval.Tick, null,
                $"An attack on {EconomyTriggers.Format(target)} was approved with the start of player " +
                $"{status.PlayerId} last seen {ReviewContext.Time(age)} before.", new()
                {
                    ["target"] = target,
                    ["enemyPlayerId"] = status.PlayerId,
                    ["lastSeenTick"] = status.LastSeenTick,
                    ["ageTicks"] = age,
                }));
        }

        return CheckOutcome.Assessed(findings);
    }

    /// <summary>Reads the enemy start statuses the player published, in sample order.</summary>
    private static IEnumerable<StartStatus> ReadStarts(ReviewContext context)
    {
        foreach (TimeSeriesSample sample in context.Recording.Samples)
        {
            foreach (AiStateEntry entry in sample.Ai.Where(state => state.PlayerId == context.PlayerId)
                         .SelectMany(state => state.Entries)
                         .Where(entry => entry.Source == "WorldModel" && entry.Name == "EnemyStart"))
            {
                if (RecordedValues.GetNumber(entry.Values, "playerId") is double playerId &&
                    RecordedValues.GetTile(entry.Values, "tile") is Point tile &&
                    RecordedValues.GetString(entry.Values, "status") is string status)
                {
                    double? lastSeen = RecordedValues.GetNumber(entry.Values, "lastSeenTick");
                    yield return new StartStatus(sample.Tick, (int)playerId, tile, status, (int?)lastSeen);
                }
            }
        }
    }
}
