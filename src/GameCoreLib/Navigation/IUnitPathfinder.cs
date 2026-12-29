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

namespace GameCoreLib.Navigation;

/// <summary>
/// Finds deterministic paths for mobile entities on one navigation map.
/// </summary>
internal interface IUnitPathfinder
{
    /// <summary>
    /// Finds a route from the unit position to the requested cell or its nearest reachable alternative.
    /// </summary>
    /// <param name="unit">The moving unit.</param>
    /// <param name="requestedTarget">The requested target anchor.</param>
    /// <param name="dynamicObstacles">Optional cells occupied by classified mobile obstacles.</param>
    /// <param name="congestionCosts">Optional additional costs derived from current traffic.</param>
    /// <returns>World-space tile anchors after the start position.</returns>
    IReadOnlyList<FixedVector2> FindPath(
        MobileEntity unit,
        Point requestedTarget,
        IReadOnlyDictionary<Point, NavigationMoveType>? dynamicObstacles = null,
        IReadOnlyDictionary<Point, int>? congestionCosts = null);
}
