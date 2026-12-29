/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Production;

namespace GameCoreLib.Ai;

/// <summary>Searches routes and bounded costs over the known map.</summary>
internal sealed class AiPathfinder(AiSpatialKnowledge knowledge)
{
    /// <summary>Counts path searches on this thread for synchronous simulation benchmarks.</summary>
    [field: ThreadStatic]
    public static long PathSearches { get; private set; }

    private const int OrthogonalStepCost = 10;
    private const int DiagonalStepCost = 14;
    private static readonly Point[] NeighbourOffsets =
    [
        new(-1, -1), new(0, -1), new(1, -1),
        new(-1, 0),              new(1, 0),
        new(-1, 1),  new(0, 1),  new(1, 1),
    ];

    /// <summary>The costs of a search whose start is unusable, shared because a cost map never changes its grid.</summary>
    private int[]? _unreachedCosts;

    /// <summary>The cost grid of the searches to targets, reused because these searches never hand their grid out.</summary>
    /// <remarks>A grid of the largest maps lies on the large object heap, where one per search filled it quickly.</remarks>
    [ThreadStatic]
    private static int[]? t_targetSearchCosts;

    /// <summary>
    /// Searches for a route through explored terrain and legally known static obstacles.
    /// </summary>
    /// <param name="unitDefinitionId">The stable unit-definition identifier.</param>
    /// <param name="start">The starting anchor tile.</param>
    /// <param name="target">The requested target anchor tile.</param>
    /// <param name="maximumExpandedNodes">The positive deterministic work budget.</param>
    /// <returns>The route status and its octile movement cost when reachable.</returns>
    public AiPathQueryResult FindPathCost(
        int unitDefinitionId,
        Point start,
        Point target,
        int maximumExpandedNodes = 4096)
    {
        AiPathResult result = FindPath(
            unitDefinitionId,
            start,
            target,
            maximumExpandedNodes, includeRoute: false);
        return new AiPathQueryResult(result.Status, result.Cost);
    }

    /// <summary>
    /// Searches for a complete route through explored terrain and legally known static obstacles.
    /// </summary>
    /// <param name="unitDefinitionId">The stable unit-definition identifier.</param>
    /// <param name="start">The starting anchor tile.</param>
    /// <param name="target">The requested target anchor tile.</param>
    /// <param name="maximumExpandedNodes">The positive deterministic work budget.</param>
    /// <param name="stepPenalty">
    /// What entering a tile costs beyond the movement, never negative, or null for nothing.
    /// </param>
    /// <param name="includeRoute">Whether to retain predecessors and reconstruct the route.</param>
    /// <returns>The route status, cost, and complete tile sequence when reachable.</returns>
    public AiPathResult FindPath(
        int unitDefinitionId,
        Point start,
        Point target,
        int maximumExpandedNodes = 4096,
        Func<Point, int>? stepPenalty = null,
        bool includeRoute = true)
    {
        PathSearches++;
        knowledge.DecisionScope.EnsureActive();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumExpandedNodes);
        if (!UnitDefinitionCatalog.TryGet(unitDefinitionId, out UnitDefinition? definition) ||
            !knowledge.IsTerrainPassable(definition, start) ||
            !knowledge.IsTerrainPassable(definition, target) ||
            knowledge.IsKnownBlocked(definition, start) ||
            knowledge.IsKnownBlocked(definition, target))
        {
            return new AiPathResult(AiSpatialQueryStatus.Unreachable, null, []);
        }

        bool visibilityMatters = definition.MovementType != UnitMovementType.Air;
        if (visibilityMatters &&
            (!knowledge.IsFootprintExplored(definition, start) || !knowledge.IsFootprintExplored(definition, target)))
        {
            return new AiPathResult(AiSpatialQueryStatus.Unknown, null, []);
        }

