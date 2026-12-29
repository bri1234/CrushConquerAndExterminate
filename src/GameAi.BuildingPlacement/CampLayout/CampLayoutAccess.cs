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

using GameAi.BuildingPlacement.Common;
using GameAi.BuildingPlacement.Headquarters;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Map.Analysis;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.BuildingPlacement.CampLayout;

/// <summary>Validates factory aprons, tanker routes, and camp entrances independently of layout search budgets.</summary>
internal sealed class CampLayoutAccess
{
    private static readonly Point[] NeighborOffsets =
    [
        new(-1, -1), new(0, -1), new(1, -1),
        new(-1, 0),              new(1, 0),
        new(-1, 1),  new(0, 1),  new(1, 1),
    ];

    private readonly BuildingSiteChecker _sites;
    private readonly RegionMap _regionMap;
    private readonly AiPathCostMap _tankerReach;
    private readonly AiPathCostMap _trafficReach;
    private readonly CampBuildingSet _buildings;
    private readonly HeadquartersSiteOptions _options;
    private readonly int _tankerSizeInTiles;
    private readonly int _trafficSizeInTiles;
    private readonly Dictionary<(int Definition, int X, int Y), (Point Anchor, Rectangle Area)> _aprons = [];
    private readonly Dictionary<int, Dictionary<Point, int>> _chokepointIdsByRegionId = [];
    private readonly Dictionary<(Point Anchor, int RegionId), HashSet<int>> _entrancesBySite = [];

    /// <summary>Creates decision-scoped traffic validation with shared site and reachability caches.</summary>
    internal CampLayoutAccess(BuildingSiteChecker sites, RegionMap regionMap, AiPathCostMap tankerReach,
        AiPathCostMap trafficReach, CampBuildingSet buildings, HeadquartersSiteOptions options)
    {
        _sites = sites;
        _regionMap = regionMap;
        _tankerReach = tankerReach;
        _trafficReach = trafficReach;
        _buildings = buildings;
        _options = options;
        _tankerSizeInTiles = UnitDefinitionCatalog.Get(buildings.TankerDefinitionId).NavigationSizeInTiles;
        _trafficSizeInTiles = UnitDefinitionCatalog.Get(buildings.MobileHeadquartersDefinitionId).NavigationSizeInTiles;
    }

