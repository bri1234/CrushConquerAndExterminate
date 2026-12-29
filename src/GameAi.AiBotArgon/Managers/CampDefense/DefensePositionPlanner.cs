/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.BuildingPlacement.CampLayout;
using GameAi.BuildingPlacement.Common;
using GameAi.BuildingPlacement.Defense;
using GameAi.BuildingPlacement.Headquarters;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Enums;
using GameCoreLib.Map.Analysis;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.CampDefense;

/// <summary>The terrain feature watched from a defense position.</summary>
internal enum DefensePositionKind
{
    /// <summary>A narrow passage between terrain regions.</summary>
    Passage,

    /// <summary>High ground overlooking reachable low ground.</summary>
    Cliff,

    /// <summary>An open access route at the camp perimeter.</summary>
    OpenRoute,

    /// <summary>A central position for defenders available as reinforcements.</summary>
    Reserve,

    /// <summary>A position behind a firing line for arriving reinforcements.</summary>
    Support,
}

/// <summary>A free unit anchor assigned to one camp approach or cliff.</summary>
/// <param name="Anchor">The unit's destination tile.</param>
/// <param name="SectorId">The defended approach or cliff site within this plan.</param>
/// <param name="Priority">The order in which sectors receive their first defender.</param>
/// <param name="Kind">The feature watched from this position.</param>
internal readonly record struct DefensePosition(Point Anchor, int SectorId, int Priority, DefensePositionKind Kind);

/// <summary>Finds unit positions beside camp entrances and on the high side of useful cliffs.</summary>
internal static class DefensePositionPlanner
{
    private const int CliffReachInTiles = 3;
    private const int TankerRouteSearchBudget = 8192;

    /// <summary>The descending direction of each cliff terrain attribute.</summary>
    private static readonly Point[] CliffDownhillOffsets =
    [
        new(0, 1), new(0, -1), new(-1, 0), new(1, 0),
        new(-1, -1), new(1, -1), new(-1, 1), new(1, 1),
    ];

