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


using GameAi.AiBotArgon.Perception;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Combat;
using GameCoreLib.Map.Analysis;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Combat;

/// <summary>The way of a squad from the camp to its target: the staging point and the waypoints beyond it.</summary>
/// <remarks>
/// The route follows the ground path from the headquarters to the target, so that the staging point does not depend on
/// where the units stand. The staging point lies two tiles beyond the
/// first path tile outside the camp's terrain region, at the camp exit toward the target, and not on a traffic
/// lane; there the squad gathers and still covers the camp. When the path never leaves the camp's region, the
/// staging point lies 15 tiles along it. A camp exit is a narrow passage, and a squad of forty units gathering in it
/// closes it for everything else, so the staging point moves to open ground (<see cref="StagingClearanceInTiles"/>):
/// up to <see cref="StagingSearchInTiles"/> tiles farther along the path, or else back toward the camp, but not into
/// its inner part. A route across water stages on the own shore instead: at the last tile before the first one that
/// lies in no region, because water is an obstacle to ground vehicles; beyond it, the next land may be the enemy's.
/// The waypoints follow every 15 tiles, the last one next to the target.
/// The waypoint <see cref="AssemblyDistanceInTiles"/> before the end of the path is the assembly point, where the
/// whole squad gathers once more before it comes into the enemy's sight; when a known armed structure lies nearer
/// along the path, the assembly point moves back to <see cref="AssemblyDistanceInTiles"/> before that structure, so that
/// the squad gathers before its first contact also on the way to a target deep inside a camp.
/// <para>
/// Every tile within reach of a known armed structure costs <see cref="TowerStepPenalty"/> more per structure, so that
/// the path avoids towers where a moderate detour allows it and enters a camp on its weakly defended side. The armed
/// structures the path still passes outside the target's clear radius are <see cref="PassedTowers"/>.
/// </para>
/// <para>
/// The path ignores the fog, because the terrain is part of the map and a fog-respecting search would not cross
/// unexplored ground.
/// </para>
/// </remarks>
internal sealed class CombatRoute
{
    /// <summary>How far beyond the camp's region the staging point lies.</summary>
    private const int StagingDepthInTiles = 2;

    /// <summary>The distance to the nearest obstacle that a gathering squad needs near its staging point.</summary>
    /// <remarks>
    /// Six tiles in every direction leave room for forty units and a free lane past them. On MLTI_14 the staging point
    /// lay in a one-tile gap of a corridor seven tiles wide, where the gathering army blocked the vehicles that came
    /// back for repair for up to 15 min.
    /// </remarks>
    internal const int StagingClearanceInTiles = 6;

    /// <summary>How far along the path the staging point may move beyond the camp exit to reach open ground.</summary>
    private const int StagingSearchInTiles = 8;

    /// <summary>The distance from the headquarters within which the squad does not gather: the inner camp.</summary>
    private const int InnerCampRadiusInTiles = 12;

    /// <summary>The largest distance between two waypoints.</summary>
    internal const int WaypointSpacingInTiles = 15;

    /// <summary>How far before the target the assembly point lies: beyond the squad's awareness radius.</summary>
    internal const int AssemblyDistanceInTiles = SquadTargeting.AwarenessRadiusInTiles + 5;

    /// <summary>What a step onto a tile within reach of a known armed structure costs more, per structure: two tiles.</summary>
    internal const int TowerStepPenalty = 20;

    /// <summary>Limits the work spent on a single path search.</summary>
    private const int PathSearchBudget = 1 << 17;

    /// <summary>How far from the target a reachable tile is searched, for targets under buildings.</summary>
    private const int ReachSearchRadiusInTiles = 6;

    /// <summary>A known armed structure and how far it reaches.</summary>
    /// <param name="Structure">The structure.</param>
    /// <param name="Tile">Its tile.</param>
    /// <param name="RangeInTiles">The reach of its weapons, rounded up.</param>
    private sealed record Tower(RememberedStructure Structure, Point Tile, int RangeInTiles);

