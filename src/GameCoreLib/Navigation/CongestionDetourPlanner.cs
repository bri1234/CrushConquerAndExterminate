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
/// Finds short deterministic side-step or backtracking routes for deadlocked units.
/// </summary>
internal sealed class CongestionDetourPlanner
{
    private const int InitialSearchRadius = 6;
    private const int ExpandedSearchRadius = 12;
    private const int MaximumSearchRadius = 20;

    private readonly UnitNavigationMap _navigationMap;

    /// <summary>
    /// Creates a local detour planner over one static navigation snapshot.
    /// </summary>
    /// <param name="navigationMap">The current static passability rules.</param>
    internal CongestionDetourPlanner(UnitNavigationMap navigationMap)
    {
        ArgumentNullException.ThrowIfNull(navigationMap);
        _navigationMap = navigationMap;
    }

    /// <summary>
    /// Replaces the current short route with a free side-step or backward escape route and
    /// records that the unit gives way to the right-of-way unit.
    /// </summary>
    /// <param name="unit">The cycle member that must yield.</param>
    /// <param name="rightOfWayUnit">The cycle winner whose corridor must be vacated.</param>
    /// <param name="units">All current mobile entities used as dynamic obstacles.</param>
    /// <param name="claimedEscapeCells">Cells already selected by other yielding units.</param>
    /// <returns>Whether a usable escape route was assigned.</returns>
    internal bool TryAssignDetour(
        MobileEntity unit,
        MobileEntity rightOfWayUnit,
        IReadOnlyList<MobileEntity> units,
        ISet<Point> claimedEscapeCells)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(rightOfWayUnit);
        ArgumentNullException.ThrowIfNull(units);
        ArgumentNullException.ThrowIfNull(claimedEscapeCells);
        UnitDefinition definition = UnitDefinitionCatalog.Get(unit.DefinitionId);
        int radius = unit.BlockedMovementTicks switch
        {
            < 10 => InitialSearchRadius,
            < 20 => ExpandedSearchRadius,
            _ => MaximumSearchRadius,
        };
        HashSet<Point> occupiedCells = CreateOccupiedCells(unit, definition, units);
        occupiedCells.UnionWith(claimedEscapeCells);
        HashSet<Point> rightOfWayCells = CreateRightOfWayCells(rightOfWayUnit);
        IReadOnlyDictionary<Point, int> congestionCosts = UnitCongestionMap.Create(unit, units);
        Point start = UnitNavigationGrid.GetCell(unit.Position);
        var frontier = new Queue<Point>();
        var distances = new Dictionary<Point, int> { [start] = 0 };
        var previous = new Dictionary<Point, Point>();
        frontier.Enqueue(start);
        Point? best = null;
        (int Direction, int Distance, int Congestion, long TargetDistance, int Row, int Column)
            bestScore = default;

        while (frontier.TryDequeue(out Point current))
        {
            int distance = distances[current];
            if (distance > 0 &&
                IsUsableEscape(current, definition, occupiedCells, rightOfWayCells))
            {
                var score = CreateScore(
                    unit,
                    current,
                    definition,
                    congestionCosts,
                    distance);
                if (!best.HasValue || score.CompareTo(bestScore) < 0)
                {
                    best = current;
                    bestScore = score;
                }
            }

            if (distance >= radius)
            {
                continue;
            }

            // The route may cross the winner's corridor, because the yielding unit stands in it.
            // A unit wider than one tile still overlaps the corridor after its first step, so
            // only the escape cell itself has to clear it.
            foreach (Point offset in NavigationCostModel.NeighborOffsets)
            {
                Point next = new(current.X + offset.X, current.Y + offset.Y);
                if (distances.ContainsKey(next) ||
                    !_navigationMap.CanTraverse(definition, current, next) ||
                    !IsFootprintFree(next, definition, occupiedCells))
                {
                    continue;
                }

                distances.Add(next, distance + 1);
                previous.Add(next, current);
                frontier.Enqueue(next);
            }
        }

