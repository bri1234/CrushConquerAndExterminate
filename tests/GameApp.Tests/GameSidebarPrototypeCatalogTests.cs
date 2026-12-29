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

using GameApp.Sidebar;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies the configurator order of the prototype module columns.
/// </summary>
public sealed class GameSidebarPrototypeCatalogTests
{
    /// <summary>
    /// Lists the chassis above the support modules, each in unlock order.
    /// </summary>
    [Fact]
    public void ChassisColumnListsTheChassisAboveTheSupportModules()
    {
        Assert.Equal(
            new[] { 38, 39, 40, 33, 34, 36, 37, 35 },
            GameSidebarPrototypeCatalog.GetChassisAndSupportModules(factoryUpgradeLevel: 5));
        Assert.Equal(
            new[] { 38, 33, 34, 36 },
            GameSidebarPrototypeCatalog.GetChassisAndSupportModules(factoryUpgradeLevel: 2));
    }

    /// <summary>
    /// Lists the weapons in the order the research lists unlock them.
    /// </summary>
    [Fact]
    public void WeaponColumnListsTheWeaponsInUnlockOrder()
    {
        (GameMap remnantsMap, PlayerProductionState remnants) = CreateContext(GameSpriteFaction.Remnants, 5);
        (GameMap mechanoidsMap, PlayerProductionState mechanoids) = CreateContext(GameSpriteFaction.Mechanoids, 5);
        Assert.Equal(
            new[] { 0, 9, 18, 6, 15, 3, 21, 12, 24, 27, 30 },
            GameSidebarPrototypeCatalog.GetWeaponModules(remnantsMap, remnants));
        Assert.Equal(
            new[] { 2, 11, 20, 8, 17, 5, 23, 14, 26 },
            GameSidebarPrototypeCatalog.GetWeaponModules(mechanoidsMap, mechanoids));
    }

    /// <summary>
    /// Preselects the anchor of each column, which is its topmost entry.
    /// </summary>
    [Fact]
    public void PreselectionUsesTheTopmostEntryOfEachColumn()
    {
        (GameMap map, PlayerProductionState player) = CreateContext(GameSpriteFaction.Remnants, 5);

        Assert.Equal(
            GameSidebarPrototypeCatalog.GetChassisAndSupportModules(factoryUpgradeLevel: 5)[0],
            GameSidebarPrototypeCatalog.GetPreselectedChassis(factoryUpgradeLevel: 5));
        Assert.Equal(
            GameSidebarPrototypeCatalog.GetWeaponModules(map, player)[0],
            GameSidebarPrototypeCatalog.GetPreselectedWeapon(map, player));
        Assert.Equal(38, GameSidebarPrototypeCatalog.GetPreselectedChassis(factoryUpgradeLevel: 5));
        Assert.Equal(0, GameSidebarPrototypeCatalog.GetPreselectedWeapon(map, player));
    }

    /// <summary>
    /// Offers the configurator once chassis and weapons are both unlocked.
    /// </summary>
    [Fact]
    public void ColumnOffersTheConfiguratorOnceChassisAndWeaponsAreUnlocked()
    {
        (GameMap map, PlayerProductionState player) = CreateContext(GameSpriteFaction.Remnants, 1);
        Building factory = AddFactory(map, player, upgradeLevel: 0);

        Assert.Empty(GameSidebarPrototypeCatalog.GetColumns(map, player, new PrototypeDesignStore()));

        factory.RestoreUpgradeLevel(1);

        GameSidebarPrototypeColumn column = Assert.Single(
            GameSidebarPrototypeCatalog.GetColumns(map, player, new PrototypeDesignStore()));
        Assert.True(column.IsConfiguratorAvailable);
    }