    /// <summary>Gets whether the planned buildings leave the traffic routes of the camp open.</summary>
    /// <remarks>
    /// A tanker has to drive between both tanker stops. A regular two by two ground vehicle has to
    /// reach both factory aprons and both tanker stops and has to leave the camp. The tanker stops
    /// are entrances for the smaller tanker, so the larger vehicle only has to come close to them.
    /// The camp is left through a chokepoint of its region or far enough away from the headquarters,
    /// and every entrance that has to stay open must still be reached.
    /// </remarks>
    /// <param name="placed">The complete layout, headquarters, power station, and extractor first.</param>
    /// <param name="regionId">The region of the camp.</param>
    /// <param name="entrances">The chokepoints vehicles still have to reach.</param>
    /// <returns>The first access failure, or null when all traffic routes remain open.</returns>
    internal CampLayoutAccessFailure? CheckConnections(
        IReadOnlyList<CampLayoutBuilding> placed,
        int regionId,
        IReadOnlySet<int> entrances,
        IReadOnlyList<CampLayoutBuilding>? obstacles = null)
    {
        HashSet<Point> blocked = CollectOccupiedCells([.. placed, .. obstacles ?? []]);
        Point headquarters = placed[0].Anchor;
        if (!AiDocking.TryGetApproachTile(
                _buildings.PowerStationDefinitionId,
                placed[1].Anchor,
                out Point powerStationStop) ||
            !AiDocking.TryGetApproachTile(
                _buildings.OilExtractorDefinitionId,
                placed[2].Anchor,
                out Point extractorStop) ||
            !IsDrivable(_tankerReach, _tankerSizeInTiles, powerStationStop, blocked))
        {
            return new(CampLayoutFailure.PowerStationEntranceBlocked, _buildings.PowerStationDefinitionId);
        }

        if (!Flood(
                _tankerReach,
                _tankerSizeInTiles,
                powerStationStop,
                blocked,
                headquarters,
                anchor => anchor == extractorStop))
        {
            return new(CampLayoutFailure.TankerRouteBlocked, _buildings.OilExtractorDefinitionId);
        }

        CampLayoutBuilding[] factories = placed
            .Where(building => IsFactory(building.BuildingDefinitionId))
            .ToArray();
        Point[] aprons = factories.Length == 0 ? [_trafficReach.Start] : factories.Select(factory => GetApron(factory).Anchor).ToArray();
        if (!IsDrivable(_trafficReach, _trafficSizeInTiles, aprons[0], blocked))
        {
            return new(CampLayoutFailure.FactoryDoorBlocked, factories.Length == 0 ? _buildings.HeadquartersDefinitionId : factories[0].BuildingDefinitionId);
        }

        var reachedAprons = new bool[aprons.Length];
        Dictionary<Point, int> chokepointIds = GetChokepointIds(regionId);
        var unreachedEntrances = new HashSet<int>(entrances);
        bool reachedPowerStation = false;
        bool reachedExtractor = false;
        bool reachedExit = false;
        Flood(
            _trafficReach,
            _trafficSizeInTiles,
            aprons[0],
            blocked,
            headquarters,
            anchor =>
            {
                for (int index = 0; index < aprons.Length; index++)
                {
                    reachedAprons[index] |= anchor == aprons[index];
                }

                reachedPowerStation |= IsWithinAccessReach(anchor, powerStationStop);
                reachedExtractor |= IsWithinAccessReach(anchor, extractorStop);
                if (chokepointIds.TryGetValue(anchor, out int chokepointId))
                {
                    reachedExit = true;
                    unreachedEntrances.Remove(chokepointId);
                }

                reachedExit |= BuildingSiteChecker.GetChebyshevDistance(anchor, headquarters) >=
                    _options.ExitDistanceInTiles;
                return reachedPowerStation && reachedExtractor && reachedExit &&
                    unreachedEntrances.Count == 0 && reachedAprons.All(reached => reached);
            });

        int blockedFactory = Array.IndexOf(reachedAprons, false);
        if (blockedFactory >= 0)
        {
            return new(CampLayoutFailure.FactoryDoorBlocked, factories[blockedFactory].BuildingDefinitionId);
        }

        if (!reachedPowerStation || !reachedExtractor)
        {
            return new(CampLayoutFailure.TankerStopUnreachable,
                reachedPowerStation ? _buildings.OilExtractorDefinitionId : _buildings.PowerStationDefinitionId);
        }

        if (unreachedEntrances.Count > 0)
        {
            return new(CampLayoutFailure.CampEntranceBlocked, null);
        }

        if (!reachedExit)
        {
            return new(CampLayoutFailure.CampExitBlocked, null);
        }

        return null;
    }

    /// <summary>
    /// Finds the chokepoints of a region that vehicles reach from the headquarters before any planned
    /// building stands.
    /// </summary>
    /// <param name="headquartersAnchor">The headquarters anchor, reachable for the traffic vehicle.</param>
    /// <param name="regionId">The region of the camp.</param>
    /// <returns>The identifiers of the reached chokepoints.</returns>
    internal HashSet<int> FindEntrances(Point headquartersAnchor, int regionId)
    {
        if (_entrancesBySite.TryGetValue((headquartersAnchor, regionId), out HashSet<int>? cached))
        {
            return cached;
        }

        Dictionary<Point, int> chokepointIds = GetChokepointIds(regionId);
        int chokepointCount = _regionMap.GetChokepoints(regionId).Count;
        var entrances = new HashSet<int>();
        if (chokepointCount == 0)
        {
            _entrancesBySite.Add((headquartersAnchor, regionId), entrances);
            return entrances;
        }
        Flood(
            _trafficReach,
            _trafficSizeInTiles,
            _trafficReach.GetCost(headquartersAnchor) is not null ? headquartersAnchor : _trafficReach.Start,
            [],
            headquartersAnchor,
            anchor =>
            {
                if (chokepointIds.TryGetValue(anchor, out int chokepointId))
                {
                    entrances.Add(chokepointId);
                }

                return entrances.Count == chokepointCount;
            });
        _entrancesBySite.Add((headquartersAnchor, regionId), entrances);
        return entrances;
    }

