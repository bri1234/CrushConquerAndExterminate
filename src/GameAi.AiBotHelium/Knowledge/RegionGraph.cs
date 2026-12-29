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
using GameCoreLib.Map.Analysis;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotHelium.Knowledge;

/// <summary>Describes the passage from one region to a neighbouring region.</summary>
/// <param name="NeighborRegionId">The region on the other side.</param>
/// <param name="MovementMask">
/// The movement classes that can use the passage: 7 every class, 2 hovercraft, 4 infantry, 6 both.
/// </param>
/// <param name="CrossingTile">A tile of the passage that a route leads through.</param>
internal readonly record struct RegionEdge(int NeighborRegionId, int MovementMask, Point CrossingTile);

/// <summary>Connects terrain regions by movement class.</summary>
internal sealed class RegionGraph
{
    /// <summary>The mask of a passage every movement class can use.</summary>
    public const int AllMovementMask = 7;

    /// <summary>The movement mask of hovercraft, which cross water.</summary>
    private const int HovercraftMovementMask = 3;

    /// <summary>The movement mask of infantry, which crosses infantry terrain.</summary>
    private const int InfantryMovementMask = 5;

    /// <summary>The movement bit of ground vehicles, which every movement class shares.</summary>
    public const int GroundEdgeMask = 1;

    /// <summary>The edge bit of a passage over water.</summary>
    public const int WaterEdgeMask = 2;

    /// <summary>The edge bit of a passage over infantry terrain.</summary>
    public const int InfantryEdgeMask = 4;

    private static readonly Point[] CardinalOffsets = [new(0, -1), new(1, 0), new(0, 1), new(-1, 0)];

    private readonly int[] _nearestRegionIds;
    private readonly RegionEdge[][] _edges;

    /// <summary>Creates a completed graph.</summary>
    /// <param name="regionMap">The regions and chokepoints of the map.</param>
    /// <param name="nearestRegionIds">The row-major nearest region of every tile.</param>
    /// <param name="edges">The edges of every region, indexed by region identifier.</param>
    private RegionGraph(RegionMap regionMap, int[] nearestRegionIds, RegionEdge[][] edges)
    {
        RegionMap = regionMap;
        _nearestRegionIds = nearestRegionIds;
        _edges = edges;
    }

    /// <summary>Gets the regions and chokepoints the graph is built on.</summary>
    public RegionMap RegionMap
    {
        get;
    }

    /// <summary>Gets the number of regions; their identifiers run from 1 to this count.</summary>
    public int RegionCount => RegionMap.Regions.Count;

    /// <summary>Gets one region.</summary>
    /// <param name="regionId">The positive region identifier.</param>
    /// <returns>The region.</returns>
    public TerrainRegion GetRegion(int regionId) => RegionMap.Regions[regionId - 1];

    /// <summary>Gets the passages from one region to its neighbours.</summary>
    /// <param name="regionId">The positive region identifier.</param>
    /// <returns>The edges in ascending order of the neighbouring region.</returns>
    public IReadOnlyList<RegionEdge> GetEdges(int regionId) => _edges[regionId];

    /// <summary>Gets the region of a tile; a tile outside every region belongs to the nearest one.</summary>
    /// <param name="tile">The tile, clamped to the map.</param>
    /// <returns>The region identifier, or zero on a map without regions.</returns>
    public int GetRegionId(Point tile)
    {
        int column = Math.Clamp(tile.X, 0, RegionMap.WidthInTiles - 1);
        int row = Math.Clamp(tile.Y, 0, RegionMap.HeightInTiles - 1);
        return _nearestRegionIds[(row * RegionMap.WidthInTiles) + column];
    }

    /// <summary>Gets the region of a world position.</summary>
    /// <param name="position">The position in pixels.</param>
    /// <returns>The region identifier, or zero on a map without regions.</returns>
    public int GetRegionId(FixedVector2 position) => GetRegionId(AiGeometry.GetTile(position));

