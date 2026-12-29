/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Knowledge;
using GameCoreLib.Enums;
using GameCoreLib.Map.Analysis;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Verifies the region graph and its movement masks on small synthetic maps.</summary>
/// <remarks>
/// Every map is 40 × 40 tiles. A band of one terrain across rows 18 to 21 separates an upper
/// and a lower half, each of which forms one region.
/// </remarks>
public sealed class RegionGraphTests
{
    /// <summary>The movement mask of ground vehicles.</summary>
    private const int Ground = 1;

    /// <summary>The movement mask of hovercraft.</summary>
    private const int Hovercraft = 3;

    /// <summary>The movement mask of infantry.</summary>
    private const int Infantry = 5;

    /// <summary>The map size in tiles.</summary>
    private const int Size = 40;

    /// <summary>Connects both sides of a cliff line through its gap with an edge for every class.</summary>
    [Fact]
    public void AGapInACliffLineIsAGroundEdge()
    {
        TerrainAttribute[,] terrain = CreateTerrain();
        for (int column = 0; column < Size; column++)
        {
            if (column is not (19 or 20))
            {
                terrain[column, 20] = TerrainAttribute.CliffSouth;
            }
        }

        RegionGraph graph = Create(terrain);
        (int upper, int lower) = GetHalves(graph);

        RegionEdge edge = Assert.Single(graph.GetEdges(upper));
        Assert.Equal(lower, edge.NeighborRegionId);
        Assert.Equal(RegionGraph.AllMovementMask, edge.MovementMask);
        Assert.Equal(graph.RegionMap.Chokepoints.Single().CenterTile, edge.CrossingTile);
        Assert.Equal(1, graph.GetHopDistances(upper, Ground)[lower]);
    }

    /// <summary>Lets the units of each class cross only the terrain band their movement mask permits.</summary>
    /// <param name="band">The terrain of the band.</param>
    /// <param name="edgeMask">The expected edge mask.</param>
    /// <param name="groundCrosses">Whether ground vehicles can cross.</param>
    /// <param name="hovercraftCross">Whether hovercraft can cross.</param>
    /// <param name="infantryCrosses">Whether infantry can cross.</param>
    [Theory]
    [InlineData(TerrainAttribute.DeepWater, 2, false, true, false)]
    [InlineData(TerrainAttribute.Trees, 4, false, false, true)]
    [InlineData(TerrainAttribute.MediumWater, 6, false, true, true)]
    public void ATerrainBandIsAnEdgeForTheClassesThatCrossIt(
        TerrainAttribute band,
        int edgeMask,
        bool groundCrosses,
        bool hovercraftCross,
        bool infantryCrosses)
    {
        RegionGraph graph = Create(CreateTerrainWithBand(band));
        (int upper, int lower) = GetHalves(graph);

        RegionEdge edge = Assert.Single(graph.GetEdges(upper));
        Assert.Equal(lower, edge.NeighborRegionId);
        Assert.Equal(edgeMask, edge.MovementMask);
        Assert.InRange(edge.CrossingTile.Y, 18, 21);
        Assert.Equal(groundCrosses, graph.GetHopDistances(upper, Ground)[lower] == 1);
        Assert.Equal(hovercraftCross, graph.GetHopDistances(upper, Hovercraft)[lower] == 1);
        Assert.Equal(infantryCrosses, graph.GetHopDistances(upper, Infantry)[lower] == 1);
    }

