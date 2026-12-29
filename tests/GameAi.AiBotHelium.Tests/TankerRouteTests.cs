/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib;
using GameCoreLib.Entity;
using GameCoreLib.Multiplayer;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Verifies both tanker endpoints, inventory membership, replacement buildings, and command budgets.</summary>
public sealed class TankerRouteTests
{
    /// <summary>Assigns the pair for every faction and chooses the first trip according to carried oil.</summary>
    /// <param name="faction">The tanker's faction.</param>
    /// <param name="content">The carried oil.</param>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants, 0)]
    [InlineData(GameSpriteFaction.Ashborn, 0)]
    [InlineData(GameSpriteFaction.Mechanoids, 0)]
    [InlineData(GameSpriteFaction.Remnants, 100)]
    [InlineData(GameSpriteFaction.Ashborn, 100)]
    [InlineData(GameSpriteFaction.Mechanoids, 100)]
    public void SpareTankerReceivesBothEndpoints(GameSpriteFaction faction, int content)
    {
        var scenario = new OilRouteTestScenario(faction);
        Vehicle tanker = scenario.AddTanker(content: content);
        scenario.Update();
        Assert.Equal(2, scenario.Serve().Count);

        Assert.Equal(scenario.Extractor.Id, tanker.AutomaticOilExtractorId);
        Assert.Equal(scenario.Station.Id, tanker.AutomaticPowerStationId);
        Assert.Equal(TankerControlMode.ExplicitRoute, tanker.TankerControlMode);
        Assert.Equal(content > 0 ? scenario.Station.Id : scenario.Extractor.Id, tanker.TankerTargetEntityId);
        scenario.Update();
        Assert.Equal(1, Assert.Single(scenario.Oil.Records).TankerCount);
        Assert.Empty(scenario.Serve());
    }

    /// <summary>Corrects the power station independently of whether the tanker quota is already full.</summary>
    [Fact]
    public void ExistingTankersUseTheirExtractorsPairedStation()
    {
        var scenario = new OilRouteTestScenario();
        Building otherStation = PrototypeTestScenario.AddBuilding(scenario.State, 84, 1, 36, 36);
        scenario.Update();
        int target = Assert.Single(scenario.Oil.Records).TankerTarget;
        for (int index = 1; index <= target; index++)
        {
            Vehicle tanker = scenario.AddTanker(index);
            tanker.AssignTankerShuttle(scenario.Extractor.Id, otherStation.Id);
        }

        scenario.Update();
        Assert.Null(scenario.Oil.WaitingExtractor);
        scenario.Serve(budget: 16);
        Assert.All(scenario.State.Map.Entities.OfType<Vehicle>(), tanker =>
        {
            Assert.Equal(scenario.Station.Id, tanker.AutomaticPowerStationId);
            Assert.Equal(TankerControlMode.ExplicitRoute, tanker.TankerControlMode);
        });
    }

    /// <summary>Updates every assigned tanker when its power station disappears, without forgetting the extractor inventory.</summary>
    [Fact]
    public void ReplacementStationIsPropagatedToAssignedTankers()
    {
        var scenario = new OilRouteTestScenario();
        Vehicle first = scenario.AddTanker();
        Vehicle second = scenario.AddTanker(2, content: 100);
        first.AssignTankerShuttle(scenario.Extractor.Id, scenario.Station.Id);
        second.AssignTankerShuttle(scenario.Extractor.Id, scenario.Station.Id);
        scenario.Update();
        scenario.Serve();

        scenario.State.Map.RemoveEntity(scenario.Station);
        Building replacement = PrototypeTestScenario.AddBuilding(scenario.State, 84, 1, 30, 24);
        scenario.Update();
        Assert.Equal(2, Assert.Single(scenario.Oil.Records).TankerCount);
        Assert.Equal(replacement.Id, Assert.Single(scenario.Oil.Records).PowerStationId);
        Assert.Equal(5, Assert.Single(scenario.Oil.Records).TankerTarget);
        scenario.Serve();
        Assert.Equal(replacement.Id, first.AutomaticPowerStationId);
        Assert.Equal(replacement.Id, second.AutomaticPowerStationId);
        Assert.Equal(replacement.Id, second.TankerTargetEntityId);
    }

