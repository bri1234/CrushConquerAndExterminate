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
using GameCoreLib.LevelFiles;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Navigation;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies production rules, visibility, economy progression, completion, and upgrades.
/// </summary>
public sealed class ProductionSystemTests
{
    /// <summary>
    /// Verifies that the embedded rule extracts cover every regular product and producible unit.
    /// </summary>
    [Fact]
    public void EmbeddedCatalogsContainAllRegularProducts()
    {
        Assert.Equal(115, ProductionDefinitionCatalog.All.Count);
        Assert.Equal(69, UnitDefinitionCatalog.All.Count);
        Assert.Equal(400, ProductionDefinitionCatalog.Get(75).Cost);
        Assert.Equal(33, ProductionDefinitionCatalog.Get(86).SidebarIconIndex);
        Assert.Equal(34, ProductionDefinitionCatalog.Get(92).SidebarIconIndex);
        Assert.Equal(36, ProductionDefinitionCatalog.Get(98).SidebarIconIndex);
        Assert.Equal(37, ProductionDefinitionCatalog.Get(101).SidebarIconIndex);
        Assert.Equal(183, BuildingDefinitionCatalog.Get(75).SpriteId);
        Assert.Equal(212, UnitDefinitionCatalog.Get(6).SpriteId);
    }

    /// <summary>Checks that each faction can build its heavy tower after four weapons upgrades.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants, 81, 112)]
    [InlineData(GameSpriteFaction.Ashborn, 82, 113)]
    [InlineData(GameSpriteFaction.Mechanoids, 83, 114)]
    public void HeavyTowersRequireFourWeaponsUpgrades(GameSpriteFaction faction, int weaponsId, int towerId)
    {
        GameMap map = CreateMap();
        var player = new PlayerProductionState(1, faction, 5000);
        Building control = AddBuilding(map, weaponsId, TilePosition(1, 1), player.PlayerId, 1);
        var availability = new ProductionAvailabilityService(map);
        var tower = ProductionDefinitionCatalog.Get(towerId);

        for (int level = 0; level < 4; level++)
        {
            Assert.False(availability.Evaluate(player, tower, control.Id).IsVisible);
            control.IncreaseUpgradeLevel(player.MaximumTechnologyLevel);
        }

        Assert.True(availability.Evaluate(player, tower, control.Id).IsVisible);
    }

    /// <summary>
    /// Verifies that unit buttons require a completed producer and appear cumulatively after upgrades.
    /// </summary>
    [Fact]
    public void UnitVisibilityRequiresBuiltAndUpgradedProducer()
    {
        GameMap map = CreateMap();
        var player = CreatePlayer(resources: 1000);
        var availability = new ProductionAvailabilityService(map);

        Assert.DoesNotContain(
            availability.GetVisibleProducts(player),
            product => product.Kind == ProductionProductKind.Infantry);

        Building barracks = AddBuilding(map, 75, TilePosition(1, 1), player.PlayerId, 1);
        int[] levelZeroUnits = availability.GetVisibleProducts(player)
            .Where(product => product.Kind == ProductionProductKind.Infantry)
            .Select(product => product.DefinitionId)
            .ToArray();
        Assert.Equal(new[] { 6, 21 }, levelZeroUnits);

        barracks.IncreaseUpgradeLevel(player.MaximumTechnologyLevel);
        int[] levelOneUnits = availability.GetVisibleProducts(player)
            .Where(product => product.Kind == ProductionProductKind.Infantry)
            .Select(product => product.DefinitionId)
            .ToArray();
        Assert.Equal(new[] { 6, 9, 21 }, levelOneUnits);

        barracks.State = StructureState.Destroying;
        Assert.DoesNotContain(
            availability.GetVisibleProducts(player),
            product => product.Kind == ProductionProductKind.Infantry);
    }

    /// <summary>
    /// Verifies incremental payment, pausing at zero resources, and unit completion.
    /// </summary>
    [Fact]
    public void UnitProductionPausesWithoutResourcesAndResumes()
    {
        GameMap map = CreateMap();
        var player = CreatePlayer(resources: 1);
        Building barracks = AddBuilding(map, 75, TilePosition(1, 1), player.PlayerId, 2);
        var system = new ProductionSystem(map, [player]);
        ProductionOrder order = system.StartProduct(
            CreateId(100),
            player.PlayerId,
            barracks.Id,
            productDefinitionId: 6);

        AdvanceUntil(() => player.Resources == 0, system, maximumTicks: 30);
        long pausedProgress = order.Progress.RawValue;
        for (int tick = 0; tick < 40; tick++)
        {
            system.AdvanceTick();
        }

        Assert.Equal(pausedProgress, order.Progress.RawValue);
        Assert.Empty(map.Entities.OfType<Infantry>());

        player.AddResources(99);
        AdvanceUntil(() => system.Orders.Count == 0, system, maximumTicks: 250);

        Infantry unit = Assert.Single(map.Entities.OfType<Infantry>());
        Assert.Equal(6, unit.DefinitionId);
        Assert.Equal(0, player.Resources);
    }

    /// <summary>
    /// Keeps products from different players distinct when their command sequence and copy
    /// counters would cancel each other in the legacy XOR-based identifier derivation.
    /// </summary>
    [Fact]
    public void ProducedEntityIdentifiersRemainUniqueAcrossPlayersAndCopies()
    {
        var map = new GameMap(20, 20);
        var firstPlayer = new PlayerProductionState(1, GameSpriteFaction.Remnants, 1000);
        var secondPlayer = new PlayerProductionState(2, GameSpriteFaction.Remnants, 1000);
        Building firstBarracks = AddBuilding(
            map,
            definitionId: 75,
            TilePosition(2, 2),
            firstPlayer.PlayerId,
            identitySeed: 1);
        Building secondBarracks = AddBuilding(
            map,
            definitionId: 75,
            TilePosition(12, 12),
            secondPlayer.PlayerId,
            identitySeed: 2);
        var system = new ProductionSystem(map, [firstPlayer, secondPlayer]);

        system.StartProduct(
            CreateOrderId(firstPlayer.PlayerId, sequence: 27),
            firstPlayer.PlayerId,
            firstBarracks.Id,
            productDefinitionId: 6);
        system.StartProduct(
            CreateOrderId(secondPlayer.PlayerId, sequence: 27),
            secondPlayer.PlayerId,
            secondBarracks.Id,
            productDefinitionId: 6,
            quantity: 2);

        AdvanceUntil(() => system.Orders.Count == 0, system, maximumTicks: 700);

        Infantry[] units = map.Entities.OfType<Infantry>().ToArray();
        Assert.Equal(3, units.Length);
        Assert.Equal(3, units.Select(unit => unit.Id).Distinct().Count());
        Assert.Equal(
            ProductionSystem.CreateProducedEntityId(
                CreateOrderId(firstPlayer.PlayerId, sequence: 27),
                firstPlayer.PlayerId,
                completedCount: 0),
            Assert.Single(units, unit => unit.OwnerId == firstPlayer.PlayerId).Id);
        Assert.Equal(2, units.Count(unit => unit.OwnerId == secondPlayer.PlayerId));
    }

