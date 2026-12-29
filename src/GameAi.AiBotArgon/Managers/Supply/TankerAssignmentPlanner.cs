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

using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Entity;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Supply;

/// <summary>Tracks tanker assignments and retry intervals for one match.</summary>
internal sealed class TankerAssignmentPlanner
{
    /// <summary>How long no tanker is sent again to a power station the game refused one.</summary>
    private const int RefusedStationTicks = 60 * GameRules.TicksPerSecond;

    /// <summary>How long a tanker that cannot reach a needy route is not chosen as spare tanker again.</summary>
    private const int RefusedTankerTicks = 60 * GameRules.TicksPerSecond;

    /// <summary>How long a route whose extractor tankers cannot reach from its power station gets no tankers.</summary>
    private const int UnreachableRouteTicks = 5 * 60 * GameRules.TicksPerSecond;

    private int _nextRouteCheck;

    /// <summary>The power stations the game refused a tanker sent there, with the tick of the refusal.</summary>
    private readonly Dictionary<Guid, int> _refusedStations = [];

    /// <summary>The tanker last sent to its route's station, and that station.</summary>
    private (Guid Tanker, Guid Station)? _lastStationMove;

    /// <summary>The tankers that could not reach a needy route, with the tick of the refusal.</summary>
    private readonly Dictionary<Guid, int> _refusedTankers = [];

    /// <summary>The extractors tankers cannot reach from their route's power station, with the tick of the check.</summary>
    private readonly Dictionary<Guid, int> _unreachableExtractors = [];

    /// <summary>The spare tankers sent to a needy route, with that route's extractor and the tick.</summary>
    private readonly Dictionary<Guid, (Guid Extractor, int Tick)> _spareAssignments = [];

    /// <summary>Checks whether a recent failed assignment still blocks the route.</summary>
    internal bool IsBlocked(OilRoute route) => _unreachableExtractors.ContainsKey(route.Extractor.Id);

    /// <summary>Checks whether a refused tanker is still waiting for its retry.</summary>
    internal bool IsRefused(Guid tankerId) => _refusedTankers.ContainsKey(tankerId);

    /// <summary>Moves one free spare tanker to a route that has fewer tankers than desired.</summary>
    /// <remarks>
    /// The game keeps the other half of a tanker's shuttle and drives to the target given last. The tanker
    /// therefore gets the route's power station first and its extractor second.
    /// </remarks>
    internal bool AssignSpareTanker(DecisionContext context, IReadOnlyList<OilRoute> routes,
        IReadOnlyList<AiMobileObservation> tankers)
    {
        OilRoute? needy = MostUrgent(routes.Where(IsNeedy));
        if (needy?.PowerStation is not { } station || context.Commands.RemainingBudget < 2 ||
            FindSpareTanker(routes, tankers) is not (AiMobileObservation spare, string reason))
        {
            return false;
        }

        if (_spareAssignments.TryGetValue(spare.Id, out var sent) && sent.Extractor == needy.Extractor.Id)
        {
            RememberRefusal(context, spare, needy, station);
            return false;
        }

        if (spare.TankerPowerStationId != station.Id &&
            !context.Commands.AssignTanker(spare.Id, station.Id).Accepted)
        {
            return false;
        }

        if (!context.Commands.AssignTanker(spare.Id, needy.Extractor.Id).Accepted)
        {
            return false;
        }

        context.World.Decisions.Record(nameof(SupplyManager), "ReassignTanker", reason, spare.Id,
            needy.Extractor.Id, new Dictionary<string, object?>
            {
                ["fromExtractorId"] = spare.TankerOilExtractorId,
                ["fromPowerStationId"] = spare.TankerPowerStationId,
                ["load"] = spare.TankContent,
                ["targetRouteTankers"] = needy.TankerCount,
                ["targetRouteDesiredTankers"] = needy.DesiredTankers,
                ["targetExtractor"] = AiGeometry.GetTile(needy.Extractor.Position),
                ["targetPowerStation"] = AiGeometry.GetTile(station.Position),
            });
        _spareAssignments[spare.Id] = (needy.Extractor.Id, context.CurrentTick);
        return true;
    }

