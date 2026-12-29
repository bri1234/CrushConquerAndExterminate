/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon.Managers.Supply;
using GameAi.BuildingPlacement.Common;
using GameCoreLib.Ai.Support;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;
using static GameAi.AiBotArgon.Tests.ArgonTestMatch;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Verifies that Argon expands and repairs its oil economy once the opening's oil route stands.</summary>
public sealed class SupplyManagerTests
{
    /// <summary>
    /// At Extreme, the mobile extractor of the second route is ordered once the opening's tanker is produced, while the
    /// opening still builds the rest of the camp.
    /// </summary>
    [Fact]
    public void ExpansionStartsBeforeTheOpeningCompletes()
    {
        HeadlessMatch match = Create(skill: MultiplayerAiSkill.Extreme);
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);

        while (!HasOrder(match, camp.MobileOilExtractorDefinitionId) && !Opening(match).IsCompleted &&
               match.CurrentTick < 75000)
        {
            AdvanceDecision(match);
        }

        Assert.True(HasOrder(match, camp.MobileOilExtractorDefinitionId), "No mobile extractor was ordered.");
        Assert.True(Opening(match).IsEconomyComplete);
        Assert.False(Opening(match).IsCompleted);
        SupplyManager supply = Player(match).Commander.Managers.OfType<SupplyManager>().Single();
        Assert.True(supply.HasPendingRouteParts);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// At Extreme, the power station of the second route is ordered together with its mobile extractor, so that it is
    /// under way before the extractor leaves the factory instead of after the extractor deployed.
    /// </summary>
    [Fact]
    public void ExpansionPowerStationIsOrderedBeforeItsExtractorLeavesTheFactory()
    {
        HeadlessMatch match = Create(skill: MultiplayerAiSkill.Extreme);
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        while (!Opening(match).IsEconomyComplete && match.CurrentTick < 75000)
        {
            AdvanceDecision(match);
        }

        Vehicle? extractor = null;
        while (extractor is null && match.CurrentTick < 120000)
        {
            AdvanceDecision(match);
            extractor = match.State.Map.Entities.OfType<Vehicle>().FirstOrDefault(vehicle =>
                vehicle.OwnerId == ArgonPlayerId && vehicle.DefinitionId == camp.MobileOilExtractorDefinitionId);
        }

        Assert.NotNull(extractor);
        Assert.True(HasOrder(match, camp.PowerStationDefinitionId) || PowerStations(match, camp).Length >= 2,
            "The power station of the new route was not ordered before its extractor was produced.");
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// At Extreme, a second route starts and, once every route is supplied, reserves nothing; a lost station is
    /// rebuilt, and an exhausted source is retired.
    /// </summary>
    [Fact]
    public void BuildsSecondSuppliedOilRoute()
    {
        // Argon would otherwise attack the passive opponent and decide the match before the station is lost.
        HeadlessMatch match = Create(isRock: EnclosesOpponent, skill: MultiplayerAiSkill.Extreme);
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        SupplyManager supply = Player(match).Commander.Managers.OfType<SupplyManager>().Single();

        while (!Opening(match).IsEconomyComplete && match.CurrentTick < 75000)
        {
            AdvanceDecision(match);
        }

        Assert.True(Opening(match).IsEconomyComplete, "The opening's oil route was not completed.");

        while (supply.SuppliedRouteCount < 2 && match.CurrentTick < 120000)
        {
            AdvanceDecision(match);
        }

        Building[] buildings = match.State.Map.Entities.OfType<Building>()
            .Where(building => building.OwnerId == ArgonPlayerId &&
                building.State == StructureState.Operational).ToArray();
        Assert.Equal(2, buildings.Count(building => building.DefinitionId == camp.OilExtractorDefinitionId));
        Assert.Equal(2, buildings.Count(building => building.DefinitionId == camp.PowerStationDefinitionId));
        Assert.Equal(2, supply.SuppliedRouteCount);

        while ((supply.UndersuppliedRouteCount > 0 || supply.HasPendingRouteParts) && match.CurrentTick < 150000)
        {
            AdvanceDecision(match);
        }

        Assert.Equal(0, supply.UndersuppliedRouteCount);
        Assert.Equal(0, supply.ReservedResources);

        int stationCount = OperationalPowerStations(match, camp);
        Building lostStation = buildings.Where(building =>
            building.DefinitionId == camp.PowerStationDefinitionId).Last();
        match.State.Map.RemoveEntity(lostStation);
        int recoveryDeadline = match.CurrentTick + 30000;
        while (OperationalPowerStations(match, camp) < stationCount && match.CurrentTick < recoveryDeadline)
        {
            AdvanceDecision(match);
        }

        Assert.True(OperationalPowerStations(match, camp) >= stationCount, "The lost power station was not replaced.");

        Building exhausted = match.State.Map.Entities.OfType<Building>().First(building =>
            building.OwnerId == ArgonPlayerId &&
            building.DefinitionId == camp.OilExtractorDefinitionId &&
            building.State == StructureState.Operational);

        // As in the game, only the extractor's store runs dry; the covered source keeps the amount it had.
        exhausted.RestoreOilState(0, false);
        int retirementDeadline = match.CurrentTick + 30000;
        while (exhausted.State == StructureState.Operational && match.CurrentTick < retirementDeadline)
        {
            AdvanceDecision(match);
        }

        Assert.NotEqual(StructureState.Operational, exhausted.State);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Gets Argon's power stations, standing or under construction.</summary>
    /// <param name="match">The match to inspect.</param>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <returns>The power stations.</returns>
    private static StructureEntity[] PowerStations(HeadlessMatch match, CampBuildingSet camp) =>
        [.. match.State.Map.Entities.OfType<StructureEntity>().Where(structure =>
            structure.OwnerId == ArgonPlayerId && structure.DefinitionId == camp.PowerStationDefinitionId)];

    /// <summary>Counts Argon's operational power stations.</summary>
    /// <param name="match">The match to inspect.</param>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <returns>The number of operational power stations.</returns>
    private static int OperationalPowerStations(HeadlessMatch match, CampBuildingSet camp) =>
        match.State.Map.Entities.OfType<Building>().Count(building =>
            building.OwnerId == ArgonPlayerId &&
            building.DefinitionId == camp.PowerStationDefinitionId &&
            building.State == StructureState.Operational);

    /// <summary>Checks whether Argon has a production order for a product.</summary>
    /// <param name="match">The match to inspect.</param>
    /// <param name="definitionId">The product definition.</param>
    /// <returns>Whether such an order runs.</returns>
    private static bool HasOrder(HeadlessMatch match, int definitionId) =>
        match.State.Production.Orders.Any(order => order.PlayerId == ArgonPlayerId &&
            order.Kind == ProductionOrderKind.Product && order.DefinitionId == definitionId);

    /// <summary>Selects a ring of rock around the opponent's start, which keeps Argon's army out.</summary>
    private static bool EnclosesOpponent(Point tile) => Math.Max(Math.Abs(tile.X - 100), Math.Abs(tile.Y - 100)) == 24;
}
