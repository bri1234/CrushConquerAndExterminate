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

using GameCoreLib.Ai.Support;
using GameCoreLib.Enums;
using Microsoft.Xna.Framework;

namespace GameCoreLib.Map.Analysis;

/// <summary>Calculates altitudes, watershed regions, and chokepoints for one terrain grid.</summary>
internal sealed class RegionMapBuilder
{
    private const int GroundVehicleMovementMask = 1;
    private const int DiagonalAltitudeStep = 14;
    private const int UnsetAltitude = int.MaxValue / 2;

    private static readonly Point[] ForwardAltitudeOffsets =
    [
        new(-1, 0),
        new(-1, -1),
        new(0, -1),
        new(1, -1),
    ];

    private static readonly Point[] BackwardAltitudeOffsets =
    [
        new(1, 0),
        new(1, 1),
        new(0, 1),
        new(-1, 1),
    ];

    private static readonly Point[] CardinalOffsets =
    [
        new(0, -1),
        new(-1, 0),
        new(1, 0),
        new(0, 1),
    ];

    private readonly int _width;
    private readonly int _height;
    private readonly RegionMapOptions _options;
    private readonly TerrainAttribute[] _terrain;
    private readonly bool[] _passable;
    private readonly int[] _altitudes;
    private readonly int[] _basinIds;
    private readonly WatershedBasins _basins = new();
    private readonly List<FrontierTile> _frontierTiles = [];

    /// <summary>Classifies every tile and prepares the altitude seeds.</summary>
    /// <param name="widthInTiles">The map width in tiles.</param>
    /// <param name="heightInTiles">The map height in tiles.</param>
    /// <param name="getTerrain">Returns the terrain at one valid coordinate.</param>
    /// <param name="options">The basin merge rules.</param>
    private RegionMapBuilder(
        int widthInTiles,
        int heightInTiles,
        Func<int, int, TerrainAttribute> getTerrain,
        RegionMapOptions options)
    {
        _width = widthInTiles;
        _height = heightInTiles;
        _options = options;
        int tileCount = checked(widthInTiles * heightInTiles);
        _terrain = new TerrainAttribute[tileCount];
        _passable = new bool[tileCount];
        _altitudes = new int[tileCount];
        _basinIds = new int[tileCount];
        for (int row = 0; row < heightInTiles; row++)
        {
            for (int column = 0; column < widthInTiles; column++)
            {
                TerrainAttribute terrain = getTerrain(column, row);
                int tile = GetIndex(column, row);
                _terrain[tile] = terrain;
                _passable[tile] = AiTerrain.IsPassable(GroundVehicleMovementMask, terrain);
                _altitudes[tile] = _passable[tile] && !IsRamp(terrain) ? UnsetAltitude : 0;
            }
        }
    }

