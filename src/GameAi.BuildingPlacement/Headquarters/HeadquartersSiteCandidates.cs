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
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Map.Analysis;
using Microsoft.Xna.Framework;

namespace GameAi.BuildingPlacement.Headquarters;

/// <summary>Generates legal headquarters and oil-supply pairs in deterministic search order.</summary>
internal sealed class HeadquartersSiteCandidates
{
    private const int CostPerTile = 10;
    // Extractor and power-station entrances, station size, construction range, and headquarters size.
    private const int OilReachMarginInTiles = 16;
    private readonly AiSpatialQueries _spatial;
    private readonly RegionMap _regionMap;
    private readonly IReadOnlyList<AiOilPatchObservation> _oilPatches;
    private readonly CampBuildingSet _buildings;
    private readonly AiPathCostMap _travelCosts;
    private readonly HeadquartersSiteOptions _options;
    private readonly BuildingSiteChecker _sites;
    private readonly IReadOnlyDictionary<int, Point> _existingBuildings;
    private readonly Func<Point, bool>? _canUseHeadquartersAnchor;
    private readonly Dictionary<Point, bool> _headquartersAvailability = [];
    private readonly Dictionary<(int Travel, int Clearance), HeadquartersAnchor?[]> _headquartersSitesByPass = [];

    /// <summary>Gets the cumulative number of candidate checks across regular and fallback searches.</summary>
    internal long PairCheckCount
    {
        get; private set;
    }

    /// <summary>Gets whether a retained-alternative limit omitted any candidate.</summary>
    internal bool SearchWasTruncated
    {
        get; private set;
    }

    /// <summary>Creates candidate generation sharing the decision's site checker and path costs.</summary>
    internal HeadquartersSiteCandidates(AiSpatialQueries spatial, RegionMap regionMap,
        IReadOnlyList<AiOilPatchObservation> oilPatches, CampBuildingSet buildings, AiPathCostMap travelCosts,
        HeadquartersSiteOptions options, BuildingSiteChecker sites, IReadOnlyDictionary<int, Point> existingBuildings,
        Func<Point, bool>? canUseHeadquartersAnchor)
    {
        _spatial = spatial;
        _regionMap = regionMap;
        _oilPatches = oilPatches;
        _buildings = buildings;
        _travelCosts = travelCosts;
        _options = options;
        _sites = sites;
        _existingBuildings = existingBuildings;
        _canUseHeadquartersAnchor = canUseHeadquartersAnchor;
    }

    /// <summary>Shares source-independent facts while retaining fresh per-source diagnostics and alternatives.</summary>
    private HeadquartersSiteCandidates(HeadquartersSiteCandidates prepared, Guid oilPatchId)
    {
        _spatial = prepared._spatial;
        _regionMap = prepared._regionMap;
        _oilPatches = prepared._oilPatches.Where(patch => patch.Id == oilPatchId).ToArray();
        _buildings = prepared._buildings;
        _travelCosts = prepared._travelCosts;
        _options = prepared._options;
        _sites = prepared._sites;
        _existingBuildings = prepared._existingBuildings;
        _canUseHeadquartersAnchor = prepared._canUseHeadquartersAnchor;
        _headquartersAvailability = prepared._headquartersAvailability;
        _headquartersSitesByPass = prepared._headquartersSitesByPass;
    }

    /// <summary>Starts independent search diagnostics for one source while sharing immutable decision inputs.</summary>
    internal HeadquartersSiteCandidates ForOilPatch(Guid oilPatchId) => new(this, oilPatchId);