    /// <summary>
    /// Verifies that direct building production controls the existing visual construction state.
    /// </summary>
    [Fact]
    public void DirectBuildingProductionCompletesPlacedConstructionSite()
    {
        GameMap map = CreateMap();
        var player = CreatePlayer(resources: 400);
        Building headquarters = AddBuilding(map, 72, TilePosition(2, 2), player.PlayerId, 3);
        var system = new ProductionSystem(map, [player]);
        Guid siteId = CreateId(75);

        system.StartProduct(
            CreateId(101),
            player.PlayerId,
            headquarters.Id,
            productDefinitionId: 75,
            placementPosition: TilePosition(5, 2),
            constructionSiteId: siteId);
        Building site = Assert.IsType<Building>(map.Entities.Single(entity => entity.Id == siteId));
        Assert.True(site.IsProductionManaged);

        AdvanceUntil(() => system.Orders.Count == 0, system, maximumTicks: 650);

        Assert.Equal(StructureState.Operational, site.State);
        Assert.False(site.IsProductionManaged);
        Assert.Equal(Fixed64.OneRaw, site.ConstructionProgress.RawValue);
        Assert.Equal(0, player.Resources);
    }

    /// <summary>
    /// Accelerates only directly placed building products by the configured factor.
    /// </summary>
    [Fact]
    public void BuildingSpeedMultiplierAcceleratesOnlyBuildings()
    {
        GameMap normalMap = CreateMap();
        var normalPlayer = CreatePlayer(resources: 500);
        Building normalHeadquarters = AddBuilding(
            normalMap,
            72,
            TilePosition(2, 2),
            normalPlayer.PlayerId,
            170);
        var normalSystem = new ProductionSystem(normalMap, [normalPlayer]);
        ProductionOrder normalBuildingOrder = normalSystem.StartProduct(
            CreateId(171),
            normalPlayer.PlayerId,
            normalHeadquarters.Id,
            productDefinitionId: 75,
            placementPosition: TilePosition(5, 2),
            constructionSiteId: CreateId(172));

        GameMap acceleratedMap = CreateMap();
        var acceleratedPlayer = CreatePlayer(resources: 500);
        Building acceleratedHeadquarters = AddBuilding(
            acceleratedMap,
            72,
            TilePosition(2, 2),
            acceleratedPlayer.PlayerId,
            173);
        var acceleratedSystem = new ProductionSystem(
            acceleratedMap,
            [acceleratedPlayer],
            buildingSpeedMultiplier: 10);
        ProductionOrder acceleratedBuildingOrder = acceleratedSystem.StartProduct(
            CreateId(174),
            acceleratedPlayer.PlayerId,
            acceleratedHeadquarters.Id,
            productDefinitionId: 75,
            placementPosition: TilePosition(5, 2),
            constructionSiteId: CreateId(175));

        normalSystem.AdvanceTick();
        acceleratedSystem.AdvanceTick();
        int normalProgressUnits = normalBuildingOrder.PaidCost * 256 +
            normalBuildingOrder.ProgressAccumulator;
        int acceleratedProgressUnits = acceleratedBuildingOrder.PaidCost * 256 +
            acceleratedBuildingOrder.ProgressAccumulator;
        Assert.Equal(normalProgressUnits * 10, acceleratedProgressUnits);

        for (int tick = 1; tick < 60; tick++)
        {
            normalSystem.AdvanceTick();
            acceleratedSystem.AdvanceTick();
        }

        Assert.Single(normalSystem.Orders);
        Assert.Empty(acceleratedSystem.Orders);
        Assert.Equal(
            StructureState.Operational,
            Assert.IsType<Building>(acceleratedMap.Entities.Single(
                entity => entity.Id == CreateId(175))).State);

        GameMap unitMap = CreateMap();
        var unitPlayer = CreatePlayer(resources: 100);
        Building barracks = AddBuilding(
            unitMap,
            75,
            TilePosition(1, 1),
            unitPlayer.PlayerId,
            176);
        var acceleratedUnitSystem = new ProductionSystem(
            unitMap,
            [unitPlayer],
            buildingSpeedMultiplier: 10);
        ProductionOrder unitOrder = acceleratedUnitSystem.StartProduct(
            CreateId(177),
            unitPlayer.PlayerId,
            barracks.Id,
            productDefinitionId: 6);
        for (int tick = 0; tick < 20; tick++)
        {
            acceleratedUnitSystem.AdvanceTick();
        }

        Assert.Single(acceleratedUnitSystem.Orders);
        Assert.True(unitOrder.Progress < Fixed64.FromRaw(Fixed64.OneRaw / 2));
    }

