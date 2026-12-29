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
/// Reuses compatible infantry path suffixes within one deterministic simulation tick.
/// </summary>
internal sealed class UnitNavigationPathCache
{
    private readonly Dictionary<PathKey, IReadOnlyList<FixedVector2>> _paths = [];

    /// <summary>
    /// Tries to join a cached path with the same owner, unit type, and target.
    /// </summary>
    /// <param name="unit">The unit requesting a route.</param>
    /// <param name="definition">The requesting unit definition.</param>
    /// <param name="target">The requested target cell.</param>
    /// <param name="navigationMap">The current navigation snapshot.</param>
    /// <param name="path">Receives a compatible route suffix.</param>
    /// <returns>Whether a reusable path suffix was found.</returns>
    internal bool TryGetPath(
        MobileEntity unit,
        UnitDefinition definition,
        Point target,
        UnitNavigationMap navigationMap,
        out IReadOnlyList<FixedVector2> path)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(navigationMap);
        if (definition.Kind != ProductionProductKind.Infantry ||
            !_paths.TryGetValue(
                new PathKey(unit.OwnerId, unit.DefinitionId, target),
                out IReadOnlyList<FixedVector2>? cachedPath))
        {
            path = [];
            return false;
        }

        Point current = UnitNavigationGrid.GetCell(unit.Position);
        for (int index = 0; index < cachedPath.Count; index++)
        {
            Point candidate = UnitNavigationGrid.GetCell(cachedPath[index]);
            int suffixStart;
            if (candidate == current)
            {
                suffixStart = index + 1;
            }
            else if (navigationMap.CanTraverse(definition, current, candidate))
            {
                suffixStart = index;
            }
            else
            {
                continue;
            }

            path = cachedPath.Skip(suffixStart).ToArray();
            return path.Count > 0;
        }

        path = [];
        return false;
    }

    /// <summary>
    /// Stores the first non-empty infantry path for a compatible group.
    /// </summary>
    /// <param name="unit">The unit that calculated the path.</param>
    /// <param name="definition">The unit definition.</param>
    /// <param name="target">The requested target cell.</param>
    /// <param name="path">The complete calculated route.</param>
    internal void StorePath(
        MobileEntity unit,
        UnitDefinition definition,
        Point target,
        IReadOnlyList<FixedVector2> path)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(path);
        if (definition.Kind == ProductionProductKind.Infantry && path.Count > 0)
        {
            _paths.TryAdd(
                new PathKey(unit.OwnerId, unit.DefinitionId, target),
                path.ToArray());
        }
    }

    /// <summary>
    /// Identifies paths that may be shared without crossing player or unit capabilities.
    /// </summary>
    /// <param name="OwnerId">The owning player.</param>
    /// <param name="DefinitionId">The exact unit definition.</param>
    /// <param name="Target">The requested target cell.</param>
    private readonly record struct PathKey(int OwnerId, int DefinitionId, Point Target);
}
