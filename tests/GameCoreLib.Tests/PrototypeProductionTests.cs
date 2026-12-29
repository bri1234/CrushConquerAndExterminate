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
using GameCoreLib.LevelFiles;
using GameCoreLib.LevelFiles.Documents;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies that a saved prototype design produces a modular vehicle.
/// </summary>
public sealed class PrototypeProductionTests
{
    /// <summary>
    /// Verifies the nine chassis definitions and their faction and size mapping.
    /// </summary>
    [Fact]
    public void ChassisDefinitionsCoverEveryFactionAndSize()
    {
        GameSpriteFaction[] factions =
        [
            GameSpriteFaction.Remnants,
            GameSpriteFaction.Ashborn,
            GameSpriteFaction.Mechanoids,
        ];
        var definitionIds = new List<int>();
        foreach (GameSpriteFaction faction in factions)
        {
            for (int size = 0; size < PrototypeModuleCatalog.ChassisSizeCount; size++)
            {
                int definitionId = PrototypeChassisResolver.GetDefinitionId(
                    faction,
                    (PrototypeChassisSize)size);
                definitionIds.Add(definitionId);
                Assert.True(PrototypeChassisResolver.IsChassisDefinition(definitionId));
                ProductionDefinition product = ProductionDefinitionCatalog.Get(definitionId);
                Assert.Equal(ProductionProductKind.Prototype, product.Kind);
                Assert.Equal(faction, product.Faction);
                Assert.False(product.RequiresPlacement);
                Assert.Equal(ProductionProductKind.Vehicle, UnitDefinitionCatalog.Get(definitionId).Kind);
            }
        }

        Assert.Equal([133, 136, 139, 134, 137, 140, 135, 138, 141], definitionIds);
        Assert.Equal(193, UnitDefinitionCatalog.Get(139).SpriteId);
        Assert.Equal(2500, UnitDefinitionCatalog.Get(139).MaximumHitPoints);
        Assert.Equal(1500, UnitDefinitionCatalog.Get(133).MaximumHitPoints);
    }

    /// <summary>
    /// Verifies that a chassis cannot be ordered like a fixed product.
    /// </summary>
    [Fact]
    public void ChassisCannotBeStartedAsRegularProduct()
    {
        GameMap map = CreateMap();
        var player = CreatePlayer(map, resources: 5000, weaponsUpgradeLevel: 5);
        Building factory = AddFactory(map, player, upgradeLevel: 5);
        var system = new ProductionSystem(map, [player]);

        Assert.Throws<InvalidOperationException>(() => system.StartProduct(
            CreateId(100),
            player.PlayerId,
            factory.Id,
            productDefinitionId: 139));
    }

    /// <summary>
    /// Verifies that a prototype order charges the configurator sums, not the entity values.
    /// </summary>
    [Fact]
    public void PrototypeOrderUsesTheConfiguratorPriceAndDuration()
    {
        GameMap map = CreateMap();
        var player = CreatePlayer(map, resources: 5000, weaponsUpgradeLevel: 5);
        Building factory = AddFactory(map, player, upgradeLevel: 5);
        var system = new ProductionSystem(map, [player]);
        PrototypeConfiguration design = LargeRadarDesign();

        system.SavePrototypeDesign(player.PlayerId, factory.Id, 0, design);
        ProductionOrder order = system.StartPrototypeProduct(
            CreateId(100),
            player.PlayerId,
            factory.Id,
            designSlotIndex: 0);

        Assert.Equal(139, order.DefinitionId);
        Assert.Equal(0xC089, order.PrototypeConfigurationWord);
        Assert.Equal(1300, order.TotalCost);
        Assert.Equal(1300, design.TotalCost);
        Assert.Equal(45, design.TotalProductionTimeSeconds);
        Assert.Equal(1300 * 256 / (45 * 30) + 1, order.BaseTickRate);
        Assert.Equal(500, ProductionDefinitionCatalog.Get(139).Cost);
    }