    /// <summary>Calculates the complete region map of one terrain grid.</summary>
    /// <param name="widthInTiles">The map width in tiles.</param>
    /// <param name="heightInTiles">The map height in tiles.</param>
    /// <param name="getTerrain">Returns the terrain at one valid coordinate.</param>
    /// <param name="options">The basin merge rules.</param>
    /// <returns>The completed region map.</returns>
    internal static RegionMap Build(
        int widthInTiles,
        int heightInTiles,
        Func<int, int, TerrainAttribute> getTerrain,
        RegionMapOptions options)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(widthInTiles);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(heightInTiles);
        ArgumentNullException.ThrowIfNull(getTerrain);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfNegative(options.MinimumRegionTileCount);
        ArgumentOutOfRangeException.ThrowIfNegative(options.MinimumRegionAltitude);
        ArgumentOutOfRangeException.ThrowIfNegative(options.MergeAltitudeRatio);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.ChokepointMergeDistance);

        var builder = new RegionMapBuilder(widthInTiles, heightInTiles, getTerrain, options);
        builder.CalculateAltitudes();
        builder.FloodBasins();
        return builder.CreateRegionMap();
    }

    /// <summary>Calculates the chamfer distance to the nearest seed with two raster passes.</summary>
    private void CalculateAltitudes()
    {
        for (int row = 0; row < _height; row++)
        {
            for (int column = 0; column < _width; column++)
            {
                RelaxAltitude(column, row, ForwardAltitudeOffsets);
            }
        }

        for (int row = _height - 1; row >= 0; row--)
        {
            for (int column = _width - 1; column >= 0; column--)
            {
                RelaxAltitude(column, row, BackwardAltitudeOffsets);
            }
        }
    }

    /// <summary>Lowers one tile altitude through already visited neighbors.</summary>
    /// <param name="column">The tile column.</param>
    /// <param name="row">The tile row.</param>
    /// <param name="offsets">The neighbors visited earlier in the current pass.</param>
    private void RelaxAltitude(int column, int row, Point[] offsets)
    {
        int tile = GetIndex(column, row);
        int altitude = _altitudes[tile];
        if (altitude == 0)
        {
            return;
        }

        foreach (Point offset in offsets)
        {
            int neighborColumn = column + offset.X;
            int neighborRow = row + offset.Y;
            int neighborAltitude = IsInside(neighborColumn, neighborRow)
                ? _altitudes[GetIndex(neighborColumn, neighborRow)]
                : 0;
            int step = offset.X != 0 && offset.Y != 0
                ? DiagonalAltitudeStep
                : RegionMap.AltitudePerTile;
            altitude = Math.Min(altitude, neighborAltitude + step);
        }

        _altitudes[tile] = altitude;
    }

    /// <summary>Grows basins from the highest tiles downward and records where basins meet.</summary>
    private void FloodBasins()
    {
        int[] order = Enumerable.Range(0, _passable.Length)
            .Where(tile => _passable[tile])
            .ToArray();
        Array.Sort(order, (first, second) => _altitudes[first] != _altitudes[second]
            ? _altitudes[second].CompareTo(_altitudes[first])
            : first.CompareTo(second));

        Span<int> neighborBasins = stackalloc int[CardinalOffsets.Length];
        foreach (int tile in order)
        {
            int altitude = _altitudes[tile];
            int neighborCount = CollectNeighborBasins(tile, neighborBasins, out int basin);
            if (neighborCount == 0)
            {
                _basinIds[tile] = _basins.Add(tile, altitude);
                continue;
            }

            for (int index = 0; index < neighborCount; index++)
            {
                basin = _basins.Find(basin);
                int other = _basins.Find(neighborBasins[index]);
                if (other == basin)
                {
                    continue;
                }

                if (ShouldMerge(basin, other, altitude))
                {
                    basin = _basins.Union(basin, other);
                }
                else
                {
                    _frontierTiles.Add(new FrontierTile(tile, basin, other));
                }
            }

            _basinIds[tile] = basin;
            _basins.AddTile(basin);
        }
    }

    /// <summary>Collects the distinct basins of the already flooded cardinal neighbors.</summary>
    /// <remarks>
    /// A tile joins the basin of its highest neighbor, so a tile on a frontier does not carry the
    /// larger basin into lower terrain on the other side of the passage.
    /// </remarks>
    /// <param name="tile">The row-major index of the flooded tile.</param>
    /// <param name="basins">Receives the distinct representative basin identifiers.</param>
    /// <param name="preferredBasin">
    /// Receives the basin of the highest neighbor, preferring the larger basin on equal altitude.
    /// </param>
    /// <returns>The number of collected basins.</returns>
    private int CollectNeighborBasins(int tile, Span<int> basins, out int preferredBasin)
    {
        int column = tile % _width;
        int row = tile / _width;
        int count = 0;
        int preferredAltitude = -1;
        preferredBasin = 0;
        foreach (Point offset in CardinalOffsets)
        {
            int neighborColumn = column + offset.X;
            int neighborRow = row + offset.Y;
            if (!IsInside(neighborColumn, neighborRow))
            {
                continue;
            }

            int neighbor = GetIndex(neighborColumn, neighborRow);
            if (_basinIds[neighbor] == 0)
            {
                continue;
            }

            int basin = _basins.Find(_basinIds[neighbor]);
            if (!basins[..count].Contains(basin))
            {
                basins[count++] = basin;
            }

            int neighborAltitude = _altitudes[neighbor];
            if (neighborAltitude > preferredAltitude ||
                (neighborAltitude == preferredAltitude &&
                    _basins.GetTileCount(basin) > _basins.GetTileCount(preferredBasin)))
            {
                preferredBasin = basin;
                preferredAltitude = neighborAltitude;
            }
        }

        return count;
    }

    /// <summary>Decides whether two meeting basins belong to the same region.</summary>
    /// <param name="first">The first representative basin.</param>
    /// <param name="second">The second representative basin.</param>
    /// <param name="altitude">The altitude of the tile where both basins meet.</param>
    /// <returns>Whether both basins are merged instead of forming a chokepoint.</returns>
    private bool ShouldMerge(int first, int second, int altitude)
    {
        int smallerTileCount = Math.Min(
            _basins.GetTileCount(first),
            _basins.GetTileCount(second));
        int lowerPeak = Math.Min(
            _basins.GetHighestAltitude(first),
            _basins.GetHighestAltitude(second));
        return smallerTileCount < _options.MinimumRegionTileCount ||
            lowerPeak < _options.MinimumRegionAltitude ||
            altitude >= _options.MergeAltitudeRatio * lowerPeak;
    }

    /// <summary>Numbers the final regions and assembles the immutable result.</summary>
    /// <returns>The completed region map.</returns>
    private RegionMap CreateRegionMap()
    {
        var regionIds = new int[_passable.Length];
        var rootsByRegionId = new List<int> { 0 };
        var regionIdsByRoot = new Dictionary<int, int>();
        for (int tile = 0; tile < regionIds.Length; tile++)
        {
            if (_basinIds[tile] == 0)
            {
                continue;
            }

            // A basin below the minimum size merges with every basin it meets, so a final basin
            // that small is an enclosed pocket without any connection to the rest of the map.
            int root = _basins.Find(_basinIds[tile]);
            if (_basins.GetTileCount(root) < _options.MinimumRegionTileCount)
            {
                continue;
            }

            if (!regionIdsByRoot.TryGetValue(root, out int regionId))
            {
                regionId = rootsByRegionId.Count;
                regionIdsByRoot.Add(root, regionId);
                rootsByRegionId.Add(root);
            }

            regionIds[tile] = regionId;
        }

        RegionBoundary[] boundaries = RegionBoundaryCounter.Count(
            _width,
            _height,
            _terrain,
            regionIds,
            rootsByRegionId.Count - 1);
        TerrainRegion[] regions = Enumerable.Range(1, rootsByRegionId.Count - 1)
            .Select(regionId =>
            {
                int root = rootsByRegionId[regionId];
                RegionBoundary boundary = boundaries[regionId];
                return new TerrainRegion(
                    regionId,
                    _basins.GetTileCount(root),
                    ToPoint(_basins.GetHighestTile(root)),
                    _basins.GetHighestAltitude(root),
                    boundary.PerimeterLength,
                    boundary.DownhillCliffLength,
                    boundary.UphillCliffLength);
            })
            .ToArray();
        return new RegionMap(
            _width,
            _height,
            regionIds,
            _altitudes,
            regions,
            CreateChokepoints(regionIdsByRoot));
    }

    /// <summary>Groups the meeting tiles of every region pair into connected passages.</summary>
    /// <param name="regionIdsByRoot">The final region identifier of every basin representative.</param>
    /// <returns>The chokepoints ordered by region pair and first tile.</returns>
    private Chokepoint[] CreateChokepoints(IReadOnlyDictionary<int, int> regionIdsByRoot)
    {
        var tilesByRegionPair = new SortedDictionary<(int First, int Second), SortedSet<int>>();
        foreach (FrontierTile frontierTile in _frontierTiles)
        {
            int first = regionIdsByRoot[_basins.Find(frontierTile.FirstBasin)];
            int second = regionIdsByRoot[_basins.Find(frontierTile.SecondBasin)];
            if (first == second)
            {
                continue;
            }

            var regionPair = (Math.Min(first, second), Math.Max(first, second));
            if (!tilesByRegionPair.TryGetValue(regionPair, out SortedSet<int>? tiles))
            {
                tiles = [];
                tilesByRegionPair.Add(regionPair, tiles);
            }

            tiles.Add(frontierTile.Tile);
        }

        var chokepoints = new List<Chokepoint>();
        foreach (KeyValuePair<(int First, int Second), SortedSet<int>> entry in tilesByRegionPair)
        {
            while (entry.Value.Count > 0)
            {
                int[] passage = TakeConnectedTiles(entry.Value);
                int center = passage.MaxBy(tile => _altitudes[tile]);
                chokepoints.Add(new Chokepoint(
                    chokepoints.Count + 1,
                    entry.Key.First,
                    entry.Key.Second,
                    ToPoint(center),
                    passage.Select(ToPoint)));
            }
        }

        return chokepoints.ToArray();
    }

    /// <summary>Removes the first tile and all tiles chained to it by nearby tiles from a tile set.</summary>
    /// <remarks>
    /// Tiles within the chokepoint merge distance are chained, so the gaps between small obstacles
    /// form one passage.
    /// </remarks>
    /// <param name="tiles">The remaining meeting tiles of one region pair.</param>
    /// <returns>The removed chained tiles in row-major order.</returns>
    private int[] TakeConnectedTiles(SortedSet<int> tiles)
    {
        int distance = _options.ChokepointMergeDistance;
        int start = tiles.Min;
        tiles.Remove(start);
        var connected = new List<int> { start };
        var pending = new Queue<int>();
        pending.Enqueue(start);
        while (pending.TryDequeue(out int tile))
        {
            int column = tile % _width;
            int row = tile / _width;
            for (int neighborRow = row - distance; neighborRow <= row + distance; neighborRow++)
            {
                for (int neighborColumn = column - distance;
                    neighborColumn <= column + distance;
                    neighborColumn++)
                {
                    if (!IsInside(neighborColumn, neighborRow))
                    {
                        continue;
                    }

                    int neighbor = GetIndex(neighborColumn, neighborRow);
                    if (tiles.Remove(neighbor))
                    {
                        connected.Add(neighbor);
                        pending.Enqueue(neighbor);
                    }
                }
            }
        }

        connected.Sort();
        return connected.ToArray();
    }

    /// <summary>Gets whether terrain is a regular or road ramp between height levels.</summary>
    /// <param name="terrain">The terrain to classify.</param>
    /// <returns>Whether the terrain is a ramp.</returns>
    private static bool IsRamp(TerrainAttribute terrain) =>
        terrain is >= TerrainAttribute.DownhillSouth and <= TerrainAttribute.DownhillRoadSouthEast;

    /// <summary>Gets whether a coordinate lies inside the map.</summary>
    /// <param name="column">The tile column.</param>
    /// <param name="row">The tile row.</param>
    /// <returns>Whether the coordinate is valid.</returns>
    private bool IsInside(int column, int row) =>
        (uint)column < (uint)_width && (uint)row < (uint)_height;

    /// <summary>Gets the row-major index of a valid coordinate.</summary>
    /// <param name="column">The tile column.</param>
    /// <param name="row">The tile row.</param>
    /// <returns>The row-major tile index.</returns>
    private int GetIndex(int column, int row) => row * _width + column;

    /// <summary>Converts a row-major index into a tile coordinate.</summary>
    /// <param name="tile">The row-major tile index.</param>
    /// <returns>The tile coordinate.</returns>
    private Point ToPoint(int tile) => new(tile % _width, tile / _width);

    /// <summary>Records one tile where two basins met without merging.</summary>
    /// <param name="Tile">The row-major index of the meeting tile.</param>
    /// <param name="FirstBasin">The basin that received the tile.</param>
    /// <param name="SecondBasin">The neighboring basin that stayed separate.</param>
    private readonly record struct FrontierTile(int Tile, int FirstBasin, int SecondBasin);
}
