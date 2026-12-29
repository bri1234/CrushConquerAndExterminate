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

namespace GameCoreLib.Map.Analysis;

/// <summary>Divides static map terrain into regions connected by chokepoints.</summary>
/// <remarks>
/// The altitude of a tile is its chamfer distance to the nearest ground-vehicle obstacle, ramp, or
/// map edge. Tiles are flooded from the highest altitude downward so that every peak grows one
/// basin. Where two basins meet in a passage that is clearly narrower than both basins, they stay
/// separate regions and the meeting tiles form a chokepoint. Cliffs therefore separate regions
/// even when they enclose them only partially.
/// </remarks>
public sealed class RegionMap
{
    /// <summary>The altitude difference of one orthogonal tile step.</summary>
    public const int AltitudePerTile = 10;

    private readonly int[] _regionIds;
    private readonly int[] _altitudes;
    private readonly IReadOnlyList<Chokepoint>[] _chokepointsByRegionId;

    /// <summary>Gets the map width in tiles.</summary>
    public int WidthInTiles
    {
        get;
    }

    /// <summary>Gets the map height in tiles.</summary>
    public int HeightInTiles
    {
        get;
    }

    /// <summary>Gets the regions in identifier order; region <c>n</c> is at index <c>n - 1</c>.</summary>
    public IReadOnlyList<TerrainRegion> Regions
    {
        get;
    }

    /// <summary>Gets the chokepoints in identifier order; chokepoint <c>n</c> is at index <c>n - 1</c>.</summary>
    public IReadOnlyList<Chokepoint> Chokepoints
    {
        get;
    }

    /// <summary>Creates a completed immutable region map.</summary>
    /// <param name="widthInTiles">The map width in tiles.</param>
    /// <param name="heightInTiles">The map height in tiles.</param>
    /// <param name="regionIds">The row-major region identifier of every tile.</param>
    /// <param name="altitudes">The row-major altitude of every tile.</param>
    /// <param name="regions">The regions in identifier order.</param>
    /// <param name="chokepoints">The chokepoints in identifier order.</param>
    internal RegionMap(
        int widthInTiles,
        int heightInTiles,
        int[] regionIds,
        int[] altitudes,
        TerrainRegion[] regions,
        Chokepoint[] chokepoints)
    {
        WidthInTiles = widthInTiles;
        HeightInTiles = heightInTiles;
        _regionIds = regionIds;
        _altitudes = altitudes;
        Regions = Array.AsReadOnly(regions);
        Chokepoints = Array.AsReadOnly(chokepoints);
        _chokepointsByRegionId = Enumerable.Range(0, regions.Length + 1)
            .Select(regionId => (IReadOnlyList<Chokepoint>)Array.AsReadOnly(chokepoints
                .Where(chokepoint =>
                    chokepoint.FirstRegionId == regionId ||
                    chokepoint.SecondRegionId == regionId)
                .ToArray()))
            .ToArray();
    }

    /// <summary>Calculates a region map from one gameplay map.</summary>
    /// <param name="map">The map whose static terrain is evaluated.</param>
    /// <param name="options">The basin merge rules, or null for the defaults.</param>
    /// <returns>The completed region map.</returns>
    public static RegionMap Create(GameMap map, RegionMapOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(map);
        return RegionMapBuilder.Build(
            map.WidthInTiles,
            map.HeightInTiles,
            (column, row) => map.Tiles[column, row].Terrain,
            options ?? RegionMapOptions.Default);
    }

    /// <summary>Calculates a region map from any terrain source, such as a detached map snapshot.</summary>
    /// <param name="widthInTiles">The map width in tiles.</param>
    /// <param name="heightInTiles">The map height in tiles.</param>
    /// <param name="getTerrain">Returns the terrain at one valid column and row.</param>
    /// <param name="options">The basin merge rules, or null for the defaults.</param>
    /// <returns>The completed region map.</returns>
    public static RegionMap Create(
        int widthInTiles,
        int heightInTiles,
        Func<int, int, TerrainAttribute> getTerrain,
        RegionMapOptions? options = null) =>
        RegionMapBuilder.Build(
            widthInTiles,
            heightInTiles,
            getTerrain,
            options ?? RegionMapOptions.Default);

    /// <summary>
    /// Gets the positive region identifier at one tile, or zero on an obstacle and in an enclosed
    /// pocket smaller than <see cref="RegionMapOptions.MinimumRegionTileCount"/>.
    /// </summary>
    /// <param name="column">The tile column.</param>
    /// <param name="row">The tile row.</param>
    /// <returns>The region identifier.</returns>
    public int GetRegionId(int column, int row)
    {
        ValidateCoordinates(column, row);
        return _regionIds[row * WidthInTiles + column];
    }

    /// <summary>Gets the distance from one tile to the nearest obstacle, ramp, or map edge.</summary>
    /// <param name="column">The tile column.</param>
    /// <param name="row">The tile row.</param>
    /// <returns>The distance in units of <see cref="AltitudePerTile"/> per tile.</returns>
    public int GetAltitude(int column, int row)
    {
        ValidateCoordinates(column, row);
        return _altitudes[row * WidthInTiles + column];
    }

    /// <summary>Gets the chokepoints that connect one region to its neighbors.</summary>
    /// <param name="regionId">The positive region identifier.</param>
    /// <returns>The connected chokepoints in identifier order.</returns>
    public IReadOnlyList<Chokepoint> GetChokepoints(int regionId)
    {
        if ((uint)(regionId - 1) >= (uint)Regions.Count)
        {
            throw new ArgumentOutOfRangeException(
                nameof(regionId),
                $"Region {regionId} does not exist.");
        }

        return _chokepointsByRegionId[regionId];
    }

    /// <summary>Validates one coordinate before indexing the result grids.</summary>
    /// <param name="column">The tile column.</param>
    /// <param name="row">The tile row.</param>
    private void ValidateCoordinates(int column, int row)
    {
        if ((uint)column >= (uint)WidthInTiles || (uint)row >= (uint)HeightInTiles)
        {
            throw new ArgumentOutOfRangeException(
                nameof(column),
                $"Tile ({column}, {row}) lies outside the region map.");
        }
    }
}
