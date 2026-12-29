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
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies the per-factory prototype design slots and their effect on running orders.
/// </summary>
public sealed class PrototypeDesignStoreTests
{
    /// <summary>
    /// Verifies that every factory owns seven independent slots.
    /// </summary>
    [Fact]
    public void EachFactoryOwnsItsOwnSlots()
    {
        GameMap map = CreateMap();
        var player = CreatePlayer(map, resources: 5000, weaponsUpgradeLevel: 5);
        Building first = AddFactory(map, player, upgradeLevel: 5, identitySeed: 1, column: 2);
        Building second = AddFactory(map, player, upgradeLevel: 5, identitySeed: 2, column: 5);
        var system = new ProductionSystem(map, [player]);
        var design = new PrototypeConfiguration(PrototypeChassisSize.Small, 9);

        system.SavePrototypeDesign(player.PlayerId, first.Id, 4, design);

        PrototypeDesign saved = Assert.Single(system.PrototypeDesigns.GetDesigns(first.Id));
        Assert.Equal(4, saved.SlotIndex);
        Assert.Equal(design, saved.Configuration);
        Assert.Empty(system.PrototypeDesigns.GetDesigns(second.Id));
        Assert.False(system.PrototypeDesigns.TryGetDesign(first.Id, 3, out _));
        Assert.Equal(7, PrototypeDesignStore.SlotCount);
    }

    /// <summary>
    /// Verifies that a saved design derives its price, icon, and name from its modules.
    /// </summary>
    [Fact]
    public void SavedDesignDerivesItsPresentationFromTheModules()
    {
        GameMap map = CreateMap();
        var player = CreatePlayer(map, resources: 5000, weaponsUpgradeLevel: 5);
        Building factory = AddFactory(map, player, upgradeLevel: 5, identitySeed: 1, column: 2);
        var system = new ProductionSystem(map, [player]);

        system.SavePrototypeDesign(
            player.PlayerId,
            factory.Id,
            0,
            new PrototypeConfiguration(PrototypeChassisSize.Small, 9).WithSupportModule(33, true));

        Assert.True(system.PrototypeDesigns.TryGetDesign(factory.Id, 0, out PrototypeDesign design));
        Assert.Equal(300 + 200 + 100, design.Cost);
        Assert.Equal(10 + 10 + 5, design.ProductionTimeSeconds);
        Assert.Equal(78, design.SidebarIconIndex);
        Assert.Equal("SmallRadar", design.Name);
        Assert.Equal(0xC009, design.ConfigurationWord);
    }

    /// <summary>
    /// Verifies that overwriting a slot cancels the running order of the replaced design.
    /// </summary>
    [Fact]
    public void OverwritingASlotCancelsTheReplacedOrder()
    {
        GameMap map = CreateMap();
        var player = CreatePlayer(map, resources: 5000, weaponsUpgradeLevel: 5);
        Building factory = AddFactory(map, player, upgradeLevel: 5, identitySeed: 1, column: 2);
        var system = new ProductionSystem(map, [player]);
        system.SavePrototypeDesign(
            player.PlayerId,
            factory.Id,
            0,
            new PrototypeConfiguration(PrototypeChassisSize.Small, 9));
        system.StartPrototypeProduct(CreateId(100), player.PlayerId, factory.Id, 0);
        Assert.Single(system.Orders);

        system.SavePrototypeDesign(
            player.PlayerId,
            factory.Id,
            0,
            new PrototypeConfiguration(PrototypeChassisSize.Large, 9));

        Assert.Empty(system.Orders);
        Assert.Equal(5000, player.Resources);
        Assert.True(system.PrototypeDesigns.TryGetDesign(factory.Id, 0, out PrototypeDesign design));
        Assert.Equal(PrototypeChassisSize.Large, design.Configuration.ChassisSize);
    }

    /// <summary>
    /// Verifies that a duplicate design in another slot keeps the running order alive.
    /// </summary>
    [Fact]
    public void OverwritingKeepsAnOrderStillReferencedByAnotherSlot()
    {
        GameMap map = CreateMap();
        var player = CreatePlayer(map, resources: 5000, weaponsUpgradeLevel: 5);
        Building factory = AddFactory(map, player, upgradeLevel: 5, identitySeed: 1, column: 2);
        var system = new ProductionSystem(map, [player]);
        var shared = new PrototypeConfiguration(PrototypeChassisSize.Small, 9);
        system.SavePrototypeDesign(player.PlayerId, factory.Id, 0, shared);
        system.SavePrototypeDesign(player.PlayerId, factory.Id, 1, shared);
        system.StartPrototypeProduct(CreateId(100), player.PlayerId, factory.Id, 0);

        system.SavePrototypeDesign(
            player.PlayerId,
            factory.Id,
            0,
            new PrototypeConfiguration(PrototypeChassisSize.Large, 9));

        Assert.Single(system.Orders);
        Assert.Equal(1, system.GetPrototypeQuantity(player.PlayerId, factory.Id, 1));
    }

