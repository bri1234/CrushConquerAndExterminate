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

using GameAi.BuildingPlacement.CampLayout;
using GameAi.BuildingPlacement.Common;
using GameAi.BuildingPlacement.Headquarters;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Map.Analysis;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Opening;

/// <summary>Reconstructs a camp when no planned layout fits the surviving buildings.</summary>
internal static class StandingCamp
{
    /// <summary>Takes a standing camp as it is, for a resumed match whose camp no selection rule accepts.</summary>
    /// <remarks>
    /// The rules judge a camp as it would be planned. A camp that grew in a match, with buildings placed wherever the
    /// planned sites were taken, can fail all of them: on MLTI_09 a camp resumed at 10 min got no site, and without one
    /// the camp defense planned no posts and let its units be killed. The camp keeps its headquarters, extractor and
    /// power station; the ratings are zero and the layout is what stands. The power station is the one beside the
    /// extractor, whose route the site describes, not the one nearest the headquarters: on MLTI_09 that was the station
    /// of the second route.
    /// </remarks>
    /// <param name="buildings">The faction's camp buildings.</param>
    /// <param name="existing">The anchors of the standing camp buildings by definition.</param>
    /// <param name="structures">The own structures.</param>
    /// <param name="oilPatches">Every oil source.</param>
    /// <param name="regions">The terrain regions.</param>
    /// <returns>The standing camp, or null without a headquarters, extractor and power station.</returns>
    internal static HeadquartersSite? Restore(CampBuildingSet buildings, IReadOnlyDictionary<int, Point> existing,
        IReadOnlyList<AiStructureObservation> structures, IReadOnlyList<AiOilPatchObservation> oilPatches,
        RegionMap regions)
    {
        if (!existing.TryGetValue(buildings.HeadquartersDefinitionId, out Point headquarters) ||
            !existing.TryGetValue(buildings.OilExtractorDefinitionId, out Point extractor) ||
            !existing.ContainsKey(buildings.PowerStationDefinitionId) ||
            oilPatches.FirstOrDefault(patch => AiGeometry.GetTile(patch.Position) == extractor) is not { } source)
        {
            return null;
        }

        Point station = NearestStation(structures
            .Where(structure => structure.HitPoints > 0 && structure.DefinitionId == buildings.PowerStationDefinitionId)
            .Select(structure => AiGeometry.GetTile(structure.Position)), extractor);
        var layout = new Dictionary<int, Point>(existing) { [buildings.PowerStationDefinitionId] = station };
        return new HeadquartersSite(headquarters, source.Id, extractor, station,
            regions.GetRegionId(headquarters.X, headquarters.Y), 0, 0, new HeadquartersSiteRating(0, 0, 0, 0, 0),
            [.. layout.Select(building => new CampLayoutBuilding(building.Key, building.Value))])
        {
            KeepsEntrancesOpen = false,
        };
    }

    /// <summary>Pairs the extractor with its nearest surviving power station.</summary>
    internal static Point NearestStation(IEnumerable<Point> stations, Point extractor) =>
        stations.OrderBy(tile => BuildingSiteChecker.GetChebyshevDistance(tile, extractor))
            .ThenBy(tile => tile.Y)
            .ThenBy(tile => tile.X)
            .First();
}