        byte[] states = knowledge.GetAnchorStates(definition);
        byte required = visibilityMatters ? (byte)(AiSpatialKnowledge.UsableAnchor | AiSpatialKnowledge.ExploredAnchor) : AiSpatialKnowledge.UsableAnchor;
        int width = knowledge.State.Map.WidthInTiles;
        long cellCount = (long)width * knowledge.State.Map.HeightInTiles;
        var costs = new Dictionary<Point, int> { [start] = 0 };
        var predecessors = includeRoute ? new Dictionary<Point, Point>() : null;

        // The priority orders by estimated cost, then row, then column, as one number.
        var frontier = new PriorityQueue<(Point Cell, int Cost), long>();
        frontier.Enqueue((start, 0), GetHeuristic(start, target) * cellCount + start.Y * width + start.X);
        bool touchedUnknown = false;
        int expandedNodes = 0;
        while (frontier.TryDequeue(out (Point Cell, int Cost) entry, out _))
        {
            Point current = entry.Cell;
            int currentCost = entry.Cost;
            if (costs[current] != currentCost)
            {
                continue;
            }

            if (current == target)
            {
                return new AiPathResult(
                    AiSpatialQueryStatus.Reachable,
                    currentCost,
                    predecessors is null ? [] : ReconstructPath(predecessors, current));
            }

            if (expandedNodes++ >= maximumExpandedNodes)
            {
                return new AiPathResult(AiSpatialQueryStatus.BudgetExceeded, null, []);
            }

            foreach (Point offset in NeighbourOffsets)
            {
                var next = new Point(current.X + offset.X, current.Y + offset.Y);
                byte state = knowledge.GetAnchorState(states, definition, next);
                if ((state & AiSpatialKnowledge.UsableAnchor) == 0)
                {
                    continue;
                }

                if (visibilityMatters && (state & AiSpatialKnowledge.ExploredAnchor) == 0)
                {
                    touchedUnknown = true;
                    continue;
                }

                if (!knowledge.CanTraverse(states, definition, required, current, offset))
                {
                    continue;
                }

                int stepCost = offset.X == 0 || offset.Y == 0
                    ? OrthogonalStepCost
                    : DiagonalStepCost;
                int nextCost = checked(currentCost + stepCost + (stepPenalty?.Invoke(next) ?? 0));
                if (costs.TryGetValue(next, out int previousCost) && previousCost <= nextCost)
                {
                    continue;
                }

                costs[next] = nextCost;
                if (predecessors is not null)
                {
                    predecessors[next] = current;
                }

                frontier.Enqueue(
                    (next, nextCost),
                    checked(nextCost + GetHeuristic(next, target)) * cellCount + next.Y * width + next.X);
            }
        }