    /// <summary>Creates a route.</summary>
    private CombatRoute(Point target, Point staging, IReadOnlyList<Point> waypoints, int assemblyIndex,
        IReadOnlyList<RememberedStructure> passedTowers)
    {
        Target = target;
        Staging = staging;
        Waypoints = waypoints;
        AssemblyIndex = assemblyIndex;
        PassedTowers = passedTowers;
    }

    /// <summary>Gets the target tile the route was planned for.</summary>
    internal Point Target { get; }

    /// <summary>Gets the same route with the squad gathering at another tile.</summary>
    /// <param name="staging">The tile where the squad gathers instead.</param>
    /// <returns>The route with the same target and waypoints.</returns>
    internal CombatRoute WithStaging(Point staging) => new(Target, staging, Waypoints, AssemblyIndex, PassedTowers);

    /// <summary>Gets the tile at the camp exit where the squad gathers.</summary>
    internal Point Staging { get; }

    /// <summary>Gets the waypoints from the staging point to the target, the last one next to the target.</summary>
    internal IReadOnlyList<Point> Waypoints { get; }

    /// <summary>Gets the index of the assembly point among the waypoints, or -1 when the path is too short for one.</summary>
    internal int AssemblyIndex { get; }

    /// <summary>Gets the armed structures whose reach the path crosses outside the target's clear radius.</summary>
    internal IReadOnlyList<RememberedStructure> PassedTowers { get; }

    /// <summary>Plans the route from the headquarters to a target for the movement rules of a unit.</summary>
    /// <param name="world">The world view of the current decision.</param>
    /// <param name="definitionId">The unit definition whose movement rules apply.</param>
    /// <param name="start">The unit's tile, from which the reachable tiles are measured.</param>
    /// <param name="home">The headquarters tile; the path starts at the reachable tile nearest to it, or at the
    /// unit's tile when none lies within six tiles.</param>
    /// <param name="target">The target tile.</param>
    /// <param name="regions">The terrain regions of the map, or null when unknown.</param>
    /// <param name="campRegionId">The region of the camp, or zero when unknown.</param>
    /// <param name="isOnLane">Tells whether a tile lies on a traffic lane of the camp.</param>
    /// <param name="crossesWater">Whether the path crosses water, so that the squad stages on the own shore.</param>
    /// <param name="enemyStructures">The known enemy structures, whose armed ones the path avoids, or null.</param>
    /// <returns>The route, or null when the target cannot be reached on the ground.</returns>
    internal static CombatRoute? Plan(AiWorldView world, int definitionId, Point start, Point home, Point target,
        RegionMap? regions, int campRegionId, Func<Point, bool> isOnLane, bool crossesWater = false,
        IReadOnlyCollection<RememberedStructure>? enemyStructures = null)
    {
        AiSpatialQueries spatial = world.CreateSpatialQueries(ignoreFogOfWar: true);
        AiPathCostMap reach = spatial.FindPathCosts(definitionId, start, int.MaxValue);
        if (FindReachable(reach, world.MapView, target) is not Point end)
        {
            return null;
        }

        Point origin = FindReachable(reach, world.MapView, home) ?? start;
        Tower[] towers = FindTowers(enemyStructures);
        int[] danger = CreateDangerField(world.MapView, towers);
        int width = world.MapView.WidthInTiles;
        AiPathResult path = spatial.FindPath(definitionId, origin, end, PathSearchBudget,
            tile => danger[tile.Y * width + tile.X]);
        if (path.Status != AiSpatialQueryStatus.Reachable || path.Tiles.Count == 0)
        {
            return null;
        }

        IReadOnlyList<Point> tiles = path.Tiles;
        int exit = -1;
        bool isShore = false;
        for (int index = 0; index < tiles.Count && regions is not null && campRegionId > 0; index++)
        {
            int regionId = regions.GetRegionId(tiles[index].X, tiles[index].Y);
            if (regionId != campRegionId && (regionId != 0 || crossesWater))
            {
                exit = index;
                isShore = regionId == 0;
                break;
            }
        }

        int staging = Math.Min(tiles.Count - 1, exit < 0 ? WaypointSpacingInTiles
            : isShore ? Math.Max(0, exit - 1)
            : exit + StagingDepthInTiles);
        while (staging < tiles.Count - 1 && isOnLane(tiles[staging]))
        {
            staging++;
        }

        int assembly = Math.Min(tiles.Count - 1 - AssemblyDistanceInTiles, FindFirstContact(tiles, towers) - 1);
        if (regions is not null)
        {
            staging = FindOpenStaging(tiles, staging, assembly, origin, regions, isOnLane);
        }

        var waypoints = new List<Point>();
        for (int index = staging + WaypointSpacingInTiles; index < assembly; index += WaypointSpacingInTiles)
        {
            waypoints.Add(tiles[index]);
        }

        int assemblyIndex = -1;
        if (assembly > staging)
        {
            assemblyIndex = waypoints.Count;
            waypoints.Add(tiles[assembly]);
        }

        // A path shorter than the assembly distance has no assembly point, and its waypoints follow the staging point.
        for (int index = Math.Max(assembly, staging) + WaypointSpacingInTiles; index < tiles.Count - 1;
             index += WaypointSpacingInTiles)
        {
            waypoints.Add(tiles[index]);
        }

        waypoints.Add(tiles[^1]);
        return new CombatRoute(target, tiles[staging], waypoints, assemblyIndex, FindPassedTowers(tiles, towers, target));
    }