    /// <summary>
    /// Accelerates building upgrades by the configured factor without changing their price.
    /// </summary>
    [Fact]
    public void BuildingSpeedMultiplierAcceleratesBuildingUpgrades()
    {
        GameMap normalMap = CreateMap();
        var normalPlayer = CreatePlayer(resources: 350);
        Building normalBarracks = AddBuilding(normalMap, 75, TilePosition(1, 1), normalPlayer.PlayerId, 300);
        Building normalResearch = AddBuilding(normalMap, 99, TilePosition(3, 1), normalPlayer.PlayerId, 301);
        var normalSystem = new ProductionSystem(normalMap, [normalPlayer]);
        ProductionOrder normalUpgrade = normalSystem.StartBuildingUpgrade(
            CreateId(302),
            normalPlayer.PlayerId,
            normalResearch.Id,
            normalBarracks.Id);

        GameMap acceleratedMap = CreateMap();
        var acceleratedPlayer = CreatePlayer(resources: 350);
        Building acceleratedBarracks = AddBuilding(
            acceleratedMap,
            75,
            TilePosition(1, 1),
            acceleratedPlayer.PlayerId,
            303);
        Building acceleratedResearch = AddBuilding(
            acceleratedMap,
            99,
            TilePosition(3, 1),
            acceleratedPlayer.PlayerId,
            304);
        var acceleratedSystem = new ProductionSystem(
            acceleratedMap,
            [acceleratedPlayer],
            buildingSpeedMultiplier: 10);
        ProductionOrder acceleratedUpgrade = acceleratedSystem.StartBuildingUpgrade(
            CreateId(305),
            acceleratedPlayer.PlayerId,
            acceleratedResearch.Id,
            acceleratedBarracks.Id);

        normalSystem.AdvanceTick();
        acceleratedSystem.AdvanceTick();
        int normalProgressUnits = normalUpgrade.PaidCost * 256 + normalUpgrade.ProgressAccumulator;
        int acceleratedProgressUnits =
            acceleratedUpgrade.PaidCost * 256 + acceleratedUpgrade.ProgressAccumulator;
        Assert.Equal(normalProgressUnits * 10, acceleratedProgressUnits);

        for (int tick = 1; tick < 80; tick++)
        {
            normalSystem.AdvanceTick();
            acceleratedSystem.AdvanceTick();
        }

        Assert.Empty(acceleratedSystem.Orders);
        Assert.Equal(1, acceleratedBarracks.UpgradeLevel);
        Assert.Equal(0, acceleratedPlayer.Resources);
        Assert.Single(normalSystem.Orders);
        Assert.Equal(0, normalBarracks.UpgradeLevel);
    }

    /// <summary>
    /// Creates the free faction tanker when a production-managed power station completes.
    /// </summary>
    [Fact]
    public void CompletedPowerStationProductionCreatesFreeTanker()
    {
        var map = new GameMap(14, 10);
        var player = CreatePlayer(resources: 2000);
        Building headquarters = AddBuilding(map, 72, TilePosition(3, 3), player.PlayerId, 149);
        var system = new ProductionSystem(map, [player]);

        system.StartProduct(
            CreateId(150),
            player.PlayerId,
            headquarters.Id,
            productDefinitionId: 84,
            placementPosition: TilePosition(8, 3),
            constructionSiteId: CreateId(151));
        AdvanceUntil(() => system.Orders.Count == 0, system, maximumTicks: 1800);

        Vehicle tanker = Assert.Single(map.Entities.OfType<Vehicle>());
        Assert.Equal(48, tanker.DefinitionId);
        Assert.Equal(player.PlayerId, tanker.OwnerId);
    }

    /// <summary>
    /// Keeps a limited building visible, blocks its fifth order, and releases a slot during recycling.
    /// </summary>
    [Fact]
    public void BuildingProductionLimitReleasesSlotWhenRecyclingStarts()
    {
        GameMap map = CreateMap();
        var player = CreatePlayer(resources: 400);
        Building headquarters = AddBuilding(map, 72, TilePosition(2, 2), player.PlayerId, 140);
        Building recyclingBuilding = AddBuilding(
            map,
            75,
            TilePosition(7, 7),
            player.PlayerId,
            141);
        AddBuilding(map, 75, TilePosition(7, 7), player.PlayerId, 142);
        AddBuilding(map, 75, TilePosition(7, 7), player.PlayerId, 143);
        AddBuilding(map, 75, TilePosition(7, 7), player.PlayerId, 144);
        var availabilityService = new ProductionAvailabilityService(map);
        ProductionDefinition product = ProductionDefinitionCatalog.Get(75);
        var system = new ProductionSystem(map, [player]);

        ProductionAvailability blocked = availabilityService.Evaluate(
            player,
            product,
            headquarters.Id);
        Assert.True(blocked.IsVisible);
        Assert.False(blocked.CanStart);
        Assert.Equal(ProductionBlockReason.BuildingCountLimitReached, blocked.BlockReason);
        Assert.Throws<InvalidOperationException>(() => system.StartProduct(
            CreateId(145),
            player.PlayerId,
            headquarters.Id,
            product.DefinitionId,
            placementPosition: TilePosition(5, 2),
            constructionSiteId: CreateId(146)));

        new BuildingSystem(map).StartRecycling(recyclingBuilding.Id);
        ProductionAvailability released = availabilityService.Evaluate(
            player,
            product,
            headquarters.Id);
        Assert.True(released.CanStart);

        system.StartProduct(
            CreateId(147),
            player.PlayerId,
            headquarters.Id,
            product.DefinitionId,
            placementPosition: TilePosition(5, 2),
            constructionSiteId: CreateId(148));
        Assert.Single(system.Orders);
    }

    /// <summary>
    /// Cancels and refunds production cleanly when its construction site is destroyed.
    /// </summary>
    [Fact]
    public void DestroyedConstructionSiteCancelsProductionOrder()
    {
        GameMap map = CreateMap();
        var player = CreatePlayer(resources: 400);
        Building headquarters = AddBuilding(map, 72, TilePosition(2, 2), player.PlayerId, 31);
        var system = new ProductionSystem(map, [player]);
        Guid siteId = CreateId(32);
        system.StartProduct(
            CreateId(33),
            player.PlayerId,
            headquarters.Id,
            productDefinitionId: 75,
            placementPosition: TilePosition(5, 2),
            constructionSiteId: siteId);
        StructureEntity site = Assert.IsAssignableFrom<StructureEntity>(
            map.Entities.Single(entity => entity.Id == siteId));
        AdvanceUntil(() => site.HitPoints > 0, system, maximumTicks: 30);

        new BuildingSystem(map).ApplyDamage(site.Id, site.HitPoints);
        system.AdvanceTick();

        Assert.Equal(StructureState.Destroying, site.State);
        Assert.Empty(system.Orders);
        Assert.Equal(400, player.Resources);
    }

