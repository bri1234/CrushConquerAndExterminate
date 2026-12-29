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
using Microsoft.Xna.Framework;

namespace GameAi.BuildingPlacement.Headquarters;

/// <summary>Describes one feasible headquarters site together with the oil supply it was rated for.</summary>
/// <param name="HeadquartersAnchor">The anchor tile of the deployed headquarters.</param>
/// <param name="OilPatchId">The oil source supplying the first power station.</param>
/// <param name="OilExtractorAnchor">The anchor tile of the extractor on that oil source.</param>
/// <param name="PowerStationAnchor">
/// The anchor tile of the first power station, directly inside the headquarters' construction range.
/// </param>
/// <param name="RegionId">The terrain region containing headquarters and power station.</param>
/// <param name="TravelDistanceInTiles">The route length of the mobile headquarters.</param>
/// <param name="TankerDistanceInTiles">The tanker route between extractor and power station.</param>
/// <param name="Rating">The partial ratings and their weighted total.</param>
/// <param name="Layout">
/// The trial layout proving that the core buildings fit; it is no building plan.
/// </param>
public sealed record HeadquartersSite(
    Point HeadquartersAnchor,
    Guid OilPatchId,
    Point OilExtractorAnchor,
    Point PowerStationAnchor,
    int RegionId,
    double TravelDistanceInTiles,
    double TankerDistanceInTiles,
    HeadquartersSiteRating Rating,
    IReadOnlyList<CampLayoutBuilding> Layout)
{
    /// <summary>Gets the source safety that takes precedence over the economic site rating.</summary>
    public OilPatchSafety OilSafety
    {
        get; init;
    }

    /// <summary>Gets whether the selection preserves every reachable camp entrance or uses the final fallback.</summary>
    public bool KeepsEntrancesOpen { get; init; } = true;
}
