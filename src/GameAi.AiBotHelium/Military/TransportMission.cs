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

using GameAi.AiBotHelium.Knowledge;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Combat;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotHelium.Military;

/// <summary>Where a drop lands and how the transporters fly there and back.</summary>
/// <param name="LandingRegionId">The region the passengers are put out in.</param>
/// <param name="LandingTile">The center tile of the landing region.</param>
/// <param name="LanePoint">The point on the approach lane the transporters pass on both ways.</param>
/// <param name="HomeTile">The center of the base rectangle, where the transporters land again.</param>
internal readonly record struct TransportPlan(int LandingRegionId, Point LandingTile, Point LanePoint, Point HomeTile);

/// <summary>Tracks a transport drop mission across decisions.</summary>
/// <param name="plan">The plan of the mission.</param>
/// <param name="transporterIds">The transporters that fly.</param>
/// <param name="cargoIds">The passengers on board at the start.</param>
internal sealed class TransportMission(TransportPlan plan, IEnumerable<Guid> transporterIds, IEnumerable<Guid> cargoIds)
{
    /// <summary>The enemy damage against aircraft from which a landing region is too dangerous.</summary>
    public const int MaximumLandingAntiAir = 11;

    /// <summary>The distance between two candidate lanes in tiles.</summary>
    public const int LaneStepInTiles = 20;

    /// <summary>The distance of the outermost candidate lanes from the map edge in tiles.</summary>
    public const int LaneMarginInTiles = 2;

    /// <summary>The route stops of one way, there or back.</summary>
    private const int StopsPerWay = 2;

    private readonly Guid[] _transporterIds = [.. transporterIds];
    private readonly Guid[] _cargoIds = [.. cargoIds];
    private Leg _leg;
    private uint _pathId;

    /// <summary>The parts of the mission.</summary>
    private enum Leg
    {
        /// <summary>The transporters fly to the landing region.</summary>
        Outbound,

        /// <summary>The transporters land and put the passengers out.</summary>
        Unloading,

        /// <summary>The transporters fly home.</summary>
        Returning,
    }

    /// <summary>Gets the plan of the mission.</summary>
    public TransportPlan Plan => plan;

    /// <summary>Gets the transporters that fly.</summary>
    public IReadOnlyList<Guid> TransporterIds => _transporterIds;

    /// <summary>Plans a drop for the current situation.</summary>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="regions">The region graph of the map.</param>
    /// <param name="home">The threat at home of the decision.</param>
    /// <returns>The plan, or null without a base, without enemy buildings or above a landing region with anti-air.</returns>
    public static TransportPlan? CreatePlan(Situation situation, RegionGraph regions, HomeDefense home)
    {
        ArgumentNullException.ThrowIfNull(situation);
        ArgumentNullException.ThrowIfNull(regions);
        ArgumentNullException.ThrowIfNull(home);

        int[] enemyRegionIds = Enumerable.Range(1, regions.RegionCount).Where(situation.HasEnemyBuildingsIn).ToArray();
        if (home.Base is not BaseRectangle rectangle || home.HomeRegionId == 0 || enemyRegionIds.Length == 0)
        {
            return null;
        }

        Point centroid = GetCentroid(regions, enemyRegionIds);
        int landingRegionId = FindLandingRegion(regions, enemyRegionIds, centroid);
        if (situation.GetHostileProfile(landingRegionId).GetDamage(DamageClass.Aircraft) >= MaximumLandingAntiAir)
        {
            return null;
        }

        (Point Tile, int AntiAir)[] buildings = situation.EnemyStructures
            .Where(structure => DefinitionTraits.GetTargetClass(structure.DefinitionId, DamageClass.Building) == DamageClass.Building)
            .Select(structure => (AiGeometry.GetTile(structure.Position), Effectiveness.ForStructure(structure)[DamageClass.Aircraft]))
            .ToArray();
        Point landing = regions.GetRegion(landingRegionId).CenterTile;
        Point lanePoint = FindLanePoint(centroid, landing, regions.GetRegion(home.HomeRegionId).CenterTile,
            regions.RegionMap.WidthInTiles, regions.RegionMap.HeightInTiles, buildings);
        return new TransportPlan(landingRegionId, landing, lanePoint, rectangle.Center);
    }

