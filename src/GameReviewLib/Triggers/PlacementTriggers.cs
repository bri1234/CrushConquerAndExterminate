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

using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Production;
using GameRecordingLib.Records;
using GameReviewLib.Placement;
using Microsoft.Xna.Framework;

namespace GameReviewLib.Triggers;

/// <summary>The building placement checks.</summary>
/// <remarks>
/// An exposure lasts from the first evaluated tick that shows it to the first that no longer does. A finding
/// describes the last evaluated tick of the exposure, which is the gap the camp kept, and names the largest
/// exposure in the evidence.
/// </remarks>
internal static class PlacementTriggers
{
    private const string Category = "camp";

    /// <summary>The unanswered firing positions listed in a finding at most.</summary>
    private const int SampleCells = 8;

    /// <summary>
    /// Fires for every own building other than an extractor that enemies can shoot at from outside the camp while
    /// no own tower answers.
    /// </summary>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The outcome.</returns>
    internal static CheckOutcome DefenseGap(ReviewContext context)
    {
        DefenseReview review = context.Defense;
        return review.NotAssessedReason is { } reason
            ? CheckOutcome.NotAssessed(reason)
            : CheckOutcome.Assessed(OutsideFindings(context, review, "DefenseGap", extractors: false));
    }

    /// <summary>
    /// Fires for every own extractor that enemies can shoot at from outside the camp, its flanks included, while
    /// no own tower answers.
    /// </summary>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The outcome.</returns>
    internal static CheckOutcome ExtractorFlank(ReviewContext context)
    {
        DefenseReview review = context.Defense;
        return review.NotAssessedReason is { } reason
            ? CheckOutcome.NotAssessed(reason)
            : CheckOutcome.Assessed(OutsideFindings(context, review, "ExtractorFlank", extractors: true));
    }

    /// <summary>
    /// Fires for every new own building that cuts off or lengthens a tanker route or the transit between two camp
    /// entrances.
    /// </summary>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The outcome.</returns>
    internal static CheckOutcome TrafficDetour(ReviewContext context)
    {
        if (context.Recording.SnapshotTicks.Count == 0)
        {
            return CheckOutcome.NotAssessed("the recording has no snapshot of the starting structures");
        }

        Point headquarters = context.HeadquartersTile;
        int region = context.Recording.Terrain.RegionIds[headquarters.Y][headquarters.X];
        ChokepointRecord[] entrances = region == 0
            ? []
            : [.. context.Recording.Terrain.Chokepoints
                .Where(chokepoint => chokepoint.FirstRegionId == region || chokepoint.SecondRegionId == region)];
        ReviewThresholds thresholds = context.Thresholds;
        var findings = new List<TriggerFinding>();
        foreach (TrafficChange change in TrafficAnalysis.Measure(context.Recording, context.Structures,
            context.PlayerId, entrances))
        {
            if (change.CostBefore is not int before ||
                change.CostAfter is int after && (after <= before * thresholds.TrafficDetourFactor ||
                    after - before < thresholds.TrafficDetourMinimumTiles * TrafficAnalysis.CostPerTile))
            {
                continue;
            }

            string way = change.Kind == "tankerRoute"
                ? $"the tanker route from the extractor dock at {EconomyTriggers.Format(change.From)} to the power " +
                    $"station dock at {EconomyTriggers.Format(change.To)}"
                : $"the transit between the camp entrances at {EconomyTriggers.Format(change.From)} and " +
                    $"{EconomyTriggers.Format(change.To)}";
            double tilesBefore = before / (double)TrafficAnalysis.CostPerTile;
            string effect = change.CostAfter is int cost
                ? $"lengthens {way} from {tilesBefore:F1} to {cost / (double)TrafficAnalysis.CostPerTile:F1} tiles " +
                    $"(+{100.0 * (cost - before) / before:F0} %)"
                : $"cuts off {way} ({tilesBefore:F1} tiles before)";
            findings.Add(context.Finding("TrafficDetour", Category,
                change.CostAfter is null ? TriggerSeverity.Major : TriggerSeverity.Minor,
                change.Building.FirstTick, change.Building.EndTick,
                $"{Name(change.Building.DefinitionId)} at {EconomyTriggers.Format(change.Building.Tile)} " +
                $"({ReviewContext.Time(change.Building.FirstTick)}) {effect}.", new()
                {
                    ["buildingId"] = change.Building.Id,
                    ["definitionId"] = change.Building.DefinitionId,
                    ["tile"] = change.Building.Tile,
                    ["way"] = change.Kind,
                    ["from"] = change.From,
                    ["to"] = change.To,
                    ["costBefore"] = change.CostBefore,
                    ["costAfter"] = change.CostAfter,
                }));
        }

        return CheckOutcome.Assessed(findings);
    }

