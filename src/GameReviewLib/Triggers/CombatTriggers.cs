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
using GameCoreLib.Production;
using GameRecordingLib.Records;

namespace GameReviewLib.Triggers;

/// <summary>The combat checks.</summary>
/// <remarks>
/// Both checks read the squad of a bot that explains every change of its state with the squad's members, as Argon's
/// <c>CombatManager</c> does with <c>SquadState</c>; the departure from <c>Gathering</c> to <c>Advancing</c> starts a
/// self-started engagement, and the return to <c>Gathering</c> ends it.
/// </remarks>
internal static class CombatTriggers
{
    private const string Category = "combat";

    /// <summary>The value of a structure that cannot be produced, such as a deployed headquarters.</summary>
    private const int UnpricedStructureValue = 1000;

    /// <summary>One change of the squad's state.</summary>
    /// <param name="Tick">The tick of the change.</param>
    /// <param name="From">The previous state.</param>
    /// <param name="To">The new state.</param>
    /// <param name="Members">The members after the change.</param>
    /// <param name="OwnPower">The squad's strength.</param>
    /// <param name="EnemyPower">The strength of the enemies around it.</param>
    private sealed record SquadChange(int Tick, string From, string To, IReadOnlyList<Guid> Members, double OwnPower,
        double EnemyPower);

    /// <summary>
    /// Fires when the members of a squad reach a fight against a stronger force spread over more than
    /// <see cref="ReviewThresholds.TricklingSpreadTicks"/>.
    /// </summary>
    /// <remarks>
    /// A member arrives with its first damage dealt to or taken from an enemy within
    /// <see cref="ReviewThresholds.TricklingWindowTicks"/> after the squad began to fight, before its next state change.
    /// The force is stronger when the enemy's strength exceeds the squad's at the start of the fight or in a sample
    /// of the bot's published combat state during it. The finding is major when more than half of the members that
    /// arrived were destroyed within the window.
    /// </remarks>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The outcome.</returns>
    internal static CheckOutcome Trickling(ReviewContext context)
    {
        SquadChange[] changes = [.. ReadSquadChanges(context)];
        if (changes.Length == 0)
        {
            return CheckOutcome.NotAssessed("the bot explains no squad states with their members");
        }

        ReviewThresholds thresholds = context.Thresholds;
        DamageEvent[] damage = [.. context.Events<DamageEvent>()];
        DestroyedEvent[] destroyed = [.. context.Events<DestroyedEvent>()];
        var findings = new List<TriggerFinding>();
        for (int index = 0; index < changes.Length; index++)
        {
            SquadChange fight = changes[index];
            if (fight.To != "Fighting" || fight.Members.Count < 2)
            {
                continue;
            }

            int end = Math.Min(fight.Tick + thresholds.TricklingWindowTicks,
                index + 1 < changes.Length ? changes[index + 1].Tick : context.LastTick);
            var members = fight.Members.ToHashSet();
            var arrivals = new Dictionary<Guid, int>();
            foreach (DamageEvent hit in damage.Where(hit => hit.FirstTick >= fight.Tick && hit.FirstTick <= end))
            {
                if (hit.AttackerId is Guid attacker && members.Contains(attacker) &&
                    context.EnemyPlayerIds.Contains(hit.TargetOwner))
                {
                    arrivals[attacker] = Math.Min(arrivals.GetValueOrDefault(attacker, int.MaxValue), hit.FirstTick);
                }

                if (members.Contains(hit.TargetId) && hit.AttackerOwner is int owner &&
                    context.EnemyPlayerIds.Contains(owner))
                {
                    arrivals[hit.TargetId] = Math.Min(arrivals.GetValueOrDefault(hit.TargetId, int.MaxValue),
                        hit.FirstTick);
                }
            }

            int spread = arrivals.Count < 2 ? 0 : arrivals.Values.Max() - arrivals.Values.Min();
            if (spread <= thresholds.TricklingSpreadTicks || !IsStronger(context, fight, end))
            {
                continue;
            }

            int lost = destroyed.Count(item => arrivals.ContainsKey(item.Id) && item.Tick >= fight.Tick &&
                item.Tick <= end);
            findings.Add(context.Finding("Trickling", Category,
                lost * 2 > arrivals.Count ? TriggerSeverity.Major : TriggerSeverity.Minor, fight.Tick, end,
                $"{arrivals.Count} of {fight.Members.Count} squad members reached a stronger force spread over " +
                $"{spread / 20.0:0.#} s; {lost} of them were destroyed.", new()
                {
                    ["members"] = fight.Members.Count,
                    ["arrived"] = arrivals.Count,
                    ["spreadTicks"] = spread,
                    ["lost"] = lost,
                    ["ownPower"] = fight.OwnPower,
                    ["enemyPower"] = fight.EnemyPower,
                }));
        }

        return CheckOutcome.Assessed(findings);
    }

