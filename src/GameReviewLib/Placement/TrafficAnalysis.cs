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
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using GameRecordingLib;
using GameRecordingLib.Records;
using Microsoft.Xna.Framework;

namespace GameReviewLib.Placement;

/// <summary>A way of the camp's traffic and its cost before and after one building appeared.</summary>
/// <param name="Building">The new building.</param>
/// <param name="Kind"><c>tankerRoute</c> from an extractor to its nearest power station, or <c>transit</c> between two camp entrances.</param>
/// <param name="From">The start of the way: the extractor's dock or an entrance.</param>
/// <param name="To">The end of the way: the power station's dock or another entrance.</param>
/// <param name="CostBefore">The path cost without the building, or <see langword="null"/> when unreachable.</param>
/// <param name="CostAfter">The path cost with the building, or <see langword="null"/> when unreachable.</param>
internal sealed record TrafficChange(RecordedStructure Building, string Kind, Point From, Point To, int? CostBefore,
    int? CostAfter);

/// <summary>Measures how every new building of a player changed the ways of the camp's traffic.</summary>
/// <remarks>
/// The game's path search runs for the player's tanker on the state rebuilt at the tick the building appeared, once
/// with and once without it. A tanker route leads from an extractor's dock to the dock of the nearest power station,
/// whichever station that is; a transit leads between two entrances of the camp's region.
/// </remarks>
internal static class TrafficAnalysis
{
    /// <summary>The path cost of one straight tile.</summary>
    internal const int CostPerTile = 10;

    /// <summary>Measures the ways before and after every new building of a player.</summary>
    /// <param name="recording">The recording.</param>
    /// <param name="timeline">The structures of the recording.</param>
    /// <param name="playerId">The player.</param>
    /// <param name="entrances">The chokepoints of the camp's region.</param>
    /// <returns>Every measured way, also those the building did not change.</returns>
    internal static IReadOnlyList<TrafficChange> Measure(MatchRecording recording, StructureTimeline timeline,
        int playerId, IReadOnlyList<ChokepointRecord> entrances)
    {
        GameSpriteFaction faction = recording.Setup.Match.Players.Single(player => player.PlayerId == playerId).Faction;
        int? tanker = ProductionDefinitionCatalog.All
            .Where(product => product.Faction == faction && AiEconomy.IsTanker(product.DefinitionId))
            .Select(product => (int?)product.DefinitionId)
            .FirstOrDefault();
        if (tanker is not int tankerId)
        {
            return [];
        }

        int firstTick = recording.SnapshotTicks.Count == 0 ? 0 : recording.SnapshotTicks.Min();
        var changes = new List<TrafficChange>();
        foreach (RecordedStructure building in timeline.Structures.Where(structure => structure.Owner == playerId &&
            structure.Kind != nameof(TechBunker) && structure.FirstTick > firstTick))
        {
            RecordedStructure[] standing = [.. timeline.StandingAt(building.FirstTick)
                .Where(structure => structure.Owner == playerId && structure.Id != building.Id)];
            (Point From, Point[] To, string Kind)[] ways = [.. TankerRoutes(standing), .. Transits(entrances)];
            if (ways.Length == 0)
            {
                continue;
            }

            using PlacementState before = PlacementState.Rebuild(recording, timeline, building.FirstTick,
                structure => structure.Id != building.Id);
            using PlacementState after = PlacementState.Rebuild(recording, timeline, building.FirstTick);
            foreach ((Point from, Point[] targets, string kind) in ways)
            {
                (Point Target, int? Cost) withoutBuilding = Cheapest(before, playerId, tankerId, from, targets);
                (Point Target, int? Cost) withBuilding = Cheapest(after, playerId, tankerId, from, targets);
                changes.Add(new TrafficChange(building, kind, from, withoutBuilding.Target, withoutBuilding.Cost,
                    withBuilding.Cost));
            }
        }

        return changes;
    }

    /// <summary>Lists the tanker routes of the standing extractors and power stations.</summary>
    /// <param name="standing">The player's standing structures.</param>
    /// <returns>One way per extractor: from its dock to the dock of any power station.</returns>
    private static IEnumerable<(Point From, Point[] To, string Kind)> TankerRoutes(RecordedStructure[] standing)
    {
        Point[] stations = [.. standing
            .Where(structure => ReviewContext.IsPowerStation(structure.DefinitionId))
            .Select(Dock)
            .OfType<Point>()];
        if (stations.Length == 0)
        {
            yield break;
        }

        foreach (Point extractor in standing
            .Where(structure => ReviewContext.IsExtractor(structure.DefinitionId))
            .Select(Dock)
            .OfType<Point>())
        {
            yield return (extractor, stations, "tankerRoute");
        }
    }

    /// <summary>Lists the transits between the camp's entrances.</summary>
    /// <param name="entrances">The chokepoints of the camp's region.</param>
    /// <returns>One way per pair of entrances.</returns>
    private static IEnumerable<(Point From, Point[] To, string Kind)> Transits(IReadOnlyList<ChokepointRecord> entrances)
    {
        for (int first = 0; first < entrances.Count; first++)
        {
            for (int second = first + 1; second < entrances.Count; second++)
            {
                yield return (entrances[first].CenterTile, [entrances[second].CenterTile], "transit");
            }
        }
    }

    /// <summary>Finds the cheapest of some targets for the tanker.</summary>
    /// <param name="state">The rebuilt state.</param>
    /// <param name="playerId">The player.</param>
    /// <param name="tankerId">The player's tanker.</param>
    /// <param name="from">The start anchor.</param>
    /// <param name="targets">The target anchors.</param>
    /// <returns>The cheapest target and its cost, or the first target and <see langword="null"/> when none is reachable.</returns>
    private static (Point Target, int? Cost) Cheapest(PlacementState state, int playerId, int tankerId, Point from,
        Point[] targets)
    {
        AiPathCostMap costs = state.Spatial(playerId).FindPathCosts(tankerId, from, int.MaxValue);
        return targets
            .Select(target => (Target: target, Cost: costs.GetCost(target)))
            .OrderBy(entry => entry.Cost ?? int.MaxValue)
            .First();
    }

    /// <summary>Gets the tile a tanker docks at a structure.</summary>
    /// <param name="structure">The extractor or power station.</param>
    /// <returns>The approach tile, or <see langword="null"/> when the structure has no dock.</returns>
    private static Point? Dock(RecordedStructure structure) =>
        AiDocking.TryGetApproachTile(structure.DefinitionId, structure.Tile, out Point dock) ? dock : null;
}