    /// <summary>
    /// Fires for every own ground tower that fires downhill over a cliff at no more than half of the enemy positions
    /// outside the camp it reaches, while a buildable site nearby reaches as many and fires downhill at clearly more.
    /// </summary>
    /// <remarks>The tower is judged at the tick it became operational, on the camp of that tick.</remarks>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The outcome.</returns>
    internal static CheckOutcome CliffAdvantage(ReviewContext context)
    {
        DefenseReview review = context.Defense;
        if (review.NotAssessedReason is { } reason)
        {
            return CheckOutcome.NotAssessed(reason);
        }

        ReviewThresholds thresholds = context.Thresholds;
        var findings = new List<TriggerFinding>();
        foreach (RecordedStructure tower in context.Structures.Structures.Where(structure =>
            structure.Owner == context.PlayerId && structure.Kind == nameof(Tower) && IsTower(structure, air: false)))
        {
            if (FirstOperationalTick(tower) is not int tick)
            {
                continue;
            }

            double rangeTiles = CombatDefinitionCatalog.Get(tower.DefinitionId).MaximumRangeInPixels /
                (double)CombatDefinition.PixelsPerTile;
            using PlacementState standing = PlacementState.Rebuild(context.Recording, context.Structures, tick);
            IReadOnlyList<Point> cells = review.FindEnemyCellsOutside(standing, tower.Tile,
                rangeTiles + 1 + thresholds.CliffAdvantageRadiusTiles);
            TowerReach current = TowerSiteAnalysis.Measure(standing, context.PlayerId, tower.DefinitionId,
                tower.Position, cells);
            if (current.Downhill > current.Cells * thresholds.CliffAdvantageMaximumShare)
            {
                continue;
            }

            using PlacementState empty = PlacementState.Rebuild(context.Recording, context.Structures, tick,
                structure => structure.Id != tower.Id);
            if (TowerSiteAnalysis.FindDownhillSite(empty, context.PlayerId, tower, thresholds.CliffAdvantageRadiusTiles,
                    cells, (int)Math.Ceiling(current.Cells * thresholds.CliffAdvantageCoverageShare)) is not { } site ||
                site.Reach.Downhill < current.Downhill + thresholds.CliffAdvantageExtraDownhillCells)
            {
                continue;
            }

            string reach = current.Cells == 0
                ? "reaches no enemy position outside the camp"
                : $"fires downhill over a cliff at {current.Downhill} of the {current.Cells} enemy positions outside " +
                    "the camp it reaches";
            findings.Add(context.Finding("CliffAdvantage", Category, TriggerSeverity.Minor, tick, tower.EndTick,
                $"{Name(tower.DefinitionId)} at {EconomyTriggers.Format(tower.Tile)} {reach}; at " +
                $"{EconomyTriggers.Format(site.Anchor)} it would fire downhill at {site.Reach.Downhill} of " +
                $"{site.Reach.Cells}.", new()
                {
                    ["towerId"] = tower.Id,
                    ["definitionId"] = tower.DefinitionId,
                    ["tile"] = tower.Tile,
                    ["cells"] = current.Cells,
                    ["downhillCells"] = current.Downhill,
                    ["betterSite"] = site.Anchor,
                    ["betterSiteCells"] = site.Reach.Cells,
                    ["betterSiteDownhillCells"] = site.Reach.Downhill,
                }));
        }

        return CheckOutcome.Assessed(findings);
    }