    /// <summary>
    /// Rejects a construction site beyond the five-tile range of every owned structure.
    /// </summary>
    [Fact]
    public void DirectBuildingProductionRejectsSiteOutsideConstructionRange()
    {
        var map = new GameMap(16, 8);
        var player = CreatePlayer(resources: 400);
        Building headquarters = AddBuilding(map, 72, TilePosition(2, 2), player.PlayerId, 30);
        var system = new ProductionSystem(map, [player]);

        Assert.Throws<InvalidOperationException>(() => system.StartProduct(
            CreateId(130),
            player.PlayerId,
            headquarters.Id,
            productDefinitionId: 75,
            placementPosition: TilePosition(11, 2),
            constructionSiteId: CreateId(131)));
        Assert.Single(map.Entities);
        Assert.Empty(system.Orders);
    }

    /// <summary>
    /// Verifies research-priced upgrades and the resulting newly visible infantry product.
    /// </summary>
    [Fact]
    public void CompletedBuildingUpgradeUnlocksNextProductLevel()
    {
        GameMap map = CreateMap();
        var player = CreatePlayer(resources: 350);
        Building barracks = AddBuilding(map, 75, TilePosition(1, 1), player.PlayerId, 4);
        Building research = AddBuilding(map, 99, TilePosition(3, 1), player.PlayerId, 5);
        var system = new ProductionSystem(map, [player]);

        system.StartBuildingUpgrade(CreateId(102), player.PlayerId, research.Id, barracks.Id);
        AdvanceUntil(() => system.Orders.Count == 0, system, maximumTicks: 550);

        Assert.Equal(1, barracks.UpgradeLevel);
        Assert.Contains(
            new ProductionAvailabilityService(map).GetVisibleProducts(player),
            product => product.DefinitionId == 9);
        Assert.Equal(0, player.Resources);
    }

    /// <summary>Completed weapons upgrades advance the building that owns the shared research level.</summary>
    [Fact]
    public void CompletedWeaponsUpgradesAdvanceTheBuildingLevel()
    {
        GameMap map = CreateMap();
        var player = CreatePlayer(resources: 1000);
        Building weapons = AddBuilding(map, 81, TilePosition(1, 1), player.PlayerId, 180);
        Building research = AddBuilding(map, 99, TilePosition(3, 1), player.PlayerId, 181);
        var system = new ProductionSystem(map, [player]);

        for (int level = 1; level <= 2; level++)
        {
            system.StartBuildingUpgrade(CreateId(181 + level), player.PlayerId, research.Id, weapons.Id);
            AdvanceUntil(() => system.Orders.Count == 0, system, maximumTicks: 550);
            Assert.Equal(level, weapons.UpgradeLevel);
            Assert.Equal(level, WeaponsBuildingLevel.Get(map, player.PlayerId));
        }

        weapons.State = StructureState.Destroying;
        Assert.Equal(0, WeaponsBuildingLevel.Get(map, player.PlayerId));

        weapons.State = StructureState.Recycling;
        Assert.True(BuildingCountLimitPolicy.CanCreate(map, player.PlayerId, weapons.DefinitionId));
        Building replacement = AddBuilding(map, 81, TilePosition(5, 1), player.PlayerId, 184);
        Assert.Equal(0, replacement.UpgradeLevel);
        Assert.Equal(0, WeaponsBuildingLevel.Get(map, player.PlayerId));
    }

    /// <summary>
    /// Prevents two armories from upgrading the same faction-wide weapons level in parallel.
    /// </summary>
    [Fact]
    public void FactionWideWeaponsUpgradeCannotRunInParallel()
    {
        GameMap map = CreateMap();
        var player = CreatePlayer(resources: 1000);
        Building firstArmory = AddBuilding(map, 81, TilePosition(1, 1), player.PlayerId, 8);
        Building secondArmory = AddBuilding(map, 81, TilePosition(2, 1), player.PlayerId, 9);
        Building research = AddBuilding(map, 99, TilePosition(3, 1), player.PlayerId, 10);
        var system = new ProductionSystem(map, [player]);

        system.StartBuildingUpgrade(CreateId(106), player.PlayerId, research.Id, firstArmory.Id);

        Assert.Throws<InvalidOperationException>(() => system.StartBuildingUpgrade(
            CreateId(107),
            player.PlayerId,
            research.Id,
            secondArmory.Id));
    }

    /// <summary>
    /// Allows only one building-upgrade order per player, even for unrelated targets.
    /// </summary>
    [Fact]
    public void PlayerCannotUpgradeDifferentBuildingsInParallel()
    {
        GameMap map = CreateMap();
        var player = CreatePlayer(resources: 1000);
        Building barracks = AddBuilding(map, 75, TilePosition(1, 1), player.PlayerId, 140);
        Building factory = AddBuilding(map, 78, TilePosition(3, 1), player.PlayerId, 141);
        Building research = AddBuilding(map, 99, TilePosition(5, 1), player.PlayerId, 142);
        var system = new ProductionSystem(map, [player]);

        system.StartBuildingUpgrade(CreateId(143), player.PlayerId, research.Id, barracks.Id);

        Assert.Throws<InvalidOperationException>(() => system.StartBuildingUpgrade(
            CreateId(144),
            player.PlayerId,
            research.Id,
            factory.Id));
    }

    /// <summary>
    /// Pauses an upgrade without refund or progress loss and resumes the retained order.
    /// </summary>
    [Fact]
    public void PausedBuildingUpgradeResumesAtRetainedProgress()
    {
        GameMap map = CreateMap();
        var player = CreatePlayer(resources: 350);
        Building barracks = AddBuilding(map, 75, TilePosition(1, 1), player.PlayerId, 145);
        Building research = AddBuilding(map, 99, TilePosition(3, 1), player.PlayerId, 146);
        var system = new ProductionSystem(map, [player]);
        ProductionOrder order = system.StartBuildingUpgrade(
            CreateId(147),
            player.PlayerId,
            research.Id,
            barracks.Id);
        for (int tick = 0; tick < 30; tick++)
        {
            system.AdvanceTick();
        }

        int resourcesAtPause = player.Resources;
        long progressAtPause = order.Progress.RawValue;
        system.PauseBuildingUpgrade(order.Id, player.PlayerId);
        for (int tick = 0; tick < 30; tick++)
        {
            system.AdvanceTick();
        }

        Assert.True(order.IsPaused);
        Assert.Equal(resourcesAtPause, player.Resources);
        Assert.Equal(progressAtPause, order.Progress.RawValue);

        ProductionOrder resumed = system.StartBuildingUpgrade(
            CreateId(148),
            player.PlayerId,
            research.Id,
            barracks.Id);

        Assert.Same(order, resumed);
        Assert.False(order.IsPaused);
        Assert.Equal(progressAtPause, order.Progress.RawValue);
        AdvanceUntil(() => system.Orders.Count == 0, system, maximumTicks: 550);
        Assert.Equal(1, barracks.UpgradeLevel);
    }