    /// <summary>Gets whether vehicles still reach every entrance of the camp after one more building stands.</summary>
    /// <param name="headquartersAnchor">The headquarters anchor.</param>
    /// <param name="regionId">The region of the camp.</param>
    /// <param name="building">The additional building, for example an extractor on a source near an entrance.</param>
    /// <returns>Whether the building cuts off none of the entrances reached without it.</returns>
    internal bool KeepsEntrancesOpen(Point headquartersAnchor, int regionId, CampLayoutBuilding building)
    {
        var unreached = new HashSet<int>(FindEntrances(headquartersAnchor, regionId));
        Dictionary<Point, int> chokepointIds = GetChokepointIds(regionId);
        Point start = _trafficReach.GetCost(headquartersAnchor) is not null ? headquartersAnchor : _trafficReach.Start;
        Flood(_trafficReach, _trafficSizeInTiles, start, CollectOccupiedCells([building]), headquartersAnchor,
            anchor =>
            {
                if (chokepointIds.TryGetValue(anchor, out int chokepointId))
                {
                    unreached.Remove(chokepointId);
                }

                return unreached.Count == 0;
            });
        return unreached.Count == 0;
    }

    /// <summary>Rechecks a retained complete layout against current occupancy and the same traffic rules.</summary>
    internal bool ValidateLayout(IReadOnlyList<CampLayoutBuilding> layout, int regionId, bool keepEntrancesOpen)
    {
        int[] definitions =
        [
            _buildings.HeadquartersDefinitionId,
            _buildings.PowerStationDefinitionId,
            _buildings.OilExtractorDefinitionId,
            _buildings.VehicleFactoryDefinitionId,
            _buildings.WeaponsBuildingDefinitionId,
            _buildings.InfantryFactoryDefinitionId,
            _buildings.ResearchBuildingDefinitionId,
        ];
        if (!layout.Select(building => building.BuildingDefinitionId).SequenceEqual(definitions))
        {
            return false;
        }

        var areas = layout.Select(building =>
            BuildingSiteChecker.GetArea(building.BuildingDefinitionId, building.Anchor)).ToArray();
        for (int index = 0; index < layout.Count; index++)
        {
            CampLayoutBuilding building = layout[index];
            if (!_sites.CanPlan(building.BuildingDefinitionId, building.Anchor) ||
                _sites.GetRegionId(building.BuildingDefinitionId, building.Anchor,
                    _options.FallbackChokepointClearanceInTiles) != regionId ||
                areas.Take(index).Any(area => _sites.AreTooClose(area, areas[index])) ||
                (IsFactory(building.BuildingDefinitionId) &&
                    !IsApronFree(building, areas.Where((_, other) => other != index).ToArray())))
            {
                return false;
            }

            BuildingDefinition candidate = BuildingDefinitionCatalog.Get(building.BuildingDefinitionId);
            if (index != 0 && index != 2 && !_sites.IsExisting(building.BuildingDefinitionId, building.Anchor) &&
                !layout.Take(index)
                    .Where(source => BuildingSystem.ProvidesPlacementRange(candidate,
                        BuildingDefinitionCatalog.Get(source.BuildingDefinitionId)))
                    .Any(source => BuildingSystem.IsWithinPlacementDistance(areas[index].Reserved,
                        BuildingSiteChecker.GetBounds(source.BuildingDefinitionId, source.Anchor),
                        BuildingSystem.MaximumPlacementDistanceInTiles)))
            {
                return false;
            }
        }

        return CheckConnections(layout, regionId,
            keepEntrancesOpen ? FindEntrances(layout[0].Anchor, regionId) : []) is null;
    }

