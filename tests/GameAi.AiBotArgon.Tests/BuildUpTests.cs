/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/


using GameAi.AiBotArgon.Managers;
using GameAi.AiBotArgon.Managers.Combat;
using GameAi.AiBotArgon.Managers.Production;
using GameAi.AiBotArgon.Perception;
using GameAi.BuildingPlacement.Common;
using GameCoreLib.Ai;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;
using static GameAi.AiBotArgon.Tests.ArgonTestMatch;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Verifies the build-up after the opening: the budget classes and the camp standard.</summary>
public sealed class BuildUpTests
{
    /// <summary>The enemy start, which a ring of rock keeps out of the army's reach.</summary>
    private static readonly Point EnemyStart = new(100, 100);

    /// <summary>
    /// A request keeps its price from every lower class and leaves the higher ones alone, and so does a reservation.
    /// </summary>
    [Fact]
    public void WaitingRequestsKeepTheirPriceFromLowerClasses()
    {
        HeadlessMatch match = Create();
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        var scope = new AiDecisionScope();
        var world = new AiWorldView(match.State, match.State.Production.Players[ArgonPlayerId], scope);
        var production = new ProductionManager();
        var client = new IgnoringClient();
        int uncommitted = ProductionBudget.Uncommitted(world);
        int factoryPrice = ProductionDefinitionCatalog.Get(camp.VehicleFactoryDefinitionId).Cost;

        production.Submit(new ProductionRequest(Guid.NewGuid(), ProductionRequestKind.Build,
            camp.VehicleFactoryDefinitionId, Class: BudgetClass.Rebuild), client);
        production.Reserve(client, BudgetClass.Economy, 300);

        Assert.Equal(uncommitted, production.FreeResources(world, BudgetClass.Emergency));
        Assert.Equal(uncommitted, production.FreeResources(world, BudgetClass.Rebuild));
        Assert.Equal(uncommitted - factoryPrice, production.FreeResources(world, BudgetClass.Economy));
        Assert.Equal(uncommitted - factoryPrice - 300, production.FreeResources(world, BudgetClass.Army));

        production.Reserve(client, BudgetClass.Economy, 0);
        Assert.Equal(uncommitted - factoryPrice, production.FreeResources(world, BudgetClass.Army));
        scope.Invalidate();
    }

