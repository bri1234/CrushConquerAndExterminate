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
using GameCoreLib.Buildings;
using GameCoreLib.Economy;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Multiplayer;
using GameCoreLib.Navigation;
using GameCoreLib.Production;
using GameRecordingLib.Records;
using Microsoft.Xna.Framework;

namespace GameRecordingLib;

/// <summary>
/// Measures tanker route costs with the game's own path search, as Argon does for its oil decisions.
/// </summary>
/// <remarks>
/// The search runs between ticks on a fresh decision scope and only reads the state, so it cannot change
/// the match. It starts on the first reachable tile in rings around the building anchor, like Argon's
/// traffic reach, because the anchor itself lies inside the footprint.
/// </remarks>
internal static class OilRouteCostMeter
{
    /// <summary>The largest ring around a building anchor searched for a reachable start tile.</summary>
    private const int MaximumStartRing = 8;

    /// <summary>Measures the route costs of one player.</summary>
    /// <param name="state">The match state between two ticks.</param>
    /// <param name="playerId">The player.</param>
    /// <param name="reason"><c>extractorPlaced</c> or <c>powerStationOperational</c>.</param>
    /// <param name="extractorId">The extractor that appeared, if any.</param>
    /// <returns>The event, or <see langword="null"/> when the player has no power station and no headquarters.</returns>
    internal static OilRouteCostsEvent? Measure(LockstepGameState state, int playerId, string reason, Guid? extractorId)
    {
        if (!state.Production.Players.TryGetValue(playerId, out PlayerProductionState? player) ||
            TankerDefinitionId(player.Faction) is not int tanker)
        {
            return null;
        }

        (Guid? StationId, string Kind, Point Tile)[] origins = FindOrigins(state, playerId);
        if (origins.Length == 0)
        {
            return null;
        }

        OilPatch[] patches = state.Map.Entities.OfType<OilPatch>().OrderBy(patch => patch.Id).ToArray();
        var scope = new AiDecisionScope();
        try
        {
            AiSpatialQueries spatial = new AiWorldView(state, player, scope).CreateSpatialQueries(ignoreFogOfWar: true);
            OilRouteOrigin[] measured = origins
                .Select(origin =>
                {
                    AiPathCostMap reach = FindReach(spatial, tanker, origin.Tile);
                    return new OilRouteOrigin(origin.StationId, origin.Kind, origin.Tile, patches
                        .Select(patch => new OilSourceCost(patch.Id, EntityFacts.Tile(patch), CostTo(reach, patch),
                            patch.OccupyingExtractorId))
                        .ToArray());
                })
                .ToArray();
            return new OilRouteCostsEvent(state.CurrentTick, playerId, reason, extractorId,
                NavigationCostModel.StraightCost, measured);
        }
        finally
        {
            scope.Invalidate();
        }
    }

    /// <summary>Finds the operational power stations of a player, or its headquarters without one.</summary>
    /// <param name="state">The match state.</param>
    /// <param name="playerId">The player.</param>
    /// <returns>The origins of the route searches.</returns>
    private static (Guid? StationId, string Kind, Point Tile)[] FindOrigins(LockstepGameState state, int playerId)
    {
        Building[] buildings = state.Map.Entities
            .OfType<Building>()
            .Where(building => building.OwnerId == playerId && building.State == StructureState.Operational)
            .OrderBy(building => building.Id)
            .ToArray();
        (Guid?, string, Point)[] stations = buildings
            .Where(building => BuildingDefinitionCatalog.TryGet(building.DefinitionId, out BuildingDefinition? definition) &&
                definition.AcceptsOilDeliveries)
            .Select(building => ((Guid?)building.Id, "powerStation", EntityFacts.Tile(building)))
            .ToArray();
        if (stations.Length > 0)
        {
            return stations;
        }

        return buildings
            .Where(building => BuildingDefinitionCatalog.TryGet(building.DefinitionId, out BuildingDefinition? definition) &&
                definition.DeploymentVehicleDefinitionId is int vehicle && AiDeployableVehicles.IsMobileHeadquarters(vehicle))
            .Take(1)
            .Select(building => ((Guid?)null, "headquarters", EntityFacts.Tile(building)))
            .ToArray();
    }

    /// <summary>Searches the route costs from the first reachable tile around a building anchor.</summary>
    /// <param name="spatial">The omniscient spatial queries of the measurement.</param>
    /// <param name="tanker">The tanker definition of the player.</param>
    /// <param name="anchor">The building anchor.</param>
    /// <returns>The cost map.</returns>
    private static AiPathCostMap FindReach(AiSpatialQueries spatial, int tanker, Point anchor)
    {
        for (int radius = 1; radius <= MaximumStartRing; radius++)
        {
            for (int row = anchor.Y - radius; row <= anchor.Y + radius; row++)
            {
                for (int column = anchor.X - radius; column <= anchor.X + radius; column++)
                {
                    var start = new Point(column, row);
                    if (Math.Max(Math.Abs(column - anchor.X), Math.Abs(row - anchor.Y)) != radius)
                    {
                        continue;
                    }

                    AiPathCostMap reach = spatial.FindPathCosts(tanker, start, int.MaxValue);
                    if (reach.GetCost(start) is not null)
                    {
                        return reach;
                    }
                }
            }
        }

        return spatial.FindPathCosts(tanker, anchor, int.MaxValue);
    }

    /// <summary>Gets the cheapest cost to a tile on or next to an oil source.</summary>
    /// <remarks>An extractor on the source blocks the source tiles, so free and occupied sources use the same ring.</remarks>
    /// <param name="reach">The cost map.</param>
    /// <param name="patch">The oil source.</param>
    /// <returns>The cost, or <see langword="null"/> when no tile is reachable.</returns>
    private static int? CostTo(AiPathCostMap reach, OilPatch patch)
    {
        Rectangle bounds = patch.GetFootprintBounds();
        bounds.Inflate(1, 1);
        return reach.GetReachedAnchors(bounds).Select(entry => (int?)entry.Cost).Min();
    }

    /// <summary>Gets the tanker of a faction.</summary>
    /// <param name="faction">The faction.</param>
    /// <returns>The tanker definition, or <see langword="null"/> when the faction has none.</returns>
    private static int? TankerDefinitionId(GameCoreLib.SpriteFiles.GameSpriteFaction faction) =>
        ProductionDefinitionCatalog.All
            .Where(product => product.Faction == faction && TankerTargetPolicy.IsTankerDefinition(product.DefinitionId))
            .Select(product => (int?)product.DefinitionId)
            .FirstOrDefault();
}
