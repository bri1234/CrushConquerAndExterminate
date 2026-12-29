/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Knowledge;
using GameAi.AiBotHelium.Orders;
using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Map.Analysis;
using GameCoreLib.Multiplayer;
using GameCoreLib.Production;
using Xunit;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Verifies the execution gates and progressive payment of the order processor.</summary>
public sealed class OrderExecutionTests
{
    /// <summary>Starts units with any income, an urgent priority, or resources strictly above 3000.</summary>
    /// <param name="income">The income value.</param>
    /// <param name="resources">The available resources.</param>
    /// <param name="priority">The order priority.</param>
    /// <param name="expected">Whether execution is permitted.</param>
    [Theory]
    [InlineData(1, 0, 0, true)]
    [InlineData(1, 1, 2, true)]
    [InlineData(0, 0, 90, true)]
    [InlineData(0, 3000, 90, true)]
    [InlineData(0, 3000, 89, false)]
    [InlineData(0, 3000, 2, false)]
    [InlineData(0, 3001, 2, true)]
    [InlineData(0, 0, 2, false)]
    public void UnitsUseTheOriginalIncomeGate(int income, int resources, int priority, bool expected)
    {
        var (state, _) = PrototypeTestScenario.Create(resources: resources);
        var orders = new OrderList();
        orders.AddUnit(priority, 53);

        List<GameCommand> commands = Process(state, orders, income);

        Assert.Equal(expected ? 1 : 0, commands.Count);
        if (expected)
        {
            state.ApplyTick(1, commands);
            Assert.Equal(53, Assert.Single(state.Production.Orders).DefinitionId);
        }
    }

    /// <summary>Starts buildings with one resource but still requires the quiet-time or priority gate.</summary>
    /// <param name="resources">The available resources.</param>
    /// <param name="priority">The order priority.</param>
    /// <param name="expected">Whether construction may start immediately.</param>
    [Theory]
    [InlineData(0, 100, false)]
    [InlineData(1, 81, true)]
    [InlineData(1, 80, false)]
    public void BuildingsKeepTheirResourceAndQuietTimeGates(int resources, int priority, bool expected)
    {
        var (state, _) = PrototypeTestScenario.Create(resources: resources);
        var orders = new OrderList();
        orders.AddBuilding(priority, 75);

        List<GameCommand> commands = Process(state, orders, income: 1);

        Assert.Equal(expected ? 1 : 0, commands.Count);
        if (expected)
        {
            state.ApplyTick(1, commands);
            Assert.Equal(75, Assert.Single(state.Production.Orders).DefinitionId);
        }
    }

    /// <summary>Starts a low-priority construction with one resource after the quiet period and claims the single building slot.</summary>
    [Fact]
    public void LowPriorityBuildingsDoNotReserveTheirPrice()
    {
        var (state, _) = PrototypeTestScenario.Create(resources: 1);
        var home = new HomeDefense();
        UpdateHome(state, home);
        for (int tick = 1; tick <= HomeDefense.QuietTicksBeforeBuilding; tick++)
        {
            state.ApplyTick(tick, []);
        }

        UpdateHome(state, home);
        Assert.True(home.AllowsLowPriorityBuildings);
        var orders = new OrderList();
        orders.AddBuilding(21, 75);
        orders.AddBuilding(22, 99);

        GameCommand command = Assert.Single(Process(state, orders, income: 1, home: home));

        Assert.Equal(99, command.DefinitionId);
        state.ApplyTick(state.CurrentTick + 1, [command]);
        ProductionOrder construction = Assert.Single(state.Production.Orders);
        Assert.Equal(99, construction.DefinitionId);
        Assert.True(construction.RemainingCost > state.Production.Players[1].Resources);
    }

