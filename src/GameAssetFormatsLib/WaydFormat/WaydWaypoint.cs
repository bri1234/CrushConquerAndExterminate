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
/// Represents one waypoint in a WAYD navigation graph.
/// </summary>
public sealed class WaydWaypoint
{
    internal WaydWaypoint(int id, short x, short y, List<WaydEdge> edges)
    {
        Id = id;
        X = x;
        Y = y;
        Edges = edges.AsReadOnly();
    }

    /// <summary>
    /// Gets the zero-based waypoint identifier.
    /// </summary>
    public int Id
    {
        get;
    }

    /// <summary>
    /// Gets the horizontal map coordinate.
    /// </summary>
    public short X
    {
        get;
    }

    /// <summary>
    /// Gets the vertical map coordinate.
    /// </summary>
    public short Y
    {
        get;
    }

    /// <summary>
    /// Gets the outgoing directed edges.
    /// </summary>
    public IReadOnlyList<WaydEdge> Edges
    {
        get;
    }
}
