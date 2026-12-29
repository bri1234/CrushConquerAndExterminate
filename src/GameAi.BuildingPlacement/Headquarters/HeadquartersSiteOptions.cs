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

namespace GameAi.BuildingPlacement.Headquarters;

/// <summary>Controls where the headquarters of the first camp may stand and how sites are rated.</summary>
/// <param name="MaximumTravelDistanceInTiles">
/// The longest route of the mobile headquarters; the travel rating falls linearly to zero there.
/// </param>
/// <param name="FallbackTravelDistanceInTiles">The route limit used when no regular site exists.</param>
/// <param name="MaximumTankerDistanceInTiles">
/// The longest tanker route between extractor and power station; the tanker rating falls to zero there.
/// </param>
/// <param name="FallbackTankerDistanceInTiles">The tanker route limit used when no regular site exists.</param>
/// <param name="FullTankerScoreDistanceInTiles">The tanker route that still earns the full rating.</param>
/// <param name="FullDefenseScore">The region defense score that earns the full defense rating.</param>
/// <param name="MinimumRegionTileCount">Smaller regions are not considered for a camp.</param>
/// <param name="ChokepointClearanceInTiles">
/// The tiles kept free around the chokepoints, where the camp is defended. The occupied cells of the
/// headquarters, the power station, and the core buildings must lie farther than this from every
/// chokepoint tile; zero keeps only the chokepoint tiles themselves free.
/// </param>
/// <param name="FallbackChokepointClearanceInTiles">The chokepoint clearance used when no regular site exists.</param>
/// <param name="BuildingSpacingInTiles">
/// The free tiles kept between the occupied cells of planned buildings.
/// </param>
/// <param name="LayoutAlternativesPerBuilding">The positions tried per building in the trial layout.</param>
/// <param name="PowerStationAlternativesPerOilPatch">
/// The power-station positions retained per headquarters anchor and oil source, shortest tanker route first.
/// </param>
/// <param name="MaximumLayoutProbes">The trial layouts computed per selection pass.</param>
/// <param name="MaximumConnectivityChecksPerProbe">
/// The traffic checks one trial layout may run before its search is reported as truncated.
/// </param>
/// <param name="ConnectivityRadiusInTiles">How far the traffic check follows vehicles from the headquarters.</param>
/// <param name="ExitDistanceInTiles">The distance from the headquarters that counts as having left the camp.</param>
/// <param name="AccessReachInTiles">
/// How close the traffic network must come to a tanker stop. Factory aprons must be reached exactly.
/// </param>
/// <param name="ReserveRadiusInTiles">The radius around the headquarters counted as expansion room.</param>
/// <param name="FullReserveTileCount">The free buildable tiles that earn the full reserve rating.</param>
/// <param name="SimilarRatingTolerance">Sites this close to the best rating are chosen by the random seed.</param>
/// <param name="DefenseWeight">The weight of the region defense rating.</param>
/// <param name="TravelWeight">The weight of the travel rating.</param>
/// <param name="TankerWeight">The weight of the tanker route rating.</param>
/// <param name="ReserveWeight">The weight of the expansion room rating.</param>
public sealed record HeadquartersSiteOptions(
    int MaximumTravelDistanceInTiles = 25,
    int FallbackTravelDistanceInTiles = 40,
    int MaximumTankerDistanceInTiles = 12,
    int FallbackTankerDistanceInTiles = 20,
    int FullTankerScoreDistanceInTiles = 3,
    double FullDefenseScore = 0.6,
    int MinimumRegionTileCount = 150,
    int ChokepointClearanceInTiles = 2,
    int FallbackChokepointClearanceInTiles = 0,
    int BuildingSpacingInTiles = 1,
    int LayoutAlternativesPerBuilding = 3,
    int PowerStationAlternativesPerOilPatch = 2,
    int MaximumLayoutProbes = 50,
    int MaximumConnectivityChecksPerProbe = 27,
    int ConnectivityRadiusInTiles = 24,
    int ExitDistanceInTiles = 16,
    int AccessReachInTiles = 2,
    int ReserveRadiusInTiles = 12,
    int FullReserveTileCount = 150,
    double SimilarRatingTolerance = 0.03,
    double DefenseWeight = 0.35,
    double TravelWeight = 0.25,
    double TankerWeight = 0.30,
    double ReserveWeight = 0.10)
{
    /// <summary>Gets the options used when no explicit options are supplied.</summary>
    public static HeadquartersSiteOptions Default { get; } = new();

    /// <summary>Throws when the options cannot produce meaningful ratings.</summary>
    public void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaximumTravelDistanceInTiles);
        ArgumentOutOfRangeException.ThrowIfLessThan(FallbackTravelDistanceInTiles, MaximumTravelDistanceInTiles);
        ArgumentOutOfRangeException.ThrowIfNegative(FullTankerScoreDistanceInTiles);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(MaximumTankerDistanceInTiles, FullTankerScoreDistanceInTiles);
        ArgumentOutOfRangeException.ThrowIfLessThan(FallbackTankerDistanceInTiles, MaximumTankerDistanceInTiles);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(FullDefenseScore);
        ArgumentOutOfRangeException.ThrowIfNegative(MinimumRegionTileCount);
        ArgumentOutOfRangeException.ThrowIfNegative(FallbackChokepointClearanceInTiles);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(FallbackChokepointClearanceInTiles, ChokepointClearanceInTiles);
        ArgumentOutOfRangeException.ThrowIfNegative(BuildingSpacingInTiles);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(LayoutAlternativesPerBuilding);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(PowerStationAlternativesPerOilPatch);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaximumLayoutProbes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaximumConnectivityChecksPerProbe);
        ArgumentOutOfRangeException.ThrowIfLessThan(ConnectivityRadiusInTiles, ExitDistanceInTiles);
        ArgumentOutOfRangeException.ThrowIfNegative(AccessReachInTiles);
        ArgumentOutOfRangeException.ThrowIfNegative(ReserveRadiusInTiles);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(FullReserveTileCount);
        ArgumentOutOfRangeException.ThrowIfNegative(SimilarRatingTolerance);
        ArgumentOutOfRangeException.ThrowIfNegative(DefenseWeight);
        ArgumentOutOfRangeException.ThrowIfNegative(TravelWeight);
        ArgumentOutOfRangeException.ThrowIfNegative(TankerWeight);
        ArgumentOutOfRangeException.ThrowIfNegative(ReserveWeight);
        if (DefenseWeight + TravelWeight + TankerWeight + ReserveWeight <= 0)
        {
            throw new ArgumentException("At least one rating weight must be positive.");
        }
    }
}
