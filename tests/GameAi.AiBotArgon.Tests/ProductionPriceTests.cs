/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon.Managers;
using GameAi.AiBotArgon.Managers.Combat;
using GameAi.AiBotArgon.Managers.Production;
using GameAi.AiBotArgon.Managers.Strategy;
using GameAi.AiBotArgon.Managers.Units;
using GameAi.AiBotArgon.Perception;
using GameAi.BuildingPlacement.Common;
using GameCoreLib.Ai;
using GameCoreLib.Combat;
using GameCoreLib.Headless;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Xunit;
using static GameAi.AiBotArgon.Tests.ArgonTestMatch;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Verifies that Argon's budget uses what the game really charges at its skill level.</summary>
public sealed class ProductionPriceTests
{
    /// <summary>Enough resources that no price limits a test.</summary>
    private const int AmpleResources = 50000;

    /// <summary>The number of copies of a test request.</summary>
    private const int Copies = 2;

    /// <summary>A request costs exactly what the order the game creates for it costs.</summary>
    /// <param name="skill">Argon's skill level, one with a surcharge, a normal one and one with a discount.</param>
    [Theory]
    [InlineData(MultiplayerAiSkill.Minimal)]
    [InlineData(MultiplayerAiSkill.Normal)]
    [InlineData(MultiplayerAiSkill.Extreme)]
    public void RequestPriceIsWhatTheGameCharges(MultiplayerAiSkill skill)
    {
        HeadlessMatch match = Create(HeadlessStartingForce.ProducersWithoutHeadquarters, skill: skill, resources: AmpleResources);
        AiWorldView world = View(match);
        int definitionId = BestFighter(world).DefinitionId;
        var request = new ProductionRequest(Guid.NewGuid(), ProductionRequestKind.Produce, definitionId, Copies, BudgetClass.Emergency);
        int price = ProductionBudget.Price(world, request);

        Production(match).Submit(request, new IgnoringClient());
        AiProductionOrderObservation? order = null;
        while (order is null)
        {
            Assert.True(match.CurrentTick < 1000, "The request did not become an order.");
            AdvanceDecision(match);
            order = View(match).OwnOrders.FirstOrDefault(candidate => candidate.DefinitionId == definitionId);
        }

        Assert.Equal(price, Copies * order.TotalCost);
    }

    /// <summary>The price of a building upgrade follows the cost factor as well.</summary>
    [Fact]
    public void UpgradePriceFollowsTheCostFactor()
    {
        HeadlessMatch match = Create(HeadlessStartingForce.ProducersWithoutHeadquarters, skill: MultiplayerAiSkill.Extreme);
        int catalogPrice = UpgradeEffectResolver.GetUpgradeCost(0);
        int expected = match.State.Production.Players[ArgonPlayerId].GetProductionCost(catalogPrice);

        Assert.NotEqual(catalogPrice, expected);
        Assert.Equal(expected, ProductionBudget.UpgradePrice(View(match)));
    }

    /// <summary>
    /// With a discount, resources for two copies at the real price pay for only one at the catalog price, and the army
    /// must order both. The claim of the request on a lower budget class shows how many copies it asked for.
    /// </summary>
    [Fact]
    public void ArmyBatchCountsTheRealPrice()
    {
        const GameSpriteFaction Faction = GameSpriteFaction.Remnants;
        HeadlessMatch match = Create(HeadlessStartingForce.ProducersWithoutHeadquarters, argonFaction: Faction,
            skill: MultiplayerAiSkill.Extreme, resources: AmpleResources);
        AiWorldView world = View(match);
        var commands = new AiCommandIssuer(match.State, ArgonPlayerId, new AiCommandSequenceSource(), _ => true, 0, new AiDecisionScope());
        var worldModel = new WorldModel();
        worldModel.Update(world);
        var context = new DecisionContext(world, commands, worldModel, [.. Player(match).Commander.Managers]);
        IReadOnlyList<EnemyKind> enemies = GroundEnemies(Faction);
        UnitCandidate fighter = BestFighter(world);
        int price = ProductionBudget.Price(world, fighter);
        Assert.True(Copies * price / fighter.Cost < Copies, "The test needs a discount that pays for an extra copy.");

        ProductionManager production = Production(match);
        int freeBefore = production.FreeResources(world, BudgetClass.Surplus);
        // With every place of the army free the army rates by price as BestFighter does.
        new ArmyProduction().Update(context, enemies, [], Copies * price, room: AttackDecision.ArmyLimitUnits);

        Assert.Equal(Copies * price, freeBefore - production.FreeResources(world, BudgetClass.Surplus));
    }

    /// <summary>Only a blocked optional upgrade can lend money to an idle factory.</summary>
    [Fact]
    public void IdleFactoryKeepsSupplyMoneyProtected()
    {
        var match = Create(HeadlessStartingForce.ProducersWithoutHeadquarters);
        var world = View(match);
        int product = BestFighter(world).DefinitionId;
        int price = ProductionBudget.Price(world, product);
        var production = Production(match);
        var client = new IgnoringClient();
        var request = new ProductionRequest(Guid.NewGuid(), ProductionRequestKind.Upgrade,
            CampBuildingSet.Resolve(world.Faction).VehicleFactoryDefinitionId, Class: BudgetClass.Technology);

        production.Reserve(client, BudgetClass.Economy, world.Resources - price + 1);
        Assert.Equal(price - 1, production.IdleFactoryFunds(world, product,
            production.FreeResources(world, BudgetClass.Army)));

        production.Submit(request, client);
        int available = production.FreeResources(world, BudgetClass.Army);
        Assert.Equal(available, production.IdleFactoryFunds(world, product, available));

        production.Reserve(client, BudgetClass.Economy, world.Resources - price);
        Assert.Equal(price, production.IdleFactoryFunds(world, product,
            production.FreeResources(world, BudgetClass.Army)));
    }

    /// <summary>Creates a view of Argon for the current state of a match.</summary>
    /// <param name="match">The match.</param>
    /// <returns>The world view.</returns>
    private static AiWorldView View(HeadlessMatch match) =>
        new(match.State, match.State.Production.Players[ArgonPlayerId], new AiDecisionScope());

    /// <summary>Gets the regular unit Argon would build first against ground vehicles of its own faction.</summary>
    /// <param name="world">The world view of Argon.</param>
    /// <returns>The candidate.</returns>
    private static UnitCandidate BestFighter(AiWorldView world) =>
        UnitChoice.Rank(world, GroundEnemies(world.Faction), needsGround: true, [])[0];

    /// <summary>Describes an enemy that consists of the light assault vehicle of a faction.</summary>
    /// <param name="faction">The enemy's faction.</param>
    /// <returns>The enemy kinds.</returns>
    private static EnemyKind[] GroundEnemies(GameSpriteFaction faction)
    {
        Assert.True(CombatLoadoutResolver.TryResolve(CampBuildingSet.Resolve(faction).LightAssaultVehicleDefinitionId, 0,
            out CombatDefinition? combat));
        return [new EnemyKind(combat, false, 1)];
    }

    /// <summary>A request owner that does not care about the outcome of its command.</summary>
    private sealed class IgnoringClient : IProductionOrderClient
    {
        /// <inheritdoc/>
        public void OnCommandResult(Guid requestId, AiCommandResult result)
        {
        }
    }
}
