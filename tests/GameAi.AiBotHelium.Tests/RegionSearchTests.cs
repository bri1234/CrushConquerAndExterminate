/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Knowledge;
using GameAi.AiBotHelium.Military;
using GameCoreLib.Enums;
using Xunit;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Verifies region searches and anti-air coverage on synthetic maps.</summary>
/// <remarks>The tests use the fork map of <see cref="ForkMap"/>.</remarks>
public sealed class RegionSearchTests
{
    /// <summary>The movement mask of ground vehicles.</summary>
    private const int Ground = 1;

    /// <summary>The movement mask of hovercraft.</summary>
    private const int Hovercraft = 3;

    /// <summary>Finds the start region itself when it qualifies, with the full mask.</summary>
    [Fact]
    public void TheStartRegionQualifiesFirst()
    {
        (RegionGraph graph, Fork fork) = ForkMap.Create();
        var search = new RegionSearch(graph, _ => 0, new Random(1));

        Assert.Equal(new RegionSearchResult(fork.A, RegionGraph.AllMovementMask), search.Find(fork.A, Ground, _ => true));
    }

    /// <summary>Explores first the side whose neighbourhood holds more enemy damage.</summary>
    /// <param name="dangerousSide">The cell that holds the enemies: B or C.</param>
    /// <param name="expectedTarget">The cell found behind it: D or E.</param>
    [Theory]
    [InlineData('B', 'D')]
    [InlineData('C', 'E')]
    public void TheMoreDangerousSideIsSearchedFirst(char dangerousSide, char expectedTarget)
    {
        (RegionGraph graph, Fork fork) = ForkMap.Create();
        int dangerous = fork.Get(dangerousSide);
        var search = new RegionSearch(graph, regionId => regionId == dangerous ? 100 : 0, new Random(1));

        RegionSearchResult? result = search.Find(fork.A, Ground, regionId => regionId == fork.D || regionId == fork.E);

        Assert.Equal(fork.Get(expectedTarget), result?.RegionId);
        Assert.Equal(RegionGraph.AllMovementMask, result?.PathMask);
    }

    /// <summary>Crosses water only with units that can, and reports the water bit as the mask of the way.</summary>
    [Fact]
    public void TheWayOverWaterNeedsHovercraft()
    {
        TerrainAttribute[,] terrain = new TerrainAttribute[40, 40];
        for (int column = 0; column < 40; column++)
        {
            for (int row = 18; row <= 21; row++)
            {
                terrain[column, row] = TerrainAttribute.DeepWater;
            }
        }

        RegionGraph graph = ForkMap.CreateGraph(terrain);
        int upper = graph.RegionMap.GetRegionId(20, 5);
        int lower = graph.RegionMap.GetRegionId(20, 35);
        var search = new RegionSearch(graph, _ => 0, new Random(1));

        Assert.Null(search.Find(upper, Ground, regionId => regionId == lower));
        Assert.Equal(new RegionSearchResult(lower, RegionGraph.WaterEdgeMask), search.Find(upper, Hovercraft, regionId => regionId == lower));
    }

    /// <summary>Returns nothing when no reachable region qualifies.</summary>
    [Fact]
    public void AnUnreachableRegionIsNotFound()
    {
        (RegionGraph graph, Fork fork) = ForkMap.Create();
        var search = new RegionSearch(graph, _ => 0, new Random(1));

        Assert.Null(search.Find(fork.A, Ground, _ => false));
    }

    /// <summary>Adds the anti-air damage around a region to every region whose center lies within the range on both axes.</summary>
    [Fact]
    public void TheAntiAirCoverageSpreadsWithinTheRange()
    {
        (RegionGraph graph, Fork fork) = ForkMap.Create();
        int[] antiAir = new int[graph.RegionCount + 1];
        antiAir[fork.A] = 40;
        antiAir[fork.E] = 7;

        int[] near = Situation.CalculateAntiAirCoverages(graph, antiAir, 0);
        int[] far = Situation.CalculateAntiAirCoverages(graph, antiAir, 1000);

        Assert.Equal(41, near[fork.A]);
        Assert.Equal(8, near[fork.E]);
        Assert.Equal(1, near[fork.B]);
        Assert.All([fork.A, fork.B, fork.C, fork.D, fork.E], regionId => Assert.Equal(48, far[regionId]));
    }
}