    /// <summary>Even a restored paused order cannot bypass the match technology cap.</summary>
    [Fact]
    public void PausedUpgradeAtTechnologyLimitCannotResume()
    {
        GameMap map = CreateMap();
        var player = CreatePlayer(resources: 1000);
        Building target = AddBuilding(map, 75, TilePosition(1, 1), player.PlayerId, 8);
        Building research = AddBuilding(map, 99, TilePosition(3, 1), player.PlayerId, 10);
        var system = new ProductionSystem(map, [player]);
        ProductionOrder order = system.StartBuildingUpgrade(CreateId(106), player.PlayerId, research.Id, target.Id);
        system.PauseBuildingUpgrade(order.Id, player.PlayerId);
        target.RestoreUpgradeLevel(player.MaximumTechnologyLevel);

        Assert.Throws<InvalidOperationException>(() =>
            system.StartBuildingUpgrade(CreateId(107), player.PlayerId, research.Id, target.Id));
        Assert.True(order.IsPaused);
    }

    /// <summary>
    /// Frees the single active upgrade slot while retaining a paused target's progress.
    /// </summary>
    [Fact]
    public void PausedUpgradeAllowsAnotherTargetToStart()
    {
        GameMap map = CreateMap();
        var player = CreatePlayer(resources: 1000);
        Building barracks = AddBuilding(map, 75, TilePosition(1, 1), player.PlayerId, 156);
        Building factory = AddBuilding(map, 78, TilePosition(3, 1), player.PlayerId, 157);
        Building research = AddBuilding(map, 99, TilePosition(5, 1), player.PlayerId, 158);
        var system = new ProductionSystem(map, [player]);
        ProductionOrder paused = system.StartBuildingUpgrade(
            CreateId(159),
            player.PlayerId,
            research.Id,
            barracks.Id);
        system.PauseBuildingUpgrade(paused.Id, player.PlayerId);

        ProductionOrder active = system.StartBuildingUpgrade(
            CreateId(160),
            player.PlayerId,
            research.Id,
            factory.Id);

        Assert.Equal(2, system.Orders.Count);
        Assert.True(paused.IsPaused);
        Assert.False(active.IsPaused);
        Assert.Throws<InvalidOperationException>(() => system.StartBuildingUpgrade(
            CreateId(161),
            player.PlayerId,
            research.Id,
            barracks.Id));
    }

    /// <summary>
    /// Stops further upgrades at the technology limit selected for the match.
    /// </summary>
    [Fact]
    public void BuildingUpgradeHonorsMatchTechnologyLimit()
    {
        GameMap map = CreateMap();
        var player = new PlayerProductionState(
            1,
            GameSpriteFaction.Remnants,
            resources: 700,
            maximumTechnologyLevel: 1);
        Building barracks = AddBuilding(map, 75, TilePosition(1, 1), player.PlayerId, 152);
        Building research = AddBuilding(map, 99, TilePosition(3, 1), player.PlayerId, 153);
        var system = new ProductionSystem(map, [player]);
        system.StartBuildingUpgrade(CreateId(154), player.PlayerId, research.Id, barracks.Id);
        AdvanceUntil(() => system.Orders.Count == 0, system, maximumTicks: 550);

        Assert.Equal(1, barracks.UpgradeLevel);
        Assert.Throws<InvalidOperationException>(() => system.StartBuildingUpgrade(
            CreateId(155),
            player.PlayerId,
            research.Id,
            barracks.Id));
    }

    /// <summary>
    /// Verifies cancellation refund and removal of a partially paid construction site.
    /// </summary>
    [Fact]
    public void CancelingBuildingOrderRefundsPaidResourcesAndRemovesSite()
    {
        GameMap map = CreateMap();
        var player = CreatePlayer(resources: 400);
        Building headquarters = AddBuilding(map, 72, TilePosition(2, 2), player.PlayerId, 6);
        var system = new ProductionSystem(map, [player]);
        Guid orderId = CreateId(103);
        Guid siteId = CreateId(104);
        system.StartProduct(
            orderId,
            player.PlayerId,
            headquarters.Id,
            75,
            placementPosition: TilePosition(5, 2),
            constructionSiteId: siteId);

        for (int tick = 0; tick < 20; tick++)
        {
            system.AdvanceTick();
        }

        Assert.True(player.Resources < 400);
        system.CancelOrder(orderId, player.PlayerId);

        Assert.Equal(400, player.Resources);
        Assert.DoesNotContain(map.Entities, entity => entity.Id == siteId);
    }

    /// <summary>
    /// Verifies that repeated clicks raise one queue counter instead of adding parallel orders.
    /// </summary>
    [Fact]
    public void RepeatedUnitOrderRaisesQueueCounterOfOneOrder()
    {
        GameMap map = CreateMap();
        var player = CreatePlayer(resources: 1000);
        Building barracks = AddBuilding(map, 75, TilePosition(1, 1), player.PlayerId, 2);
        var system = new ProductionSystem(map, [player]);

        ProductionOrder first = system.StartProduct(
            CreateId(200),
            player.PlayerId,
            barracks.Id,
            productDefinitionId: 6);
        ProductionOrder second = system.StartProduct(
            CreateId(201),
            player.PlayerId,
            barracks.Id,
            productDefinitionId: 6);

        Assert.Same(first, second);
        Assert.Equal(2, first.RemainingCount);
        Assert.Equal(2, system.GetProductQuantity(player.PlayerId, barracks.Id, 6));
        Assert.Same(first, Assert.Single(system.Orders));

        system.StartProduct(
            CreateId(202),
            player.PlayerId,
            barracks.Id,
            productDefinitionId: 21);

        Assert.Equal(2, system.Orders.Count);
        Assert.Equal(1, system.GetProductQuantity(player.PlayerId, barracks.Id, 21));
    }

