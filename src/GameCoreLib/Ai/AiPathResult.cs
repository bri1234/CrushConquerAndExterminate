/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

namespace GameCoreLib.Ai;

/// <summary>Contains the outcome, cost, and tile sequence of one bounded AI path query.</summary>
public sealed class AiPathResult
{
    /// <summary>Gets the query outcome.</summary>
    public AiSpatialQueryStatus Status
    {
        get;
    }

    /// <summary>Gets the octile path cost when reachable.</summary>
    public int? Cost
    {
        get;
    }

    /// <summary>
    /// Gets the route from start through target, or an empty list when no complete route is known.
    /// </summary>
    public IReadOnlyList<Point> Tiles
    {
        get;
    }

    /// <summary>Creates one immutable path-query result.</summary>
    /// <param name="status">The query outcome.</param>
    /// <param name="cost">The optional path cost.</param>
    /// <param name="tiles">The complete path tiles.</param>
    internal AiPathResult(AiSpatialQueryStatus status, int? cost, IEnumerable<Point> tiles)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        Status = status;
        Cost = cost;
        Tiles = Array.AsReadOnly(tiles.ToArray());
    }
}
