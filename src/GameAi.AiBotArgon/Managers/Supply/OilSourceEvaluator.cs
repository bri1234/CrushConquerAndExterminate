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

using GameAi.AiBotArgon.Managers.Opening;
using GameAi.AiBotArgon.Perception;
using GameAi.BuildingPlacement.CampLayout;
using GameAi.BuildingPlacement.Common;
using GameAi.BuildingPlacement.Headquarters;
using GameAi.BuildingPlacement.Oil;
using GameAi.TerrainAnalysis;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Enums;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Supply;

/// <summary>Ranks expansion sources using the current threats and cached travel costs.</summary>
internal sealed class OilSourceEvaluator(
    OutpostPlanner? outposts, IReadOnlyList<TerrainRegionEvaluation>? regionEvaluations,
    IReadOnlySet<Guid> campEdgeSources)
{
    /// <summary>The reach of the vehicle factory and the tanker routes, kept while the obstacles stay the same.</summary>
    private readonly RouteCostCache _routeCosts = new();

    /// <summary>Prepares terrain and edge classifications once for the chosen opening.</summary>
    internal static OilSourceEvaluator Create(AiWorldView world, OpeningManager opening, CampBuildingSet camp,
        OutpostPlanner outposts)
    {
        if (opening.Regions is not { } regions)
        {
            return new OilSourceEvaluator(null, null, new HashSet<Guid>());
        }

        IReadOnlySet<Guid> edgeSources = new HashSet<Guid>();
        var evaluations = TerrainRegionEvaluator.Evaluate(regions);
        if (opening.Site is { } site)
        {
            IReadOnlyList<AiOilPatchObservation> patches =
                PlacementMapSnapshot.Create(world, ignoreFogOfWar: true).OilPatches;
            edgeSources = CampEdgeOilSources.Find(world, regions, camp, site, patches,
                HeadquartersSiteOptions.Default);
            RecordCampEdgeSources(world, patches, edgeSources);
        }

        return new OilSourceEvaluator(outposts, evaluations, edgeSources);
    }

    /// <summary>Explains which oil sources rank as the camp's edge.</summary>
    /// <param name="world">The world view of the preparation.</param>
    /// <param name="patches">Every oil source.</param>
    /// <param name="edgeSources">The identifiers found at the camp edge.</param>
    private static void RecordCampEdgeSources(AiWorldView world, IReadOnlyList<AiOilPatchObservation> patches,
        IReadOnlySet<Guid> edgeSources)
    {
        if (!world.Decisions.IsEnabled)
        {
            return;
        }

        world.Decisions.Record(nameof(SupplyManager), "RateCampEdgeSources",
            "in the camp region near an entrance, without cutting it off; ranked after inside sources",
            values: new Dictionary<string, object?>
            {
                ["tiles"] = patches.Where(patch => edgeSources.Contains(patch.Id))
                    .Select(patch => (object?)AiGeometry.GetTile(patch.Position)).ToArray(),
            });
    }

    /// <summary>Shares the ranked candidates between expansion and the periodic outpost check.</summary>
    internal ((AiOilPatchObservation Patch, int? Cost)[] Sources, IReadOnlyDictionary<Guid, OilPatchSafety> Safety,
        (AiOilPatchObservation Patch, int? Cost)? Expansion) Evaluate(AiWorldView world, OpeningManager opening,
        CampBuildingSet camp, IReadOnlyList<AiOilPatchObservation> patches, bool mayExpand, bool checksOutpost,
        int routeLimit)
    {
        if (!mayExpand && !checksOutpost)
        {
            return ([], System.Collections.Immutable.ImmutableDictionary<Guid, OilPatchSafety>.Empty, null);
        }

        var safety = RateSources(world, opening, camp, patches);
        var sources = MeasureFreeSources(world, opening, camp, patches, safety);
        if (mayExpand)
        {
            foreach (var source in sources)
            {
                if (IsWithinRouteLimit(source, opening, safety, routeLimit))
                {
                    return (sources, safety, source);
                }
            }
        }

        return (sources, safety, null);
    }

    /// <summary>Measures the free sources with oil that a mobile extractor reaches from the vehicle factory.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="opening">The opening manager with the camp site.</param>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <param name="patches">Every oil source.</param>
    /// <param name="safety">The safety of every source relative to the camp.</param>
    /// <returns>
    /// With a camp site, the sources with the cheapest tanker route from the camp or an outpost to the extractor's
    /// approach cell, or null where no tanker gets there, the safest first, then by route cost and identifier. Without
    /// a site, the sources nearest the factory, without route costs.
    /// </returns>
    private (AiOilPatchObservation Patch, int? Cost)[] MeasureFreeSources(AiWorldView world, OpeningManager opening,
        CampBuildingSet camp, IReadOnlyList<AiOilPatchObservation> patches,
        IReadOnlyDictionary<Guid, OilPatchSafety> safety)
    {
        HashSet<Guid> claimed = world.OwnUnitObservations
            .Where(unit => AiDeployableVehicles.IsMobileOilExtractor(unit.DefinitionId))
            .Select(unit => unit.TargetEntityId).OfType<Guid>().ToHashSet();
        AiOilPatchObservation[] free = patches.Where(patch =>
            !claimed.Contains(patch.Id) && !patch.IsOccupied && !patch.IsBurning &&
            (patch.IsOilUnlimited || patch.OilContent > 0)).ToArray();
        AiStructureObservation? factory = world.OwnStructureObservations.FirstOrDefault(structure =>
            structure.DefinitionId == camp.VehicleFactoryDefinitionId &&
            structure.State == StructureState.Operational);
        if (factory is null)
        {
            return [];
        }

        AiSpatialQueries spatial = world.CreateSpatialQueries(ignoreFogOfWar: true);
        Point factoryTile = AiGeometry.GetTile(factory.Position);
        AiPathCostMap mobileReach = _routeCosts.Get(spatial, "traffic", camp.MobileOilExtractorDefinitionId, factoryTile,
            () => ExistingCampBuildings.FindTrafficReach(spatial, camp.MobileOilExtractorDefinitionId, factoryTile,
                skipEnclosedOrigins: true));
        free = free.Where(patch => mobileReach.GetCost(AiGeometry.GetTile(patch.Position)) is not null).ToArray();
        if (opening.Site is not { } site)
        {
            return [.. OilSourceRanking.Nearest(free, mobileReach, camp, spatial).Select(patch => (patch, (int?)null))];
        }

        AiPathCostMap[] routes = TankerRoutes(world, camp, site);
        return [.. free
            .Where(patch => safety.ContainsKey(patch.Id))
            .Select(patch =>
                (Patch: patch, Cost: CheapestRoute(routes, OilSourceRanking.ExtractorApproach(camp, patch))))
            .OrderBy(source => safety[source.Patch.Id])
            .ThenBy(source => source.Cost ?? int.MaxValue)
            .ThenBy(source => source.Patch.Id)];
    }

    /// <summary>Measures the tanker routes from the camp's power station and from every outpost headquarters.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <param name="site">The camp's headquarters site.</param>
    /// <returns>The path costs of a tanker, the camp's first.</returns>
    private AiPathCostMap[] TankerRoutes(AiWorldView world, CampBuildingSet camp, HeadquartersSite site)
    {
        AiSpatialQueries spatial = world.CreateSpatialQueries(ignoreFogOfWar: true);
        int tanker = camp.TankerDefinitionId;
        return
        [
            _routeCosts.Get(spatial, "traffic", tanker, site.PowerStationAnchor,
                () => ExistingCampBuildings.FindTrafficReach(spatial, tanker, site.PowerStationAnchor,
                    skipEnclosedOrigins: true)),
            .. (outposts?.Headquarters ?? []).Where(headquarters => headquarters.State == StructureState.Operational)
                .Select(headquarters => AiGeometry.GetTile(headquarters.Position))
                .Select(tile => _routeCosts.Get(spatial, "outpost", tanker, tile,
                    () => FindOutpostReach(spatial, tanker, tile))),
        ];
    }

    /// <summary>Measures the tanker routes from the nearest free tile beside an outpost headquarters that leads away.</summary>
    /// <remarks>
    /// The camp's routes start at its planned power station. An outpost's headquarters stands among its tower and power
    /// station, and the nearest free tile beside it can be a pocket closed in by them. On MLTI_05 the routes from such a
    /// pocket reached no source, so the outpost's own source counted as remote and a second mobile headquarters was
    /// ordered for it. A start counts when its routes reach the ring <see cref="OutpostPlanner.CampRadiusInTiles"/>
    /// tiles around the headquarters.
    /// </remarks>
    /// <param name="spatial">The fog-free spatial queries of the decision.</param>
    /// <param name="definitionId">The tanker definition.</param>
    /// <param name="headquarters">The anchor of the outpost headquarters.</param>
    /// <returns>The path costs, or the routes of the nearest free tile when none leads away.</returns>
    private static AiPathCostMap FindOutpostReach(AiSpatialQueries spatial, int definitionId, Point headquarters)
    {
        AiPathCostMap? nearest = null;
        for (int radius = 1; radius < OutpostPlanner.CampRadiusInTiles; radius++)
        {
            foreach (Point start in Ring(headquarters, radius))
            {
                AiPathCostMap reach = spatial.FindPathCosts(definitionId, start, int.MaxValue);
                if (reach.GetCost(start) is null)
                {
                    continue;
                }

                if (Ring(headquarters, OutpostPlanner.CampRadiusInTiles).Any(tile => reach.GetCost(tile) is not null))
                {
                    return reach;
                }

                nearest ??= reach;
            }
        }

        return nearest ?? spatial.FindPathCosts(definitionId, headquarters, int.MaxValue);
    }

    /// <summary>Enumerates the tiles at one Chebyshev distance from a center, row by row.</summary>
    /// <param name="center">The center tile.</param>
    /// <param name="radius">The distance, at least one.</param>
    /// <returns>The tiles of the ring; tiles off the map are included and simply not reached.</returns>
    private static IEnumerable<Point> Ring(Point center, int radius)
    {
        for (int y = center.Y - radius; y <= center.Y + radius; y++)
        {
            for (int x = center.X - radius; x <= center.X + radius; x++)
            {
                if (Math.Max(Math.Abs(x - center.X), Math.Abs(y - center.Y)) == radius)
                {
                    yield return new Point(x, y);
                }
            }
        }
    }

    /// <summary>Gets the cheapest route cost to a tile over several path cost maps.</summary>
    /// <param name="routes">The path costs from every base.</param>
    /// <param name="tile">The tile.</param>
    /// <returns>The cheapest cost, or null when no map reaches the tile.</returns>
    private static int? CheapestRoute(IEnumerable<AiPathCostMap> routes, Point tile) =>
        routes.Select(route => route.GetCost(tile)).Where(cost => cost is not null).Min();

    /// <summary>Checks whether a measured source qualifies for a new route: safe, and within the route limit.</summary>
    /// <param name="source">The source with its route cost.</param>
    /// <param name="opening">The opening manager with the camp site.</param>
    /// <param name="safety">The safety of every source.</param>
    /// <param name="limit">The maximum route cost.</param>
    /// <returns>Whether the source qualifies; without a camp site, every source the factory reaches does.</returns>
    internal static bool IsWithinRouteLimit((AiOilPatchObservation Patch, int? Cost) source, OpeningManager opening,
        IReadOnlyDictionary<Guid, OilPatchSafety> safety, int limit) =>
        opening.Site is null ||
        source.Cost <= limit && !safety[source.Patch.Id].IsThreatened;

    /// <summary>
    /// Updates threat ratings while retaining the opening's terrain and camp-region analysis and the camp's edge.
    /// </summary>
    internal IReadOnlyDictionary<Guid, OilPatchSafety> RateSources(AiWorldView world, OpeningManager opening,
        CampBuildingSet camp, IReadOnlyList<AiOilPatchObservation> patches)
    {
        if (opening.Site is not { } site || opening.Regions is not { } regions ||
            regionEvaluations is not { } evaluations)
        {
            return opening.OilSafety;
        }

        HeadquartersSiteOptions options = HeadquartersSiteOptions.Default;
        var checker = new BuildingSiteChecker(world.Spatial, regions, options.BuildingSpacingInTiles,
            options.ChokepointClearanceInTiles);
        var evaluator = new OilPatchSafetyEvaluator(regions, evaluations, checker, camp, options,
            world.VisibleEnemyUnitObservations, world.VisibleEnemyStructureObservations);
        return patches.ToDictionary(patch => patch.Id, patch => evaluator.Evaluate(
            AiGeometry.GetTile(patch.Position), site.HeadquartersAnchor, site.RegionId) with
            {
                IsAtCampEdge = campEdgeSources.Contains(patch.Id),
            });
    }
}