    /// <summary>Gets the centroid of the centers of some regions.</summary>
    /// <param name="regions">The region graph of the map.</param>
    /// <param name="regionIds">The regions, at least one.</param>
    /// <returns>The mean center tile, rounded down.</returns>
    public static Point GetCentroid(RegionGraph regions, IReadOnlyList<int> regionIds)
    {
        ArgumentNullException.ThrowIfNull(regions);
        ArgumentNullException.ThrowIfNull(regionIds);

        int sumX = 0;
        int sumY = 0;
        foreach (int regionId in regionIds)
        {
            Point center = regions.GetRegion(regionId).CenterTile;
            sumX += center.X;
            sumY += center.Y;
        }

        return new Point(sumX / regionIds.Count, sumY / regionIds.Count);
    }

    /// <summary>
    /// Finds the region farthest from the centroid that the regions with enemy buildings reach over
    /// edges every movement class can use.
    /// </summary>
    /// <param name="regions">The region graph of the map.</param>
    /// <param name="enemyRegionIds">The regions with enemy buildings, at least one.</param>
    /// <param name="centroid">The centroid of their centers.</param>
    /// <returns>The landing region; on a tie the one reached first.</returns>
    public static int FindLandingRegion(RegionGraph regions, IReadOnlyList<int> enemyRegionIds, Point centroid)
    {
        ArgumentNullException.ThrowIfNull(regions);
        ArgumentNullException.ThrowIfNull(enemyRegionIds);

        var visited = new bool[regions.RegionCount + 1];
        var queue = new Queue<int>();
        foreach (int regionId in enemyRegionIds)
        {
            visited[regionId] = true;
            queue.Enqueue(regionId);
        }

        int landingRegionId = enemyRegionIds[0];
        int largestDistance = -1;
        while (queue.TryDequeue(out int current))
        {
            Point center = regions.GetRegion(current).CenterTile;
            int distance = Math.Abs(center.X - centroid.X) + Math.Abs(center.Y - centroid.Y);
            if (distance > largestDistance)
            {
                largestDistance = distance;
                landingRegionId = current;
            }

            foreach (RegionEdge edge in regions.GetEdges(current))
            {
                if (edge.MovementMask == RegionGraph.AllMovementMask && !visited[edge.NeighborRegionId])
                {
                    visited[edge.NeighborRegionId] = true;
                    queue.Enqueue(edge.NeighborRegionId);
                }
            }
        }

        return landingRegionId;
    }

    /// <summary>Finds the point on the approach lane.</summary>
    /// <param name="centroid">The centroid of the regions with enemy buildings.</param>
    /// <param name="landing">The center of the landing region.</param>
    /// <param name="home">The center of the home region.</param>
    /// <param name="widthInTiles">The map width.</param>
    /// <param name="heightInTiles">The map height.</param>
    /// <param name="buildings">The tile and the effectiveness against aircraft of every enemy building.</param>
    /// <returns>
    /// Level with the centroid on the lane across the main direction; the first candidate lane when
    /// none lies on the landing region's side.
    /// </returns>
    public static Point FindLanePoint(Point centroid, Point landing, Point home, int widthInTiles, int heightInTiles,
        IReadOnlyList<(Point Tile, int AntiAir)> buildings)
    {
        ArgumentNullException.ThrowIfNull(buildings);

        bool isHorizontal = Math.Abs(landing.Y - home.Y) < Math.Abs(landing.X - home.X);
        int limit = isHorizontal ? heightInTiles : widthInTiles;
        int bestLane = LaneMarginInTiles;
        long bestScore = 0;
        for (int lane = LaneMarginInTiles; lane < limit - LaneMarginInTiles; lane += LaneStepInTiles)
        {
            long score = 0;
            foreach ((Point tile, int antiAir) in buildings)
            {
                long across = isHorizontal ? tile.X - centroid.X : tile.X - lane;
                long along = isHorizontal ? tile.Y - lane : tile.Y - centroid.Y;
                score += (across * across + along * along) * 1000 / Math.Max(antiAir, 1);
            }

            int center = isHorizontal ? centroid.Y : centroid.X;
            int target = isHorizontal ? landing.Y : landing.X;
            if (score > bestScore && (lane < center) == (target < center))
            {
                bestScore = score;
                bestLane = lane;
            }
        }

        return isHorizontal ? new Point(centroid.X, bestLane) : new Point(bestLane, centroid.Y);
    }