    /// <summary>Completes a two-endpoint assignment over two decisions when only one command fits.</summary>
    [Fact]
    public void SingleCommandBudgetMakesProgressAcrossDecisions()
    {
        var scenario = new OilRouteTestScenario();
        Vehicle tanker = scenario.AddTanker();
        scenario.Update();
        Assert.Single(scenario.Serve(budget: 1));
        Assert.Null(tanker.AutomaticOilExtractorId);

        scenario.Update();
        Assert.Equal(1, Assert.Single(scenario.Oil.Records).TankerCount);
        Assert.Single(scenario.Serve(budget: 1));
        Assert.Equal(scenario.Extractor.Id, tanker.AutomaticOilExtractorId);
        Assert.Equal(scenario.Station.Id, tanker.AutomaticPowerStationId);
        Assert.Equal(TankerControlMode.ExplicitRoute, tanker.TankerControlMode);
        scenario.Update();
        Assert.Empty(scenario.Serve(budget: 1));
    }

    /// <summary>Does not remember an assignment or suppress future tanker production when no command is accepted.</summary>
    [Fact]
    public void ExhaustedBudgetDoesNotCreateAnInventoryAssignment()
    {
        var scenario = new OilRouteTestScenario();
        Vehicle tanker = scenario.AddTanker();
        scenario.Update();
        Assert.Empty(scenario.Serve(budget: 0));
        scenario.Update();
        Assert.Equal(0, Assert.Single(scenario.Oil.Records).TankerCount);
        Assert.Null(tanker.AutomaticOilExtractorId);
        Assert.Null(tanker.AutomaticPowerStationId);
        Assert.Equal(2, scenario.Serve().Count);
    }

    /// <summary>Retains membership and delivers the remaining oil after CCE clears an exhausted extractor endpoint.</summary>
    [Fact]
    public void LoadedTankerKeepsItsInventoryUntilTheSourceCanBeRetired()
    {
        var scenario = new OilRouteTestScenario();
        Vehicle tanker = scenario.AddTanker();
        scenario.Update();
        scenario.Serve();
        var patch = new OilPatch(scenario.Extractor.Position, 0, 0);
        patch.RestoreOilState(0, false);
        patch.Occupy(scenario.Extractor.Id);
        scenario.State.Map.AddEntity(patch);
        scenario.Extractor.RestoreOilState(0, false);
        tanker.RestoreTankContent(100);
        tanker.AssignTankerShuttle(null, scenario.Station.Id);
        tanker.ResetTankerAutomation();

        scenario.Update();
        Assert.False(Assert.Single(scenario.Oil.Records).IsDormant);
        Assert.Equal(1, Assert.Single(scenario.Oil.Records).TankerCount);
        Assert.Empty(scenario.Serve());
        Assert.Null(tanker.AutomaticOilExtractorId);

        tanker.RestoreTankContent(0);
        scenario.Update();
        Assert.True(Assert.Single(scenario.Oil.Records).IsDormant);
        Assert.Null(Assert.Single(scenario.Oil.Records).PowerStationId);
        Assert.Equal(GameCommandKind.RecycleBuilding, Assert.Single(scenario.Serve()).Kind);
    }

    /// <summary>Releases the membership after an extractor disappears and reuses the tanker for a new pair.</summary>
    [Fact]
    public void DestroyedExtractorReleasesItsTanker()
    {
        var scenario = new OilRouteTestScenario();
        Vehicle tanker = scenario.AddTanker();
        scenario.Update();
        scenario.Serve();
        scenario.State.Map.RemoveEntity(scenario.Extractor);
        Building replacement = PrototypeTestScenario.AddBuilding(scenario.State, 87, 1, 12, 36);
        scenario.Update();
        scenario.Serve();
        scenario.Update();

        Assert.Equal(replacement.Id, tanker.AutomaticOilExtractorId);
        Assert.Equal(scenario.Station.Id, tanker.AutomaticPowerStationId);
        Assert.Equal(1, Assert.Single(scenario.Oil.Records).TankerCount);
    }

