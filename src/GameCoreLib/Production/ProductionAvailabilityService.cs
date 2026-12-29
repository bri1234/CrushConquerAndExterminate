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

using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;

namespace GameCoreLib.Production;

/// <summary>
/// Evaluates the shared simulation and sidebar rules for production unlocks.
/// </summary>
public sealed class ProductionAvailabilityService
{
    private readonly GameMap _map;

    /// <summary>
    /// Creates an availability service for one game map.
    /// </summary>
    public ProductionAvailabilityService(GameMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        _map = map;
    }

    /// <summary>
    /// Gets all products that are currently allowed to appear in one player's sidebar.
    /// </summary>
    public IReadOnlyList<ProductionDefinition> GetVisibleProducts(PlayerProductionState player) =>
        ProductionDefinitionCatalog.All
            .Where(definition => Evaluate(player, definition, producerId: null).IsVisible)
            .ToArray();

    /// <summary>
    /// Evaluates visibility and optional selected-producer execution rules for one product.
    /// </summary>
    /// <param name="player">The requesting player's production state.</param>
    /// <param name="definition">The requested product.</param>
    /// <param name="producerId">An optional concrete producer selected for execution.</param>
    public ProductionAvailability Evaluate(
        PlayerProductionState player,
        ProductionDefinition definition,
        Guid? producerId)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(definition);
        if (definition.Faction != player.Faction)
        {
            return new(false, false, ProductionBlockReason.WrongFaction);
        }

        if (definition.RequiredUpgradeLevel > player.MaximumTechnologyLevel)
        {
            return new(false, false, ProductionBlockReason.MatchTechnologyLimit);
        }

        if (definition.RequiresPlacement &&
            !BuildingCountLimitPolicy.CanCreate(_map, player.PlayerId, definition.DefinitionId))
        {
            return new(true, false, ProductionBlockReason.BuildingCountLimitReached);
        }

        Building[] eligibleProducers = _map.Entities
            .OfType<Building>()
            .Where(building => IsEligibleProducer(player, definition, building))
            .OrderBy(building => building.Id)
            .ToArray();
        if (eligibleProducers.Length == 0)
        {
            bool hasBaseProducer = _map.Entities.OfType<Building>().Any(building =>
                building.OwnerId == player.PlayerId &&
                building.DefinitionId == definition.ProducerDefinitionId &&
                building.State == StructureState.Operational);
            return hasBaseProducer
                ? new(false, false, ProductionBlockReason.UpgradeRequired)
                : new(false, false, ProductionBlockReason.ProducerMissing);
        }

        if (producerId is null)
        {
            return new(true, true, ProductionBlockReason.None);
        }

        bool selectedProducerIsEligible = eligibleProducers.Any(producer => producer.Id == producerId.Value);
        return selectedProducerIsEligible
            ? new(true, true, ProductionBlockReason.None)
            : new(true, false, ProductionBlockReason.ProducerUnavailable);
    }

    /// <summary>
    /// Gets one player's operational producers of a building definition in stable build order.
    /// </summary>
    /// <param name="player">The requesting player's production state.</param>
    /// <param name="producerDefinitionId">The required production-building definition.</param>
    /// <returns>The producers in map creation order, which never reorders during a match.</returns>
    public IReadOnlyList<Building> GetProducers(
        PlayerProductionState player,
        int producerDefinitionId)
    {
        ArgumentNullException.ThrowIfNull(player);
        return _map.Entities
            .OfType<Building>()
            .Where(building =>
                building.OwnerId == player.PlayerId &&
                building.DefinitionId == producerDefinitionId &&
                building.State == StructureState.Operational)
            .ToArray();
    }

    /// <summary>
    /// Finds the stable first eligible producer used when the UI has no explicit building selection.
    /// </summary>
    public Building? FindDefaultProducer(
        PlayerProductionState player,
        ProductionDefinition definition) =>
        _map.Entities
            .OfType<Building>()
            .Where(building => IsEligibleProducer(player, definition, building))
            .OrderBy(building => building.Id)
            .FirstOrDefault();

    /// <summary>
    /// Determines whether one operational building satisfies a product's complete producer requirement.
    /// </summary>
    private static bool IsEligibleProducer(
        PlayerProductionState player,
        ProductionDefinition definition,
        Building building)
    {
        if (building.OwnerId != player.PlayerId ||
            building.DefinitionId != definition.ProducerDefinitionId ||
            building.State != StructureState.Operational)
        {
            return false;
        }

        return building.UpgradeLevel >= definition.RequiredUpgradeLevel;
    }
}
