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

using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Production;
using GameRecordingLib.Records;
using Microsoft.Xna.Framework;

namespace GameReviewLib.Triggers;

/// <summary>The economy checks.</summary>
internal static class EconomyTriggers
{
    private const string Category = "economy";

    /// <summary>
    /// Fires when the first power station takes much longer than its nominal build time, or never finishes.
    /// </summary>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The outcome.</returns>
    internal static CheckOutcome FirstIncome(ReviewContext context)
    {
        EntityCreatedEvent? station = context.Events<EntityCreatedEvent>()
            .FirstOrDefault(created => created.Owner == context.PlayerId && ReviewContext.IsPowerStation(created.DefinitionId));
        if (station is null)
        {
            return CheckOutcome.Assessed(
            [
                context.Finding("FirstIncome", Category, TriggerSeverity.Major, 0, null,
                    $"No power station was started in {ReviewContext.Time(context.LastTick)}.", []),
            ]);
        }

        int nominal = context.NominalBuildTicks(station.DefinitionId) ?? 0;
        int? operational = context.Events<StructureStateChangedEvent>()
            .Where(change => change.Id == station.Id && change.To == StructureState.Operational)
            .Select(change => (int?)change.Tick)
            .FirstOrDefault();
        int buildTicks = (operational ?? context.LastTick) - station.Tick;
        if (nominal == 0 || buildTicks <= context.Thresholds.FirstIncomeBuildTimeFactor * nominal)
        {
            return CheckOutcome.Assessed([]);
        }

        int? firstDelivery = context.Events<OilDeliveredEvent>()
            .Where(delivery => delivery.Owner == context.PlayerId)
            .Select(delivery => (int?)delivery.Tick)
            .FirstOrDefault();
        string summary = operational is null
            ? $"The first power station, started at {ReviewContext.Time(station.Tick)}, was not finished after " +
                $"{buildTicks} ticks (nominal {nominal})."
            : $"The first power station needed {buildTicks} ticks instead of {nominal} " +
                $"({(double)buildTicks / nominal:F2}×); operational at {ReviewContext.Time(operational.Value)}.";
        return CheckOutcome.Assessed(
        [
            context.Finding("FirstIncome", Category, TriggerSeverity.Major, station.Tick, operational, summary, new()
            {
                ["stationId"] = station.Id,
                ["tile"] = station.Tile,
                ["buildTicks"] = buildTicks,
                ["nominalTicks"] = nominal,
                ["operationalTick"] = operational,
                ["firstDeliveryTick"] = firstDelivery,
            }),
        ]);
    }

    /// <summary>
    /// Fires when no oil arrives for longer than a multiple of the median delivery interval before.
    /// </summary>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The outcome.</returns>
    internal static CheckOutcome IncomeGap(ReviewContext context)
    {
        int[] deliveries = context.Events<OilDeliveredEvent>()
            .Where(delivery => delivery.Owner == context.PlayerId && delivery.Amount > 0)
            .Select(delivery => delivery.Tick)
            .Order()
            .ToArray();
        ReviewThresholds thresholds = context.Thresholds;
        if (deliveries.Length <= thresholds.IncomeGapMinimumIntervals)
        {
            return CheckOutcome.NotAssessed(
                $"only {deliveries.Length} deliveries; a median needs {thresholds.IncomeGapMinimumIntervals + 1}");
        }

        var findings = new List<TriggerFinding>();
        for (int index = 1; index <= deliveries.Length; index++)
        {
            int previous = deliveries[index - 1];
            bool isTrailing = index == deliveries.Length;
            int next = isTrailing ? context.LastTick : deliveries[index];
            int[] window = deliveries[..index]
                .Where(tick => tick >= previous - thresholds.IncomeGapWindowTicks)
                .ToArray();
            if (window.Length <= thresholds.IncomeGapMinimumIntervals)
            {
                continue;
            }

            double median = Median(window.Zip(window.Skip(1), (first, second) => (double)(second - first)));
            int gap = next - previous;
            if (gap <= thresholds.IncomeGapMedianFactor * median)
            {
                continue;
            }

            string end = isTrailing ? "the end of the recording" : ReviewContext.Time(next);
            findings.Add(context.Finding("IncomeGap", Category, TriggerSeverity.Major, previous,
                isTrailing ? null : next,
                $"No oil delivery from {ReviewContext.Time(previous)} to {end} ({gap} ticks, " +
                $"median interval before {median:F0}).", new()
                {
                    ["gapTicks"] = gap,
                    ["medianIntervalTicks"] = median,
                }));
        }

        return CheckOutcome.Assessed(findings);
    }

