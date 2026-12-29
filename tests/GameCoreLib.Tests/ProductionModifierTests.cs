/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies per-player production discounts, durations, refunds, and deterministic persistence.</summary>
public sealed class ProductionModifierTests
{
    /// <summary>Checks actual payment and completion time for every production entry point.</summary>
    [Theory]
    [InlineData("unit")]
    [InlineData("building")]
    [InlineData("prototype")]
    [InlineData("upgrade")]
    [InlineData("headquarters")]
    public void AllProductsCostLessAndCompleteSooner(string product)
    {
        var normalPlayer = new PlayerProductionState(1, GameSpriteFaction.Remnants, 10000);
        PlayerProductionState discountedPlayer = CreateDiscountedPlayer();
        var normalMap = new GameMap(32, 32);
        var discountedMap = new GameMap(32, 32);
        var normal = new ProductionSystem(normalMap, [normalPlayer]);
        var discounted = new ProductionSystem(discountedMap, [discountedPlayer]);
        ProductionOrder normalOrder = StartOrder(normal, normalMap, product);
        ProductionOrder discountedOrder = StartOrder(discounted, discountedMap, product);

        Assert.Equal(normalOrder.TotalCost * 75 / 100, discountedOrder.TotalCost);
        int normalTicks = Complete(normal);
        int discountedTicks = Complete(discounted);

        // The fixed-point scheduler and whole-second durations round down.
        Assert.InRange(discountedTicks, normalTicks * 45 / 100, normalTicks * 55 / 100);
        Assert.Equal(10000 - normalOrder.TotalCost, normalPlayer.Resources);
        Assert.Equal(10000 - discountedOrder.TotalCost, discountedPlayer.Resources);
    }

    /// <summary>Charges each queued copy once and returns only the unfinished copy's actual payment.</summary>
    [Fact]
    public void QueueAndCancellationUseDiscountedPayments()
    {
        PlayerProductionState player = CreateDiscountedPlayer();
        var map = new GameMap(32, 32);
        var system = new ProductionSystem(map, [player]);
        ProductionOrder order = StartOrder(system, map, "unit");
        Assert.Same(order, system.StartProduct(Guid.NewGuid(), 1, order.ProducerEntityId, 6, quantity: 2));
        for (int tick = 0; tick < 2000 && (order.CompletedCount < 1 || order.PaidCost == 0); tick++)
        {
            system.AdvanceTick();
        }

        Assert.Equal(1, order.CompletedCount);
        Assert.True(order.PaidCost > 0);
        system.CancelOrder(order.Id, 1);

        Assert.Empty(system.Orders);
        Assert.Equal(10000 - 75, player.Resources);
        Assert.Equal(0, player.EarnedResources);
    }

    /// <summary>Retains factors and active production across snapshots, including later orders and recycling.</summary>
    [Fact]
    public void SnapshotContinuesDiscountedProductionAndRecyclingDeterministically()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState([CreateDiscountedPlayer()], 42);
        Building barracks = AddBuilding(state.Map, 75, 2, 2);
        state.ApplyTick(1, [GameCommand.StartProduct(1, 1, barracks.Id, 6)]);
        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(GameStateSnapshotCodec.Serialize(state));
        Assert.Equal(75, restored.Production.Players[1].ProductionCostPercent);
        Assert.Equal(50, restored.Production.Players[1].ProductionTimePercent);

        int finalTick = 600 + BuildingDefinitionCatalog.Get(75).ConstructionDurationTicks;
        for (int tick = 2; tick <= finalTick; tick++)
        {
            GameCommand[] commands = tick switch
            {
                300 => [GameCommand.StartProduct(1, 2, barracks.Id, 6)],
                600 => [GameCommand.RecycleBuilding(1, 3, barracks.Id)],
                _ => [],
            };
            state.ApplyTick(tick, commands);
            restored.ApplyTick(tick, commands);
            Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
        }

