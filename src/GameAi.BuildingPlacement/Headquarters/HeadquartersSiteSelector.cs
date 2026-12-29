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
using GameAi.BuildingPlacement.Oil;
using GameAi.TerrainAnalysis;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Enums;
using GameCoreLib.Map.Analysis;
using Microsoft.Xna.Framework;

namespace GameAi.BuildingPlacement.Headquarters;

/// <summary>Selects where the mobile headquarters deploys into the first camp.</summary>
/// <remarks>
/// Candidates grow outward from the oil sources. The first power station is built before any other
/// building exists, so it has to stand close to an extractor and directly inside the construction
/// range of the headquarters. Oil-source safety takes precedence over the economic rating and
/// the seeded choice among similar sites. Every pair is also rated by the defense of its region, the route of
/// the mobile headquarters, and the tanker route. Because the expansion room can only raise a
/// rating, the pairs are ranked by an upper bound and only the best ones pay for a trial layout of
/// the remaining core buildings. No core building may stand next to a chokepoint, because
/// the camp is defended there, and the camp may cut off one of its entrances only as a last resort.
/// </remarks>
public sealed class HeadquartersSiteSelector
{
    private readonly HeadquartersSiteOptions _options;
    private readonly int _randomSeed;
    private readonly int _minimumCandidates;
    private readonly CampLayoutProbe _probe;
    private readonly HeadquartersSiteCandidates _candidates;
    private readonly HeadquartersSiteScoring _scoring;
    private readonly IReadOnlyList<AiOilPatchObservation> _oilPatches;
    private readonly CampBuildingSet _buildings;
    private readonly OilPatchSafetyEvaluator _oilSafety;
    private int _layoutProbeCount;
    private bool _searchWasTruncated;

    /// <summary>Prepares a selection for one decision.</summary>
    /// <param name="spatial">The spatial queries valid for the current decision.</param>
    /// <param name="getTerrain">Returns the terrain at one valid tile.</param>
    /// <param name="regionMap">The analyzed terrain regions.</param>
    /// <param name="evaluations">The defense ratings of the regions in identifier order.</param>
    /// <param name="oilPatches">The known oil sources.</param>
    /// <param name="buildings">The faction's camp buildings.</param>
    /// <param name="travelCosts">
    /// The route costs of the mobile headquarters from its origin; they must cover the complete map,
    /// because the traffic check of the trial layout reuses them.
    /// </param>
    /// <param name="options">The site options.</param>
    /// <param name="randomSeed">The seed choosing among similarly rated sites.</param>
    /// <param name="existingBuildings">The fixed anchors of adopted camp buildings, if any.</param>
    /// <param name="canUseHeadquartersAnchor">Optional current-occupancy validation for headquarters relocation.</param>
    /// <param name="enemyUnits">Currently visible enemy units used to assess source safety.</param>
    /// <param name="enemyStructures">Currently visible enemy structures used to assess source safety.</param>
    /// <param name="extractorReach">
    /// The route costs of the mobile oil extractor from its origin, or null. With them, a site's source must be one the
    /// extractor reaches: on the converted map SP_ROBO_06 the mobile headquarters reached a camp the extractor, a
    /// larger vehicle, could not, and the extractor stopped at a cliff across from its source for good.
    /// </param>
    /// <param name="minimumCandidates">Minimum feasible alternatives before rating pruning, bounded to eight and the existing probe limit.</param>
    public HeadquartersSiteSelector(
        AiSpatialQueries spatial,
        Func<int, int, TerrainAttribute> getTerrain,
        RegionMap regionMap,
        IReadOnlyList<TerrainRegionEvaluation> evaluations,
        IReadOnlyList<AiOilPatchObservation> oilPatches,
        CampBuildingSet buildings,
        AiPathCostMap travelCosts,
        HeadquartersSiteOptions options,
        int randomSeed,
        IReadOnlyDictionary<int, Point>? existingBuildings = null,
        Func<Point, bool>? canUseHeadquartersAnchor = null,
        IReadOnlyList<AiMobileObservation>? enemyUnits = null,
        IReadOnlyList<AiStructureObservation>? enemyStructures = null,
        AiPathCostMap? extractorReach = null, int minimumCandidates = 1)
    {
        ArgumentNullException.ThrowIfNull(spatial);
        ArgumentNullException.ThrowIfNull(getTerrain);
        ArgumentNullException.ThrowIfNull(regionMap);
        ArgumentNullException.ThrowIfNull(evaluations);
        ArgumentNullException.ThrowIfNull(oilPatches);
        ArgumentNullException.ThrowIfNull(buildings);
        ArgumentNullException.ThrowIfNull(travelCosts);
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        _options = options;
        _randomSeed = randomSeed;
        _minimumCandidates = Math.Clamp(minimumCandidates, 1, 8);
        var fixedBuildings = existingBuildings ?? new Dictionary<int, Point>();
        var sites = new BuildingSiteChecker(
            spatial,
            regionMap,
            options.BuildingSpacingInTiles,
            options.ChokepointClearanceInTiles,
            fixedBuildings);
        AiPathCostMap tankerReach = spatial.FindPathCosts(
            buildings.TankerDefinitionId,
            travelCosts.Start,
            int.MaxValue);
        _probe = new CampLayoutProbe(sites, regionMap, tankerReach, travelCosts, getTerrain, buildings, options);
        _oilPatches = oilPatches;
        _buildings = buildings;
        _oilSafety = new OilPatchSafetyEvaluator(regionMap, evaluations, sites, buildings, options,
            enemyUnits ?? [], enemyStructures ?? []);
        IReadOnlyList<AiOilPatchObservation> sitePatches = extractorReach is null
            ? oilPatches
            : [.. oilPatches.Where(patch => extractorReach.GetCost(AiGeometry.GetTile(patch.Position)) is not null)];
        _candidates = new(spatial, regionMap, sitePatches, buildings, travelCosts, options, sites,
            fixedBuildings, canUseHeadquartersAnchor);
        _scoring = new(evaluations, options, _oilSafety);
    }

