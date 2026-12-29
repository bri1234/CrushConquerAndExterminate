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

using GameApp.GameScreen;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameApp.BuildingInteraction;

/// <summary>
/// Resolves building-upgrade cursor actions from selection and deterministic production state.
/// </summary>
internal static class BuildingUpgradeTargetResolver
{
    /// <summary>
    /// Resolves the upgrade action for the building below a world-space pointer.
    /// </summary>
    /// <param name="map">The active gameplay map.</param>
    /// <param name="players">The active production-player states.</param>
    /// <param name="orders">The current production orders.</param>
    /// <param name="playerId">The local player identifier.</param>
    /// <param name="selectedEntityIds">The currently selected entity identifiers.</param>
    /// <param name="worldPosition">The pointer position in world pixels.</param>
    /// <returns>The upgrade target, or <see langword="null"/> outside upgrade mode or a building.</returns>
    internal static BuildingUpgradeTarget? Resolve(
        GameMap map,
        IReadOnlyDictionary<int, PlayerProductionState> players,
        IReadOnlyList<ProductionOrder> orders,
        int playerId,
        IReadOnlySet<Guid> selectedEntityIds,
        Point worldPosition)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(players);
        ArgumentNullException.ThrowIfNull(orders);
        ArgumentNullException.ThrowIfNull(selectedEntityIds);

        Building? research = map.Entities.OfType<Building>()
            .Where(building =>
                selectedEntityIds.Contains(building.Id) &&
                building.OwnerId == playerId &&
                building.State == StructureState.Operational &&
                UpgradeEffectResolver.IsResearchBuilding(building.DefinitionId))
            .OrderBy(building => building.Id)
            .FirstOrDefault();
        if (research is null)
        {
            return null;
        }

        GameEntity? targetEntity = EntitySelectionHitTester.FindUpgradeTarget(map.Entities, worldPosition);
        if (targetEntity is null)
        {
            return null;
        }

        ProductionOrder? activeUpgrade = orders.SingleOrDefault(order =>
            order.PlayerId == playerId &&
            order.Kind == ProductionOrderKind.BuildingUpgrade &&
            !order.IsPaused);
        if (activeUpgrade is not null)
        {
            return new BuildingUpgradeTarget(
                activeUpgrade.TargetEntityId == targetEntity.Id
                    ? BuildingUpgradeTargetMode.Cancel
                    : BuildingUpgradeTargetMode.Unavailable,
                research.Id,
                targetEntity.Id,
                activeUpgrade.TargetEntityId == targetEntity.Id ? activeUpgrade.Id : null);
        }

        bool available = players.TryGetValue(playerId, out PlayerProductionState? player) &&
            BuildingUpgradePolicy.Evaluate(map, orders, player, research.Id, targetEntity.Id).CanStart;
        return new BuildingUpgradeTarget(
            available ? BuildingUpgradeTargetMode.Available : BuildingUpgradeTargetMode.Unavailable,
            research.Id,
            targetEntity.Id,
            null);
    }

}