    /// <summary>Finds the armed structures among the known enemy structures, in the order of their identifiers.</summary>
    private static Tower[] FindTowers(IReadOnlyCollection<RememberedStructure>? structures)
    {
        var towers = new List<Tower>();
        foreach (RememberedStructure structure in (structures ?? []).OrderBy(structure => structure.Id))
        {
            if (CombatPower.Of(structure, againstAir: false) > 0 &&
                CombatDefinitionCatalog.TryGet(structure.DefinitionId, out CombatDefinition? combat))
            {
                int range = (combat.MaximumRangeInPixels + CombatDefinition.PixelsPerTile - 1) / CombatDefinition.PixelsPerTile;
                towers.Add(new Tower(structure, AiGeometry.GetTile(structure.Position), range));
            }
        }

        return [.. towers];
    }

    /// <summary>Adds up, for every tile, what a step onto it costs more because of the towers that reach it.</summary>
    /// <returns>The penalties, row by row.</returns>
    private static int[] CreateDangerField(AiMapView map, IReadOnlyList<Tower> towers)
    {
        var danger = new int[map.WidthInTiles * map.HeightInTiles];
        foreach (Tower tower in towers)
        {
            for (int y = Math.Max(0, tower.Tile.Y - tower.RangeInTiles);
                 y <= Math.Min(map.HeightInTiles - 1, tower.Tile.Y + tower.RangeInTiles); y++)
            {
                for (int x = Math.Max(0, tower.Tile.X - tower.RangeInTiles);
                     x <= Math.Min(map.WidthInTiles - 1, tower.Tile.X + tower.RangeInTiles); x++)
                {
                    if (SquadTargeting.SquaredDistance(new Point(x, y), tower.Tile) <= tower.RangeInTiles * tower.RangeInTiles)
                    {
                        danger[y * map.WidthInTiles + x] += TowerStepPenalty;
                    }
                }
            }
        }

        return danger;
    }

    /// <summary>Finds the first path tile within <see cref="AssemblyDistanceInTiles"/> of a tower.</summary>
    /// <returns>Its index, or the path's length when no tower lies near the path.</returns>
    private static int FindFirstContact(IReadOnlyList<Point> tiles, IReadOnlyList<Tower> towers)
    {
        const int radiusSquared = AssemblyDistanceInTiles * AssemblyDistanceInTiles;
        for (int index = 0; index < tiles.Count; index++)
        {
            foreach (Tower tower in towers)
            {
                if (SquadTargeting.SquaredDistance(tiles[index], tower.Tile) <= radiusSquared)
                {
                    return index;
                }
            }
        }

        return tiles.Count;
    }