    /// <summary>
    /// Verifies that lowering a counter above one keeps the order and its paid progress.
    /// </summary>
    [Fact]
    public void DecreasingQueueCounterKeepsPaidProgressWithoutRefund()
    {
        GameMap map = CreateMap();
        var player = CreatePlayer(resources: 1000);
        Building barracks = AddBuilding(map, 75, TilePosition(1, 1), player.PlayerId, 2);
        var system = new ProductionSystem(map, [player]);
        ProductionOrder order = system.StartProduct(
            CreateId(203),
            player.PlayerId,
            barracks.Id,
            productDefinitionId: 6,
            quantity: 3);
        for (int tick = 0; tick < 20; tick++)
        {
            system.AdvanceTick();
        }

        int paidCost = order.PaidCost;
        int resources = player.Resources;
        Assert.True(paidCost > 0);

        Assert.Equal(2, system.DecreaseProductQuantity(player.PlayerId, barracks.Id, 6));

        Assert.Same(order, Assert.Single(system.Orders));
        Assert.Equal(paidCost, order.PaidCost);
        Assert.Equal(resources, player.Resources);
    }

    /// <summary>
    /// Verifies that reaching counter zero cancels the order and refunds the spent resources.
    /// </summary>
    [Fact]
    public void DecreasingLastQueuedCopyRefundsSpentResources()
    {
        GameMap map = CreateMap();
        var player = CreatePlayer(resources: 1000);
        Building barracks = AddBuilding(map, 75, TilePosition(1, 1), player.PlayerId, 2);
        var system = new ProductionSystem(map, [player]);
        system.StartProduct(
            CreateId(204),
            player.PlayerId,
            barracks.Id,
            productDefinitionId: 6);
        for (int tick = 0; tick < 20; tick++)
        {
            system.AdvanceTick();
        }

        Assert.True(player.Resources < 1000);

        Assert.Equal(0, system.DecreaseProductQuantity(player.PlayerId, barracks.Id, 6));

        Assert.Empty(system.Orders);
        Assert.Equal(1000, player.Resources);
        Assert.Empty(map.Entities.OfType<Infantry>());
        Assert.Equal(0, system.GetProductQuantity(player.PlayerId, barracks.Id, 6));
    }

    /// <summary>
    /// Verifies that a queue counter cannot grow beyond the displayable two-digit limit.
    /// </summary>
    [Fact]
    public void QueueCounterStopsAtItsDisplayLimit()
    {
        GameMap map = CreateMap();
        var player = CreatePlayer(resources: 1000);
        Building barracks = AddBuilding(map, 75, TilePosition(1, 1), player.PlayerId, 2);
        var system = new ProductionSystem(map, [player]);
        ProductionOrder order = system.StartProduct(
            CreateId(205),
            player.PlayerId,
            barracks.Id,
            productDefinitionId: 6,
            quantity: ProductionSystem.MaximumProductQueueCount);

        Assert.Throws<InvalidOperationException>(() => system.StartProduct(
            CreateId(206),
            player.PlayerId,
            barracks.Id,
            productDefinitionId: 6));
        Assert.Equal(ProductionSystem.MaximumProductQueueCount, order.RemainingCount);
    }

    /// <summary>
    /// Verifies that produced units occupy distinct free cells around their producer.
    /// </summary>
    [Fact]
    public void ProducedUnitsOccupyDistinctFreeCellsNextToProducer()
    {
        GameMap map = CreateMap();
        var player = CreatePlayer(resources: 1000);
        Building barracks = AddBuilding(map, 75, TilePosition(2, 2), player.PlayerId, 2);
        Rectangle footprint = BuildingDefinitionCatalog
            .Get(barracks.DefinitionId)
            .Footprint
            .GetTileBounds(2, 2);
        var system = new ProductionSystem(map, [player]);
        system.StartProduct(
            CreateId(207),
            player.PlayerId,
            barracks.Id,
            productDefinitionId: 6,
            quantity: 2);

        AdvanceUntil(
            () => map.Entities.OfType<Infantry>().Count() == 2,
            system,
            maximumTicks: 600);

        // The first unit takes the doorway and walks out of it; the second finds the doorway
        // still occupied and starts on its exit cell. Neither ends up on top of the other —
        // two infantry may share a tile, but never a sub-cell — and both are heading for a
        // cell directly next to the producer.
        Infantry[] produced = map.Entities.OfType<Infantry>().ToArray();
        Assert.Equal(2, produced.Select(unit => unit.Position).Distinct().Count());
        Assert.Single(produced, unit => unit.IsLeavingProducer);
        Assert.All(produced, unit =>
        {
            Point cell = UnitNavigationGrid.GetCell(
                unit.IsLeavingProducer ? unit.Destination : unit.Position);
            Assert.False(footprint.Contains(cell));
            Assert.Equal(
                1,
                Math.Max(
                    Math.Max(footprint.Left - cell.X, cell.X - (footprint.Right - 1)),
                    Math.Max(footprint.Top - cell.Y, cell.Y - (footprint.Bottom - 1))));
        });
    }

