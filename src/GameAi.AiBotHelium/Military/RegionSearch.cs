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

using GameAi.AiBotHelium.Knowledge;

namespace GameAi.AiBotHelium.Military;

/// <summary>A region a search found, and the movement bits every edge on the way to it carries.</summary>
/// <param name="RegionId">The found region.</param>
/// <param name="PathMask">The movement bits of the way: 7 ANDed with the masks of all edges on it.</param>
internal readonly record struct RegionSearchResult(int RegionId, int PathMask);

/// <summary>Searches breadth-first for the nearest qualifying region.</summary>
/// <param name="regions">The region graph of the map.</param>
/// <param name="getEnemyDamage">Returns the enemy damage in one region, the damage sum of its hostile profile.</param>
/// <param name="random">The random source that breaks ties.</param>
internal sealed class RegionSearch(RegionGraph regions, Func<int, int> getEnemyDamage, Random random)
{
    /// <summary>Exclusive upper bound on the random draw.</summary>
    private const int RandomRange = 1024;

    /// <summary>A neighbour joins before an equal one when the random value exceeds this.</summary>
    private const int RandomThreshold = 512;

    /// <summary>Finds the nearest region that qualifies.</summary>
    /// <param name="startRegionId">The region the search starts in.</param>
    /// <param name="movementMask">The movement bits of the travelling units.</param>
    /// <param name="qualifies">Returns whether a region ends the search.</param>
    /// <returns>The found region, or null when none is reachable.</returns>
    public RegionSearchResult? Find(int startRegionId, int movementMask, Func<int, bool> qualifies)
    {
        ArgumentNullException.ThrowIfNull(qualifies);

        if (startRegionId <= 0 || startRegionId > regions.RegionCount)
        {
            return null;
        }

        if (qualifies(startRegionId))
        {
            return new RegionSearchResult(startRegionId, RegionGraph.AllMovementMask);
        }

        var pathMasks = new int[regions.RegionCount + 1];
        var queue = new Queue<int>();
        pathMasks[startRegionId] = RegionGraph.AllMovementMask;
        queue.Enqueue(startRegionId);
        var level = new List<(int RegionId, int Damage)>();
        while (queue.TryDequeue(out int current))
        {
            level.Clear();
            foreach (RegionEdge edge in regions.GetEdges(current))
            {
                int neighborId = edge.NeighborRegionId;
                int pathMask = edge.MovementMask & pathMasks[current];
                if (pathMasks[neighborId] != 0 || (pathMask & movementMask) == 0)
                {
                    continue;
                }

                if (qualifies(neighborId))
                {
                    return new RegionSearchResult(neighborId, pathMask);
                }

                pathMasks[neighborId] = pathMask;
                Insert(level, neighborId, GetNeighbourhoodDamage(neighborId));
            }

            foreach ((int regionId, _) in level)
            {
                queue.Enqueue(regionId);
            }
        }

        return null;
    }

    /// <summary>Gets the enemy damage in a region and its immediate neighbors.</summary>
    /// <param name="regionId">The region identifier.</param>
    /// <returns>The summed damage of the hostile profiles.</returns>
    public int GetNeighbourhoodDamage(int regionId)
    {
        int damage = getEnemyDamage(regionId);
        foreach (RegionEdge edge in regions.GetEdges(regionId))
        {
            damage += getEnemyDamage(edge.NeighborRegionId);
        }

        return damage;
    }

    /// <summary>Inserts a region into the neighbours of one region, the most enemy damage first.</summary>
    /// <param name="level">The neighbours found so far, ordered.</param>
    /// <param name="regionId">The new neighbour.</param>
    /// <param name="damage">The enemy damage around the new neighbour.</param>
    private void Insert(List<(int RegionId, int Damage)> level, int regionId, int damage)
    {
        int index = 0;
        while (index < level.Count &&
            !(level[index].Damage < damage || level[index].Damage == damage && random.Next(RandomRange) > RandomThreshold))
        {
            index++;
        }

        level.Insert(index, (regionId, damage));
    }
}
