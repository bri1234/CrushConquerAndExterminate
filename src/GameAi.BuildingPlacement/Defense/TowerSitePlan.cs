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

using GameAi.BuildingPlacement.CampLayout;
using GameAi.BuildingPlacement.Common;
using GameAi.BuildingPlacement.Headquarters;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Map.Analysis;
using Microsoft.Xna.Framework;

namespace GameAi.BuildingPlacement.Defense;

/// <summary>Tells why a tower site was chosen.</summary>
public enum TowerSiteKind
{
    /// <summary>The site flanks a camp entrance.</summary>
    Entrance,

    /// <summary>The site stands above a cliff and fires down over it.</summary>
    Cliff,
}

/// <summary>One tower site for the camp.</summary>
/// <param name="Anchor">The anchor tile of the tower.</param>
/// <param name="Kind">Why the site was chosen.</param>
/// <param name="Entrance">The entrance the site flanks, or null for a cliff site.</param>
public sealed record TowerSite(Point Anchor, TowerSiteKind Kind, CampEntrance? Entrance = null);

/// <summary>Chooses the tower sites of a camp before it is built.</summary>
/// <remarks>
/// <para>
/// The entrances come first: every camp entrance within reach gets a pair of towers on its flanks, or a single tower
/// where a pair does not fit (<see cref="DefenseTowerSitePlanner"/>), the entrance nearest to the headquarters by
/// route first. Towers on the camp's high ground that fire down over a cliff follow with lower priority
/// (<see cref="CliffTowerSiteFinder"/>). Every site lies within the construction range of the planned camp, keeps
/// the traffic routes open.
/// </para>
/// </remarks>
public static class TowerSitePlan
{
    /// <summary>The number of entrances that get towers at most.</summary>
    private const int MaximumEntrances = 3;

    /// <summary>The number of cliff sites at most.</summary>
    private const int MaximumCliffSites = 2;

    /// <summary>The valid entrance alternatives shown per entrance in diagnostics.</summary>
    private const int MaximumDiagnosticCandidatesPerEntrance = 8;

    /// <summary>Chooses the tower sites around a planned camp.</summary>
    /// <param name="world">The world view of the preparation.</param>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <param name="site">The chosen headquarters site with its trial layout.</param>
    /// <param name="regions">The terrain regions of the map.</param>
    /// <param name="towerDefinitionId">The tower the sites are checked with.</param>
    /// <param name="diagnostics">Optional ratings captured during site selection.</param>
    /// <returns>The sites in the order they are used: entrances first, then cliffs.</returns>
    public static IReadOnlyList<TowerSite> Create(AiWorldView world, CampBuildingSet camp, HeadquartersSite site,
        RegionMap regions, int towerDefinitionId, TowerSiteDiagnostics? diagnostics = null)
    {
        AiSpatialQueries spatial = world.CreateSpatialQueries(ignoreFogOfWar: true);
        PlacementMapSnapshot map = PlacementMapSnapshot.Create(world, ignoreFogOfWar: true);
        DefenseTowerSiteOptions options = DefenseTowerSiteOptions.Default;
        HeadquartersSiteOptions layoutOptions = HeadquartersSiteOptions.Default with
        {
            ConnectivityRadiusInTiles = options.EntranceRadiusInTiles + options.SearchRadiusInTiles,
        };
        AiPathCostMap traffic = ExistingCampBuildings.FindTrafficReach(spatial, camp.MobileHeadquartersDefinitionId,
            site.HeadquartersAnchor);
        AiPathCostMap tankers = spatial.FindPathCosts(camp.TankerDefinitionId, traffic.Start, int.MaxValue);
        CampEntrance[] entrances = [.. new CampEntranceFinder(regions, traffic, options)
            .Find(site.HeadquartersAnchor, site.Layout)
            .OrderBy(entrance => traffic.GetCost(entrance.Center))
            .ThenBy(entrance => entrance.Id)];
        Point[] exits = [.. entrances.Select(entrance => entrance.Center)];

        var sites = new List<TowerSite>();
        var planner = new DefenseTowerSitePlanner(spatial, regions, map.GetTerrain, camp, traffic, tankers, layoutOptions, options);
        foreach (CampEntrance entrance in entrances)
        {
            var request = new DefenseTowerSiteRequest(towerDefinitionId, entrance, site.Layout, Towers(sites, towerDefinitionId),
                [], new HashSet<Point>(), exits, AllowSingleTower: true, PlanAhead: true);
            IReadOnlyList<DefenseTowerSiteCandidate> candidates = planner.FindCandidates(
                request,
                maximumCandidates: diagnostics is null ? 1 : MaximumDiagnosticCandidatesPerEntrance,
                diagnostics: diagnostics);
            if (candidates.Count > 0)
            {
                DefenseTowerSiteCandidate candidate = candidates[0];
                diagnostics?.Record(new TowerSiteRating(
                    TowerSiteKind.Entrance, candidate.LeftAnchor, candidate.RightAnchor,
                    candidate.Score, IsSelected: true, EntranceId: entrance.Id));
                sites.Add(new TowerSite(candidate.LeftAnchor, TowerSiteKind.Entrance, entrance));
                if (candidate.RightAnchor is { } right)
                {
                    sites.Add(new TowerSite(right, TowerSiteKind.Entrance, entrance));
                }

                if (sites.Count >= 2 * MaximumEntrances)
                {
                    break;
                }
            }
        }

        IReadOnlyList<Point> cliffs = new CliffTowerSiteFinder(spatial, regions, map.GetTerrain, camp, traffic, tankers, layoutOptions)
            .Find(towerDefinitionId, site.Layout, Towers(sites, towerDefinitionId), exits, MaximumCliffSites,
                diagnostics);
        sites.AddRange(cliffs.Select(anchor => new TowerSite(anchor, TowerSiteKind.Cliff)));
        return sites;
    }

    /// <summary>Describes the chosen sites as planned buildings.</summary>
    /// <param name="sites">The sites chosen so far.</param>
    /// <param name="towerDefinitionId">The tower the sites are checked with.</param>
    /// <returns>One tower per site.</returns>
    private static CampLayoutBuilding[] Towers(IEnumerable<TowerSite> sites, int towerDefinitionId) =>
        [.. sites.Select(site => new CampLayoutBuilding(towerDefinitionId, site.Anchor))];
}
