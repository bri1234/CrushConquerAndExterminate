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

using Microsoft.Xna.Framework;

namespace GameAi.BuildingPlacement.Headquarters;

/// <summary>Describes one retained oil-supply variant for a headquarters anchor.</summary>
/// <param name="OilPatchId">The oil-source identifier.</param>
/// <param name="OilExtractorAnchor">The extractor anchor.</param>
/// <param name="PowerStationAnchor">The power-station anchor.</param>
/// <param name="RegionId">The region of headquarters and power station.</param>
/// <param name="TravelCost">The route cost of the mobile headquarters.</param>
/// <param name="TankerCost">The tanker route cost.</param>
internal readonly record struct HeadquartersSitePair(
    Guid OilPatchId,
    Point OilExtractorAnchor,
    Point PowerStationAnchor,
    int RegionId,
    int TravelCost,
    int TankerCost);
