/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.BuildingPlacement.CampLayout;
using GameAi.BuildingPlacement.Common;
using GameCoreLib.Ai;
using GameCoreLib.Map.Analysis;
using Microsoft.Xna.Framework;

namespace GameAi.BuildingPlacement.Defense;

/// <summary>Finds reachable passages near a camp without depending on bot state.</summary>
public sealed class CampEntranceFinder
{
    private readonly RegionMap _regions;
    private readonly AiPathCostMap _trafficReach;
    private readonly DefenseTowerSiteOptions _options;

    /// <summary>Creates a finder for one terrain analysis and vehicle reachability map.</summary>
    /// <param name="regions">The analyzed terrain regions.</param>
    /// <param name="trafficReach">The reachable anchors of the camp's reference vehicle.</param>
    /// <param name="options">The bounded entrance-search options.</param>
    public CampEntranceFinder(
        RegionMap regions,
        AiPathCostMap trafficReach,
        DefenseTowerSiteOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(regions);
        ArgumentNullException.ThrowIfNull(trafficReach);
        _regions = regions;
        _trafficReach = trafficReach;
        _options = options ?? DefenseTowerSiteOptions.Default;
        _options.Validate();
    }

    /// <summary>Finds terrain passages and, when requested or necessary, open perimeter routes.</summary>
    /// <param name="headquartersAnchor">The headquarters anchor used as the camp center.</param>
    /// <param name="campLayout">The camp buildings whose bounds define the open-terrain perimeter.</param>
    /// <param name="includeOpenRoutes">Whether to also find open perimeter routes when terrain passages exist.</param>
    /// <returns>The reachable entrances in deterministic order.</returns>
    public IReadOnlyList<CampEntrance> Find(
        Point headquartersAnchor,
        IReadOnlyList<CampLayoutBuilding> campLayout,
        bool includeOpenRoutes = false)
    {
        ArgumentNullException.ThrowIfNull(campLayout);
        int region = _regions.GetRegionId(headquartersAnchor.X, headquartersAnchor.Y);
        if (region == 0)
        {
            return [];
        }

        var entrances = new List<CampEntrance>();
        foreach (Chokepoint choke in _regions.GetChokepoints(region))
        {
            Point? nearest = null;
            foreach (Point tile in choke.Tiles)
            {
                if (IsReachable(tile, headquartersAnchor) &&
                    (nearest is null || CompareDistance(tile, nearest.Value, choke.CenterTile) < 0))
                {
                    nearest = tile;
                }
            }
            if (nearest is not Point center)
            {
                continue;
            }

            Point first = FindFarthest(choke.Tiles, center);
            Point last = FindFarthest(choke.Tiles, first);
            Vector2 outward = Direction(headquartersAnchor, center);
            Vector2 across = first == last ? new Vector2(-outward.Y, outward.X) : Direction(first, last);
            var normal = new Vector2(across.Y, -across.X);
            if (Vector2.Dot(normal, outward) < 0)
            {
                normal = -normal;
            }

            entrances.Add(new CampEntrance(choke.Id, center, across, normal, choke.Tiles));
        }

        if (entrances.Count > 0 && !includeOpenRoutes)
        {
            return entrances.OrderBy(entrance => entrance.Id).ToArray();
        }

        if (campLayout.Count == 0)
        {
            return [];
        }

        Rectangle bounds = BuildingSiteChecker.GetBounds(campLayout[0].BuildingDefinitionId, campLayout[0].Anchor);
        for (int index = 1; index < campLayout.Count; index++)
        {
            CampLayoutBuilding building = campLayout[index];
            bounds = Rectangle.Union(bounds, BuildingSiteChecker.GetBounds(building.BuildingDefinitionId, building.Anchor));
        }
        (Point Center, Vector2 Outward)[] edges =
        [
            (new Point(bounds.Center.X, bounds.Top - 3), new Vector2(0, -1)),
            (new Point(bounds.Right + 3, bounds.Center.Y), new Vector2(1, 0)),
            (new Point(bounds.Center.X, bounds.Bottom + 3), new Vector2(0, 1)),
            (new Point(bounds.Left - 3, bounds.Center.Y), new Vector2(-1, 0)),
        ];
        for (int index = 0; index < edges.Length; index++)
        {
            (Point edgeCenter, Vector2 outward) = edges[index];
            var across = new Vector2(-outward.Y, outward.X);
            Point? center = null;
            for (int offset = -6; offset <= 6; offset++)
            {
                Point tile = new(
                    edgeCenter.X + (int)across.X * offset,
                    edgeCenter.Y + (int)across.Y * offset);
                Point outside = new(
                    tile.X + (int)outward.X * 3,
                    tile.Y + (int)outward.Y * 3);
                if (IsReachable(tile, headquartersAnchor) &&
                    (!includeOpenRoutes ||
                        IsReachable(outside, headquartersAnchor) &&
                        _regions.GetRegionId(outside.X, outside.Y) == region &&
                        entrances.All(entrance => GetSquaredDistance(entrance.Center, tile) >= 36)) &&
                    (center is null || CompareDistance(tile, center.Value, edgeCenter) < 0))
                {
                    center = tile;
                }
            }
            if (center is Point anchor)
            {
                entrances.Add(new CampEntrance(-index - 1, anchor, across, outward, [anchor]));
            }
        }

        return entrances;
    }

    /// <summary>Checks vehicle reachability and the entrance radius.</summary>
    private bool IsReachable(Point tile, Point headquartersAnchor) =>
        _trafficReach.GetCost(tile) is not null &&
        BuildingSiteChecker.GetChebyshevDistance(tile, headquartersAnchor) <= _options.EntranceRadiusInTiles;

    /// <summary>Compares distance to the origin, breaking ties by row and column.</summary>
    private static int CompareDistance(Point first, Point second, Point origin) =>
        (Vector2.DistanceSquared(first.ToVector2(), origin.ToVector2()), first.Y, first.X).CompareTo(
            (Vector2.DistanceSquared(second.ToVector2(), origin.ToVector2()), second.Y, second.X));

    /// <summary>Gets the squared distance between two tiles.</summary>
    private static int GetSquaredDistance(Point first, Point second)
    {
        int horizontal = first.X - second.X;
        int vertical = first.Y - second.Y;
        return horizontal * horizontal + vertical * vertical;
    }

    /// <summary>Finds the farthest tile, keeping the first tile when distances tie.</summary>
    private static Point FindFarthest(IReadOnlyList<Point> tiles, Point origin)
    {
        Point selected = tiles[0];
        float bestDistance = Vector2.DistanceSquared(selected.ToVector2(), origin.ToVector2());
        for (int index = 1; index < tiles.Count; index++)
        {
            float distance = Vector2.DistanceSquared(tiles[index].ToVector2(), origin.ToVector2());
            if (distance > bestDistance)
            {
                selected = tiles[index];
                bestDistance = distance;
            }
        }
        return selected;
    }

    /// <summary>Returns a stable normalized direction, including coincident anchors.</summary>
    private static Vector2 Direction(Point from, Point to) =>
        from == to ? Vector2.UnitY : Vector2.Normalize(to.ToVector2() - from.ToVector2());
}