    /// <summary>Reuses one decision's navigation, geometry and legality caches for another source shortlist.</summary>
    private HeadquartersSiteSelector(HeadquartersSiteSelector prepared, Guid oilPatchId)
    {
        _options = prepared._options;
        _randomSeed = prepared._randomSeed;
        _minimumCandidates = prepared._minimumCandidates;
        _probe = prepared._probe;
        _oilPatches = prepared._oilPatches;
        _buildings = prepared._buildings;
        _oilSafety = prepared._oilSafety;
        _scoring = prepared._scoring;
        _candidates = prepared._candidates.ForOilPatch(oilPatchId);
    }

    /// <summary>Selects layouts for one known source using this decision's shared preparation and fresh search counters.</summary>
    public HeadquartersSiteSelection SelectSource(Guid oilPatchId) => new HeadquartersSiteSelector(this, oilPatchId).Select();

    /// <summary>Uses regular limits first, then checks relaxed limits if no safe in-camp supply fits.</summary>
    /// <remarks>
    /// The relaxed limits first keep the camp entrances open; only when that fails as well may a camp
    /// cut off an entrance, because a site with a blocked entrance is still better than no camp.
    /// </remarks>
    /// <returns>The selection result.</returns>
    public HeadquartersSiteSelection Select()
    {
        RatedHeadquartersSitePair[] regularPairs = RankSitePairs(
            _options.MaximumTravelDistanceInTiles,
            _options.MaximumTankerDistanceInTiles,
            _options.ChokepointClearanceInTiles);
        HeadquartersSiteSelection regular = Select(
            regularPairs,
            _options.ChokepointClearanceInTiles,
            keepEntrancesOpen: true,
            usedFallbackLimits: false);
        if (regular.Selected is { OilSafety: { IsInsideCamp: true, IsThreatened: false } })
        {
            return regular;
        }

        RatedHeadquartersSitePair[] fallbackPairs = RankSitePairs(
            _options.FallbackTravelDistanceInTiles,
            _options.FallbackTankerDistanceInTiles,
            _options.FallbackChokepointClearanceInTiles);
        HeadquartersSiteSelection relaxed = Select(
            fallbackPairs,
            _options.FallbackChokepointClearanceInTiles,
            keepEntrancesOpen: true,
            usedFallbackLimits: true);
        if (regular.Selected is { } regularSite)
        {
            // A shorter outside route must not hide a protected source within the supported fallback reach.
            return relaxed.Selected is { } relaxedSite && relaxedSite.OilSafety.CompareTo(regularSite.OilSafety) < 0
                ? relaxed
                : regular with
                {
                    LayoutProbeCount = _layoutProbeCount,
                    PairCheckCount = _candidates.PairCheckCount,
                    SearchWasTruncated = _searchWasTruncated
                };
        }
        return relaxed.Selected is not null
            ? relaxed
            : Select(
                fallbackPairs,
                _options.FallbackChokepointClearanceInTiles,
                keepEntrancesOpen: false,
                usedFallbackLimits: true);
    }

