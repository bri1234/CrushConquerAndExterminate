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

/// <summary>Controls how terrain regions are rated for defense.</summary>
/// <param name="FullCliffShare">
/// The share of the perimeter, as descending minus rising cliff sides, that earns the full cliff
/// rating.
/// </param>
/// <param name="ExtraEntranceWidth">
/// The width in tiles added for every chokepoint beyond the first, because separate entrances
/// split the defenders.
/// </param>
/// <param name="ReferenceEntranceWidth">The total entrance width in tiles that halves the entrance rating.</param>
/// <param name="CliffWeight">The weight of the cliff rating in the defense rating.</param>
/// <param name="EntranceWeight">The weight of the entrance rating in the defense rating.</param>
public sealed record TerrainRegionEvaluationOptions(
    double FullCliffShare = 0.5,
    int ExtraEntranceWidth = 3,
    double ReferenceEntranceWidth = 10,
    double CliffWeight = 0.5,
    double EntranceWeight = 0.5)
{
    /// <summary>Gets the options used when no explicit options are supplied.</summary>
    public static TerrainRegionEvaluationOptions Default { get; } = new();
}
