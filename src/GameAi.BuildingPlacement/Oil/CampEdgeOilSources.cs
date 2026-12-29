/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.BuildingPlacement.CampLayout;
using GameAi.BuildingPlacement.Common;
using GameAi.BuildingPlacement.Headquarters;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Map.Analysis;
using Microsoft.Xna.Framework;

namespace GameAi.BuildingPlacement.Oil;

/// <summary>Finds the oil sources at the edge of a camp: in the camp region, but too close to an entrance to count as inside.</summary>
/// <remarks>
/// A source counts as inside the camp only when its extractor keeps the regular chokepoint clearance. A source next
/// to an entrance is still far better protected and closer than one in a foreign region, so the expansion ranks it
/// between the two (<see cref="OilPatchSafety.IsAtCampEdge"/>). It uses the relaxed clearance of the headquarters
/// site selection and, like it, keeps every entrance open: an extractor that would cut off an entrance is no edge
/// source. The facts depend only on the terrain and the camp site, so they are found once per camp.
/// </remarks>
public static class CampEdgeOilSources
{
    /// <summary>Finds the edge sources of a camp.</summary>
    /// <param name="world">The world view; its path search measures the camp's traffic without fog of war.</param>
    /// <param name="regions">The analyzed terrain regions.</param>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <param name="site">The camp's headquarters site.</param>
    /// <param name="patches">The oil sources to check.</param>
    /// <param name="options">The site options with the regular and the relaxed chokepoint clearance.</param>
    /// <returns>The identifiers of the edge sources.</returns>
    public static IReadOnlySet<Guid> Find(AiWorldView world, RegionMap regions, CampBuildingSet camp,
        HeadquartersSite site, IEnumerable<AiOilPatchObservation> patches, HeadquartersSiteOptions options)
    {
        AiSpatialQueries spatial = world.CreateSpatialQueries(ignoreFogOfWar: true);
        var sites = new BuildingSiteChecker(spatial, regions, options.BuildingSpacingInTiles,
            options.ChokepointClearanceInTiles);
        AiOilPatchObservation[] candidates = patches.Where(patch => IsCandidate(sites, camp, site, options,
            AiGeometry.GetTile(patch.Position))).ToArray();
        if (candidates.Length == 0)
        {
            return new HashSet<Guid>();
        }

        AiPathCostMap traffic = ExistingCampBuildings.FindTrafficReach(spatial,
            camp.MobileHeadquartersDefinitionId, site.HeadquartersAnchor);
        AiPathCostMap tankers = spatial.FindPathCosts(camp.TankerDefinitionId, traffic.Start, int.MaxValue);
        var access = new CampLayoutAccess(sites, regions, tankers, traffic, camp, options);
        return candidates
            .Where(patch => access.KeepsEntrancesOpen(site.HeadquartersAnchor, site.RegionId,
                new CampLayoutBuilding(camp.OilExtractorDefinitionId, AiGeometry.GetTile(patch.Position))))
            .Select(patch => patch.Id)
            .ToHashSet();
    }

    /// <summary>
    /// Gets whether an extractor on a source lies in the camp region with the relaxed clearance but not with the
    /// regular one, within the radius that counts as the camp.
    /// </summary>
    private static bool IsCandidate(BuildingSiteChecker sites, CampBuildingSet camp, HeadquartersSite site,
        HeadquartersSiteOptions options, Point source) =>
        site.RegionId > 0 &&
        BuildingSiteChecker.GetChebyshevDistance(source, site.HeadquartersAnchor) <= options.ConnectivityRadiusInTiles &&
        sites.GetRegionId(camp.OilExtractorDefinitionId, source, options.FallbackChokepointClearanceInTiles) ==
            site.RegionId &&
        sites.GetRegionId(camp.OilExtractorDefinitionId, source, options.ChokepointClearanceInTiles) != site.RegionId;
}
