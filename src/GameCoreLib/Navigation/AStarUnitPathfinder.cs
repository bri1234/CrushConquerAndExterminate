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
/// Finds deterministic shortest paths with A* and an octile-distance heuristic.
/// </summary>
internal sealed class AStarUnitPathfinder : BestFirstUnitPathfinder
{
    /// <summary>
    /// Creates an A* pathfinder over shared navigation rules.
    /// </summary>
    /// <param name="navigationMap">The shared terrain and obstacle rules.</param>
    internal AStarUnitPathfinder(UnitNavigationMap navigationMap)
        : base(navigationMap)
    {
    }

    /// <inheritdoc />
    protected override int GetHeuristic(Point first, Point second) =>
        GetOctileDistance(first, second);
}
