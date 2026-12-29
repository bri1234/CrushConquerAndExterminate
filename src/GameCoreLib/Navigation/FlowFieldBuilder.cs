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

using GameCoreLib.Production;

namespace GameCoreLib.Navigation;

/// <summary>
/// Builds a deterministic multi-source Dijkstra field toward one formation approach area.
/// </summary>
internal static class FlowFieldBuilder
{
    /// <summary>
    /// Builds one complete static navigation field.
    /// </summary>
    /// <param name="navigationMap">The current static navigation snapshot.</param>
    /// <param name="definition">A unit definition matching the field profile.</param>
    /// <param name="approachBounds">The clipped final approach area.</param>
    /// <returns>The complete integration and direction field.</returns>
    internal static FlowField Build(
        UnitNavigationMap navigationMap,
        UnitDefinition definition,
        Rectangle approachBounds)
    {
        ArgumentNullException.ThrowIfNull(navigationMap);
        ArgumentNullException.ThrowIfNull(definition);
        int width = navigationMap.WidthInTiles;
        int height = navigationMap.HeightInTiles;
        int[] costs = Enumerable.Repeat(int.MaxValue, checked(width * height)).ToArray();
        var frontier = new PriorityQueue<Point, (int Cost, int Row, int Column)>();

        for (int row = Math.Max(0, approachBounds.Top);
             row < Math.Min(height, approachBounds.Bottom);
             row++)
        {
            for (int column = Math.Max(0, approachBounds.Left);
                 column < Math.Min(width, approachBounds.Right);
                 column++)
            {
                var goal = new Point(column, row);
                if (!navigationMap.IsCellPassable(definition, goal))
                {
                    continue;
                }

                int index = GetIndex(goal, width);
                costs[index] = 0;
                frontier.Enqueue(goal, (0, row, column));
            }
        }

        while (frontier.TryDequeue(out Point current, out var priority))
        {
            int currentCost = costs[GetIndex(current, width)];
            if (priority.Cost != currentCost)
            {
                continue;
            }

            foreach (Point offset in NavigationCostModel.NeighborOffsets)
            {
                Point predecessor = new(current.X + offset.X, current.Y + offset.Y);
                if ((uint)predecessor.X >= (uint)width ||
                    (uint)predecessor.Y >= (uint)height ||
                    !navigationMap.CanTraverse(definition, predecessor, current))
                {
                    continue;
                }

                int candidateCost = checked(
                    currentCost + NavigationCostModel.GetMovementCost(offset));
                int predecessorIndex = GetIndex(predecessor, width);
                if (candidateCost >= costs[predecessorIndex])
                {
                    continue;
                }

                costs[predecessorIndex] = candidateCost;
                frontier.Enqueue(
                    predecessor,
                    (candidateCost, predecessor.Y, predecessor.X));
            }
        }

        byte[] directions = CreateDirections(
            navigationMap,
            definition,
            width,
            height,
            costs);
        return new FlowField(width, height, costs, directions);
    }

    /// <summary>
    /// Selects the best decreasing-cost neighbor for every reachable cell.
    /// </summary>
    /// <param name="navigationMap">The static navigation snapshot.</param>
    /// <param name="definition">The matching unit definition.</param>
    /// <param name="width">The field width.</param>
    /// <param name="height">The field height.</param>
    /// <param name="costs">The completed integration costs.</param>
    /// <returns>The row-major direction field.</returns>
    private static byte[] CreateDirections(
        UnitNavigationMap navigationMap,
        UnitDefinition definition,
        int width,
        int height,
        int[] costs)
    {
        var directions = Enumerable.Repeat(
            FlowField.UnreachableDirection,
            costs.Length).ToArray();
        for (int row = 0; row < height; row++)
        {
            for (int column = 0; column < width; column++)
            {
                var cell = new Point(column, row);
                int index = GetIndex(cell, width);
                int cellCost = costs[index];
                if (cellCost == 0)
                {
                    directions[index] = FlowField.GoalDirection;
                    continue;
                }

                if (cellCost == int.MaxValue)
                {
                    continue;
                }

                int bestCost = int.MaxValue;
                byte bestDirection = FlowField.UnreachableDirection;
                ReadOnlySpan<Point> offsets = NavigationCostModel.NeighborOffsets;
                for (byte direction = 0; direction < offsets.Length; direction++)
                {
                    Point offset = offsets[direction];
                    Point next = new(cell.X + offset.X, cell.Y + offset.Y);
                    if ((uint)next.X >= (uint)width ||
                        (uint)next.Y >= (uint)height ||
                        !navigationMap.CanTraverse(definition, cell, next))
                    {
                        continue;
                    }

                    int nextIntegrationCost = costs[GetIndex(next, width)];
                    if (nextIntegrationCost == int.MaxValue)
                    {
                        continue;
                    }

                    int candidateCost = checked(
                        nextIntegrationCost + NavigationCostModel.GetMovementCost(offset));
                    if (candidateCost < bestCost)
                    {
                        bestCost = candidateCost;
                        bestDirection = direction;
                    }
                }

                if (bestCost == cellCost)
                {
                    directions[index] = bestDirection;
                }
            }
        }

        return directions;
    }

    /// <summary>
    /// Converts a cell to a row-major array index.
    /// </summary>
    /// <param name="cell">The in-map cell.</param>
    /// <param name="width">The positive map width.</param>
    /// <returns>The row-major array index.</returns>
    private static int GetIndex(Point cell, int width) => checked(cell.X + cell.Y * width);
}