        if (best is not Point escape)
        {
            return false;
        }

        IReadOnlyList<FixedVector2> path = BuildPath(start, escape, previous);
        if (path.Count == 0)
        {
            return false;
        }

        unit.SetNavigationPath(path);
        unit.BeginYielding(rightOfWayUnit.Id);
        AddFootprintCells(claimedEscapeCells, escape, definition.NavigationSizeInTiles);
        return true;
    }

    /// <summary>
    /// Creates the deterministic candidate ranking, preferring side or backward movement.
    /// </summary>
    /// <param name="unit">The yielding unit.</param>
    /// <param name="candidate">The prospective escape anchor.</param>
    /// <param name="definition">The yielding unit definition.</param>
    /// <param name="congestionCosts">The current derived cell congestion costs.</param>
    /// <param name="distance">The BFS route length.</param>
    /// <returns>The stable lexicographic candidate score.</returns>
    private static (int Direction, int Distance, int Congestion, long TargetDistance, int Row, int Column)
        CreateScore(
            MobileEntity unit,
            Point candidate,
            UnitDefinition definition,
            IReadOnlyDictionary<Point, int> congestionCosts,
            int distance)
    {
        Point start = UnitNavigationGrid.GetCell(unit.Position);
        Point target = UnitNavigationGrid.GetCell(unit.Destination);
        long targetX = (long)target.X - start.X;
        long targetY = (long)target.Y - start.Y;
        long candidateX = (long)candidate.X - start.X;
        long candidateY = (long)candidate.Y - start.Y;
        long directionDotProduct = targetX * candidateX + targetY * candidateY;
        int direction = directionDotProduct switch
        {
            0 => 0,
            < 0 => 1,
            _ => 2,
        };
        int congestion = UnitCongestionMap.GetFootprintCost(
            candidate,
            definition,
            congestionCosts);
        long dx = (long)candidate.X - target.X;
        long dy = (long)candidate.Y - target.Y;
        long targetDistance = -(dx * dx + dy * dy);
        return (direction, distance, congestion, targetDistance, candidate.Y, candidate.X);
    }

    /// <summary>
    /// Gets whether one candidate fully clears occupied and right-of-way cells.
    /// </summary>
    /// <param name="candidate">The prospective escape anchor.</param>
    /// <param name="definition">The yielding unit definition.</param>
    /// <param name="occupiedCells">Cells occupied by other units.</param>
    /// <param name="rightOfWayCells">The winner's immediate movement corridor.</param>
    /// <returns>Whether the complete footprint is usable.</returns>
    private static bool IsUsableEscape(
        Point candidate,
        UnitDefinition definition,
        IReadOnlySet<Point> occupiedCells,
        IReadOnlySet<Point> rightOfWayCells) =>
        IsFootprintFree(candidate, definition, occupiedCells) &&
        !Intersects(candidate, definition, rightOfWayCells);

    /// <summary>
    /// Creates the dynamic obstacle cells the yielding unit has to avoid.
    /// </summary>
    /// <remarks>
    /// Only units resting on the ground obstruct a detour, and a cruising aircraft needs
    /// no detour at all because nothing blocks it.
    /// </remarks>
    /// <param name="movingUnit">The yielding unit excluded from occupancy.</param>
    /// <param name="movingDefinition">The yielding unit definition.</param>
    /// <param name="units">All current units.</param>
    /// <returns>The occupied cell set.</returns>
    private static HashSet<Point> CreateOccupiedCells(
        MobileEntity movingUnit,
        UnitDefinition movingDefinition,
        IEnumerable<MobileEntity> units)
    {
        var cells = new HashSet<Point>();
        if (!UnitOccupancyLayerResolver.OccupiesGround(movingUnit, movingDefinition))
        {
            return cells;
        }

        foreach (MobileEntity unit in units)
        {
            if (unit == movingUnit ||
                !UnitDefinitionCatalog.TryGet(unit.DefinitionId, out UnitDefinition? definition) ||
                !UnitOccupancyLayerResolver.OccupiesGround(unit, definition))
            {
                continue;
            }

            AddFootprintCells(
                cells,
                UnitNavigationGrid.GetCell(unit.Position),
                definition.NavigationSizeInTiles);
        }

        return cells;
    }

    /// <summary>
    /// Creates cells occupied or immediately requested by the right-of-way unit.
    /// </summary>
    /// <param name="unit">The right-of-way unit.</param>
    /// <returns>The cells the yielding route must avoid.</returns>
    private static HashSet<Point> CreateRightOfWayCells(MobileEntity unit)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(unit.DefinitionId);
        var cells = new HashSet<Point>();
        AddFootprintCells(
            cells,
            UnitNavigationGrid.GetCell(unit.Position),
            definition.NavigationSizeInTiles);
        foreach (FixedVector2 waypoint in unit.NavigationPath.Take(3))
        {
            AddFootprintCells(
                cells,
                UnitNavigationGrid.GetCell(waypoint),
                definition.NavigationSizeInTiles);
        }

        return cells;
    }

    /// <summary>
    /// Gets whether a footprint contains no blocked cells.
    /// </summary>
    /// <param name="anchor">The prospective footprint anchor.</param>
    /// <param name="definition">The unit definition.</param>
    /// <param name="blockedCells">The blocked navigation cells.</param>
    /// <returns>Whether every footprint cell is free.</returns>
    private static bool IsFootprintFree(
        Point anchor,
        UnitDefinition definition,
        IReadOnlySet<Point> blockedCells) =>
        !Intersects(anchor, definition, blockedCells);

    /// <summary>
    /// Gets whether a unit footprint intersects a cell set.
    /// </summary>
    /// <param name="anchor">The footprint anchor.</param>
    /// <param name="definition">The unit definition.</param>
    /// <param name="cells">The cells to test.</param>
    /// <returns>Whether at least one footprint cell is contained.</returns>
    private static bool Intersects(
        Point anchor,
        UnitDefinition definition,
        IReadOnlySet<Point> cells)
    {
        Rectangle footprint = UnitNavigationGrid.GetFootprintBounds(
            anchor,
            definition.NavigationSizeInTiles);
        for (int row = footprint.Top; row < footprint.Bottom; row++)
        {
            for (int column = footprint.Left; column < footprint.Right; column++)
            {
                if (cells.Contains(new Point(column, row)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Adds every cell of one square unit footprint to a set.
    /// </summary>
    /// <param name="cells">The target set.</param>
    /// <param name="anchor">The footprint anchor.</param>
    /// <param name="sizeInTiles">The square footprint size.</param>
    private static void AddFootprintCells(ISet<Point> cells, Point anchor, int sizeInTiles)
    {
        Rectangle footprint = UnitNavigationGrid.GetFootprintBounds(anchor, sizeInTiles);
        for (int row = footprint.Top; row < footprint.Bottom; row++)
        {
            for (int column = footprint.Left; column < footprint.Right; column++)
            {
                cells.Add(new Point(column, row));
            }
        }
    }

    /// <summary>
    /// Reconstructs the ordered world-space BFS route to an escape cell.
    /// </summary>
    /// <param name="start">The unit cell.</param>
    /// <param name="target">The selected escape cell.</param>
    /// <param name="previous">The BFS predecessor lookup.</param>
    /// <returns>The ordered path after the start cell.</returns>
    private static IReadOnlyList<FixedVector2> BuildPath(
        Point start,
        Point target,
        IReadOnlyDictionary<Point, Point> previous)
    {
        var cells = new List<Point>();
        Point current = target;
        while (current != start)
        {
            cells.Add(current);
            current = previous[current];
        }

        cells.Reverse();
        return cells.Select(UnitNavigationGrid.GetWorldPosition).ToArray();
    }
}