    /// <summary>Restores an idle route before improving one that already delivers.</summary>
    internal static OilRoute? MostUrgent(IEnumerable<OilRoute> candidates) =>
        candidates.OrderBy(route => route.TankerCount).FirstOrDefault();

    /// <summary>Reopens a blocked shuttle as soon as its docks reconnect, without testing paths every decision.</summary>
    internal void RecheckBlockedRoutes(DecisionContext context, OilRoute[] routes, int tankerId)
    {
        if (_unreachableExtractors.Count == 0 || context.CurrentTick < _nextRouteCheck) return;

        _nextRouteCheck = context.CurrentTick + 30 * GameRules.TicksPerSecond;
        foreach (var route in routes)
        {
            if (_unreachableExtractors.ContainsKey(route.Extractor.Id) && route.PowerStation is { } station &&
                IsRouteOpen(context.World, tankerId, route.Extractor, station))
            {
                _unreachableExtractors.Remove(route.Extractor.Id);
            }
        }
    }

    /// <summary>Checks whether a route lacks tankers and may get one.</summary>
    /// <param name="route">The route.</param>
    /// <returns>Whether the route has a power station, fewer tankers than desired and a reachable extractor.</returns>
    internal bool IsNeedy(OilRoute route) =>
        route.PowerStation is not null && route.TankerCount < route.DesiredTankers &&
        !_unreachableExtractors.ContainsKey(route.Extractor.Id);

    /// <summary>Remembers why a tanker sent to a route recently is spare again instead of serving it.</summary>
    /// <remarks>
    /// The game drops a target whose dock the tanker cannot reach, at once or after the tanker was blocked on its way,
    /// and sending the tanker again changes nothing. When the route's own power station reaches the extractor, the
    /// tanker itself is stuck, for example in the footprint of a new building, and is skipped for
    /// <see cref="RefusedTankerTicks"/>; otherwise the route gets no tanker for <see cref="UnreachableRouteTicks"/>.
    /// Only the game's answer counts: a tanker docking at a building stands on a tile the path search calls blocked.
    /// </remarks>
    /// <param name="context">The current decision.</param>
    /// <param name="tanker">The tanker sent to the route before.</param>
    /// <param name="route">The needy route.</param>
    /// <param name="station">The route's power station.</param>
    private void RememberRefusal(DecisionContext context, AiMobileObservation tanker, OilRoute route,
        AiStructureObservation station)
    {
        bool open = IsRouteOpen(context.World, tanker.DefinitionId, route.Extractor, station);
        DeferAssignment(tanker.Id, route, open, context.CurrentTick);
        if (!open)
        {
            context.World.Decisions.Record(nameof(SupplyManager), "RouteUnreachable",
                "tankers cannot reach the extractor from its power station", route.Extractor.Id, station.Id);
            return;
        }

        context.World.Decisions.Record(nameof(SupplyManager), "TankerRefused",
            "the game dropped the extractor the tanker was sent to", tanker.Id, route.Extractor.Id,
            new Dictionary<string, object?> { ["tile"] = AiGeometry.GetTile(tanker.Position) });
    }

    /// <summary>Delays the failed tanker on open routes, or the whole route if its docks are disconnected.</summary>
    internal void DeferAssignment(Guid tankerId, OilRoute route, bool routeOpen, int tick)
    {
        if (routeOpen)
        {
            _refusedTankers[tankerId] = tick;
        }
        else
        {
            _unreachableExtractors[route.Extractor.Id] = tick;
        }
    }

    /// <summary>Checks whether a tanker can drive from a power station's dock to an extractor's dock.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="tankerDefinitionId">The tanker definition.</param>
    /// <param name="extractor">The extractor.</param>
    /// <param name="station">The power station.</param>
    /// <returns>Whether no blocked path between both docks is known; an exhausted search counts as open.</returns>
    private static bool IsRouteOpen(AiWorldView world, int tankerDefinitionId, AiStructureObservation extractor,
        AiStructureObservation station) =>
        !AiDocking.TryGetApproachTile(extractor.DefinitionId, AiGeometry.GetTile(extractor.Position), out Point dock) ||
        !AiDocking.TryGetApproachTile(station.DefinitionId, AiGeometry.GetTile(station.Position), out Point start) ||
        world.Spatial.FindPathCost(tankerDefinitionId, start, dock).Status != AiSpatialQueryStatus.Unreachable;

