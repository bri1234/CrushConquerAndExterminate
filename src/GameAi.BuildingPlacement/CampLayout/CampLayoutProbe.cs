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
using GameCoreLib.Buildings;
using GameCoreLib.Enums;
using GameCoreLib.Map.Analysis;
using Microsoft.Xna.Framework;

namespace GameAi.BuildingPlacement.CampLayout;

/// <summary>Checks whether the remaining core buildings of a first camp fit around a headquarters site.</summary>
/// <remarks>
/// The probe places the buildings greedily in catalog role order and each as close to the headquarters as
/// construction range, spacing, and the clearance around chokepoints allow, and backtracks over a
/// few alternatives. A layout counts only when a tanker can still drive between both tanker stops
/// and a regular two by two ground vehicle can reach both factory aprons and both tanker stops and
/// leave the camp, normally through every chokepoint it reached before the camp was planned. No
/// building may cover the apron in front of a factory door, and a probe gives up after a bounded
/// number of traffic checks. The layout proves that the site has room; it is no building plan.
/// </remarks>
public sealed class CampLayoutProbe
{
    private readonly BuildingSiteChecker _sites;
    private readonly RegionMap _regionMap;
    private readonly Func<int, int, TerrainAttribute> _getTerrain;
    private readonly CampBuildingSet _buildings;
    private readonly int[] _remainingBuildingDefinitionIds;
    private readonly HeadquartersSiteOptions _options;
    private readonly CampLayoutAccess _access;
    private readonly Dictionary<(int Definition, int Radius), Point[]> _anchorOrders = [];
    private int _deepestFailureDepth;
    private CampLayoutFailure _failure;
    private int? _failedBuildingDefinitionId;
    private int _connectivityChecks;
    private bool _searchWasTruncated;

    /// <summary>Creates a probe for one decision.</summary>
    /// <param name="sites">The shared site checker.</param>
    /// <param name="regionMap">The analyzed terrain regions.</param>
    /// <param name="tankerReach">
    /// The anchors the tanker can reach on the current map; all others count as blocked for it.
    /// </param>
    /// <param name="trafficReach">
    /// The anchors the mobile headquarters can reach on the current map. The mobile headquarters is
    /// the reference two by two ground vehicle of the traffic network.
    /// </param>
    /// <param name="getTerrain">Returns the terrain at one valid tile.</param>
    /// <param name="buildings">The faction's camp buildings.</param>
    /// <param name="options">The validated site options.</param>
    public CampLayoutProbe(
        BuildingSiteChecker sites,
        RegionMap regionMap,
        AiPathCostMap tankerReach,
        AiPathCostMap trafficReach,
        Func<int, int, TerrainAttribute> getTerrain,
        CampBuildingSet buildings,
        HeadquartersSiteOptions options)
    {
        ArgumentNullException.ThrowIfNull(sites);
        ArgumentNullException.ThrowIfNull(regionMap);
        ArgumentNullException.ThrowIfNull(tankerReach);
        ArgumentNullException.ThrowIfNull(trafficReach);
        ArgumentNullException.ThrowIfNull(getTerrain);
        ArgumentNullException.ThrowIfNull(buildings);
        ArgumentNullException.ThrowIfNull(options);
        _sites = sites;
        _regionMap = regionMap;
        _getTerrain = getTerrain;
        _buildings = buildings;
        _remainingBuildingDefinitionIds =
        [
            buildings.VehicleFactoryDefinitionId,
            buildings.WeaponsBuildingDefinitionId,
            buildings.InfantryFactoryDefinitionId,
            buildings.ResearchBuildingDefinitionId,
        ];
        _options = options;
        _access = new(sites, regionMap, tankerReach, trafficReach, buildings, options);
    }

