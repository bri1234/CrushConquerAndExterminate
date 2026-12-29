/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.
*/

using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Map.Analysis;
using GameMapGenerationLib.Terrain;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameMapGenerationLib.Tests;

/// <summary>
/// Verifies the terrain shapes that generated and test maps are built from.
/// </summary>
public sealed class TerrainShapesTests
{
    /// <summary>
    /// Widens the first chambers with leftover tiles and leaves centered passages in the walls.
    /// </summary>
    [Fact]
    public void ChamberGridDividesMapIntoChambersAndWalls()
    {
        var map = new GameMap(80, 80);

        IReadOnlyList<Rectangle> chambers = TerrainShapes.AddChamberGrid(
            map,
            columns: 3,
            rows: 3,
            wallThickness: 2,
            gapWidth: 4);

        Assert.Equal(9, chambers.Count);
        Assert.Equal(new Rectangle(0, 0, 26, 26), chambers[0]);
        Assert.Equal(new Rectangle(28, 28, 25, 25), chambers[4]);
        Assert.Equal(new Rectangle(55, 55, 25, 25), chambers[8]);
        Assert.Equal(TerrainAttribute.Impassable, map.Tiles[26, 10].Terrain);
        Assert.Equal(TerrainAttribute.Open, map.Tiles[26, 11].Terrain);
        Assert.Equal(TerrainAttribute.Open, map.Tiles[27, 14].Terrain);
        Assert.Equal(TerrainAttribute.Impassable, map.Tiles[27, 15].Terrain);
        Assert.Equal(TerrainAttribute.Impassable, map.Tiles[27, 27].Terrain);
        Assert.Equal(TerrainAttribute.Impassable, map.Tiles[37, 53].Terrain);
        Assert.Equal(TerrainAttribute.Open, map.Tiles[38, 54].Terrain);
        Assert.Equal(TerrainAttribute.Open, map.Tiles[20, 20].Terrain);
    }

    /// <summary>
    /// Forms one region per chamber and one chokepoint per wall passage.
    /// </summary>
    [Fact]
    public void ChamberGridFormsOneRegionPerChamber()
    {
        var map = new GameMap(80, 80);
        IReadOnlyList<Rectangle> chambers = TerrainShapes.AddChamberGrid(map, 3, 3, 2, 4);

        RegionMap regionMap = RegionMap.Create(map);

        Assert.Equal(9, regionMap.Regions.Count);
        Assert.Equal(
            9,
            chambers
                .Select(chamber => regionMap.GetRegionId(chamber.Center.X, chamber.Center.Y))
                .Distinct()
                .Count());
        Assert.Equal(12, regionMap.Chokepoints.Count);
    }

    /// <summary>
    /// Separates the chambers of a grid without passages completely.
    /// </summary>
    [Fact]
    public void ClosedChamberGridDisconnectsChambers()
    {
        var map = new GameMap(80, 80);
        TerrainShapes.AddChamberGrid(map, 3, 3, 2, gapWidth: 0);

        RegionMap regionMap = RegionMap.Create(map);

        Assert.Equal(9, regionMap.Regions.Count);
        Assert.Empty(regionMap.Chokepoints);
    }

    /// <summary>
    /// Points every cliff of a plateau band toward the lower terrain outside the plateau.
    /// </summary>
    [Fact]
    public void PlateauCliffsDescendAwayFromPlateau()
    {
        var map = new GameMap(40, 40);

        TerrainShapes.AddPlateau(map, new Rectangle(10, 10, 20, 20), cliffThickness: 2);

        Assert.Equal(TerrainAttribute.CliffNorthWest, map.Tiles[11, 11].Terrain);
        Assert.Equal(TerrainAttribute.CliffNorth, map.Tiles[20, 10].Terrain);
        Assert.Equal(TerrainAttribute.CliffNorth, map.Tiles[20, 11].Terrain);
        Assert.Equal(TerrainAttribute.CliffNorthEast, map.Tiles[29, 10].Terrain);
        Assert.Equal(TerrainAttribute.CliffEast, map.Tiles[28, 20].Terrain);
        Assert.Equal(TerrainAttribute.CliffSouthEast, map.Tiles[28, 29].Terrain);
        Assert.Equal(TerrainAttribute.CliffSouth, map.Tiles[20, 29].Terrain);
        Assert.Equal(TerrainAttribute.CliffSouthWest, map.Tiles[10, 28].Terrain);
        Assert.Equal(TerrainAttribute.CliffWest, map.Tiles[10, 20].Terrain);
        Assert.Equal(TerrainAttribute.Open, map.Tiles[12, 12].Terrain);
        Assert.Equal(TerrainAttribute.Open, map.Tiles[20, 9].Terrain);
    }

    /// <summary>
    /// Lets the region analysis see the plateau above its surroundings.
    /// </summary>
    [Fact]
    public void PlateauRegionLiesAboveItsCliffs()
    {
        var map = new GameMap(40, 40);
        TerrainShapes.AddPlateau(map, new Rectangle(10, 10, 20, 20), cliffThickness: 2);

        RegionMap regionMap = RegionMap.Create(map);

        TerrainRegion plateau = regionMap.Regions[regionMap.GetRegionId(20, 20) - 1];
        TerrainRegion lowland = regionMap.Regions[regionMap.GetRegionId(2, 2) - 1];
        Assert.NotEqual(lowland.Id, plateau.Id);
        Assert.True(plateau.DownhillCliffLength > 0);
        Assert.Equal(0, plateau.UphillCliffLength);
        Assert.True(lowland.UphillCliffLength > 0);
        Assert.Equal(0, lowland.DownhillCliffLength);
    }

    /// <summary>
    /// Connects a plateau to its surroundings through a chokepoint on the ramp.
    /// </summary>
    [Fact]
    public void RampConnectsPlateauThroughChokepoint()
    {
        var map = new GameMap(40, 40);
        var plateau = new Rectangle(10, 10, 20, 20);
        TerrainShapes.AddPlateau(map, plateau, cliffThickness: 2);

        TerrainShapes.AddRamp(map, plateau, cliffThickness: 2, PlateauSide.South, offset: 6, width: 4);

        var rampArea = new Rectangle(18, 28, 4, 2);
        Assert.Equal(TerrainAttribute.CliffSouth, map.Tiles[17, 29].Terrain);
        Assert.Equal(TerrainAttribute.DownhillSouth, map.Tiles[18, 28].Terrain);
        Assert.Equal(TerrainAttribute.DownhillSouth, map.Tiles[21, 29].Terrain);
        Assert.Equal(TerrainAttribute.CliffSouth, map.Tiles[22, 29].Terrain);
        RegionMap regionMap = RegionMap.Create(map);
        Assert.Equal(2, regionMap.Regions.Count);
        Chokepoint ramp = Assert.Single(regionMap.Chokepoints);
        Assert.All(ramp.Tiles, tile => Assert.True(rampArea.Contains(tile)));
    }

    /// <summary>
    /// Rejects a ramp that would reach into the corner of the cliff band.
    /// </summary>
    [Fact]
    public void RampBeyondStraightBandIsRejected()
    {
        var map = new GameMap(40, 40);
        var plateau = new Rectangle(10, 10, 20, 20);
        TerrainShapes.AddPlateau(map, plateau, cliffThickness: 2);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            TerrainShapes.AddRamp(map, plateau, 2, PlateauSide.East, offset: 14, width: 3));
    }
}