    /// <summary>Fires when an extractor that still holds oil has no tanker for too long.</summary>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The outcome.</returns>
    internal static CheckOutcome IdleSource(ReviewContext context)
    {
        var findings = new List<TriggerFinding>();
        var idleSince = new Dictionary<Guid, (int Tick, OilBuildingSample Extractor)>();
        foreach (PlayerTick sample in context.Samples)
        {
            HashSet<Guid?> served = sample.Player.Tankers.Select(tanker => tanker.ExtractorId).ToHashSet();
            var idleNow = new HashSet<Guid>();
            foreach (OilBuildingSample extractor in sample.Player.Extractors)
            {
                bool hasOil = extractor.OilUnlimited || extractor.OilContent > 0;
                if (extractor.State == StructureState.Operational && hasOil && !served.Contains(extractor.Id))
                {
                    idleNow.Add(extractor.Id);
                    idleSince.TryAdd(extractor.Id, (sample.Tick, extractor));
                }
            }

            foreach (Guid ended in idleSince.Keys.Where(id => !idleNow.Contains(id)).ToArray())
            {
                AddIdleSource(context, findings, idleSince[ended], sample.Tick, isOpen: false);
                idleSince.Remove(ended);
            }
        }

        foreach ((int Tick, OilBuildingSample Extractor) open in idleSince.Values)
        {
            AddIdleSource(context, findings, open, context.LastTick, isOpen: true);
        }

        return CheckOutcome.Assessed(findings.OrderBy(finding => finding.Tick));
    }

