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

namespace GameCoreLib.Ai;

/// <summary>
/// Contains the cheapest known movement cost from one start anchor to every reached anchor.
/// </summary>
/// <remarks>
/// Costs use the units of <see cref="AiPathQueryResult.Cost"/>: ten per orthogonal and fourteen
/// per diagonal step. The map is immutable and may be retained after the decision.
/// </remarks>
public sealed class AiPathCostMap
{
    /// <summary>The stored cost of an anchor that the search did not reach.</summary>
    internal const int UnreachedCost = -1;

    private readonly int[] _costs;

    /// <summary>Gets the map width in tiles.</summary>
    public int WidthInTiles
    {
        get;
    }

    /// <summary>Gets the map height in tiles.</summary>
    public int HeightInTiles
    {
        get;
    }

    /// <summary>Gets the anchor the search started from.</summary>
    public Point Start
    {
        get;
    }

    /// <summary>Gets the inclusive cost limit beyond which no anchor was expanded.</summary>
    public int MaximumCost
    {
        get;
    }

    /// <summary>Creates a completed cost map that takes ownership of the cost grid.</summary>
    /// <param name="widthInTiles">The map width in tiles.</param>
    /// <param name="heightInTiles">The map height in tiles.</param>
    /// <param name="start">The starting anchor.</param>
    /// <param name="maximumCost">The inclusive cost limit.</param>
    /// <param name="costs">The row-major costs, <see cref="UnreachedCost"/> where unreached.</param>
    internal AiPathCostMap(
        int widthInTiles,
        int heightInTiles,
        Point start,
        int maximumCost,
        int[] costs)
    {
        ArgumentNullException.ThrowIfNull(costs);
        if (costs.Length != checked(widthInTiles * heightInTiles))
        {
            throw new ArgumentException("The cost grid must cover the complete map.", nameof(costs));
        }

        WidthInTiles = widthInTiles;
        HeightInTiles = heightInTiles;
        Start = start;
        MaximumCost = maximumCost;
        _costs = costs;
    }

    /// <summary>Gets the cheapest known movement cost to one anchor.</summary>
    /// <param name="anchor">The destination anchor tile.</param>
    /// <returns>The cost, or <see langword="null"/> when the anchor was not reached.</returns>
    public int? GetCost(Point anchor)
    {
        if ((uint)anchor.X >= (uint)WidthInTiles || (uint)anchor.Y >= (uint)HeightInTiles)
        {
            return null;
        }

        int cost = _costs[anchor.Y * WidthInTiles + anchor.X];
        return cost == UnreachedCost ? null : cost;
    }

    /// <summary>Enumerates reached anchors inside a tile rectangle in row-major order.</summary>
    /// <param name="bounds">The tile rectangle to inspect; it may extend outside the map.</param>
    /// <returns>The reached anchors and their costs.</returns>
    public IEnumerable<(Point Anchor, int Cost)> GetReachedAnchors(Rectangle bounds)
    {
        int firstRow = Math.Max(0, bounds.Top);
        int lastRow = Math.Min(HeightInTiles, bounds.Bottom);
        int firstColumn = Math.Max(0, bounds.Left);
        int lastColumn = Math.Min(WidthInTiles, bounds.Right);
        for (int row = firstRow; row < lastRow; row++)
        {
            for (int column = firstColumn; column < lastColumn; column++)
            {
                int cost = _costs[row * WidthInTiles + column];
                if (cost != UnreachedCost)
                {
                    yield return (new Point(column, row), cost);
                }
            }
        }
    }
}