    /// <summary>Finds the towers whose reach the path crosses, without those the squad clears at its target anyway.</summary>
    private static RememberedStructure[] FindPassedTowers(IReadOnlyList<Point> tiles, IReadOnlyList<Tower> towers,
        Point target)
    {
        const int clearRadiusSquared = Squad.ClearRadiusInTiles * Squad.ClearRadiusInTiles;
        return [.. towers
            .Where(tower => SquadTargeting.SquaredDistance(tower.Tile, target) > clearRadiusSquared &&
                tiles.Any(tile => SquadTargeting.SquaredDistance(tile, tower.Tile) <= tower.RangeInTiles * tower.RangeInTiles))
            .Select(tower => tower.Structure)];
    }

    /// <summary>Moves the staging point to open ground near it.</summary>
    /// <param name="tiles">The path from the camp to the target.</param>
    /// <param name="staging">The index of the staging point at the camp exit.</param>
    /// <param name="assembly">The index of the assembly point, before which the staging point stays.</param>
    /// <param name="origin">The path's first tile, next to the headquarters.</param>
    /// <param name="regions">The terrain regions of the map.</param>
    /// <param name="isOnLane">Tells whether a tile lies on a traffic lane of the camp.</param>
    /// <returns>
    /// The index itself when its ground is open; otherwise the first open tile off the lanes up to
    /// <see cref="StagingSearchInTiles"/> farther along the path, else the nearest one back toward the camp outside
    /// its inner part, else the index itself.
    /// </returns>
    private static int FindOpenStaging(IReadOnlyList<Point> tiles, int staging, int assembly, Point origin,
        RegionMap regions, Func<Point, bool> isOnLane)
    {
        if (IsOpen(regions, tiles[staging]))
        {
            return staging;
        }

        int last = Math.Min(staging + StagingSearchInTiles, Math.Min(assembly - 1, tiles.Count - 1));
        for (int index = staging + 1; index <= last; index++)
        {
            if (IsOpen(regions, tiles[index]) && !isOnLane(tiles[index]))
            {
                return index;
            }
        }

        for (int index = staging - 1; index >= 0; index--)
        {
            Point tile = tiles[index];
            if (Math.Max(Math.Abs(tile.X - origin.X), Math.Abs(tile.Y - origin.Y)) < InnerCampRadiusInTiles)
            {
                break;
            }

            if (IsOpen(regions, tile) && !isOnLane(tile))
            {
                return index;
            }
        }

        return staging;
    }

    /// <summary>Checks whether a tile lies on open ground.</summary>
    /// <param name="regions">The terrain regions of the map.</param>
    /// <param name="tile">The tile.</param>
    /// <returns>
    /// Whether a tile within two tiles of it lies at least <see cref="StagingClearanceInTiles"/> from every obstacle;
    /// a path hugs walls, so its own tile may lie close to one.
    /// </returns>
    private static bool IsOpen(RegionMap regions, Point tile)
    {
        for (int y = Math.Max(0, tile.Y - 2); y <= Math.Min(regions.HeightInTiles - 1, tile.Y + 2); y++)
        {
            for (int x = Math.Max(0, tile.X - 2); x <= Math.Min(regions.WidthInTiles - 1, tile.X + 2); x++)
            {
                if (regions.GetAltitude(x, y) >= StagingClearanceInTiles * RegionMap.AltitudePerTile)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Finds the reachable tile nearest to a target tile, searching outward ring by ring.</summary>
    /// <param name="reach">The path costs from the unit that should reach the tile.</param>
    /// <param name="map">The map of the current decision.</param>
    /// <param name="target">The tile, possibly under a building.</param>
    /// <returns>The nearest reachable tile within six tiles, or null.</returns>
    internal static Point? FindReachable(AiPathCostMap reach, AiMapView map, Point target)
    {
        for (int radius = 0; radius <= ReachSearchRadiusInTiles; radius++)
        {
            for (int deltaY = -radius; deltaY <= radius; deltaY++)
            {
                for (int deltaX = -radius; deltaX <= radius; deltaX++)
                {
                    var tile = new Point(target.X + deltaX, target.Y + deltaY);
                    if (Math.Max(Math.Abs(deltaX), Math.Abs(deltaY)) == radius && map.IsInside(tile.X, tile.Y) &&
                        reach.GetCost(tile) is not null)
                    {
                        return tile;
                    }
                }
            }
        }

        return null;
    }
}
