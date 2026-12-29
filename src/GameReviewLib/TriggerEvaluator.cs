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

using GameCoreLib.Enums;
using GameCoreLib.Production;
using GameRecordingLib;
using GameRecordingLib.Records;
using GameReviewLib.Triggers;

namespace GameReviewLib;

/// <summary>Evaluates review rules for each computer player in a recording.</summary>
public static class TriggerEvaluator
{
    /// <summary>The version of the review format.</summary>
    public const int FormatVersion = 1;

    private const string Core = "core";
    private const string Extended = "extended";

    /// <summary>Every check of the rules in their order; unimplemented checks explain why they are not assessed.</summary>
    private static readonly ReviewCheck[] Checks =
    [
        new("FirstIncome", "economy", Core, EconomyTriggers.FirstIncome),
        new("IncomeGap", "economy", Core, EconomyTriggers.IncomeGap),
        new("IdleSource", "economy", Core, EconomyTriggers.IdleSource),
        new("Route", "economy", Core, EconomyTriggers.Route),
        new("WastedTrip", "economy", Core, EconomyTriggers.WastedTrip),
        new("Expansion", "economy", Core, EconomyTriggers.Expansion),
        new("Spending", "economy", Core, EconomyTriggers.Spending),
        new("MilitaryVersusEconomy", "economy", Core, EconomyTriggers.MilitaryVersusEconomy),
        new("IdleProducer", "production", Core, ProductionTriggers.IdleProducer),
        new("Thrashing", "production", Core, ProductionTriggers.Thrashing),
        new("BuildTime", "production", Core, ProductionTriggers.BuildTime),
        NotImplemented("Composition", "production", Extended, "needs the enemy types the bot knew; not implemented yet"),
        new("Access", "camp", Core, CampTriggers.Access),
        new("TrafficDetour", "camp", Core, PlacementTriggers.TrafficDetour),
        new("Coverage", "camp", Core, CampTriggers.Coverage),
        new("DefenseGap", "camp", Core, PlacementTriggers.DefenseGap),
        new("ExtractorFlank", "camp", Core, PlacementTriggers.ExtractorFlank),
        new("CliffAdvantage", "camp", Core, PlacementTriggers.CliffAdvantage),
        new("AirDefense", "camp", Core, PlacementTriggers.AirDefense),
        new("RemoteAssets", "camp", Core, CampTriggers.RemoteAssets),
        new("Positions", "camp", Core, CampTriggers.Positions),
        NotImplemented("ArbitraryOrder", "consistency", Core,
            "needs a controlled run that changes only an irrelevant order"),
        new("ManagerDisagreement", "consistency", Core, ConsistencyTriggers.ManagerDisagreement),
        new("Oscillation", "consistency", Core, ConsistencyTriggers.Oscillation),
        new("Errors", "consistency", Core, ConsistencyTriggers.Errors),
        new("Outcome", "consistency", Core, ConsistencyTriggers.Outcome),
        new("Scouting", "information", Extended, InformationTriggers.Scouting),
        NotImplemented("Adaptation", "information", Extended, "not implemented yet"),
        NotImplemented("MapControl", "information", Extended, "not implemented yet"),
        NotImplemented("Visibility", "information", Extended, "not implemented yet"),
        NotImplemented("Response", "combat", Extended, "not implemented yet"),
        new("Trickling", "combat", Extended, CombatTriggers.Trickling),
        new("Trades", "combat", Extended, CombatTriggers.Trades),
        NotImplemented("Quality", "combat", Extended, "not implemented yet"),
        NotImplemented("Recovery", "combat", Extended, "not implemented yet"),
        new("Budgets", "combat", Extended, ConsistencyTriggers.Budgets),
    ];

    /// <summary>Gets the names of every check in their order.</summary>
    public static IReadOnlyList<string> CheckNames { get; } = Checks.Select(check => check.Name).ToArray();

    /// <summary>
    /// Reviews every computer player of a recording.
    /// </summary>
    /// <param name="recording">The recorded match.</param>
    /// <param name="thresholds">The trigger thresholds.</param>
    /// <returns>The review.</returns>
    public static ReviewReport Evaluate(MatchRecording recording, ReviewThresholds thresholds)
    {
        ArgumentNullException.ThrowIfNull(recording);
        ArgumentNullException.ThrowIfNull(thresholds);
        PlayerReview[] players = recording.Setup.Match.Players
            .Where(player => player.AiFactoryId is not null)
            .Select(player => Review(new ReviewContext(recording, player.PlayerId, thresholds)))
            .ToArray();
        string outcome = recording.Result is null
            ? "notCompleted"
            : RecordingJson.EnumName(recording.Result.Outcome);
        return new ReviewReport(FormatVersion, recording.Directory, recording.Setup.Match.MapName,
            recording.Setup.Match.RandomSeed, recording.Setup.Revision, outcome, recording.LastTick, players);
    }