    /// <summary>
    /// Verifies that CCE level documents retain player economy, upgrades, and active orders.
    /// </summary>
    [Fact]
    public void LevelDocumentRoundTripRetainsProductionState()
    {
        GameMap map = CreateMap();
        var level = new GameLevel(map);
        var gamePlayer = new GamePlayer(
            id: 1,
            GameSpriteFaction.Remnants,
            colorIndex: 0,
            resources: 1000,
            maximumTechnologyLevel: 4);
        level.AddPlayer(gamePlayer);
        gamePlayer.ProductionState!.AddResources(250);
        gamePlayer.ProductionState.RestoreCombatRecord(10, 3, 2, 1);
        Building barracks = AddBuilding(map, 75, TilePosition(1, 1), gamePlayer.Id, 7);
        barracks.RestoreUpgradeLevel(2);
        ProductionSystem production = level.EnableProduction();
        ProductionOrder sourceOrder = production.StartProduct(
            CreateId(105),
            gamePlayer.Id,
            barracks.Id,
            productDefinitionId: 6);
        for (int tick = 0; tick < 15; tick++)
        {
            production.AdvanceTick();
        }

        var document = GameLevelArchiveData.CreateLevelDocument(level, tilesetTileCount: 1);
        GameLevel restored = GameLevelArchiveData.CreateGameLevel(document, tilesetTileCount: 1);

        PlayerProductionState restoredPlayer = Assert.Single(restored.Players).ProductionState!;
        ProductionOrder restoredOrder = Assert.Single(restored.Production!.Orders);
        Assert.Equal(gamePlayer.ProductionState!.Resources, restoredPlayer.Resources);
        Assert.Equal(250, restoredPlayer.EarnedResources);
        Assert.Equal(10, restoredPlayer.Kills);
        Assert.Equal(3, restoredPlayer.Losses);
        Assert.Equal(2, restoredPlayer.FriendlyFireKills);
        Assert.Equal(1, restoredPlayer.CrushedLosses);
        Assert.Equal(4, restoredPlayer.MaximumTechnologyLevel);
        Assert.Equal(sourceOrder.Id, restoredOrder.Id);
        Assert.Equal(sourceOrder.RemainingCost, restoredOrder.RemainingCost);
        Assert.Equal(sourceOrder.ProgressAccumulator, restoredOrder.ProgressAccumulator);
        Assert.Equal(
            2,
            Assert.Single(restored.Map.Entities.OfType<Building>()).UpgradeLevel);
    }

    /// <summary>
    /// Retains paused upgrade progress in both CCE documents and lockstep snapshots.
    /// </summary>
    [Fact]
    public void PausedUpgradeRoundTripsWithoutProgressLoss()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(1, randomSeed: 10);
        Building barracks = AddBuilding(state.Map, 75, TilePosition(1, 1), 1, 149);
        Building research = AddBuilding(state.Map, 99, TilePosition(3, 1), 1, 150);
        ProductionOrder sourceOrder = state.Production.StartBuildingUpgrade(
            CreateId(151),
            playerId: 1,
            research.Id,
            barracks.Id);
        for (int tick = 0; tick < 20; tick++)
        {
            state.Production.AdvanceTick();
        }

