using GameAi.AiBotNeon.Air;
using GameAi.AiBotNeon.Planning;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Composition;
using GameAi.AiBotNeon.Models;
using GameAi.BuildOrder;
using GameAi.EconomyModel.Game;
using GameAi.EconomyModel;
using GameAi.AiBotNeon.Strategy;
using GameAi.AiBotNeon.Managers.Demand;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.AiBotNeon.Tests;

/// <summary>Exercises actual aircraft, boarding, combat, retreat and state continuation on open and divided maps.</summary>
public sealed class AirMissionTests
{
    /// <summary>A cliff and missing terrain information have different planning consequences.</summary>
    [Theory]
    [InlineData(false, false, GroundAccess.Open)]
    [InlineData(true, false, GroundAccess.Blocked)]
    [InlineData(true, true, GroundAccess.Unexplored)]
    public void RouteEvidenceUsesKnownTerrain(bool cliff, bool fog, GroundAccess expected)
    {
        var match = Create(cliff: cliff, fog: fog);
        var unit = AddGround(match, GameSpriteFaction.Remnants, 22, 24);
        Until(match, () => match.CurrentTick >= 2, 10);
        Inspect(match, world =>
        {
            var route = RouteEvidence.Inspect(world, world.OwnUnitObservations.Single(item => item.Id == unit.Id),
                FixedVector2.FromPixels(80 * 32, 80 * 32));
            Assert.Equal(expected, route.Access);
        });
    }

