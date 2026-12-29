/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon.Managers.Strategy;
using GameAi.AiBotArgon.Managers.Supply;
using GameAi.BuildingPlacement.Common;
using GameCoreLib.Ai.Support;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;
using static GameAi.AiBotArgon.Tests.ArgonTestMatch;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Verifies the expansion: the routes the phase wants and the outposts at remote sources.</summary>
public sealed class ExpansionTests
{
    /// <summary>Two sources far from both camps, beyond the route limit of Argon's camp.</summary>
    private static readonly Point[] RemoteSources = [new(20, 92), new(28, 96)];

    /// <summary>Argon's start tile in <see cref="ArgonTestMatch"/>.</summary>
    private static readonly Point ArgonStart = new(20, 20);

    /// <summary>The enemy's start tile in <see cref="ArgonTestMatch"/>.</summary>
    private static readonly Point EnemyStart = new(100, 100);

    /// <summary>
    /// At Extreme, build-up keeps two routes. Once every source near the camp has run dry, a mobile headquarters
    /// deploys next to the remote sources, and the outpost gets a tower and a route whose power station stands beside
    /// its extractor.
    /// </summary>
    [Fact]
    public void OutpostIsBuiltAtRemoteSourcesOnceTheCampSourcesRunDry()
    {
        HeadlessMatch match = Create(isRock: IsWallAroundEnemy, extraOil: RemoteSources,
            skill: MultiplayerAiSkill.Extreme);
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        StrategyManager strategy = Player(match).Commander.Managers.OfType<StrategyManager>().Single();
        AdvanceUntil(match, () => Opening(match).IsCompleted, 75000);
        AdvanceUntil(match, () => strategy.Phase == GamePhase.BuildUp, match.CurrentTick + 1200);
        Assert.Equal(2, strategy.DesiredOilRoutes);
        match.State.Production.Players[ArgonPlayerId].AddResources(30000);

        foreach (OilPatch patch in match.State.Map.Entities.OfType<OilPatch>()
            .Where(patch => Distance(AiGeometry.GetTile(patch.Position), ArgonStart) <= 40))
        {
            patch.RestoreOilState(0, false);
        }

        foreach (Building extractor in match.State.Map.Entities.OfType<Building>()
            .Where(building => building.OwnerId == ArgonPlayerId && building.IsOilExtractor))
        {
            extractor.RestoreOilState(0, false);
        }

        AdvanceUntil(match, () => OutpostHeadquarters(match, camp) is not null, match.CurrentTick + 30000);
        Building outpost = OutpostHeadquarters(match, camp)!;
        Point outpostTile = AiGeometry.GetTile(outpost.Position);
        Assert.True(Distance(outpostTile, RemoteSources[0]) <= OutpostPlanner.ClusterRadiusInTiles,
            $"The outpost stands at {outpostTile}, not next to the remote sources.");

        AdvanceUntil(match, () => HasRemoteRoute(match, camp) && HasTowerNear(match, outpostTile),
            match.CurrentTick + 24000);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// A camp with a single route plans its outpost while the last source still pays for it. Normal keeps one route,
    /// and with no free source left near the camp, an extractor that holds 12000 oil still counts as lasting, but holds
    /// less than one and a half times what the outpost costs.
    /// </summary>
    [Fact]
    public void OutpostIsPlannedWhileTheLastSourceStillPaysForIt()
    {
        var collector = new DecisionCollector();
        HeadlessMatch match = Create(isRock: IsWallAroundEnemy, extraOil: RemoteSources, observer: collector);
        StrategyManager strategy = Player(match).Commander.Managers.OfType<StrategyManager>().Single();
        AdvanceUntil(match, () => Opening(match).IsCompleted, 75000);
        AdvanceUntil(match, () => strategy.Phase == GamePhase.BuildUp, match.CurrentTick + 1200);
        Assert.Equal(1, strategy.DesiredOilRoutes);

        foreach (OilPatch patch in match.State.Map.Entities.OfType<OilPatch>()
            .Where(patch => !patch.IsOccupied && Distance(AiGeometry.GetTile(patch.Position), ArgonStart) <= 40))
        {
            patch.RestoreOilState(0, false);
        }

        Building extractor = match.State.Map.Entities.OfType<Building>()
            .Single(building => building.OwnerId == ArgonPlayerId && building.IsOilExtractor);
        extractor.RestoreOilState(12000, false);

        AdvanceUntil(match, () => collector.Decisions.Any(decision => decision.Decision == "PlanOutpost"),
            match.CurrentTick + 2400);
        Assert.True(extractor.OilContent >= 8000,
            $"The outpost was planned with {extractor.OilContent} oil left, when the route no longer counted as lasting.");
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Gets Argon's headquarters away from its camp, standing or deploying.</summary>
    private static Building? OutpostHeadquarters(HeadlessMatch match, CampBuildingSet camp) =>
        match.State.Map.Entities.OfType<Building>().FirstOrDefault(building =>
            building.OwnerId == ArgonPlayerId && building.DefinitionId == camp.HeadquartersDefinitionId &&
            building.State == StructureState.Operational &&
            Distance(AiGeometry.GetTile(building.Position), ArgonStart) > OutpostPlanner.CampRadiusInTiles);

    /// <summary>Checks whether an extractor on a remote source has an operational power station beside it.</summary>
    private static bool HasRemoteRoute(HeadlessMatch match, CampBuildingSet camp)
    {
        Building[] buildings = [.. match.State.Map.Entities.OfType<Building>()
            .Where(building => building.OwnerId == ArgonPlayerId && building.State == StructureState.Operational)];
        return buildings.Any(extractor => extractor.IsOilExtractor &&
            RemoteSources.Contains(AiGeometry.GetTile(extractor.Position)) &&
            buildings.Any(station => station.DefinitionId == camp.PowerStationDefinitionId &&
                Distance(AiGeometry.GetTile(station.Position), AiGeometry.GetTile(extractor.Position)) <=
                OutpostPlanner.TowerRadiusInTiles));
    }

    /// <summary>Checks whether an operational own tower stands near a tile.</summary>
    private static bool HasTowerNear(HeadlessMatch match, Point tile) =>
        match.State.Map.Entities.OfType<Tower>().Any(tower =>
            tower.OwnerId == ArgonPlayerId && tower.State == StructureState.Operational &&
            Distance(AiGeometry.GetTile(tower.Position), tile) <= OutpostPlanner.TowerRadiusInTiles);

    /// <summary>Selects a ring of rock around the enemy start, which keeps Argon's army out.</summary>
    private static bool IsWallAroundEnemy(Point tile) => Distance(tile, EnemyStart) is >= 10 and <= 14;

    /// <summary>Gets the Chebyshev distance between two tiles.</summary>
    private static int Distance(Point first, Point second) =>
        Math.Max(Math.Abs(first.X - second.X), Math.Abs(first.Y - second.Y));

    /// <summary>Advances decisions until a state appears.</summary>
    private static void AdvanceUntil(HeadlessMatch match, Func<bool> condition, int maximumTicks)
    {
        while (!condition())
        {
            Assert.True(match.CurrentTick < maximumTicks, "The expected state was not reached.");
            AdvanceDecision(match);
        }
    }
}
