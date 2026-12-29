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
using GameCoreLib;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Scout;

/// <summary>What the scout route needs to know in one decision.</summary>
/// <param name="Tick">The tick of the decision.</param>
/// <param name="Scout">The scout's tile.</param>
/// <param name="Home">The own headquarters tile, or its planned anchor.</param>
/// <param name="MapSize">The map width and height in tiles.</param>
/// <param name="Starts">The enemy start positions with their status.</param>
/// <param name="Dangers">The tiles of armed enemies and of places where the scout was attacked.</param>
/// <param name="OilSources">The tile of every oil source.</param>
/// <param name="Exploration">When each part of every region was last seen, or null without regions.</param>
/// <param name="FindReachable">Finds a tile near a given tile that the scout can reach, or null.</param>
internal sealed record ScoutSituation(int Tick, Point Scout, Point Home, Point MapSize,
    IReadOnlyList<EnemyStartPosition> Starts, IReadOnlyList<Point> Dangers, IReadOnlyList<Point> OilSources,
    ExplorationMap? Exploration, Func<Point, Point?> FindReachable);

/// <summary>Chooses the scout's next target and remembers where it has already looked.</summary>
/// <remarks>
/// The order follows what Argon needs to know first: where the enemy started, how its camp looks now, where it
/// will expand next, and finally whatever part of the map was seen least recently. A target within
/// <see cref="SafeDistanceInTiles"/> of a known danger is skipped, and a target looked at in the last
/// <see cref="RevisitTicks"/> is not chosen again, so a target the scout could not reach does not block it.
/// </remarks>
internal sealed class ScoutRoute
{
    /// <summary>How long a looked-at target rests, and how often an enemy camp is looked at again: two minutes.</summary>
    internal const int RevisitTicks = 2 * 60 * GameRules.TicksPerSecond;

    /// <summary>The distance a target keeps from towers, armed enemies and places of attacks.</summary>
    internal const int SafeDistanceInTiles = 10;

    /// <summary>The radius around a camp within which an oil source belongs to that camp rather than an expansion.</summary>
    internal const int CampRadiusInTiles = 15;

    /// <summary>The step by which the vantage point of a camp moves away from the camp.</summary>
    private const int VantageStepInTiles = 2;

    /// <summary>The farthest a vantage point lies from the enemy start.</summary>
    private const int MaximumVantageDistanceInTiles = 40;

    /// <summary>The tick each enemy camp was last looked at, by player.</summary>
    private readonly Dictionary<int, int> _campChecks = [];

    /// <summary>The tick each target tile was last looked at or given up.</summary>
    private readonly Dictionary<Point, int> _lookedTiles = [];

    /// <summary>Chooses the next target.</summary>
    /// <param name="situation">What the scout knows in this decision.</param>
    /// <returns>The target, or null when nothing needs to be looked at right now.</returns>
    internal ScoutTarget? Choose(ScoutSituation situation) =>
        ChooseUnknownStart(situation) ?? ChooseCamp(situation) ?? ChooseExpansion(situation) ?? ChooseRegion(situation);

    /// <summary>Records that a target was looked at or given up.</summary>
    /// <param name="target">The target.</param>
    /// <param name="tick">The tick of the decision.</param>
    internal void MarkLooked(ScoutTarget target, int tick)
    {
        _lookedTiles[target.LookTile] = tick;
        if (target.PlayerId is int playerId)
        {
            _campChecks[playerId] = tick;
        }
    }

    /// <summary>Chooses the nearest enemy start nobody has seen yet.</summary>
    private ScoutTarget? ChooseUnknownStart(ScoutSituation situation)
    {
        foreach (EnemyStartPosition start in situation.Starts
                     .Where(start => start.Status == StartPositionStatus.Unknown)
                     .OrderBy(start => SquaredDistance(start.Tile, situation.Scout))
                     .ThenBy(start => start.PlayerId))
        {
            if (IsCandidate(start.Tile, situation) && situation.FindReachable(start.Tile) is Point tile)
            {
                return new ScoutTarget(ScoutTargetKind.EnemyStart, tile, start.Tile, start.PlayerId);
            }
        }

        return null;
    }

    /// <summary>Chooses the nearest occupied enemy start whose camp was not looked at for two minutes.</summary>
    private ScoutTarget? ChooseCamp(ScoutSituation situation)
    {
        foreach (EnemyStartPosition start in situation.Starts
                     .Where(start => start.Status == StartPositionStatus.Occupied)
                     .OrderBy(start => SquaredDistance(start.Tile, situation.Scout))
                     .ThenBy(start => start.PlayerId))
        {
            if (_campChecks.TryGetValue(start.PlayerId, out int checkedTick) &&
                situation.Tick - checkedTick < RevisitTicks)
            {
                continue;
            }

            if (FindVantage(start.Tile, situation) is Point vantage && situation.FindReachable(vantage) is Point tile)
            {
                return new ScoutTarget(ScoutTargetKind.EnemyCamp, tile, vantage, start.PlayerId);
            }
        }

        return null;
    }