    /// <summary>Every faction raids a visible unguarded building and returns its surviving aircraft.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void RaidDamagesEnemyAndReturns(GameSpriteFaction faction)
    {
        var match = Create(faction);
        AddAircraft(match, faction, false, 25, 30);
        AddAircraft(match, faction, false, 30, 30);
        var manager = Player(match).Manager;
        Assert.True(Until(match, () => manager.Raid is not null, 100));
        var mission = manager.Raid!;
        Assert.True(Until(match, () => mission.TargetHealth < mission.InitialTargetHealth, 4000), Describe(manager));
        Assert.True(Until(match, () => manager.CompletedRaids > 0, 7000), Describe(manager));
        Assert.Equal(1, manager.Experience.Outcomes);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>A cliff-separated landmass receives real cargo for all three faction transports.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void AirliftCrossesBarrierUnloadsAndReturns(GameSpriteFaction faction)
    {
        var match = Create(faction, cliff: true);
        var aircraft = AddAircraft(match, faction, true, 24, 32);
        for (int i = 0; i < 6; i++) AddGround(match, faction, 28 + i * 2, 28);
        var manager = Player(match).Manager;
        Assert.True(Until(match, () => manager.Transport is not null, 100), Describe(manager));
        var mission = manager.Transport!;
        Assert.True(Until(match, () => match.State.Map.Entities.OfType<MobileEntity>().Any(unit => unit.ContainerEntityId == aircraft.Id), 2000), Describe(manager));
        Assert.True(Until(match, () => mission.Delivered > 0, 6000), Describe(manager));
        Assert.True(Until(match, () => manager.CompletedTransports > 0, 8500), Describe(manager));
        Assert.True(mission.Returned);
        Assert.False(mission.Aborted);
        Assert.Equal(6, mission.Delivered);
        Assert.Equal(0, Player(match).RejectedAirOrders);
        Assert.All(match.State.Map.Entities.OfType<MobileEntity>().Where(unit => mission.Passengers.Contains(unit.Id)),
            unit => { Assert.Null(unit.ContainerEntityId); Assert.True(AiGeometry.GetCell(unit.Position).Y > 48); });
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>A cliff behind a reachable structure must not turn a remote landing site into a shortcut.</summary>
    [Fact]
    public void CliffBehindGroundTargetDoesNotJustifyAirlift()
    {
        var match = Create(cliff: true);
        var passenger = AddGround(match, GameSpriteFaction.Remnants, 28, 16);
        int stationId = GameEconomyDefinitions.Capture().Roles[BuildOrderRoles.PowerStation];
        var station = NeonTestMatch.CreateBuilding(stationId, 28, 45, ownerId: 2);
        match.State.Map.AddEntity(station);
        Inspect(match, world =>
        {
            var unit = world.OwnUnitObservations.Single(item => item.Id == passenger.Id);
            var target = world.VisibleEnemyStructureObservations.Single(item => item.Id == station.Id);
            Assert.Equal(GroundAccess.Open, RouteEvidence.Inspect(world, unit, target.Position).Access);
            Assert.Null(AirMissionPlanner.Drop(world, 130, unit, target));
        });
    }

    /// <summary>Open short routes do not justify transporting available infantry.</summary>
    [Fact]
    public void OrdinaryGroundRouteDoesNotStartAnAirlift()
    {
        var match = Create();
        AddAircraft(match, GameSpriteFaction.Remnants, true, 24, 32);
        AddGround(match, GameSpriteFaction.Remnants, 28, 28);
        Until(match, () => match.CurrentTick >= 300, 300);
        Assert.Null(Player(match).Manager.Transport);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Adding hidden reinforcements changes neither the plan nor any saved decision state.</summary>
    [Fact]
    public void HiddenReinforcementsLeaveNeonUnchanged()
    {
        var baseline = Create(normal: true, fog: true, cliff: true);
        var reinforced = Create(normal: true, fog: true, cliff: true);
        int product = GameEconomyDefinitions.Capture().Roles[BuildOrderRoles.InfantryType1];
        AddUnit(reinforced, product, 2, 74, 74);
        foreach (var match in new[] { baseline, reinforced })
        {
            Assert.True(Until(match, () => match.CurrentTick >= 200, 220));
            Assert.Empty(match.CreateResult().AiFailures);
        }
        Assert.Equal(((NeonPlayerAi)baseline.ComputerPlayers.Single()).SaveState(),
            ((NeonPlayerAi)reinforced.ComputerPlayers.Single()).SaveState());
    }

    /// <summary>Hidden targets never create a raid or transport mission.</summary>
    [Fact]
    public void FogDoesNotRevealMissionTargets()
    {
        var match = Create(fog: true, cliff: true);
        AddAircraft(match, GameSpriteFaction.Remnants, false, 25, 30);
        AddAircraft(match, GameSpriteFaction.Remnants, false, 30, 30);
        AddAircraft(match, GameSpriteFaction.Remnants, true, 24, 32);
        AddGround(match, GameSpriteFaction.Remnants, 28, 28);
        Until(match, () => match.CurrentTick >= 200, 200);
        Assert.Null(Player(match).Manager.Raid);
        Assert.Null(Player(match).Manager.Transport);
    }

    /// <summary>Severe damage makes an attacking group retreat before the ordinary combat controller can claim it.</summary>
    [Fact]
    public void DamagedRaidRetreatsWithExclusiveOwnership()
    {
        var match = Create();
        var first = AddAircraft(match, GameSpriteFaction.Remnants, false, 25, 30);
        AddAircraft(match, GameSpriteFaction.Remnants, false, 30, 30);
        var player = Player(match);
        Assert.True(Until(match, () => player.Manager.Raid is { Phase: AirRaidPhase.Outbound } raid &&
            CombatCandidates.Distance(first.Position, raid.Home) > 12, 1800), Describe(player.Manager));
        first.ApplyDamage(first.MaximumHitPoints * 3 / 5);
        Assert.True(Until(match, () => player.Manager.Raid?.Phase == AirRaidPhase.Returning, match.CurrentTick + 100));
        Assert.Contains(first.Id, player.Manager.ClaimedUnits);
        Assert.DoesNotContain(first.Id, player.Combat.ClaimedUnits);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Anti-air covering the target prevents a raid before it leaves home.</summary>
    [Fact]
    public void KnownAirDefensePreventsRaid()
    {
        var match = Create();
        AddAircraft(match, GameSpriteFaction.Remnants, false, 25, 30);
        AddAircraft(match, GameSpriteFaction.Remnants, false, 30, 30);
        var definitions = GameEconomyDefinitions.Capture(GameSpriteFaction.Remnants);
        int defense = ArmyCapabilities.AirDefense(definitions)!.Id;
        foreach (var target in match.State.Map.Entities.OfType<StructureEntity>().Where(entity => entity.OwnerId == 2).ToArray())
        {
            var tile = AiGeometry.GetCell(target.Position);
            AddUnit(match, defense, 2, tile.X - 3, tile.Y - 3);
        }
        Until(match, () => match.CurrentTick >= 100, 100);
        Assert.Null(Player(match).Manager.Raid);
    }

    /// <summary>Vehicle seat costs are included before asynchronous boarding is requested.</summary>
    [Fact]
    public void SeatReservationsNeverExceedCapacity()
    {
        var match = Create(cliff: true);
        AddAircraft(match, GameSpriteFaction.Remnants, true, 24, 32);
        int vehicle = GameEconomyDefinitions.Capture().Roles[BuildOrderRoles.VehicleType1];
        for (int i = 0; i < 8; i++) AddUnit(match, vehicle, 1, 28 + i * 3, 28);
        Assert.True(Until(match, () => Player(match).Manager.Transport is not null, 100));
        var transport = Player(match).Manager.Transport!;
        int seats = match.State.Map.Entities.OfType<MobileEntity>().Where(unit => transport.Passengers.Contains(unit.Id))
            .Sum(unit => UnitDefinitionCatalog.Get(unit.DefinitionId).TransportCost);
        Assert.InRange(seats, 1, 10);
    }

    /// <summary>A lost carrier ends its mission without retaining dead passenger reservations indefinitely.</summary>
    [Fact]
    public void CarrierLossReleasesTheMissionAndRecordsFailure()
    {
        var match = Create(cliff: true);
        var carrier = AddAircraft(match, GameSpriteFaction.Remnants, true, 24, 32);
        AddGround(match, GameSpriteFaction.Remnants, 28, 28);
        var manager = Player(match).Manager;
        Assert.True(Until(match, () => manager.Transport?.Phase == AirTransportPhase.Flying, 2500), Describe(manager));
        var context = manager.Transport!.Context;
        new DamageResolver(match.State.Map, match.State.Production.Players, match.State.Match).Apply(carrier, int.MaxValue);
        Assert.True(Until(match, () => manager.CompletedTransports == 1, match.CurrentTick + 100));
        Assert.Null(manager.Transport);
        Assert.True(manager.Experience.Correction(context, match.CurrentTick) < 0);
        Until(match, () => match.CurrentTick >= 2800, 2800);
        Assert.DoesNotContain(carrier.Id, manager.ClaimedUnits);
    }

    /// <summary>Restoring an active flight preserves its phase, seats and deterministic future decisions.</summary>
    [Fact]
    public void ActiveTransportRoundTripsAndContinues()
    {
        var match = Create(cliff: true);
        AddAircraft(match, GameSpriteFaction.Remnants, true, 24, 32);
        for (int i = 0; i < 3; i++) AddGround(match, GameSpriteFaction.Remnants, 28 + i * 2, 28);
        var player = Player(match);
        Assert.True(Until(match, () => player.Manager.Transport?.Phase == AirTransportPhase.Flying, 2500), Describe(player.Manager));
        var saved = player.Manager.SaveState();
        int passengers = player.Manager.Transport!.Passengers.Length;
        var replacement = new AirMissionManager(NeonModelBundle.LoadEmbedded().CombatModel!, _ => false);
        replacement.RestoreState(saved);
        Assert.Equal(saved.GetRawText(), replacement.SaveState().GetRawText());
        Inspect(match, replacement.Prepare);
        player.Manager = replacement;
        Assert.True(Until(match, () => replacement.CompletedTransports == 1, 8500), Describe(replacement));
        Assert.Equal(passengers, replacement.DeliveredUnits);
        Assert.Equal(1, replacement.Experience.Outcomes);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>A newly defended landing zone sends the loaded carrier home and releases its cargo there.</summary>
    [Fact]
    public void UnsafeLandingAbortsWithoutAbandoningCargo()
    {
        var match = Create(cliff: true);
        var carrier = AddAircraft(match, GameSpriteFaction.Remnants, true, 24, 32);
        AddGround(match, GameSpriteFaction.Remnants, 28, 28);
        var manager = Player(match).Manager;
        Assert.True(Until(match, () => manager.Transport?.Phase == AirTransportPhase.Flying, 2500));
        var mission = manager.Transport!;
        int defense = ArmyCapabilities.AirDefense(GameEconomyDefinitions.Capture())!.Id;
        var tile = AiGeometry.GetCell(mission.Landing);
        AddUnit(match, defense, 2, tile.X + 3, tile.Y + 3);
        Assert.True(Until(match, () => manager.CompletedTransports == 1, 6000), Describe(manager));
        Assert.True(mission.Aborted);
        Assert.True(mission.Returned);
        Assert.Equal(0, mission.Delivered);
        Assert.All(match.State.Map.Entities.OfType<MobileEntity>().Where(unit => mission.Passengers.Contains(unit.Id)),
            unit => Assert.Null(unit.ContainerEntityId));
        Assert.True(AiGeometry.GetCell(carrier.Position).Y < 48);
    }

    /// <summary>A straggler cut off during boarding must not strand the viable group already inside.</summary>
    [Theory]
    [InlineData(1, 5)]
    [InlineData(3, 3)]
    [InlineData(4, 0)]
    public void PartialTransportRequiresViableCargo(int delayedCount, int expectedDelivery)
    {
        var match = Create(cliff: true);
        AddAircraft(match, GameSpriteFaction.Remnants, true, 24, 32);
        for (int i = 0; i < 6; i++) AddGround(match, GameSpriteFaction.Remnants, 28 + i * 2, 28);
        var manager = Player(match).Manager;
        Assert.True(Until(match, () => manager.Transport?.Phase == AirTransportPhase.Loading, 1600));
        var mission = manager.Transport!;
        Assert.Equal(6, mission.Passengers.Length);
        var late = mission.Passengers.TakeLast(delayedCount)
            .Select(id => match.State.Map.Entities.OfType<MobileEntity>().Single(unit => unit.Id == id)).ToArray();
        for (int i = 0; i < late.Length; i++)
            late[i].Position = FixedVector2.FromPixels((20 + 2 * i) * 32, 64 * 32);

        if (expectedDelivery > 0)
        {
            Assert.True(Until(match, () => mission.Phase == AirTransportPhase.Flying, 3600), Describe(manager));
            Assert.All(late, unit => Assert.DoesNotContain(unit.Id, mission.Passengers));
        }
        Assert.True(Until(match, () => manager.CompletedTransports == 1, 8500), Describe(manager));
        Assert.True(mission.Returned);
        Assert.All(late, unit => Assert.NotEqual(mission.Carrier, unit.TargetEntityId));
        Assert.Equal(expectedDelivery == 0, mission.Aborted);
        Assert.Equal(expectedDelivery, mission.Delivered);
        Assert.Equal(0, Player(match).RejectedAirOrders);
    }

    /// <summary>A boarding group cut off after planning times out and cancels every remaining boarding order.</summary>
    [Fact]
    public void BlockedLoadingTimesOutAndReleasesPassengers()
    {
        var match = Create(cliff: true);
        AddAircraft(match, GameSpriteFaction.Remnants, true, 24, 32);
        AddGround(match, GameSpriteFaction.Remnants, 28, 28);
        var manager = Player(match).Manager;
        Assert.True(Until(match, () => manager.Transport?.Phase == AirTransportPhase.Loading, 1600));
        var mission = manager.Transport!;
        // Move the loading site across the barrier after the plan was accepted: nobody can board there.
        mission.Home = FixedVector2.FromPixels(20 * 32, 64 * 32);
        mission.Phase = AirTransportPhase.Gathering;
        Assert.True(Until(match, () => manager.CompletedTransports == 1, 6000), Describe(manager));
        Assert.True(mission.Aborted);
        Assert.All(match.State.Map.Entities.OfType<MobileEntity>().Where(unit => mission.Passengers.Contains(unit.Id)),
            unit => Assert.NotEqual(mission.Carrier, unit.TargetEntityId));
    }

    /// <summary>A hidden or removed target cancels a raid without awarding imaginary damage.</summary>
    [Fact]
    public void DisappearingRaidTargetDoesNotEarnDamageCredit()
    {
        var match = Create();
        AddAircraft(match, GameSpriteFaction.Remnants, false, 25, 30);
        AddAircraft(match, GameSpriteFaction.Remnants, false, 30, 30);
        var manager = Player(match).Manager;
        Assert.True(Until(match, () => manager.Raid is not null, 100));
        var mission = manager.Raid!;
        match.State.Map.RemoveEntity(match.State.Map.Entities.Single(entity => entity.Id == mission.Target));
        Assert.True(Until(match, () => manager.CompletedRaids == 1, 3000));
        Assert.Equal(mission.InitialTargetHealth, mission.TargetHealth);
        Assert.True(manager.Experience.Correction(mission.Context, match.CurrentTick) < 0);
    }

    /// <summary>A brief loss of target visibility does not cancel loaded or gathering aircraft.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TemporaryFogLossPreservesMission(bool transport)
    {
        var match = Create(fog: true, cliff: transport);
        AddAircraft(match, GameSpriteFaction.Remnants, transport, 24, 32);
        if (transport) AddGround(match, GameSpriteFaction.Remnants, 28, 28);
        else AddAircraft(match, GameSpriteFaction.Remnants, false, 30, 32);
        int observerProduct = GameAi.BuildingPlacement.Common.CampBuildingSet.Resolve(GameSpriteFaction.Remnants).MobileOilExtractorDefinitionId;
        var observer = AddUnit(match, observerProduct, 1, 76, 76);
        var manager = Player(match).Manager;
        Assert.True(Until(match, () => transport ? manager.Transport is not null : manager.Raid is not null, 400));
        Guid target = transport ? manager.Transport!.Target : manager.Raid!.Target;
        match.State.Map.RemoveEntity(observer);
        Until(match, () => false, match.CurrentTick + 100);
        Inspect(match, world => Assert.DoesNotContain(world.VisibleEnemyStructureObservations, building => building.Id == target));
        if (transport)
        {
            Assert.NotNull(manager.Transport);
            Assert.False(manager.Transport.Aborted);
            Assert.NotEqual(AirTransportPhase.Returning, manager.Transport.Phase);
            Assert.True(Until(match, () => manager.DeliveredUnits > 0, 8500), Describe(manager));
        }
        else
        {
            Assert.NotNull(manager.Raid);
            Assert.NotEqual(AirRaidPhase.Returning, manager.Raid.Phase);
            Assert.True(Until(match, () => manager.Raid?.TargetHealth < manager.Raid?.InitialTargetHealth, 6000), Describe(manager));
        }
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Expired hidden information produces a bounded return and no imaginary destruction credit.</summary>
    [Fact]
    public void HiddenTargetMemoryExpires()
    {
        var match = Create(fog: true);
        Inspect(match, world =>
        {
            var hidden = FixedVector2.FromPixels(80 * 32, 80 * 32);
            Assert.False(AirTargetMemory.Expired(world, Guid.NewGuid(), hidden, world.CurrentTick));
            Assert.True(AirTargetMemory.Expired(world, Guid.NewGuid(), hidden, world.CurrentTick - 3600));
        });
    }

    /// <summary>An ordinary fog-enabled commander discovers a disconnected enemy with an aircraft.</summary>
    [Fact]
    public void AirScoutRevealsEnemyAcrossBarrier()
    {
        var match = Create(fog: true, cliff: true, normal: true);
        AddAircraft(match, GameSpriteFaction.Remnants, false, 25, 30);
        var neon = (NeonPlayerAi)match.ComputerPlayers.Single();
        var exploration = neon.Commander.Managers.OfType<GameAi.AiBotNeon.Exploration.ExplorationManager>().Single();
        Assert.True(Until(match, () => exploration.Knowledge.Contacts.Any(contact => contact.Building), 12000),
            exploration.SaveState().GetRawText());
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>The flight planner can bypass an observed anti-air battery instead of flying through its range.</summary>
    [Fact]
    public void FlightLaneAvoidsMidRouteAirDefense()
    {
        var match = Create();
        int defense = ArmyCapabilities.AirDefense(GameEconomyDefinitions.Capture())!.Id;
        AddUnit(match, defense, 2, 50, 50);
        Inspect(match, world =>
        {
            var start = FixedVector2.FromPixels(20 * 32, 20 * 32);
            var end = FixedVector2.FromPixels(80 * 32, 80 * 32);
            Assert.False(AirMissionPlanner.SafeFlight(world, start, end));
            var lane = AirMissionPlanner.Lane(world, start, end);
            Assert.NotNull(lane);
            Assert.True(AirMissionPlanner.SafeFlight(world, start, lane.Value));
            Assert.True(AirMissionPlanner.SafeFlight(world, lane.Value, end));
        });
    }

    /// <summary>A long ground detour can justify flight even when the two land areas remain connected.</summary>
    [Fact]
    public void SubstantialGroundDetourJustifiesAnAirlift()
    {
        var match = Create();
        for (int x = 0; x < 90; x++) match.State.Map.Tiles[x, 48].Terrain = TerrainAttribute.CliffSouth;
        var passenger = AddGround(match, GameSpriteFaction.Remnants, 28, 28);
        int stationId = GameEconomyDefinitions.Capture().Roles[BuildOrderRoles.PowerStation];
        var station = NeonTestMatch.CreateBuilding(stationId, 28, 70, ownerId: 2);
        match.State.Map.AddEntity(station);
        Inspect(match, world =>
        {
            var plan = AirMissionPlanner.Drop(world, 130, world.OwnUnitObservations.Single(unit => unit.Id == passenger.Id),
                world.VisibleEnemyStructureObservations.Single(building => building.Id == station.Id));
            Assert.NotNull(plan);
            Assert.False(plan.Blocked);
        });
    }

    /// <summary>Affordable airlift demand includes its producer and research instead of bypassing economic planning.</summary>
    [Fact]
    public void ProductionDemandRespectsBudgetEmergencyAndAbsoluteCounts()
    {
        var match = Create(cliff: true);
        AddGround(match, GameSpriteFaction.Remnants, 28, 28);
        var manager = Player(match).Manager;
        Until(match, () => match.CurrentTick >= 40, 40);
        Inspect(match, world =>
        {
            var definitions = GameEconomyDefinitions.Capture();
            var observation = new GameStrategyObservation().Capture(world, definitions);
            var plan = new StrategyPlan(StrategyKind.Growth, EconomyDemand.Empty, world.Resources, [], false, "test protected funds");
            Assert.Empty(manager.Apply(world, observation, plan).Demand.Goals);
        });
        match.State.Production.Players[1].AddResources(100000, isIncome: false);
        Inspect(match, world =>
        {
            var definitions = GameEconomyDefinitions.Capture();
            var observation = new GameStrategyObservation().Capture(world, definitions);
            var plan = new StrategyPlan(StrategyKind.Growth, EconomyDemand.Empty, 0, [], false, "test aircraft request");
            var result = manager.Apply(world, observation, plan);
            var transport = Assert.Single(result.Demand.Goals.OfType<EconomyUnitGoal>(), goal => UnitDefinitionCatalog.Get(goal.ProductId).TransportCapacity > 0);
            Assert.Equal(1, transport.Count);
            Assert.Contains(result.Demand.Goals.OfType<EconomyBuildingGoal>(), goal => goal.ProductId == definitions.Products[transport.ProductId].ProducerId);
            Assert.Contains(result.Demand.Goals.OfType<EconomyBuildingGoal>(), goal => goal.ProductId == definitions.Roles[BuildOrderRoles.ResearchBuilding]);
            var repeated = manager.Apply(world, observation, result);
            Assert.Equal(result.Demand.Goals, repeated.Demand.Goals);
            var emergency = new StrategyPlan(StrategyKind.Replacement, EconomyDemand.Empty, 0, [], true, "test emergency");
            Assert.Same(emergency, manager.Apply(world, observation, emergency));
        });
    }

    /// <summary>Budget for one producer and the absolute aircraft target, keeping a scout affordable on its own.</summary>
    [Theory]
    [InlineData(1000, 1)]
    [InlineData(1499, 1)]
    [InlineData(1500, 3)]
    public void ScoutAndRaidShareProductionCosts(int budget, int expectedCount)
    {
        var match = Create();
        match.State.Production.Players[1].AddResources(2000, isIncome: false);
        Inspect(match, world =>
        {
            var catalog = GameEconomyDefinitions.Capture();
            var observation = new GameStrategyObservation().Capture(world, catalog);
            int headquarters = world.OwnStructureObservations.First().DefinitionId;
            var pad = new EconomyProduct(9001, "Pad", 750, 1, headquarters, 0, true);
            var aircraft = new EconomyProduct(9002, "Aircraft", 250, 1, pad.Id, 0, false);
            var definitions = new EconomyDefinitions([catalog.Products[headquarters], pad, aircraft],
                catalog.Upgrades, catalog.TicksPerSecond, catalog.StepsPerSecond, catalog.ResourceScale,
                catalog.TankCapacity, catalog.MaximumQueueCount, "shared aircraft", catalog.Rules);
            var plan = new StrategyPlan(StrategyKind.Growth, EconomyDemand.Empty, world.Resources - budget,
                [], false, "shared aircraft");

            var result = SupportProduction.Apply(world, observation, definitions, plan, [(aircraft.Id, 1), (aircraft.Id, 3)]);

            Assert.Single(result.Demand.Goals.OfType<EconomyBuildingGoal>(), goal => goal.ProductId == pad.Id);
            Assert.Equal(expectedCount, Assert.Single(result.Demand.Goals.OfType<EconomyUnitGoal>()).Count);
        });
    }

    /// <summary>A reserved scout does not consume either of the two free aircraft required to start a raid.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void RaidProductionExcludesReservedScout(GameSpriteFaction faction)
    {
        var match = Create(faction);
        var scout = AddAircraft(match, faction, false, 25, 30);
        AddAircraft(match, faction, false, 30, 30);
        var player = Player(match);
        player.Reserved.Add(scout.Id);
        match.State.Production.Players[1].AddResources(100000, isIncome: false);
        Until(match, () => match.CurrentTick >= 40, 40);
        Assert.Null(player.Manager.Raid);

        Inspect(match, world =>
        {
            var definitions = GameEconomyDefinitions.Capture(faction);
            var observation = new GameStrategyObservation().Capture(world, definitions);
            var plan = new StrategyPlan(StrategyKind.Growth, EconomyDemand.Empty, 0, [], false, "test reserved scout");
            var demand = player.Manager.Apply(world, observation, plan);
            var goal = Assert.Single(demand.Demand.Goals.OfType<EconomyUnitGoal>(), goal => goal.ProductId == scout.DefinitionId);
            Assert.Equal(3, goal.Count);
        });

        AddAircraft(match, faction, false, 35, 30);
        Assert.True(Until(match, () => player.Manager.Raid is not null, 300), Describe(player.Manager));
        Assert.Equal(2, player.Manager.Raid!.Members.Length);
        Assert.DoesNotContain(scout.Id, player.Manager.Raid.Members);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Repeated restoration during real flight leaves every future decision and simulation tick unchanged.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RestoringEveryDecisionIsDeterministic(bool transport)
    {
        var first = Create(cliff: transport);
        var second = Create(cliff: transport);
        foreach (var match in new[] { first, second })
        {
            AddAircraft(match, GameSpriteFaction.Remnants, transport, 24, 32);
            if (transport) AddGround(match, GameSpriteFaction.Remnants, 28, 28);
            else AddAircraft(match, GameSpriteFaction.Remnants, false, 30, 32);
        }
        Player(second).RestoreEachDecision = true;
        for (int tick = 0; tick < 4000 && !first.IsComplete && !second.IsComplete; tick++)
        {
            first.AdvanceTick();
            second.AdvanceTick();
        }
        Assert.Equal(Player(first).Manager.SaveState().GetRawText(), Player(second).Manager.SaveState().GetRawText());
        Assert.Equal(GameCoreLib.Multiplayer.GameStateHasher.Compute(first.State), GameCoreLib.Multiplayer.GameStateHasher.Compute(second.State));
        Assert.Empty(first.CreateResult().AiFailures);
        Assert.Empty(second.CreateResult().AiFailures);
    }

    /// <summary>The full production commander preserves active missions through real simulation snapshot reloads.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OrdinaryNeonResumesActiveAirMissions(bool transport)
    {
        var first = Create(cliff: transport, normal: true);
        var second = Create(cliff: transport, normal: true, resumeTicks: [500, 900, 1300]);
        foreach (var match in new[] { first, second })
        {
            var neon = (NeonPlayerAi)match.ComputerPlayers.Single();
            neon.SetOnlineLearning(!transport);
            neon.Commander.Managers.OfType<DemandManager>().Single().Publish(new EconomyDemand([], new EconomyCapacityTargets()));
            AddAircraft(match, GameSpriteFaction.Remnants, transport, 24, 32);
            if (transport)
                for (int i = 0; i < 6; i++) AddGround(match, GameSpriteFaction.Remnants, 28 + i * 2, 28);
            else AddAircraft(match, GameSpriteFaction.Remnants, false, 30, 32);
        }
        bool savedActive = false;
        for (int tick = 0; tick < 4500 && !first.IsComplete && !second.IsComplete; tick++)
        {
            first.AdvanceTick();
            second.AdvanceTick();
            if (first.CurrentTick is 500 or 900 or 1300)
            {
                var air = ((NeonPlayerAi)first.ComputerPlayers.Single()).Commander.Managers.OfType<AirMissionManager>().Single();
                savedActive |= transport ? air.Transport is not null : air.Raid is not null;
            }
        }
        Assert.True(savedActive);
        Assert.Empty(first.CreateResult().AiFailures);
        Assert.Empty(second.CreateResult().AiFailures);
        Assert.Equal(GameCoreLib.Multiplayer.GameStateHasher.Compute(first.State), GameCoreLib.Multiplayer.GameStateHasher.Compute(second.State));
        var original = (NeonPlayerAi)first.ComputerPlayers.Single();
        var restored = (NeonPlayerAi)second.ComputerPlayers.Single();
        Assert.Equal(original.SaveState(), restored.SaveState());
        var completed = original.Commander.Managers.OfType<AirMissionManager>().Single();
        Assert.True(transport ? completed.DeliveredUnits > 0 : completed.CompletedRaids > 0, Describe(completed));
        Assert.Equal(!transport, completed.Experience.Enabled);
        if (transport) Assert.Equal(0, completed.Experience.Outcomes);
    }

    /// <summary>The ordinary economy builds a requested transport and its missing technology from actual strategic demand.</summary>
    [Fact]
    public void OrdinaryNeonBuildsRequestedTransport()
    {
        var match = Create(cliff: true, normal: true);
        match.State.Map.AddEntity(new OilPatch(FixedVector2.FromPixels(32 * 32, 26 * 32), 0, 16));
        match.State.Production.Players[1].AddResources(100000, isIncome: false);
        for (int i = 0; i < 6; i++) AddGround(match, GameSpriteFaction.Remnants, 28 + i * 2, 28);
        int defense = ArmyCapabilities.AirDefense(GameEconomyDefinitions.Capture())!.Id;
        foreach (var target in match.State.Map.Entities.OfType<StructureEntity>().Where(entity => entity.OwnerId == 2).ToArray())
        {
            var tile = AiGeometry.GetCell(target.Position);
            AddUnit(match, defense, 2, tile.X - 3, tile.Y - 3);
        }
        var neon = (NeonPlayerAi)match.ComputerPlayers.Single();
        var demand = neon.Commander.Managers.OfType<DemandManager>().Single();
        Assert.True(Until(match, () => demand.Demand.Goals.OfType<EconomyUnitGoal>().Any(goal => goal.ProductId == 130), 600));
        Assert.True(Until(match, () => match.State.Map.Entities.OfType<Aircraft>().Any(unit => unit.OwnerId == 1 && unit.DefinitionId == 130), 18000),
            string.Join("; ", neon.DescribeState().Select(entry => System.Text.Json.JsonSerializer.Serialize(entry))));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Creates a real match with an isolated air controller and ordinary combat ownership checks.</summary>
    private static HeadlessMatch Create(GameSpriteFaction faction = GameSpriteFaction.Remnants, bool cliff = false, bool fog = false,
        bool normal = false, IReadOnlyList<int>? resumeTicks = null)
    {
        var factory = new Factory(normal);
        PlayerAiCatalog.Register(factory);
        var level = new GameLevel(new GameMap(96, 96));
        level.AddStartPosition(new StartPosition { PosX = 20 * 32, PosY = 20 * 32 });
        level.AddStartPosition(new StartPosition { PosX = 80 * 32, PosY = 80 * 32 });
        if (cliff) for (int x = 0; x < 96; x++) level.Map.Tiles[x, 48].Terrain = TerrainAttribute.CliffSouth;
        return HeadlessMatch.Create(new HeadlessMatchSetup(level,
            [new HeadlessPlayerSetup(1, faction, 1, aiSelection: new(factory.Id)), new HeadlessPlayerSetup(2, faction, 2)])
        {
            StartingForce = HeadlessStartingForce.DeployedBase, RandomSeed = 8123,
            ResumeTicks = resumeTicks ?? [],
            FogOfWarMode = fog ? MultiplayerFogOfWarMode.LineOfSight : MultiplayerFogOfWarMode.Off,
            StartPositionIndices = new Dictionary<int, int> { [1] = 0, [2] = 1 },
        });
    }

    /// <summary>Adds a real faction aircraft without bypassing takeoff, landing or cargo rules.</summary>
    private static MobileEntity AddAircraft(HeadlessMatch match, GameSpriteFaction faction, bool transport, int x, int y)
    {
        var definitions = GameEconomyDefinitions.Capture(faction);
        int id = definitions.Products.Keys.Where(id => UnitDefinitionCatalog.TryGet(id, out var unit) && unit.Kind == ProductionProductKind.Aircraft &&
            (transport ? unit.TransportCapacity > 0 : ArmyCapabilities.IsCombatUnit(id) && CombatDefinitionCatalog.Get(id).WeaponIds.Select(WeaponCatalog.Get)
                .Any(weapon => weapon.GetDefaultBaseDamage(DamageClass.Building) > 0 && !weapon.Flags.HasFlag(WeaponFlags.AirTargetsOnly)))).Order().First();
        return AddUnit(match, id, 1, x, y);
    }

    /// <summary>Adds one ordinary infantry passenger for the selected faction.</summary>
    private static MobileEntity AddGround(HeadlessMatch match, GameSpriteFaction faction, int x, int y) =>
        AddUnit(match, GameEconomyDefinitions.Capture(faction).Roles[BuildOrderRoles.InfantryType1], 1, x, y);

    /// <summary>Constructs the correct simulation entity for a public unit definition.</summary>
    private static MobileEntity AddUnit(HeadlessMatch match, int id, int owner, int x, int y)
    {
        var definition = UnitDefinitionCatalog.Get(id);
        var position = FixedVector2.FromPixels(x * 32, y * 32);
        MobileEntity unit = definition.Kind switch
        {
            ProductionProductKind.Aircraft => new Aircraft(position, definition.MaximumHitPoints, owner, id, definition.SpriteId),
            ProductionProductKind.Vehicle => new Vehicle(position, definition.MaximumHitPoints, owner, id, definition.SpriteId),
            _ => new Infantry(position, definition.MaximumHitPoints, owner, id, definition.SpriteId),
        };
        unit.RestorePersistentState(new Guid(x + y * 100 + id * 10000, 0, 0, new byte[8]));
        match.State.Map.AddEntity(unit);
        return unit;
    }

    /// <summary>Runs the actual lockstep loop until a condition or bounded deadline.</summary>
    private static bool Until(HeadlessMatch match, Func<bool> condition, int tick) => NeonTestMatch.AdvanceUntil(match, condition, tick);

    /// <summary>Gets the isolated controller host of this match.</summary>
    private static AirPlayer Player(HeadlessMatch match) => (AirPlayer)match.ComputerPlayers.Single();

    /// <summary>Includes detached mission state when a real-world progression assertion fails.</summary>
    private static string Describe(AirMissionManager manager) => manager.SaveState().GetRawText();

    /// <summary>Borrows a legal world view only for the synchronous inspection.</summary>
    private static void Inspect(HeadlessMatch match, Action<AiWorldView> inspect)
    {
        var scope = new AiDecisionScope();
        try { inspect(new AiWorldView(match.State, match.State.Production.Players[1], scope)); }
        finally { scope.Invalidate(); }
    }

    /// <summary>Registers one isolated test player without altering the production Neon factory.</summary>
    private sealed class Factory(bool normal) : IPlayerAiFactory
    {
        public string Id { get; } = "neon-air-test-" + Guid.NewGuid().ToString("N");
        public string DisplayName => Id;
        /// <inheritdoc/>
        public IPlayerAi Create(AiPlayerSetup setup, string? configurationId) => normal
            ? new NeonPlayerAiFactory().Create(setup, configurationId) : new AirPlayer(setup);
    }

    /// <summary>Runs the real air and combat managers with exclusive command ownership.</summary>
    private sealed class AirPlayer : IPlayerAi
    {
        public int PlayerId { get; }
        public AiSkillProfile Profile { get; }
        public AirMissionManager Manager { get; set; }
        public CombatManager Combat { get; }
        public int RejectedAirOrders { get; private set; }
        public bool RestoreEachDecision { get; set; }
        /// <summary>Represents units owned by a separate scouting or support controller.</summary>
        public HashSet<Guid> Reserved { get; } = [];
        /// <summary>Uses the actual embedded neural combat weights.</summary>
        public AirPlayer(AiPlayerSetup setup)
        {
            PlayerId = setup.PlayerId;
            Profile = AiSkillProfile.FromSkill(setup.Skill);
            var model = NeonModelBundle.LoadEmbedded().CombatModel!;
            Manager = new(model, Reserved.Contains);
            Combat = new(model, id => Reserved.Contains(id) || Manager.ClaimedUnits.Contains(id));
        }
        /// <inheritdoc/>
        public void Prepare(AiWorldView world) { Manager.Prepare(world); Combat.Prepare(world); }
        /// <inheritdoc/>
        public void Think(AiWorldView world, AiCommandIssuer commands)
        {
            if (RestoreEachDecision)
            {
                var restored = new AirMissionManager(NeonModelBundle.LoadEmbedded().CombatModel!, Reserved.Contains);
                restored.RestoreState(Manager.SaveState());
                restored.Prepare(world);
                Manager = restored;
            }
            int rejected = commands.RejectedCommandCount;
            Manager.Decide(world, commands);
            RejectedAirOrders += commands.RejectedCommandCount - rejected;
            Combat.Decide(world, commands);
        }
    }
}
