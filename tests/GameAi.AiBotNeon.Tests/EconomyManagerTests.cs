/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotNeon.Managers.Demand;
using GameAi.AiBotNeon.Managers.Economy;
using GameAi.BuildingPlacement.CampLayout;
using GameAi.BuildingPlacement.Common;
using GameAi.EconomyModel;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Xunit;
using static GameAi.AiBotNeon.Tests.NeonTestMatch;

namespace GameAi.AiBotNeon.Tests;

/// <summary>Exercises actual neural economic decisions with the shared Argon camp placement.</summary>
public sealed class EconomyManagerTests
{
    /// <summary>Every faction loads the trained model, expands its economy and produces requested infantry.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void TrainedNetworkBuildsTheCampAndProducesInfantry(GameSpriteFaction faction)
    {
        var observer = new OpeningObserver();
        HeadlessMatch match = Create(faction, observer: observer, economy: true);
        CampBuildingSet camp = CampBuildingSet.Resolve(faction);
        EconomyManager economy = Economy(match);
        int initialInfantry = InfantryCount(match);

        Assert.Equal(4544, economy.ParameterCount);
        Assert.Empty(match.CreateResult().AiFailures);
        bool produced = AdvanceUntil(match, () => InfantryCount(match) >= initialInfantry + 8 &&
            match.State.Production.Players[PlayerId].EarnedResources > 0, maximumTicks: 30000);
        Assert.True(match.CreateResult().AiFailures.Count == 0, string.Join("\n", match.CreateResult().AiFailures));
        Assert.True(produced,
            $"No infantry growth for {faction}: {DescribeRanking(economy.LastContext!)}");

        Assert.True(Opening(match).IsCompleted);
        Assert.Contains(match.State.Map.Entities.OfType<Building>(), building => building.OwnerId == PlayerId &&
            building.DefinitionId == camp.PowerStationDefinitionId && building.State == StructureState.Operational);
        Assert.Contains(match.State.Map.Entities.OfType<Vehicle>(), unit => unit.OwnerId == PlayerId &&
            unit.DefinitionId == camp.TankerDefinitionId);
        Assert.True(economy.AcceptedActions > 0);
        Assert.True(match.State.Production.Players[PlayerId].EarnedResources > 0);
        Assert.Equal(0, economy.RejectedActions);
        Assert.Contains(observer.Decisions, decision => decision.Source == "EconomyManager" && decision.Decision == "NeuralDecision");
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>The first station uses the selected camp anchor, not the adapter's old nearest-free search.</summary>
    [Fact]
    public void FirstPowerStationUsesThePlannedCampSite()
    {
        HeadlessMatch match = Create(economy: true);
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        var planned = Opening(match).Site!.PowerStationAnchor;

        Assert.True(AdvanceUntil(match, () => match.State.Map.Entities.OfType<Building>().Any(building =>
            building.OwnerId == PlayerId && building.DefinitionId == camp.PowerStationDefinitionId), maximumTicks: 10000));
        Building station = match.State.Map.Entities.OfType<Building>().Single(building =>
            building.OwnerId == PlayerId && building.DefinitionId == camp.PowerStationDefinitionId);
        Assert.Equal(planned, AiGeometry.GetTile(station.Position));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>A blocked preferred site stays selectable, is cleared, and subsequently receives the building.</summary>
    [Fact]
    public void NeuralConstructionClearsTheSelectedSiteBeforeBuilding()
    {
        var observer = new OpeningObserver();
        HeadlessMatch match = Create(observer: observer);
        Assert.True(AdvanceUntil(match, () => Opening(match).IsCompleted));
        var site = Opening(match).Site!;
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        Infantry blocker = match.State.Map.Entities.OfType<Infantry>().First(unit => unit.OwnerId == PlayerId);
        blocker.Position = AiGeometry.GetPosition(BuildingSiteChecker.GetBounds(camp.PowerStationDefinitionId,
            site.PowerStationAnchor).Center);
        var demand = new EconomyDemand([new EconomyUnitGoal(Guid.NewGuid(),
            GameEconomyDefinitions.Capture().Roles["InfantryType1"], 60)]);
        Player(match).Commander.Managers.OfType<DemandManager>().Single().Publish(demand);

        bool built = AdvanceUntil(match, () => match.State.Map.Entities.OfType<Building>().Any(building =>
            building.OwnerId == PlayerId && building.DefinitionId == camp.PowerStationDefinitionId), maximumTicks: 15000);
        Assert.True(match.CreateResult().AiFailures.Count == 0, string.Join("\n", match.CreateResult().AiFailures));
        Assert.True(built, $"No station: {System.Text.Json.JsonSerializer.Serialize(observer.Decisions.TakeLast(4))}");
        Assert.True(Economy(match).WaitingForPlacementActions > 0);
        Assert.Contains(observer.Decisions, decision => decision.Source == "EconomyManager" && decision.Decision == "ClearBuildingSite");
        Building station = match.State.Map.Entities.OfType<Building>().Single(building =>
            building.OwnerId == PlayerId && building.DefinitionId == camp.PowerStationDefinitionId);
        Assert.Equal(site.PowerStationAnchor, AiGeometry.GetTile(station.Position));
        Assert.Equal(0, Economy(match).RejectedActions);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Losing the starting extractor permits replacement spending after the headquarters becomes operational.</summary>
    [Fact]
    public void EconomyCanRecoverAnOpeningWithoutItsStartingExtractor()
    {
        HeadlessMatch match = Create(economy: true);
        Vehicle extractor = match.State.Map.Entities.OfType<Vehicle>().Single(unit => unit.OwnerId == PlayerId &&
            AiDeployableVehicles.IsMobileOilExtractor(unit.DefinitionId));
        match.State.Map.RemoveEntity(extractor);
        AdvanceUntil(match, () => false, maximumTicks: 1500);

        Assert.False(Opening(match).IsCompleted);
        Assert.NotNull(Economy(match).LastContext);
        Assert.True(Economy(match).AcceptedActions > 0);
        Assert.True(match.State.Production.Players[PlayerId].Resources < 5000);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>A withdrawn demand results in no new economy commitments.</summary>
    [Fact]
    public void EmptyDemandDoesNotStartProduction()
    {
        HeadlessMatch match = Create();
        Assert.True(AdvanceUntil(match, () => Opening(match).IsCompleted));
        AdvanceUntil(match, () => false, maximumTicks: 3000);

        Assert.Equal(0, Economy(match).AcceptedActions);
        Assert.DoesNotContain(match.State.Production.Orders, order => order.PlayerId == PlayerId);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Players share weights but do not share policies, demand or execution reservations.</summary>
    [Fact]
    public void PlayersHaveIndependentEconomyState()
    {
        HeadlessMatch first = Create(economy: true);
        HeadlessMatch second = Create();
        Assert.NotSame(Economy(first), Economy(second));
        Assert.NotSame(Economy(first).Placement, Economy(second).Placement);
        AdvanceUntil(first, () => false, maximumTicks: 5000);
        AdvanceUntil(second, () => false, maximumTicks: 5000);

        Assert.True(Economy(first).AcceptedActions > 0);
        Assert.Equal(0, Economy(second).AcceptedActions);
        Assert.Empty(first.CreateResult().AiFailures);
        Assert.Empty(second.CreateResult().AiFailures);
    }

    /// <summary>Equal initial conditions reproduce economy commands and the complete simulation state.</summary>
    [Fact]
    public void NeuralEconomyIsRepeatable()
    {
        HeadlessMatch first = Create(economy: true);
        HeadlessMatch second = Create(economy: true);
        AdvanceUntil(first, () => false, maximumTicks: 6000);
        AdvanceUntil(second, () => false, maximumTicks: 6000);

        Assert.Equal(first.CreateResult().StateHash, second.CreateResult().StateHash);
        Assert.Equal(Economy(first).AcceptedActions, Economy(second).AcceptedActions);
        Assert.Empty(first.CreateResult().AiFailures);
        Assert.Empty(second.CreateResult().AiFailures);
    }

    /// <summary>Reports the economic inputs and ranked alternatives when a live production regression fails.</summary>
    private static string DescribeRanking(EconomyDecisionContext context)
    {
        using var stream = typeof(NeonPlayerAi).Assembly.GetManifestResourceStream("Neon.EconomyModel")!;
        var model = NeuralEconomyModel.Load(stream);
        return System.Text.Json.JsonSerializer.Serialize(new
        {
            context.Observation,
            context.Demand,
            Candidates = EconomyActionCandidates.Create(context).Select(candidate => new
            {
                candidate.Action, candidate.GoalId,
                Score = model.Score(EconomyFeatureEncoder.Encode(context, candidate)),
                Features = EconomyFeatureEncoder.Encode(context, candidate),
            }),
        });
    }

    /// <summary>Gets the retained Neon player.</summary>
    private static NeonPlayerAi Player(HeadlessMatch match) => match.ComputerPlayers.OfType<NeonPlayerAi>().Single();

    /// <summary>Gets the player's independent economy manager.</summary>
    private static EconomyManager Economy(HeadlessMatch match) => Player(match).Commander.Managers.OfType<EconomyManager>().Single();

    /// <summary>Counts living infantry of the controlled player.</summary>
    private static int InfantryCount(HeadlessMatch match) => match.State.Map.Entities.OfType<Infantry>()
        .Count(unit => unit.OwnerId == PlayerId && !unit.IsDestroyed);
}
