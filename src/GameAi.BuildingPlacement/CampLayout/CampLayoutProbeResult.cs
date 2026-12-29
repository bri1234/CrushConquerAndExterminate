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

namespace GameAi.BuildingPlacement.CampLayout;

/// <summary>Contains the outcome of one trial layout.</summary>
/// <param name="Layout">
/// Every planned building, headquarters, power station, and extractor first; null on failure.
/// </param>
/// <param name="ReserveScore">The rating of the free building room around the headquarters.</param>
/// <param name="Failure">The reason of the deepest failed attempt; null on success.</param>
/// <param name="FailedBuildingDefinitionId">The building concerned by the failure, if any.</param>
/// <param name="SearchWasTruncated">Whether a position or traffic-check limit omitted layout alternatives.</param>
internal readonly record struct CampLayoutProbeResult(
    IReadOnlyList<CampLayoutBuilding>? Layout,
    double ReserveScore,
    CampLayoutFailure? Failure,
    int? FailedBuildingDefinitionId,
    bool SearchWasTruncated);