    /// <summary>
    /// Keeps the saved designs in the sidebar after the weapons building is lost.
    /// </summary>
    [Fact]
    public void FactoryKeepsItsDesignsAfterLosingTheWeaponsBuilding()
    {
        (GameMap map, PlayerProductionState player) = CreateContext(GameSpriteFaction.Remnants, 1);
        Building factory = AddFactory(map, player);
        var production = new ProductionSystem(map, [player]);
        var design = new PrototypeConfiguration(PrototypeChassisSize.Small, 9);
        production.SavePrototypeDesign(player.PlayerId, factory.Id, 0, design);

        map.RemoveEntity(WeaponsBuildingLevel.Find(map, player.PlayerId)!);

        GameSidebarPrototypeColumn column = Assert.Single(
            GameSidebarPrototypeCatalog.GetColumns(map, player, production.PrototypeDesigns));
        Assert.Equal(factory.Id, column.FactoryId);
        Assert.False(column.IsConfiguratorAvailable);
        Assert.Equal(design, column.GetDesign(0)?.Configuration);
    }

    /// <summary>
    /// Hides a factory that has neither usable modules nor a saved design.
    /// </summary>
    [Fact]
    public void FactoryWithoutDesignsHasNoColumnWithoutWeapons()
    {
        (GameMap map, PlayerProductionState player) = CreateContext(GameSpriteFaction.Remnants, 1);
        AddFactory(map, player);

        map.RemoveEntity(WeaponsBuildingLevel.Find(map, player.PlayerId)!);

        Assert.Empty(GameSidebarPrototypeCatalog.GetColumns(map, player, new PrototypeDesignStore()));
    }

    /// <summary>
    /// Keeps the column number of the map label when an earlier factory has no column.
    /// </summary>
    [Fact]
    public void ColumnNumberCountsEveryOperationalFactory()
    {
        (GameMap map, PlayerProductionState player) = CreateContext(GameSpriteFaction.Remnants, 1);
        AddFactory(map, player);
        Building secondFactory = AddFactory(map, player);
        var production = new ProductionSystem(map, [player]);
        production.SavePrototypeDesign(
            player.PlayerId,
            secondFactory.Id,
            0,
            new PrototypeConfiguration(PrototypeChassisSize.Small, 9));

        map.RemoveEntity(WeaponsBuildingLevel.Find(map, player.PlayerId)!);

        GameSidebarPrototypeColumn column = Assert.Single(
            GameSidebarPrototypeCatalog.GetColumns(map, player, production.PrototypeDesigns));
        Assert.Equal(secondFactory.Id, column.FactoryId);
        Assert.Equal(2, column.ColumnNumber);
    }

    /// <summary>
    /// Adds one operational Remnants vehicle factory.
    /// </summary>
    /// <param name="map">The map receiving the factory.</param>
    /// <param name="player">The owning player.</param>
    /// <param name="upgradeLevel">The upgrade level unlocking chassis and support modules.</param>
    /// <returns>The added factory.</returns>
    private static Building AddFactory(GameMap map, PlayerProductionState player, int upgradeLevel = 1)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(78);
        var factory = new Building(
            FixedVector2.Zero,
            definition.MaximumHitPoints,
            player.PlayerId,
            definition.Id,
            definition.SpriteId);
        factory.RestoreUpgradeLevel(upgradeLevel);
        map.AddEntity(factory);
        return factory;
    }

    /// <summary>
    /// Creates one player whose weapons research has reached a given level.
    /// </summary>
    /// <param name="faction">The faction selecting the weapon variants.</param>
    /// <param name="weaponsUpgradeLevel">The reached weapons research level.</param>
    /// <returns>The map and player.</returns>
    private static (GameMap Map, PlayerProductionState Player) CreateContext(
        GameSpriteFaction faction,
        int weaponsUpgradeLevel)
    {
        var player = new PlayerProductionState(1, faction, 1000);
        var map = new GameMap(16, 16);
        int definitionId = faction switch
        {
            GameSpriteFaction.Remnants => 81,
            GameSpriteFaction.Ashborn => 82,
            GameSpriteFaction.Mechanoids => 83,
            _ => throw new ArgumentOutOfRangeException(nameof(faction)),
        };
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
        var building = new Building(FixedVector2.Zero, definition.MaximumHitPoints,
            player.PlayerId, definition.Id, definition.SpriteId);
        building.RestoreUpgradeLevel(weaponsUpgradeLevel);
        map.AddEntity(building);
        return (map, player);
    }
}