    /// <summary>Counts the edges from one region to every region a movement class can reach.</summary>
    /// <param name="regionId">The start region.</param>
    /// <param name="movementMask">The movement mask of the travelling units.</param>
    /// <returns>The hop count indexed by region identifier, −1 for an unreachable region.</returns>
    public int[] GetHopDistances(int regionId, int movementMask)
    {
        var distances = new int[RegionCount + 1];
        Array.Fill(distances, -1);
        if (regionId <= 0 || regionId > RegionCount)
        {
            return distances;
        }

        var queue = new Queue<int>();
        distances[regionId] = 0;
        queue.Enqueue(regionId);
        while (queue.TryDequeue(out int current))
        {
            foreach (RegionEdge edge in _edges[current])
            {
                if ((edge.MovementMask & movementMask) != 0 && distances[edge.NeighborRegionId] < 0)
                {
                    distances[edge.NeighborRegionId] = distances[current] + 1;
                    queue.Enqueue(edge.NeighborRegionId);
                }
            }
        }

        return distances;
    }

    /// <summary>Returns the movement classes that can reach each region from a given origin.</summary>
    /// <remarks>
    /// Each bit has its own breadth-first search over the edges that carry it: bit 1 over ground
    /// passages, bit 2 also over water and bit 4 also over infantry terrain. A unit can reach a region
    /// when its movement mask shares a bit with the region's reach mask.
    /// </remarks>
    /// <param name="regionId">The start region.</param>
    /// <returns>The reach mask indexed by region identifier, 0 for an unreachable region.</returns>
    public int[] GetReachMasks(int regionId)
    {
        var masks = new int[RegionCount + 1];
        foreach (int bit in (int[])[GroundEdgeMask, WaterEdgeMask, InfantryEdgeMask])
        {
            int[] distances = GetHopDistances(regionId, bit);
            for (int reachedId = 1; reachedId <= RegionCount; reachedId++)
            {
                if (distances[reachedId] >= 0)
                {
                    masks[reachedId] |= bit;
                }
            }
        }

        return masks;
    }

    /// <summary>Builds the graph of a map.</summary>
    /// <param name="regionMap">The regions and chokepoints of the map.</param>
    /// <param name="getTerrain">Returns the terrain at one valid column and row.</param>
    /// <returns>The completed graph.</returns>
    public static RegionGraph Create(RegionMap regionMap, Func<int, int, TerrainAttribute> getTerrain)
    {
        ArgumentNullException.ThrowIfNull(regionMap);
        ArgumentNullException.ThrowIfNull(getTerrain);

        var masks = new Dictionary<(int First, int Second), int>();
        var crossings = new Dictionary<(int First, int Second), Point>();
        AddChokepointEdges(regionMap, masks, crossings);
        AddTerrainEdges(regionMap, getTerrain, HovercraftMovementMask, WaterEdgeMask, masks, crossings);
        AddTerrainEdges(regionMap, getTerrain, InfantryMovementMask, InfantryEdgeMask, masks, crossings);

        return new RegionGraph(
            regionMap,
            CalculateNearestRegionIds(regionMap),
            CreateAdjacency(regionMap.Regions.Count, masks, crossings));
    }

    /// <summary>Adds one ground edge per pair of regions that share a chokepoint.</summary>
    /// <param name="regionMap">The regions and chokepoints of the map.</param>
    /// <param name="masks">The edge masks per region pair.</param>
    /// <param name="crossings">The crossing tile per region pair; the widest chokepoint wins.</param>
    private static void AddChokepointEdges(
        RegionMap regionMap,
        Dictionary<(int First, int Second), int> masks,
        Dictionary<(int First, int Second), Point> crossings)
    {
        foreach (Chokepoint chokepoint in regionMap.Chokepoints.OrderByDescending(chokepoint => chokepoint.Width))
        {
            (int, int) pair = (chokepoint.FirstRegionId, chokepoint.SecondRegionId);
            masks[pair] = masks.GetValueOrDefault(pair) | AllMovementMask;
            crossings.TryAdd(pair, chokepoint.CenterTile);
        }
    }

