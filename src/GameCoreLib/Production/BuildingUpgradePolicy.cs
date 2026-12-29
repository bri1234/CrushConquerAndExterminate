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
using GameCoreLib.Enums;
using GameCoreLib.Map;

namespace GameCoreLib.Production;

/// <summary>
/// Defines the single rule deciding whether one building upgrade may start.
/// </summary>
/// <remarks>
/// The rule has one home so that the command validation and the computer-player query cannot
/// drift apart. Its last clause is the reason that matters: a player raises the faction-wide
/// weapons level only once at a time, and pausing the order that claimed it does not release the
/// claim. A bot reconstructing the rule from its own observations gets the first four conditions
/// right and that one wrong, and pays for it with a command the host rejects for no visible
/// reason.
/// </remarks>
public static class BuildingUpgradePolicy
{
    /// <summary>
    /// Evaluates whether a player may upgrade one building through one research building.
    /// </summary>
    /// <param name="map">The map holding both buildings.</param>
    /// <param name="orders">Every running production and upgrade order of the match.</param>
    /// <param name="player">The ordering player's production state.</param>
    /// <param name="researchBuildingId">The prospective research building.</param>
    /// <param name="targetBuildingId">The prospective upgrade target.</param>
    /// <returns>Whether the upgrade may start, and the first rule preventing it.</returns>
    public static BuildingUpgradeAvailability Evaluate(
        GameMap map,
        IReadOnlyList<ProductionOrder> orders,
        PlayerProductionState player,
        Guid researchBuildingId,
        Guid targetBuildingId)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(orders);
        ArgumentNullException.ThrowIfNull(player);
        Building? research = FindOperationalBuilding(map, player.PlayerId, researchBuildingId);
        if (research is null || !UpgradeEffectResolver.IsResearchBuilding(research.DefinitionId))
        {
            return new(false, BuildingUpgradeBlockReason.ResearchBuildingUnavailable);
        }

        Building? target = FindOperationalBuilding(map, player.PlayerId, targetBuildingId);
        if (target is null)
        {
            return new(false, BuildingUpgradeBlockReason.TargetBuildingUnavailable);
        }

        if (!UpgradeEffectResolver.IsUpgradeableBuilding(target.DefinitionId))
        {
            return new(false, BuildingUpgradeBlockReason.TargetNotUpgradeable);
        }

        bool factionWideWeaponsUpgrade = UpgradeEffectResolver.IsFactionWideWeaponsBuilding(target.DefinitionId);
        if (target.UpgradeLevel >= player.MaximumTechnologyLevel)
        {
            return new(false, BuildingUpgradeBlockReason.MatchTechnologyLimit);
        }

        ProductionOrder[] playerUpgrades = orders
            .Where(order =>
                order.PlayerId == player.PlayerId &&
                order.Kind == ProductionOrderKind.BuildingUpgrade)
            .ToArray();
        if (playerUpgrades.Any(order => !order.IsPaused))
        {
            return new(false, BuildingUpgradeBlockReason.UpgradeAlreadyRunning);
        }

        if (factionWideWeaponsUpgrade &&
            playerUpgrades.Any(order =>
                order.TargetEntityId != targetBuildingId &&
                UpgradeEffectResolver.IsFactionWideWeaponsBuilding(order.DefinitionId)))
        {
            return new(false, BuildingUpgradeBlockReason.WeaponsUpgradeConflict);
        }

        return new(true, BuildingUpgradeBlockReason.None);
    }

    /// <summary>
    /// Finds one living operational building of a player.
    /// </summary>
    /// <param name="map">The map holding the building.</param>
    /// <param name="playerId">The owning player.</param>
    /// <param name="buildingId">The requested building.</param>
    /// <returns>The building, or <see langword="null"/> when it does not qualify.</returns>
    private static Building? FindOperationalBuilding(GameMap map, int playerId, Guid buildingId) =>
        map.TryGetEntity(buildingId, out GameEntity? entity) &&
            entity is Building building &&
            building.OwnerId == playerId &&
            building.State == StructureState.Operational ? building : null;
}
