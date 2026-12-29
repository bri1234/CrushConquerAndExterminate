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

using GameAi.AiBotHelium.Economy;
using GameAi.AiBotHelium.Knowledge;
using GameAi.BuildingPlacement.CampLayout;
using GameAi.BuildingPlacement.Common;
using GameAi.BuildingPlacement.Headquarters;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Enums;
using GameCoreLib.Map.Analysis;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotHelium.Orders;

/// <summary>Finds a site for a building order.</summary>
internal sealed class BuildSiteFinder
{
    /// <summary>Half-width of the search area around a preferred anchor.</summary>
    public const int SearchRadiusInTiles = 7;

    /// <summary>The offset of a power station from its extractor towards the headquarters.</summary>
    public const int PowerStationOffsetInTiles = 3;

    /// <summary>The site options the camp was planned with.</summary>
    private static readonly HeadquartersSiteOptions Options = HeadquartersSiteOptions.Default;

    private readonly HeliumRoles _roles;
    private readonly CampPlan _plan;
    private readonly RegionMap _regions;

    /// <summary>The sites given out in the decision of <see cref="_reservationTick"/>.</summary>
    private readonly List<CampLayoutBuilding> _reserved = [];

    /// <summary>The decision tick the reserved sites belong to.</summary>
    private int _reservationTick = -1;

    /// <summary>Creates a finder for one match.</summary>
    /// <param name="roles">The role definitions of Helium's faction.</param>
    /// <param name="plan">The planned camp.</param>
    /// <param name="regions">The terrain regions of the map.</param>
    public BuildSiteFinder(HeliumRoles roles, CampPlan plan, RegionMap regions)
    {
        ArgumentNullException.ThrowIfNull(roles);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(regions);

        _roles = roles;
        _plan = plan;
        _regions = regions;
    }

    /// <summary>Finds the position for a building order and reserves it for the rest of the decision.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="home">The defense points of the decision.</param>
    /// <param name="order">The building order.</param>
    /// <returns>The building position, or null without a standing headquarters or a permitted site.</returns>
    public FixedVector2? Find(AiWorldView world, HomeDefense home, HeliumOrder order)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(home);
        ArgumentNullException.ThrowIfNull(order);

        if (_reservationTick != world.CurrentTick)
        {
            _reserved.Clear();
            _reservationTick = world.CurrentTick;
        }

        if (FindHeadquarters(world) is not Point headquarters)
        {
            return order.DefinitionId == _roles.Camp.HeadquartersDefinitionId &&
                home.LastHeadquartersAnchor is Point lastAnchor
                    ? FindHeadquartersReconstruction(world, lastAnchor)
                    : null;
        }

        CampLayoutBuilding[] towerSites = OrderTowerSites(world, home);
        if (FindAnchor(world, home, order, headquarters, towerSites) is not Point anchor)
        {
            return null;
        }