    /// <summary>
    /// Retains several power-station positions for each reachable headquarters anchor and oil source.
    /// Each power station stands directly inside the headquarters' construction range.
    /// </summary>
    /// <param name="maximumTravelTiles">The route limit of the mobile headquarters.</param>
    /// <param name="maximumTankerTiles">The tanker route limit.</param>
    /// <param name="chokepointClearanceTiles">The free tiles kept around chokepoints.</param>
    /// <returns>The supply variants per headquarters anchor and oil source.</returns>
    internal Dictionary<(Point Anchor, Guid OilPatchId), List<HeadquartersSitePair>> FindSitePairs(
        int maximumTravelTiles,
        int maximumTankerTiles,
        int chokepointClearanceTiles)
    {
        var pairs = new Dictionary<(Point Anchor, Guid OilPatchId), List<HeadquartersSitePair>>();
        if (!AiDocking.TryGetApproachTile(_buildings.PowerStationDefinitionId, Point.Zero, out Point approachOffset))
        {
            return pairs;
        }

        if (!_headquartersSitesByPass.TryGetValue((maximumTravelTiles, chokepointClearanceTiles), out var headquartersSites))
        {
            int width = checked(2 * maximumTravelTiles + 1);
            headquartersSites = new HeadquartersAnchor?[checked(width * width)];
            _headquartersSitesByPass.Add((maximumTravelTiles, chokepointClearanceTiles), headquartersSites);
        }
        int reach = maximumTravelTiles + maximumTankerTiles + OilReachMarginInTiles;
        int extractor = _buildings.OilExtractorDefinitionId;
        foreach (AiOilPatchObservation oilPatch in _oilPatches
                     .Where(oilPatch => !oilPatch.IsBurning && (oilPatch.IsOilUnlimited || oilPatch.OilContent > 0) && (!oilPatch.IsOccupied ||
                         _sites.IsExisting(extractor, AiGeometry.GetTile(oilPatch.Position))))
                     .OrderBy(oilPatch => AiGeometry.GetTile(oilPatch.Position).Y)
                     .ThenBy(oilPatch => AiGeometry.GetTile(oilPatch.Position).X)
                     .ThenBy(oilPatch => oilPatch.Id))
        {
            Point extractorAnchor = AiGeometry.GetTile(oilPatch.Position);
            if (BuildingSiteChecker.GetChebyshevDistance(_travelCosts.Start, extractorAnchor) > reach ||
                !_sites.CanPlan(extractor, extractorAnchor) ||
                !AiDocking.TryGetApproachTile(extractor, extractorAnchor, out Point extractorApproach))
            {
                continue;
            }

            var supply = new OilSupply(
                oilPatch.Id,
                extractorAnchor,
                BuildingSiteChecker.GetArea(extractor, extractorAnchor),
                _spatial.FindPathCosts(
                    _buildings.TankerDefinitionId,
                    extractorApproach,
                    maximumTankerTiles * CostPerTile));
            // A bounded route cannot leave this square around its starting approach tile.
            int radius = maximumTankerTiles;
            var approachBounds = new Rectangle(
                extractorApproach.X - radius,
                extractorApproach.Y - radius,
                2 * radius + 1,
                2 * radius + 1);
            // Direct row-major lookup avoids hashing the same (anchor, source) pair for every station.
            var alternativesByAnchor = new List<HeadquartersSitePair>?[headquartersSites.Length];
            foreach ((Point approach, int tankerCost) in supply.TankerCosts.GetReachedAnchors(approachBounds))
            {
                AddPowerStationPairs(
                    pairs,
                    alternativesByAnchor,
                    headquartersSites,
                    supply,
                    approach - approachOffset,
                    tankerCost,
                    maximumTravelTiles * CostPerTile,
                    chokepointClearanceTiles);
            }
        }

        return pairs;
    }