    /// <summary>
    /// Fires when the tanker route between an extractor and the power station its tankers serve is long,
    /// or much more expensive than the route to another own power station.
    /// </summary>
    /// <remarks>
    /// Route costs come from the <c>oilRouteCosts</c> events, which the recorder measures with the game's path
    /// search. A route without such a measurement falls back to the straight-line distance. The measured trip
    /// time is added as evidence.
    /// </remarks>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The outcome.</returns>
    internal static CheckOutcome Route(ReviewContext context)
    {
        var routes = new Dictionary<(Guid Extractor, Guid Station), (int First, int Last, Point From, Point To, int Tankers)>();
        foreach (PlayerTick sample in context.Samples)
        {
            Dictionary<Guid, Point> tiles = sample.Player.Extractors.Concat(sample.Player.PowerStations)
                .ToDictionary(building => building.Id, building => building.Tile);
            foreach (IGrouping<(Guid, Guid), TankerSample> route in sample.Player.Tankers
                .Where(tanker => tanker.ExtractorId is not null && tanker.StationId is not null &&
                    tiles.ContainsKey(tanker.ExtractorId.Value) && tiles.ContainsKey(tanker.StationId.Value))
                .GroupBy(tanker => (tanker.ExtractorId!.Value, tanker.StationId!.Value)))
            {
                (Guid extractor, Guid station) = route.Key;
                int first = routes.TryGetValue(route.Key, out var known) ? known.First : sample.Tick;
                int tankers = Math.Max(known.Tankers, route.Count());
                routes[route.Key] = (first, sample.Tick, tiles[extractor], tiles[station], tankers);
            }
        }

        OilRouteCostsEvent[] measurements = OwnRouteCosts(context);
        Dictionary<(Guid, Guid), List<int>> trips = MeasureTrips(context);
        var findings = new List<TriggerFinding>();
        foreach (((Guid extractor, Guid station), var route) in routes)
        {
            List<int> measured = trips.GetValueOrDefault((extractor, station)) ?? [];
            double? averageTrip = measured.Count == 0 ? null : Math.Round(measured.Average());
            var evidence = new Dictionary<string, object?>
            {
                ["extractorId"] = extractor,
                ["extractor"] = route.From,
                ["stationId"] = station,
                ["station"] = route.To,
                ["distanceTiles"] = ReviewContext.Distance(route.From, route.To),
                ["tankers"] = route.Tankers,
                ["averageTripTicks"] = averageTrip,
                ["measuredTrips"] = measured.Count,
            };
            string trip = averageTrip is null ? "." : $"; one loaded trip takes {averageTrip} ticks.";
            OilRouteCostsEvent? costs = measurements.LastOrDefault(measurement => measurement.Tick <= route.Last &&
                RouteCost(measurement, station, extractor) is not null);
            if (costs is null)
            {
                double distance = ReviewContext.Distance(route.From, route.To);
                if (distance > context.Thresholds.RouteDistanceTiles)
                {
                    findings.Add(context.Finding("Route", Category, TriggerSeverity.Major, route.First, route.Last,
                        $"Extractor {Format(route.From)} delivers to a power station {distance:F1} tiles away in a " +
                        $"straight line at {Format(route.To)}{trip}", evidence));
                }

                continue;
            }

            int cost = RouteCost(costs, station, extractor)!.Value;
            (Guid? bestStation, int bestCost) = costs.Origins
                .Where(origin => origin.StationId is not null)
                .Select(origin => (origin.StationId, Cost: RouteCost(costs, origin.StationId!.Value, extractor)))
                .Where(candidate => candidate.Cost is not null)
                .Select(candidate => (candidate.StationId, candidate.Cost!.Value))
                .MinBy(candidate => candidate.Value);
            double tiles = (double)cost / costs.CostPerTile;
            bool isLong = tiles > context.Thresholds.RouteDistanceTiles;
            bool hasBetterStation = bestStation != station && cost > context.Thresholds.RouteAlternativeFactor * bestCost;
            if (!isLong && !hasBetterStation)
            {
                continue;
            }

            evidence["routeCost"] = cost;
            evidence["routeTiles"] = Math.Round(tiles, 1);
            evidence["bestStationId"] = bestStation;
            evidence["bestRouteCost"] = bestCost;
            findings.Add(context.Finding("Route", Category, TriggerSeverity.Major, route.First, route.Last,
                $"Extractor {Format(route.From)} delivers to the power station at {Format(route.To)} over a route " +
                $"of {tiles:F1} tiles (cost {cost})" +
                (hasBetterStation ? $", although another own power station is reachable for cost {bestCost}" : string.Empty) +
                trip, evidence));
        }

        return CheckOutcome.Assessed(findings.OrderBy(finding => finding.Tick));
    }