    /// <summary>
    /// Verifies that two designs on one chassis are separate products.
    /// </summary>
    [Fact]
    public void DesignsOnTheSameChassisKeepSeparateQueues()
    {
        GameMap map = CreateMap();
        var player = CreatePlayer(map, resources: 5000, weaponsUpgradeLevel: 5);
        Building factory = AddFactory(map, player, upgradeLevel: 5);
        var system = new ProductionSystem(map, [player]);
        PrototypeConfiguration radarDesign = LargeRadarDesign();
        PrototypeConfiguration plasmaDesign = new(PrototypeChassisSize.Large, 18);
        system.SavePrototypeDesign(player.PlayerId, factory.Id, 0, radarDesign);
        system.SavePrototypeDesign(player.PlayerId, factory.Id, 3, plasmaDesign);

        system.StartPrototypeProduct(CreateId(100), player.PlayerId, factory.Id, 0);
        system.StartPrototypeProduct(CreateId(101), player.PlayerId, factory.Id, 3);
        system.StartPrototypeProduct(CreateId(102), player.PlayerId, factory.Id, 0);

        Assert.Equal(2, system.Orders.Count);
        Assert.Equal(2, system.GetPrototypeQuantity(player.PlayerId, factory.Id, 0));
        Assert.Equal(1, system.GetPrototypeQuantity(player.PlayerId, factory.Id, 3));
        Assert.Equal(0, system.GetProductQuantity(player.PlayerId, factory.Id, 139));
    }

    /// <summary>
    /// Verifies that a completed prototype carries its configuration word.
    /// </summary>
    [Fact]
    public void CompletedPrototypeCarriesItsConfigurationWord()
    {
        GameMap map = CreateMap();
        var player = CreatePlayer(map, resources: 500, weaponsUpgradeLevel: 5);
        Building factory = AddFactory(map, player, upgradeLevel: 5);
        var system = new ProductionSystem(map, [player]);
        var design = new PrototypeConfiguration(PrototypeChassisSize.Small, 9);

        system.SavePrototypeDesign(player.PlayerId, factory.Id, 6, design);
        system.StartPrototypeProduct(CreateId(100), player.PlayerId, factory.Id, 6);
        AdvanceUntil(() => system.Orders.Count == 0, system, maximumTicks: 800);

        Vehicle prototype = Assert.Single(map.Entities.OfType<Vehicle>());
        Assert.Equal(133, prototype.DefinitionId);
        Assert.Equal(design.ToConfigurationWord(), prototype.PrototypeConfigurationWord);
        Assert.Equal(5, prototype.ArmorUpgradeLevel);
        Assert.Equal(0, player.Resources);
    }

    /// <summary>
    /// Verifies that overloaded and locked designs are rejected.
    /// </summary>
    [Fact]
    public void OverloadedAndLockedDesignsAreRejected()
    {
        GameMap map = CreateMap();
        var player = CreatePlayer(map, resources: 5000, weaponsUpgradeLevel: 1);
        Building factory = AddFactory(map, player, upgradeLevel: 5);
        var system = new ProductionSystem(map, [player]);

        Assert.Throws<InvalidOperationException>(() => system.SavePrototypeDesign(
            player.PlayerId,
            factory.Id,
            0,
            new PrototypeConfiguration(PrototypeChassisSize.Small, 3)));
        Assert.Throws<InvalidOperationException>(() => system.SavePrototypeDesign(
            player.PlayerId,
            factory.Id,
            0,
            new PrototypeConfiguration(PrototypeChassisSize.Large, 18)));

        factory.RestoreUpgradeLevel(1);
        Assert.Throws<InvalidOperationException>(() => system.SavePrototypeDesign(
            player.PlayerId,
            factory.Id,
            0,
            new PrototypeConfiguration(
                PrototypeChassisSize.Small,
                9,
                PrototypeSupportModules.SelfRepair)));
        Assert.Throws<InvalidOperationException>(() => system.SavePrototypeDesign(
            player.PlayerId,
            factory.Id,
            PrototypeDesignStore.SlotCount,
            new PrototypeConfiguration(PrototypeChassisSize.Small, 9)));
        Assert.Empty(system.PrototypeDesigns.GetDesigns(factory.Id));
    }

