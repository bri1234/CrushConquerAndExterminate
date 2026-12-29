using GameAi.AiBotNeon.Managers.Demand;
using GameAi.AiBotNeon.Managers.Economy;
using GameAi.AiBotNeon.Managers.Strategy;
using GameAi.AiBotNeon.Strategy;
using GameAi.BuildOrder;
using GameAi.EconomyModel;
using GameCoreLib;
using GameCoreLib.Ai.Support;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.SpriteFiles;
using Xunit;
using static GameAi.AiBotNeon.Tests.NeonTestMatch;

namespace GameAi.AiBotNeon.Tests;

/// <summary>Exercises dynamic demand and permitted observations in actual headless matches.</summary>
public sealed class StrategyManagerTests
{
    /// <summary>Each faction progresses beyond bootstrap and receives growing, stable desired totals.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void LiveStrategyPublishesChangingGoalsForEveryFaction(GameSpriteFaction faction)
    {
        HeadlessMatch match = Create(faction, economy: true);
        var strategy = Strategy(match);
        var demand = Demand(match);
        var initial = demand.Demand.Goals.OfType<EconomyUnitGoal>().Single();
        Assert.Equal(StrategyKind.Bootstrap, strategy.Controller.Current!.Kind);
        Assert.Equal(12, initial.Count);
        Assert.True(AdvanceUntil(match, () => strategy.LastObservation is { WasEconomyEstablished: true } &&
            strategy.Controller.Current?.Kind != StrategyKind.Bootstrap, maximumTicks: 15000));
        AdvanceUntil(match, () => false, maximumTicks: Math.Max(match.CurrentTick + 1, 125 * GameRules.TicksPerSecond));

        var updated = demand.Demand.Goals.OfType<EconomyUnitGoal>().Single(goal => goal.ProductId == initial.ProductId);
        Assert.Equal(initial.Id, updated.Id);
        Assert.True(updated.Count > initial.Count);
        Assert.True(demand.Demand.HasCapacityTargets);
        Assert.Equal(StrategyFeatureEncoder.Count, strategy.LastFeatures.Count);
        Assert.Equal(0, Economy(match).RejectedActions);
        Assert.Contains(Player(match).DescribeState(), entry => entry.Source == nameof(StrategyManager));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Losing an operational station immediately publishes recovery and restores real income.</summary>
    [Fact]
    public void StationLossBypassesHoldAndRestoresIncome()
    {
        HeadlessMatch match = Create(economy: true, resources: 12000);
        var strategy = Strategy(match);
        Assert.True(AdvanceUntil(match, () => strategy.LastObservation?.WasEconomyEstablished == true &&
            match.State.Production.Players[PlayerId].EarnedResources > 0, maximumTicks: 15000));
        int stationId = Economy(match).LastContext!.Definitions.Roles[BuildOrderRoles.PowerStation];
        Building station = match.State.Map.Entities.OfType<Building>().First(building =>
            building.OwnerId == PlayerId && building.DefinitionId == stationId && building.State == StructureState.Operational);
        station.ApplyDamage(station.HitPoints);
        Assert.True(AdvanceUntil(match, () => strategy.Controller.Current?.Kind == StrategyKind.Recovery,
            maximumTicks: match.CurrentTick + 100));
        Assert.Equal(0, Demand(match).ResourceReserve);
        Assert.Contains(Demand(match).Demand.Goals.OfType<EconomyBuildingGoal>(), goal =>
            goal.ProductId == stationId && goal.Priority == EconomyGoalPriority.Urgent);
        long earnedAfterLoss = match.State.Production.Players[PlayerId].EarnedResources;
        Assert.True(AdvanceUntil(match, () => match.State.Map.Entities.OfType<Building>().Any(building =>
            building.OwnerId == PlayerId && building.Id != station.Id && building.DefinitionId == stationId && building.State == StructureState.Operational) &&
            match.State.Production.Players[PlayerId].EarnedResources > earnedAfterLoss, maximumTicks: 30000));
        Assert.Equal(0, Economy(match).RejectedActions);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>A witnessed combat loss is counted once and immediately reopens urgent replacement demand.</summary>
    [Fact]
    public void WitnessedUnitLossTriggersReplacementOnce()
    {
        HeadlessMatch match = Create(economy: true);
        AdvanceUntil(match, () => false, maximumTicks: 50);
        Infantry infantry = match.State.Map.Entities.OfType<Infantry>().First(unit => unit.OwnerId == PlayerId);
        infantry.ApplyDamage(infantry.HitPoints);
        Assert.True(AdvanceUntil(match, () => Strategy(match).LastObservation?.RecentUnitLosses == 1, maximumTicks: 150));
        Assert.Equal(StrategyKind.Replacement, Strategy(match).Controller.Current!.Kind);
        AdvanceUntil(match, () => false, maximumTicks: 250);
        Assert.Equal(1, Strategy(match).LastObservation!.RecentUnitLosses);
        Assert.Equal(0, Demand(match).ResourceReserve);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Exhausting the current source opens recovery and permits a different visible oil patch.</summary>
    [Fact]
    public void ExhaustedSourceRequestsAReplacementRoute()
    {
        HeadlessMatch match = Create(economy: true);
        Assert.True(AdvanceUntil(match, () => Strategy(match).LastObservation?.WasEconomyEstablished == true, maximumTicks: 15000));
        OilPatch source = match.State.Map.Entities.OfType<OilPatch>().Single(patch => patch.OccupyingExtractorId is { } id &&
            match.State.Map.Entities.OfType<Building>().Any(building => building.Id == id && building.OwnerId == PlayerId));
        var extractor = match.State.Map.Entities.OfType<Building>().Single(building => building.Id == source.OccupyingExtractorId);
        extractor.RestoreOilState(0, false);
        Assert.True(source.OilContent > 0); // Deployment leaves the covered patch's original reserve unchanged.
        Assert.True(AdvanceUntil(match, () => Strategy(match).Controller.Current?.Kind == StrategyKind.Recovery,
            maximumTicks: match.CurrentTick + 100));
        Assert.DoesNotContain(source.Id, Demand(match).AllowedExpansionSourceIds!);
        Assert.Equal(0, Strategy(match).LastObservation!.ActiveSources);
        Assert.NotEmpty(Demand(match).AllowedExpansionSourceIds!);
        Assert.True(Demand(match).Demand.Capacity.AllowsInvestment);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Hidden enemies are absent, a scouting sighting is remembered, and its confidence subsequently expires.</summary>
    [Fact]
    public void EnemyMemoryRespectsFogAndExpires()
    {
        HeadlessMatch match = Create(economy: true, standingCamp: true, fogOfWar: MultiplayerFogOfWarMode.LineOfSight);
        var strategy = Strategy(match);
        AdvanceUntil(match, () => false, maximumTicks: 50);
        Assert.Equal(0, strategy.LastObservation!.VisibleEnemyStrength);
        Assert.Equal(0, strategy.LastObservation.RememberedEnemyStrength);
        Infantry scout = match.State.Map.Entities.OfType<Infantry>().First(unit => unit.OwnerId == PlayerId);
        Infantry enemy = match.State.Map.Entities.OfType<Infantry>().First(unit => unit.OwnerId != PlayerId);
        scout.Position = FixedVector2.FromPixels(70 * MapTile.WidthInPixels, 80 * MapTile.HeightInPixels);
        enemy.Position = FixedVector2.FromPixels(72 * MapTile.WidthInPixels, 80 * MapTile.HeightInPixels);
        Assert.True(AdvanceUntil(match, () => strategy.LastObservation!.VisibleEnemyStrength > 0, maximumTicks: 150));
        scout.Position = FixedVector2.FromPixels(20 * MapTile.WidthInPixels, 20 * MapTile.HeightInPixels);
        Assert.True(AdvanceUntil(match, () => strategy.LastObservation!.VisibleEnemyStrength == 0 &&
            strategy.LastObservation.RememberedEnemyStrength > 0, maximumTicks: 250));
        double remembered = strategy.LastObservation!.RememberedEnemyStrength;
        AdvanceUntil(match, () => false, maximumTicks: match.CurrentTick + 65 * GameRules.TicksPerSecond);
        Assert.True(remembered > 0);
        Assert.Equal(0, strategy.LastObservation!.RememberedEnemyStrength);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Local hostile sightings restrict deployment and the economy receives exactly those source permissions.</summary>
    [Fact]
    public void ThreatenedSourcesAreExcludedFromEconomicDeployment()
    {
        HeadlessMatch match = Create(economy: true, standingCamp: true);
        AdvanceUntil(match, () => false, maximumTicks: 50);
        var permitted = Strategy(match).LastObservation!.Sources.First(source => source.Allowed && !source.Own);
        OilPatch patch = match.State.Map.Entities.OfType<OilPatch>().Single(source => source.Id == permitted.EntityId);
        patch.ExtractOil(123);
        Infantry enemy = match.State.Map.Entities.OfType<Infantry>().First(unit => unit.OwnerId != PlayerId);
        enemy.Position = patch.Position;
        Assert.True(AdvanceUntil(match, () => !Demand(match).AllowedExpansionSourceIds!.Contains(patch.Id), maximumTicks: 150));
        var captured = Economy(match).LastContext!;
        var threatened = Assert.Single(captured.Observation.Sources, source => source.Oil == patch.OilContent);
        Assert.DoesNotContain(threatened.Id, captured.Constraints.AllowedExpansionSourceIds);
        Assert.Equal(Demand(match).AllowedExpansionSourceIds!.Count, captured.Constraints.AllowedExpansionSourceIds.Count);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Gets the player with independently retained strategy and economy state.</summary>
    private static NeonPlayerAi Player(HeadlessMatch match) => match.ComputerPlayers.OfType<NeonPlayerAi>().Single();

    /// <summary>Gets the live strategy manager.</summary>
    private static StrategyManager Strategy(HeadlessMatch match) => Player(match).Commander.Managers.OfType<StrategyManager>().Single();

    /// <summary>Gets the complete demand publisher.</summary>
    private static DemandManager Demand(HeadlessMatch match) => Player(match).Commander.Managers.OfType<DemandManager>().Single();

    /// <summary>Gets economic command execution and its last admitted source permissions.</summary>
    private static EconomyManager Economy(HeadlessMatch match) => Player(match).Commander.Managers.OfType<EconomyManager>().Single();
}