    /// <summary>Links all regions that touch one connected area of terrain outside the regions.</summary>
    /// <param name="regionMap">The regions of the map.</param>
    /// <param name="getTerrain">Returns the terrain at one valid column and row.</param>
    /// <param name="movementMask">The movement class that crosses the terrain.</param>
    /// <param name="edgeMask">The edge bit of that class.</param>
    /// <param name="masks">The edge masks per region pair.</param>
    /// <param name="crossings">The crossing tile per region pair; an existing one is kept.</param>
    private static void AddTerrainEdges(
        RegionMap regionMap,
        Func<int, int, TerrainAttribute> getTerrain,
        int movementMask,
        int edgeMask,
        Dictionary<(int First, int Second), int> masks,
        Dictionary<(int First, int Second), Point> crossings)
    {
        int width = regionMap.WidthInTiles;
        int height = regionMap.HeightInTiles;
        var visited = new bool[width * height];
        var area = new List<Point>();
        var touchedRegions = new SortedSet<int>();
        var queue = new Queue<Point>();

        bool IsAreaTile(Point tile) =>
            regionMap.GetRegionId(tile.X, tile.Y) == 0 &&
            AiTerrain.IsPassable(movementMask, getTerrain(tile.X, tile.Y));

        for (int row = 0; row < height; row++)
        {
            for (int column = 0; column < width; column++)
            {
                var start = new Point(column, row);
                if (visited[(row * width) + column] || !IsAreaTile(start))
                {
                    continue;
                }

                area.Clear();
                touchedRegions.Clear();
                visited[(row * width) + column] = true;
                queue.Enqueue(start);
                while (queue.TryDequeue(out Point tile))
                {
                    area.Add(tile);
                    foreach (Point offset in CardinalOffsets)
                    {
                        var neighbor = new Point(tile.X + offset.X, tile.Y + offset.Y);
                        if (neighbor.X < 0 || neighbor.Y < 0 || neighbor.X >= width || neighbor.Y >= height)
                        {
                            continue;
                        }

                        int regionId = regionMap.GetRegionId(neighbor.X, neighbor.Y);
                        int index = (neighbor.Y * width) + neighbor.X;
                        if (regionId > 0)
                        {
                            touchedRegions.Add(regionId);
                        }
                        else if (!visited[index] && IsAreaTile(neighbor))
                        {
                            visited[index] = true;
                            queue.Enqueue(neighbor);
                        }
                    }
                }

                LinkTouchedRegions(regionMap, area, touchedRegions.ToArray(), edgeMask, masks, crossings);
            }
        }
    }

    /// <summary>Adds an edge between every two regions that touch the same area.</summary>
    /// <param name="regionMap">The regions of the map.</param>
    /// <param name="area">The tiles of the area.</param>
    /// <param name="regionIds">The touched regions in ascending order.</param>
    /// <param name="edgeMask">The edge bit of the area's movement class.</param>
    /// <param name="masks">The edge masks per region pair.</param>
    /// <param name="crossings">The crossing tile per region pair; an existing one is kept.</param>
    private static void LinkTouchedRegions(
        RegionMap regionMap,
        List<Point> area,
        int[] regionIds,
        int edgeMask,
        Dictionary<(int First, int Second), int> masks,
        Dictionary<(int First, int Second), Point> crossings)
    {
        for (int first = 0; first < regionIds.Length; first++)
        {
            for (int second = first + 1; second < regionIds.Length; second++)
            {
                (int, int) pair = (regionIds[first], regionIds[second]);
                masks[pair] = masks.GetValueOrDefault(pair) | edgeMask;
                if (!crossings.ContainsKey(pair))
                {
                    crossings.Add(pair, FindCrossingTile(
                        area,
                        regionMap.Regions[pair.Item1 - 1].CenterTile,
                        regionMap.Regions[pair.Item2 - 1].CenterTile));
                }
            }
        }
    }