    /// <summary>Selects the best rated supply of the relaxed limits without a trial layout of the other buildings.</summary>
    /// <remarks>
    /// For a caller that would rather build a camp whose other buildings find their places one by one than none at
    /// all, once <see cref="Select"/> has found no site. The layout holds only the headquarters, the power station and
    /// the extractor, the expansion room is rated zero, and the site counts as one that cuts off an entrance.
    /// </remarks>
    /// <returns>The site, or null when no supply fits the relaxed limits either.</returns>
    public HeadquartersSite? SelectSupplyOnly()
    {
        RatedHeadquartersSitePair[] ranked = RankSitePairs(
            _options.FallbackTravelDistanceInTiles,
            _options.FallbackTankerDistanceInTiles,
            _options.FallbackChokepointClearanceInTiles);
        if (ranked.Length == 0)
        {
            return null;
        }

        RatedHeadquartersSitePair best = ranked[0];
        CampLayoutBuilding[] supply =
        [
            new(_buildings.HeadquartersDefinitionId, best.Anchor),
            new(_buildings.PowerStationDefinitionId, best.Pair.PowerStationAnchor),
            new(_buildings.OilExtractorDefinitionId, best.Pair.OilExtractorAnchor),
        ];
        return _scoring.CreateSite(best, new CampLayoutProbeResult(supply, 0, null, null, false)) with
        {
            KeepsEntrancesOpen = false
        };
    }

    /// <summary>Rates every known oil source relative to the camp of one site.</summary>
    /// <remarks>
    /// The rating uses the same evaluator, enemies and site options as the selection, so a source rates the
    /// same here as it did for the site's own supply.
    /// </remarks>
    /// <param name="site">The site whose camp the sources are rated against, usually the selected one.</param>
    /// <returns>The safety of each oil source by its identifier.</returns>
    public IReadOnlyDictionary<Guid, OilPatchSafety> RateOilSources(HeadquartersSite site)
    {
        ArgumentNullException.ThrowIfNull(site);
        return _oilPatches.ToDictionary(patch => patch.Id,
            patch => _oilSafety.Evaluate(AiGeometry.GetTile(patch.Position), site.HeadquartersAnchor, site.RegionId));
    }