        _reserved.Add(new CampLayoutBuilding(order.DefinitionId, anchor));
        return CampSiteFinder.GetPosition(order.DefinitionId, anchor);
    }

    /// <summary>Searches around the last headquarters anchor.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="center">The retained headquarters anchor.</param>
    /// <returns>The closest legal reconstruction position, or null if the window is blocked.</returns>
    private FixedVector2? FindHeadquartersReconstruction(AiWorldView world, Point center)
    {
        AiSpatialQueries spatial = world.CreateSpatialQueries(ignoreFogOfWar: true);
        int definitionId = _roles.Camp.HeadquartersDefinitionId;
        FixedVector2? closest = null;
        int closestDistance = int.MaxValue;
        for (int row = center.Y - SearchRadiusInTiles; row <= center.Y + SearchRadiusInTiles; row++)
        {
            for (int column = center.X - SearchRadiusInTiles; column <= center.X + SearchRadiusInTiles; column++)
            {
                var anchor = new Point(column, row);
                int distance = GetSquaredDistance(anchor, center);
                if (distance >= closestDistance)
                {
                    continue;
                }

                FixedVector2 position = CampSiteFinder.GetPosition(definitionId, anchor);
                if (spatial.EvaluateHeadquartersReconstruction(definitionId, position) == AiBuildingPlacementStatus.CanPlace)
                {
                    closest = position;
                    closestDistance = distance;
                }
            }
        }

        return closest;
    }

    /// <summary>Searches the preferred window first when a preferred anchor exists.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="home">The defense points of the decision.</param>
    /// <param name="order">The building order.</param>
    /// <param name="headquarters">The anchor of the standing headquarters.</param>
    /// <param name="towerSites">The reserved tower sites in the order towers take them.</param>
    /// <returns>The anchor, or null.</returns>
    private Point? FindAnchor(AiWorldView world, HomeDefense home, HeliumOrder order, Point headquarters,
        CampLayoutBuilding[] towerSites)
    {
        int definitionId = order.DefinitionId;
        Point? preferred = null;
        if (_roles.IsPassiveIncomeBuilding(definitionId))
        {
            preferred = SearchAround(world, definitionId, home.BackPoint, headquarters, towerSites, inCampRegion: true);
        }
        else if (definitionId == _roles.Camp.PowerStationDefinitionId && order.ReferenceId is Guid extractorId &&
                 world.OwnStructureObservations.FirstOrDefault(structure => structure.Id == extractorId) is { } extractor &&
                 AiGeometry.GetTile(extractor.Position) != _plan.Site?.OilExtractorAnchor)
        {
            Point source = AiGeometry.GetTile(extractor.Position);
            int offset = headquarters.X <= source.X ? -PowerStationOffsetInTiles : PowerStationOffsetInTiles;
            preferred = SearchAround(world, definitionId, new Point(source.X + offset, source.Y), headquarters, towerSites,
                    inCampRegion: false) ??
                SearchAround(world, definitionId, Midpoint(headquarters, source), headquarters, towerSites, inCampRegion: false);
        }
        else if (definitionId == _roles.Camp.AntiAirTowerDefinitionId && FindLeastDefendedPoint(world, home) is Point point)
        {
            preferred = SearchAround(world, definitionId, Midpoint(headquarters, point), headquarters, towerSites,
                inCampRegion: true);
        }

        return preferred ?? CampSiteFinder.Find(world, _roles.Camp, _plan.Site, _regions, towerSites, _reserved,
            definitionId)?.Anchor;
    }

    /// <summary>Searches the window around a preferred anchor for the nearest permitted, spaced site.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="definitionId">The building to place.</param>
    /// <param name="center">The preferred anchor.</param>
    /// <param name="headquarters">The anchor of the standing headquarters.</param>
    /// <param name="towerSites">The reserved tower sites, kept free.</param>
    /// <param name="inCampRegion">Whether the building must stand in the region of the headquarters.</param>
    /// <returns>The anchor, or null when the window has no site.</returns>
    private Point? SearchAround(AiWorldView world, int definitionId, Point center, Point headquarters,
        CampLayoutBuilding[] towerSites, bool inCampRegion)
    {
        var sites = new BuildingSiteChecker(world.Spatial, _regions, Options.BuildingSpacingInTiles,
            Options.ChokepointClearanceInTiles);
        int campRegion = sites.GetRegionId(_roles.Camp.HeadquartersDefinitionId, headquarters, 0);
        BuildingArea[] obstacles = FindObstacles(world, definitionId, towerSites)
            .Select(building => BuildingSiteChecker.GetArea(building.BuildingDefinitionId, building.Anchor))
            .ToArray();

        var candidates = new List<(Point Anchor, int Distance)>();
        for (int row = center.Y - SearchRadiusInTiles; row <= center.Y + SearchRadiusInTiles; row++)
        {
            for (int column = center.X - SearchRadiusInTiles; column <= center.X + SearchRadiusInTiles; column++)
            {
                if (column >= 0 && row >= 0 && column < _regions.WidthInTiles && row < _regions.HeightInTiles)
                {
                    int dx = column - center.X;
                    int dy = row - center.Y;
                    candidates.Add((new Point(column, row), dx * dx + dy * dy));
                }
            }
        }

        foreach ((Point anchor, _) in candidates.OrderBy(candidate => candidate.Distance)
            .ThenBy(candidate => candidate.Anchor.Y)
            .ThenBy(candidate => candidate.Anchor.X))
        {
            BuildingArea area = BuildingSiteChecker.GetArea(definitionId, anchor);
            if (obstacles.Any(other => sites.AreTooClose(other, area)) ||
                inCampRegion && sites.GetRegionId(definitionId, anchor, Options.ChokepointClearanceInTiles) != campRegion ||
                world.Spatial.EvaluateBuildingPlacement(definitionId, CampSiteFinder.GetPosition(definitionId, anchor)) !=
                AiBuildingPlacementStatus.CanPlace)
            {
                continue;
            }

            return anchor;
        }

        return null;
    }

    /// <summary>Lists what a preferred site must keep its distance to.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="definitionId">The building to place, whose own planned anchors stay usable.</param>
    /// <param name="towerSites">The reserved tower sites.</param>
    /// <returns>The own buildings, the sites given out in this decision, the free planned anchors and the tower sites.</returns>
    private IEnumerable<CampLayoutBuilding> FindObstacles(AiWorldView world, int definitionId, CampLayoutBuilding[] towerSites)
    {
        CampLayoutBuilding[] own = world.OwnStructureObservations
            .Where(structure => structure.State != StructureState.Destroying)
            .Select(structure => new CampLayoutBuilding(structure.DefinitionId, AiGeometry.GetTile(structure.Position)))
            .ToArray();
        IEnumerable<CampLayoutBuilding> planned = _plan.Site is null
            ? []
            : _plan.Site.Layout.Where(building => building.BuildingDefinitionId != definitionId && !own.Contains(building));
        return own.Concat(_reserved).Concat(planned).Concat(towerSites);
    }

    /// <summary>Orders the free tower sites, those at the defense point with the fewest towers first.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="home">The defense points of the decision.</param>
    /// <returns>The reserved tower sites as layout entries in the order towers take them.</returns>
    private CampLayoutBuilding[] OrderTowerSites(AiWorldView world, HomeDefense home)
    {
        int towerDefinitionId = _roles.Camp.LongRangeTowerDefinitionId;
        if (home.DefensePoints.Count == 0)
        {
            return [.. _plan.TowerSites.Select(site => new CampLayoutBuilding(towerDefinitionId, site.Anchor))];
        }

        int[] towers = CountTowersPerPoint(world, home);
        return [.. _plan.TowerSites
            .Select((site, index) => (site.Anchor, index))
            .OrderBy(site => towers[FindNearestPoint(home, site.Anchor)])
            .ThenBy(site => site.index)
            .Select(site => new CampLayoutBuilding(towerDefinitionId, site.Anchor))];
    }

    /// <summary>Finds the defense point with the fewest own towers, the first on a tie.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="home">The defense points of the decision.</param>
    /// <returns>The defense point, or null without one.</returns>
    private Point? FindLeastDefendedPoint(AiWorldView world, HomeDefense home)
    {
        if (home.DefensePoints.Count == 0)
        {
            return null;
        }

        int[] towers = CountTowersPerPoint(world, home);
        int least = 0;
        for (int index = 1; index < towers.Length; index++)
        {
            if (towers[index] < towers[least])
            {
                least = index;
            }
        }

        return home.DefensePoints[least];
    }

    /// <summary>Counts the own towers by their nearest defense point.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="home">The defense points of the decision.</param>
    /// <returns>The tower count per defense point.</returns>
    private static int[] CountTowersPerPoint(AiWorldView world, HomeDefense home)
    {
        int[] towers = new int[home.DefensePoints.Count];
        foreach (AiStructureObservation tower in world.OwnStructureObservations.Where(structure =>
            BuildingDefinitionCatalog.Get(structure.DefinitionId).Family == BuildingFamily.Tower))
        {
            towers[FindNearestPoint(home, AiGeometry.GetTile(tower.Position))]++;
        }

        return towers;
    }

    /// <summary>Finds the index of the defense point nearest to a tile.</summary>
    /// <param name="home">The defense points of the decision.</param>
    /// <param name="tile">The tile.</param>
    /// <returns>The index of the nearest defense point.</returns>
    private static int FindNearestPoint(HomeDefense home, Point tile)
    {
        int nearest = 0;
        for (int index = 1; index < home.DefensePoints.Count; index++)
        {
            if (GetSquaredDistance(home.DefensePoints[index], tile) < GetSquaredDistance(home.DefensePoints[nearest], tile))
            {
                nearest = index;
            }
        }

        return nearest;
    }

    /// <summary>Finds the anchor of the first standing headquarters.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <returns>The anchor, or null while no headquarters is operational.</returns>
    private Point? FindHeadquarters(AiWorldView world) =>
        world.OwnStructureObservations
            .Where(structure => structure.DefinitionId == _roles.Camp.HeadquartersDefinitionId &&
                structure.State == StructureState.Operational)
            .OrderBy(structure => structure.Id)
            .Select(structure => (Point?)AiGeometry.GetTile(structure.Position))
            .FirstOrDefault();

    /// <summary>Gets the tile halfway between two tiles.</summary>
    /// <param name="first">The first tile.</param>
    /// <param name="second">The second tile.</param>
    /// <returns>The midpoint, rounded down.</returns>
    private static Point Midpoint(Point first, Point second) => new((first.X + second.X) / 2, (first.Y + second.Y) / 2);

    /// <summary>Gets the squared distance between two tiles.</summary>
    /// <param name="first">The first tile.</param>
    /// <param name="second">The second tile.</param>
    /// <returns>The squared Euclidean distance in tiles.</returns>
    private static int GetSquaredDistance(Point first, Point second)
    {
        int column = first.X - second.X;
        int row = first.Y - second.Y;
        return column * column + row * row;
    }
}
