/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Economy;
using GameAi.AiBotHelium.Knowledge;
using GameAi.AiBotHelium.Orders;
using GameAi.BuildingPlacement.Common;
using GameCoreLib.Headless;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Verifies the order list, the first orders of a camp and the tanker target.</summary>
public sealed class OrderTests
{
    /// <summary>Orders requests by priority and preserves insertion order for ties.</summary>
    [Fact]
    public void TheListSortsByPriorityAndKeepsEqualOnesInOrder()
    {
        var orders = new OrderList();
        orders.AddBuilding(80, 75);
        orders.AddUnit(100, 45);
        orders.AddBuilding(80, 78);
        orders.AddUpgrade(54, 84, Guid.NewGuid());
        orders.AddUnit(85, 45);

        Assert.Equal([100, 85, 80, 80, 54], orders.Orders.Select(order => order.Priority));
        Assert.Equal([75, 78], orders.Orders.Where(order => order.Priority == 80).Select(order => order.DefinitionId));
    }

    /// <summary>Drops orders beyond the pool of 32 order nodes.</summary>
    [Fact]
    public void TheListTakesThirtyTwoOrdersAtMost()
    {
        var orders = new OrderList();
        for (int index = 0; index < OrderList.Capacity + 5; index++)
        {
            orders.AddUnit(index, 6);
        }

        Assert.Equal(OrderList.Capacity, orders.Orders.Count);
    }

    /// <summary>Orders the barracks in the first decision, but starts it only after ten quiet seconds.</summary>
    [Fact]
    public void TheBarracksWaitsForTenQuietSeconds()
    {
        HeadlessMatch match = HeliumTestMatch.Create(startingForce: HeadlessStartingForce.DeployedBase);
        CampBuildingSet camp = HeliumRoles.Resolve(GameSpriteFaction.Remnants).Camp;
        HeliumTestMatch.AdvanceDecision(match);
        HeliumBrain brain = HeliumTestMatch.Player(match).Brain;
        Assert.NotNull(brain.Orders);

        Assert.Contains(new HeliumOrder(80, HeliumOrderKind.Building, camp.InfantryFactoryDefinitionId), brain.Orders.Orders);
        Assert.False(HasProductionOrder(match, camp.InfantryFactoryDefinitionId));

        while (!HasProductionOrder(match, camp.InfantryFactoryDefinitionId))
        {
            HeliumTestMatch.AdvanceDecision(match);
        }

        Assert.True(match.CurrentTick >= HomeDefense.QuietTicksBeforeBuilding);
    }

    /// <summary>Orders the power station of a new extractor with priority 100, ahead of every other order.</summary>
    [Fact]
    public void ANewExtractorAsksForItsPowerStationFirst()
    {
        HeadlessMatch match = HeliumTestMatch.Create(startingForce: HeadlessStartingForce.DeployedBase);
        CampBuildingSet camp = HeliumRoles.Resolve(GameSpriteFaction.Remnants).Camp;
        HeliumBrain brain = HeliumTestMatch.Player(match).Brain;
        while (brain.Oil.Records.Count == 0)
        {
            HeliumTestMatch.AdvanceDecision(match);
        }

        Assert.NotNull(brain.Orders);
        Guid extractor = Assert.Single(brain.Oil.Records).ExtractorId;
        Assert.Equal(new HeliumOrder(100, HeliumOrderKind.Building, camp.PowerStationDefinitionId, extractor), brain.Orders.Orders[0]);
        Assert.Equal(0, brain.Oil.IncomeValue);
    }

    /// <summary>Needs one tanker per 96 Manhattan pixels between extractor and power station, from two to five.</summary>
    /// <param name="distanceInPixels">The horizontal distance in pixels.</param>
    /// <param name="expected">The expected tanker target.</param>
    [Theory]
    [InlineData(0, 2)]
    [InlineData(287, 2)]
    [InlineData(288, 3)]
    [InlineData(400, 4)]
    [InlineData(2000, 5)]
    public void TheTankerTargetGrowsWithTheDistance(int distanceInPixels, int expected)
    {
        Assert.Equal(expected, OilSupply.GetTankerTarget(
            FixedVector2.FromPixels(100, 100),
            FixedVector2.FromPixels(100 + distanceInPixels, 100)));
    }

    /// <summary>Gets whether Helium has a production order for one product.</summary>
    /// <param name="match">The running match.</param>
    /// <param name="definitionId">The product definition.</param>
    /// <returns>Whether such an order exists.</returns>
    private static bool HasProductionOrder(HeadlessMatch match, int definitionId) =>
        match.State.Production.Orders.Any(order =>
            order.PlayerId == HeliumTestMatch.HeliumPlayerId && order.Kind == ProductionOrderKind.Product &&
            order.DefinitionId == definitionId);
}