    /// <summary>Fires for every own air defense tower outside the camp's region.</summary>
    /// <param name="context">The reviewed player.</param>
    /// <returns>The outcome.</returns>
    internal static CheckOutcome AirDefense(ReviewContext context)
    {
        DefenseReview review = context.Defense;
        if (review.NotAssessedReason is { } reason)
        {
            return CheckOutcome.NotAssessed(reason);
        }

        int[][] regions = context.Recording.Terrain.RegionIds;
        return CheckOutcome.Assessed(context.Structures.Structures
            .Where(structure => structure.Owner == context.PlayerId && structure.Kind == nameof(Tower) &&
                IsTower(structure, air: true) && regions[structure.Tile.Y][structure.Tile.X] != review.CampRegion)
            .Select(tower => context.Finding("AirDefense", Category, TriggerSeverity.Minor, tower.FirstTick,
                tower.EndTick, $"{Name(tower.DefinitionId)} at {EconomyTriggers.Format(tower.Tile)} stands outside the " +
                "camp's region.", new()
                {
                    ["towerId"] = tower.Id,
                    ["definitionId"] = tower.DefinitionId,
                    ["tile"] = tower.Tile,
                    ["distanceToHeadquarters"] = ReviewContext.Distance(tower.Tile, context.HeadquartersTile),
                })));
    }

    /// <summary>Gets whether a structure is an armed tower against aircraft or against ground units.</summary>
    /// <param name="structure">The structure.</param>
    /// <param name="air">Whether an air defense tower is asked for.</param>
    /// <returns>Whether its first weapon fires only at aircraft as asked.</returns>
    private static bool IsTower(RecordedStructure structure, bool air) =>
        CombatDefinitionCatalog.TryGet(structure.DefinitionId, out CombatDefinition? combat) && combat.IsArmed &&
        WeaponCatalog.Get(combat.WeaponIds[0]).Flags.HasFlag(WeaponFlags.AirTargetsOnly) == air;

    /// <summary>Gets the tick a structure first became operational.</summary>
    /// <param name="structure">The structure.</param>
    /// <returns>The tick, or <see langword="null"/> when it never was.</returns>
    private static int? FirstOperationalTick(RecordedStructure structure) =>
        structure.States
            .Where(change => change.State == StructureState.Operational)
            .Select(change => (int?)change.Tick)
            .FirstOrDefault();

    /// <summary>Reports the buildings that enemies outside the camp can shoot at without an answer.</summary>
    /// <param name="context">The reviewed player.</param>
    /// <param name="review">The defense review.</param>
    /// <param name="check">The check name.</param>
    /// <param name="extractors">Whether extractors or the other buildings are checked.</param>
    /// <returns>One finding per building and exposure.</returns>
    private static IEnumerable<TriggerFinding> OutsideFindings(ReviewContext context, DefenseReview review,
        string check, bool extractors)
    {
        int threshold = context.Thresholds.DefenseGapOutsideCells;
        var periods = new Dictionary<Guid, Period>();
        var findings = new List<TriggerFinding>();
        foreach (DefenseSituation situation in review.Situations)
        {
            Dictionary<Guid, BuildingExposure> exposed = situation.Exposures
                .Where(exposure => ReviewContext.IsExtractor(exposure.Building.DefinitionId) == extractors &&
                    exposure.Outside.Count >= threshold)
                .ToDictionary(exposure => exposure.Building.Id);
            foreach (Guid id in periods.Keys.Where(id => !exposed.ContainsKey(id)).ToArray())
            {
                AddIfLong(context, findings, periods, id, situation.Tick, period =>
                    DescribeOutside(context, review, check, period));
            }

            foreach ((Guid id, BuildingExposure exposure) in exposed)
            {
                periods[id] = periods.TryGetValue(id, out Period? period)
                    ? period.Continue(situation, exposure.Outside.Count)
                    : Period.Begin(id, situation, exposure.Outside.Count);
            }
        }

        foreach (Guid id in periods.Keys.ToArray())
        {
            AddIfLong(context, findings, periods, id, null, period => DescribeOutside(context, review, check, period));
        }

        return findings;
    }