    /// <summary>Forgets sent and refused tankers and unreachable routes once their waiting time is over.</summary>
    /// <param name="tick">The current tick.</param>
    internal void ForgetExpiredRefusals(int tick)
    {
        foreach (Guid expired in _spareAssignments.Where(entry => tick - entry.Value.Tick >= RefusedTankerTicks)
            .Select(entry => entry.Key).ToArray())
        {
            _spareAssignments.Remove(expired);
        }

        foreach (Guid expired in _refusedTankers.Where(entry => tick - entry.Value >= RefusedTankerTicks)
            .Select(entry => entry.Key).ToArray())
        {
            _refusedTankers.Remove(expired);
        }

        foreach (Guid expired in _unreachableExtractors.Where(entry => tick - entry.Value >= UnreachableRouteTicks)
            .Select(entry => entry.Key).ToArray())
        {
            _unreachableExtractors.Remove(expired);
        }
    }

    /// <summary>Sends one tanker that still delivers to a farther power station to the station of its route.</summary>
    /// <remarks>
    /// The game keeps a tanker's power station until told otherwise, so when a nearer station is built, for example
    /// the one of a new route, the tankers of an older route keep their longer trip. A loaded tanker gets only the
    /// new station; an empty one gets the station first and its extractor last, because the game drives to the
    /// target given last.
    /// </remarks>
    internal void MoveTankerToRouteStation(DecisionContext context, IReadOnlyList<OilRoute> routes,
        IReadOnlyList<AiStructureObservation> stations, IReadOnlyList<AiMobileObservation> tankers)
    {
        RememberRefusedStation(context, tankers);
        if (context.Commands.RemainingBudget < 2 ||
            FindMisdirectedTanker(routes, stations, tankers, _refusedStations.Keys.ToHashSet()) is not
                (AiMobileObservation tanker, OilRoute route) ||
            route.PowerStation is not { } station)
        {
            return;
        }

        if (!context.Commands.AssignTanker(tanker.Id, station.Id).Accepted ||
            tanker.TankContent == 0 && !context.Commands.AssignTanker(tanker.Id, route.Extractor.Id).Accepted)
        {
            return;
        }

        _lastStationMove = (tanker.Id, station.Id);
        context.World.Decisions.Record(nameof(SupplyManager), "MoveTankerToRouteStation",
            "the tanker delivers to a farther power station than its route's own", tanker.Id, station.Id,
            new Dictionary<string, object?>
            {
                ["fromPowerStationId"] = tanker.TankerPowerStationId,
                ["load"] = tanker.TankContent,
                ["extractor"] = AiGeometry.GetTile(route.Extractor.Position),
                ["powerStation"] = AiGeometry.GetTile(station.Position),
            });
    }

    /// <summary>Notices that the game refused the tanker last sent to a station, and keeps the station free.</summary>
    /// <remarks>
    /// The game drops a station at once when its dock cannot be reached and gives the tanker another one, and after
    /// a jam it drops the station the tanker could not reach. Sending the tanker back every decision would only
    /// repeat this, so the refused station gets no tanker for a minute.
    /// </remarks>
    /// <param name="context">The current decision.</param>
    /// <param name="tankers">The own tankers.</param>
    private void RememberRefusedStation(DecisionContext context, IReadOnlyList<AiMobileObservation> tankers)
    {
        foreach (Guid expired in _refusedStations
            .Where(refusal => context.CurrentTick - refusal.Value >= RefusedStationTicks)
            .Select(refusal => refusal.Key).ToArray())
        {
            _refusedStations.Remove(expired);
        }

        if (_lastStationMove is not (Guid tankerId, Guid stationId))
        {
            return;
        }

        _lastStationMove = null;
        if (tankers.FirstOrDefault(tanker => tanker.Id == tankerId) is { } moved &&
            moved.TankerPowerStationId != stationId)
        {
            _refusedStations[stationId] = context.CurrentTick;
            context.World.Decisions.Record(nameof(SupplyManager), "StationRefused",
                "the game gave the tanker another power station", tankerId, stationId);
        }
    }