    /// <summary>Moves only a surplus tanker to the waiting extractor, carrying both endpoints into the new assignment.</summary>
    /// <param name="hasOil">Whether the waiting extractor already has oil ready.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SurplusTankerSuppliesTheNextExtractor(bool hasOil)
    {
        var scenario = new OilRouteTestScenario();
        scenario.Update();
        int target = Assert.Single(scenario.Oil.Records).TankerTarget;
        for (int index = 1; index <= target + 1; index++)
        {
            Vehicle tanker = scenario.AddTanker(index);
            tanker.AssignTankerShuttle(scenario.Extractor.Id, scenario.Station.Id);
            tanker.SetExplicitTankerRoute(true);
        }

        Building otherExtractor = PrototypeTestScenario.AddBuilding(scenario.State, 87, 1, 40, 24);
        Building otherStation = PrototypeTestScenario.AddBuilding(scenario.State, 84, 1, 40, 36);
        if (!hasOil)
        {
            otherExtractor.RestoreOilState(0, false);
        }
        scenario.Update();
        Assert.Equal(otherExtractor.Id, scenario.Oil.WaitingExtractor!.ExtractorId);
        Assert.Equal(2, scenario.Serve().Count);
        scenario.Update();

        Assert.Equal(target, scenario.Oil.Records.Single(record => record.ExtractorId == scenario.Extractor.Id).TankerCount);
        Assert.Equal(1, scenario.Oil.Records.Single(record => record.ExtractorId == otherExtractor.Id).TankerCount);
        Vehicle reassigned = Assert.Single(scenario.State.Map.Entities.OfType<Vehicle>(),
            tanker => tanker.AutomaticOilExtractorId == otherExtractor.Id);
        Assert.Equal(otherStation.Id, reassigned.AutomaticPowerStationId);
    }

    /// <summary>Defers route correction until loading has finished rather than stopping the transfer early.</summary>
    [Fact]
    public void LoadingTankerFinishesTransferBeforeChangingItsRoute()
    {
        var scenario = new OilRouteTestScenario();
        Vehicle tanker = scenario.AddTanker();
        tanker.AssignTankerShuttle(scenario.Extractor.Id, scenario.Station.Id);
        tanker.AssignManualTankerTarget(scenario.Extractor.Id, powerStation: false);
        tanker.BeginTankerLoading();
        scenario.Update();

        Assert.Empty(scenario.Serve());
        Assert.Equal(TankerState.Loading, tanker.TankerState);
        Assert.Null(tanker.PendingTankerTargetEntityId);

        tanker.RestoreTankContent(Vehicle.MaximumTankerContent);
        tanker.ResetTankerAutomation();
        scenario.Update();
        Assert.Single(scenario.Serve());
        Assert.Equal(TankerControlMode.ExplicitRoute, tanker.TankerControlMode);
        Assert.Equal(scenario.Station.Id, tanker.TankerTargetEntityId);
    }

    /// <summary>Keeps the paired endpoints through repeated loading, unloading, and return trips in the actual simulation.</summary>
    /// <param name="faction">The producing faction.</param>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void ExplicitPairCompletesRepeatedOilDeliveries(GameSpriteFaction faction)
    {
        var scenario = new OilRouteTestScenario(faction);
        Vehicle tanker = scenario.AddTanker();
        PrototypeTestScenario.AddBuilding(scenario.State, scenario.Roles.Camp.PowerStationDefinitionId, 1, 32, 30);
        PrototypeTestScenario.AddBuilding(scenario.State, scenario.Roles.Camp.OilExtractorDefinitionId, 1, 40, 30);
        scenario.Update();
        scenario.Serve();

        while (scenario.State.CurrentTick < 5 * 60 * GameRules.TicksPerSecond &&
            scenario.State.Production.Players[1].EarnedResources < 2 * Vehicle.MaximumTankerContent)
        {
            scenario.State.ApplyTick(scenario.State.CurrentTick + 1, []);
            if (scenario.State.CurrentTick % GameRules.TicksPerSecond == 0)
            {
                scenario.Update();
                Assert.Empty(scenario.Serve());
            }

            Assert.Equal(scenario.Extractor.Id, tanker.AutomaticOilExtractorId);
            Assert.Equal(scenario.Station.Id, tanker.AutomaticPowerStationId);
            Assert.Equal(TankerControlMode.ExplicitRoute, tanker.TankerControlMode);
        }

        Assert.True(scenario.State.Production.Players[1].EarnedResources >= 2 * Vehicle.MaximumTankerContent,
            $"Only {scenario.State.Production.Players[1].EarnedResources} resources were delivered; tanker state: {tanker.TankerState}.");
    }
}
