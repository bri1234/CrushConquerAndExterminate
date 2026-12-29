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

namespace GameCoreLib.Navigation;

/// <summary>
/// Stores deterministic integration costs and directions toward a shared approach area.
/// </summary>
internal sealed class FlowField
{
    internal const byte GoalDirection = 254;
    internal const byte UnreachableDirection = 255;

    private readonly int[] _integrationCosts;
    private readonly byte[] _directions;

    /// <summary>Gets the field width in navigation cells.</summary>
    internal int WidthInTiles
    {
        get;
    }

    /// <summary>Gets the field height in navigation cells.</summary>
    internal int HeightInTiles
    {
        get;
    }

    /// <summary>
    /// Creates one validated immutable flow field.
    /// </summary>
    /// <param name="widthInTiles">The positive field width.</param>
    /// <param name="heightInTiles">The positive field height.</param>
    /// <param name="integrationCosts">The row-major integration costs.</param>
    /// <param name="directions">The row-major direction values.</param>
    internal FlowField(
        int widthInTiles,
        int heightInTiles,
        int[] integrationCosts,
        byte[] directions)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(widthInTiles);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(heightInTiles);
        ArgumentNullException.ThrowIfNull(integrationCosts);
        ArgumentNullException.ThrowIfNull(directions);
        int cellCount = checked(widthInTiles * heightInTiles);
        if (integrationCosts.Length != cellCount || directions.Length != cellCount)
        {
            throw new ArgumentException("Flow-field arrays must cover every map cell.");
        }

        WidthInTiles = widthInTiles;
        HeightInTiles = heightInTiles;
        _integrationCosts = integrationCosts;
        _directions = directions;
    }

    /// <summary>
    /// Gets the integration cost of one cell.
    /// </summary>
    /// <param name="cell">The in-map cell.</param>
    /// <returns>The cost to the approach area, or <see cref="int.MaxValue"/>.</returns>
    internal int GetIntegrationCost(Point cell) => _integrationCosts[GetIndex(cell)];

    /// <summary>
    /// Creates a short waypoint window by following decreasing integration costs.
    /// </summary>
    /// <param name="start">The unit's current navigation cell.</param>
    /// <param name="maximumWaypoints">The positive look-ahead limit.</param>
    /// <param name="path">Receives the world-space waypoint window.</param>
    /// <returns>Whether at least one usable waypoint was produced.</returns>
    internal bool TryCreateLookAhead(
        Point start,
        int maximumWaypoints,
        out IReadOnlyList<FixedVector2> path)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumWaypoints);
        if (!IsInside(start))
        {
            path = [];
            return false;
        }

        var waypoints = new List<FixedVector2>(maximumWaypoints);
        Point current = start;
        for (int count = 0; count < maximumWaypoints; count++)
        {
            byte direction = _directions[GetIndex(current)];
            if (direction == GoalDirection)
            {
                break;
            }

            if (direction >= NavigationCostModel.NeighborOffsets.Length)
            {
                path = [];
                return false;
            }

            Point offset = NavigationCostModel.NeighborOffsets[direction];
            current = new Point(current.X + offset.X, current.Y + offset.Y);
            if (!IsInside(current))
            {
                path = [];
                return false;
            }

            waypoints.Add(UnitNavigationGrid.GetWorldPosition(current));
        }

        path = waypoints;
        return path.Count > 0;
    }

    /// <summary>
    /// Gets whether a cell lies inside this field.
    /// </summary>
    /// <param name="cell">The prospective field cell.</param>
    /// <returns>Whether the cell can be indexed.</returns>
    private bool IsInside(Point cell) =>
        (uint)cell.X < (uint)WidthInTiles && (uint)cell.Y < (uint)HeightInTiles;

    /// <summary>
    /// Converts one validated cell to its row-major array index.
    /// </summary>
    /// <param name="cell">The cell to convert.</param>
    /// <returns>The row-major array index.</returns>
    private int GetIndex(Point cell)
    {
        if (!IsInside(cell))
        {
            throw new ArgumentOutOfRangeException(nameof(cell));
        }

        return checked(cell.X + cell.Y * WidthInTiles);
    }
}
