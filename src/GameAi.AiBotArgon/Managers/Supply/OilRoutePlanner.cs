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
using GameCoreLib.Ai.Support;

namespace GameAi.AiBotArgon.Managers.Supply;

/// <summary>Pairs extractors with power stations and counts assigned tankers.</summary>
internal static class OilRoutePlanner
{
    /// <summary>Counts routes with income separately from routes missing any desired components.</summary>
    internal static (int Supplied, int Undersupplied) CountRoutes(
        IReadOnlyList<OilRoute> routes, TankerAssignmentPlanner assignments)
    {
        int supplied = 0;
        int undersupplied = 0;
        foreach (OilRoute route in routes)
        {
            if (route.PowerStation is not null && route.TankerCount > 0 && !assignments.IsBlocked(route))
            {
                supplied++;
            }

            if (route.PowerStation is null || route.TankerCount < route.DesiredTankers)
            {
                undersupplied++;
            }
        }

        return (supplied, undersupplied);
    }

    /// <summary>Pairs active extractors with distinct power stations and counts the assigned tankers.</summary>
    /// <remarks>
    /// The closest extractor-station pairs are formed first, so that a remote extractor cannot take the station
    /// next to another extractor. An extractor left without a station gets a station of its own built.
    /// </remarks>
    /// <param name="extractors">The active extractors.</param>
    /// <param name="stations">The operational power stations.</param>
    /// <param name="tankers">The own tankers.</param>
    /// <returns>One route per extractor, in the order of <paramref name="extractors"/>.</returns>
    internal static OilRoute[] FindRoutes(IReadOnlyList<AiStructureObservation> extractors,
        IReadOnlyList<AiStructureObservation> stations, IReadOnlyList<AiMobileObservation> tankers)
    {
        var pairs = extractors
            .SelectMany(extractor => stations.Select(station => (Extractor: extractor, Station: station)))
            .OrderBy(pair => AiGeometry.GetSquaredTileDistance(pair.Station.Position, pair.Extractor.Position))
            .ThenBy(pair => pair.Extractor.Id)
            .ThenBy(pair => pair.Station.Id);
        var stationOfExtractor = new Dictionary<Guid, AiStructureObservation>();
        var assignedStations = new HashSet<Guid>();
        foreach ((AiStructureObservation extractor, AiStructureObservation station) in pairs)
        {
            if (stationOfExtractor.ContainsKey(extractor.Id) || assignedStations.Contains(station.Id))
            {
                continue;
            }

            stationOfExtractor.Add(extractor.Id, station);
            assignedStations.Add(station.Id);
        }

        return [.. extractors.Select(extractor => new OilRoute(extractor,
            stationOfExtractor.GetValueOrDefault(extractor.Id),
            tankers.Count(tanker => tanker.TankerOilExtractorId == extractor.Id)))];
    }
}