    /// <summary>Ignores the unpaid cost of existing jobs and never queues another unit in a busy factory.</summary>
    [Fact]
    public void ExistingDebtDoesNotBlockAFreeProducer()
    {
        var (state, busyFactory) = PrototypeTestScenario.Create(resources: 1);
        Building freeFactory = PrototypeTestScenario.AddBuilding(state, 78, 1, 36, 12, 3);
        ProductionOrder existing = state.Production.StartProduct(Guid.NewGuid(), 1, busyFactory.Id, 54);
        var orders = new OrderList();
        orders.AddUnit(2, 53);
        orders.AddUnit(1, 53);

        GameCommand command = Assert.Single(Process(state, orders, income: 1));

        Assert.Equal(freeFactory.Id, command.UnitId);
        Assert.Equal(1, existing.RemainingCount);
        state.ApplyTick(1, [command]);
        Assert.Equal(2, state.Production.Orders.Count);
        Assert.True(state.Production.Orders.Sum(order => order.RemainingCost) > state.Production.Players[1].Resources);
    }

    /// <summary>Starts an upgrade without money and claims CCE's single upgrade slot before commands are applied.</summary>
    [Fact]
    public void OnlyTheHighestPriorityUpgradeClaimsTheSlot()
    {
        var (state, factory) = PrototypeTestScenario.Create(resources: 0);
        PrototypeTestScenario.AddBuilding(state, 99, 1, 36, 24);
        PrototypeTestScenario.AddBuilding(state, 99, 1, 36, 36);
        var orders = new OrderList();
        Building headquarters = state.Map.Entities.OfType<Building>().Single(building => building.DefinitionId == 72);
        orders.AddUpgrade(51, factory.DefinitionId, factory.Id);
        orders.AddUpgrade(52, headquarters.DefinitionId, headquarters.Id);

        GameCommand command = Assert.Single(Process(state, orders, income: 1));

        Assert.Equal(GameCommandKind.StartBuildingUpgrade, command.Kind);
        Assert.Equal(headquarters.Id, command.TargetEntityId);
        state.ApplyTick(1, [command]);
        Assert.Equal(headquarters.Id, Assert.Single(state.Production.Orders).TargetEntityId);
    }

    /// <summary>Leaves an already active upgrade intact, even when its full price is unpaid.</summary>
    [Fact]
    public void RunningUpgradeKeepsTheSlot()
    {
        var (state, factory) = PrototypeTestScenario.Create(resources: 0);
        Building research = PrototypeTestScenario.AddBuilding(state, 99, 1, 36, 24);
        ProductionOrder existing = state.Production.StartBuildingUpgrade(Guid.NewGuid(), 1, research.Id, factory.Id);
        Building headquarters = state.Map.Entities.OfType<Building>().Single(building => building.DefinitionId == 72);
        var orders = new OrderList();
        orders.AddUpgrade(52, headquarters.DefinitionId, headquarters.Id);

        Assert.Empty(Process(state, orders, income: 1));
        Assert.Same(existing, Assert.Single(state.Production.Orders));
    }

    /// <summary>Does not claim the upgrade slot when a higher-priority target is unavailable.</summary>
    [Fact]
    public void UnavailableUpgradeLeavesTheSlotForTheNextOrder()
    {
        var (state, factory) = PrototypeTestScenario.Create(resources: 0);
        PrototypeTestScenario.AddBuilding(state, 99, 1, 36, 24);
        var orders = new OrderList();
        orders.AddUpgrade(53, 81, Guid.Empty);
        orders.AddUpgrade(51, factory.DefinitionId, factory.Id);

        GameCommand command = Assert.Single(Process(state, orders, income: 1));

        Assert.Equal(factory.Id, command.TargetEntityId);
        state.ApplyTick(1, [command]);
        Assert.Equal(factory.Id, Assert.Single(state.Production.Orders).TargetEntityId);
    }

