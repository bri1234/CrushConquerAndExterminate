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

using GameCoreLib.Enums;
using Microsoft.Xna.Framework;

namespace GameCoreLib.Map.Analysis;

/// <summary>Measures the perimeter of every region and classifies the cliffs along it.</summary>
internal static class RegionBoundaryCounter
{
    /// <summary>The descending direction of every cliff attribute in enum order.</summary>
    private static readonly Point[] CliffDownhillOffsets =
    [
        new(0, 1),
        new(0, -1),
        new(-1, 0),
        new(1, 0),
        new(-1, -1),
        new(1, -1),
        new(-1, 1),
        new(1, 1),
    ];

    private static readonly Point[] CardinalOffsets =
    [
        new(0, -1),
        new(-1, 0),
        new(1, 0),
        new(0, 1),
    ];

    /// <summary>Counts the perimeter and cliff sides of all regions.</summary>
    /// <param name="widthInTiles">The map width in tiles.</param>
    /// <param name="heightInTiles">The map height in tiles.</param>
    /// <param name="terrain">The row-major terrain of every tile.</param>
    /// <param name="regionIds">The row-major region identifier of every tile.</param>
    /// <param name="regionCount">The number of regions.</param>
    /// <returns>The measurements indexed by region identifier; index zero stays empty.</returns>
    internal static RegionBoundary[] Count(
        int widthInTiles,
        int heightInTiles,
        TerrainAttribute[] terrain,
        int[] regionIds,
        int regionCount)
    {
        var perimeterLengths = new int[regionCount + 1];
        var downhillCliffLengths = new int[regionCount + 1];
        var uphillCliffLengths = new int[regionCount + 1];
        for (int row = 0; row < heightInTiles; row++)
        {
            for (int column = 0; column < widthInTiles; column++)
            {
                int regionId = regionIds[row * widthInTiles + column];
                if (regionId == 0)
                {
                    continue;
                }

                foreach (Point step in CardinalOffsets)
                {
                    int neighborColumn = column + step.X;
                    int neighborRow = row + step.Y;
                    if ((uint)neighborColumn >= (uint)widthInTiles ||
                        (uint)neighborRow >= (uint)heightInTiles)
                    {
                        continue;
                    }

                    int neighbor = neighborRow * widthInTiles + neighborColumn;
                    if (regionIds[neighbor] == regionId)
                    {
                        continue;
                    }

                    int slope = GetSlope(terrain[neighbor], step);
                    int farRegionId = slope == 0
                        ? 0
                        : GetRegionBeyondCliff(
                            widthInTiles,
                            heightInTiles,
                            terrain,
                            regionIds,
                            neighborColumn,
                            neighborRow,
                            step);
                    if (slope != 0 && farRegionId == regionId)
                    {
                        // The region continues behind the cliff, so the cliff is no border.
                        continue;
                    }

                    perimeterLengths[regionId]++;
                    if (slope > 0)
                    {
                        downhillCliffLengths[regionId]++;
                    }
                    else if (slope < 0 && farRegionId != 0)
                    {
                        uphillCliffLengths[regionId]++;
                    }
                }
            }
        }

        return Enumerable.Range(0, regionCount + 1)
            .Select(regionId => new RegionBoundary(
                perimeterLengths[regionId],
                downhillCliffLengths[regionId],
                uphillCliffLengths[regionId]))
            .ToArray();
    }

    /// <summary>Gets whether a step onto one tile descends or ascends a cliff.</summary>
    /// <param name="terrain">The terrain of the entered tile.</param>
    /// <param name="step">The cardinal step onto the tile.</param>
    /// <returns>
    /// A positive value when the step descends, a negative value when it ascends, and zero when
    /// the tile is no cliff or the cliff runs along the step.
    /// </returns>
    private static int GetSlope(TerrainAttribute terrain, Point step)
    {
        if (!IsCliff(terrain))
        {
            return 0;
        }

        Point downhill = CliffDownhillOffsets[terrain - TerrainAttribute.CliffSouth];
        return step.X * downhill.X + step.Y * downhill.Y;
    }

    /// <summary>Crosses a cliff band in one direction and gets the region behind it.</summary>
    /// <param name="widthInTiles">The map width in tiles.</param>
    /// <param name="heightInTiles">The map height in tiles.</param>
    /// <param name="terrain">The row-major terrain of every tile.</param>
    /// <param name="regionIds">The row-major region identifier of every tile.</param>
    /// <param name="column">The column of the first cliff tile.</param>
    /// <param name="row">The row of the first cliff tile.</param>
    /// <param name="step">The crossing direction.</param>
    /// <returns>The region behind the band, or zero behind an obstacle or the map edge.</returns>
    private static int GetRegionBeyondCliff(
        int widthInTiles,
        int heightInTiles,
        TerrainAttribute[] terrain,
        int[] regionIds,
        int column,
        int row,
        Point step)
    {
        while ((uint)column < (uint)widthInTiles && (uint)row < (uint)heightInTiles)
        {
            int tile = row * widthInTiles + column;
            if (!IsCliff(terrain[tile]))
            {
                return regionIds[tile];
            }

            column += step.X;
            row += step.Y;
        }

        return 0;
    }

    /// <summary>Gets whether terrain is a directional cliff edge.</summary>
    /// <param name="terrain">The terrain to classify.</param>
    /// <returns>Whether the terrain is a cliff.</returns>
    private static bool IsCliff(TerrainAttribute terrain) =>
        terrain is >= TerrainAttribute.CliffSouth and <= TerrainAttribute.CliffSouthEast;
}

/// <summary>Contains the perimeter measurements of one region.</summary>
/// <param name="PerimeterLength">The border sides without the map edge and interior cliffs.</param>
/// <param name="DownhillCliffLength">The border sides facing a descending cliff.</param>
/// <param name="UphillCliffLength">The border sides facing a cliff that rises to another region.</param>
internal readonly record struct RegionBoundary(
    int PerimeterLength,
    int DownhillCliffLength,
    int UphillCliffLength);
