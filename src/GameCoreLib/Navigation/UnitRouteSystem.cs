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
using GameCoreLib.Map;

namespace GameCoreLib.Navigation;

/// <summary>
/// Drives every unit that was given a route from one of its stops to the next.
/// </summary>
/// <remarks>
/// A route is a queue of ordinary destinations. Sending a unit to the next one the moment it
/// has arrived is all this takes: the movement system, the pathfinder and the collision rules
/// see the same kind of order they see for a single move, and the unit comes to rest on the
/// last stop because there is nothing left to hand it.
/// </remarks>
public sealed class UnitRouteSystem
{
    private readonly GameMap _map;

    /// <summary>
    /// Creates a route pass for one map.
    /// </summary>
    /// <param name="map">The map holding the units driving a route.</param>
    public UnitRouteSystem(GameMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        _map = map;
    }

    /// <summary>
    /// Hands the next stop to every unit that has reached its current one.
    /// </summary>
    public void AdvanceTick()
    {
        foreach (MobileEntity unit in _map.Entities
            .OfType<MobileEntity>()
            .Where(candidate =>
                !candidate.IsDestroyed &&
                !candidate.IsLoaded &&
                candidate.RouteWaypoints.Count > 0)
            .OrderBy(candidate => candidate.Id)
            .ToArray())
        {
            // A unit that is still under way keeps its stop, and one that is carrying out an
            // entity order has had its route replaced by that order already.
            if (unit.PendingActionKind is not null || unit.Destination != unit.Position)
            {
                continue;
            }

            // Having come to rest in the cell of the head stop means that stop is done with.
            // A unit that shares tiles settles on a sub-cell of it rather than on the tile
            // anchor itself, so the cell decides and not the exact position: comparing anchors
            // would send the unit at that sub-cell to its stop again and again.
            if (UnitNavigationGrid.GetCell(unit.Position) ==
                UnitNavigationGrid.GetCell(unit.RouteWaypoints[0]))
            {
                unit.RemoveReachedRouteWaypoint();
                if (unit.RouteWaypoints.Count == 0)
                {
                    continue;
                }
            }

            unit.AssignDestination(unit.RouteWaypoints[0]);
        }
    }
}
