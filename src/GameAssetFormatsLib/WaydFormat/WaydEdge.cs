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

namespace GameAssetFormatsLib.WaydFormat;

/// <summary>
/// Represents one directed edge in a WAYD navigation graph.
/// </summary>
public sealed class WaydEdge
{
    internal WaydEdge(short targetWaypointId, short routeClass, uint routeCost)
    {
        TargetWaypointId = targetWaypointId;
        RouteClass = routeClass;
        RouteCost = routeCost;
    }

    /// <summary>
    /// Gets the target waypoint identifier.
    /// </summary>
    public short TargetWaypointId
    {
        get;
    }

    /// <summary>
    /// Gets the stored route class.
    /// </summary>
    public short RouteClass
    {
        get;
    }

    /// <summary>
    /// Gets the stored route cost or weight.
    /// </summary>
    public uint RouteCost
    {
        get;
    }
}