    /// <summary>Finds the area tile with the smallest sum of squared distances to two region centres.</summary>
    /// <param name="area">The tiles of the area in flood order.</param>
    /// <param name="firstCenter">The centre of the first region.</param>
    /// <param name="secondCenter">The centre of the second region.</param>
    /// <returns>The first tile with the smallest sum.</returns>
    private static Point FindCrossingTile(List<Point> area, Point firstCenter, Point secondCenter)
    {
        Point best = area[0];
        long bestCost = long.MaxValue;
        foreach (Point tile in area)
        {
            long cost = GetSquaredDistance(tile, firstCenter) + GetSquaredDistance(tile, secondCenter);
            if (cost < bestCost)
            {
                best = tile;
                bestCost = cost;
            }
        }

        return best;
    }

    /// <summary>Gets the squared distance between two tiles.</summary>
    /// <param name="first">The first tile.</param>
    /// <param name="second">The second tile.</param>
    /// <returns>The squared distance in tiles².</returns>
    private static long GetSquaredDistance(Point first, Point second)
    {
        long x = first.X - second.X;
        long y = first.Y - second.Y;
        return (x * x) + (y * y);
    }

    /// <summary>Assigns every tile the region reached first by a breadth-first search from all regions.</summary>
    /// <param name="regionMap">The regions of the map.</param>
    /// <returns>The row-major nearest region per tile, zero on a map without regions.</returns>
    private static int[] CalculateNearestRegionIds(RegionMap regionMap)
    {
        int width = regionMap.WidthInTiles;
        int height = regionMap.HeightInTiles;
        var nearest = new int[width * height];
        var queue = new Queue<Point>();
        for (int row = 0; row < height; row++)
        {
            for (int column = 0; column < width; column++)
            {
                int regionId = regionMap.GetRegionId(column, row);
                if (regionId > 0)
                {
                    nearest[(row * width) + column] = regionId;
                    queue.Enqueue(new Point(column, row));
                }
            }
        }

        while (queue.TryDequeue(out Point tile))
        {
            int regionId = nearest[(tile.Y * width) + tile.X];
            foreach (Point offset in CardinalOffsets)
            {
                int column = tile.X + offset.X;
                int row = tile.Y + offset.Y;
                if (column >= 0 && row >= 0 && column < width && row < height && nearest[(row * width) + column] == 0)
                {
                    nearest[(row * width) + column] = regionId;
                    queue.Enqueue(new Point(column, row));
                }
            }
        }

        return nearest;
    }

    /// <summary>Turns the edges per region pair into one sorted edge list per region.</summary>
    /// <param name="regionCount">The number of regions.</param>
    /// <param name="masks">The edge masks per region pair.</param>
    /// <param name="crossings">The crossing tile per region pair.</param>
    /// <returns>The edges indexed by region identifier; index zero stays empty.</returns>
    private static RegionEdge[][] CreateAdjacency(
        int regionCount,
        Dictionary<(int First, int Second), int> masks,
        Dictionary<(int First, int Second), Point> crossings)
    {
        var lists = new List<RegionEdge>[regionCount + 1];
        for (int regionId = 0; regionId <= regionCount; regionId++)
        {
            lists[regionId] = [];
        }

        foreach (((int first, int second), int mask) in masks)
        {
            Point crossing = crossings[(first, second)];
            lists[first].Add(new RegionEdge(second, mask, crossing));
            lists[second].Add(new RegionEdge(first, mask, crossing));
        }

        return lists
            .Select(edges => edges.OrderBy(edge => edge.NeighborRegionId).ToArray())
            .ToArray();
    }
}