    /// <summary>Records headquarters anchors served by one power-station anchor.</summary>
    /// <param name="pairs">The supply variants retained so far.</param>
    /// <param name="alternativesByAnchor">The same retained lists indexed by map anchor for this source.</param>
    /// <param name="headquartersSites">Caches anchor geometry and legality for this search pass.</param>
    /// <param name="supply">The oil source and its tanker route costs.</param>
    /// <param name="powerStationAnchor">The prospective power-station anchor.</param>
    /// <param name="tankerCost">The route cost from the extractor to the power station's approach.</param>
    /// <param name="maximumTravelCost">The route limit of the mobile headquarters in cost units.</param>
    /// <param name="chokepointClearanceTiles">The free tiles kept around chokepoints.</param>
    private void AddPowerStationPairs(
        Dictionary<(Point Anchor, Guid OilPatchId), List<HeadquartersSitePair>> pairs,
        List<HeadquartersSitePair>?[] alternativesByAnchor,
        HeadquartersAnchor?[] headquartersSites,
        OilSupply supply,
        Point powerStationAnchor,
        int tankerCost,
        int maximumTravelCost,
        int chokepointClearanceTiles)
    {
        int powerStation = _buildings.PowerStationDefinitionId;
        BuildingArea powerStationArea = BuildingSiteChecker.GetArea(powerStation, powerStationAnchor);
        // Fixed camp roles must not consume the short list with supply candidates that already violate spacing.
        foreach (var building in _existingBuildings)
        {
            if (building.Key != powerStation &&
                _sites.AreTooClose(powerStationArea, BuildingSiteChecker.GetArea(building.Key, building.Value)))
                return;
        }

        Rectangle powerStationBounds = powerStationArea.Reserved;
        int headquarters = _buildings.HeadquartersDefinitionId;
        BuildingFootprint footprint = BuildingDefinitionCatalog.Get(headquarters).Footprint;
        int range = BuildingSystem.MaximumPlacementDistanceInTiles;
        var headquartersAnchors = new Rectangle(
            powerStationBounds.Left - range - footprint.WidthInTiles - footprint.XOffsetInTiles,
            powerStationBounds.Top - range - footprint.HeightInTiles - footprint.YOffsetInTiles,
            powerStationBounds.Width + 2 * range + footprint.WidthInTiles + 1,
            powerStationBounds.Height + 2 * range + footprint.HeightInTiles + 1);

        // Every step moves at most one tile along each axis. Clip the window before checking
        // individual anchors, including the parts beyond the map or the travel limit.
        int travelRadius = maximumTravelCost / CostPerTile;
        headquartersAnchors = Rectangle.Intersect(headquartersAnchors, new Rectangle(
            _travelCosts.Start.X - travelRadius,
            _travelCosts.Start.Y - travelRadius,
            2 * travelRadius + 1,
            2 * travelRadius + 1));
        headquartersAnchors = Rectangle.Intersect(headquartersAnchors, new Rectangle(
            0, 0, _regionMap.WidthInTiles, _regionMap.HeightInTiles));
        bool hasFixedHeadquarters = _existingBuildings.TryGetValue(headquarters, out Point fixedHeadquarters);
        if (hasFixedHeadquarters)
        {
            headquartersAnchors = Rectangle.Intersect(headquartersAnchors,
                new Rectangle(fixedHeadquarters.X, fixedHeadquarters.Y, 1, 1));
        }
        if (headquartersAnchors.Width == 0 || headquartersAnchors.Height == 0 ||
            _sites.AreTooClose(supply.ExtractorArea, powerStationArea))
        {
            return;
        }

        int regionId = _sites.GetRegionId(powerStation, powerStationAnchor, chokepointClearanceTiles);
        if (regionId == 0 ||
            _regionMap.Regions[regionId - 1].TileCount < _options.MinimumRegionTileCount ||
            !_sites.CanPlan(powerStation, powerStationAnchor))
        {
            return;
        }

        for (int row = headquartersAnchors.Top; row < headquartersAnchors.Bottom; row++)
        {
            for (int column = headquartersAnchors.Left; column < headquartersAnchors.Right; column++)
            {
                PairCheckCount++;
                var anchor = new Point(column, row);
                int? candidateCost = hasFixedHeadquarters ? 0 : _travelCosts.GetCost(anchor);
                if (candidateCost is not int travelCost ||
                    travelCost > maximumTravelCost)
                {
                    continue;
                }

                int anchorIndex = (row - _travelCosts.Start.Y + travelRadius) * (2 * travelRadius + 1) +
                    column - _travelCosts.Start.X + travelRadius;
                List<HeadquartersSitePair>? alternatives = alternativesByAnchor[anchorIndex];
                if (alternatives?.Count == _options.PowerStationAlternativesPerOilPatch &&
                    alternatives[^1].TankerCost <= tankerCost)
                {
                    SearchWasTruncated = true;
                    continue;
                }

                if (headquartersSites[anchorIndex] is not { } site)
                {
                    site = new HeadquartersAnchor(BuildingSiteChecker.GetArea(headquarters, anchor),
                        _sites.GetRegionId(headquarters, anchor, chokepointClearanceTiles),
                        _sites.CanPlan(headquarters, anchor));
                    headquartersSites[anchorIndex] = site;
                }
                BuildingArea area = site.Area;
                if (site.RegionId != regionId || !site.CanPlan ||
                    !BuildingSystem.IsWithinPlacementDistance(area.Reserved, powerStationBounds, range) ||
                    _sites.AreTooClose(powerStationArea, area) ||
                    _sites.AreTooClose(supply.ExtractorArea, area) || !CanUseHeadquartersAnchor(anchor))
                {
                    continue;
                }

                var pair = new HeadquartersSitePair(
                    supply.OilPatchId,
                    supply.ExtractorAnchor,
                    powerStationAnchor,
                    regionId,
                    travelCost,
                    tankerCost);
                if (alternatives is null)
                {
                    alternatives = [];
                    pairs.Add((anchor, supply.OilPatchId), alternatives);
                    alternativesByAnchor[anchorIndex] = alternatives;
                }

                int insertion = 0;
                while (insertion < alternatives.Count && alternatives[insertion].TankerCost <= tankerCost)
                {
                    insertion++;
                }

                alternatives.Insert(insertion, pair);
                if (alternatives.Count > _options.PowerStationAlternativesPerOilPatch)
                {
                    alternatives.RemoveAt(alternatives.Count - 1);
                    SearchWasTruncated = true;
                }
            }
        }
    }

    /// <summary>Caches optional current-occupancy checks across supply variants for the same anchor.</summary>
    private bool CanUseHeadquartersAnchor(Point anchor)
    {
        if (_canUseHeadquartersAnchor is null)
        {
            return true;
        }

        if (!_headquartersAvailability.TryGetValue(anchor, out bool available))
        {
            _headquartersAvailability[anchor] = available = _canUseHeadquartersAnchor(anchor);
        }

        return available;
    }

    /// <summary>Stores source-independent headquarters facts for one pass and chokepoint clearance.</summary>
    private readonly record struct HeadquartersAnchor(BuildingArea Area, int RegionId, bool CanPlan);

    /// <summary>Describes one oil source prepared for the power-station search.</summary>
    /// <param name="OilPatchId">The oil-source identifier.</param>
    /// <param name="ExtractorAnchor">The extractor anchor on the source.</param>
    /// <param name="ExtractorArea">The extractor's reserved and occupied rectangles.</param>
    /// <param name="TankerCosts">The tanker route costs from the extractor's entrance.</param>
    private sealed record OilSupply(
        Guid OilPatchId,
        Point ExtractorAnchor,
        BuildingArea ExtractorArea,
        AiPathCostMap TankerCosts);

}