    /// <summary>Checks additional defenses against factory aprons, tanker routes, and every previously reachable entrance.</summary>
    internal bool ValidateDefenses(IReadOnlyList<CampLayoutBuilding> layout, int regionId,
        IReadOnlyList<Point> exits, IReadOnlyList<CampLayoutBuilding>? obstacles = null)
    {
        CampLayoutBuilding[] occupied = [.. layout, .. obstacles ?? []];
        var areas = occupied.Select(building => BuildingSiteChecker.GetArea(building.BuildingDefinitionId, building.Anchor)).ToArray();
        if (layout.Where(building => IsFactory(building.BuildingDefinitionId)).Any(factory =>
            !IsApronFree(factory, occupied.Select((building, index) => (building, index))
                .Where(item => item.building != factory).Select(item => areas[item.index]))))
        {
            return false;
        }

        if (CheckConnections(layout, regionId, FindEntrances(layout[0].Anchor, regionId), obstacles) is not null)
        {
            return false;
        }

        var blocked = CollectOccupiedCells(occupied);
        var factories = layout.Where(building => IsFactory(building.BuildingDefinitionId)).ToArray();
        var start = factories.Length == 0 ? _trafficReach.Start : GetApron(factories[0]).Anchor;
        var remaining = exits.ToHashSet();
        Flood(_trafficReach, _trafficSizeInTiles, start, blocked, layout[0].Anchor, anchor =>
        {
            remaining.Remove(anchor);
            return remaining.Count == 0;
        });
        return remaining.Count == 0;
    }

