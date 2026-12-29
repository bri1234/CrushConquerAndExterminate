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
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameRecordingLib.Records;
using Microsoft.Xna.Framework;

namespace GameReviewLib.Triggers;

/// <summary>The consistency and robustness checks.</summary>
internal static class ConsistencyTriggers
{
    private const string Category = "consistency";

    /// <summary>
    /// Fires when a mobile extractor deploys at another source than the one that justified ordering it.
    /// </summary>
    /// <remarks>
    /// The check reads the decision names Argon records: <c>RequestProduction</c> with an
    /// <c>expansionSourceId</c>, followed by <c>SelectOilSource</c>.
    /// </remarks>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The outcome.</returns>
    internal static CheckOutcome ManagerDisagreement(ReviewContext context)
    {
        AiDecisionLine[] decisions = context.Decisions().ToArray();
        if (decisions.Length == 0)
        {
            return CheckOutcome.NotAssessed("the bot explains no decisions");
        }

        var findings = new List<TriggerFinding>();
        foreach (AiDecisionLine request in decisions.Where(decision => decision.Decision == "RequestProduction" &&
            GetString(decision, "expansionSourceId") is not null))
        {
            string reason = GetString(request, "expansionSourceId")!;
            AiDecisionLine? selection = decisions.FirstOrDefault(decision => decision.Tick >= request.Tick &&
                decision.Decision == "SelectOilSource");
            if (selection?.TargetId is not Guid chosen || chosen.ToString() == reason)
            {
                continue;
            }

            Point? reasonTile = GetTile(request, "expansionSource");
            Point? chosenTile = GetTile(selection, "tile");
            findings.Add(context.Finding("ManagerDisagreement", Category, TriggerSeverity.Major, request.Tick,
                selection.Tick,
                $"{request.Source} ordered a mobile extractor for the source at {FormatTile(reasonTile)} " +
                $"(route cost {GetNumber(request, "expansionTankerRouteCost")}), but {selection.Source} sent it to " +
                $"{FormatTile(chosenTile)} (route cost {GetNumber(selection, "tankerRouteCost")}).", new()
                {
                    ["requestId"] = request.SubjectId,
                    ["reasonSourceId"] = reason,
                    ["reasonSource"] = reasonTile,
                    ["reasonRouteCost"] = GetNumber(request, "expansionTankerRouteCost"),
                    ["chosenSourceId"] = chosen,
                    ["chosenSource"] = chosenTile,
                    ["chosenRouteCost"] = GetNumber(selection, "tankerRouteCost"),
                }));
        }

        return CheckOutcome.Assessed(findings);
    }

    /// <summary>Fires when a tanker keeps returning to extractors it just left.</summary>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The outcome.</returns>
    internal static CheckOutcome Oscillation(ReviewContext context)
    {
        ReviewThresholds thresholds = context.Thresholds;
        var findings = new List<TriggerFinding>();
        foreach (IGrouping<Guid, TankerAssignedEvent> tanker in EconomyTriggers.ExtractorChanges(context)
            .GroupBy(change => change.Id))
        {
            TankerAssignedEvent[] changes = tanker.ToArray();
            int[] returns = changes
                .Where(change => changes.Any(earlier => earlier.Tick < change.Tick &&
                    earlier.Tick >= change.Tick - thresholds.OscillationWindowTicks &&
                    earlier.PreviousExtractorId == change.ExtractorId))
                .Select(change => change.Tick)
                .ToArray();
            if (returns.Length < thresholds.OscillationReturns)
            {
                continue;
            }

            findings.Add(context.Finding("Oscillation", Category, TriggerSeverity.Minor, returns[0], returns[^1],
                $"A tanker returned {returns.Length} times to an extractor it had left shortly before.", new()
                {
                    ["tankerId"] = tanker.Key,
                    ["returns"] = returns.Length,
                }));
        }

        return CheckOutcome.Assessed(findings);
    }

    /// <summary>
    /// Fires for contained AI failures, a disabled player, and spans without any progress.
    /// </summary>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The outcome.</returns>
    internal static CheckOutcome Errors(ReviewContext context)
    {
        var findings = new List<TriggerFinding>();
        if (context.Recording.Result is { } result)
        {
            HeadlessAiFailure[] failures = result.AiFailures.Where(failure => failure.PlayerId == context.PlayerId).ToArray();
            if (failures.Length > 0)
            {
                findings.Add(context.Finding("Errors", Category, TriggerSeverity.Critical, failures[0].Tick, null,
                    $"The AI failed {failures.Length} time(s); first {failures[0].ExceptionType}: {failures[0].Message}",
                    new()
                    {
                        ["failures"] = failures.Length,
                        ["disabled"] = result.DisabledPlayerIds.Contains(context.PlayerId),
                    }));
            }
        }

        int end = context.Samples.FirstOrDefault(sample => sample.Player.IsEliminated)?.Tick ?? context.LastTick;
        int[] progress = ProgressTicks(context).Where(tick => tick <= end).Append(0).Append(end).Order().ToArray();
        foreach ((int from, int to) in progress.Zip(progress.Skip(1)))
        {
            if (to - from >= context.Thresholds.StallTicks)
            {
                findings.Add(context.Finding("Errors", Category, TriggerSeverity.Major, from, to,
                    $"No progress (no delivery, completed product, finished structure, or new entity) from " +
                    $"{ReviewContext.Time(from)} to {ReviewContext.Time(to)}.", new() { ["stallTicks"] = to - from }));
            }
        }

        return CheckOutcome.Assessed(findings.OrderBy(finding => finding.Tick));
    }