    /// <summary>Runs one complete selection pass.</summary>
    /// <param name="ranked">The retained supply variants, ordered by safety and then their rating upper bound.</param>
    /// <param name="chokepointClearanceTiles">The free tiles kept around chokepoints.</param>
    /// <param name="keepEntrancesOpen">Whether the camp must keep every entrance of its region reachable.</param>
    /// <param name="usedFallbackLimits">Whether these are the relaxed limits.</param>
    /// <returns>The pass result.</returns>
    private HeadquartersSiteSelection Select(
        RatedHeadquartersSitePair[] ranked,
        int chokepointClearanceTiles,
        bool keepEntrancesOpen,
        bool usedFallbackLimits)
    {
        var candidates = new List<HeadquartersSite>();
        var rejections = new List<HeadquartersSiteRejection>();
        double bestTotal = double.NegativeInfinity;
        OilPatchSafety? bestSafety = null;
        int probeCount = 0;
        foreach (RatedHeadquartersSitePair rated in ranked)
        {
            if (candidates.Count >= _minimumCandidates && bestSafety is { } safety && (rated.OilSafety.CompareTo(safety) > 0 ||
                rated.UpperBound < bestTotal - _options.SimilarRatingTolerance))
            {
                break;
            }

            if (probeCount >= _options.MaximumLayoutProbes)
            {
                _searchWasTruncated = true;
                break;
            }

            probeCount++;
            _layoutProbeCount++;
            CampLayoutProbeResult result = _probe.TryPlan(
                rated.Anchor,
                rated.Pair.PowerStationAnchor,
                rated.Pair.OilExtractorAnchor,
                rated.Pair.RegionId,
                chokepointClearanceTiles,
                keepEntrancesOpen);
            _searchWasTruncated |= result.SearchWasTruncated;
            if (result.Layout is null)
            {
                rejections.Add(new HeadquartersSiteRejection(
                    rated.Anchor,
                    rated.Pair.PowerStationAnchor,
                    rated.Pair.RegionId,
                    result.Failure ?? CampLayoutFailure.NoBuildingPosition,
                    result.FailedBuildingDefinitionId));
                continue;
            }

            HeadquartersSite site = _scoring.CreateSite(rated, result) with
            {
                KeepsEntrancesOpen = keepEntrancesOpen
            };
            candidates.Add(site);
            bestSafety = rated.OilSafety;
            bestTotal = Math.Max(bestTotal, site.Rating.Total);
        }

        HeadquartersSite[] ordered = candidates
            .OrderBy(site => site.OilSafety)
            .ThenByDescending(site => site.Rating.Total)
            .ThenBy(site => site.TravelDistanceInTiles)
            .ThenBy(site => site.HeadquartersAnchor.Y)
            .ThenBy(site => site.HeadquartersAnchor.X)
            .ThenBy(site => site.OilExtractorAnchor.Y)
            .ThenBy(site => site.OilExtractorAnchor.X)
            .ThenBy(site => site.OilPatchId)
            .ThenBy(site => site.PowerStationAnchor.Y)
            .ThenBy(site => site.PowerStationAnchor.X)
            .ToArray();
        HeadquartersSite? selected = null;
        if (ordered.Length > 0)
        {
            HeadquartersSite[] similar = ordered
                .TakeWhile(site => site.OilSafety == ordered[0].OilSafety &&
                    site.Rating.Total >= ordered[0].Rating.Total - _options.SimilarRatingTolerance)
                .ToArray();
            selected = similar[(int)((uint)_randomSeed % (uint)similar.Length)];
        }

        return new HeadquartersSiteSelection(
            selected,
            Array.AsReadOnly(ordered),
            Array.AsReadOnly(rejections.ToArray()),
            usedFallbackLimits,
            _layoutProbeCount,
            _candidates.PairCheckCount,
            _searchWasTruncated);
    }

    /// <summary>Generates and rates candidates while retaining cumulative search diagnostics.</summary>
    private RatedHeadquartersSitePair[] RankSitePairs(int maximumTravelTiles, int maximumTankerTiles, int chokepointClearanceTiles)
    {
        var pairs = _candidates.FindSitePairs(maximumTravelTiles, maximumTankerTiles, chokepointClearanceTiles);
        _searchWasTruncated |= _candidates.SearchWasTruncated;
        return _scoring.Rank(pairs);
    }

}