    /// <summary>
    /// Fires when a loaded tanker is sent to another extractor, or a tanker changes its extractor too often.
    /// </summary>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The outcome.</returns>
    internal static CheckOutcome WastedTrip(ReviewContext context)
    {
        TankerAssignedEvent[] changes = ExtractorChanges(context);
        var findings = new List<TriggerFinding>();
        foreach (TankerAssignedEvent change in changes.Where(change => change.Content > 0))
        {
            findings.Add(context.Finding("WastedTrip", Category, TriggerSeverity.Minor, change.Tick, change.Tick,
                $"A tanker with {change.Content} oil was sent from one extractor to another at " +
                $"{ReviewContext.Time(change.Tick)}.", new()
                {
                    ["tankerId"] = change.Id,
                    ["load"] = change.Content,
                    ["fromExtractorId"] = change.PreviousExtractorId,
                    ["toExtractorId"] = change.ExtractorId,
                }));
        }

        ReviewThresholds thresholds = context.Thresholds;
        foreach (IGrouping<Guid, TankerAssignedEvent> tanker in changes.GroupBy(change => change.Id))
        {
            int[] ticks = tanker.Select(change => change.Tick).ToArray();
            int burstStart = Enumerable.Range(0, ticks.Length)
                .FirstOrDefault(index => ticks.Count(tick => tick >= ticks[index] &&
                    tick < ticks[index] + thresholds.RouteChangeWindowTicks) > thresholds.RouteChangesPerWindow, -1);
            if (burstStart >= 0)
            {
                findings.Add(context.Finding("WastedTrip", Category, TriggerSeverity.Minor, ticks[burstStart], null,
                    $"A tanker changed its extractor more than {thresholds.RouteChangesPerWindow} time(s) within " +
                    $"{thresholds.RouteChangeWindowTicks} ticks from {ReviewContext.Time(ticks[burstStart])} on.", new()
                    {
                        ["tankerId"] = tanker.Key,
                        ["changes"] = ticks.Length,
                    }));
            }
        }

        return CheckOutcome.Assessed(findings.OrderBy(finding => finding.Tick));
    }

    /// <summary>
    /// Fires when a new extractor's tanker route costs much more than the cheapest free source that lies
    /// closer to the own headquarters than to any enemy start.
    /// </summary>
    /// <remarks>
    /// The costs come from the <c>oilRouteCosts</c> event the recorder measured when the extractor appeared,
    /// from every own power station, or from the headquarters without one. The first extractor belongs to
    /// the camp site and is not an expansion.
    /// </remarks>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The outcome.</returns>
    internal static CheckOutcome Expansion(ReviewContext context)
    {
        var findings = new List<TriggerFinding>();
        foreach (OilRouteCostsEvent placement in OwnRouteCosts(context)
            .Where(measurement => measurement.Reason == "extractorPlaced" && measurement.ExtractorId is not null)
            .Skip(1))
        {
            (OilSourceCost Source, int Cost)[] sources = CheapestCosts(placement);
            (OilSourceCost Source, int Cost)? chosen = sources
                .Where(entry => entry.Source.ExtractorId == placement.ExtractorId)
                .Select(entry => ((OilSourceCost, int)?)entry)
                .FirstOrDefault();
            (OilSourceCost Source, int Cost)[] alternatives = sources
                .Where(entry => entry.Source.ExtractorId is null && IsOnOwnSide(context, entry.Source.Tile))
                .ToArray();
            if (chosen is not { } selection || alternatives.Length == 0)
            {
                continue;
            }

            (OilSourceCost cheapest, int cheapestCost) = alternatives.MinBy(entry => entry.Cost);
            if (selection.Cost <= context.Thresholds.ExpansionCostFactor * cheapestCost)
            {
                continue;
            }

            findings.Add(context.Finding("Expansion", Category, TriggerSeverity.Major, placement.Tick, null,
                $"The extractor at {Format(selection.Source.Tile)} has a tanker route cost of {selection.Cost}, " +
                $"while the free source at {Format(cheapest.Tile)} costs {cheapestCost}.", new()
                {
                    ["extractorId"] = placement.ExtractorId,
                    ["chosen"] = selection.Source.Tile,
                    ["chosenRouteCost"] = selection.Cost,
                    ["cheapestFreeSource"] = cheapest.Tile,
                    ["cheapestFreeSourceRouteCost"] = cheapestCost,
                    ["costPerTile"] = placement.CostPerTile,
                    ["origins"] = placement.Origins.Select(origin => origin.Kind).Distinct().ToArray(),
                }));
        }

        return CheckOutcome.Assessed(findings);
    }