    /// <summary>
    /// Fires when a squad loses more than <see cref="ReviewThresholds.TradesLossFactor"/> times the value it destroys
    /// between its departure and its return.
    /// </summary>
    /// <remarks>
    /// The squad's losses are its members destroyed during the sortie, the enemy's losses everything of an enemy a
    /// member destroyed; both are valued at their price. The finding is major when the squad lost at least
    /// <see cref="ReviewThresholds.TradesMajorLossShare"/> of the value it departed with.
    /// </remarks>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The outcome.</returns>
    internal static CheckOutcome Trades(ReviewContext context)
    {
        SquadChange[] changes = [.. ReadSquadChanges(context)];
        if (changes.Length == 0)
        {
            return CheckOutcome.NotAssessed("the bot explains no squad states with their members");
        }

        ReviewThresholds thresholds = context.Thresholds;
        DestroyedEvent[] destroyed = [.. context.Events<DestroyedEvent>()];
        Dictionary<Guid, int> definitions = Definitions(context);
        var findings = new List<TriggerFinding>();
        for (int index = 0; index < changes.Length; index++)
        {
            SquadChange departure = changes[index];
            if (departure.From != "Gathering" || departure.To != "Advancing")
            {
                continue;
            }

            int end = changes.Skip(index + 1).FirstOrDefault(change => change.To == "Gathering")?.Tick ??
                context.LastTick;
            var members = departure.Members.ToHashSet();
            DestroyedEvent[] during = [.. destroyed.Where(item => item.Tick >= departure.Tick && item.Tick <= end)];
            int ownLost = during.Where(item => members.Contains(item.Id)).Sum(Value);
            int enemyLost = during.Where(item => item.KillerId is Guid killer && members.Contains(killer) &&
                context.EnemyPlayerIds.Contains(item.Owner)).Sum(Value);
            if (ownLost == 0 || ownLost <= thresholds.TradesLossFactor * enemyLost)
            {
                continue;
            }

            int squadValue = departure.Members.Sum(member => definitions.TryGetValue(member, out int definitionId)
                ? Price(definitionId, isStructure: false)
                : 0);
            findings.Add(context.Finding("Trades", Category,
                ownLost >= thresholds.TradesMajorLossShare * squadValue ? TriggerSeverity.Major : TriggerSeverity.Minor,
                departure.Tick, end,
                $"A sortie of {departure.Members.Count} units worth {squadValue} lost {ownLost} and destroyed " +
                $"{enemyLost} of the enemy's value.", new()
                {
                    ["members"] = departure.Members.Count,
                    ["squadValue"] = squadValue,
                    ["ownLost"] = ownLost,
                    ["enemyLost"] = enemyLost,
                }));
        }

        return CheckOutcome.Assessed(findings);
    }

    /// <summary>Reads the squad's state changes that name their members.</summary>
    private static IEnumerable<SquadChange> ReadSquadChanges(ReviewContext context)
    {
        foreach (AiDecisionLine decision in context.Decisions().Where(decision => decision.Decision == "SquadState"))
        {
            if (RecordedValues.GetString(decision.Values, "from") is string from &&
                RecordedValues.GetString(decision.Values, "to") is string to &&
                RecordedValues.GetIds(decision.Values, "memberIds") is { } members)
            {
                yield return new SquadChange(decision.Tick, from, to, members,
                    RecordedValues.GetNumber(decision.Values, "ownPower") ?? 0,
                    RecordedValues.GetNumber(decision.Values, "enemyPower") ?? 0);
            }
        }
    }

    /// <summary>Checks whether the enemy is stronger than the squad at the start of the fight or during it.</summary>
    private static bool IsStronger(ReviewContext context, SquadChange fight, int end)
    {
        if (fight.EnemyPower > fight.OwnPower)
        {
            return true;
        }

        return context.Recording.Samples
            .Where(sample => sample.Tick >= fight.Tick && sample.Tick <= end)
            .SelectMany(sample => sample.Ai.Where(state => state.PlayerId == context.PlayerId))
            .SelectMany(state => state.Entries)
            .Where(entry => entry.Source == "CombatManager" && entry.Name == "Combat")
            .Any(entry => RecordedValues.GetNumber(entry.Values, "enemyPower") >
                (RecordedValues.GetNumber(entry.Values, "ownPower") ?? 0));
    }

    /// <summary>Gets the definition of every entity the events name.</summary>
    private static Dictionary<Guid, int> Definitions(ReviewContext context)
    {
        var definitions = new Dictionary<Guid, int>();
        foreach (EntityCreatedEvent created in context.Events<EntityCreatedEvent>())
        {
            definitions[created.Id] = created.DefinitionId;
        }

        foreach (EntityTransformedEvent transformed in context.Events<EntityTransformedEvent>())
        {
            definitions[transformed.Id] = transformed.DefinitionId;
        }

        return definitions;
    }

    /// <summary>Gets the value of a destroyed entity.</summary>
    private static int Value(DestroyedEvent destroyed) =>
        Price(destroyed.DefinitionId, isStructure: destroyed.Kind is not ("Vehicle" or "Infantry" or "Aircraft"));

    /// <summary>Gets the price of a product, or a fallback for one that cannot be produced.</summary>
    private static int Price(int definitionId, bool isStructure) =>
        ProductionDefinitionCatalog.TryGet(definitionId, out ProductionDefinition? product) ? product.Cost
            : isStructure ? UnpricedStructureValue
            : 0;
}