    /// <summary>Finds candidate anchors without occupying passage or planned building tiles.</summary>
    /// <param name="world">The preparation world.</param>
    /// <param name="site">The selected camp.</param>
    /// <param name="regions">The camp's terrain regions.</param>
    /// <param name="camp">The faction's building and reference unit definitions.</param>
    /// <param name="towerSites">The planned entrance and cliff towers.</param>
    /// <param name="currentSpatial">Current fog-safe queries when planning during a match.</param>
    /// <returns>Candidates grouped by sector priority.</returns>
    internal static IReadOnlyList<DefensePosition> Create(
        AiWorldView world,
        HeadquartersSite site,
        RegionMap regions,
        CampBuildingSet camp,
        IReadOnlyList<TowerSite> towerSites,
        AiSpatialQueries? currentSpatial = null)
    {
        AiSpatialQueries spatial = currentSpatial ?? world.CreateSpatialQueries(ignoreFogOfWar: true);
        AiPathCostMap traffic = ExistingCampBuildings.FindTrafficReach(
            spatial, camp.MobileHeadquartersDefinitionId, site.HeadquartersAnchor, skipEnclosedOrigins: true);
        AiPathCostMap groundReach = spatial.FindPathCosts(camp.TankerDefinitionId, traffic.Start, int.MaxValue);
        CampEntrance[] entrances = [.. new CampEntranceFinder(regions, traffic)
            .Find(site.HeadquartersAnchor, site.Layout, includeOpenRoutes: true)
            .OrderBy(entrance => entrance.Id < 0 ? 1 : 0)
            .ThenBy(entrance => traffic.GetCost(entrance.Center))
            .ThenBy(entrance => entrance.Id)];
        int passageCount = entrances.Count(entrance => entrance.Id > 0);
        int cliffCount = towerSites.Count(tower => tower.Kind == TowerSiteKind.Cliff);

        int unitDefinitionId = camp.LightAssaultVehicleDefinitionId;
        int unitSize = UnitDefinitionCatalog.Get(unitDefinitionId).NavigationSizeInTiles;
        Rectangle[] blocked =
        [
            .. site.Layout.Select(building =>
                BuildingSiteChecker.GetBounds(building.BuildingDefinitionId, building.Anchor)),
            .. towerSites.Select(tower =>
                BuildingSiteChecker.GetBounds(camp.LongRangeTowerDefinitionId, tower.Anchor)),
            .. world.OwnStructureObservations
                .Where(structure => BuildingDefinitionCatalog.TryGet(structure.DefinitionId, out _))
                .Select(structure => BuildingSiteChecker.GetBounds(
                    structure.DefinitionId, AiGeometry.GetTile(structure.Position))),
            .. FindTankerLane(spatial, site, camp),
        ];
        var positions = new List<DefensePosition>();
        var used = new HashSet<Point>();

        for (int index = 0; index < entrances.Length; index++)
        {
            CampEntrance entrance = entrances[index];
            int priority = entrance.Id > 0 ? index : index + cliffCount;
            foreach (int depth in new[] { 2, 3, 4, 5 })
            {
                foreach (int side in new[] { -4, -2, 0, 2, 4 })
                {
                    Point anchor = Offset(entrance.Center, -entrance.Outward * depth + entrance.Across * side);
                    if (IsUsable(anchor, unitDefinitionId, unitSize, spatial, regions, site.RegionId, blocked,
                            entrances) &&
                        spatial.CanUnitCoverGround(unitDefinitionId, 0,
                            AiGeometry.GetPosition(anchor), AiGeometry.GetPosition(entrance.Center)) &&
                        used.Add(anchor))
                    {
                        DefensePositionKind kind = entrance.Id > 0
                            ? DefensePositionKind.Passage
                            : DefensePositionKind.OpenRoute;
                        positions.Add(new DefensePosition(anchor, index, priority, kind));
                    }
                }
            }

            for (int depth = 6; depth <= 12; depth += 3)
            {
                for (int side = -9; side <= 9; side += 3)
                {
                    Point anchor = Offset(entrance.Center, -entrance.Outward * depth + entrance.Across * side);
                    if (IsUsable(anchor, unitDefinitionId, unitSize, spatial, regions, site.RegionId,
                            blocked, entrances) && used.Add(anchor))
                    {
                        positions.Add(new DefensePosition(anchor, index, priority, DefensePositionKind.Support));
                    }
                }
            }
        }

        int cliffIndex = 0;
        foreach (TowerSite tower in towerSites.Where(tower => tower.Kind == TowerSiteKind.Cliff))
        {
            int sectorId = entrances.Length + cliffIndex;
            for (int distance = 1; distance <= 4; distance++)
            {
                for (int row = tower.Anchor.Y - distance; row <= tower.Anchor.Y + distance; row++)
                {
                    for (int column = tower.Anchor.X - distance; column <= tower.Anchor.X + distance; column++)
                    {
                        var anchor = new Point(column, row);
                        if (Math.Max(Math.Abs(column - tower.Anchor.X), Math.Abs(row - tower.Anchor.Y)) != distance ||
                            !CanCoverBelowCliff(anchor, unitDefinitionId, spatial, world.MapView, regions,
                                site.RegionId, groundReach) ||
                            !IsUsable(anchor, unitDefinitionId, unitSize, spatial, regions, site.RegionId, blocked,
                                entrances) || !used.Add(anchor))
                        {
                            continue;
                        }

                        positions.Add(new DefensePosition(
                            anchor, sectorId, passageCount + cliffIndex, DefensePositionKind.Cliff));
                    }
                }
            }

            for (int distance = 5; distance <= 9; distance += 2)
            {
                for (int row = tower.Anchor.Y - distance; row <= tower.Anchor.Y + distance; row += 3)
                {
                    for (int column = tower.Anchor.X - distance; column <= tower.Anchor.X + distance; column += 3)
                    {
                        var anchor = new Point(column, row);
                        if (Math.Max(Math.Abs(column - tower.Anchor.X), Math.Abs(row - tower.Anchor.Y)) != distance ||
                            !IsUsable(anchor, unitDefinitionId, unitSize, spatial, regions, site.RegionId,
                                blocked, entrances) || !used.Add(anchor))
                        {
                            continue;
                        }

                        positions.Add(new DefensePosition(
                            anchor, sectorId, passageCount + cliffIndex, DefensePositionKind.Support));
                    }
                }
            }

            cliffIndex++;
        }

        for (int radius = 6; radius <= 18; radius += 3)
        {
            for (int row = -radius; row <= radius; row += 3)
            {
                for (int column = -radius; column <= radius; column += 3)
                {
                    if (Math.Max(Math.Abs(column), Math.Abs(row)) != radius)
                    {
                        continue;
                    }

                    var anchor = new Point(site.HeadquartersAnchor.X + column, site.HeadquartersAnchor.Y + row);
                    if (IsUsable(anchor, unitDefinitionId, unitSize, spatial, regions, site.RegionId,
                            blocked, entrances) && used.Add(anchor))
                    {
                        positions.Add(new DefensePosition(anchor, -1, int.MaxValue, DefensePositionKind.Reserve));
                    }
                }
            }
        }

        return positions;
    }

