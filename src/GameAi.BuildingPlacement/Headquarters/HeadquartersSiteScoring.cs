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
using GameAi.BuildingPlacement.Oil;
using GameAi.TerrainAnalysis;
using Microsoft.Xna.Framework;

namespace GameAi.BuildingPlacement.Headquarters;

/// <summary>Scores feasible supply variants and completed layouts without advancing the search.</summary>
internal sealed class HeadquartersSiteScoring
{
    private const int CostPerTile = 10;
    private readonly IReadOnlyList<TerrainRegionEvaluation> _evaluations;
    private readonly HeadquartersSiteOptions _options;
    private readonly OilPatchSafetyEvaluator _oilSafety;

    /// <summary>Creates scoring with the decision's terrain ratings and oil-source safety assessment.</summary>
    internal HeadquartersSiteScoring(IReadOnlyList<TerrainRegionEvaluation> evaluations,
        HeadquartersSiteOptions options, OilPatchSafetyEvaluator oilSafety)
    {
        _evaluations = evaluations;
        _options = options;
        _oilSafety = oilSafety;
    }

    /// <summary>Orders retained candidates by source safety, rating upper bound, and stable tie breakers.</summary>
    internal RatedHeadquartersSitePair[] Rank(IReadOnlyDictionary<(Point Anchor, Guid OilPatchId), List<HeadquartersSitePair>> pairs) =>
        pairs
            .SelectMany(entry => entry.Value.Select(pair => Rate(entry.Key.Anchor, pair)))
            .OrderBy(rated => rated.OilSafety)
            .ThenByDescending(rated => rated.UpperBound)
            .ThenBy(rated => rated.Pair.TravelCost)
            .ThenBy(rated => rated.Anchor.Y)
            .ThenBy(rated => rated.Anchor.X)
            .ThenBy(rated => rated.Pair.OilExtractorAnchor.Y)
            .ThenBy(rated => rated.Pair.OilExtractorAnchor.X)
            .ThenBy(rated => rated.Pair.OilPatchId)
            .ThenBy(rated => rated.Pair.TankerCost)
            .ThenBy(rated => rated.Pair.PowerStationAnchor.Y)
            .ThenBy(rated => rated.Pair.PowerStationAnchor.X)
            // Selection cannot inspect beyond its probe limit plus the item proving truncation.
            .Take(_options.MaximumLayoutProbes == int.MaxValue ? int.MaxValue : _options.MaximumLayoutProbes + 1)
            .ToArray();

    /// <summary>Rates a pair without its expansion room, which is assumed to be perfect.</summary>
    /// <param name="anchor">The headquarters anchor.</param>
    /// <param name="pair">The oil supply of the anchor.</param>
    /// <returns>The partial ratings and the resulting upper bound of the total.</returns>
    private RatedHeadquartersSitePair Rate(Point anchor, HeadquartersSitePair pair)
    {
        double defense = Math.Clamp(
            _evaluations[pair.RegionId - 1].DefenseScore / _options.FullDefenseScore,
            0,
            1);
        double travel = Math.Clamp(
            1 - pair.TravelCost / (double)(CostPerTile * _options.MaximumTravelDistanceInTiles),
            0,
            1);
        double tanker = Math.Clamp(
            (_options.MaximumTankerDistanceInTiles - pair.TankerCost / (double)CostPerTile) /
                (_options.MaximumTankerDistanceInTiles - _options.FullTankerScoreDistanceInTiles),
            0,
            1);
        return new RatedHeadquartersSitePair(anchor, pair, defense, travel, tanker, Combine(defense, travel, tanker, reserve: 1),
            _oilSafety.Evaluate(pair.OilExtractorAnchor, anchor, pair.RegionId));
    }

    /// <summary>Completes a site from a rated pair and its successful trial layout.</summary>
    /// <param name="rated">The rated pair.</param>
    /// <param name="layout">The trial layout.</param>
    /// <returns>The feasible site.</returns>
    internal HeadquartersSite CreateSite(RatedHeadquartersSitePair rated, CampLayoutProbeResult layout) => new(
        rated.Anchor,
        rated.Pair.OilPatchId,
        rated.Pair.OilExtractorAnchor,
        rated.Pair.PowerStationAnchor,
        rated.Pair.RegionId,
        rated.Pair.TravelCost / (double)CostPerTile,
        rated.Pair.TankerCost / (double)CostPerTile,
        new HeadquartersSiteRating(
            rated.DefenseScore,
            rated.TravelScore,
            rated.TankerScore,
            layout.ReserveScore,
            Combine(rated.DefenseScore, rated.TravelScore, rated.TankerScore, layout.ReserveScore)),
        layout.Layout!)
    {
        OilSafety = rated.OilSafety
    };

    /// <summary>Calculates the weighted mean of the partial ratings.</summary>
    /// <param name="defense">The defense rating.</param>
    /// <param name="travel">The travel rating.</param>
    /// <param name="tanker">The tanker route rating.</param>
    /// <param name="reserve">The expansion room rating.</param>
    /// <returns>The total rating from zero to one.</returns>
    private double Combine(double defense, double travel, double tanker, double reserve)
    {
        double weightSum = _options.DefenseWeight + _options.TravelWeight + _options.TankerWeight +
            _options.ReserveWeight;
        return Math.Clamp(
            (_options.DefenseWeight * defense +
                _options.TravelWeight * travel +
                _options.TankerWeight * tanker +
                _options.ReserveWeight * reserve) / weightSum,
            0,
            1);
    }

}
