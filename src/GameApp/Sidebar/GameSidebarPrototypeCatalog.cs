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
using GameCoreLib.Map;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;

namespace GameApp.Sidebar;

/// <summary>
/// Builds the prototype columns and the module lists of the configurator.
/// </summary>
internal static class GameSidebarPrototypeCatalog
{
    /// <summary>
    /// Gets one column per vehicle factory that offers the configurator or holds saved designs.
    /// </summary>
    /// <param name="map">The current simulation map.</param>
    /// <param name="player">The local player's production state.</param>
    /// <param name="designs">The saved designs of all factories.</param>
    /// <returns>The columns in the stable build order of their factories.</returns>
    internal static IReadOnlyList<GameSidebarPrototypeColumn> GetColumns(
        GameMap map,
        PlayerProductionState player,
        PrototypeDesignStore designs)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(designs);
        IReadOnlyList<Building> factories = new ProductionAvailabilityService(map)
            .GetProducers(player, GetFactoryDefinitionId(player));
        var columns = new List<GameSidebarPrototypeColumn>(factories.Count);
        int weaponsLevel = WeaponsBuildingLevel.Get(map, player.PlayerId);
        for (int factoryIndex = 0; factoryIndex < factories.Count; factoryIndex++)
        {
            Building factory = factories[factoryIndex];
            bool isConfiguratorAvailable = PrototypeUnlockService.IsConfiguratorAvailable(
                factory.UpgradeLevel,
                weaponsLevel,
                player.Faction);
            IReadOnlyList<PrototypeDesign> savedDesigns = designs.GetDesigns(factory.Id);
            if (isConfiguratorAvailable || savedDesigns.Count > 0)
            {
                columns.Add(new GameSidebarPrototypeColumn(
                    factory.Id,
                    factoryIndex + 1,
                    factory.UpgradeLevel,
                    isConfiguratorAvailable,
                    savedDesigns));
            }
        }

        return columns;
    }

    /// <summary>
    /// Gets the chassis and support modules of one factory in configurator order.
    /// </summary>
    /// <param name="factoryUpgradeLevel">The upgrade level of the vehicle factory.</param>
    /// <returns>The chassis above the support modules, each in unlock order.</returns>
    internal static IReadOnlyList<int> GetChassisAndSupportModules(int factoryUpgradeLevel) =>
        SortByArea(PrototypeUnlockService.GetChassisAndSupportModules(factoryUpgradeLevel));

    /// <summary>
    /// Gets the weapon modules of one player in configurator order.
    /// </summary>
    /// <param name="map">The current game map.</param>
    /// <param name="player">The local player's production state.</param>
    /// <returns>The weapon modules in unlock order.</returns>
    internal static IReadOnlyList<int> GetWeaponModules(GameMap map, PlayerProductionState player)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(player);
        return SortByArea(
            PrototypeUnlockService.GetWeaponModules(WeaponsBuildingLevel.Get(map, player.PlayerId), player.Faction));
    }

    /// <summary>
    /// Gets the chassis the configurator preselects when it opens.
    /// </summary>
    /// <param name="factoryUpgradeLevel">The upgrade level of the vehicle factory.</param>
    /// <returns>The anchor of the chassis area, which sits at the top of its column.</returns>
    /// <remarks>Only valid while the configurator is available; the area is empty otherwise.</remarks>
    internal static int GetPreselectedChassis(int factoryUpgradeLevel) =>
        GetChassisAndSupportModules(factoryUpgradeLevel)[0];

    /// <summary>
    /// Gets the weapon the configurator preselects when it opens.
    /// </summary>
    /// <param name="map">The current game map.</param>
    /// <param name="player">The local player's production state.</param>
    /// <returns>The anchor of the weapon area, which sits at the top of its column.</returns>
    /// <remarks>Only valid while the configurator is available; the area is empty otherwise.</remarks>
    internal static int GetPreselectedWeapon(GameMap map, PlayerProductionState player) =>
        GetWeaponModules(map, player)[0];

    /// <summary>Sorts unlocked modules for display in a configurator panel.</summary>
    /// <param name="unlocked">The unlocked modules in the order the unlock lists provide them.</param>
    /// <returns>The modules ordered by ascending sort key, ties kept in unlock order.</returns>
    /// <remarks>
    /// Chassis and weapons carry the sort key 1 and support modules the key 5, so the chassis end
    /// up above the support modules they share their column with.
    /// </remarks>
    private static IReadOnlyList<int> SortByArea(IReadOnlyList<int> unlocked) =>
        [.. unlocked.OrderBy(moduleIndex => PrototypeModuleCatalog.Get(moduleIndex).SortKey)];

    /// <summary>
    /// Gets the vehicle factory that produces the player's prototypes.
    /// </summary>
    /// <param name="player">The local player's production state.</param>
    /// <returns>The building definition identifier of the faction's vehicle factory.</returns>
    private static int GetFactoryDefinitionId(PlayerProductionState player) =>
        ProductionDefinitionCatalog.Get(
            PrototypeChassisResolver.GetDefinitionId(
                player.Faction,
                PrototypeChassisSize.Small))
            .ProducerDefinitionId;
}
