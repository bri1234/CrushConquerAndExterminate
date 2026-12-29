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
using GameCoreLib.Enums;
using GameCoreLib.Map;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies watershed regions, their altitudes, and the chokepoints between them.</summary>
public sealed class RegionMapTests
{
    /// <summary>Measures chamfer distances to obstacles, ramps, and the map edge.</summary>
    [Fact]
    public void AltitudeMeasuresDistanceToObstaclesRampsAndMapEdge()
    {
        var map = new GameMap(9, 9);
        map.Tiles[4, 4].Terrain = TerrainAttribute.CliffNorth;
        map.Tiles[7, 7].Terrain = TerrainAttribute.DownhillNorth;

        RegionMap regionMap = RegionMap.Create(map);

        Assert.Equal(0, regionMap.GetAltitude(4, 4));
        Assert.Equal(0, regionMap.GetRegionId(4, 4));
        Assert.Equal(10, regionMap.GetAltitude(5, 4));
        Assert.Equal(14, regionMap.GetAltitude(5, 5));
        Assert.Equal(10, regionMap.GetAltitude(0, 0));
        Assert.Equal(20, regionMap.GetAltitude(1, 1));
        Assert.Equal(28, regionMap.GetAltitude(2, 2));
        Assert.Equal(0, regionMap.GetAltitude(7, 7));
        Assert.NotEqual(0, regionMap.GetRegionId(7, 7));
    }

    /// <summary>Keeps obstacle-free terrain in one region.</summary>
    [Fact]
    public void OpenMapFormsOneRegionWithoutChokepoints()
    {
        RegionMap regionMap = RegionMap.Create(new GameMap(40, 40));

        TerrainRegion region = Assert.Single(regionMap.Regions);
        Assert.Equal(1600, region.TileCount);
        Assert.Empty(regionMap.Chokepoints);
    }

    /// <summary>Separates both sides of a cliff line that leaves a narrow gap.</summary>
    [Fact]
    public void NarrowGapInCliffLineSeparatesRegions()
    {
        RegionMap regionMap = RegionMap.Create(CreateMapWithCliffLine([19, 20]));

        Assert.Equal(2, regionMap.Regions.Count);
        Chokepoint chokepoint = Assert.Single(regionMap.Chokepoints);
        Assert.Equal(new[] { new Point(19, 20), new Point(20, 20) }, chokepoint.Tiles);
        Assert.Equal(2, chokepoint.Width);
        int upperRegionId = regionMap.GetRegionId(20, 5);
        int lowerRegionId = regionMap.GetRegionId(20, 35);
        Assert.NotEqual(upperRegionId, lowerRegionId);
        Assert.Equal(lowerRegionId, chokepoint.GetOtherRegionId(upperRegionId));
        Assert.Same(chokepoint, Assert.Single(regionMap.GetChokepoints(upperRegionId)));
        Assert.Same(chokepoint, Assert.Single(regionMap.GetChokepoints(lowerRegionId)));
    }

    /// <summary>Reports every separate gap between the same two regions as its own chokepoint.</summary>
    [Fact]
    public void TwoGapsInOneCliffLineFormTwoChokepointsBetweenTheSameRegions()
    {
        RegionMap regionMap = RegionMap.Create(CreateMapWithCliffLine([9, 10, 29, 30]));

        Assert.Equal(2, regionMap.Regions.Count);
        Assert.Equal(2, regionMap.Chokepoints.Count);
        Assert.All(regionMap.Chokepoints, chokepoint =>
        {
            Assert.Equal(1, chokepoint.FirstRegionId);
            Assert.Equal(2, chokepoint.SecondRegionId);
        });
        Assert.Equal(new Point(9, 20), regionMap.Chokepoints[0].Tiles[0]);
        Assert.Equal(new Point(29, 20), regionMap.Chokepoints[1].Tiles[0]);
    }

    /// <summary>Combines gaps that are separated only by a short obstacle into one chokepoint.</summary>
    [Fact]
    public void NearbyGapsFormOneChokepoint()
    {
        RegionMap regionMap = RegionMap.Create(CreateMapWithCliffLine([17, 18, 21, 22]));

        Assert.Equal(2, regionMap.Regions.Count);
        Chokepoint chokepoint = Assert.Single(regionMap.Chokepoints);
        Assert.Equal(
            new[] { new Point(17, 20), new Point(18, 20), new Point(21, 20), new Point(22, 20) },
            chokepoint.Tiles);
    }

    /// <summary>Does not split terrain at an opening that is nearly as wide as the map.</summary>
    [Fact]
    public void WideOpeningKeepsOneRegion()
    {
        RegionMap regionMap = RegionMap.Create(CreateMapWithCliffLine(Enumerable.Range(4, 32)));

        Assert.Single(regionMap.Regions);
        Assert.Empty(regionMap.Chokepoints);
    }