    /// <summary>
    /// Fires when the bot needs much longer than the reference time to defeat passive opponents.
    /// </summary>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The outcome.</returns>
    internal static CheckOutcome Outcome(ReviewContext context)
    {
        bool passiveOpponents = context.Recording.Setup.Match.Players
            .Where(player => player.TeamId != context.Player.TeamId)
            .All(player => player.AiFactoryId is null);
        if (!passiveOpponents)
        {
            return CheckOutcome.NotAssessed("the opponents are not passive");
        }

        if (context.Thresholds.ReferenceVictoryTicks is not int reference)
        {
            return CheckOutcome.NotAssessed("no reference victory time is configured");
        }

        if (context.Recording.Result is not { } result)
        {
            return CheckOutcome.NotAssessed("the recording was not completed");
        }

        int limit = (int)(context.Thresholds.VictoryFactor * reference);
        bool won = result.Outcome == HeadlessMatchOutcome.Decided && result.WinningPlayerIds.Contains(context.PlayerId);
        if (won && result.CompletedTicks <= limit)
        {
            return CheckOutcome.Assessed([]);
        }

        if (!won && result.CompletedTicks < limit)
        {
            return CheckOutcome.NotAssessed($"the recording ends at tick {result.CompletedTicks}, before the limit {limit}");
        }

        return CheckOutcome.Assessed(
        [
            context.Finding("Outcome", Category, TriggerSeverity.Major, limit, null,
                won
                    ? $"Defeating the passive opponents took {result.CompletedTicks} ticks, more than {limit}."
                    : $"The passive opponents were not defeated within {limit} ticks.", new()
                {
                    ["completedTicks"] = result.CompletedTicks,
                    ["limitTicks"] = limit,
                    ["won"] = won,
                }),
        ]);
    }

    /// <summary>Fires when decisions ran out of their command budget.</summary>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The outcome.</returns>
    internal static CheckOutcome Budgets(ReviewContext context)
    {
        AiThinkLine[] thinks = context.Recording.AiLines.OfType<AiThinkLine>()
            .Where(think => think.PlayerId == context.PlayerId)
            .ToArray();
        if (thinks.Length == 0)
        {
            return CheckOutcome.NotAssessed("the recording has no AI measurements");
        }

        AiThinkLine[] exhausted = thinks.Where(think => think.BudgetExhaustedCommands > 0).ToArray();
        if (exhausted.Length == 0)
        {
            return CheckOutcome.Assessed([]);
        }

        return CheckOutcome.Assessed(
        [
            context.Finding("Budgets", Category, TriggerSeverity.Minor, exhausted[0].Tick, exhausted[^1].Tick,
                $"{exhausted.Length} of {thinks.Length} decisions ran out of their command budget; " +
                $"{exhausted.Sum(think => think.BudgetExhaustedCommands)} commands were refused.", new()
                {
                    ["decisions"] = exhausted.Length,
                    ["refusedCommands"] = exhausted.Sum(think => think.BudgetExhaustedCommands),
                }),
        ]);
    }

    /// <summary>Gets the ticks at which the player made visible progress.</summary>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The progress ticks.</returns>
    private static IEnumerable<int> ProgressTicks(ReviewContext context)
    {
        int player = context.PlayerId;
        return context.Events<OilDeliveredEvent>().Where(item => item.Owner == player).Select(item => item.Tick)
            .Concat(context.Events<ProductCompletedEvent>().Where(item => item.Owner == player).Select(item => item.Tick))
            .Concat(context.Events<EntityCreatedEvent>().Where(item => item.Owner == player).Select(item => item.Tick))
            .Concat(context.Events<StructureStateChangedEvent>()
                .Where(item => item.Owner == player && item.To == StructureState.Operational)
                .Select(item => item.Tick));
    }

    /// <summary>Reads a text value of a decision.</summary>
    private static string? GetString(AiDecisionLine decision, string key) => RecordedValues.GetString(decision.Values, key);

    /// <summary>Reads a numeric value of a decision.</summary>
    private static double? GetNumber(AiDecisionLine decision, string key) => RecordedValues.GetNumber(decision.Values, key);

    /// <summary>Reads a tile value of a decision.</summary>
    private static Point? GetTile(AiDecisionLine decision, string key) => RecordedValues.GetTile(decision.Values, key);

    /// <summary>Formats an optional tile.</summary>
    private static string FormatTile(Point? tile) => RecordedValues.FormatTile(tile);
}