    /// <summary>Finds the tanker route between the first extractor and power station, widened by one tile to each side.</summary>
    /// <remarks>
    /// The route runs between the tiles where the tanker drives into both buildings. Defenders waiting
    /// beside it narrow it until two tankers meet head-on and block each other, which stops the income.
    /// </remarks>
    private static Rectangle[] FindTankerLane(AiSpatialQueries spatial, HeadquartersSite site, CampBuildingSet camp)
    {
        if (!AiDocking.TryGetApproachTile(camp.OilExtractorDefinitionId, site.OilExtractorAnchor, out Point start) ||
            !AiDocking.TryGetApproachTile(camp.PowerStationDefinitionId, site.PowerStationAnchor, out Point end))
        {
            return [];
        }

        AiPathResult route = spatial.FindPath(camp.TankerDefinitionId, start, end, TankerRouteSearchBudget);
        return route.Status == AiSpatialQueryStatus.Reachable
            ? [.. route.Tiles.Select(tile => new Rectangle(tile.X - 1, tile.Y - 1, 3, 3))]
            : [];
    }

    /// <summary>Gets whether a candidate leaves room for the unit, buildings, and passage traffic.</summary>
    private static bool IsUsable(Point anchor, int unitDefinitionId, int unitSize, AiSpatialQueries spatial,
        RegionMap regions, int homeRegionId, IReadOnlyList<Rectangle> blocked,
        IReadOnlyList<CampEntrance> entrances)
    {
        if ((uint)anchor.X >= (uint)regions.WidthInTiles ||
            (uint)anchor.Y >= (uint)regions.HeightInTiles ||
            regions.GetRegionId(anchor.X, anchor.Y) != homeRegionId ||
            !spatial.IsTerrainPassable(unitDefinitionId, anchor))
        {
            return false;
        }

        Rectangle footprint = AiGeometry.GetFootprintBounds(anchor, unitSize);
        if (blocked.Any(footprint.Intersects))
        {
            return false;
        }

        foreach (CampEntrance entrance in entrances)
        {
            foreach (Point passage in entrance.Passage)
            {
                if (footprint.Intersects(new Rectangle(passage.X - 1, passage.Y - 1, 3, 3)))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Checks that a unit can shoot reachable low ground over a nearby descending cliff.</summary>
    private static bool CanCoverBelowCliff(Point anchor, int unitDefinitionId, AiSpatialQueries spatial,
        AiMapView map, RegionMap regions, int homeRegionId, AiPathCostMap groundReach)
    {
        for (int row = anchor.Y - CliffReachInTiles; row <= anchor.Y + CliffReachInTiles; row++)
        {
            for (int column = anchor.X - CliffReachInTiles; column <= anchor.X + CliffReachInTiles; column++)
            {
                if (!map.IsInside(column, row) ||
                    map.GetTerrain(column, row) is not (>= TerrainAttribute.CliffSouth and <= TerrainAttribute.CliffSouthEast))
                {
                    continue;
                }

                Point downhill = CliffDownhillOffsets[map.GetTerrain(column, row) - TerrainAttribute.CliffSouth];
                Point? high = CrossCliff(map, new Point(column, row), new Point(-downhill.X, -downhill.Y));
                Point? low = CrossCliff(map, new Point(column, row), downhill);
                if (high is not Point highTile || low is not Point lowTile ||
                    regions.GetRegionId(highTile.X, highTile.Y) != homeRegionId ||
                    groundReach.GetCost(lowTile) is null)
                {
                    continue;
                }

                int lowRegion = regions.GetRegionId(lowTile.X, lowTile.Y);
                if (lowRegion == 0 || lowRegion == homeRegionId)
                {
                    continue;
                }

                if (spatial.CanUnitCoverGround(unitDefinitionId, 0,
                        AiGeometry.GetPosition(anchor), AiGeometry.GetPosition(lowTile)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Gets the first non-cliff tile beyond a directional cliff band.</summary>
    private static Point? CrossCliff(AiMapView map, Point start, Point step)
    {
        Point tile = start;
        while (map.IsInside(tile.X, tile.Y))
        {
            if (map.GetTerrain(tile.X, tile.Y) is not (>= TerrainAttribute.CliffSouth and <= TerrainAttribute.CliffSouthEast))
            {
                return tile;
            }

            tile = new Point(tile.X + step.X, tile.Y + step.Y);
        }

        return null;
    }

    /// <summary>Rounds a direction offset to a tile anchor.</summary>
    private static Point Offset(Point center, Vector2 offset) => new(
        center.X + (int)MathF.Round(offset.X),
        center.Y + (int)MathF.Round(offset.Y));
}