    /// <summary>Sends the transporters over the lane point to the landing region.</summary>
    /// <param name="commands">The command issuer of the decision; it needs two units of budget.</param>
    /// <param name="pathId">The identifier of the route.</param>
    /// <returns>Whether the route went out.</returns>
    public bool Start(AiCommandIssuer commands, uint pathId)
    {
        ArgumentNullException.ThrowIfNull(commands);
        return FlyRoute(commands, _transporterIds, pathId, plan.LandingTile);
    }

    /// <summary>Moves the mission on once its current part has ended.</summary>
    /// <param name="commands">The command issuer of the decision.</param>
    /// <param name="units">Helium's units of the decision by identifier.</param>
    /// <param name="roster">The squads; the dropped units leave its passengers.</param>
    /// <returns>Whether the mission is over: the transporters are home or lost.</returns>
    public bool Advance(AiCommandIssuer commands, IReadOnlyDictionary<Guid, AiMobileObservation> units, SquadRoster roster)
    {
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(units);
        ArgumentNullException.ThrowIfNull(roster);

        Guid[] transporters = _transporterIds.Where(units.ContainsKey).ToArray();
        if (transporters.Length == 0)
        {
            return true;
        }

        switch (_leg)
        {
            case Leg.Outbound:
                if (!DrivesRoute(transporters, units) && commands.UnloadTransportGroup(transporters).Accepted)
                {
                    _leg = Leg.Unloading;
                }

                return false;

            case Leg.Unloading:
                if (units.Values.Any(unit => unit.ContainerEntityId is Guid container && transporters.Contains(container)))
                {
                    if (!transporters.Any(id => units[id].IsUnloadRequested))
                    {
                        commands.UnloadTransportGroup(transporters);
                    }

                    return false;
                }

                roster.FormSquad(roster.Passengers, _cargoIds.Where(units.ContainsKey));
                if (FlyRoute(commands, transporters, roster.CreatePathId(), plan.HomeTile))
                {
                    _leg = Leg.Returning;
                }

                return false;

            default:
                return !DrivesRoute(transporters, units);
        }
    }

    /// <summary>Gets whether a transporter still drives the mission's current route.</summary>
    /// <param name="transporters">The living transporters.</param>
    /// <param name="units">Helium's units of the decision by identifier.</param>
    /// <returns>Whether any of them carries the route's identifier.</returns>
    private bool DrivesRoute(Guid[] transporters, IReadOnlyDictionary<Guid, AiMobileObservation> units) =>
        transporters.Any(id => units[id].RoutePathId == _pathId);

    /// <summary>Sends transporters on a route over the lane point to one destination.</summary>
    /// <param name="commands">The command issuer of the decision.</param>
    /// <param name="transporters">The transporters.</param>
    /// <param name="pathId">The identifier of the route.</param>
    /// <param name="destination">The tile the route ends on.</param>
    /// <returns>Whether both stops went out.</returns>
    private bool FlyRoute(AiCommandIssuer commands, Guid[] transporters, uint pathId, Point destination)
    {
        if (commands.RemainingBudget < StopsPerWay ||
            !commands.AppendRouteWaypointGroup(transporters, AiGeometry.GetPosition(plan.LanePoint), pathId).Accepted ||
            !commands.AppendRouteWaypointGroup(transporters, AiGeometry.GetPosition(destination), pathId).Accepted)
        {
            return false;
        }

        _pathId = pathId;
        return true;
    }
}
