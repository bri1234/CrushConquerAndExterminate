/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon.Managers.Supply;
using GameAi.BuildingPlacement.Common;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Xunit;
using static GameAi.AiBotArgon.Tests.ArgonTestMatch;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Verifies how Argon pairs extractors with power stations and which tankers it moves between routes.</summary>
/// <remarks>The tiles are those of the camp on MLTI_02 at start 0, where the remote extractor has the smaller identifier.</remarks>
public sealed class SupplyRouteTests
{
    private static readonly CampBuildingSet Camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);

    private static readonly AiStructureObservation RemoteExtractor =
        Structure(1, Camp.OilExtractorDefinitionId, 44, 38);

    private static readonly AiStructureObservation CampExtractor =
        Structure(2, Camp.OilExtractorDefinitionId, 15, 46);

    private static readonly AiStructureObservation CampStation =
        Structure(3, Camp.PowerStationDefinitionId, 14, 50);

    /// <summary>One tanker restores a stopped route before adding throughput to an active one.</summary>
    [Fact]
    public void EmptyRouteReceivesTheFirstSpare()
    {
        var running = new OilRoute(CampExtractor, CampStation, 1);
        var stopped = new OilRoute(RemoteExtractor, Structure(4, Camp.PowerStationDefinitionId, 42, 40), 0);
        Assert.Same(stopped, TankerAssignmentPlanner.MostUrgent([running, stopped]));
        Assert.Null(TankerAssignmentPlanner.MostUrgent([]));
    }

    /// <summary>The only station stays with the camp extractor, although the remote extractor comes first.</summary>
    [Fact]
    public void FindRoutesGivesTheStationToTheNearestExtractor()
    {
        OilRoute[] routes = OilRoutePlanner.FindRoutes([RemoteExtractor, CampExtractor], [CampStation], []);

        Assert.Equal([RemoteExtractor, CampExtractor], routes.Select(route => route.Extractor));
        Assert.Null(routes[0].PowerStation);
        Assert.Same(CampStation, routes[1].PowerStation);
    }

    /// <summary>A second station goes to the extractor that is left over, wherever that station stands.</summary>
    [Fact]
    public void FindRoutesGivesEveryExtractorADistinctStation()
    {
        AiStructureObservation secondStation = Structure(4, Camp.PowerStationDefinitionId, 18, 50);
        AiMobileObservation tanker = Tanker(10, CampExtractor.Id, CampStation.Id, 0, TankerState.Loading);

        OilRoute[] routes = OilRoutePlanner.FindRoutes([RemoteExtractor, CampExtractor],
            [secondStation, CampStation], [tanker]);

        Assert.Same(secondStation, routes[0].PowerStation);
        Assert.Same(CampStation, routes[1].PowerStation);
        Assert.Equal(0, routes[0].TankerCount);
        Assert.Equal(1, routes[1].TankerCount);
    }

    /// <summary>A loaded or docked tanker keeps its cargo trip, so only an empty travelling tanker moves.</summary>
    [Fact]
    public void FindSpareTankerSkipsLoadedAndDockedTankers()
    {
        OilRoute[] routes = [new OilRoute(CampExtractor, CampStation, TankerCount: 3)];
        AiMobileObservation loaded = Tanker(10, CampExtractor.Id, CampStation.Id, 317, TankerState.TravellingToPowerStation);
        AiMobileObservation docked = Tanker(11, CampExtractor.Id, CampStation.Id, 0, TankerState.Loading);
        AiMobileObservation empty = Tanker(12, CampExtractor.Id, CampStation.Id, 0, TankerState.TravellingToOilExtractor);

        Assert.Equal(2, routes[0].DesiredTankers);
        Assert.Equal((empty, "surplus tanker of another route"),
            TankerAssignmentPlanner.FindSpareTanker(routes, [loaded, docked, empty]));
        Assert.Null(TankerAssignmentPlanner.FindSpareTanker(routes, [loaded, docked]));
    }

    /// <summary>A tanker of a route that needs all its tankers stays, while one without a route moves first.</summary>
    [Fact]
    public void FindSpareTankerPrefersATankerWithoutRoute()
    {
        OilRoute[] routes = [new OilRoute(CampExtractor, CampStation, TankerCount: 2)];
        AiMobileObservation needed = Tanker(10, CampExtractor.Id, CampStation.Id, 0, TankerState.TravellingToOilExtractor);
        AiMobileObservation withoutRoute = Tanker(11, null, CampStation.Id, 0, TankerState.Idle);

        Assert.Null(TankerAssignmentPlanner.FindSpareTanker(routes, [needed]));
        Assert.Equal((withoutRoute, "empty tanker without a route"),
            TankerAssignmentPlanner.FindSpareTanker(routes, [needed, withoutRoute]));
    }

    /// <summary>
    /// A tanker of the camp extractor that still delivers to the station built later next to a remote extractor
    /// moves to its route's nearer station, empty or on its way to unload, but not while it docks, and not to a
    /// station the game recently refused.
    /// </summary>
    [Fact]
    public void FindMisdirectedTankerSendsTankersToTheirRoutesNearerStation()
    {
        AiStructureObservation remoteStation = Structure(4, Camp.PowerStationDefinitionId, 40, 40);
        AiStructureObservation[] stations = [CampStation, remoteStation];
        OilRoute[] routes = OilRoutePlanner.FindRoutes([RemoteExtractor, CampExtractor], stations, []);
        AiMobileObservation empty = Tanker(10, CampExtractor.Id, remoteStation.Id, 0,
            TankerState.TravellingToOilExtractor);
        AiMobileObservation loaded = Tanker(11, CampExtractor.Id, remoteStation.Id, 317,
            TankerState.TravellingToPowerStation);
        AiMobileObservation unloading = Tanker(12, CampExtractor.Id, remoteStation.Id, 317, TankerState.Unloading);
        AiMobileObservation onRoute = Tanker(13, CampExtractor.Id, CampStation.Id, 0,
            TankerState.TravellingToOilExtractor);

        var none = new HashSet<Guid>();
        Assert.Equal(CampStation, routes[1].PowerStation);
        Assert.Equal((empty, routes[1]),
            TankerAssignmentPlanner.FindMisdirectedTanker(routes, stations, [onRoute, empty], none));
        Assert.Equal((loaded, routes[1]), TankerAssignmentPlanner.FindMisdirectedTanker(routes, stations, [loaded], none));
        Assert.Null(TankerAssignmentPlanner.FindMisdirectedTanker(routes, stations, [unloading, onRoute], none));
        Assert.Null(TankerAssignmentPlanner.FindMisdirectedTanker(routes, stations, [empty],
            new HashSet<Guid> { CampStation.Id }));
    }

    /// <summary>Equal distances are resolved by identifier even if the input order changes.</summary>
    [Fact]
    public void StationTiesUseTheLowerIdentifier()
    {
        var other = Structure(4, Camp.PowerStationDefinitionId, 16, 50);
        OilRoute route = Assert.Single(OilRoutePlanner.FindRoutes([CampExtractor], [other, CampStation], []));
        Assert.Same(CampStation, route.PowerStation);
    }

    /// <summary>A lost station blocks tanker assignment until there is somewhere to deliver.</summary>
    [Fact]
    public void UnpairedExtractorCannotReceiveSpareTanker()
    {
        var assignments = new TankerAssignmentPlanner();
        Assert.False(assignments.IsNeedy(new OilRoute(CampExtractor, null, 0)));
        Assert.True(assignments.IsNeedy(new OilRoute(CampExtractor, CampStation, 0)));
    }

    /// <summary>A temporarily refused tanker leaves the route open for a different vehicle.</summary>
    [Fact]
    public void RefusedTankerWaitsOneMinute()
    {
        var assignments = new TankerAssignmentPlanner();
        var route = new OilRoute(CampExtractor, CampStation, 1);
        assignments.DeferAssignment(Id(10), route, routeOpen: true, tick: 42);

        int retry = 42 + 60 * GameRules.TicksPerSecond;
        assignments.ForgetExpiredRefusals(retry - 1);
        Assert.True(assignments.IsRefused(Id(10)));
        Assert.True(assignments.IsNeedy(route));
        Assert.Equal((1, 1), OilRoutePlanner.CountRoutes([route], assignments));

        assignments.ForgetExpiredRefusals(retry);
        Assert.False(assignments.IsRefused(Id(10)));
    }

    /// <summary>A disconnected extractor stops contributing income while the tanker remains usable.</summary>
    [Fact]
    public void BlockedRouteExpiresAfterFiveMinutesWithoutEarlierReconnection()
    {
        var assignments = new TankerAssignmentPlanner();
        var route = new OilRoute(CampExtractor, CampStation, 1);
        assignments.DeferAssignment(Id(10), route, routeOpen: false, tick: 42);

        int retry = 42 + 300 * GameRules.TicksPerSecond;
        assignments.ForgetExpiredRefusals(retry - 1);
        Assert.False(assignments.IsRefused(Id(10)));
        Assert.False(assignments.IsNeedy(route));
        Assert.Equal((0, 1), OilRoutePlanner.CountRoutes([route], assignments));

        assignments.ForgetExpiredRefusals(retry);
        Assert.True(assignments.IsNeedy(route));
        Assert.Equal((1, 1), OilRoutePlanner.CountRoutes([route], assignments));
    }

    /// <summary>Creates an operational own structure observation at a tile.</summary>
    private static AiStructureObservation Structure(int id, int definitionId, int tileX, int tileY) =>
        new(Id(id), ArgonPlayerId, AiPlayerRelationship.Own, definitionId, TilePosition(tileX, tileY),
            hitPoints: 100, maximumHitPoints: 100, StructureState.Operational, constructionProgress: Fixed64.Zero,
            isActive: true, upgradeLevel: 0, rallyPoint: null, targetEntityId: null, veteranRank: 0,
            armorPercent: 0, oilContent: 1000, activeRepairOperationCount: 0, primaryAttackCooldownTicks: 0,
            secondaryAttackCooldownTicks: 0, firingTicks: 0);

    /// <summary>Creates an own tanker observation with its shuttle, load, and delivery state.</summary>
    private static AiMobileObservation Tanker(int id, Guid? extractorId, Guid? stationId, int content,
        TankerState state) =>
        new(Id(id), ArgonPlayerId, AiPlayerRelationship.Own, Camp.TankerDefinitionId, ProductionProductKind.Vehicle,
            FixedVector2.Zero, hitPoints: 100, maximumHitPoints: 100, destination: FixedVector2.Zero,
            isLeavingProducer: false, isPreparingSuicide: false, pendingActionKind: null, targetEntityId: null,
            attackGroundPosition: null, routeWaypoints: [], routePathId: 0, containerEntityId: null,
            isUnloadRequested: false, isOilTanker: true, tankerTargetEntityId: null, tankerState: state,
            tankerControlMode: TankerControlMode.Automatic, tankerOilExtractorId: extractorId,
            tankerPowerStationId: stationId, repairBayState: RepairBayState.None, repairBayEntityId: null,
            blockedMovementTicks: 0, armorUpgradeLevel: 0, prototypeConfigurationWord: 0, veteranRank: 0,
            armorPercent: 0, flightState: null, tankContent: content, primaryAttackCooldownTicks: 0,
            secondaryAttackCooldownTicks: 0, firingTicks: 0);

    /// <summary>Gets the pixel position of a tile.</summary>
    private static FixedVector2 TilePosition(int tileX, int tileY) =>
        FixedVector2.FromPixels(tileX * MapTile.WidthInPixels, tileY * MapTile.HeightInPixels);

    /// <summary>Creates a small identifier whose order follows <paramref name="index"/>.</summary>
    private static Guid Id(int index) => new(index, 0, 0, [0, 0, 0, 0, 0, 0, 0, 0x5A]);
}