    /// <summary>
    /// Fires when resources stay high for long (hoarding), or when they are zero most of the time at an
    /// income below the reference (income-bound play).
    /// </summary>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The outcome.</returns>
    internal static CheckOutcome Spending(ReviewContext context)
    {
        ReviewThresholds thresholds = context.Thresholds;
        var findings = new List<TriggerFinding>();
        foreach ((int start, int end, bool isOpen) in Spans(context, sample => sample.Player.Resources > thresholds.UnspentResources))
        {
            if (end - start >= thresholds.UnspentTicks)
            {
                findings.Add(context.Finding("Spending", Category, TriggerSeverity.Minor, start, isOpen ? null : end,
                    $"More than {thresholds.UnspentResources} resources stayed unspent from {ReviewContext.Time(start)} " +
                    $"for {end - start} ticks.", new() { ["ticks"] = end - start }));
            }
        }

        PlayerTick[] samples = context.Samples.Where(sample => sample.Tick > 0).ToArray();
        if (samples.Length == 0)
        {
            return CheckOutcome.Assessed(findings);
        }

        double zeroShare = (double)samples.Count(sample => sample.Player.Resources == 0) / samples.Length;
        double incomePerMinute = IncomePerMinute(context);
        bool belowReference = thresholds.ReferenceIncomePerMinute is not double reference || incomePerMinute < reference;
        if (zeroShare > thresholds.ZeroResourceShare && belowReference)
        {
            findings.Add(context.Finding("Spending", Category, TriggerSeverity.Minor, samples[0].Tick, null,
                $"Resources were zero in {zeroShare:P0} of the samples at an income of {incomePerMinute:F0} per minute" +
                (thresholds.ReferenceIncomePerMinute is double value ? $" (reference {value:F0})." : "; no reference income is configured."),
                new()
                {
                    ["zeroShare"] = Math.Round(zeroShare, 3),
                    ["incomePerMinute"] = Math.Round(incomePerMinute, 1),
                    ["referenceIncomePerMinute"] = thresholds.ReferenceIncomePerMinute,
                }));
        }

        return CheckOutcome.Assessed(findings);
    }

    /// <summary>
    /// Fires while armed units are ordered ahead of a power station that waits for money, and no damage hints at
    /// a threat.
    /// </summary>
    /// <remarks>
    /// The game advances every running order each tick and serves the orders by identifier when the money runs
    /// short, so only an armed order with a smaller identifier than the station's order takes its money. Without
    /// a station order in the sample, every armed order counts.
    /// </remarks>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The outcome.</returns>
    internal static CheckOutcome MilitaryVersusEconomy(ReviewContext context)
    {
        int[] damageTicks = context.Events<DamageEvent>()
            .Where(damage => damage.TargetOwner == context.PlayerId && damage.AttackerOwner != context.PlayerId)
            .Select(damage => damage.Tick)
            .Order()
            .ToArray();
        int memory = context.Thresholds.ThreatMemoryTicks;
        var unitNames = new SortedSet<string>();
        var findings = new List<TriggerFinding>();
        foreach ((int start, int end, bool isOpen) in Spans(context, sample =>
        {
            Guid[] stationOrderIds = sample.Player.Orders
                .Where(order => order.Kind == ProductionOrderKind.Product && order.Remaining > 0 &&
                    ReviewContext.IsPowerStation(order.DefinitionId))
                .Select(order => order.Id)
                .ToArray();
            OrderSample[] armedOrders = sample.Player.Orders
                .Where(order => order.Kind == ProductionOrderKind.Product && order.Remaining > 0 &&
                    ReviewContext.IsArmedUnit(order.DefinitionId) &&
                    (stationOrderIds.Length == 0 || stationOrderIds.Any(stationId => order.Id.CompareTo(stationId) < 0)))
                .ToArray();
            bool stationWaits = sample.Player.Resources == 0 &&
                sample.Player.PowerStations.Any(station => station.State == StructureState.Constructing);
            bool threatKnown = damageTicks.Any(tick => tick <= sample.Tick && tick > sample.Tick - memory);
            bool flagged = stationWaits && armedOrders.Length > 0 && !threatKnown;
            if (flagged)
            {
                unitNames.UnionWith(armedOrders.Select(order => order.Name ?? $"definition {order.DefinitionId}"));
            }

            return flagged;
        }))
        {
            findings.Add(context.Finding("MilitaryVersusEconomy", Category, TriggerSeverity.Minor, start,
                isOpen ? null : end,
                $"Armed units ({string.Join(", ", unitNames)}) were in production from {ReviewContext.Time(start)} " +
                "ahead of a power station that waited for money, and no damage hinted at a threat.", new()
                {
                    ["units"] = unitNames.ToArray(),
                    ["ticks"] = end - start,
                }));
        }

        return CheckOutcome.Assessed(findings);
    }