    /// <summary>Ends a period and adds its finding when it lasted long enough.</summary>
    /// <param name="context">The reviewed player.</param>
    /// <param name="findings">The findings so far.</param>
    /// <param name="periods">The open periods.</param>
    /// <param name="id">The period to end.</param>
    /// <param name="endTick">The first tick without the exposure, or <see langword="null"/> when it lasted to the end.</param>
    /// <param name="describe">Creates the finding of the ended period.</param>
    private static void AddIfLong(ReviewContext context, List<TriggerFinding> findings, Dictionary<Guid, Period> periods,
        Guid id, int? endTick, Func<Period, TriggerFinding> describe)
    {
        Period period = periods[id] with { End = endTick };
        periods.Remove(id);
        if ((endTick ?? context.LastTick) - period.Start >= context.Thresholds.DefenseGapMinimumTicks)
        {
            findings.Add(describe(period));
        }
    }

    /// <summary>Describes the exposure of one building to enemies outside the camp.</summary>
    /// <param name="context">The reviewed player.</param>
    /// <param name="review">The defense review.</param>
    /// <param name="check">The check name.</param>
    /// <param name="period">The exposure.</param>
    /// <returns>The finding.</returns>
    private static TriggerFinding DescribeOutside(ReviewContext context, DefenseReview review, string check,
        Period period)
    {
        BuildingExposure exposure = period.Latest.Exposures.Single(candidate =>
            candidate.Building.Id == period.BuildingId);
        Point tile = exposure.Building.Tile;
        IReadOnlyList<Point> cells = exposure.Outside;
        int aroundCamp = cells.Count(review.IsReachableAroundCamp);
        var site = review.FindBestTowerSite(period.Latest, [.. cells]);
        bool isMajor = cells.Count >= context.Thresholds.DefenseGapMajorCells &&
            (ReviewContext.IsExtractor(exposure.Building.DefinitionId) ||
                ReviewContext.IsPowerStation(exposure.Building.DefinitionId));
        string summary = $"{Name(exposure.Building.DefinitionId)} at {EconomyTriggers.Format(tile)} can be shot from " +
            $"{cells.Count} reachable positions outside the camp ({aroundCamp} of them reachable around it) that no own " +
            $"tower engages at {ReviewContext.Time(period.Latest.Tick)} (at most {period.Worst} at " +
            $"{ReviewContext.Time(period.WorstSituation.Tick)}){DescribeSite(site, cells.Count)}";
        return context.Finding(check, Category, isMajor ? TriggerSeverity.Major : TriggerSeverity.Minor,
            period.Start, period.End, summary, new()
            {
                ["buildingId"] = exposure.Building.Id,
                ["definitionId"] = exposure.Building.DefinitionId,
                ["tile"] = tile,
                ["distanceToHeadquarters"] = ReviewContext.Distance(tile, context.HeadquartersTile),
                ["evaluatedTick"] = period.Latest.Tick,
                ["outsideCells"] = cells.Count,
                ["aroundCampCells"] = aroundCamp,
                ["insideCells"] = exposure.Inside.Count,
                ["worstTick"] = period.WorstSituation.Tick,
                ["worstOutsideCells"] = period.Worst,
                ["outsideArea"] = Area(cells),
                ["outsideByAttacker"] = exposure.OutsideByAttacker,
                ["sampleCells"] = Nearest(cells, tile).Take(SampleCells).ToArray(),
                ["towerVerdicts"] = review.ExplainTowers(period.Latest, Nearest(cells, tile).First()),
                ["verdictCell"] = Nearest(cells, tile).First(),
                ["bestTowerDefinitionId"] = site?.TowerDefinitionId,
                ["bestTowerSite"] = site?.Anchor,
                ["bestTowerSiteEngaged"] = site?.Engaged,
            });
    }