    /// <summary>Chooses the free oil source nearest to an occupied enemy start that lies closer to it than to home.</summary>
    private ScoutTarget? ChooseExpansion(ScoutSituation situation)
    {
        Point[] occupied = [.. situation.Starts
            .Where(start => start.Status == StartPositionStatus.Occupied)
            .Select(start => start.Tile)];
        if (occupied.Length == 0)
        {
            return null;
        }

        const int campRadiusSquared = CampRadiusInTiles * CampRadiusInTiles;
        var expansions = situation.OilSources
            .Where(tile => SquaredDistance(tile, situation.Home) > campRadiusSquared &&
                situation.Starts.All(start => SquaredDistance(tile, start.Tile) > campRadiusSquared))
            .Select(tile => (Tile: tile, EnemyDistance: occupied.Min(start => SquaredDistance(tile, start))))
            .Where(source => source.EnemyDistance < SquaredDistance(source.Tile, situation.Home))
            .OrderBy(source => source.EnemyDistance)
            .ThenBy(source => source.Tile.Y)
            .ThenBy(source => source.Tile.X);
        foreach ((Point oil, _) in expansions)
        {
            if (IsCandidate(oil, situation) && situation.FindReachable(oil) is Point tile)
            {
                return new ScoutTarget(ScoutTargetKind.Expansion, tile, oil);
            }
        }

        return null;
    }

    /// <summary>
    /// Chooses the least recently seen sample of the least recently seen region, the nearest one among equals.
    /// </summary>
    private ScoutTarget? ChooseRegion(ScoutSituation situation)
    {
        if (situation.Exploration is not { } exploration)
        {
            return null;
        }

        IEnumerable<int> regionIds = Enumerable.Range(1, exploration.RegionCount)
            .OrderBy(regionId => exploration.GetLastSeenTick(regionId) ?? -1)
            .ThenBy(regionId => SquaredDistance(exploration.GetSamples(regionId)[0], situation.Scout))
            .ThenBy(regionId => regionId);
        foreach (int regionId in regionIds)
        {
            IReadOnlyList<Point> samples = exploration.GetSamples(regionId);
            IEnumerable<int> sampleIndices = Enumerable.Range(0, samples.Count)
                .OrderBy(index => exploration.GetLastSeenTick(regionId, index) ?? -1)
                .ThenBy(index => SquaredDistance(samples[index], situation.Scout))
                .ThenBy(index => index);
            foreach (int index in sampleIndices)
            {
                bool wasSeenRecently = exploration.GetLastSeenTick(regionId, index) is int seen &&
                    situation.Tick - seen < RevisitTicks;
                if (!wasSeenRecently && IsCandidate(samples[index], situation) &&
                    situation.FindReachable(samples[index]) is Point tile)
                {
                    return new ScoutTarget(ScoutTargetKind.Region, tile, samples[index]);
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Finds the point closest to an enemy start, on the line toward home, that keeps its distance from every
    /// known danger.
    /// </summary>
    private static Point? FindVantage(Point start, ScoutSituation situation)
    {
        double deltaX = situation.Home.X - start.X;
        double deltaY = situation.Home.Y - start.Y;
        double length = Math.Max(1, Math.Sqrt(deltaX * deltaX + deltaY * deltaY));
        for (int distance = 0; distance <= MaximumVantageDistanceInTiles; distance += VantageStepInTiles)
        {
            var point = new Point(start.X + (int)Math.Round(deltaX * distance / length),
                start.Y + (int)Math.Round(deltaY * distance / length));
            if ((uint)point.X < (uint)situation.MapSize.X && (uint)point.Y < (uint)situation.MapSize.Y &&
                IsSafe(point, situation.Dangers))
            {
                return point;
            }
        }

        return null;
    }

    /// <summary>Checks that a target tile is safe and was not looked at recently.</summary>
    private bool IsCandidate(Point tile, ScoutSituation situation) =>
        IsSafe(tile, situation.Dangers) &&
        !(_lookedTiles.TryGetValue(tile, out int lookedTick) && situation.Tick - lookedTick < RevisitTicks);

    /// <summary>Checks that a tile keeps <see cref="SafeDistanceInTiles"/> from every danger.</summary>
    internal static bool IsSafe(Point tile, IReadOnlyList<Point> dangers) =>
        dangers.All(danger => SquaredDistance(tile, danger) > SafeDistanceInTiles * SafeDistanceInTiles);

    /// <summary>Gets the squared distance between two tiles.</summary>
    private static int SquaredDistance(Point first, Point second)
    {
        int deltaX = first.X - second.X;
        int deltaY = first.Y - second.Y;
        return deltaX * deltaX + deltaY * deltaY;
    }
}