    /// <summary>Gets whether a vehicle released beside any vehicle factory can drive away from it.</summary>
    /// <remarks>
    /// The game releases a finished vehicle onto the free spot around the factory nearest to its door, ring by ring,
    /// which is usually beside the factory rather than on the apron below the door. A building that walls such a
    /// spot off from the apron traps every vehicle released there. Two rings are checked, because a unit standing on
    /// the nearest spot sends the next vehicle one ring farther.
    /// </remarks>
    /// <param name="placed">The buildings standing or planned, the headquarters first.</param>
    /// <returns>Whether every free spot within two rings of a vehicle factory connects to its apron.</returns>
    internal bool KeepsVehicleReleasesOpen(IReadOnlyList<CampLayoutBuilding> placed)
    {
        const int ReleaseRings = 2;
        HashSet<Point> blocked = CollectOccupiedCells(placed);
        foreach (CampLayoutBuilding factory in placed.Where(building =>
            building.BuildingDefinitionId == _buildings.VehicleFactoryDefinitionId))
        {
            Rectangle footprint = BuildingDefinitionCatalog.Get(factory.BuildingDefinitionId)
                .Footprint.GetTileBounds(factory.Anchor.X, factory.Anchor.Y);
            var unreached = new HashSet<Point>();
            for (int row = footprint.Top - ReleaseRings; row < footprint.Bottom + ReleaseRings; row++)
            {
                for (int column = footprint.Left - ReleaseRings; column < footprint.Right + ReleaseRings; column++)
                {
                    var anchor = new Point(column, row);
                    if (!footprint.Contains(anchor) && IsDrivable(_trafficReach, _trafficSizeInTiles, anchor, blocked))
                    {
                        unreached.Add(anchor);
                    }
                }
            }

            Flood(_trafficReach, _trafficSizeInTiles, GetApron(factory).Anchor, blocked, placed[0].Anchor, anchor =>
            {
                unreached.Remove(anchor);
                return unreached.Count == 0;
            });
            if (unreached.Count > 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Visits the component a vehicle reaches from one start without crossing a planned building.</summary>
    /// <param name="reach">The anchors the vehicle can reach on the current map.</param>
    /// <param name="sizeInTiles">The vehicle's footprint size.</param>
    /// <param name="start">The drivable start anchor.</param>
    /// <param name="blocked">The occupied cells of the planned buildings.</param>
    /// <param name="headquarters">The headquarters anchor the search radius is measured from.</param>
    /// <param name="visit">Receives every reached anchor and returns true to end the search.</param>
    /// <returns>Whether the visitor ended the search.</returns>
    private bool Flood(
        AiPathCostMap reach,
        int sizeInTiles,
        Point start,
        HashSet<Point> blocked,
        Point headquarters,
        Func<Point, bool> visit)
    {
        int radius = _options.ConnectivityRadiusInTiles;
        int width = checked(2 * radius + 1);
        int left = headquarters.X - radius;
        int top = headquarters.Y - radius;
        var visited = new bool[checked(width * width)];
        var drivable = new byte[visited.Length];
        if (BuildingSiteChecker.GetChebyshevDistance(start, headquarters) <= radius)
            visited[(start.Y - top) * width + start.X - left] = true;
        var pending = new Queue<Point>();

        /// <summary>Memoizes footprint checks only for this flood's fixed planned obstacles.</summary>
        bool CanDrive(Point anchor)
        {
            int column = anchor.X - left;
            int row = anchor.Y - top;
            if ((uint)column >= (uint)width || (uint)row >= (uint)width)
                return IsDrivable(reach, sizeInTiles, anchor, blocked);
            int index = row * width + column;
            if (drivable[index] == 0)
                drivable[index] = IsDrivable(reach, sizeInTiles, anchor, blocked) ? (byte)2 : (byte)1;
            return drivable[index] == 2;
        }
        pending.Enqueue(start);

        while (pending.TryDequeue(out Point current))
        {
            if (visit(current))
            {
                return true;
            }

            foreach (Point offset in NeighborOffsets)
            {
                var next = new Point(current.X + offset.X, current.Y + offset.Y);
                if (BuildingSiteChecker.GetChebyshevDistance(next, headquarters) > _options.ConnectivityRadiusInTiles ||
                    visited[(next.Y - top) * width + next.X - left] ||
                    !CanDrive(next) ||
                    (offset.X != 0 && offset.Y != 0 &&
                        (!CanDrive(new Point(next.X, current.Y)) ||
                            !CanDrive(new Point(current.X, next.Y)))))
                {
                    continue;
                }

                visited[(next.Y - top) * width + next.X - left] = true;
                pending.Enqueue(next);
            }
        }

        return false;
    }

    /// <summary>Gets whether a vehicle anchor lies within the access reach of a tanker stop.</summary>
    /// <param name="anchor">The vehicle anchor.</param>
    /// <param name="tile">The tanker stop tile.</param>
    /// <returns>Whether the vehicle is close enough.</returns>
    private bool IsWithinAccessReach(Point anchor, Point tile) =>
        BuildingSiteChecker.GetChebyshevDistance(anchor, tile) <= _options.AccessReachInTiles;

    /// <summary>Gets whether a vehicle footprint may stand at one anchor.</summary>
    /// <param name="reach">The anchors the vehicle can reach on the current map.</param>
    /// <param name="sizeInTiles">The vehicle's footprint size.</param>
    /// <param name="anchor">The vehicle anchor tile.</param>
    /// <param name="blocked">The occupied cells of the planned buildings.</param>
    /// <returns>Whether the anchor is reachable on the map and free of planned buildings.</returns>
    private static bool IsDrivable(AiPathCostMap reach, int sizeInTiles, Point anchor, HashSet<Point> blocked)
    {
        if (reach.GetCost(anchor) is null)
        {
            return false;
        }

        Rectangle footprint = AiGeometry.GetFootprintBounds(anchor, sizeInTiles);
        for (int row = footprint.Top; row < footprint.Bottom; row++)
        {
            for (int column = footprint.Left; column < footprint.Right; column++)
            {
                if (blocked.Contains(new Point(column, row)))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Collects the cells the planned buildings stand on.</summary>
    /// <param name="placed">The planned buildings.</param>
    /// <returns>The occupied cells.</returns>
    private static HashSet<Point> CollectOccupiedCells(IEnumerable<CampLayoutBuilding> placed)
    {
        var cells = new HashSet<Point>();
        foreach (CampLayoutBuilding building in placed)
        {
            BuildingFootprint footprint = BuildingDefinitionCatalog.Get(building.BuildingDefinitionId).Footprint;
            Rectangle bounds = footprint.GetTileBounds(building.Anchor.X, building.Anchor.Y);
            for (int row = bounds.Top; row < bounds.Bottom; row++)
            {
                for (int column = bounds.Left; column < bounds.Right; column++)
                {
                    if (footprint.IsOccupiedCell(column - bounds.Left, row - bounds.Top))
                    {
                        cells.Add(new Point(column, row));
                    }
                }
            }
        }

        return cells;
    }

    /// <summary>Gets whether a building is one of the camp's unit-producing factories.</summary>
    /// <param name="definitionId">The building definition.</param>
    /// <returns>Whether the building is a factory.</returns>
    internal bool IsFactory(int definitionId) =>
        definitionId == _buildings.VehicleFactoryDefinitionId ||
        definitionId == _buildings.InfantryFactoryDefinitionId;

    /// <summary>Gets the area a vehicle leaving a factory needs directly in front of its door.</summary>
    /// <remarks>
    /// Every factory door sits in the lowest occupied row, so vehicles leave to the south. The apron
    /// is the footprint of the traffic vehicle just below the occupied cells under the door.
    /// </remarks>
    /// <param name="factory">A planned factory.</param>
    /// <returns>The vehicle anchor on the apron and the apron's tiles.</returns>
    internal (Point Anchor, Rectangle Area) GetApron(CampLayoutBuilding factory)
    {
        var key = (factory.BuildingDefinitionId, factory.Anchor.X, factory.Anchor.Y);
        if (!_aprons.TryGetValue(key, out var apron))
            _aprons.Add(key, apron = GetApron(factory, _trafficSizeInTiles));
        return apron;
    }

    /// <summary>Gets the area a vehicle of one size needs directly in front of a factory door.</summary>
    /// <param name="factory">A planned factory.</param>
    /// <param name="trafficSizeInTiles">The footprint size of the vehicle leaving the factory.</param>
    /// <returns>The vehicle anchor on the apron and the apron's tiles.</returns>
    internal static (Point Anchor, Rectangle Area) GetApron(CampLayoutBuilding factory, int trafficSizeInTiles)
    {
        Point door = GetDoorTile(factory);
        Rectangle occupied = BuildingDefinitionCatalog.Get(factory.BuildingDefinitionId)
            .Footprint.GetOccupiedTileBounds(factory.Anchor.X, factory.Anchor.Y);
        var anchor = new Point(door.X, occupied.Bottom + trafficSizeInTiles / 2);
        return (anchor, AiGeometry.GetFootprintBounds(anchor, trafficSizeInTiles));
    }

    /// <summary>Gets whether the apron of a prospective factory is drivable and free of planned buildings.</summary>
    /// <param name="factory">The prospective factory.</param>
    /// <param name="placedAreas">The buildings placed so far.</param>
    /// <returns>Whether vehicles can leave the factory.</returns>
    internal bool IsApronFree(CampLayoutBuilding factory, IEnumerable<BuildingArea> placedAreas)
    {
        (Point anchor, Rectangle area) = GetApron(factory);
        return _trafficReach.GetCost(anchor) is not null &&
            !placedAreas.Any(other => other.Occupied.Intersects(area));
    }

    /// <summary>Checks the same apron constraints for the layout search's stack-allocated trial geometry.</summary>
    internal bool IsApronFree(CampLayoutBuilding factory, ReadOnlySpan<BuildingArea> placedAreas)
    {
        (Point anchor, Rectangle area) = GetApron(factory);
        if (_trafficReach.GetCost(anchor) is null) return false;
        foreach (var other in placedAreas)
            if (other.Occupied.Intersects(area)) return false;
        return true;
    }

    /// <summary>Gets the tile of the door a building releases its units through.</summary>
    /// <param name="building">A planned building that has a door.</param>
    /// <returns>The door tile.</returns>
    private static Point GetDoorTile(CampLayoutBuilding building)
    {
        BuildingFootprint footprint = BuildingDefinitionCatalog.Get(building.BuildingDefinitionId).Footprint;
        return AiGeometry.GetTile(BuildingDoorCatalog.GetDoorPosition(
            building.BuildingDefinitionId,
            footprint.GetAnchorPosition(building.Anchor.X, building.Anchor.Y)));
    }

    /// <summary>Gets the chokepoint tiles through which one region is left.</summary>
    /// <param name="regionId">The region identifier.</param>
    /// <returns>
    /// The cached chokepoint identifier of every such tile; a tile shared by two chokepoints keeps the first.
    /// </returns>
    private Dictionary<Point, int> GetChokepointIds(int regionId)
    {
        if (!_chokepointIdsByRegionId.TryGetValue(regionId, out Dictionary<Point, int>? tiles))
        {
            tiles = [];
            foreach (Chokepoint chokepoint in _regionMap.GetChokepoints(regionId))
            {
                foreach (Point tile in chokepoint.Tiles)
                {
                    tiles.TryAdd(tile, chokepoint.Id);
                }
            }

            _chokepointIdsByRegionId.Add(regionId, tiles);
        }

        return tiles;
    }

}
