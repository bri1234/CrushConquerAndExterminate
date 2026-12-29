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

using GameCoreLib.Ai;
using GameCoreLib.Map.Analysis;
using GameCoreLib.Multiplayer;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Perception;

/// <summary>Remembers when each part of every terrain region was last seen.</summary>
/// <remarks>
/// Checking every tile in every decision would cost too much, so each region is represented by up to
/// <see cref="SamplesPerRegion"/> sample tiles: its center, then repeatedly the region tile farthest from
/// the samples chosen so far, which spreads them over the whole region. A region counts as seen as long
/// ago as its least recently seen sample, so a scout that looked into one corner of a large region does
/// not make the rest of it look known.
/// </remarks>
public sealed class ExplorationMap
{
    /// <summary>The largest number of sample tiles per region.</summary>
    public const int SamplesPerRegion = 8;

    /// <summary>The sample tiles of region <c>n</c> at index <c>n - 1</c>.</summary>
    private readonly Point[][] _samples;

    /// <summary>The last tick each sample was visible, or null while it never was.</summary>
    private readonly int?[][] _lastSeenTicks;

    /// <summary>Chooses the sample tiles of every region.</summary>
    /// <param name="regions">The terrain regions of the map.</param>
    internal ExplorationMap(RegionMap regions)
    {
        ArgumentNullException.ThrowIfNull(regions);
        var tilesByRegion = new List<Point>[regions.Regions.Count];
        for (int index = 0; index < tilesByRegion.Length; index++)
        {
            tilesByRegion[index] = [];
        }

        for (int row = 0; row < regions.HeightInTiles; row++)
        {
            for (int column = 0; column < regions.WidthInTiles; column++)
            {
                int regionId = regions.GetRegionId(column, row);
                if (regionId > 0)
                {
                    tilesByRegion[regionId - 1].Add(new Point(column, row));
                }
            }
        }

        _samples = regions.Regions
            .Select(region => ChooseSamples(region.CenterTile, tilesByRegion[region.Id - 1]))
            .ToArray();
        _lastSeenTicks = _samples.Select(samples => new int?[samples.Length]).ToArray();
    }

    /// <summary>Gets the number of regions.</summary>
    public int RegionCount => _samples.Length;

    /// <summary>Gets the sample tiles of one region, its center first.</summary>
    /// <param name="regionId">The positive region identifier.</param>
    /// <returns>The sample tiles.</returns>
    public IReadOnlyList<Point> GetSamples(int regionId) => _samples[GetIndex(regionId)];

    /// <summary>Gets the last tick one sample tile of a region was visible.</summary>
    /// <param name="regionId">The positive region identifier.</param>
    /// <param name="sampleIndex">The index of the sample in <see cref="GetSamples"/>.</param>
    /// <returns>The tick, or null when the sample was never visible.</returns>
    public int? GetLastSeenTick(int regionId, int sampleIndex) => _lastSeenTicks[GetIndex(regionId)][sampleIndex];

    /// <summary>Gets how long ago a whole region was seen: the last tick of its least recently seen sample.</summary>
    /// <param name="regionId">The positive region identifier.</param>
    /// <returns>The tick, or null when a sample of the region was never visible.</returns>
    public int? GetLastSeenTick(int regionId)
    {
        int oldest = int.MaxValue;
        foreach (int? tick in _lastSeenTicks[GetIndex(regionId)])
        {
            if (tick is not int seen)
            {
                return null;
            }

            oldest = Math.Min(oldest, seen);
        }

        return oldest;
    }

    /// <summary>Records which sample tiles are visible in this decision.</summary>
    /// <param name="map">The terrain and visibility view of this decision, which is not retained.</param>
    /// <param name="tick">The tick of the decision.</param>
    internal void Update(AiMapView map, int tick)
    {
        for (int index = 0; index < _samples.Length; index++)
        {
            Point[] samples = _samples[index];
            for (int sample = 0; sample < samples.Length; sample++)
            {
                if (map.GetVisibility(samples[sample].X, samples[sample].Y) == FogOfWarTileState.Visible)
                {
                    _lastSeenTicks[index][sample] = tick;
                }
            }
        }
    }

    /// <summary>Chooses the center and then repeatedly the tile farthest from all samples chosen so far.</summary>
    /// <param name="center">The region tile farthest from any obstacle.</param>
    /// <param name="tiles">Every tile of the region in row-major order.</param>
    /// <returns>Up to <see cref="SamplesPerRegion"/> distinct tiles, the center first.</returns>
    private static Point[] ChooseSamples(Point center, List<Point> tiles)
    {
        var samples = new List<Point> { center };
        int[] distances = tiles.Select(tile => SquaredDistance(tile, center)).ToArray();
        while (samples.Count < SamplesPerRegion)
        {
            int farthest = 0;
            for (int index = 1; index < distances.Length; index++)
            {
                if (distances[index] > distances[farthest])
                {
                    farthest = index;
                }
            }

            if (distances.Length == 0 || distances[farthest] == 0)
            {
                break;
            }

            Point sample = tiles[farthest];
            samples.Add(sample);
            for (int index = 0; index < distances.Length; index++)
            {
                distances[index] = Math.Min(distances[index], SquaredDistance(tiles[index], sample));
            }
        }

        return [.. samples];
    }

    /// <summary>Gets the squared distance between two tiles.</summary>
    private static int SquaredDistance(Point first, Point second)
    {
        int deltaX = first.X - second.X;
        int deltaY = first.Y - second.Y;
        return deltaX * deltaX + deltaY * deltaY;
    }

    /// <summary>Converts a region identifier into an array index.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The region does not exist.</exception>
    private int GetIndex(int regionId) => (uint)(regionId - 1) < (uint)_samples.Length
        ? regionId - 1
        : throw new ArgumentOutOfRangeException(nameof(regionId), $"Region {regionId} does not exist.");
}
