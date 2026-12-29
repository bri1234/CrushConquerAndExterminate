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

using GameCoreLib.Ai;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Perception;

/// <summary>Keeps route searches between decisions for as long as the known obstacles stay the same.</summary>
/// <remarks>
/// A search over the whole map took 15 to 30 ms in B0, and the supply manager searched the tanker routes and the
/// vehicle factory's reach again in every decision of an expansion, although the camp changed only every few minutes.
/// The camp defense searched a route from every enemy near the camp in every decision, while a waiting army stood on
/// the same tiles. A result is kept with the <see cref="AiSpatialQueries.RouteFingerprint"/> of its search and returned
/// only while the fingerprint is the same, so the cache returns exactly what a new search would. One cache serves the
/// queries of one kind, fog-limited or omniscient, because their fingerprints differ.
/// </remarks>
internal sealed class RouteCostCache
{
    /// <summary>The most single routes kept; beyond it they are dropped and searched again.</summary>
    private const int MaximumRoutes = 50_000;

    private readonly Dictionary<(string Kind, int DefinitionId, Point Start), (ulong Fingerprint, AiPathCostMap Costs)>
        _entries = [];

    private readonly Dictionary<(int DefinitionId, Point Start, Point Target, int Budget), AiPathQueryResult> _routes =
        [];

    /// <summary>The fingerprint the kept single routes were searched with.</summary>
    private ulong? _routesFingerprint;

    /// <summary>Gets the cost map of a search, searching only when the obstacles changed since the last search.</summary>
    /// <param name="spatial">The spatial queries of the current decision.</param>
    /// <param name="kind">The name of the search, which tells searches from the same start apart.</param>
    /// <param name="definitionId">The unit definition the search is made for.</param>
    /// <param name="start">The tile the search starts from.</param>
    /// <param name="search">The search, called with nothing kept or after the obstacles changed.</param>
    /// <returns>The cost map.</returns>
    internal AiPathCostMap Get(AiSpatialQueries spatial, string kind, int definitionId, Point start,
        Func<AiPathCostMap> search)
    {
        ulong fingerprint = spatial.RouteFingerprint;
        if (_entries.TryGetValue((kind, definitionId, start), out var entry) && entry.Fingerprint == fingerprint)
        {
            return entry.Costs;
        }

        AiPathCostMap costs = search();
        _entries[(kind, definitionId, start)] = (fingerprint, costs);
        return costs;
    }

    /// <summary>Gets the route cost between two tiles, searching only when it is not known with the current obstacles.</summary>
    /// <param name="spatial">The spatial queries of the current decision.</param>
    /// <param name="definitionId">The unit definition the route is searched for.</param>
    /// <param name="start">The start tile.</param>
    /// <param name="target">The target tile.</param>
    /// <param name="budget">The node budget of the search.</param>
    /// <returns>The result <see cref="AiSpatialQueries.FindPathCost"/> returns.</returns>
    internal AiPathQueryResult FindPathCost(AiSpatialQueries spatial, int definitionId, Point start, Point target,
        int budget)
    {
        ulong fingerprint = spatial.RouteFingerprint;
        if (_routesFingerprint != fingerprint || _routes.Count >= MaximumRoutes)
        {
            _routes.Clear();
            _routesFingerprint = fingerprint;
        }

        if (!_routes.TryGetValue((definitionId, start, target, budget), out AiPathQueryResult result))
        {
            result = spatial.FindPathCost(definitionId, start, target, budget);
            _routes.Add((definitionId, start, target, budget), result);
        }

        return result;
    }
}
