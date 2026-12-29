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

namespace GameCoreLib.Production;

/// <summary>Applies paid copies and reports when the scheduler can remove an order.</summary>
internal sealed class ProductionCompletion(ProductionSystem production, BuildingSystem buildings,
    ProducedUnitDeployer deployer)
{
    /// <summary>
    /// Applies the product- or upgrade-specific completion result.
    /// </summary>
    /// <returns>True when the order has no copies left and can be removed.</returns>
    internal bool CompleteCurrentCopy(ProductionOrder order, PlayerProductionState player)
    {
        if (order.Kind == ProductionOrderKind.BuildingUpgrade)
        {
            CompleteUpgrade(order, player);
        }
        else if (!CompleteProduct(order))
        {
            return false;
        }

        return !order.CompleteCurrentCopy();
    }

    /// <summary>
    /// Completes a building site or creates a produced mobile unit.
    /// </summary>
    /// <param name="order">The fully paid product order.</param>
    /// <returns>
    /// <see langword="false"/> when no free spawn cell exists and the paid copy must be retried.
    /// </returns>
    private bool CompleteProduct(ProductionOrder order)
    {
        ProductionDefinition product = ProductionDefinitionCatalog.Get(order.DefinitionId);
        if (product.RequiresPlacement)
        {
            buildings.CompleteProductionConstruction(
                order.TargetEntityId
                ?? throw new InvalidOperationException("A building order has no construction site."));
            return true;
        }

        Guid entityId = ProductionSystem.CreateProducedEntityId(order.Id, order.PlayerId, order.CompletedCount);
        return TryDeployCompletedUnit(
            entityId,
            order.PlayerId,
            order.ProducerEntityId,
            order.DefinitionId,
            order.PrototypeConfigurationWord);
    }

    /// <summary>
    /// Deploys one completed mobile product through the normal producer spawn path.
    /// </summary>
    /// <param name="entityId">The deterministic identifier assigned to the new unit.</param>
    /// <param name="playerId">The owner of the producer and completed unit.</param>
    /// <param name="producerEntityId">The operational building used as spawn source.</param>
    /// <param name="productDefinitionId">The completed product definition.</param>
    /// <param name="prototypeConfigurationWord">The optional prototype module configuration.</param>
    /// <returns><see langword="false"/> when no free spawn cell exists.</returns>
    internal bool TryDeployCompletedUnit(
        Guid entityId,
        int playerId,
        Guid producerEntityId,
        int productDefinitionId,
        int prototypeConfigurationWord = 0)
    {
        ProductionDefinition product = ProductionDefinitionCatalog.Get(productDefinitionId);
        if (product.RequiresPlacement)
        {
            throw new InvalidOperationException("A placed product cannot be deployed as a mobile unit.");
        }

        PlayerProductionState player = production.GetPlayer(playerId);
        Building producer = production.FindOperationalOwnedBuilding(producerEntityId, playerId);
        return deployer.TryDeploy(entityId, player, producer, product, prototypeConfigurationWord);
    }

    /// <summary>
    /// Applies one completed building upgrade.
    /// </summary>
    private void CompleteUpgrade(ProductionOrder order, PlayerProductionState player)
    {
        Building target = production.FindOperationalOwnedBuilding(
            order.TargetEntityId
            ?? throw new InvalidOperationException("An upgrade order has no target."),
            order.PlayerId);
        target.IncreaseUpgradeLevel(player.MaximumTechnologyLevel);
    }
}