    /// <summary>Finds a tanker that delivers to a farther power station than the one its route pairs it with.</summary>
    /// <param name="routes">The current routes.</param>
    /// <param name="stations">The operational power stations.</param>
    /// <param name="tankers">The own tankers.</param>
    /// <param name="refusedStations">The stations the game recently refused a tanker.</param>
    /// <returns>The tanker and its route, or null when none uses a farther station and can switch now.</returns>
    internal static (AiMobileObservation Tanker, OilRoute Route)? FindMisdirectedTanker(IReadOnlyList<OilRoute> routes,
        IReadOnlyList<AiStructureObservation> stations, IReadOnlyList<AiMobileObservation> tankers,
        IReadOnlySet<Guid> refusedStations)
    {
        foreach (OilRoute route in routes)
        {
            if (route.PowerStation is not { } station || refusedStations.Contains(station.Id))
            {
                continue;
            }

            int routeDistance = AiGeometry.GetSquaredTileDistance(station.Position, route.Extractor.Position);
            foreach (AiMobileObservation tanker in tankers)
            {
                if (tanker.TankerOilExtractorId != route.Extractor.Id ||
                    tanker.TankerPowerStationId is not Guid current || current == station.Id ||
                    !CanSwitchStation(tanker))
                {
                    continue;
                }

                AiStructureObservation? currentStation = stations.FirstOrDefault(other => other.Id == current);
                if (currentStation is null || routeDistance <
                    AiGeometry.GetSquaredTileDistance(currentStation.Position, route.Extractor.Position))
                {
                    return (tanker, route);
                }
            }
        }

        return null;
    }

    /// <summary>Checks whether a tanker can change its power station now without leaving a dock.</summary>
    /// <param name="tanker">The tanker.</param>
    /// <returns>Whether an empty tanker is free or a loaded one is still on its way to unload.</returns>
    private static bool CanSwitchStation(AiMobileObservation tanker) =>
        tanker.TankContent == 0
            ? IsFree(tanker)
            : tanker.TankerState is TankerState.TravellingToPowerStation or TankerState.WaitingForPowerStation;

    /// <summary>Chooses a spare tanker that can leave its route now without wasting a trip.</summary>
    /// <param name="routes">The current routes.</param>
    /// <param name="tankers">The own tankers.</param>
    /// <returns>The tanker and the reason, or null when no spare tanker is free right now.</returns>
    internal static (AiMobileObservation Tanker, string Reason)? FindSpareTanker(IReadOnlyList<OilRoute> routes,
        IReadOnlyList<AiMobileObservation> tankers)
    {
        AiMobileObservation[] free = tankers.Where(tanker => IsFree(tanker) && IsSpare(tanker, routes)).ToArray();
        if (free.FirstOrDefault(tanker => routes.All(route => route.Extractor.Id != tanker.TankerOilExtractorId))
            is { } withoutRoute)
        {
            return (withoutRoute, "empty tanker without a route");
        }

        return free.FirstOrDefault() is { } surplus ? (surplus, "surplus tanker of another route") : null;
    }

    /// <summary>Checks whether a tanker serves no active route or a route with more tankers than desired.</summary>
    internal static bool IsSpare(AiMobileObservation tanker, IReadOnlyList<OilRoute> routes)
    {
        OilRoute? route = routes.FirstOrDefault(route => route.Extractor.Id == tanker.TankerOilExtractorId);
        return route is null || route.TankerCount > route.DesiredTankers;
    }

    /// <summary>Checks whether a tanker is empty and outside a dock, so that a new target wastes no cargo.</summary>
    private static bool IsFree(AiMobileObservation tanker) =>
        tanker.TankContent == 0 && tanker.TankerState is TankerState.Idle or TankerState.TravellingToOilExtractor or
            TankerState.WaitingForOilExtractor;
}
