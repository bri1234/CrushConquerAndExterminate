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

namespace GameAi.TerrainAnalysis;

/// <summary>Rates how well one terrain region can be defended as a base location.</summary>
/// <param name="RegionId">The positive region identifier.</param>
/// <param name="CliffScore">
/// The cliff rating from -1 to 1; positive when cliffs descend away from the region and negative
/// when cliffs rise to another region.
/// </param>
/// <param name="EntranceScore">
/// The entrance rating from 0 to 1; higher for fewer and narrower chokepoints.
/// </param>
/// <param name="DefenseScore">The weighted sum of the cliff and entrance ratings.</param>
public readonly record struct TerrainRegionEvaluation(
    int RegionId,
    double CliffScore,
    double EntranceScore,
    double DefenseScore);