    /// <summary>Tries to fit the remaining core buildings around a fixed headquarters and oil supply.</summary>
    /// <param name="headquartersAnchor">The headquarters anchor tile.</param>
    /// <param name="powerStationAnchor">The power station anchor tile.</param>
    /// <param name="oilExtractorAnchor">The oil extractor anchor tile.</param>
    /// <param name="regionId">The region all core buildings must stand in.</param>
    /// <param name="chokepointClearanceInTiles">The free tiles kept around chokepoints.</param>
    /// <param name="keepEntrancesOpen">
    /// Whether vehicles must still reach every chokepoint of the region they reached from the
    /// headquarters before the camp was planned; otherwise reaching any exit suffices.
    /// </param>
    /// <returns>
    /// The trial layout and its reserve rating, or the reason of the deepest failed attempt.
    /// </returns>
    internal CampLayoutProbeResult TryPlan(
        Point headquartersAnchor,
        Point powerStationAnchor,
        Point oilExtractorAnchor,
        int regionId,
        int chokepointClearanceInTiles,
        bool keepEntrancesOpen)
    {
        var placed = new List<CampLayoutBuilding>
        {
            new(_buildings.HeadquartersDefinitionId, headquartersAnchor),
            new(_buildings.PowerStationDefinitionId, powerStationAnchor),
            new(_buildings.OilExtractorDefinitionId, oilExtractorAnchor),
        };
        _deepestFailureDepth = -1;
        _failure = CampLayoutFailure.NoBuildingPosition;
        _failedBuildingDefinitionId = null;
        _connectivityChecks = 0;
        _searchWasTruncated = false;
        HashSet<int> entrances = keepEntrancesOpen ? _access.FindEntrances(headquartersAnchor, regionId) : [];
        if (!PlaceRemaining(placed, 0, regionId, chokepointClearanceInTiles, entrances))
        {
            return new CampLayoutProbeResult(null, 0, _failure, _failedBuildingDefinitionId, _searchWasTruncated);
        }

        return new CampLayoutProbeResult(
            Array.AsReadOnly(placed.ToArray()),
            CalculateReserveScore(placed, headquartersAnchor, regionId),
            null,
            null,
            _searchWasTruncated);
    }

    /// <summary>Places the remaining buildings depth-first over a few alternatives each.</summary>
    /// <param name="placed">The buildings placed so far; receives the complete layout on success.</param>
    /// <param name="index">The index of the next building in the layout order.</param>
    /// <param name="regionId">The region all core buildings must stand in.</param>
    /// <param name="chokepointClearanceInTiles">The free tiles kept around chokepoints.</param>
    /// <param name="entrances">The chokepoints vehicles have to reach from the finished camp.</param>
    /// <returns>Whether a complete connected layout was found.</returns>
    private bool PlaceRemaining(
        List<CampLayoutBuilding> placed,
        int index,
        int regionId,
        int chokepointClearanceInTiles,
        IReadOnlySet<int> entrances)
    {
        if (_connectivityChecks >= _options.MaximumConnectivityChecksPerProbe)
        {
            _searchWasTruncated = true;
            return false;
        }

        if (index == _remainingBuildingDefinitionIds.Length)
        {
            _connectivityChecks++;
            var failure = _access.CheckConnections(placed, regionId, entrances);
            if (failure is { } reason)
            {
                RecordFailure(index, reason.Failure, reason.BuildingDefinitionId);
            }

            return failure is null;
        }

        int definitionId = _remainingBuildingDefinitionIds[index];
        Point[] anchors = FindAnchors(placed, definitionId, regionId, chokepointClearanceInTiles);
        if (anchors.Length == 0)
        {
            RecordFailure(index, CampLayoutFailure.NoBuildingPosition, definitionId);
            return false;
        }

        foreach (Point anchor in anchors)
        {
            placed.Add(new CampLayoutBuilding(definitionId, anchor));
            if (PlaceRemaining(placed, index + 1, regionId, chokepointClearanceInTiles, entrances))
            {
                return true;
            }

            placed.RemoveAt(placed.Count - 1);
        }

        return false;
    }

