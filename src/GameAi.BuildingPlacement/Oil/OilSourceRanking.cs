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
using Microsoft.Xna.Framework;

namespace GameAi.BuildingPlacement.Oil;

/// <summary>Orders the free oil sources a camp may use: the safest first, then the shortest tanker route.</summary>
/// <remarks>
/// The build plan and the opening share this order, so the extractor that replaces an unusable site source goes
/// to the source the plan expects next.
/// </remarks>
public static class OilSourceRanking
{
    /// <summary>Measures the tanker routes from the site's planned power station.</summary>
    /// <param name="world">The current world view.</param>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <param name="site">The chosen headquarters site.</param>
    /// <returns>The path costs of a tanker from the power station.</returns>
    public static AiPathCostMap TankerRoutes(AiWorldView world, CampBuildingSet camp, HeadquartersSite site) =>
        ExistingCampBuildings.FindTrafficReach(
            world.CreateSpatialQueries(ignoreFogOfWar: true), camp.TankerDefinitionId, site.PowerStationAnchor);

    /// <summary>Gets the cell from which a tanker docks at the extractor of a source.</summary>
    /// <remarks>
    /// The game's docking profile puts it beside the extractor. Where it lies on a cliff or on other terrain no tanker
    /// passes, the source delivers nothing: on 17 converted runs against the passive slot without a camp site the
    /// extractor stood on such a source, and the opening never got its first delivery. Tanker routes are therefore
    /// measured to this cell, not to the source. A site's source needs no such check, since the site's tanker route
    /// starts there and finds nothing from an impassable cell.
    /// </remarks>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <param name="patch">The oil source.</param>
    /// <returns>The approach cell, or the source's tile for an extractor without a docking profile.</returns>
    public static Point ExtractorApproach(CampBuildingSet camp, AiOilPatchObservation patch)
    {
        Point anchor = AiGeometry.GetTile(patch.Position);
        return AiDocking.TryGetApproachTile(camp.OilExtractorDefinitionId, anchor, out Point approach)
            ? approach
            : anchor;
    }

    /// <summary>Orders the usable sources a vehicle can reach by their route cost, for a camp without a chosen site.</summary>
    /// <param name="patches">The oil sources to consider.</param>
    /// <param name="routes">The path costs of the vehicle that goes there.</param>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <param name="spatial">The spatial queries of the decision.</param>
    /// <returns>
    /// The usable sources the vehicle reaches and on whose extractor's approach cell (<see cref="ExtractorApproach"/>)
    /// a tanker can stand, nearest first, then by identifier.
    /// </returns>
    public static IEnumerable<AiOilPatchObservation> Nearest(IEnumerable<AiOilPatchObservation> patches,
        AiPathCostMap routes, CampBuildingSet camp, AiSpatialQueries spatial) =>
        patches
            .Where(patch => IsUsable(patch) &&
                spatial.IsTerrainPassable(camp.TankerDefinitionId, ExtractorApproach(camp, patch)))
            .Select(patch => (Patch: patch, Cost: routes.GetCost(AiGeometry.GetTile(patch.Position))))
            .Where(route => route.Cost is not null)
            .OrderBy(route => route.Cost)
            .ThenBy(route => route.Patch.Id)
            .Select(route => route.Patch);

    /// <summary>Orders the free, unburnt sources with oil that a tanker can reach and whose safety is known.</summary>
    /// <param name="patches">The oil sources to consider.</param>
    /// <param name="oilSafety">The safety of every oil source relative to the chosen camp.</param>
    /// <param name="routes">The tanker routes from the site's planned power station.</param>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <returns>
    /// The usable sources with their route cost to the extractor's approach cell (<see cref="ExtractorApproach"/>),
    /// safest first, then by route cost and identifier.
    /// </returns>
    public static IEnumerable<(AiOilPatchObservation Patch, int Cost)> Rank(IEnumerable<AiOilPatchObservation> patches,
        IReadOnlyDictionary<Guid, OilPatchSafety> oilSafety, AiPathCostMap routes, CampBuildingSet camp) =>
        patches
            .Where(patch => IsUsable(patch) && oilSafety.ContainsKey(patch.Id))
            .Select(patch => (Patch: patch, Cost: routes.GetCost(ExtractorApproach(camp, patch))))
            .Where(route => route.Cost is not null)
            .Select(route => (route.Patch, Cost: route.Cost!.Value))
            .OrderBy(route => oilSafety[route.Patch.Id])
            .ThenBy(route => route.Cost)
            .ThenBy(route => route.Patch.Id);

    /// <summary>Determines whether an extractor can be deployed on a source: it is free, not burning, and has oil.</summary>
    /// <param name="patch">The oil source.</param>
    /// <returns>Whether the source is usable.</returns>
    private static bool IsUsable(AiOilPatchObservation patch) =>
        !patch.IsOccupied && !patch.IsBurning && (patch.IsOilUnlimited || patch.OilContent > 0);
}