        return new AiPathResult(
            touchedUnknown ? AiSpatialQueryStatus.Unknown : AiSpatialQueryStatus.Unreachable,
            null,
            []);
    }

    /// <summary>
    /// Calculates the cheapest known route cost from one start anchor to every anchor within a
    /// cost limit.
    /// </summary>
    /// <remarks>
    /// This applies exactly the movement rules of <see cref="FindPath"/>, but expands in all
    /// directions instead of towards one target. A planner comparing many destinations from the
    /// same start therefore pays for one search instead of one search per destination.
    /// </remarks>
    /// <param name="unitDefinitionId">The stable unit-definition identifier.</param>
    /// <param name="start">The starting anchor tile.</param>
    /// <param name="maximumCost">The inclusive cost limit in path-cost units.</param>
    /// <returns>The costs of all reached anchors; empty when the start itself is unusable.</returns>
    public AiPathCostMap FindPathCosts(int unitDefinitionId, Point start, int maximumCost)
    {
        knowledge.DecisionScope.EnsureActive();
        ArgumentOutOfRangeException.ThrowIfNegative(maximumCost);
        int[] costs = SearchPathCosts(unitDefinitionId, start, maximumCost, targets: null, grid: null);
        return new AiPathCostMap(knowledge.State.Map.WidthInTiles, knowledge.State.Map.HeightInTiles, start, maximumCost, costs);
    }

    /// <summary>
    /// Calculates the cheapest known route cost from one start anchor to each of some target anchors within a cost
    /// limit.
    /// </summary>
    /// <remarks>
    /// The search is the one of <see cref="FindPathCosts(int, Point, int)"/>, and every target gets the cost the cost
    /// map would report for it. The search stops once the cost of every target is final, so a few nearby targets cost
    /// a fraction of a search over the whole cost limit.
    /// </remarks>
    /// <param name="unitDefinitionId">The stable unit-definition identifier.</param>
    /// <param name="start">The starting anchor tile.</param>
    /// <param name="maximumCost">The inclusive cost limit in path-cost units.</param>
    /// <param name="targets">The anchors whose costs are wanted; they may lie outside the map.</param>
    /// <returns>The cost of every target in the given order, or null where it is not reached within the limit.</returns>
    public int?[] FindPathCosts(int unitDefinitionId, Point start, int maximumCost, IReadOnlyList<Point> targets)
    {
        knowledge.DecisionScope.EnsureActive();
        ArgumentOutOfRangeException.ThrowIfNegative(maximumCost);
        ArgumentNullException.ThrowIfNull(targets);
        int width = knowledge.State.Map.WidthInTiles;
        var targetIndices = new HashSet<int>();
        foreach (Point target in targets)
        {
            if (knowledge.MapView.IsInside(target.X, target.Y))
            {
                targetIndices.Add(target.Y * width + target.X);
            }
        }

        var result = new int?[targets.Count];
        if (targetIndices.Count == 0)
        {
            return result;
        }

        int cellCount = checked(width * knowledge.State.Map.HeightInTiles);
        if (t_targetSearchCosts?.Length != cellCount)
        {
            t_targetSearchCosts = new int[cellCount];
        }

        int[] costs = SearchPathCosts(unitDefinitionId, start, maximumCost, targetIndices, t_targetSearchCosts);
        for (int index = 0; index < targets.Count; index++)
        {
            Point target = targets[index];
            int cost = knowledge.MapView.IsInside(target.X, target.Y)
                ? costs[target.Y * width + target.X]
                : AiPathCostMap.UnreachedCost;
            result[index] = cost == AiPathCostMap.UnreachedCost ? null : cost;
        }

        return result;
    }

    /// <summary>Runs the cost search of <see cref="FindPathCosts(int, Point, int)"/>.</summary>
    /// <param name="unitDefinitionId">The stable unit-definition identifier.</param>
    /// <param name="start">The starting anchor tile.</param>
    /// <param name="maximumCost">The inclusive cost limit in path-cost units.</param>
    /// <param name="targets">
    /// The row-major indices after whose final costs the search may stop, or null to search the whole cost limit.
    /// The set is emptied.
    /// </param>
    /// <param name="grid">The grid of one entry per tile the costs are written to, or null for a new one.</param>
    /// <returns>
    /// The row-major costs, <see cref="AiPathCostMap.UnreachedCost"/> where not reached, or a shared grid without any
    /// cost when the start is unusable.
    /// </returns>
    private int[] SearchPathCosts(int unitDefinitionId, Point start, int maximumCost, HashSet<int>? targets,
        int[]? grid)
    {
        PathSearches++;
        int width = knowledge.State.Map.WidthInTiles;
        int height = knowledge.State.Map.HeightInTiles;
        bool visibilityMatters = !UnitDefinitionCatalog.TryGet(unitDefinitionId, out UnitDefinition? definition) ||
            definition.MovementType != UnitMovementType.Air;
        if (definition is null ||
            !knowledge.IsTerrainPassable(definition, start) ||
            knowledge.IsKnownBlocked(definition, start) ||
            visibilityMatters && !knowledge.IsFootprintExplored(definition, start))
        {
            // Planners try many unusable starts around a building, so these share one grid.
            if (_unreachedCosts is null)
            {
                _unreachedCosts = new int[checked(width * height)];
                Array.Fill(_unreachedCosts, AiPathCostMap.UnreachedCost);
            }

            return _unreachedCosts;
        }

        int[] costs = grid ?? new int[checked(width * height)];
        Array.Fill(costs, AiPathCostMap.UnreachedCost);

        byte[] states = knowledge.GetAnchorStates(definition);
        byte required = visibilityMatters ? (byte)(AiSpatialKnowledge.UsableAnchor | AiSpatialKnowledge.ExploredAnchor) : AiSpatialKnowledge.UsableAnchor;

        // A bucket queue: a step costs 10 or 14, so the frontier never spans more than 15 consecutive costs, and the
        // bucket of a cost modulo 15 holds only anchors of that cost while it is processed. Every cost is final when
        // its anchor is taken, as with a priority queue; the order among anchors of one cost does not change any cost.
        var buckets = new List<int>[DiagonalStepCost + 1];
        for (int bucket = 0; bucket < buckets.Length; bucket++)
        {
            buckets[bucket] = [];
        }

        int startIndex = start.Y * width + start.X;
        costs[startIndex] = 0;
        buckets[0].Add(startIndex);
        int pending = 1;
        for (int currentCost = 0; pending > 0; currentCost++)
        {
            List<int> bucket = buckets[currentCost % buckets.Length];
            pending -= bucket.Count;
            foreach (int currentIndex in bucket)
            {
                if (costs[currentIndex] != currentCost)
                {
                    continue;
                }

                // A taken anchor's cost is final, so the search ends once every target is taken.
                if (targets is not null && targets.Remove(currentIndex) && targets.Count == 0)
                {
                    return costs;
                }

                var current = new Point(currentIndex % width, currentIndex / width);
                foreach (Point offset in NeighbourOffsets)
                {
                    var next = new Point(current.X + offset.X, current.Y + offset.Y);
                    if ((knowledge.GetAnchorState(states, definition, next) & required) != required ||
                        !knowledge.CanTraverse(states, definition, required, current, offset))
                    {
                        continue;
                    }

                    long nextCost = (long)currentCost + (offset.X == 0 || offset.Y == 0
                        ? OrthogonalStepCost
                        : DiagonalStepCost);
                    int index = next.Y * width + next.X;
                    if (nextCost > maximumCost ||
                        (costs[index] != AiPathCostMap.UnreachedCost && costs[index] <= nextCost))
                    {
                        continue;
                    }

                    costs[index] = (int)nextCost;
                    buckets[(int)(nextCost % buckets.Length)].Add(index);
                    pending++;
                }
            }

            bucket.Clear();
        }

        return costs;
    }

    /// <summary>Reconstructs the complete route from the A-star predecessor map.</summary>
    /// <param name="predecessors">The predecessor of every reached tile except the start.</param>
    /// <param name="target">The reached target tile.</param>
    /// <returns>The path including both start and target.</returns>
    private static IReadOnlyList<Point> ReconstructPath(
        IReadOnlyDictionary<Point, Point> predecessors,
        Point target)
    {
        var reversed = new List<Point> { target };
        Point current = target;
        while (predecessors.TryGetValue(current, out Point previous))
        {
            reversed.Add(previous);
            current = previous;
        }

        reversed.Reverse();
        return reversed;
    }

    /// <summary>Gets the octile lower-bound cost between two cells.</summary>
    /// <param name="from">The current cell.</param>
    /// <param name="target">The target cell.</param>
    /// <returns>The admissible movement cost.</returns>
    private static int GetHeuristic(Point from, Point target)
    {
        int horizontal = Math.Abs(target.X - from.X);
        int vertical = Math.Abs(target.Y - from.Y);
        int diagonal = Math.Min(horizontal, vertical);
        return checked(
            diagonal * DiagonalStepCost +
            (Math.Max(horizontal, vertical) - diagonal) * OrthogonalStepCost);
    }
}
