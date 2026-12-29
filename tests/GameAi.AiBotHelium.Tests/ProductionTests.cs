/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Knowledge;
using GameAi.AiBotHelium.Orders;
using GameCoreLib;
using GameCoreLib.Combat;
using GameCoreLib.Headless;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Verifies the transporter rule and the unit production in headless matches.</summary>
public sealed class ProductionTests
{
    /// <summary>Applies Helium's economy to its slot while passive players retain normal production.</summary>
    [Fact]
    public void MatchInitializesProductionFactorsForHeliumOnly()
    {
        HeadlessMatch match = HeliumTestMatch.Create(skill: MultiplayerAiSkill.Extreme);
        PlayerProductionState helium = match.State.Production.Players[HeliumTestMatch.HeliumPlayerId];
        PlayerProductionState opponent = match.State.Production.Players[HeliumTestMatch.OpponentPlayerId];

        Assert.Equal(75, helium.ProductionCostPercent);
        Assert.Equal(85, helium.ProductionTimePercent);
        Assert.Equal(100, opponent.ProductionCostPercent);
        Assert.Equal(100, opponent.ProductionTimePercent);
    }

    /// <summary>The match time within which the unit orders must appear.</summary>
    private const int MaximumTicks = 25 * 60 * GameRules.TicksPerSecond;

    private static readonly HeliumRoles Roles = HeliumRoles.Resolve(GameSpriteFaction.Remnants);

    /// <summary>
    /// Asks for a transporter only while not every class reaches the enemy buildings, with an income
    /// value of 2, below <c>min(6, 2 · factories)</c> and below half the number of vehicles.
    /// </summary>
    /// <param name="reachMask">The reach mask of the enemy buildings.</param>
    /// <param name="incomeValue">The income value.</param>
    /// <param name="transporters">The own transporters.</param>
    /// <param name="vehicles">The own vehicles.</param>
    /// <param name="factories">The number of barracks and of vehicle factories each.</param>
    /// <param name="expected">Whether a transporter is expected.</param>
    [Theory]
    [InlineData(2, 2, 0, 2, 1, true)]
    [InlineData(7, 2, 0, 2, 1, false)]
    [InlineData(2, 1, 0, 2, 1, false)]
    [InlineData(2, 2, 1, 2, 1, false)]
    [InlineData(2, 2, 1, 4, 1, true)]
    [InlineData(2, 2, 4, 20, 1, false)]
    [InlineData(2, 2, 5, 20, 3, true)]
    [InlineData(2, 2, 6, 20, 3, false)]
    public void ATransporterIsOrderedWhenTheEnemyIsHardToReach(int reachMask, int incomeValue, int transporters,
        int vehicles, int factories, bool expected)
    {
        var orders = new OrderList();
        TransporterRule.AddOrder(orders, Roles, CreateFacts() with
        {
            EnemyReachMask = reachMask,
            IncomeValue = incomeValue,
            TransporterCount = transporters,
            OwnVehicleCount = vehicles,
            BarracksCount = factories,
            VehicleFactoryCount = factories,
        });

        Assert.Equal(expected, orders.Orders.Contains(
            new HeliumOrder(TransporterRule.Priority, HeliumOrderKind.Unit, Roles.TransporterDefinitionId)));
    }

    /// <summary>Asks for no transporter while it is locked or no enemy building exists.</summary>
    /// <param name="unlocked">Whether the transporter is unlocked.</param>
    /// <param name="hasEnemyBuildings">Whether an enemy building exists.</param>
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void ATransporterNeedsItsUnlockAndAnEnemyBuilding(bool unlocked, bool hasEnemyBuildings)
    {
        var orders = new OrderList();
        TransporterRule.AddOrder(orders, Roles, CreateFacts() with
        {
            UnlockedDefinitionIds = unlocked ? new HashSet<int> { Roles.TransporterDefinitionId } : new HashSet<int>(),
            HasEnemyBuildings = hasEnemyBuildings,
        });

        Assert.Empty(orders.Orders);
    }