    /// <summary>Marks every region with the movement bits that reach it from the start region.</summary>
    /// <param name="band">The terrain of the band; open terrain gets a cliff line with a gap instead.</param>
    /// <param name="expectedMask">The expected reach mask of the other half.</param>
    [Theory]
    [InlineData(TerrainAttribute.Open, 7)]
    [InlineData(TerrainAttribute.DeepWater, 2)]
    [InlineData(TerrainAttribute.Trees, 4)]
    [InlineData(TerrainAttribute.MediumWater, 6)]
    [InlineData(TerrainAttribute.Impassable, 0)]
    public void TheReachMaskNamesTheBitsThatGetAcross(TerrainAttribute band, int expectedMask)
    {
        TerrainAttribute[,] terrain = CreateTerrainWithBand(band);
        if (band == TerrainAttribute.Open)
        {
            for (int column = 0; column < Size; column++)
            {
                if (column is not (19 or 20))
                {
                    terrain[column, 20] = TerrainAttribute.CliffSouth;
                }
            }
        }

        RegionGraph graph = Create(terrain);
        (int upper, int lower) = GetHalves(graph);

        int[] masks = graph.GetReachMasks(upper);
        Assert.Equal(RegionGraph.AllMovementMask, masks[upper]);
        Assert.Equal(expectedMask, masks[lower]);
    }

    /// <summary>Leaves both sides of an impassable band unconnected.</summary>
    [Fact]
    public void AnImpassableBandIsNoEdge()
    {
        RegionGraph graph = Create(CreateTerrainWithBand(TerrainAttribute.Impassable));
        (int upper, int lower) = GetHalves(graph);

        Assert.Empty(graph.GetEdges(upper));
        Assert.Equal(-1, graph.GetHopDistances(upper, RegionGraph.AllMovementMask)[lower]);
    }

    /// <summary>Assigns a tile outside every region to the nearest region.</summary>
    [Fact]
    public void ATileOutsideEveryRegionBelongsToTheNearestRegion()
    {
        RegionGraph graph = Create(CreateTerrainWithBand(TerrainAttribute.DeepWater));
        (int upper, int lower) = GetHalves(graph);

        Assert.Equal(0, graph.RegionMap.GetRegionId(10, 18));
        Assert.Equal(upper, graph.GetRegionId(new Point(10, 18)));
        Assert.Equal(lower, graph.GetRegionId(new Point(10, 21)));
        Assert.Equal(lower, graph.GetRegionId(new Point(10, 99)));
    }

    /// <summary>Creates open terrain.</summary>
    /// <returns>The terrain indexed by column and row.</returns>
    private static TerrainAttribute[,] CreateTerrain() => new TerrainAttribute[Size, Size];

    /// <summary>Creates open terrain with one band across rows 18 to 21.</summary>
    /// <param name="band">The terrain of the band.</param>
    /// <returns>The terrain indexed by column and row.</returns>
    private static TerrainAttribute[,] CreateTerrainWithBand(TerrainAttribute band)
    {
        TerrainAttribute[,] terrain = CreateTerrain();
        for (int column = 0; column < Size; column++)
        {
            for (int row = 18; row <= 21; row++)
            {
                terrain[column, row] = band;
            }
        }

        return terrain;
    }

    /// <summary>Builds the region map and the graph of a terrain grid.</summary>
    /// <param name="terrain">The terrain indexed by column and row.</param>
    /// <returns>The graph.</returns>
    private static RegionGraph Create(TerrainAttribute[,] terrain)
    {
        TerrainAttribute GetTerrain(int column, int row) => terrain[column, row];

        return RegionGraph.Create(RegionMap.Create(Size, Size, GetTerrain), GetTerrain);
    }

    /// <summary>Gets the regions of the upper and the lower half and checks that there are no others.</summary>
    /// <param name="graph">The graph of a map with two halves.</param>
    /// <returns>The region of each half.</returns>
    private static (int Upper, int Lower) GetHalves(RegionGraph graph)
    {
        Assert.Equal(2, graph.RegionCount);
        int upper = graph.RegionMap.GetRegionId(20, 5);
        int lower = graph.RegionMap.GetRegionId(20, 35);
        Assert.NotEqual(0, upper);
        Assert.NotEqual(0, lower);
        Assert.NotEqual(upper, lower);
        return (upper, lower);
    }
}