    /// <summary>
    /// Verifies that losing the weapons building resets the research but keeps the designs.
    /// </summary>
    [Fact]
    public void LosingTheWeaponsBuildingResetsResearchButKeepsDesigns()
    {
        GameMap map = CreateMap();
        var player = CreatePlayer(map, resources: 5000, weaponsUpgradeLevel: 5);
        Building factory = AddFactory(map, player, upgradeLevel: 5, identitySeed: 1, column: 2);
        Building armoury = WeaponsBuildingLevel.Find(map, player.PlayerId)!;
        var system = new ProductionSystem(map, [player]);
        var design = new PrototypeConfiguration(PrototypeChassisSize.Small, 18);
        system.SavePrototypeDesign(player.PlayerId, factory.Id, 2, design);

        armoury.State = StructureState.Destroying;
        system.AdvanceTick();

        Assert.Equal(0, WeaponsBuildingLevel.Get(map, player.PlayerId));
        Assert.True(system.PrototypeDesigns.TryGetDesign(factory.Id, 2, out PrototypeDesign kept));
        Assert.Equal(design, kept.Configuration);
        Assert.False(system.CanSavePrototypeDesign(player.PlayerId, factory.Id, 3, design));
        Assert.NotNull(system.StartPrototypeProduct(CreateId(100), player.PlayerId, factory.Id, 2));
    }

    /// <summary>
    /// Verifies that a lost factory drops its designs.
    /// </summary>
    [Fact]
    public void LosingTheFactoryDropsItsDesigns()
    {
        GameMap map = CreateMap();
        var player = CreatePlayer(map, resources: 5000, weaponsUpgradeLevel: 5);
        Building factory = AddFactory(map, player, upgradeLevel: 5, identitySeed: 1, column: 2);
        var system = new ProductionSystem(map, [player]);
        system.SavePrototypeDesign(
            player.PlayerId,
            factory.Id,
            0,
            new PrototypeConfiguration(PrototypeChassisSize.Small, 9));

        factory.State = StructureState.Destroying;
        system.AdvanceTick();

        Assert.Empty(system.PrototypeDesigns.GetDesigns(factory.Id));
        Assert.Empty(system.PrototypeDesigns.Factories);
    }

    /// <summary>
    /// Verifies that a new factory owner does not inherit the previous owner's designs.
    /// </summary>
    [Fact]
    public void ChangingTheFactoryOwnerDropsItsDesigns()
    {
        GameMap map = CreateMap();
        var player = CreatePlayer(map, resources: 5000, weaponsUpgradeLevel: 5);
        Building factory = AddFactory(map, player, upgradeLevel: 5, identitySeed: 1, column: 2);
        var system = new ProductionSystem(map, [player]);
        system.SavePrototypeDesign(
            player.PlayerId,
            factory.Id,
            0,
            new PrototypeConfiguration(PrototypeChassisSize.Small, 9));

        factory.OwnerId = 2;
        system.AdvanceTick();

        Assert.Empty(system.PrototypeDesigns.GetDesigns(factory.Id));
        Assert.Empty(system.PrototypeDesigns.Factories);
    }

    /// <summary>
    /// Creates an empty test map.
    /// </summary>
    private static GameMap CreateMap() => new(10, 10);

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
    private static Building AddFactory(
        GameMap map,
        PlayerProductionState player,
        int upgradeLevel,
        int identitySeed,
        int column)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(78);
        var factory = new Building(
            TilePosition(column, 2),
            definition.MaximumHitPoints,
            player.PlayerId,
            definition.Id,
            definition.SpriteId);
        factory.RestorePersistentState(CreateId(identitySeed));
        factory.RestoreUpgradeLevel(upgradeLevel);
        map.AddEntity(factory);
        return factory;
    }

    /// <summary>
    /// Adds one operational Remnants weapons building.
    /// </summary>
    private static Building AddWeaponsBuilding(GameMap map, PlayerProductionState player)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(81);
        var armoury = new Building(
            TilePosition(8, 8),
            definition.MaximumHitPoints,
            player.PlayerId,
            definition.Id,
            definition.SpriteId);
        armoury.RestorePersistentState(CreateId(9));
        map.AddEntity(armoury);
        return armoury;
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