    /// <summary>Gets the average income per minute of game time.</summary>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The income per minute.</returns>
    internal static double IncomePerMinute(ReviewContext context)
    {
        long income = context.Samples.Count == 0 ? 0 : context.Samples[^1].Player.EarnedResources;
        double minutes = Math.Max(1, context.LastTick) / 1200.0;
        return income / minutes;
    }

    /// <summary>Finds the continuous sample spans in which a condition holds.</summary>
    /// <param name="context">The reviewed player.</param>
    /// <param name="condition">The condition per sample.</param>
    /// <returns>The spans with their first tick, the tick that ended them, and whether they last until the end.</returns>
    internal static IEnumerable<(int Start, int End, bool IsOpen)> Spans(ReviewContext context,
        Func<PlayerTick, bool> condition)
    {
        int? start = null;
        foreach (PlayerTick sample in context.Samples)
        {
            if (condition(sample))
            {
                start ??= sample.Tick;
            }
            else if (start is int begin)
            {
                yield return (begin, sample.Tick, false);
                start = null;
            }
        }

        if (start is int open)
        {
            yield return (open, context.LastTick, true);
        }
    }

    /// <summary>Gets the median of some values.</summary>
    /// <param name="values">The values.</param>
    /// <returns>The median.</returns>
    internal static double Median(IEnumerable<double> values)
    {
        double[] sorted = values.Order().ToArray();
        int middle = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
    }

    /// <summary>Formats a tile as <c>(x,y)</c>.</summary>
    /// <param name="tile">The tile.</param>
    /// <returns>The text.</returns>
    internal static string Format(Point tile) => $"({tile.X},{tile.Y})";

    /// <summary>Gets the tanker reassignments that changed the extractor.</summary>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The reassignments in tick order.</returns>
    internal static TankerAssignedEvent[] ExtractorChanges(ReviewContext context) =>
        context.Events<TankerAssignedEvent>()
            .Where(change => change.Owner == context.PlayerId && change.ExtractorId is not null &&
                change.PreviousExtractorId is not null && change.ExtractorId != change.PreviousExtractorId)
            .ToArray();

    /// <summary>Gets the route cost measurements of the reviewed player in tick order.</summary>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The measurements.</returns>
    private static OilRouteCostsEvent[] OwnRouteCosts(ReviewContext context) =>
        context.Events<OilRouteCostsEvent>()
            .Where(measurement => measurement.Owner == context.PlayerId)
            .OrderBy(measurement => measurement.Tick)
            .ToArray();

    /// <summary>Gets the cheapest cost to every reachable source over all origins of a measurement.</summary>
    /// <param name="measurement">The route cost measurement.</param>
    /// <returns>Every reachable source with its cheapest cost.</returns>
    private static (OilSourceCost Source, int Cost)[] CheapestCosts(OilRouteCostsEvent measurement) =>
        measurement.Origins
            .SelectMany(origin => origin.Sources)
            .Where(source => source.Cost is not null)
            .GroupBy(source => source.PatchId)
            .Select(group => group.MinBy(source => source.Cost)!)
            .Select(source => (source, source.Cost!.Value))
            .ToArray();

