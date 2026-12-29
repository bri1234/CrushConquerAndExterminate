/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon.Managers.Supply;
using GameAi.BuildingPlacement.Common;
using GameCoreLib;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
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

/// <summary>Tests how the supply treats a tanker the game will not send to its route.</summary>
public sealed class TankerRefusalTests
{
    /// <summary>The definition of the Remnants' barricade, a one-tile wall.</summary>
    private const int BarricadeDefinitionId = 115;

    /// <summary>Where the walled-in tanker stands, far away from Argon's camp.</summary>
    private static readonly Point PocketTile = new(100, 100);

    /// <summary>
    /// A tanker enclosed by walls cannot reach any route, so the game drops the extractor the supply sends it to when
    /// a route loses a tanker. The supply sends it once more, notices that the game dropped the route again, and orders a new tanker instead of
    /// sending the enclosed one in every decision, as it did when a repair bay trapped a tanker in MLTI_13.
    /// </summary>
    [Fact]
    public void EnclosedTankerIsSentOnceAndReplaced()
    {
        var collector = new DecisionCollector();
        HeadlessMatch match = Create(observer: collector, skill: MultiplayerAiSkill.High);
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        while (!Opening(match).IsEconomyComplete)
        {
            Assert.True(match.CurrentTick < 30000, "The opening's oil route was not completed.");
            AdvanceDecision(match);
        }

        // The route loses one of its two tankers, so the enclosed tanker is the spare one for it.
        Vehicle lost = match.State.Map.Entities.OfType<Vehicle>().First(vehicle => vehicle.OwnerId == ArgonPlayerId &&
            vehicle.IsTanker);
        Vehicle tanker = AddEnclosedTanker(match, camp);
        match.State.Map.RemoveEntity(lost);
        int enclosedTick = match.CurrentTick;
        while (match.CurrentTick - enclosedTick < 2 * 60 * GameRules.TicksPerSecond)
        {
            AdvanceDecision(match);
        }

        int sent = collector.Decisions.Count(decision => decision.Source == nameof(SupplyManager) &&
            decision.Decision == "ReassignTanker" && decision.SubjectId == tanker.Id);
        Assert.InRange(sent, 1, 3);
        Assert.Contains(collector.Decisions, decision => decision.Decision == "TankerRefused" &&
            decision.SubjectId == tanker.Id);
        Assert.True(
            match.State.Production.Orders.Any(order => order.PlayerId == ArgonPlayerId &&
                order.Kind == ProductionOrderKind.Product && order.DefinitionId == camp.TankerDefinitionId) ||
            match.State.Map.Entities.OfType<Vehicle>().Count(vehicle => vehicle.OwnerId == ArgonPlayerId &&
                vehicle.IsTanker && vehicle.Id != tanker.Id) > 1,
            "No new tanker was ordered for the route the enclosed tanker could not serve.");
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Adds an empty own tanker without a route, enclosed by own barricades on every side.</summary>
    private static Vehicle AddEnclosedTanker(HeadlessMatch match, CampBuildingSet camp)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(camp.TankerDefinitionId);
        var tanker = new Vehicle(AiGeometry.GetPosition(PocketTile), definition.MaximumHitPoints, ArgonPlayerId,
            definition.DefinitionId, definition.SpriteId);
        tanker.RestorePersistentState(FixtureId(0x07, 0));
        match.State.Map.AddEntity(tanker);

        BuildingDefinition wall = BuildingDefinitionCatalog.Get(BarricadeDefinitionId);
        for (int row = PocketTile.Y - 1; row <= PocketTile.Y + 1; row++)
        {
            for (int column = PocketTile.X - 1; column <= PocketTile.X + 1; column++)
            {
                if ((column, row) != (PocketTile.X, PocketTile.Y))
                {
                    match.State.Map.AddEntity(StructureFactory.Create(wall,
                        wall.Footprint.GetAnchorPosition(column, row), ArgonPlayerId));
                }
            }
        }

        return tanker;
    }
}
