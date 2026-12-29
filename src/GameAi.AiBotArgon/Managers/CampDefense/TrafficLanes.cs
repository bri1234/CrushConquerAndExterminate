/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.BuildingPlacement.Common;
using GameCoreLib.Actions;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.CampDefense;

/// <summary>Finds the routes of the camp's own traffic, which defenders must not wait on.</summary>
/// <remarks>
/// A defender idling on a post does not step aside: the game lets the moving vehicle yield, plan again and run into
/// it again. A mobile extractor on MLTI_08 never reached its source because of a defender on an open route, and
/// with more defenders the tankers of a second oil route delivered up to 8 % less. Every route a tanker shuttles on
/// and the route of every mobile extractor driving to its source therefore form a lane: the shortest route widened
/// by one tile to each side of the vehicle. A tanker that sets off to its extractor from off its route's lane, such as
/// a new one leaving the power station, gets a lane of its own for that trip: on MLTI_04 a new tanker came out on the
/// far side of the power station, a defender waited in the corridor of one tile beside it, and the tanker never
/// delivered. The route of a mobile headquarters to its anchor is a lane as well: on MLTI_04 under fog a defender
/// waited in a passage three tiles wide, and the opening's headquarters never got past. A lane is searched once and
/// kept while its vehicles use it and the buildings stay the same. The approach tile of every repair bay and the
/// tiles around it are kept free as well: a defender waiting there made every vehicle that came for repair give up a
/// few tiles short of the entrance. The trips of mobile extractors and mobile headquarters last only until the vehicle
/// deploys; other units step off their lanes for that time (<see cref="TrafficYield"/>).
/// </remarks>
internal sealed class TrafficLanes
{
    /// <summary>The search budget of one route.</summary>
    private const int RouteSearchBudget = 8192;

    /// <summary>The lane tiles of every route in use, by the route's two ends.</summary>
    private readonly Dictionary<(Guid From, Guid To), Point[]> _lanes = [];

    /// <summary>The destination each mobile headquarters' lane was searched for.</summary>
    private readonly Dictionary<Guid, Point> _headquartersDestinations = [];

    /// <summary>The tiles of every lane together.</summary>
    private HashSet<Point> _tiles = [];

    /// <summary>The tiles of the lanes of mobile extractors and mobile headquarters driving to their sites.</summary>
    private HashSet<Point> _tripTiles = [];

    /// <summary>Gets a number that changes whenever the lanes of the trips change.</summary>
    internal int TripVersion { get; private set; }

    /// <summary>Recognizes the routes in use and searches the lanes of new ones.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <param name="buildingsChanged">Whether buildings appeared or vanished, which can change every route.</param>
    /// <returns>Whether the lane tiles changed.</returns>
    internal bool Update(DecisionContext context, CampBuildingSet camp, bool buildingsChanged)
    {
        if (buildingsChanged)
        {
            _lanes.Clear();
            _headquartersDestinations.Clear();
        }

        var used = new HashSet<(Guid From, Guid To)>();
        var trips = new HashSet<(Guid From, Guid To)>();
        AiSpatialQueries spatial = context.World.Spatial;
        foreach (AiMobileObservation tanker in context.World.OwnUnitObservations.Where(unit => unit.IsOilTanker))
        {
            if (tanker.TankerOilExtractorId is not Guid extractorId ||
                tanker.TankerPowerStationId is not Guid stationId ||
                FindApproach(context.World, extractorId) is not Point extractor ||
                FindApproach(context.World, stationId) is not Point station)
            {
                continue;
            }

            var key = (extractorId, stationId);
            used.Add(key);
            if (!_lanes.ContainsKey(key))
            {
                _lanes.Add(key, FindLane(spatial, camp.TankerDefinitionId, extractor, station));
            }

            // The lane of the trip starts where the tanker was when it set off, so it does not follow the tanker.
            var trip = (tanker.Id, extractorId);
            if (tanker.TankerState == TankerState.TravellingToOilExtractor &&
                (_lanes.ContainsKey(trip) || !_lanes[key].Contains(AiGeometry.GetTile(tanker.Position))))
            {
                used.Add(trip);
                if (!_lanes.ContainsKey(trip))
                {
                    _lanes.Add(trip, FindLane(spatial, tanker.DefinitionId, AiGeometry.GetCell(tanker.Position),
                        extractor));
                }
            }
        }

        foreach (AiMobileObservation vehicle in context.World.OwnUnitObservations.Where(unit =>
            AiDeployableVehicles.IsMobileOilExtractor(unit.DefinitionId) &&
            unit.PendingActionKind == UnitActionKind.DeployOilExtractor))
        {
            if (vehicle.TargetEntityId is not Guid sourceId)
            {
                continue;
            }

            // The lane starts where the vehicle was when it set off, so it does not follow the vehicle.
            var key = (vehicle.Id, sourceId);
            used.Add(key);
            trips.Add(key);
            if (!_lanes.ContainsKey(key))
            {
                _lanes.Add(key, FindLane(spatial, vehicle.DefinitionId, AiGeometry.GetCell(vehicle.Position),
                    AiGeometry.GetCell(vehicle.Destination)));
            }
        }

        foreach (AiMobileObservation vehicle in context.World.OwnUnitObservations.Where(unit =>
            AiDeployableVehicles.IsMobileHeadquarters(unit.DefinitionId) && unit.Destination != unit.Position))
        {
            // As for the mobile extractor, the lane starts where the vehicle was when it set off. A new destination
            // gives a new lane: a vehicle leaving its factory first drives to the factory's exit.
            var key = (vehicle.Id, Guid.Empty);
            used.Add(key);
            trips.Add(key);
            Point destination = AiGeometry.GetCell(vehicle.Destination);
            if (!_lanes.ContainsKey(key) || _headquartersDestinations[vehicle.Id] != destination)
            {
                _headquartersDestinations[vehicle.Id] = destination;
                _lanes[key] = FindLane(spatial, vehicle.DefinitionId, AiGeometry.GetCell(vehicle.Position),
                    destination);
                context.World.Decisions.Record(nameof(CampDefenseManager), "HeadquartersLane",
                    "a mobile headquarters drives to its site", vehicle.Id, values: new Dictionary<string, object?>
                    {
                        ["from"] = AiGeometry.GetCell(vehicle.Position),
                        ["to"] = AiGeometry.GetCell(vehicle.Destination),
                        ["tiles"] = _lanes[key].Length,
                    });
            }
        }

        foreach (AiStructureObservation repairBay in context.World.OwnStructureObservations.Where(structure =>
            structure.State == StructureState.Operational &&
            BuildingDefinitionCatalog.TryGet(structure.DefinitionId, out BuildingDefinition? building) &&
            building.IsRepairBay))
        {
            var key = (repairBay.Id, repairBay.Id);
            used.Add(key);
            if (!_lanes.ContainsKey(key) && FindApproach(context.World, repairBay.Id) is Point approach)
            {
                _lanes.Add(key, [.. Around(approach)]);
            }
        }

        foreach ((Guid From, Guid To) unused in _lanes.Keys.Where(key => !used.Contains(key)).ToArray())
        {
            _lanes.Remove(unused);
            if (unused.To == Guid.Empty)
            {
                _headquartersDestinations.Remove(unused.From);
            }
        }

        HashSet<Point> tripTiles = [.. trips.SelectMany(trip => _lanes[trip])];
        if (!tripTiles.SetEquals(_tripTiles))
        {
            _tripTiles = tripTiles;
            TripVersion++;
        }

        HashSet<Point> tiles = [.. _lanes.Values.SelectMany(lane => lane)];
        if (tiles.SetEquals(_tiles))
        {
            return false;
        }

        _tiles = tiles;
        return true;
    }