    /// <summary>Describes the best tower site for the end of a summary.</summary>
    /// <param name="site">The best site, or <see langword="null"/>.</param>
    /// <param name="cells">The number of unanswered positions.</param>
    /// <returns>The end of the sentence.</returns>
    private static string DescribeSite((int TowerDefinitionId, Point Anchor, int Engaged)? site, int cells) =>
        site is { } best
            ? $"; a tower at {EconomyTriggers.Format(best.Anchor)} would engage {best.Engaged} of {cells}."
            : "; no buildable tower site engages them.";

    /// <summary>Orders cells by their distance to a building.</summary>
    /// <param name="cells">The cells.</param>
    /// <param name="tile">The building's tile.</param>
    /// <returns>The cells, nearest first.</returns>
    private static IEnumerable<Point> Nearest(IEnumerable<Point> cells, Point tile) =>
        cells.OrderBy(cell => Vector2.DistanceSquared(cell.ToVector2(), tile.ToVector2()))
            .ThenBy(cell => cell.Y)
            .ThenBy(cell => cell.X);

    /// <summary>Gets the bounding rectangle of some cells.</summary>
    /// <param name="cells">The cells.</param>
    /// <returns>The rectangle.</returns>
    private static Rectangle Area(IReadOnlyCollection<Point> cells)
    {
        int left = cells.Min(cell => cell.X);
        int top = cells.Min(cell => cell.Y);
        return new Rectangle(left, top, cells.Max(cell => cell.X) - left + 1, cells.Max(cell => cell.Y) - top + 1);
    }

    /// <summary>Gets the display name of a building.</summary>
    /// <param name="definitionId">The building definition.</param>
    /// <returns>The product name or a description for buildings outside the production catalog.</returns>
    private static string Name(int definitionId) =>
        ProductionDefinitionCatalog.TryGet(definitionId, out ProductionDefinition? product)
            ? product.DisplayName
            : ReviewContext.IsExtractor(definitionId) ? "The oil extractor" : $"Definition {definitionId}";

    /// <summary>An exposure while it lasts.</summary>
    /// <param name="BuildingId">The exposed building.</param>
    /// <param name="Start">The first evaluated tick of the exposure.</param>
    /// <param name="Latest">The last evaluated tick that showed the exposure.</param>
    /// <param name="WorstSituation">The evaluated tick with the most unanswered positions.</param>
    /// <param name="Worst">The most unanswered positions.</param>
    /// <param name="End">The first evaluated tick without the exposure, or <see langword="null"/> while it lasts.</param>
    private sealed record Period(Guid BuildingId, int Start, DefenseSituation Latest, DefenseSituation WorstSituation,
        int Worst, int? End)
    {
        /// <summary>Starts an exposure.</summary>
        /// <param name="buildingId">The exposed building.</param>
        /// <param name="situation">The first evaluated tick that shows it.</param>
        /// <param name="cells">Its unanswered positions.</param>
        /// <returns>The exposure.</returns>
        internal static Period Begin(Guid buildingId, DefenseSituation situation, int cells) =>
            new(buildingId, situation.Tick, situation, situation, cells, null);

        /// <summary>Extends the exposure by one evaluated tick.</summary>
        /// <param name="situation">The evaluated tick.</param>
        /// <param name="cells">Its unanswered positions.</param>
        /// <returns>The extended exposure.</returns>
        internal Period Continue(DefenseSituation situation, int cells) => cells > Worst
            ? this with { Latest = situation, WorstSituation = situation, Worst = cells }
            : this with { Latest = situation };
    }
}