    /// <summary>Continues past an unavailable higher-priority producer and spends the remaining budget in priority order.</summary>
    [Fact]
    public void UnavailableOrdersDoNotBlockLowerOnes()
    {
        var (state, _) = PrototypeTestScenario.Create(factoryLevel: 2, resources: 1);
        PrototypeTestScenario.AddBuilding(state, 75, 1, 36, 12);
        var orders = new OrderList();
        orders.AddUnit(85, 130); // Transporter requires factory level 4.
        orders.AddUnit(2, 6);
        orders.AddUnit(1, 53);

        GameCommand command = Assert.Single(Process(state, orders, income: 1, budget: 1));

        Assert.Equal(6, command.DefinitionId);
        state.ApplyTick(1, [command]);
        Assert.Equal(6, Assert.Single(state.Production.Orders).DefinitionId);
    }

    /// <summary>Finishes a unit started with one resource by resuming the existing order after another delivery.</summary>
    [Fact]
    public void ProductionWaitsAtZeroAndResumesWithIncome()
    {
        var (state, _) = PrototypeTestScenario.Create(resources: 1);
        var orders = new OrderList();
        orders.AddUnit(2, 53);
        state.ApplyTick(1, Process(state, orders, income: 1));
        ProductionOrder production = Assert.Single(state.Production.Orders);
        for (int tick = 0; tick < 60; tick++)
        {
            state.Production.AdvanceTick();
        }

        Assert.Equal(0, state.Production.Players[1].Resources);
        int unpaid = production.RemainingCost;
        Assert.Equal(production.TotalCost - 1, unpaid);
        Assert.Empty(Process(state, orders, income: 1));
        for (int tick = 0; tick < 60; tick++)
        {
            state.Production.AdvanceTick();
        }

        Assert.Equal(unpaid, production.RemainingCost);
        state.Production.Players[1].AddResources(unpaid);
        for (int tick = 0; tick < 1000 && state.Production.Orders.Count > 0; tick++)
        {
            state.Production.AdvanceTick();
        }

        Assert.Empty(state.Production.Orders);
        Assert.Equal(0, state.Production.Players[1].Resources);
        Assert.Equal(unpaid, state.Production.Players[1].EarnedResources);
        Assert.Equal(53, Assert.Single(state.Map.Entities.OfType<MobileEntity>()).DefinitionId);
    }

    /// <summary>Collects a decision's commands without applying them, preserving the real host's snapshot semantics.</summary>
    /// <param name="state">The authoritative state used for validation.</param>
    /// <param name="orders">The orders in priority order.</param>
    /// <param name="income">The income value.</param>
    /// <param name="budget">The command budget.</param>
    /// <param name="home">The measured building pause, or an initially quiet-time-blocked camp.</param>
    /// <returns>The accepted commands.</returns>
    private static List<GameCommand> Process(LockstepGameState state, OrderList orders, int income, int budget = 8,
        HomeDefense? home = null)
    {
        var (issuer, commands) = PrototypeTestScenario.Issuer(state, new AiCommandSequenceSource(), budget);
        PrototypeTestScenario.Processor(state).Process(orders, PrototypeTestScenario.World(state), issuer, income, home ?? new HomeDefense());
        Assert.Equal(0, issuer.RejectedCommandCount);
        return commands;
    }

    /// <summary>Measures the quiet period with the same observations as a complete Helium decision.</summary>
    /// <param name="state">The authoritative state.</param>
    /// <param name="home">The retained camp measurements.</param>
    private static void UpdateHome(LockstepGameState state, HomeDefense home)
    {
        AiWorldView world = PrototypeTestScenario.World(state);
        HeliumRoles roles = HeliumRoles.Resolve(world.Faction);
        AiMapSnapshot snapshot = world.CreateMapSnapshot(ignoreFogOfWar: true);
        AiMapView map = snapshot.MapView;
        RegionMap regions = RegionMap.Create(map.WidthInTiles, map.HeightInTiles, map.GetTerrain);
        RegionGraph graph = RegionGraph.Create(regions, map.GetTerrain);
        home.Update(world, new Situation(world, snapshot, roles, graph), new DamageMemory(), roles, graph);
    }
}
