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

using GameCoreLib.Map.Analysis;

namespace GameAi.TerrainAnalysis;

/// <summary>Rates terrain regions by the cliffs around them and the width of their entrances.</summary>
/// <remarks>
/// Descending cliffs let defenders fire down at attackers who cannot fire back up, while cliffs
/// rising to another region give enemies that advantage. Few narrow chokepoints concentrate the
/// attackers where the defense can be built.
/// </remarks>
public static class TerrainRegionEvaluator
{
    /// <summary>Rates every region of one region map.</summary>
    /// <param name="regionMap">The analyzed terrain.</param>
    /// <param name="options">The rating rules, or null for the defaults.</param>
    /// <returns>The evaluations in region identifier order.</returns>
    public static IReadOnlyList<TerrainRegionEvaluation> Evaluate(
        RegionMap regionMap,
        TerrainRegionEvaluationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(regionMap);
        options ??= TerrainRegionEvaluationOptions.Default;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.FullCliffShare);
        ArgumentOutOfRangeException.ThrowIfNegative(options.ExtraEntranceWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.ReferenceEntranceWidth);
        return Array.AsReadOnly(regionMap.Regions
            .Select(region => Evaluate(regionMap, region, options))
            .ToArray());
    }

    /// <summary>Rates one region.</summary>
    /// <param name="regionMap">The analyzed terrain.</param>
    /// <param name="region">The region to rate.</param>
    /// <param name="options">The validated rating rules.</param>
    /// <returns>The evaluation of the region.</returns>
    private static TerrainRegionEvaluation Evaluate(
        RegionMap regionMap,
        TerrainRegion region,
        TerrainRegionEvaluationOptions options)
    {
        double cliffShare = region.PerimeterLength == 0
            ? 0
            : (region.DownhillCliffLength - region.UphillCliffLength) /
                (double)region.PerimeterLength;
        double cliffScore = Math.Clamp(cliffShare / options.FullCliffShare, -1, 1);

        IReadOnlyList<Chokepoint> chokepoints = regionMap.GetChokepoints(region.Id);
        int openWidth = chokepoints.Sum(chokepoint => chokepoint.Width) +
            options.ExtraEntranceWidth * Math.Max(0, chokepoints.Count - 1);
        double entranceScore = 1 / (1 + openWidth / options.ReferenceEntranceWidth);

        return new TerrainRegionEvaluation(
            region.Id,
            cliffScore,
            entranceScore,
            options.CliffWeight * cliffScore + options.EntranceWeight * entranceScore);
    }
}
