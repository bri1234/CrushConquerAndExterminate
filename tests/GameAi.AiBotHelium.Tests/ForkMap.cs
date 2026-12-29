/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Knowledge;
using GameCoreLib.Enums;
using GameCoreLib.Map.Analysis;
using Xunit;

namespace GameAi.AiBotHelium.Tests;

/// <summary>The regions of the five open cells of the fork map.</summary>
/// <param name="A">The top middle cell.</param>
/// <param name="B">The top left cell.</param>
/// <param name="C">The top right cell.</param>
/// <param name="D">The bottom left cell.</param>
/// <param name="E">The bottom right cell.</param>
internal sealed record Fork(int A, int B, int C, int D, int E)
{
    /// <summary>Gets the region of a cell by its letter.</summary>
    /// <param name="cell">The letter of the cell.</param>
    /// <returns>The region.</returns>
    public int Get(char cell) => cell switch
    {
        'A' => A,
        'B' => B,
        'C' => C,
        'D' => D,
        _ => E,
    };
}

/// <summary>Builds small synthetic maps and their region graphs.</summary>
/// <remarks>
/// The fork map is 92 × 50 tiles of six cells of 30 × 24 tiles behind impassable walls. The top
/// row holds B, A and C, the bottom row D below B and E below C; the cell below A is solid. Gaps
/// join A with B and C, B with D and C with E, so both D and E lie two cells from A.
/// </remarks>
internal static class ForkMap
{
    /// <summary>The width of the fork map in tiles.</summary>
    internal const int Width = 92;

    /// <summary>The height of the fork map in tiles.</summary>
    internal const int Height = 50;

    /// <summary>Builds the fork map and finds its cells.</summary>
    /// <returns>The graph and the region of each cell.</returns>
    internal static (RegionGraph Graph, Fork Fork) Create()
    {
        TerrainAttribute[,] terrain = new TerrainAttribute[Width, Height];
        for (int column = 0; column < Width; column++)
        {
            for (int row = 0; row < Height; row++)
            {
                bool isWall = column is 30 or 31 or 62 or 63 || row is 24 or 25 || row >= 26 && column is >= 30 and <= 63;
                bool isGap = column is 30 or 31 or 62 or 63 && row is 11 or 12 ||
                    row is 24 or 25 && column is 14 or 15 or 78 or 79;
                terrain[column, row] = isWall && !isGap ? TerrainAttribute.Impassable : TerrainAttribute.Open;
            }
        }

        RegionGraph graph = CreateGraph(terrain);
        var fork = new Fork(
            graph.RegionMap.GetRegionId(46, 12),
            graph.RegionMap.GetRegionId(15, 12),
            graph.RegionMap.GetRegionId(77, 12),
            graph.RegionMap.GetRegionId(15, 37),
            graph.RegionMap.GetRegionId(77, 37));
        Assert.Equal(5, new[] { fork.A, fork.B, fork.C, fork.D, fork.E }.Where(regionId => regionId != 0).Distinct().Count());
        return (graph, fork);
    }

    /// <summary>Builds the region map and the graph of a terrain grid.</summary>
    /// <param name="terrain">The terrain indexed by column and row.</param>
    /// <returns>The graph.</returns>
    internal static RegionGraph CreateGraph(TerrainAttribute[,] terrain)
    {
        TerrainAttribute GetTerrain(int column, int row) => terrain[column, row];

        return RegionGraph.Create(RegionMap.Create(terrain.GetLength(0), terrain.GetLength(1), GetTerrain), GetTerrain);
    }
}
