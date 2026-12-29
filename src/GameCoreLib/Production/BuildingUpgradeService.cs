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

using GameCoreLib.Entity;

namespace GameCoreLib.Production;

/// <summary>Starts, resumes and pauses upgrades against the current production state.</summary>
internal sealed class BuildingUpgradeService(ProductionSystem production, List<ProductionOrder> orders)
{
    /// <summary>
    /// Starts one building upgrade through a concrete research building.
    /// </summary>
    public ProductionOrder StartBuildingUpgrade(
        Guid orderId,
        int playerId,
        Guid researchBuildingId,
        Guid targetBuildingId)
    {
        production.ValidateNewOrderId(orderId);
        PlayerProductionState player = production.GetPlayer(playerId);
        BuildingUpgradeAvailability availability = BuildingUpgradePolicy.Evaluate(
            production.Map, orders, player, researchBuildingId, targetBuildingId);
        if (!availability.CanStart)
        {
            throw new InvalidOperationException(availability.BlockReason switch
            {
                BuildingUpgradeBlockReason.UpgradeAlreadyRunning =>
                    "The player already has an active building upgrade.",
                BuildingUpgradeBlockReason.WeaponsUpgradeConflict =>
                    "The faction-wide technology already has a paused upgrade.",
                BuildingUpgradeBlockReason.MatchTechnologyLimit =>
                    "The target building is already at its match technology limit.",
                _ => "The selected research or target building cannot perform this upgrade.",
            });
        }

        ProductionOrder? pausedUpgrade = orders.SingleOrDefault(order =>
            order.PlayerId == playerId && order.Kind == ProductionOrderKind.BuildingUpgrade &&
            order.IsPaused && order.TargetEntityId == targetBuildingId);
        if (pausedUpgrade is not null)
        {
            pausedUpgrade.Resume();
            return pausedUpgrade;
        }

        Building research = production.FindOperationalOwnedBuilding(researchBuildingId, playerId);
        Building target = production.FindOperationalOwnedBuilding(targetBuildingId, playerId);
        var order = new ProductionOrder(
            orderId,
            playerId,
            researchBuildingId,
            ProductionOrderKind.BuildingUpgrade,
            target.DefinitionId,
            targetBuildingId,
            player.GetProductionCost(UpgradeEffectResolver.GetUpgradeCost(research.UpgradeLevel)),
            player.GetProductionTimeSeconds(UpgradeEffectResolver.GetUpgradeTimeSeconds(research.UpgradeLevel)),
            remainingCount: 1);
        orders.Add(order);
        return order;
    }

    /// <summary>
    /// Pauses one active building upgrade without refunding or discarding its progress.
    /// </summary>
    /// <param name="orderId">The deterministic upgrade-order identifier.</param>
    /// <param name="playerId">The player that owns the upgrade.</param>
    public void PauseBuildingUpgrade(Guid orderId, int playerId)
    {
        ProductionOrder order = orders.FirstOrDefault(candidate => candidate.Id == orderId)
            ?? throw new KeyNotFoundException($"Production order {orderId} does not exist.");
        if (order.PlayerId != playerId ||
            order.Kind != ProductionOrderKind.BuildingUpgrade ||
            order.IsPaused)
        {
            throw new InvalidOperationException("The order is not an active building upgrade owned by the player.");
        }

        order.Pause();
    }
}