    /// <summary>
    /// Produces infantry and orders combat vehicles without AI failures. The vehicle factory
    /// builds requested tankers first, as their priority is higher.
    /// </summary>
    [Fact]
    public void TheCampProducesCombatUnits()
    {
        HeadlessMatch match = HeliumTestMatch.Create(startingForce: HeadlessStartingForce.DeployedBase);
        HeliumBrain brain = HeliumTestMatch.Player(match).Brain;
        int startInfantry = CountOwnArmed(brain, DamageClass.Infantry);

        while ((CountOwnArmed(brain, DamageClass.Infantry) <= startInfantry || !OrdersCombatVehicles(brain)) &&
               match.CurrentTick < MaximumTicks)
        {
            HeliumTestMatch.AdvanceDecision(match);
        }

        Assert.True(CountOwnArmed(brain, DamageClass.Infantry) > startInfantry);
        Assert.True(OrdersCombatVehicles(brain), "No combat vehicle ordered within 25 minutes.");
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Chooses only hovercraft and aircraft and no infantry when deep water separates the enemy.</summary>
    [Fact]
    public void AcrossDeepWaterOnlyHovercraftAreChosen()
    {
        HeadlessMatch match = HeliumTestMatch.Create(
            heliumFaction: GameSpriteFaction.Mechanoids,
            startingForce: HeadlessStartingForce.DeployedBase,
            map: HeliumTestMap.Divided);
        HeliumBrain brain = HeliumTestMatch.Player(match).Brain;

        while (GetCombatOrders(brain).Length == 0 && match.CurrentTick < MaximumTicks)
        {
            HeliumTestMatch.AdvanceDecision(match);
        }

        int[] combatOrders = GetCombatOrders(brain);
        Assert.NotEmpty(combatOrders);
        Assert.All(combatOrders, definitionId =>
        {
            Assert.Equal(brain.Roles!.Camp.VehicleFactoryDefinitionId, ProductionDefinitionCatalog.Get(definitionId).ProducerDefinitionId);
            Assert.NotEqual(0, UnitDefinitionCatalog.Get(definitionId).MovementMask & RegionGraph.WaterEdgeMask);
        });
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Counts Helium's armed units of one target class.</summary>
    /// <param name="brain">Helium's brain after a decision.</param>
    /// <param name="targetClass">The target class.</param>
    /// <returns>The number of armed units of that class, 0 before the first decision.</returns>
    private static int CountOwnArmed(HeliumBrain brain, DamageClass targetClass) =>
        brain.Situation?.OwnUnits.Count(unit => DefinitionTraits.IsArmed(unit) &&
            DefinitionTraits.GetTargetClass(unit.DefinitionId, DamageClass.Vehicle) == targetClass) ?? 0;

    /// <summary>Gets whether the latest order list asks the vehicle factory for a combat unit.</summary>
    /// <param name="brain">Helium's brain after a decision.</param>
    /// <returns>Whether an armed vehicle-factory product is ordered.</returns>
    private static bool OrdersCombatVehicles(HeliumBrain brain) =>
        GetCombatOrders(brain).Any(definitionId =>
            ProductionDefinitionCatalog.Get(definitionId).ProducerDefinitionId == brain.Roles!.Camp.VehicleFactoryDefinitionId);

    /// <summary>Gets the armed units of the latest order list.</summary>
    /// <param name="brain">Helium's brain after a decision.</param>
    /// <returns>The ordered armed units.</returns>
    private static int[] GetCombatOrders(HeliumBrain brain) =>
        brain.Orders?.Orders
            .Where(order => order.Kind == HeliumOrderKind.Unit && DefinitionTraits.IsArmed(order.DefinitionId))
            .Select(order => order.DefinitionId)
            .ToArray() ?? [];

    /// <summary>Creates the facts of a camp whose transporter is unlocked and whose enemy sits behind water.</summary>
    /// <returns>The facts.</returns>
    private static ProductionFacts CreateFacts() => new()
    {
        EnemyForces = new CombatProfile().CreateNormalized(),
        HasEnemyBuildings = true,
        EnemyReachMask = RegionGraph.WaterEdgeMask,
        UnlockedDefinitionIds = new HashSet<int> { Roles.TransporterDefinitionId },
        VehicleFactoryCount = 1,
        BarracksCount = 1,
        OwnVehicleCount = 2,
        IncomeValue = 2,
    };
}
