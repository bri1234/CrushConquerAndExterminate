/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies bounded, fog-of-war-safe spatial queries made by computer players.
/// </summary>
public sealed class AiSpatialQueriesTests
{
    /// <summary>
    /// Verifies terrain passability for valid footprints and blocked terrain.
    /// </summary>
    [Fact]
    public void TerrainPassabilityUsesSharedUnitRules()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        AiWorldView world = AiTestScenario.CreateWorldView(state, playerId: 1);

        Assert.True(world.Spatial.IsTerrainPassable(
            AiTestScenario.InfantryDefinitionId,
            new Point(4, 4)));

        state.Map.Tiles[4, 4].Terrain = TerrainAttribute.Impassable;
        AiWorldView blockedWorld = AiTestScenario.CreateWorldView(state, playerId: 1);

        Assert.False(blockedWorld.Spatial.IsTerrainPassable(
            AiTestScenario.InfantryDefinitionId,
            new Point(4, 4)));
        Assert.False(blockedWorld.Spatial.IsTerrainPassable(
            unitDefinitionId: -1,
            new Point(4, 4)));
    }

    /// <summary>
    /// Verifies that hidden structures cannot change a known-information path answer.
    /// </summary>
    [Fact]
    public void HiddenStructureDoesNotLeakThroughPathQuery()
    {
        LockstepGameState state = CreateLineOfSightState();
        var observer = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            1,
            10,
            10,
            1);
        state.FogOfWar.Update(state.Map, state.Match);
        observer.Position = AiTestScenario.CellPosition(40, 40);
        state.FogOfWar.Update(state.Map, state.Match);
        AiPathQueryResult before = AiTestScenario.CreateWorldView(state, 1).Spatial.FindPathCost(
            AiTestScenario.InfantryDefinitionId,
            new Point(8, 10),
            new Point(12, 10));

        int buildingDefinitionId = BuildingDefinitionCatalog.All
            .First(definition => definition.Family == BuildingFamily.Normal)
            .Id;
        AiTestScenario.AddBuilding(state.Map, buildingDefinitionId, 2, 10, 10, 2);
        AiWorldView hiddenWorld = AiTestScenario.CreateWorldView(state, 1);
        AiPathQueryResult after = hiddenWorld.Spatial.FindPathCost(
            AiTestScenario.InfantryDefinitionId,
            new Point(8, 10),
            new Point(12, 10));

        Assert.Equal(AiSpatialQueryStatus.Reachable, before.Status);
        Assert.Equal(before, after);
        Assert.Empty(hiddenWorld.VisibleEnemyStructureObservations);
    }

    /// <summary>
    /// Verifies explicit unknown and budget-exhausted outcomes.
    /// </summary>
    [Fact]
    public void PathQueryReportsUnknownAndBudgetExceeded()
    {
        LockstepGameState state = CreateLineOfSightState();
        AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            1,
            4,
            4,
            1);
        state.FogOfWar.Update(state.Map, state.Match);
        AiSpatialQueries spatial = AiTestScenario.CreateWorldView(state, 1).Spatial;

        AiPathQueryResult unknown = spatial.FindPathCost(
            AiTestScenario.InfantryDefinitionId,
            new Point(4, 4),
            new Point(40, 40));
        AiPathQueryResult budgeted = spatial.FindPathCost(
            AiTestScenario.InfantryDefinitionId,
            new Point(4, 4),
            new Point(6, 4),
            maximumExpandedNodes: 1);

        Assert.Equal(AiSpatialQueryStatus.Unknown, unknown.Status);
        Assert.Equal(AiSpatialQueryStatus.BudgetExceeded, budgeted.Status);
    }

    /// <summary>Cost-only queries use the same search budget and knowledge as complete routes.</summary>
    [Theory]
    [InlineData(6, 4, 4096)]
    [InlineData(6, 4, 1)]
    [InlineData(40, 40, 4096)]
    [InlineData(-1, 4, 4096)]
    public void CostOnlySearchMatchesRoute(int x, int y, int budget)
    {
        LockstepGameState state = CreateLineOfSightState();
        int unit = AiTestScenario.InfantryDefinitionId;
        AiTestScenario.AddInfantry(state.Map, unit, 1, 4, 4, 1);
        state.FogOfWar.Update(state.Map, state.Match);
        AiSpatialQueries spatial = AiTestScenario.CreateWorldView(state, 1).Spatial;
        var start = new Point(4, 4);
        var target = new Point(x, y);

        AiPathResult route = spatial.FindPath(unit, start, target, budget);
        AiPathQueryResult cost = spatial.FindPathCost(unit, start, target, budget);

        Assert.Equal(route.Status, cost.Status);
        Assert.Equal(route.Cost, cost.Cost);
    }

    /// <summary>Verifies that the full path query returns an immutable route including both ends.</summary>
    [Fact]
    public void FullPathQueryReturnsCompleteImmutableRoute()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        AiPathResult result = AiTestScenario.CreateWorldView(state, 1).Spatial.FindPath(
            AiTestScenario.InfantryDefinitionId,
            new Point(4, 4),
            new Point(8, 6));

        Assert.Equal(AiSpatialQueryStatus.Reachable, result.Status);
        Assert.NotNull(result.Cost);
        Assert.Equal(new Point(4, 4), result.Tiles[0]);
        Assert.Equal(new Point(8, 6), result.Tiles[^1]);
        Assert.Throws<NotSupportedException>(() =>
            ((IList<Point>)result.Tiles).Add(new Point(9, 6)));
    }

    /// <summary>
    /// Verifies that placement does not reveal objects in an area outside current sight.
    /// </summary>
    [Fact]
    public void HiddenOccupancyDoesNotLeakThroughPlacementQuery()
    {
        LockstepGameState state = CreateLineOfSightState();
        var observer = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            1,
            12,
            12,
            1);
        state.FogOfWar.Update(state.Map, state.Match);
        observer.Position = AiTestScenario.CellPosition(40, 40);
        state.FogOfWar.Update(state.Map, state.Match);
        int buildingDefinitionId = BuildingDefinitionCatalog.All
            .First(definition => definition.Family == BuildingFamily.Normal)
            .Id;
        FixedVector2 position = BuildingDefinitionCatalog.Get(buildingDefinitionId)
            .Footprint
            .GetAnchorPosition(12, 12);
        AiBuildingPlacementStatus before = AiTestScenario.CreateWorldView(state, 1)
            .Spatial
            .EvaluateBuildingPlacement(buildingDefinitionId, position);

        AiTestScenario.AddBuilding(state.Map, buildingDefinitionId, 2, 12, 12, 2);
        AiBuildingPlacementStatus after = AiTestScenario.CreateWorldView(state, 1)
            .Spatial
            .EvaluateBuildingPlacement(buildingDefinitionId, position);

        Assert.Equal(AiBuildingPlacementStatus.Unknown, before);
        Assert.Equal(before, after);
    }

    /// <summary>
    /// Verifies that hypothetical planning uses authoritative terrain and oil placement rules.
    /// </summary>
    [Fact]
    public void PlannedBuildingPlacementUsesAuthoritativeStaticRules()
    {
        const int BuildingDefinitionId = 75;
        LockstepGameState state = AiTestScenario.CreateState();
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(BuildingDefinitionId);
        FixedVector2 position = definition.Footprint.GetAnchorPosition(20, 20);

        Assert.True(new BuildingSystem(state.Map).CanPlace(BuildingDefinitionId, position));
        Assert.False(new BuildingSystem(state.Map).CanPlace(BuildingDefinitionId, position, 1));
        Assert.True(AiTestScenario.CreateWorldView(state, 1).Spatial.CanPlanBuilding(
            BuildingDefinitionId,
            position));
        Assert.Equal(AiBuildingPlacementStatus.CannotPlace,
            AiTestScenario.CreateWorldView(state, 1).Spatial
                .EvaluateBuildingPlacementAfterMovingOwnUnits(BuildingDefinitionId, position));

        Rectangle bounds = definition.Footprint.GetTileBounds(20, 20);
        state.Map.Tiles[bounds.Left, bounds.Top].Terrain = TerrainAttribute.NoBuild;

        Assert.False(new BuildingSystem(state.Map).CanPlace(BuildingDefinitionId, position));
        Assert.False(AiTestScenario.CreateWorldView(state, 1).Spatial.CanPlanBuilding(
            BuildingDefinitionId,
            position));
    }

    /// <summary>
    /// Verifies that only the planning player's own mobile units are omitted as blockers.
    /// </summary>
    [Fact]
    public void PlannedBuildingPlacementIgnoresOnlyOwnMobileUnits()
    {
        const int BuildingDefinitionId = 75;
        FixedVector2 position = BuildingDefinitionCatalog.Get(BuildingDefinitionId)
            .Footprint
            .GetAnchorPosition(20, 20);

        LockstepGameState ownMobileState = AiTestScenario.CreateState();
        AiTestScenario.AddVehicle(
            ownMobileState.Map,
            AiTestScenario.MobileHeadquartersDefinitionId,
            1,
            20,
            20,
            1);
        Assert.False(new BuildingSystem(ownMobileState.Map).CanPlace(
            BuildingDefinitionId,
            position));
        Assert.True(AiTestScenario.CreateWorldView(ownMobileState, 1)
            .Spatial
            .CanPlanBuilding(BuildingDefinitionId, position));

        LockstepGameState enemyMobileState = AiTestScenario.CreateState();
        AiTestScenario.AddVehicle(
            enemyMobileState.Map,
            AiTestScenario.MobileHeadquartersDefinitionId,
            2,
            20,
            20,
            1);
        Assert.False(AiTestScenario.CreateWorldView(enemyMobileState, 1)
            .Spatial
            .CanPlanBuilding(BuildingDefinitionId, position));

        LockstepGameState ownBuildingState = AiTestScenario.CreateState();
        AiTestScenario.AddBuilding(ownBuildingState.Map, 72, 1, 20, 20, 1);
        Assert.False(AiTestScenario.CreateWorldView(ownBuildingState, 1)
            .Spatial
            .CanPlanBuilding(BuildingDefinitionId, position));

        LockstepGameState alliedMobileState = AiTestScenario.CreateState();
        alliedMobileState.ConfigureMatch(
            new Dictionary<int, int> { [1] = 1, [2] = 1 },
            MultiplayerVictoryMode.DeathMatch);
        AiTestScenario.AddVehicle(
            alliedMobileState.Map,
            AiTestScenario.MobileHeadquartersDefinitionId,
            2,
            20,
            20,
            1);
        Assert.False(AiTestScenario.CreateWorldView(alliedMobileState, 1)
            .Spatial
            .CanPlanBuilding(BuildingDefinitionId, position));
    }

    /// <summary>Verifies known oil exclusion and extractor anchoring against shared rules.</summary>
    [Fact]
    public void PlannedBuildingPlacementRetainsKnownOilRules()
    {
        const int NormalBuildingDefinitionId = 75;
        const int OilExtractorDefinitionId = 87;
        LockstepGameState state = AiTestScenario.CreateState();
        AiTestScenario.AddOilPatch(state.Map, 20, 20, 1);
        FixedVector2 normalPosition = BuildingDefinitionCatalog.Get(NormalBuildingDefinitionId)
            .Footprint
            .GetAnchorPosition(20, 20);
        FixedVector2 extractorPosition = BuildingDefinitionCatalog.Get(OilExtractorDefinitionId)
            .Footprint
            .GetAnchorPosition(20, 20);
        AiSpatialQueries spatial = AiTestScenario.CreateWorldView(state, 1).Spatial;

        Assert.False(new BuildingSystem(state.Map).CanPlace(
            NormalBuildingDefinitionId,
            normalPosition));
        Assert.False(spatial.CanPlanBuilding(NormalBuildingDefinitionId, normalPosition));
        Assert.True(new BuildingSystem(state.Map).CanPlace(
            OilExtractorDefinitionId,
            extractorPosition));
        Assert.True(spatial.CanPlanBuilding(OilExtractorDefinitionId, extractorPosition));
    }

    /// <summary>
    /// Verifies that unseen units, structures, and oil sources cannot alter a planned site answer.
    /// </summary>
    [Fact]
    public void HiddenEntitiesDoNotLeakThroughPlannedBuildingPlacement()
    {
        const int BuildingDefinitionId = 75;
        LockstepGameState state = CreateLineOfSightState();
        FixedVector2 position = BuildingDefinitionCatalog.Get(BuildingDefinitionId)
            .Footprint
            .GetAnchorPosition(40, 40);
        bool before = AiTestScenario.CreateWorldView(state, 1)
            .Spatial
            .CanPlanBuilding(BuildingDefinitionId, position);

        AiTestScenario.AddVehicle(
            state.Map,
            AiTestScenario.MobileHeadquartersDefinitionId,
            2,
            40,
            40,
            1);
        AiTestScenario.AddBuilding(state.Map, 72, 2, 40, 40, 2);
        AiTestScenario.AddOilPatch(state.Map, 40, 40, 3);
        bool after = AiTestScenario.CreateWorldView(state, 1)
            .Spatial
            .CanPlanBuilding(BuildingDefinitionId, position);

        Assert.True(before);
        Assert.Equal(before, after);
    }

    /// <summary>
    /// Verifies that landing follows ground rules, aircraft state, and known occupancy.
    /// </summary>
    [Fact]
    public void LandingSiteFollowsGroundRulesAndKnownOccupancy()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        int aircraftDefinitionId = UnitDefinitionCatalog.All
            .First(definition => definition.MovementType == UnitMovementType.Air)
            .DefinitionId;
        state.Map.Tiles[20, 20].Terrain = TerrainAttribute.DeepWater;
        AiTestScenario.AddVehicle(state.Map, AiTestScenario.MobileHeadquartersDefinitionId, 1, 30, 30, 1);
        AiSpatialQueries spatial = AiTestScenario.CreateWorldView(state, 1).Spatial;

        Assert.Equal(
            AiLandingSiteStatus.CanLand,
            spatial.EvaluateLandingSite(aircraftDefinitionId, new Point(4, 4)));
        Assert.Equal(
            AiLandingSiteStatus.CannotLand,
            spatial.EvaluateLandingSite(aircraftDefinitionId, new Point(20, 20)));
        Assert.Equal(
            AiLandingSiteStatus.CannotLand,
            spatial.EvaluateLandingSite(aircraftDefinitionId, new Point(30, 30)));
        Assert.Equal(
            AiLandingSiteStatus.CannotLand,
            spatial.EvaluateLandingSite(aircraftDefinitionId, new Point(-1, 4)));
        Assert.Equal(
            AiLandingSiteStatus.CannotLand,
            spatial.EvaluateLandingSite(AiTestScenario.InfantryDefinitionId, new Point(4, 4)));
    }

    /// <summary>
    /// Verifies that a hidden ground unit cannot be located through a landing query.
    /// </summary>
    [Fact]
    public void HiddenGroundUnitDoesNotLeakThroughLandingQuery()
    {
        LockstepGameState state = CreateLineOfSightState();
        int aircraftDefinitionId = UnitDefinitionCatalog.All
            .First(definition => definition.MovementType == UnitMovementType.Air)
            .DefinitionId;
        var observer = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            1,
            12,
            12,
            1);
        state.FogOfWar.Update(state.Map, state.Match);
        AiLandingSiteStatus visible = AiTestScenario.CreateWorldView(state, 1)
            .Spatial
            .EvaluateLandingSite(aircraftDefinitionId, new Point(14, 12));

        observer.Position = AiTestScenario.CellPosition(40, 40);
        state.FogOfWar.Update(state.Map, state.Match);
        AiLandingSiteStatus before = AiTestScenario.CreateWorldView(state, 1)
            .Spatial
            .EvaluateLandingSite(aircraftDefinitionId, new Point(14, 12));

        AiTestScenario.AddVehicle(
            state.Map,
            AiTestScenario.MobileHeadquartersDefinitionId,
            2,
            14,
            12,
            2);
        AiLandingSiteStatus after = AiTestScenario.CreateWorldView(state, 1)
            .Spatial
            .EvaluateLandingSite(aircraftDefinitionId, new Point(14, 12));

        Assert.Equal(AiLandingSiteStatus.CanLand, visible);
        Assert.Equal(AiLandingSiteStatus.Unknown, before);
        Assert.Equal(before, after);
    }

    /// <summary>
    /// Verifies that the known threat covers visible enemy weapons only.
    /// </summary>
    [Fact]
    public void KnownThreatCoversVisibleEnemyWeaponsOnly()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        AiTestScenario.AddInfantry(state.Map, AiTestScenario.InfantryDefinitionId, 2, 10, 10, 1);
        AiSpatialQueries spatial = AiTestScenario.CreateWorldView(state, playerId: 1).Spatial;

        Assert.True(spatial.GetKnownThreat(new Point(10, 10)) > 0);
        Assert.Equal(0, spatial.GetKnownThreat(new Point(40, 40)));
        Assert.Equal(
            0,
            AiTestScenario.CreateWorldView(state, playerId: 2)
                .Spatial
                .GetKnownThreat(new Point(10, 10)));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            spatial.GetKnownThreat(new Point(-1, 0)));
    }

    /// <summary>
    /// Verifies that a hidden enemy raises no threat.
    /// </summary>
    [Fact]
    public void HiddenEnemyDoesNotLeakThroughThreatQuery()
    {
        LockstepGameState state = CreateLineOfSightState();
        AiTestScenario.AddInfantry(state.Map, AiTestScenario.InfantryDefinitionId, 1, 4, 4, 1);
        AiTestScenario.AddInfantry(state.Map, AiTestScenario.InfantryDefinitionId, 2, 40, 40, 2);
        state.FogOfWar.Update(state.Map, state.Match);

        Assert.Equal(
            0,
            AiTestScenario.CreateWorldView(state, 1).Spatial.GetKnownThreat(new Point(40, 40)));
    }

    /// <summary>Verifies that explored-mode queries include entities displayed on explored tiles.</summary>
    [Fact]
    public void ExploredModeQueriesUseExploredOccupancyAndThreats()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(
            playerCount: 2,
            randomSeed: 42,
            fogOfWarMode: MultiplayerFogOfWarMode.Explored);
        Infantry observer = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            1,
            10,
            10,
            1);
        Infantry enemy = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            2,
            11,
            10,
            2);
        state.FogOfWar.Update(state.Map, state.Match);
        observer.Position = AiTestScenario.CellPosition(40, 40);
        state.FogOfWar.Update(state.Map, state.Match);
        int aircraftDefinitionId = UnitDefinitionCatalog.All
            .First(definition => definition.MovementType == UnitMovementType.Air)
            .DefinitionId;

        AiWorldView world = AiTestScenario.CreateWorldView(state, 1);

        Assert.Equal(enemy.Id, Assert.Single(world.VisibleEnemyUnitObservations).Id);
        Assert.True(world.Spatial.GetKnownThreat(new Point(11, 10)) > 0);
        Assert.Equal(
            AiLandingSiteStatus.CannotLand,
            world.Spatial.EvaluateLandingSite(aircraftDefinitionId, new Point(11, 10)));
    }

    /// <summary>Verifies that the cost map agrees with point path queries around an obstacle.</summary>
    [Fact]
    public void PathCostMapMatchesPointPathQueries()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        for (int row = 2; row <= 12; row++)
        {
            state.Map.Tiles[10, row].Terrain = TerrainAttribute.Impassable;
        }

        AiSpatialQueries spatial = AiTestScenario.CreateWorldView(state, 1).Spatial;
        var start = new Point(6, 7);
        AiPathCostMap costs = spatial.FindPathCosts(
            AiTestScenario.MobileHeadquartersDefinitionId,
            start,
            maximumCost: 1000);

        Assert.Equal(0, costs.GetCost(start));
        foreach (Point target in new[]
                 {
                     new Point(14, 7), new Point(6, 20), new Point(12, 2), new Point(30, 30),
                 })
        {
            AiPathQueryResult path = spatial.FindPathCost(
                AiTestScenario.MobileHeadquartersDefinitionId,
                start,
                target);
            Assert.Equal(AiSpatialQueryStatus.Reachable, path.Status);
            Assert.Equal(path.Cost, costs.GetCost(target));
        }

        Assert.Null(costs.GetCost(new Point(10, 7)));
        Assert.Null(costs.GetCost(new Point(-1, 0)));
    }

    /// <summary>Verifies that the cost map expands nothing beyond its cost limit.</summary>
    [Fact]
    public void PathCostMapStopsAtMaximumCost()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        AiPathCostMap costs = AiTestScenario.CreateWorldView(state, 1).Spatial.FindPathCosts(
            AiTestScenario.InfantryDefinitionId,
            new Point(20, 20),
            maximumCost: 30);

        Assert.Equal(30, costs.GetCost(new Point(23, 20)));
        Assert.Equal(28, costs.GetCost(new Point(22, 22)));
        Assert.Null(costs.GetCost(new Point(24, 20)));
        Assert.Null(costs.GetCost(new Point(23, 22)));
    }

    /// <summary>Enumerates only reached anchors, clips the requested area, and preserves row-major order.</summary>
    [Fact]
    public void PathCostMapEnumeratesReachedAnchorsInsideBounds()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        AiPathCostMap costs = AiTestScenario.CreateWorldView(state, 1).Spatial.FindPathCosts(
            AiTestScenario.InfantryDefinitionId,
            new Point(20, 20),
            maximumCost: 14);

        (Point Anchor, int Cost)[] reached = costs.GetReachedAnchors(new Rectangle(20, 19, 2, 3)).ToArray();

        Assert.Equal(
            [new Point(20, 19), new Point(21, 19), new Point(20, 20), new Point(21, 20),
                new Point(20, 21), new Point(21, 21)],
            reached.Select(entry => entry.Anchor));
        Assert.Equal([10, 14, 0, 10, 10, 14], reached.Select(entry => entry.Cost));
        Assert.Equal(9, costs.GetReachedAnchors(
            new Rectangle(-5, -5, state.Map.WidthInTiles + 10, state.Map.HeightInTiles + 10)).Count());
        Assert.Empty(costs.GetReachedAnchors(new Rectangle(-5, -5, 2, 2)));
    }

    /// <summary>
    /// Verifies that omniscient queries route through unexplored terrain and respect hidden
    /// structures, while the regular queries keep both hidden.
    /// </summary>
    [Fact]
    public void FogFreeQueriesIgnoreUnexploredTerrainAndHiddenStructures()
    {
        LockstepGameState state = CreateLineOfSightState();
        AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            1,
            4,
            4,
            1);
        int buildingDefinitionId = BuildingDefinitionCatalog.All
            .First(definition => definition.Family == BuildingFamily.Normal)
            .Id;
        AiTestScenario.AddBuilding(state.Map, buildingDefinitionId, 2, 40, 40, 2);
        state.FogOfWar.Update(state.Map, state.Match);
        AiWorldView world = AiTestScenario.CreateWorldView(state, 1);
        AiSpatialQueries omniscient = world.CreateSpatialQueries(ignoreFogOfWar: true);
        FixedVector2 hiddenSite = AiTestScenario.CellPosition(40, 40);

        Assert.Same(world.Spatial, world.CreateSpatialQueries());
        Assert.Equal(
            AiSpatialQueryStatus.Unknown,
            world.Spatial.FindPathCost(
                AiTestScenario.InfantryDefinitionId,
                new Point(4, 4),
                new Point(30, 30)).Status);
        Assert.Equal(
            AiSpatialQueryStatus.Reachable,
            omniscient.FindPathCost(
                AiTestScenario.InfantryDefinitionId,
                new Point(4, 4),
                new Point(30, 30)).Status);
        Assert.NotNull(omniscient
            .FindPathCosts(AiTestScenario.InfantryDefinitionId, new Point(4, 4), 1000)
            .GetCost(new Point(30, 30)));
        Assert.True(world.Spatial.CanPlanBuilding(buildingDefinitionId, hiddenSite));
        Assert.False(omniscient.CanPlanBuilding(buildingDefinitionId, hiddenSite));
    }

    /// <summary>Verifies the approach tile of a power station and its absence at a factory.</summary>
    [Fact]
    public void DockingApproachTileUsesStructureEntrance()
    {
        Assert.True(AiDocking.TryGetApproachTile(84, new Point(20, 10), out Point approach));
        Assert.Equal(new Point(18, 12), approach);
        Assert.False(AiDocking.TryGetApproachTile(78, new Point(20, 10), out _));
    }

    /// <summary>Creates a two-player match using line-of-sight fog.</summary>
    /// <returns>The empty deterministic state.</returns>
    private static LockstepGameState CreateLineOfSightState() =>
        LockstepGameState.CreateInitialState(
            playerCount: 2,
            randomSeed: 42,
            fogOfWarMode: MultiplayerFogOfWarMode.LineOfSight);
}