    /// <summary>
    /// Verifies that the configuration word survives a document round trip.
    /// </summary>
    [Fact]
    public void ConfigurationWordSurvivesTheDocumentRoundTrip()
    {
        PrototypeConfiguration design = LargeRadarDesign();
        MobileEntity prototype = UnitFactory.Create(
            UnitDefinitionCatalog.Get(139),
            TilePosition(3, 3),
            ownerId: 1,
            CreateId(200),
            armorUpgradeLevel: 2,
            design.ToConfigurationWord());

        EntityDocument document = GameLevelArchiveData.CreateEntityDocument(prototype);
        Assert.Equal(design.ToConfigurationWord(), document.PrototypeConfigurationWord);

        var restored = (MobileEntity)GameLevelArchiveData.CreateEntity(document);
        Assert.Equal(design.ToConfigurationWord(), restored.PrototypeConfigurationWord);
        Assert.Equal(2, restored.ArmorUpgradeLevel);
        Assert.Equal(139, restored.DefinitionId);
    }

    /// <summary>
    /// Creates the large chassis with a radar module and the speed upgrade.
    /// </summary>
    private static PrototypeConfiguration LargeRadarDesign() =>
        new PrototypeConfiguration(PrototypeChassisSize.Large, 9).WithSupportModule(33, true);

    /// <summary>
    /// Creates an empty test map.
    /// </summary>
    private static GameMap CreateMap() => new(8, 8);

    /// <summary>
    /// Creates a Remnants production state for player one.
    /// </summary>
    private static PlayerProductionState CreatePlayer(GameMap map, int resources, int weaponsUpgradeLevel)
    {
        var player = new PlayerProductionState(1, GameSpriteFaction.Remnants, resources);
        AddWeaponsBuilding(map, player).RestoreUpgradeLevel(weaponsUpgradeLevel);
        return player;
    }

    /// <summary>
    /// Adds one operational Remnants vehicle factory at a known upgrade level.
    /// </summary>
    private static Building AddFactory(GameMap map, PlayerProductionState player, int upgradeLevel)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(78);
        var factory = new Building(
            TilePosition(2, 2),
            definition.MaximumHitPoints,
            player.PlayerId,
            definition.Id,
            definition.SpriteId);
        factory.RestorePersistentState(CreateId(1));
        factory.RestoreUpgradeLevel(upgradeLevel);
        map.AddEntity(factory);
        return factory;
    }

    /// <summary>
    /// Adds one operational Remnants weapons building that keeps the research level alive.
    /// </summary>
    private static Building AddWeaponsBuilding(GameMap map, PlayerProductionState player)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(81);
        var armoury = new Building(
            TilePosition(6, 6),
            definition.MaximumHitPoints,
            player.PlayerId,
            definition.Id,
            definition.SpriteId);
        armoury.RestorePersistentState(CreateId(2));
        map.AddEntity(armoury);
        return armoury;
    }

    /// <summary>
    /// Advances a system until a required condition becomes true.
    /// </summary>
    private static void AdvanceUntil(Func<bool> condition, ProductionSystem system, int maximumTicks)
    {
        for (int tick = 0; tick < maximumTicks && !condition(); tick++)
        {
            system.AdvanceTick();
        }

        Assert.True(condition(), "The production condition was not reached in time.");
    }

    /// <summary>
    /// Creates a world position from a tile coordinate.
    /// </summary>
    private static FixedVector2 TilePosition(int column, int row) =>
        FixedVector2.FromPixels(
            column * MapTile.WidthInPixels,
            row * MapTile.HeightInPixels);

    /// <summary>
    /// Creates a deterministic non-empty identifier from a small integer.
    /// </summary>
    private static Guid CreateId(int value)
    {
        Span<byte> bytes = stackalloc byte[16];
        BitConverter.TryWriteBytes(bytes, value);
        bytes[15] = 1;
        return new Guid(bytes);
    }
}
