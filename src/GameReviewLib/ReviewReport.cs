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

namespace GameReviewLib;

/// <summary>The trigger review of one recorded match, the content of <c>review.json</c>.</summary>
/// <param name="FormatVersion">The version of the review format.</param>
/// <param name="RecordingDirectory">The reviewed recording.</param>
/// <param name="MapName">The map of the match.</param>
/// <param name="RandomSeed">The match seed.</param>
/// <param name="Revision">The source revision of the recording, when known.</param>
/// <param name="Outcome">Whether the match was decided, undecided, or not completed.</param>
/// <param name="CompletedTicks">The last recorded tick.</param>
/// <param name="Players">The review of every computer player.</param>
public sealed record ReviewReport(
    int FormatVersion,
    string RecordingDirectory,
    string MapName,
    int RandomSeed,
    string? Revision,
    string Outcome,
    int CompletedTicks,
    IReadOnlyList<PlayerReview> Players);

/// <summary>The review of one computer player.</summary>
/// <param name="Checks">Every check with whether it was assessed and how often it fired.</param>
/// <param name="Findings">The fired triggers, ordered by tick.</param>
public sealed record PlayerReview(
    int PlayerId,
    string Faction,
    string? AiFactoryId,
    string? AiConfigurationId,
    PlayerMetrics Metrics,
    IReadOnlyList<CheckResult> Checks,
    IReadOnlyList<TriggerFinding> Findings);

/// <summary>The result of one check for one player.</summary>
/// <param name="Check">The review check name.</param>
/// <param name="Category">The section of the check.</param>
/// <param name="Level"><c>core</c> or <c>extended</c>.</param>
/// <param name="Assessed">Whether the recording allowed the check to run.</param>
/// <param name="Findings">How often the check fired.</param>
/// <param name="NotAssessedReason">Why the check could not run, when it did not.</param>
public sealed record CheckResult(string Check, string Category, string Level, bool Assessed, int Findings,
    string? NotAssessedReason);

/// <summary>The key measurements of one player, for summaries and comparisons.</summary>
/// <param name="FirstPowerStationTick">The tick the first power station became operational.</param>
/// <param name="FirstDeliveryTick">The tick of the first oil delivery.</param>
/// <param name="TotalIncome">The income of the whole match.</param>
/// <param name="IncomePerMinute">The average income per minute of game time.</param>
/// <param name="IncomeByMinute">The total income after every fifth minute.</param>
/// <param name="Deliveries">The number of oil deliveries.</param>
/// <param name="StructuresCompleted">The structures that became operational.</param>
/// <param name="UnitsProduced">The units that production finished.</param>
/// <param name="ThinkMicrosecondsP95">The 95th percentile of the AI call duration; machine-dependent.</param>
/// <param name="DamageDealt">The damage dealt to enemies, when the recording has the tiles of the damage.</param>
/// <param name="UnanswerableDamageDealt">The part of it dealt from tiles the target could not shoot back to.</param>
/// <param name="DamageTaken">The damage taken from enemies, when the recording has the tiles of the damage.</param>
/// <param name="UnanswerableDamageTaken">The part of it taken from tiles the player could not shoot back to.</param>
public sealed record PlayerMetrics(
    int? FirstPowerStationTick,
    int? FirstDeliveryTick,
    long TotalIncome,
    double IncomePerMinute,
    IReadOnlyDictionary<int, long> IncomeByMinute,
    int Deliveries,
    int StructuresCompleted,
    int UnitsProduced,
    int Kills,
    int Losses,
    int AiDecisions,
    long? ThinkMicrosecondsP95,
    int AiFailures,
    long? DamageDealt = null,
    long? UnanswerableDamageDealt = null,
    long? DamageTaken = null,
    long? UnanswerableDamageTaken = null);
