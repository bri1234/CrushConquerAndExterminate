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

using GameCoreLib.Entity;
using GameCoreLib.Production;

namespace GameCoreLib.Navigation;

/// <summary>
/// Implements deterministic eight-direction best-first grid search with a selectable heuristic.
/// </summary>
internal abstract class BestFirstUnitPathfinder : IUnitPathfinder
{
    private readonly UnitNavigationMap _navigationMap;

    /// <summary>
    /// Creates a pathfinder over shared navigation rules.
    /// </summary>
    /// <param name="navigationMap">The shared terrain and obstacle rules.</param>
    protected BestFirstUnitPathfinder(UnitNavigationMap navigationMap)
    {
        ArgumentNullException.ThrowIfNull(navigationMap);
        _navigationMap = navigationMap;
    }

    /// <summary>
    /// Finds a route from the unit position to the requested cell or its nearest reachable alternative.
    /// </summary>
    /// <param name="unit">The moving unit.</param>
    /// <param name="requestedTarget">The requested target anchor.</param>
    /// <param name="dynamicObstacles">Optional cells occupied by classified mobile obstacles.</param>
    /// <param name="congestionCosts">Optional additional costs derived from current traffic.</param>
    /// <returns>World-space tile anchors after the start position.</returns>
    public IReadOnlyList<FixedVector2> FindPath(
        MobileEntity unit,
        Point requestedTarget,
        IReadOnlyDictionary<Point, NavigationMoveType>? dynamicObstacles = null,
        IReadOnlyDictionary<Point, int>? congestionCosts = null)
    {
        ArgumentNullException.ThrowIfNull(unit);
        UnitDefinition definition = UnitDefinitionCatalog.Get(unit.DefinitionId);
        PlayerThreatMap threatMap = _navigationMap.GetThreatMap(unit.OwnerId);
        NavigationTraversalProfile traversalProfile = NavigationTraversalProfileResolver.Create(
            unit,
            definition);
        Point start = UnitNavigationGrid.GetCell(unit.Position);
        Point target = new(
            Math.Clamp(requestedTarget.X, 0, _navigationMap.WidthInTiles - 1),
            Math.Clamp(requestedTarget.Y, 0, _navigationMap.HeightInTiles - 1));
        int width = _navigationMap.WidthInTiles;
        if ((uint)start.X >= (uint)width || (uint)start.Y >= (uint)_navigationMap.HeightInTiles)
        {
            throw new InvalidOperationException(
                $"Unit {unit.Id} stands outside the navigation map at cell {start}.");
        }

        SearchBuffers search = SearchBuffers.Begin(width * _navigationMap.HeightInTiles);
        PriorityQueue<SearchNode, (int Estimate, int Cost, int Row, int Column)> frontier = search.Frontier;
        search.Visit(GetIndex(start, width), 0, -1);
        frontier.Enqueue(
            new SearchNode(start, 0),
            (GetHeuristic(start, target), 0, start.Y, start.X));
        Point best = start;
        long bestDistance = GetSquaredDistance(start, target);
        bool exactTargetIsPassable = _navigationMap.EvaluateAnchor(
            definition,
            target,
            traversalProfile,
            dynamicObstacles) <= traversalProfile.MaximumMoveType;

        while (frontier.TryDequeue(out SearchNode node, out _))
        {
            Point current = node.Cell;
            int currentIndex = GetIndex(current, width);
            if (node.Cost != search.GetCost(currentIndex))
            {
                continue;
            }

            long distance = GetSquaredDistance(current, target);
            if (distance < bestDistance ||
                (distance == bestDistance && CompareCells(current, best) < 0))
            {
                best = current;
                bestDistance = distance;
            }

            if (exactTargetIsPassable && current == target)
            {
                best = target;
                break;
            }

            foreach (Point offset in NavigationCostModel.NeighborOffsets)
            {
                Point next = new(current.X + offset.X, current.Y + offset.Y);
                NavigationTraversalResult? traversal = _navigationMap.EvaluateTraversal(
                    definition,
                    current,
                    next,
                    traversalProfile,
                    threatMap,
                    dynamicObstacles);
                if (traversal is not NavigationTraversalResult acceptedTraversal)
                {
                    continue;
                }

                int stepCost = GetStepCost(offset, acceptedTraversal);
                if (congestionCosts?.TryGetValue(next, out int congestionCost) == true)
                {
                    stepCost = checked(stepCost + congestionCost);
                }

                int nextCost = checked(node.Cost + stepCost);
                int nextIndex = GetIndex(next, width);
                if (nextCost >= search.GetCost(nextIndex))
                {
                    continue;
                }

                search.Visit(nextIndex, nextCost, currentIndex);
                int estimate = checked(nextCost + GetHeuristic(next, target));
                frontier.Enqueue(
                    new SearchNode(next, nextCost),
                    (estimate, nextCost, next.Y, next.X));
            }
        }

        return BuildWorldPath(start, best, search, width);
    }

    /// <summary>
    /// Gets the algorithm-specific remaining-cost estimate between two cells.
    /// </summary>
    /// <param name="first">The current cell.</param>
    /// <param name="second">The target cell.</param>
    /// <returns>The non-negative estimated remaining cost.</returns>
    protected abstract int GetHeuristic(Point first, Point second);

    /// <summary>
    /// Gets the deterministic octile-distance cost between two cells.
    /// </summary>
    /// <param name="first">The first cell.</param>
    /// <param name="second">The second cell.</param>
    /// <returns>The octile-distance movement cost.</returns>
    protected static int GetOctileDistance(Point first, Point second)
    {
        return NavigationCostModel.GetOctileDistance(first, second);
    }