        state.Production.PauseBuildingUpgrade(sourceOrder.Id, playerId: 1);
        LockstepGameState snapshotState = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));
        ProductionOrder snapshotOrder = Assert.Single(snapshotState.Production.Orders);

        Assert.True(snapshotOrder.IsPaused);
        Assert.Equal(sourceOrder.Progress.RawValue, snapshotOrder.Progress.RawValue);

        var level = new GameLevel(state.Map);
        level.AddPlayer(new GamePlayer(
            id: 1,
            GameSpriteFaction.Remnants,
            colorIndex: 0,
            resources: state.Production.Players[1].Resources));
        ProductionSystem levelProduction = level.EnableProduction();
        levelProduction.RestoreOrder(ProductionOrder.Restore(
            sourceOrder.Id,
            sourceOrder.PlayerId,
            sourceOrder.ProducerEntityId,
            sourceOrder.Kind,
            sourceOrder.DefinitionId,
            sourceOrder.TargetEntityId,
            sourceOrder.TotalCost,
            sourceOrder.RemainingCost,
            sourceOrder.RemainingCount,
            sourceOrder.CompletedCount,
            sourceOrder.ProgressAccumulator,
            sourceOrder.BaseTickRate,
            sourceOrder.IsPaused));

        var document = GameLevelArchiveData.CreateLevelDocument(level, tilesetTileCount: 1);
        ProductionOrder documentOrder = Assert.Single(
            GameLevelArchiveData.CreateGameLevel(document, tilesetTileCount: 1)
                .Production!.Orders);
        Assert.True(documentOrder.IsPaused);
        Assert.Equal(sourceOrder.Progress.RawValue, documentOrder.Progress.RawValue);
    }

    /// <summary>
    /// Preserves accelerated building production across deterministic snapshots.
    /// </summary>
    [Fact]
    public void BuildingSpeedMultiplierRoundTripsInSnapshot()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(
            playerCount: 1,
            randomSeed: 12,
            buildingSpeedMultiplier: 10);

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));

        Assert.Equal(10, restored.Production.BuildingSpeedMultiplier);
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>
    /// Verifies that two factories produce at full speed and keep separate queue counters.
    /// </summary>
    [Fact]
    public void ParallelProducersAdvanceWithoutSharingTheirTickRate()
    {
        GameMap map = CreateMap();
        var player = CreatePlayer(resources: 10000);
        Building firstBarracks = AddBuilding(map, 75, TilePosition(1, 1), player.PlayerId, 210);
        Building secondBarracks = AddBuilding(map, 75, TilePosition(4, 1), player.PlayerId, 211);
        var system = new ProductionSystem(map, [player]);
        ProductionOrder firstOrder = system.StartProduct(
            CreateId(212),
            player.PlayerId,
            firstBarracks.Id,
            productDefinitionId: 6);
        ProductionOrder secondOrder = system.StartProduct(
            CreateId(213),
            player.PlayerId,
            secondBarracks.Id,
            productDefinitionId: 6,
            quantity: 2);

        for (int tick = 0; tick < 20; tick++)
        {
            system.AdvanceTick();
        }

        Assert.True(firstOrder.Progress.RawValue > 0);
        Assert.Equal(firstOrder.Progress.RawValue, secondOrder.Progress.RawValue);
        Assert.Equal(1, system.GetProductQuantity(player.PlayerId, firstBarracks.Id, 6));
        Assert.Equal(2, system.GetProductQuantity(player.PlayerId, secondBarracks.Id, 6));

        AdvanceUntil(() => system.Orders.Count == 0, system, maximumTicks: 2000);

        Assert.Equal(3, map.Entities.OfType<Infantry>().Count());
    }

    /// <summary>
    /// Verifies that producers keep their stable creation order and exclude unfinished buildings.
    /// </summary>
    [Fact]
    public void ProducerColumnsFollowMapCreationOrder()
    {
        GameMap map = CreateMap();
        var player = CreatePlayer(resources: 1000);
        Building lateIdentity = AddBuilding(map, 75, TilePosition(1, 1), player.PlayerId, 221);
        Building earlyIdentity = AddBuilding(map, 75, TilePosition(4, 1), player.PlayerId, 220);
        Building foreignBarracks = AddBuilding(map, 75, TilePosition(1, 4), ownerId: 2, 222);
        var availability = new ProductionAvailabilityService(map);

        Assert.Equal(
            new[] { lateIdentity.Id, earlyIdentity.Id },
            availability.GetProducers(player, producerDefinitionId: 75)
                .Select(producer => producer.Id));
        Assert.DoesNotContain(
            foreignBarracks.Id,
            availability.GetProducers(player, producerDefinitionId: 75)
                .Select(producer => producer.Id));

        lateIdentity.State = StructureState.Constructing;

        Assert.Equal(
            new[] { earlyIdentity.Id },
            availability.GetProducers(player, producerDefinitionId: 75)
                .Select(producer => producer.Id));
    }

    /// <summary>
    /// Keeps a paid copy queued while exits are blocked and creates its deterministic identity on retry.
    /// </summary>
    [Fact]
    public void BlockedDeploymentRetriesWithoutChargingOrAdvancingTheCopy()
    {
        GameMap map = CreateMap();
        PlayerProductionState player = CreatePlayer(resources: 1000);
        Building barracks = AddBuilding(map, 75, TilePosition(2, 2), player.PlayerId, 2);
        var system = new ProductionSystem(map, [player]);
        Guid orderId = CreateOrderId(player.PlayerId, sequence: 27);
        ProductionOrder order = system.StartProduct(orderId, player.PlayerId, barracks.Id, 6);
        SetTerrain(map, TerrainAttribute.Impassable);

        AdvanceUntil(() => order.RemainingCost == 0, system, maximumTicks: 600);
        int paidResources = player.Resources;
        for (int tick = 0; tick < 40; tick++)
        {
            system.AdvanceTick();
        }

        Assert.Same(order, Assert.Single(system.Orders));
        Assert.Equal(0, order.CompletedCount);
        Assert.Equal(1, order.RemainingCount);
        Assert.Equal(paidResources, player.Resources);
        Assert.Empty(map.Entities.OfType<MobileEntity>());

        SetTerrain(map, default);
        AdvanceUntil(() => system.Orders.Count == 0, system, maximumTicks: 10);

        Infantry unit = Assert.Single(map.Entities.OfType<Infantry>());
        Assert.Equal(ProductionSystem.CreateProducedEntityId(orderId, player.PlayerId, completedCount: 0), unit.Id);
        Assert.Equal(paidResources, player.Resources);
        Assert.Equal(1, order.CompletedCount);
    }

    /// <summary>Uses the replacement map for both deployment obstacles and newly created entities.</summary>
    [Fact]
    public void ReboundProductionDeploysIntoTheCurrentMap()
    {
        GameMap original = CreateMap();
        PlayerProductionState player = CreatePlayer(resources: 1000);
        Building barracks = AddBuilding(original, 75, TilePosition(2, 2), player.PlayerId, 2);
        var system = new ProductionSystem(original, [player]);
        var replacement = new GameMap(original.WidthInTiles, original.HeightInTiles);
        original.RemoveEntity(barracks);
        replacement.AddEntity(barracks);
        SetTerrain(replacement, TerrainAttribute.Impassable);
        system.RebindMap(replacement);
        Guid entityId = CreateId(208);

        Assert.False(system.TryDeployCompletedUnit(entityId, player.PlayerId, barracks.Id, 6));
        Assert.Empty(replacement.Entities.OfType<MobileEntity>());
        Assert.Empty(original.Entities);

        SetTerrain(replacement, default);
        Assert.True(system.TryDeployCompletedUnit(entityId, player.PlayerId, barracks.Id, 6));
        Assert.Equal(entityId, Assert.Single(replacement.Entities.OfType<Infantry>()).Id);
        Assert.Empty(original.Entities);
        Assert.Empty(system.Orders);
        Assert.Equal(1000, player.Resources);
    }

    /// <summary>Sets a uniform terrain rule to close or reopen every possible deployment position.</summary>
    private static void SetTerrain(GameMap map, TerrainAttribute terrain)
    {
        for (int column = 0; column < map.WidthInTiles; column++)
        {
            for (int row = 0; row < map.HeightInTiles; row++)
            {
                map.Tiles[column, row].Terrain = terrain;
            }
        }
    }

    /// <summary>
    /// Creates a map large enough for independent producer and site tiles.
    /// </summary>
    private static GameMap CreateMap()
    {
        var map = new GameMap(8, 8);
        return map;
    }

    /// <summary>
    /// Creates a Remnants production state for player one.
    /// </summary>
    private static PlayerProductionState CreatePlayer(int resources) =>
        new(1, GameSpriteFaction.Remnants, resources);

    /// <summary>
    /// Adds one operational regular building with a deterministic identity.
    /// </summary>
    private static Building AddBuilding(
        GameMap map,
        int definitionId,
        FixedVector2 position,
        int ownerId,
        int identitySeed)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
        var building = new Building(
            position,
            definition.MaximumHitPoints,
            ownerId,
            definition.Id,
            definition.SpriteId);
        building.RestorePersistentState(CreateId(identitySeed));
        map.AddEntity(building);
        return building;
    }

    /// <summary>
    /// Advances a system until a required condition becomes true.
    /// </summary>
    private static void AdvanceUntil(
        Func<bool> condition,
        ProductionSystem system,
        int maximumTicks)
    {
        for (int tick = 0; tick < maximumTicks && !condition(); tick++)
        {
            system.AdvanceTick();
        }

        Assert.True(condition());
    }

    /// <summary>
    /// Returns the top-left world position of one map tile.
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

    /// <summary>
    /// Reproduces the canonical production-order identity used by lockstep commands.
    /// </summary>
    /// <param name="playerId">The issuing player identifier.</param>
    /// <param name="sequence">The player-local command sequence.</param>
    /// <returns>The deterministic order identifier.</returns>
    private static Guid CreateOrderId(int playerId, uint sequence)
    {
        Span<byte> bytes = stackalloc byte[16];
        BitConverter.TryWriteBytes(bytes, playerId);
        BitConverter.TryWriteBytes(bytes[4..], sequence);
        bytes[8] = (byte)GameCommandKind.StartProduct;
        bytes[15] = 0x5A;
        return new Guid(bytes);
    }
}