    /// <summary>
    /// After the opening, a destroyed vehicle factory and research building are built again, and the vehicle factory
    /// gets its level back.
    /// </summary>
    [Fact]
    public void DestroyedVehicleFactoryAndResearchBuildingAreRebuilt()
    {
        HeadlessMatch match = Create(isRock: IsWallAroundEnemy);
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        AdvanceUntil(match, () => Opening(match).IsCompleted, 75000);
        match.State.Production.Players[ArgonPlayerId].AddResources(10000);

        foreach (int definitionId in new[] { camp.VehicleFactoryDefinitionId, camp.ResearchBuildingDefinitionId })
        {
            Building building = Assert.Single(match.State.Map.Entities.OfType<Building>(), candidate =>
                candidate.OwnerId == ArgonPlayerId && candidate.DefinitionId == definitionId);
            match.State.Map.RemoveEntity(building);
        }

        int lostTick = match.CurrentTick;
        AdvanceUntil(match, () => Level(match, camp.VehicleFactoryDefinitionId) >= 2 &&
            Level(match, camp.ResearchBuildingDefinitionId) >= 0, lostTick + 6000);

        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// After the opening, a lost headquarters is replaced: the vehicle factory reaches the mobile headquarters' level,
    /// the vehicle is built and deployed, and the camp standard rebuilds the weapons building lost with it.
    /// </summary>
    [Fact]
    public void LostHeadquartersIsReplacedByAMobileHeadquarters()
    {
        HeadlessMatch match = Create(isRock: IsWallAroundEnemy);
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        AdvanceUntil(match, () => Opening(match).IsCompleted, 75000);
        match.State.Production.Players[ArgonPlayerId].AddResources(20000);

        foreach (int definitionId in new[] { camp.HeadquartersDefinitionId, camp.WeaponsBuildingDefinitionId })
        {
            Building building = Assert.Single(match.State.Map.Entities.OfType<Building>(), candidate =>
                candidate.OwnerId == ArgonPlayerId && candidate.DefinitionId == definitionId);
            match.State.Map.RemoveEntity(building);
        }

        int lostTick = match.CurrentTick;
        AdvanceUntil(match, () => Level(match, camp.HeadquartersDefinitionId) >= 0 &&
            Level(match, camp.WeaponsBuildingDefinitionId) >= 0, lostTick + 18000);

        Assert.True(Level(match, camp.VehicleFactoryDefinitionId) >= 5);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// With money to spare after the opening, a busy factory gets a second one of its kind, which reaches the level of
    /// the first and works on an army batch of the same product while the first one does.
    /// </summary>
    /// <remarks>
    /// The enemy is out of reach, so the army gets an empty field as its target: without a rally it would not form.
    /// The first squad clears the field and drops it as its target, which ends the army's production, so the field
    /// is given again in every decision.
    /// </remarks>
    [Fact]
    public void BusyFactoryGetsASecondOneThatWorksAtTheSameTime()
    {
        HeadlessMatch match = Create(isRock: IsWallAroundEnemy);
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        AdvanceUntil(match, () => Opening(match).IsCompleted, 75000);
        match.State.Production.Players[ArgonPlayerId].AddResources(30000);
        CombatManager combat = Player(match).Commander.Managers.OfType<CombatManager>().Single();

        int[] factories = [camp.VehicleFactoryDefinitionId, camp.InfantryFactoryDefinitionId];
        AdvanceUntil(match, () =>
        {
            combat.SetAttackTarget(new Point(60, 40));
            return factories.Any(definitionId => BusyFactories(match, definitionId) == 2);
        }, match.CurrentTick + 12000);

        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Counts the own factories of a kind that work on orders of one and the same product.</summary>
    /// <remarks>
    /// Camp and army take turns with their batches, and a tanker is another product, so two factories building the
    /// same fighter at once means two army batches.
    /// </remarks>
    private static int BusyFactories(HeadlessMatch match, int definitionId)
    {
        HashSet<Guid> factories = [.. match.State.Map.Entities.OfType<Building>()
            .Where(building => building.OwnerId == ArgonPlayerId && building.DefinitionId == definitionId &&
                building.State == StructureState.Operational)
            .Select(building => building.Id)];
        return match.State.Production.Orders
            .Where(order => order.PlayerId == ArgonPlayerId && order.Kind == ProductionOrderKind.Product &&
                factories.Contains(order.ProducerEntityId))
            .GroupBy(order => order.DefinitionId)
            .Select(orders => orders.Select(order => order.ProducerEntityId).Distinct().Count())
            .DefaultIfEmpty(0)
            .Max();
    }

    /// <summary>Gets the highest level of an operational own building, or minus one without one.</summary>
    private static int Level(HeadlessMatch match, int definitionId) =>
        match.State.Map.Entities.OfType<Building>()
            .Where(building => building.OwnerId == ArgonPlayerId && building.DefinitionId == definitionId &&
                building.State == StructureState.Operational)
            .Select(building => building.UpgradeLevel)
            .DefaultIfEmpty(-1)
            .Max();

    /// <summary>Selects a ring of rock around the enemy start.</summary>
    private static bool IsWallAroundEnemy(Point tile) =>
        Math.Max(Math.Abs(tile.X - EnemyStart.X), Math.Abs(tile.Y - EnemyStart.Y)) is >= 10 and <= 14;

    /// <summary>Advances decisions until a state appears.</summary>
    private static void AdvanceUntil(HeadlessMatch match, Func<bool> condition, int maximumTicks)
    {
        while (!condition())
        {
            Assert.True(match.CurrentTick < maximumTicks, "The expected state was not reached.");
            AdvanceDecision(match);
        }
    }

    /// <summary>A production client that ignores the command results.</summary>
    private sealed class IgnoringClient : IProductionOrderClient
    {
        /// <inheritdoc/>
        public void OnCommandResult(Guid requestId, AiCommandResult result)
        {
        }
    }
}