    /// <summary>Gets whether a unit footprint covers a lane tile.</summary>
    /// <param name="footprint">The footprint of a unit on a post.</param>
    /// <returns>Whether the unit would stand in the way of the camp's traffic.</returns>
    internal bool Blocks(Rectangle footprint) => Covers(_tiles, footprint);

    /// <summary>Gets whether a unit footprint covers the lane of a mobile extractor or headquarters on its trip.</summary>
    /// <param name="footprint">The footprint of a unit.</param>
    /// <returns>Whether the unit would stand in the way of a vehicle driving to its site.</returns>
    internal bool BlocksTrip(Rectangle footprint) => Covers(_tripTiles, footprint);

    /// <summary>Gets whether a footprint covers one of some tiles.</summary>
    private static bool Covers(HashSet<Point> tiles, Rectangle footprint)
    {
        for (int row = footprint.Top; row < footprint.Bottom; row++)
        {
            for (int column = footprint.Left; column < footprint.Right; column++)
            {
                if (tiles.Contains(new Point(column, row)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Gets a tile and its eight neighbors.</summary>
    /// <param name="center">The center tile.</param>
    /// <returns>The nine tiles.</returns>
    private static IEnumerable<Point> Around(Point center)
    {
        for (int row = center.Y - 1; row <= center.Y + 1; row++)
        {
            for (int column = center.X - 1; column <= center.X + 1; column++)
            {
                yield return new Point(column, row);
            }
        }
    }

    /// <summary>Gets the tile where a vehicle drives into an operational extractor, power station or repair bay.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="structureId">The extractor or power station.</param>
    /// <returns>The approach tile, or null when the structure is gone or has none.</returns>
    private static Point? FindApproach(AiWorldView world, Guid structureId) =>
        world.OwnStructureObservations.FirstOrDefault(structure =>
                structure.Id == structureId && structure.State == StructureState.Operational) is { } structure &&
            AiDocking.TryGetApproachTile(structure.DefinitionId, AiGeometry.GetTile(structure.Position),
                out Point approach)
            ? approach
            : null;

    /// <summary>Finds the shortest route of a vehicle, widened by one tile to each side of its footprint.</summary>
    /// <param name="spatial">The fog-safe spatial queries of the decision.</param>
    /// <param name="unitDefinitionId">The vehicle.</param>
    /// <param name="start">The start anchor.</param>
    /// <param name="end">The end anchor.</param>
    /// <returns>The lane tiles, or none when no route is known.</returns>
    private static Point[] FindLane(AiSpatialQueries spatial, int unitDefinitionId, Point start, Point end)
    {
        AiPathResult route = spatial.FindPath(unitDefinitionId, start, end, RouteSearchBudget);
        if (route.Status != AiSpatialQueryStatus.Reachable)
        {
            return [];
        }

        int size = UnitDefinitionCatalog.Get(unitDefinitionId).NavigationSizeInTiles;
        var tiles = new HashSet<Point>();
        foreach (Point tile in route.Tiles)
        {
            Rectangle lane = AiGeometry.GetFootprintBounds(tile, size);
            lane.Inflate(1, 1);
            for (int row = lane.Top; row < lane.Bottom; row++)
            {
                for (int column = lane.Left; column < lane.Right; column++)
                {
                    tiles.Add(new Point(column, row));
                }
            }
        }

        return [.. tiles];
    }
}