    /// <summary>Gets the route cost from one power station to the source under one extractor.</summary>
    /// <param name="measurement">The route cost measurement.</param>
    /// <param name="station">The power station.</param>
    /// <param name="extractor">The extractor.</param>
    /// <returns>The cost, or <see langword="null"/> when the measurement does not contain the pair.</returns>
    private static int? RouteCost(OilRouteCostsEvent measurement, Guid station, Guid extractor) =>
        measurement.Origins
            .FirstOrDefault(origin => origin.StationId == station)?.Sources
            .FirstOrDefault(source => source.ExtractorId == extractor)?.Cost;

    /// <summary>Records one idle span of an extractor when it lasted long enough.</summary>
    /// <param name="context">The reviewed player.</param>
    /// <param name="findings">The findings list.</param>
    /// <param name="idle">The start of the span and the extractor at that time.</param>
    /// <param name="end">The tick that ended the span.</param>
    /// <param name="isOpen">Whether the span lasts until the end of the recording.</param>
    private static void AddIdleSource(ReviewContext context, List<TriggerFinding> findings,
        (int Tick, OilBuildingSample Extractor) idle, int end, bool isOpen)
    {
        int ticks = end - idle.Tick;
        if (ticks < context.Thresholds.IdleSourceTicks)
        {
            return;
        }

        findings.Add(context.Finding("IdleSource", Category, TriggerSeverity.Major, idle.Tick, isOpen ? null : end,
            $"The extractor at {Format(idle.Extractor.Tile)} with {idle.Extractor.OilContent} oil had no tanker from " +
            $"{ReviewContext.Time(idle.Tick)} for {ticks} ticks" + (isOpen ? " until the end." : "."), new()
            {
                ["extractorId"] = idle.Extractor.Id,
                ["tile"] = idle.Extractor.Tile,
                ["oil"] = idle.Extractor.OilContent,
                ["idleTicks"] = ticks,
            }));
    }

    /// <summary>Measures the loaded trips from leaving an extractor to reaching the power station.</summary>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The trip durations per extractor and power station.</returns>
    private static Dictionary<(Guid, Guid), List<int>> MeasureTrips(ReviewContext context)
    {
        var trips = new Dictionary<(Guid, Guid), List<int>>();
        var departures = new Dictionary<Guid, (int Tick, Guid? Extractor, Guid? Station)>();
        foreach (TankerStateChangedEvent change in context.Events<TankerStateChangedEvent>()
            .Where(change => change.Owner == context.PlayerId))
        {
            if (change.To == TankerState.LeavingOilExtractor)
            {
                departures[change.Id] = (change.Tick, change.ExtractorId, change.StationId);
            }
            else if (change.To is TankerState.WaitingForPowerStation or TankerState.BackingIntoPowerStation &&
                departures.Remove(change.Id, out var departure) &&
                departure.Extractor is Guid extractor && departure.Station is Guid station)
            {
                if (!trips.TryGetValue((extractor, station), out List<int>? list))
                {
                    trips[(extractor, station)] = list = [];
                }

                list.Add(change.Tick - departure.Tick);
            }
        }

        return trips;
    }

    /// <summary>Gets whether a tile lies closer to the own headquarters than to every enemy start.</summary>
    /// <param name="context">The reviewed player.</param>
    /// <param name="tile">The tile.</param>
    /// <returns>Whether the tile is on the own side.</returns>
    private static bool IsOnOwnSide(ReviewContext context, Point tile)
    {
        double own = ReviewContext.Distance(tile, context.HeadquartersTile);
        return context.EnemyStartTiles.All(enemy => ReviewContext.Distance(tile, enemy) > own);
    }
}