    /// <summary>
    /// Gets movement and player-specific threat cost for one prospective step.
    /// </summary>
    /// <param name="offset">The step direction.</param>
    /// <param name="traversal">The common blockage and threat evaluation.</param>
    /// <returns>The positive combined cost of the step.</returns>
    private static int GetStepCost(
        Point offset,
        NavigationTraversalResult traversal)
    {
        return checked(
            NavigationCostModel.GetMovementCost(offset) + traversal.AdditionalCost);
    }

    /// <summary>
    /// Gets the row-major index of one cell in the flat search arrays.
    /// </summary>
    /// <param name="cell">The cell inside the map.</param>
    /// <param name="width">The map width in cells.</param>
    /// <returns>The flat array index.</returns>
    private static int GetIndex(Point cell, int width) => cell.Y * width + cell.X;

    /// <summary>
    /// Converts the predecessors of a finished search into ordered world-space waypoints.
    /// </summary>
    /// <param name="start">The first path cell.</param>
    /// <param name="target">The reached path cell.</param>
    /// <param name="search">The finished search holding the predecessors.</param>
    /// <param name="width">The map width in cells.</param>
    /// <returns>The ordered world-space waypoints after the start.</returns>
    private static IReadOnlyList<FixedVector2> BuildWorldPath(
        Point start,
        Point target,
        SearchBuffers search,
        int width)
    {
        if (target == start)
        {
            return [];
        }

        var reversed = new List<Point>();
        Point current = target;
        while (current != start)
        {
            reversed.Add(current);
            int predecessor = search.GetPredecessor(GetIndex(current, width));
            if (predecessor < 0)
            {
                throw new InvalidOperationException("A navigation predecessor is missing.");
            }

            current = new Point(predecessor % width, predecessor / width);
        }

        reversed.Reverse();
        return reversed.Select(UnitNavigationGrid.GetWorldPosition).ToArray();
    }

    /// <summary>
    /// Gets squared Euclidean cell distance without floating-point arithmetic.
    /// </summary>
    /// <param name="first">The first cell.</param>
    /// <param name="second">The second cell.</param>
    /// <returns>The squared distance.</returns>
    private static long GetSquaredDistance(Point first, Point second)
    {
        long dx = (long)first.X - second.X;
        long dy = (long)first.Y - second.Y;
        return dx * dx + dy * dy;
    }

    /// <summary>
    /// Compares cells in stable row-major order.
    /// </summary>
    /// <param name="first">The first cell.</param>
    /// <param name="second">The second cell.</param>
    /// <returns>A negative, zero, or positive ordering result.</returns>
    private static int CompareCells(Point first, Point second)
    {
        int row = first.Y.CompareTo(second.Y);
        return row != 0 ? row : first.X.CompareTo(second.X);
    }

    /// <summary>
    /// Contains one queued search cell and its best known path cost.
    /// </summary>
    /// <param name="Cell">The queued cell.</param>
    /// <param name="Cost">The best known cost from the start.</param>
    private readonly record struct SearchNode(Point Cell, int Cost);

    /// <summary>
    /// Holds the search state of one thread so that a search does not allocate map-sized arrays.
    /// </summary>
    /// <remarks>
    /// A search runs to completion before the next one begins, so one instance per thread is
    /// enough. Instead of clearing the arrays, every search takes a new visit stamp: a cell
    /// counts as visited only when it carries the stamp of the running search.
    /// </remarks>
    private sealed class SearchBuffers
    {
        [ThreadStatic]
        private static SearchBuffers? s_current;

        private int[] _costs = [];
        private int[] _predecessors = [];
        private int[] _visitStamps = [];
        private int _visitStamp;

        /// <summary>Gets the reusable priority queue of the running search.</summary>
        internal PriorityQueue<SearchNode, (int Estimate, int Cost, int Row, int Column)> Frontier
        {
            get;
        } = new();

        /// <summary>
        /// Prepares the buffers of the current thread for a new search.
        /// </summary>
        /// <param name="cellCount">The number of cells of the searched map.</param>
        /// <returns>The prepared buffers with no visited cell.</returns>
        internal static SearchBuffers Begin(int cellCount)
        {
            SearchBuffers buffers = s_current ??= new SearchBuffers();
            if (buffers._visitStamps.Length != cellCount || buffers._visitStamp == int.MaxValue)
            {
                buffers._costs = new int[cellCount];
                buffers._predecessors = new int[cellCount];
                buffers._visitStamps = new int[cellCount];
                buffers._visitStamp = 0;
            }

            buffers._visitStamp++;
            buffers.Frontier.Clear();
            return buffers;
        }

        /// <summary>
        /// Gets the best known cost of one cell in the running search.
        /// </summary>
        /// <param name="index">The flat cell index.</param>
        /// <returns>The cost, or <see cref="int.MaxValue"/> for a cell not reached yet.</returns>
        internal int GetCost(int index) =>
            _visitStamps[index] == _visitStamp ? _costs[index] : int.MaxValue;

        /// <summary>
        /// Gets the predecessor of one reached cell.
        /// </summary>
        /// <param name="index">The flat index of a reached cell.</param>
        /// <returns>The flat predecessor index, or -1 for the start or an unreached cell.</returns>
        internal int GetPredecessor(int index) =>
            _visitStamps[index] == _visitStamp ? _predecessors[index] : -1;

        /// <summary>
        /// Records a new best cost and predecessor of one cell.
        /// </summary>
        /// <param name="index">The flat cell index.</param>
        /// <param name="cost">The new best cost from the start.</param>
        /// <param name="predecessor">The flat predecessor index, or -1 for the start.</param>
        internal void Visit(int index, int cost, int predecessor)
        {
            _visitStamps[index] = _visitStamp;
            _costs[index] = cost;
            _predecessors[index] = predecessor;
        }
    }
}
