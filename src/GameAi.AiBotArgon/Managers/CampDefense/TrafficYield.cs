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
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.CampDefense;

/// <summary>Sends own units off the lane of a mobile extractor or headquarters on its trip, until the trip ends.</summary>
/// <remarks>
/// A waiting unit does not step aside: the game lets the moving vehicle yield, plan again and run into it again. The
/// camp defense keeps its posts off every lane (<see cref="TrafficLanes"/>), but the other units do not: on the low-oil
/// harness of B9 the army waiting at its staging point beyond the camp's exit, and technicians waiting beside the
/// buildings, kept the mobile headquarters of an outpost in the camp for the rest of the match (MLTI_08, Remnants,
/// start 1). A unit whose destination covers the lane of such a trip is sent to the cheapest tile within
/// <see cref="SearchCost"/> whose footprint stays off every lane, and it counts as yielding until the tiles it left are no
/// longer on a trip's lane. A unit that only passes a lane, toward a destination off it, is left alone. The lanes of the
/// tankers' shuttles and of the repair bays last for the whole match and are not yielded to, since a unit kept off
/// them would be kept off for good.
/// </remarks>
internal sealed class TrafficYield
{
    /// <summary>The route cost within which a tile off the lanes is searched: about 15 tiles.</summary>
    private const int SearchCost = 150;

    /// <summary>The distance in tiles that covers every tile within <see cref="SearchCost"/>.</summary>
    private const int SearchRadiusInTiles = SearchCost / 10 + 1;

    /// <summary>The most units sent aside in one decision.</summary>
    private const int MaximumOrdersPerDecision = 8;

    /// <summary>How long a unit sent aside is not sent again, while another manager may send it back: 7.5 s.</summary>
    private const int ReorderDelayTicks = 150;

    /// <summary>The units yielding, with the footprint each of them left and the tick of its order.</summary>
    private readonly Dictionary<Guid, (Rectangle Footprint, int Tick)> _yielding = [];

    /// <summary>Gets the units that yield to a trip; managers leave them where they were sent.</summary>
    internal IReadOnlyCollection<Guid> UnitIds => _yielding.Keys;

    /// <summary>Releases the units whose trip has ended and sends the units waiting on a trip's lane aside.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="units">The own ground units that may yield.</param>
    /// <param name="lanes">The lanes of the camp's traffic.</param>
    internal void Update(DecisionContext context, IReadOnlyList<AiMobileObservation> units, TrafficLanes lanes)
    {
        HashSet<Guid> present = [.. units.Select(unit => unit.Id)];
        foreach (Guid released in _yielding
            .Where(entry => !present.Contains(entry.Key) || !lanes.BlocksTrip(entry.Value.Footprint))
            .Select(entry => entry.Key)
            .ToArray())
        {
            _yielding.Remove(released);
        }

        AiSpatialQueries? spatial = null;
        var taken = new HashSet<Point>();
        int orders = 0;
        foreach (AiMobileObservation unit in units)
        {
            if (orders >= MaximumOrdersPerDecision || context.Commands.RemainingBudget == 0)
            {
                break;
            }

            Rectangle destination = Footprint(unit, AiGeometry.GetCell(unit.Destination));
            if (_yielding.TryGetValue(unit.Id, out var yielding) &&
                context.CurrentTick - yielding.Tick < ReorderDelayTicks || !lanes.BlocksTrip(destination))
            {
                continue;
            }

            spatial ??= context.World.CreateSpatialQueries(ignoreFogOfWar: true);
            if (FindTileOffLanes(spatial, unit, lanes, taken) is not Point target ||
                !context.Commands.Move(unit.Id, AiGeometry.GetPosition(target)).Accepted)
            {
                continue;
            }

            taken.Add(target);
            _yielding[unit.Id] = (destination, context.CurrentTick);
            orders++;
        }

        if (orders > 0)
        {
            context.World.Decisions.Record(nameof(CampDefenseManager), "YieldToTrip",
                "own units waited on the lane of a mobile extractor or headquarters driving to its site",
                values: new Dictionary<string, object?> { ["units"] = orders, ["yielding"] = _yielding.Count });
        }
    }

    /// <summary>Finds the cheapest tile near a unit whose footprint stays off every lane.</summary>
    /// <param name="spatial">The fog-free spatial queries of the decision.</param>
    /// <param name="unit">The unit to send aside.</param>
    /// <param name="lanes">The lanes of the camp's traffic.</param>
    /// <param name="taken">The tiles already chosen for other units in this decision.</param>
    /// <returns>The tile, ties broken by row and column, or null when none lies within <see cref="SearchCost"/>.</returns>
    private static Point? FindTileOffLanes(AiSpatialQueries spatial, AiMobileObservation unit, TrafficLanes lanes,
        IReadOnlySet<Point> taken)
    {
        Point start = AiGeometry.GetCell(unit.Position);
        AiPathCostMap reach = spatial.FindPathCosts(unit.DefinitionId, start, SearchCost);
        var area = new Rectangle(start.X - SearchRadiusInTiles, start.Y - SearchRadiusInTiles,
            2 * SearchRadiusInTiles + 1, 2 * SearchRadiusInTiles + 1);
        return reach.GetReachedAnchors(area)
            .Where(reached => !taken.Contains(reached.Anchor) && !lanes.Blocks(Footprint(unit, reached.Anchor)))
            .OrderBy(reached => reached.Cost)
            .ThenBy(reached => reached.Anchor.Y)
            .ThenBy(reached => reached.Anchor.X)
            .Select(reached => (Point?)reached.Anchor)
            .FirstOrDefault();
    }

    /// <summary>Gets the tiles a unit covers on an anchor cell.</summary>
    private static Rectangle Footprint(AiMobileObservation unit, Point anchor) =>
        AiGeometry.GetFootprintBounds(anchor, UnitDefinitionCatalog.Get(unit.DefinitionId).NavigationSizeInTiles);
}
