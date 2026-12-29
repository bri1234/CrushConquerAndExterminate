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

using System.Globalization;
using GameAi.TerrainAnalysis;
using GameCoreLib.Ai.Support;
using GameCoreLib.Entity;
using GameCoreLib.Map.Analysis;
using GameCoreLib.Map;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;

namespace GameApp.GameScreen;

/// <summary>Adapts the terrain region analysis to the placement debug overlay.</summary>
internal static class RegionMapDebugRunner
{
    /// <summary>Calculates and publishes one presentation-ready region map with region ratings.</summary>
    /// <param name="level">The level whose terrain is analyzed.</param>
    /// <param name="startPosition">The selected start position.</param>
    /// <param name="faction">The selected faction.</param>
    /// <param name="trace">Receives the completed region-map step.</param>
    /// <param name="cancellationToken">Requests cooperative cancellation.</param>
    internal static void Run(
        GameLevel level,
        StartPosition startPosition,
        GameSpriteFaction faction,
        Action<PlacementPlannerDebugStep> trace,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(trace);
        _ = startPosition;
        _ = faction;
        RegionMap regionMap = RegionMap.Create(level.Map);
        var rectangles = new List<PlacementPlannerDebugRectangle>(
            CreateRegionRectangles(regionMap, cancellationToken));
        rectangles.AddRange(regionMap.Chokepoints
            .SelectMany(chokepoint => chokepoint.Tiles)
            .Select(tile => new PlacementPlannerDebugRectangle(
                PlacementPlannerDebugStyle.Exit,
                new Rectangle(tile.X, tile.Y, 1, 1))));
        PlacementPlannerDebugPath[] connections = regionMap.Chokepoints
            .Select(chokepoint => new PlacementPlannerDebugPath(
                PlacementPlannerDebugStyle.Route,
                [
                    regionMap.Regions[chokepoint.FirstRegionId - 1].CenterTile,
                    chokepoint.CenterTile,
                    regionMap.Regions[chokepoint.SecondRegionId - 1].CenterTile,
                ]))
            .ToArray();
        PlacementPlannerDebugMarker[] oilMarkers = level.Map.Entities
            .OfType<OilPatch>()
            .Select(oilPatch => new PlacementPlannerDebugMarker(
                PlacementPlannerDebugStyle.Resource,
                AiGeometry.GetTile(oilPatch.Position),
                Radius: 4))
            .ToArray();
        PlacementPlannerDebugLabel[] ratingLabels = TerrainRegionEvaluator.Evaluate(regionMap)
            .Select(evaluation => new PlacementPlannerDebugLabel(
                regionMap.Regions[evaluation.RegionId - 1].CenterTile,
                FormatEvaluation(evaluation)))
            .ToArray();
        trace(new PlacementPlannerDebugStep(
            PlacementPlannerDebugLayer.Regions,
            "Region map",
            $"Regions: {regionMap.Regions.Count} | Chokepoints: {regionMap.Chokepoints.Count}",
            rectangles,
            connections,
            oilMarkers,
            ratingLabels));
    }

    /// <summary>Formats one region rating as a two-line overlay label.</summary>
    /// <param name="evaluation">The region rating.</param>
    /// <returns>The label text.</returns>
    private static string FormatEvaluation(TerrainRegionEvaluation evaluation) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"REGION {evaluation.RegionId}  DEFENSE {evaluation.DefenseScore:0.00}\n" +
            $"CLIFF {evaluation.CliffScore:0.00}  ENTRANCE {evaluation.EntranceScore:0.00}");

    /// <summary>Combines adjacent row tiles of one region into colored overlay rectangles.</summary>
    /// <param name="regionMap">The calculated region map.</param>
    /// <param name="cancellationToken">Requests cooperative cancellation.</param>
    /// <returns>The presentation rectangles.</returns>
    private static IReadOnlyList<PlacementPlannerDebugRectangle> CreateRegionRectangles(
        RegionMap regionMap,
        CancellationToken cancellationToken)
    {
        int[] paletteIndices = AssignPaletteIndices(regionMap);
        var rectangles = new List<PlacementPlannerDebugRectangle>();
        for (int row = 0; row < regionMap.HeightInTiles; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int column = 0;
            while (column < regionMap.WidthInTiles)
            {
                int regionId = regionMap.GetRegionId(column, row);
                if (regionId == 0)
                {
                    column++;
                    continue;
                }

                int startColumn = column++;
                while (column < regionMap.WidthInTiles &&
                    regionMap.GetRegionId(column, row) == regionId)
                {
                    column++;
                }

                rectangles.Add(new PlacementPlannerDebugRectangle(
                    PlacementPlannerDebugStyle.Region,
                    new Rectangle(startColumn, row, column - startColumn, 1),
                    Layer: 0,
                    DrawBorder: false,
                    PaletteIndex: paletteIndices[regionId]));
            }
        }

        return rectangles.AsReadOnly();
    }

    /// <summary>Colors regions greedily so that regions sharing a chokepoint differ.</summary>
    /// <param name="regionMap">The calculated region map.</param>
    /// <returns>The palette index indexed by region identifier.</returns>
    private static int[] AssignPaletteIndices(RegionMap regionMap)
    {
        var paletteIndices = new int[regionMap.Regions.Count + 1];
        foreach (TerrainRegion region in regionMap.Regions)
        {
            HashSet<int> usedIndices = regionMap.GetChokepoints(region.Id)
                .Select(chokepoint => chokepoint.GetOtherRegionId(region.Id))
                .Where(neighborId => neighborId < region.Id)
                .Select(neighborId => paletteIndices[neighborId])
                .ToHashSet();
            int paletteIndex = 0;
            while (usedIndices.Contains(paletteIndex))
            {
                paletteIndex++;
            }

            paletteIndices[region.Id] = paletteIndex;
        }

        return paletteIndices;
    }
}
