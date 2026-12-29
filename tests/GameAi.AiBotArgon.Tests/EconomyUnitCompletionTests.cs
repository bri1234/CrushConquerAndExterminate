/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using System.Reflection;
using GameAi.AiBotArgon.BuildGoals;
using GameAi.AiBotArgon.Managers.Opening;
using GameAi.BuildingPlacement.Common;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Xunit;
using static GameAi.AiBotArgon.Tests.ArgonTestMatch;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Verifies that waiting for produced units blocks the next economy step without duplicating orders.</summary>
public sealed class EconomyUnitCompletionTests
{
    /// <summary>A waiting unit step advances only after a newly produced unit appears.</summary>
    /// <remarks>The test supplies a short goal plan to isolate a waiting unit goal.</remarks>
    [Fact]
    public void UnitOrderIsIssuedOnceAndStepWaitsForNewUnit()
    {
        HeadlessMatch match = Create(HeadlessStartingForce.DeployedBase, argonFaction: GameSpriteFaction.Mechanoids);
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids);
        BuildingDefinition factoryDefinition = BuildingDefinitionCatalog.Get(camp.VehicleFactoryDefinitionId);
        match.State.Map.AddEntity(new Building(FixedVector2.FromPixels(
            50 * MapTile.WidthInPixels, 50 * MapTile.HeightInPixels),
            factoryDefinition.MaximumHitPoints, ArgonPlayerId, factoryDefinition.Id, factoryDefinition.SpriteId)
        {
            State = StructureState.Operational,
        });

        int vehicleTypeTwo = ProductionDefinitionCatalog.All.Single(product =>
            product.Faction == GameSpriteFaction.Mechanoids && product.Kind == ProductionProductKind.Vehicle &&
            product.SidebarIconIndex == 20).DefinitionId;
        HashSet<Guid> initialIds = match.State.Map.Entities.OfType<MobileEntity>()
            .Where(unit => unit.OwnerId == ArgonPlayerId && unit.DefinitionId == vehicleTypeTwo)
            .Select(unit => unit.Id).ToHashSet();

        var plan = new BuildGoalPlan();
        BuildGoal unitGoal = plan.ProduceNewUnits(vehicleTypeTwo, 1);
        plan.Build(camp.ResearchBuildingDefinitionId).After(unitGoal.Completed);
        typeof(OpeningManager).GetField("_goals", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(Opening(match), new BuildGoalRunner(plan));

        while (!match.State.Production.Orders.Any(order => order.PlayerId == ArgonPlayerId &&
                   order.DefinitionId == vehicleTypeTwo))
        {
            Assert.True(match.CurrentTick < 1000, "The unit order never started.");
            AdvanceDecision(match);
        }

        AdvanceDecision(match);
        Assert.Equal(0, match.State.Production.Orders.Count(order =>
            order.PlayerId == ArgonPlayerId && order.DefinitionId == camp.ResearchBuildingDefinitionId));

        while (!match.State.Map.Entities.OfType<MobileEntity>().Any(unit =>
                   unit.OwnerId == ArgonPlayerId && unit.DefinitionId == vehicleTypeTwo &&
                   !initialIds.Contains(unit.Id)))
        {
            Assert.True(match.CurrentTick < 4000, "The unit never completed.");
            ProductionOrder order = Assert.Single(match.State.Production.Orders, order =>
                order.PlayerId == ArgonPlayerId && order.DefinitionId == vehicleTypeTwo);
            Assert.Equal(1, order.RemainingCount + order.CompletedCount);
            Assert.DoesNotContain(match.State.Production.Orders, order =>
                order.PlayerId == ArgonPlayerId && order.DefinitionId == camp.ResearchBuildingDefinitionId);
            AdvanceDecision(match);
        }

        while (!match.State.Production.Orders.Any(order =>
                   order.PlayerId == ArgonPlayerId && order.DefinitionId == camp.ResearchBuildingDefinitionId))
        {
            Assert.True(match.CurrentTick < 5000, "The research order never started.");
            AdvanceDecision(match);
        }

        Assert.DoesNotContain(match.State.Production.Orders, order =>
            order.PlayerId == ArgonPlayerId && order.DefinitionId == vehicleTypeTwo);
    }
}