        Assert.Empty(state.Production.Orders);
        Assert.Equal(2, state.Map.Entities.OfType<Infantry>().Count());
        Assert.DoesNotContain(state.Map.Entities, entity => entity.Id == barracks.Id);
        Assert.Equal(10000 - 2 * 75 + 225, state.Production.Players[1].Resources);
        Assert.Equal(0, state.Production.Players[1].EarnedResources);
    }

    /// <summary>Includes both immutable factors in the deterministic state hash.</summary>
    [Theory]
    [InlineData(75, 100)]
    [InlineData(100, 50)]
    public void EachFactorChangesTheStateHash(int costPercent, int timePercent)
    {
        LockstepGameState normal = LockstepGameState.CreateInitialState(
            [new PlayerProductionState(1, GameSpriteFaction.Remnants, 10000)], 42);
        LockstepGameState modified = LockstepGameState.CreateInitialState(
            [new PlayerProductionState(1, GameSpriteFaction.Remnants, 10000,
                productionCostPercent: costPercent, productionTimePercent: timePercent)], 42);

        Assert.NotEqual(GameStateHasher.Compute(normal), GameStateHasher.Compute(modified));
    }

    /// <summary>Rejects invalid percentages and keeps tiny positive products producible.</summary>
    [Fact]
    public void FactorsArePositiveAndScaledValuesHaveValidMinimums()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlayerProductionState(
            1, GameSpriteFaction.Remnants, 0, productionCostPercent: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlayerProductionState(
            1, GameSpriteFaction.Remnants, 0, productionTimePercent: -1));
        PlayerProductionState player = CreateDiscountedPlayer();
        Assert.Equal(0, player.GetProductionCost(0));
        Assert.Equal(1, player.GetProductionCost(1));
        Assert.Equal(1, player.GetProductionTimeSeconds(1));
    }

    /// <summary>Creates a funded player with Helium's production factors.</summary>
    private static PlayerProductionState CreateDiscountedPlayer() =>
        new(1, GameSpriteFaction.Remnants, 10000, productionCostPercent: 75, productionTimePercent: 50);

    /// <summary>Starts one representative product through its public production entry point.</summary>
    private static ProductionOrder StartOrder(ProductionSystem system, GameMap map, string product)
    {
        Guid orderId = Guid.NewGuid();
        switch (product)
        {
            case "unit":
                Building barracks = AddBuilding(map, 75, 2, 2);
                return system.StartProduct(orderId, 1, barracks.Id, 6);
            case "building":
                Building headquarters = AddBuilding(map, 72, 2, 2);
                return system.StartProduct(orderId, 1, headquarters.Id, 75,
                    placementPosition: Position(5, 2), constructionSiteId: Guid.NewGuid());
            case "prototype":
                Building factory = AddBuilding(map, 78, 2, 2);
                factory.RestoreUpgradeLevel(5);
                AddBuilding(map, 81, 10, 10).RestoreUpgradeLevel(5);
                var design = new PrototypeConfiguration(PrototypeChassisSize.Large, 9).WithSupportModule(33, true);
                system.SavePrototypeDesign(1, factory.Id, 0, design);
                return system.StartPrototypeProduct(orderId, 1, factory.Id, 0);
            case "upgrade":
                Building target = AddBuilding(map, 75, 2, 2);
                Building research = AddBuilding(map, 99, 10, 10);
                return system.StartBuildingUpgrade(orderId, 1, research.Id, target.Id);
            case "headquarters":
                return system.StartHeadquartersReconstruction(orderId, 1, 72,
                    BuildingDefinitionCatalog.Get(72).Footprint.GetAnchorPosition(12, 12), Guid.NewGuid());
            default:
                throw new ArgumentOutOfRangeException(nameof(product));
        }
    }

    /// <summary>Adds an operational Remnants building.</summary>
    private static Building AddBuilding(GameMap map, int definitionId, int x, int y)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
        var building = new Building(Position(x, y), definition.MaximumHitPoints, 1, definition.Id, definition.SpriteId);
        building.RestorePersistentState(Guid.NewGuid());
        map.AddEntity(building);
        return building;
    }

    /// <summary>Converts a tile coordinate into world pixels.</summary>
    private static FixedVector2 Position(int x, int y) =>
        FixedVector2.FromPixels(x * MapTile.WidthInPixels, y * MapTile.HeightInPixels);

    /// <summary>Finishes all production and returns the elapsed simulation ticks.</summary>
    private static int Complete(ProductionSystem system)
    {
        int ticks = 0;
        while (system.Orders.Count > 0 && ticks < 10000)
        {
            system.AdvanceTick();
            ticks++;
        }

        Assert.Empty(system.Orders);
        return ticks;
    }
}
