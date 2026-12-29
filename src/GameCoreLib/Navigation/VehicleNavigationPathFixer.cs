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
/// Removes redundant one-cell vehicle turns while preserving common traversal rules.
/// </summary>
internal static class VehicleNavigationPathFixer
{
    /// <summary>
    /// Collapses safe adjacent shortcuts from a calculated vehicle route.
    /// </summary>
    /// <param name="navigationMap">The current navigation snapshot.</param>
    /// <param name="unit">The moving unit.</param>
    /// <param name="definition">The moving unit definition.</param>
    /// <param name="path">The calculated world-space path excluding the start.</param>
    /// <returns>The corrected route, or the route for non-vehicles.</returns>
    internal static IReadOnlyList<FixedVector2> Fix(
        UnitNavigationMap navigationMap,
        MobileEntity unit,
        UnitDefinition definition,
        IReadOnlyList<FixedVector2> path)
    {
        ArgumentNullException.ThrowIfNull(navigationMap);
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(path);
        if (definition.Kind != ProductionProductKind.Vehicle || path.Count < 2)
        {
            return path;
        }

        var cells = new List<Point> { UnitNavigationGrid.GetCell(unit.Position) };
        cells.AddRange(path.Select(UnitNavigationGrid.GetCell));
        for (int index = 2; index < cells.Count; index++)
        {
            if (!navigationMap.CanTraverse(
                    definition,
                    cells[index - 2],
                    cells[index]))
            {
                continue;
            }

            cells.RemoveAt(index - 1);
            index = Math.Max(1, index - 1);
        }

        return cells.Skip(1).Select(UnitNavigationGrid.GetWorldPosition).ToArray();
    }
}