    /// <summary>Finds the legal anchors closest to the headquarters for one more building.</summary>
    /// <param name="placed">The buildings placed so far, headquarters first.</param>
    /// <param name="definitionId">The building to place.</param>
    /// <param name="regionId">The region the building must stand in.</param>
    /// <param name="chokepointClearanceInTiles">The free tiles kept around chokepoints.</param>
    /// <returns>At most the configured number of anchors, closest first.</returns>
    private Point[] FindAnchors(
        IReadOnlyList<CampLayoutBuilding> placed,
        int definitionId,
        int regionId,
        int chokepointClearanceInTiles)
    {
        Span<BuildingArea> placedAreas = stackalloc BuildingArea[placed.Count];
        Span<Rectangle> rangeSources = stackalloc Rectangle[placed.Count];
        Span<Rectangle> placedAprons = stackalloc Rectangle[placed.Count];
        int sourceCount = 0;
        int apronCount = 0;
        int firstRow = int.MaxValue, firstColumn = int.MaxValue;
        int lastRow = int.MinValue, lastColumn = int.MinValue;
        BuildingDefinition candidate = BuildingDefinitionCatalog.Get(definitionId);
        for (int index = 0; index < placed.Count; index++)
        {
            var building = placed[index];
            BuildingArea area = BuildingSiteChecker.GetArea(building.BuildingDefinitionId, building.Anchor);
            placedAreas[index] = area;
            if (BuildingSystem.ProvidesPlacementRange(candidate,
                BuildingDefinitionCatalog.Get(building.BuildingDefinitionId)))
            {
                Rectangle bounds = area.Reserved;
                rangeSources[sourceCount++] = bounds;
                firstRow = Math.Min(firstRow, bounds.Top);
                lastRow = Math.Max(lastRow, bounds.Bottom);
                firstColumn = Math.Min(firstColumn, bounds.Left);
                lastColumn = Math.Max(lastColumn, bounds.Right);
            }
            if (_access.IsFactory(building.BuildingDefinitionId))
                placedAprons[apronCount++] = _access.GetApron(building).Area;
        }
        rangeSources = rangeSources[..sourceCount];
        placedAprons = placedAprons[..apronCount];
        bool isFactory = _access.IsFactory(definitionId);
        BuildingFootprint footprint = candidate.Footprint;
        int range = BuildingSystem.MaximumPlacementDistanceInTiles;
        firstRow -= range + footprint.HeightInTiles + footprint.YOffsetInTiles;
        lastRow += range - footprint.YOffsetInTiles;
        firstColumn -= range + footprint.WidthInTiles + footprint.XOffsetInTiles;
        lastColumn += range - footprint.XOffsetInTiles;

        // Geometry ordering is shared by translated layouts; legality remains decision-scoped.
        Point origin = placed[0].Anchor;
        int radius = Math.Max(Math.Max(Math.Abs(firstColumn - origin.X), Math.Abs(lastColumn - origin.X)),
            Math.Max(Math.Abs(firstRow - origin.Y), Math.Abs(lastRow - origin.Y)));
        radius = (radius + 7) / 8 * 8;
        var anchors = new List<Point>(_options.LayoutAlternativesPerBuilding);
        foreach (Point offset in OrderedOffsets(definitionId, radius))
        {
            Point anchor = origin + offset;
            if (anchor.X < firstColumn || anchor.X > lastColumn || anchor.Y < firstRow || anchor.Y > lastRow) continue;
            BuildingArea area = BuildingSiteChecker.GetArea(definitionId, anchor);
            Rectangle bounds = area.Reserved;
            // The apron comes last: a door position exists only for buildings inside the map.
            if ((!_sites.IsExisting(definitionId, anchor) && !IsInConstructionRange(bounds, rangeSources, range)) ||
                ConflictsWithLayout(area, placedAreas, placedAprons) ||
                _sites.GetRegionId(definitionId, anchor, chokepointClearanceInTiles) != regionId ||
                !_sites.CanPlan(definitionId, anchor) ||
                (isFactory && !_access.IsApronFree(new CampLayoutBuilding(definitionId, anchor), placedAreas)))
            {
                continue;
            }

            if (anchors.Count == _options.LayoutAlternativesPerBuilding)
            {
                _searchWasTruncated = true;
                break;
            }
            anchors.Add(anchor);
            // Once this probe is already truncated, another omitted alternative cannot change its diagnostics.
            if (_searchWasTruncated && anchors.Count == _options.LayoutAlternativesPerBuilding) break;
        }
        return anchors.ToArray();
    }

    /// <summary>Caches only relative distance/Y/X ordering, never occupancy or permitted observations.</summary>
    private Point[] OrderedOffsets(int definitionId, int radius)
    {
        if (_anchorOrders.TryGetValue((definitionId, radius), out var cached)) return cached;
        var footprint = BuildingDefinitionCatalog.Get(definitionId).Footprint;
        Rectangle headquarters = BuildingSiteChecker.GetBounds(_buildings.HeadquartersDefinitionId, Point.Zero);
        var ordered = new List<(Point Anchor, long Distance)>();
        for (int row = -radius; row <= radius; row++)
        {
            for (int column = -radius; column <= radius; column++)
            {
                Rectangle bounds = footprint.GetTileBounds(column, row);
                long horizontal = 2L * bounds.Left + bounds.Width - (2L * headquarters.Left + headquarters.Width);
                long vertical = 2L * bounds.Top + bounds.Height - (2L * headquarters.Top + headquarters.Height);
                ordered.Add((new Point(column, row), horizontal * horizontal + vertical * vertical));
            }
        }
        ordered.Sort(CompareAnchors);
        cached = ordered.Select(candidate => candidate.Anchor).ToArray();
        _anchorOrders.Add((definitionId, radius), cached);
        return cached;
    }

    /// <summary>Preserves the original integral-distance and coordinate tie breakers.</summary>
    private static int CompareAnchors((Point Anchor, long Distance) first, (Point Anchor, long Distance) second)
    {
        int comparison = first.Distance.CompareTo(second.Distance);
        if (comparison == 0) comparison = first.Anchor.Y.CompareTo(second.Anchor.Y);
        return comparison == 0 ? first.Anchor.X.CompareTo(second.Anchor.X) : comparison;
    }