    /// <summary>Separates height levels at a ramp even when the ramp spans a wide opening.</summary>
    [Fact]
    public void RampAcrossWideOpeningFormsChokepoint()
    {
        GameMap map = CreateMapWithCliffLine(Enumerable.Range(4, 32));
        for (int column = 4; column <= 35; column++)
        {
            map.Tiles[column, 20].Terrain = TerrainAttribute.DownhillNorth;
        }

        RegionMap regionMap = RegionMap.Create(map);

        Assert.Equal(2, regionMap.Regions.Count);
        Chokepoint chokepoint = Assert.Single(regionMap.Chokepoints);
        Assert.Equal(32, chokepoint.Width);
        Assert.All(chokepoint.Tiles, tile => Assert.Equal(20, tile.Y));
    }

    /// <summary>Separates a cliff-bounded plateau whose boundary is open on one side.</summary>
    [Fact]
    public void PartiallyEnclosedPlateauFormsOwnRegion()
    {
        var map = new GameMap(48, 48);
        for (int index = 12; index <= 35; index++)
        {
            map.Tiles[index, 12].Terrain = TerrainAttribute.CliffNorth;
            map.Tiles[35, index].Terrain = TerrainAttribute.CliffEast;
            map.Tiles[index, 35].Terrain = TerrainAttribute.CliffSouth;
            map.Tiles[12, index].Terrain = TerrainAttribute.CliffWest;
        }

        for (int column = 22; column <= 25; column++)
        {
            map.Tiles[column, 35].Terrain = TerrainAttribute.Open;
        }

        RegionMap regionMap = RegionMap.Create(map);

        Assert.Equal(2, regionMap.Regions.Count);
        int plateauRegionId = regionMap.GetRegionId(24, 24);
        Assert.NotEqual(regionMap.GetRegionId(2, 2), plateauRegionId);
        Chokepoint entrance = Assert.Single(regionMap.GetChokepoints(plateauRegionId));
        Assert.Equal(
            Enumerable.Range(22, 4).Select(column => new Point(column, 35)),
            entrance.Tiles);
    }

    /// <summary>Merges a small niche by default and keeps it when smaller regions are allowed.</summary>
    [Fact]
    public void SmallNicheMergesUnlessOptionsAllowSmallRegions()
    {
        var map = new GameMap(40, 40);
        for (int index = 30; index <= 36; index++)
        {
            map.Tiles[index, 30].Terrain = TerrainAttribute.CliffNorth;
            map.Tiles[index, 36].Terrain = TerrainAttribute.CliffSouth;
            map.Tiles[30, index].Terrain = TerrainAttribute.CliffWest;
            map.Tiles[36, index].Terrain = TerrainAttribute.CliffEast;
        }

        map.Tiles[33, 30].Terrain = TerrainAttribute.Open;

        RegionMap defaultRegionMap = RegionMap.Create(map);
        RegionMap smallRegionMap = RegionMap.Create(
            map,
            new RegionMapOptions(MinimumRegionTileCount: 10, MinimumRegionAltitude: 10));

        Assert.Single(defaultRegionMap.Regions);
        Assert.Empty(defaultRegionMap.Chokepoints);
        Assert.Equal(2, smallRegionMap.Regions.Count);
        Chokepoint entrance = Assert.Single(smallRegionMap.Chokepoints);
        Assert.Equal(new[] { new Point(33, 30) }, entrance.Tiles);
    }

    /// <summary>Leaves a small pocket that is completely enclosed by obstacles without a region.</summary>
    [Fact]
    public void SmallEnclosedPocketFormsNoRegion()
    {
        var map = new GameMap(20, 20);
        for (int index = 4; index <= 8; index++)
        {
            map.Tiles[index, 4].Terrain = TerrainAttribute.Trees;
            map.Tiles[index, 8].Terrain = TerrainAttribute.Trees;
            map.Tiles[4, index].Terrain = TerrainAttribute.Trees;
            map.Tiles[8, index].Terrain = TerrainAttribute.Trees;
        }

        RegionMap regionMap = RegionMap.Create(map);

        Assert.Single(regionMap.Regions);
        Assert.Equal(0, regionMap.GetRegionId(6, 6));
        Assert.NotEqual(0, regionMap.GetRegionId(0, 0));
    }

    /// <summary>Creates a 40 by 40 map with a horizontal cliff line in row 20.</summary>
    /// <param name="openColumns">The columns left open in the cliff line.</param>
    /// <returns>The prepared terrain map.</returns>
    private static GameMap CreateMapWithCliffLine(IEnumerable<int> openColumns)
    {
        var map = new GameMap(40, 40);
        HashSet<int> open = openColumns.ToHashSet();
        for (int column = 0; column < map.WidthInTiles; column++)
        {
            if (!open.Contains(column))
            {
                map.Tiles[column, 20].Terrain = TerrainAttribute.CliffNorth;
            }
        }

        return map;
    }
}
