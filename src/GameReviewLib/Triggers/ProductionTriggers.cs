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
using GameRecordingLib.Records;

namespace GameReviewLib.Triggers;

/// <summary>The production checks.</summary>
internal static class ProductionTriggers
{
    private const string Category = "production";

    /// <summary>Fires when a producer stays idle for long while its cheapest product is affordable.</summary>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The outcome.</returns>
    internal static CheckOutcome IdleProducer(ReviewContext context)
    {
        var findings = new List<TriggerFinding>();
        var idleSince = new Dictionary<Guid, (int Tick, ProducerSample Producer, int Resources)>();
        foreach (PlayerTick sample in context.Samples)
        {
            var idleNow = new HashSet<Guid>();
            foreach (ProducerSample producer in sample.Player.Producers)
            {
                int? cost = context.CheapestProductCost(producer.DefinitionId);
                if (!producer.Busy && cost is int price && sample.Player.Resources >= price)
                {
                    idleNow.Add(producer.Id);
                    idleSince.TryAdd(producer.Id, (sample.Tick, producer, sample.Player.Resources));
                }
            }

            foreach (Guid ended in idleSince.Keys.Where(id => !idleNow.Contains(id)).ToArray())
            {
                AddIdleProducer(context, findings, idleSince[ended], sample.Tick, isOpen: false);
                idleSince.Remove(ended);
            }
        }

        foreach (var open in idleSince.Values)
        {
            AddIdleProducer(context, findings, open, context.LastTick, isOpen: true);
        }

        return CheckOutcome.Assessed(findings.OrderBy(finding => finding.Tick));
    }

    /// <summary>Fires when the same product is ordered and cancelled again and again at one producer.</summary>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The outcome.</returns>
    internal static CheckOutcome Thrashing(ReviewContext context)
    {
        Dictionary<Guid, OrderCreatedEvent> created = context.Events<OrderCreatedEvent>()
            .Where(order => order.Owner == context.PlayerId)
            .ToDictionary(order => order.OrderId);
        ReviewThresholds thresholds = context.Thresholds;
        var findings = new List<TriggerFinding>();
        foreach (var group in context.Events<OrderRemovedEvent>()
            .Where(removal => removal.Reason == "cancelled" && created.ContainsKey(removal.OrderId))
            .GroupBy(removal => (created[removal.OrderId].ProducerId, removal.DefinitionId)))
        {
            int[] ticks = group.Select(removal => removal.Tick).Order().ToArray();
            int burst = Enumerable.Range(0, ticks.Length).FirstOrDefault(index => ticks.Count(tick =>
                tick >= ticks[index] && tick < ticks[index] + thresholds.ThrashWindowTicks) >= thresholds.ThrashCount, -1);
            if (burst < 0)
            {
                continue;
            }

            string name = group.First().Name ?? $"definition {group.Key.DefinitionId}";
            findings.Add(context.Finding("Thrashing", Category, TriggerSeverity.Minor, ticks[burst], null,
                $"{name} was ordered and cancelled {ticks.Length} times at one producer, at least " +
                $"{thresholds.ThrashCount} times within {thresholds.ThrashWindowTicks} ticks.", new()
                {
                    ["producerId"] = group.Key.ProducerId,
                    ["definitionId"] = group.Key.DefinitionId,
                    ["cancellations"] = ticks.Length,
                }));
        }

        return CheckOutcome.Assessed(findings.OrderBy(finding => finding.Tick));
    }

    /// <summary>
    /// Fires when a building takes much longer than its nominal build time; the first power station is
    /// covered by the first-income check.
    /// </summary>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The outcome.</returns>
    internal static CheckOutcome BuildTime(ReviewContext context)
    {
        Dictionary<Guid, int> operational = context.Events<StructureStateChangedEvent>()
            .Where(change => change.Owner == context.PlayerId && change.To == StructureState.Operational)
            .GroupBy(change => change.Id)
            .ToDictionary(group => group.Key, group => group.First().Tick);
        EntityCreatedEvent[] structures = context.Events<EntityCreatedEvent>()
            .Where(created => created.Owner == context.PlayerId && context.NominalBuildTicks(created.DefinitionId) > 0)
            .ToArray();
        Guid? firstPowerStation = structures
            .FirstOrDefault(created => ReviewContext.IsPowerStation(created.DefinitionId))?.Id;
        var findings = new List<TriggerFinding>();
        foreach (EntityCreatedEvent structure in structures.Where(created => created.Id != firstPowerStation))
        {
            int nominal = context.NominalBuildTicks(structure.DefinitionId)!.Value;
            bool isDone = operational.TryGetValue(structure.Id, out int done);
            int buildTicks = (isDone ? done : context.LastTick) - structure.Tick;
            if (buildTicks <= context.Thresholds.BuildTimeFactor * nominal)
            {
                continue;
            }

            string name = structure.Name ?? $"definition {structure.DefinitionId}";
            findings.Add(context.Finding("BuildTime", Category, TriggerSeverity.Minor, structure.Tick,
                isDone ? done : null,
                $"{name} at {EconomyTriggers.Format(structure.Tile)} " +
                (isDone ? $"needed {buildTicks} ticks" : $"was unfinished after {buildTicks} ticks") +
                $" instead of {nominal} ({(double)buildTicks / nominal:F2}×).", new()
                {
                    ["structureId"] = structure.Id,
                    ["definitionId"] = structure.DefinitionId,
                    ["buildTicks"] = buildTicks,
                    ["nominalTicks"] = nominal,
                    ["finished"] = isDone,
                }));
        }

        return CheckOutcome.Assessed(findings);
    }

    /// <summary>Records one idle span of a producer when it lasted long enough.</summary>
    /// <param name="context">The reviewed player.</param>
    /// <param name="findings">The findings list.</param>
    /// <param name="idle">The start of the span, the producer, and the resources at that time.</param>
    /// <param name="end">The tick that ended the span.</param>
    /// <param name="isOpen">Whether the span lasts until the end of the recording.</param>
    private static void AddIdleProducer(ReviewContext context, List<TriggerFinding> findings,
        (int Tick, ProducerSample Producer, int Resources) idle, int end, bool isOpen)
    {
        int ticks = end - idle.Tick;
        if (ticks < context.Thresholds.IdleProducerTicks)
        {
            return;
        }

        string name = idle.Producer.Name ?? $"definition {idle.Producer.DefinitionId}";
        findings.Add(context.Finding("IdleProducer", Category, TriggerSeverity.Minor, idle.Tick, isOpen ? null : end,
            $"{name} was idle from {ReviewContext.Time(idle.Tick)} for {ticks} ticks with {idle.Resources} resources " +
            "at the start.", new()
            {
                ["producerId"] = idle.Producer.Id,
                ["definitionId"] = idle.Producer.DefinitionId,
                ["idleTicks"] = ticks,
                ["resourcesAtStart"] = idle.Resources,
            }));
    }
}