    /// <summary>Runs every check for one player.</summary>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The player review.</returns>
    private static PlayerReview Review(ReviewContext context)
    {
        var results = new List<CheckResult>();
        var findings = new List<TriggerFinding>();
        foreach (ReviewCheck check in Checks)
        {
            CheckOutcome outcome = check.Evaluate(context);
            results.Add(new CheckResult(check.Name, check.Category, check.Level, outcome.NotAssessedReason is null,
                outcome.Findings.Count, outcome.NotAssessedReason));
            findings.AddRange(outcome.Findings);
        }

        return new PlayerReview(context.PlayerId, RecordingJson.EnumName(context.Player.Faction),
            context.Player.AiFactoryId, context.Player.AiConfigurationId, Measure(context), results,
            findings.OrderBy(finding => finding.Tick).ThenBy(finding => finding.Severity).ToArray());
    }

    /// <summary>Computes the key measurements of one player.</summary>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The metrics.</returns>
    private static PlayerMetrics Measure(ReviewContext context)
    {
        int player = context.PlayerId;
        PlayerSample? last = context.Samples.Count == 0 ? null : context.Samples[^1].Player;
        int[] deliveries = context.Events<OilDeliveredEvent>()
            .Where(delivery => delivery.Owner == player && delivery.Amount > 0)
            .Select(delivery => delivery.Tick)
            .ToArray();
        StructureStateChangedEvent[] finished = context.Events<StructureStateChangedEvent>()
            .Where(change => change.Owner == player && change.To == StructureState.Operational)
            .ToArray();
        long[] thinkTimes = context.Recording.AiLines.OfType<AiThinkLine>()
            .Where(think => think.PlayerId == player && think.Phase == GameCoreLib.Ai.AiThinkPhase.Think)
            .Select(think => think.ElapsedMicroseconds)
            .Order()
            .ToArray();
        var incomeByMinute = new SortedDictionary<int, long>();
        foreach (PlayerTick sample in context.Samples.Where(sample => sample.Tick > 0 && sample.Tick % 6000 == 0))
        {
            incomeByMinute[sample.Tick / 1200] = sample.Player.EarnedResources;
        }

        UnanswerableDamageTotals? damage = UnanswerableDamage.Measure(context);
        return new PlayerMetrics(
            finished.Where(change => ReviewContext.IsPowerStation(change.DefinitionId)).Select(change => (int?)change.Tick)
                .FirstOrDefault(),
            deliveries.Length == 0 ? null : deliveries.Min(),
            last?.EarnedResources ?? 0,
            Math.Round(EconomyTriggers.IncomePerMinute(context), 1),
            incomeByMinute,
            deliveries.Length,
            finished.Length,
            context.Events<ProductCompletedEvent>()
                .Where(product => product.Owner == player && UnitDefinitionCatalog.TryGet(product.DefinitionId, out _))
                .Sum(product => product.Count),
            last?.Kills ?? 0,
            last?.Losses ?? 0,
            context.Decisions().Count(),
            thinkTimes.Length == 0 ? null : thinkTimes[(int)Math.Ceiling(thinkTimes.Length * 0.95) - 1],
            context.Recording.Result?.AiFailures.Count(failure => failure.PlayerId == player) ?? 0,
            damage?.Dealt,
            damage?.DealtUnanswerable,
            damage?.Taken,
            damage?.TakenUnanswerable);
    }

    /// <summary>Creates a check that is reported as not assessed.</summary>
    /// <param name="name">The check name.</param>
    /// <param name="category">The section of the check.</param>
    /// <param name="level"><c>core</c> or <c>extended</c>.</param>
    /// <param name="reason">Why the check is not assessed.</param>
    /// <returns>The check.</returns>
    private static ReviewCheck NotImplemented(string name, string category, string level, string reason) =>
        new(name, category, level, _ => CheckOutcome.NotAssessed(reason));
}
