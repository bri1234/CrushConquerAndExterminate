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
using GameAi.BuildingPlacement.Defense;
using GameAi.BuildingPlacement.Headquarters;
using GameAi.BuildingPlacement.Oil;
using GameAi.TerrainAnalysis;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Map.Analysis;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotHelium.Economy;

/// <summary>
/// Holds the camp Helium plans before the first decision: the headquarters site with its trial
/// layout, the safety of every oil source and the reserved tower sites.
/// </summary>
internal sealed class CampPlan
{
    /// <summary>Creates a plan.</summary>
    /// <param name="site">The chosen headquarters site, or null when none was found.</param>
    /// <param name="oilSafety">The safety of every oil source relative to the site.</param>
    /// <param name="towerSites">The reserved tower sites in the order towers take them.</param>
    private CampPlan(HeadquartersSite? site, IReadOnlyDictionary<Guid, OilPatchSafety> oilSafety,
        IReadOnlyList<TowerSite> towerSites)
    {
        Site = site;
        OilSafety = oilSafety;
        TowerSites = towerSites;
    }

    /// <summary>Gets the chosen headquarters site, or null when none was found.</summary>
    public HeadquartersSite? Site
    {
        get;
    }

    /// <summary>Gets the safety of every oil source relative to the chosen site.</summary>
    public IReadOnlyDictionary<Guid, OilPatchSafety> OilSafety
    {
        get;
    }

    /// <summary>Gets the reserved tower sites, entrances first, then cliffs.</summary>
    public IReadOnlyList<TowerSite> TowerSites
    {
        get;
    }

    /// <summary>Plans the camp at match start, as Argon's opening does.</summary>
    /// <param name="world">The world view of the preparation.</param>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <param name="regions">The terrain regions of the map.</param>
    /// <param name="randomSeed">The seed choosing among similarly rated sites.</param>
    /// <returns>The plan; without a mobile or standing headquarters it has no site.</returns>
    public static CampPlan Create(AiWorldView world, CampBuildingSet camp, RegionMap regions, int randomSeed)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(camp);
        ArgumentNullException.ThrowIfNull(regions);

        HeadquartersSiteOptions options = HeadquartersSiteOptions.Default;
        AiSpatialQueries spatial = world.CreateSpatialQueries(ignoreFogOfWar: true);
        IReadOnlyDictionary<int, Point> existing = ExistingCampBuildings.Find(
            world.OwnStructureObservations, camp, options.ConnectivityRadiusInTiles);
        AiPathCostMap travelCosts;
        if (existing.TryGetValue(camp.HeadquartersDefinitionId, out Point headquarters))
        {
            travelCosts = ExistingCampBuildings.FindTrafficReach(spatial, camp.MobileHeadquartersDefinitionId, headquarters);
        }
        else if (world.OwnUnitObservations.FirstOrDefault(unit =>
                     !unit.IsDormant && AiDeployableVehicles.IsMobileHeadquarters(unit.DefinitionId)) is { } vehicle)
        {
            travelCosts = spatial.FindPathCosts(camp.MobileHeadquartersDefinitionId,
                AiGeometry.GetTile(vehicle.Position), int.MaxValue);
        }
        else
        {
            return new CampPlan(null, new Dictionary<Guid, OilPatchSafety>(), []);
        }

        PlacementMapSnapshot map = PlacementMapSnapshot.Create(world, ignoreFogOfWar: true);
        AiMapSnapshot snapshot = world.CreateMapSnapshot(ignoreFogOfWar: true);
        var selector = new HeadquartersSiteSelector(
            spatial,
            map.GetTerrain,
            regions,
            TerrainRegionEvaluator.Evaluate(regions),
            map.OilPatches,
            camp,
            travelCosts,
            options,
            randomSeed,
            existing,
            enemyUnits: [.. snapshot.MobileUnits.Where(unit => unit.Relationship == AiPlayerRelationship.Enemy)],
            enemyStructures: [.. snapshot.Structures.Where(structure => structure.Relationship == AiPlayerRelationship.Enemy)]);
        if (selector.Select().Selected is not { } site)
        {
            return new CampPlan(null, new Dictionary<Guid, OilPatchSafety>(), []);
        }

        return new CampPlan(site, selector.RateOilSources(site),
            TowerSitePlan.Create(world, camp, site, regions, camp.LongRangeTowerDefinitionId));
    }
}