    /// <summary>Checks construction reach without allocating a predicate for every trial anchor.</summary>
    private static bool IsInConstructionRange(Rectangle bounds, ReadOnlySpan<Rectangle> sources, int range)
    {
        foreach (var source in sources)
            if (BuildingSystem.IsWithinPlacementDistance(bounds, source, range)) return true;
        return false;
    }

    /// <summary>Preserves spacing and apron checks without per-anchor closures or enumerators.</summary>
    private bool ConflictsWithLayout(BuildingArea area, ReadOnlySpan<BuildingArea> placed, ReadOnlySpan<Rectangle> aprons)
    {
        foreach (var other in placed)
            if (_sites.AreTooClose(other, area)) return true;
        foreach (var apron in aprons)
            if (apron.Intersects(area.Occupied)) return true;
        return false;
    }

    /// <summary>Checks occupied reserve tiles without allocating a predicate inside the tile scan.</summary>
    private static bool ContainsTile(Rectangle[] reserved, int column, int row)
    {
        foreach (var bounds in reserved)
            if (bounds.Contains(column, row)) return true;
        return false;
    }

    /// <summary>Rechecks a retained layout with the same access rules used during search.</summary>
    public bool ValidateLayout(IReadOnlyList<CampLayoutBuilding> layout, int regionId, bool keepEntrancesOpen) =>
        _access.ValidateLayout(layout, regionId, keepEntrancesOpen);

    /// <summary>Rechecks tower placement against reserved aprons, tanker routes, and camp exits.</summary>
    public bool ValidateDefenses(IReadOnlyList<CampLayoutBuilding> layout, int regionId,
        IReadOnlyList<Point> exits, IReadOnlyList<CampLayoutBuilding>? obstacles = null) =>
        _access.ValidateDefenses(layout, regionId, exits, obstacles);

    /// <summary>Checks that no free spot beside a vehicle factory, where vehicles appear, is walled off.</summary>
    /// <param name="layout">The buildings standing or planned, the headquarters first.</param>
    /// <returns>Whether every vehicle the factories release can drive away.</returns>
    public bool KeepsVehicleReleasesOpen(IReadOnlyList<CampLayoutBuilding> layout) =>
        _access.KeepsVehicleReleasesOpen(layout);

    /// <summary>Remembers the reason of the deepest failed layout attempt.</summary>
    /// <param name="depth">The number of remaining buildings already placed at the failure.</param>
    /// <param name="failure">The failure reason.</param>
    /// <param name="buildingDefinitionId">The building concerned, if any.</param>
    private void RecordFailure(int depth, CampLayoutFailure failure, int? buildingDefinitionId)
    {
        if (depth <= _deepestFailureDepth)
        {
            return;
        }

        _deepestFailureDepth = depth;
        _failure = failure;
        _failedBuildingDefinitionId = buildingDefinitionId;
    }

    /// <summary>Rates the free buildable room the region leaves around the headquarters.</summary>
    /// <param name="placed">The complete trial layout.</param>
    /// <param name="headquartersAnchor">The headquarters anchor tile.</param>
    /// <param name="regionId">The region of the camp.</param>
    /// <returns>The reserve rating from zero to one.</returns>
    private double CalculateReserveScore(
        IReadOnlyList<CampLayoutBuilding> placed,
        Point headquartersAnchor,
        int regionId)
    {
        Rectangle[] reserved = placed
            .Select(building => BuildingSiteChecker.GetBounds(building.BuildingDefinitionId, building.Anchor))
            .ToArray();
        int radius = _options.ReserveRadiusInTiles;
        int freeTiles = 0;
        for (int row = Math.Max(0, headquartersAnchor.Y - radius);
             row <= Math.Min(_regionMap.HeightInTiles - 1, headquartersAnchor.Y + radius);
             row++)
        {
            for (int column = Math.Max(0, headquartersAnchor.X - radius);
                 column <= Math.Min(_regionMap.WidthInTiles - 1, headquartersAnchor.X + radius);
                 column++)
            {
                if (_regionMap.GetRegionId(column, row) == regionId &&
                    _getTerrain(column, row).AllowsBuilding(isOccupiedCell: true) &&
                    !ContainsTile(reserved, column, row))
                {
                    freeTiles++;
                    if (freeTiles >= _options.FullReserveTileCount) return 1.0;
                }
            }
        }

        return Math.Min(1.0, freeTiles / (double)_options.FullReserveTileCount);
    }
}
