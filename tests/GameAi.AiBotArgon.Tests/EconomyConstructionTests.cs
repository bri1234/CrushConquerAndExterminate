/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon.Managers.Base;
using GameAi.AiBotArgon.Managers.CampDefense;
using GameAi.AiBotArgon.Managers.Maintenance;
using GameAi.AiBotArgon.Managers.Opening;
using GameAi.BuildingPlacement.Common;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;
using static GameAi.AiBotArgon.Tests.ArgonTestMatch;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Verifies the first construction steps while Argon establishes its economy.</summary>
public sealed class EconomyConstructionTests
{
    /// <summary>A transient own-unit obstruction is cleared before the first building uses its planned anchor.</summary>
    [Fact]
    public void OwnUnitLeavesPlannedPowerStationSiteBeforeConstruction()
    {
        HeadlessMatch match = Create();
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        AdvanceUntil(match, () => Opening(match).IsDeploymentComplete);

        Point anchor = Opening(match).Site!.PowerStationAnchor;
        BuildingFootprint footprint = BuildingDefinitionCatalog.Get(camp.PowerStationDefinitionId).Footprint;
        Rectangle site = footprint.GetTileBounds(anchor.X, anchor.Y);
        FixedVector2 buildingPosition = footprint.GetAnchorPosition(anchor.X, anchor.Y);
        Infantry blocker = match.State.Map.Entities.OfType<Infantry>()
            .First(unit => unit.OwnerId == ArgonPlayerId);
        blocker.Position = AiGeometry.GetPosition(site.Center);

        AdvanceDecision(match);

        Assert.False(HasStarted(match, camp.PowerStationDefinitionId));
        Assert.Contains(blocker.Id, Player(match).Commander.Managers.OfType<BaseManager>()
            .Single().UnitsClearingBuildingSites);
        Assert.False(new Rectangle(site.X - 2, site.Y - 2, site.Width + 4, site.Height + 4)
            .Contains(AiGeometry.GetTile(blocker.Destination)));

        AdvanceUntil(match, () => HasStarted(match, camp.PowerStationDefinitionId));
        Building powerStation = Assert.Single(match.State.Map.Entities.OfType<Building>(), building =>
            building.OwnerId == ArgonPlayerId && building.DefinitionId == camp.PowerStationDefinitionId);
        Assert.Equal(buildingPosition, powerStation.Position);
        Assert.False(site.Contains(AiGeometry.GetTile(blocker.Position)));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// A tanker on a planned site is not ordered away, because a move order would park it for good; it drives on
    /// by itself and the site is used once it is free.
    /// </summary>
    [Fact]
    public void ShuttlingTankerOnPlannedSiteKeepsDelivering()
    {
        HeadlessMatch match = Create();
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        AdvanceUntil(match, () => Opening(match).IsDeploymentComplete);

        Point anchor = Opening(match).Site!.PowerStationAnchor;
        Rectangle site = BuildingDefinitionCatalog.Get(camp.PowerStationDefinitionId).Footprint
            .GetTileBounds(anchor.X, anchor.Y);
        UnitDefinition definition = UnitDefinitionCatalog.Get(camp.TankerDefinitionId);
        var tanker = new Vehicle(AiGeometry.GetPosition(site.Center), definition.MaximumHitPoints, ArgonPlayerId,
            camp.TankerDefinitionId, definition.SpriteId);
        match.State.Map.AddEntity(tanker);

        AdvanceUntil(match, () => HasStarted(match, camp.PowerStationDefinitionId));

        Assert.Equal(TankerControlMode.Automatic, tanker.TankerControlMode);
        Assert.False(site.Contains(AiGeometry.GetTile(tanker.Position)));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// The vehicle factory starts only once the power station is operational, because products of the
    /// headquarters share its build rate and the first income building should get it alone.
    /// </summary>
    [Fact]
    public void EconomyBuildingsStartInOrder()
    {
        HeadlessMatch match = Create();
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        int vehicleTypeTwo = ProductionDefinitionCatalog.All.Single(product =>
            product.Faction == GameSpriteFaction.Remnants && product.Kind == ProductionProductKind.Vehicle &&
            product.SidebarIconIndex == 20).DefinitionId;

        AdvanceUntil(match, () => Opening(match).IsDeploymentComplete);
        AdvanceUntil(match, () => HasStarted(match, camp.PowerStationDefinitionId));
        Assert.False(HasStarted(match, camp.VehicleFactoryDefinitionId));

        AdvanceDecision(match);
        AdvanceUntil(match, () => HasStarted(match, camp.VehicleFactoryDefinitionId));
        Assert.True(IsOperational(match, camp.PowerStationDefinitionId));
        AdvanceDecision(match);

        for (int decision = 0; decision < 10; decision++)
        {
            AdvanceDecision(match);
            Assert.Equal(0, match.State.Production.Orders.Count(order =>
                order.PlayerId == ArgonPlayerId && order.Kind == ProductionOrderKind.Product &&
                order.DefinitionId == vehicleTypeTwo));
        }

        Assert.InRange(StructureCount(match, camp.PowerStationDefinitionId), 0, 1);
        Assert.InRange(StructureCount(match, camp.VehicleFactoryDefinitionId), 0, 1);
        Assert.InRange(OrderCount(match, camp.PowerStationDefinitionId), 0, 1);
        Assert.InRange(OrderCount(match, camp.VehicleFactoryDefinitionId), 0, 1);

        AdvanceUntil(match, () => IsOperational(match, camp.VehicleFactoryDefinitionId));
        AdvanceDecision(match);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>After a Mechanoids factory finishes, one order queues three vehicle type two units.</summary>
    [Fact]
    public void CompletedFactoryStartsThreeVehicleTypeTwoUnits()
    {
        HeadlessMatch match = Create(argonFaction: GameSpriteFaction.Mechanoids);
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids);
        int vehicleTypeTwo = ProductionDefinitionCatalog.All.Single(product =>
            product.Faction == GameSpriteFaction.Mechanoids && product.Kind == ProductionProductKind.Vehicle &&
            product.SidebarIconIndex == 20).DefinitionId;

        AdvanceUntil(match, () => IsOperational(match, camp.VehicleFactoryDefinitionId));
        AdvanceUntil(match, () => OrderCount(match, vehicleTypeTwo) > 0);

        ProductionOrder order = Assert.Single(match.State.Production.Orders, candidate =>
            candidate.PlayerId == ArgonPlayerId && candidate.DefinitionId == vehicleTypeTwo);
        Assert.Equal(3, order.RemainingCount + order.CompletedCount);

        AdvanceDecision(match);
        Assert.Equal(1, OrderCount(match, vehicleTypeTwo));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Camp defense adds the three ordered vehicles to the initial defenders but leaves a later unassigned vehicle free.</summary>
    [Fact]
    public void CampDefenseOwnsThreeNewVehicles()
    {
        HeadlessMatch match = Create(argonFaction: GameSpriteFaction.Mechanoids);
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids);
        int definitionId = camp.LightAssaultVehicleDefinitionId;
        UnitDefinition definition = UnitDefinitionCatalog.Get(definitionId);
        var existing = new Vehicle(FixedVector2.FromPixels(45 * MapTile.WidthInPixels,
            45 * MapTile.HeightInPixels), definition.MaximumHitPoints, ArgonPlayerId,
            definitionId, definition.SpriteId);
        match.State.Map.AddEntity(existing);

        CampDefenseManager defense = Player(match).Commander.Managers.OfType<CampDefenseManager>().Single();
        HashSet<Guid> initialDefenders = defense.AssignedUnitIds.ToHashSet();

        AdvanceUntil(match, () => IsOperational(match, camp.VehicleFactoryDefinitionId));
        Assert.Equal(2, initialDefenders.Count);
        Assert.True(initialDefenders.SetEquals(defense.AssignedUnitIds));
        Assert.False(HasStarted(match, camp.ResearchBuildingDefinitionId));

        AdvanceUntil(match, () => OrderCount(match, definitionId) > 0);
        ProductionOrder order = Assert.Single(match.State.Production.Orders, candidate =>
            candidate.PlayerId == ArgonPlayerId && candidate.DefinitionId == definitionId);
        Assert.Equal(3, order.RemainingCount + order.CompletedCount);

        AdvanceUntil(match, () => HasStarted(match, camp.ResearchBuildingDefinitionId), maximumTicks: 18000);
        AdvanceUntil(match, () => defense.AssignedUnitIds.Count == initialDefenders.Count + 3, maximumTicks: 18000);

        Assert.DoesNotContain(existing.Id, defense.AssignedUnitIds);
        Assert.All(defense.AssignedUnitIds.Where(id => !initialDefenders.Contains(id)), id => Assert.Contains(match.State.Map.Entities,
            entity => entity is Vehicle vehicle && vehicle.Id == id &&
            vehicle.OwnerId == ArgonPlayerId && vehicle.DefinitionId == definitionId));
        Assert.Equal(3, match.State.Map.Entities.OfType<Vehicle>().Count(vehicle =>
            vehicle.OwnerId == ArgonPlayerId && vehicle.DefinitionId == definitionId &&
            vehicle.Id != existing.Id));

        AdvanceUntil(match, () => defense.AssignedPositions.Keys.Count(id => !initialDefenders.Contains(id)) == 3,
            maximumTicks: 18000);
        Point[] positions = [.. defense.AssignedPositions.Values.Select(position => position.Anchor)];
        Assert.All(defense.AssignedPositions.Where(assignment => !initialDefenders.Contains(assignment.Key)), assignment =>
        {
            Vehicle vehicle = Assert.Single(match.State.Map.Entities.OfType<Vehicle>(),
                candidate => candidate.Id == assignment.Key);
            Point current = AiGeometry.GetTile(vehicle.Position);
            Point target = assignment.Value.Anchor;
            Assert.True(vehicle.Destination == AiGeometry.GetPosition(target) ||
                Math.Max(Math.Abs(current.X - target.X), Math.Abs(current.Y - target.Y)) <= 1);
        });

        for (int first = 0; first < positions.Length; first++)
        {
            for (int second = first + 1; second < positions.Length; second++)
            {
                Assert.True(Math.Max(
                    Math.Abs(positions[first].X - positions[second].X),
                    Math.Abs(positions[first].Y - positions[second].Y)) >= 3);
            }
        }

        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>The opening orders armed defense vehicles that a new vehicle factory can build.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void DefenseVehicleNeedsNoFactoryUpgrade(GameSpriteFaction faction)
    {
        int vehicle = OpeningManager.SelectDefenseVehicle(CampBuildingSet.Resolve(faction));

        Assert.Equal(0, ProductionDefinitionCatalog.Get(vehicle).RequiredUpgradeLevel);
        Assert.True(CombatLoadoutResolver.TryResolve(vehicle, 0, out CombatDefinition? combat));
        Assert.True(combat.IsArmed);
    }

    /// <summary>The Remnants opening gets its defense vehicles and goes on to the research building.</summary>
    [Fact]
    public void RemnantOpeningStartsTheResearchBuilding()
    {
        HeadlessMatch match = Create();
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        CampDefenseManager defense = Player(match).Commander.Managers.OfType<CampDefenseManager>().Single();
        int initialDefenders = defense.AssignedUnitIds.Count;

        AdvanceUntil(match, () => HasStarted(match, camp.ResearchBuildingDefinitionId), maximumTicks: 18000);
        AdvanceUntil(match, () => defense.AssignedUnitIds.Count == initialDefenders + 3, maximumTicks: 18000);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>The research lab upgrades the vehicle factory and then the power station twice.</summary>
    [Fact]
    public void ResearchLabUpgradesVehicleFactoryThenPowerStation()
    {
        HeadlessMatch match = Create(argonFaction: GameSpriteFaction.Mechanoids);
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids);

        AdvanceUntil(match, () => HasStarted(match, camp.ResearchBuildingDefinitionId));
        AdvanceDecision(match);

        AdvanceUntil(match, () => IsOperational(match, camp.ResearchBuildingDefinitionId));
        Building research = Assert.Single(match.State.Map.Entities.OfType<Building>(), building =>
            building.OwnerId == ArgonPlayerId && building.DefinitionId == camp.ResearchBuildingDefinitionId);
        Building vehicleFactory = Assert.Single(match.State.Map.Entities.OfType<Building>(), building =>
            building.OwnerId == ArgonPlayerId && building.DefinitionId == camp.VehicleFactoryDefinitionId);
        AdvanceUntil(match, () => HasUpgradeOrder(match, research.Id, vehicleFactory.Id));
        Assert.Equal(0, vehicleFactory.UpgradeLevel);

        AdvanceUntil(match, () => vehicleFactory.UpgradeLevel == 1);
        AdvanceUntil(match, () => HasUpgradeOrder(match, research.Id, vehicleFactory.Id));
        AdvanceUntil(match, () => vehicleFactory.UpgradeLevel == 2);

        Building powerStation = Assert.Single(match.State.Map.Entities.OfType<Building>(), building =>
            building.OwnerId == ArgonPlayerId && building.DefinitionId == camp.PowerStationDefinitionId);
        AdvanceUntil(match, () => HasUpgradeOrder(match, research.Id, powerStation.Id), maximumTicks: 18000);
        Assert.Equal(0, powerStation.UpgradeLevel);

        AdvanceUntil(match, () => powerStation.UpgradeLevel == 1);
        AdvanceUntil(match, () => HasUpgradeOrder(match, research.Id, powerStation.Id));

        // The second route's power station, ordered together with its mobile extractor, is paid first.
        AdvanceUntil(match, () => powerStation.UpgradeLevel == 2, maximumTicks: 12000);
        AdvanceDecision(match);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// At Extreme, after the factory upgrade, one tanker is queued even when a power station supplied one.
    /// </summary>
    [Fact]
    public void TankerOrderStartsAfterEarlierEconomySteps()
    {
        HeadlessMatch match = Create(argonFaction: GameSpriteFaction.Mechanoids, skill: MultiplayerAiSkill.Extreme);
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids);
        AdvanceUntil(match, () => match.State.Map.Entities.OfType<Building>().Any(building =>
            building.OwnerId == ArgonPlayerId && building.DefinitionId == camp.VehicleFactoryDefinitionId &&
            building.UpgradeLevel == 2), maximumTicks: 18000);
        Assert.Contains(match.State.Map.Entities.OfType<Vehicle>(), vehicle =>
            vehicle.OwnerId == ArgonPlayerId && vehicle.DefinitionId == camp.TankerDefinitionId);
        Assert.Equal(0, OrderCount(match, camp.TankerDefinitionId));

        AdvanceUntil(match, () => OrderCount(match, camp.TankerDefinitionId) > 0, maximumTicks: 18000);
        ProductionOrder order = Assert.Single(match.State.Production.Orders, candidate =>
            candidate.PlayerId == ArgonPlayerId && candidate.Kind == ProductionOrderKind.Product &&
            candidate.DefinitionId == camp.TankerDefinitionId);
        Assert.Equal(1, order.RemainingCount + order.CompletedCount);

        AdvanceDecision(match);
        Assert.Equal(1, OrderCount(match, camp.TankerDefinitionId));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// At Normal, which allows one route with one tanker, the opening orders no tanker: its economy is complete with
    /// the factory upgrade, and the power station's own tanker stays the only one.
    /// </summary>
    [Fact]
    public void OneTankerPerRouteOrdersNoTankerInTheOpening()
    {
        HeadlessMatch match = Create(argonFaction: GameSpriteFaction.Mechanoids);
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids);
        AdvanceUntil(match, () => Opening(match).IsEconomyComplete, maximumTicks: 24000);

        int deadline = match.CurrentTick + 6000;
        while (match.CurrentTick < deadline)
        {
            Assert.Equal(0, OrderCount(match, camp.TankerDefinitionId));
            AdvanceDecision(match);
        }

        Assert.Single(match.State.Map.Entities.OfType<Vehicle>(), vehicle =>
            vehicle.OwnerId == ArgonPlayerId && vehicle.DefinitionId == camp.TankerDefinitionId);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>The final weapons step ends at level two and starts no third upgrade.</summary>
    [Fact]
    public void WeaponsBuildingUpgradeStopsAtLevelTwo()
    {
        HeadlessMatch match = Create(argonFaction: GameSpriteFaction.Mechanoids);
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids);

        AdvanceUntil(match, () => IsOperational(match, camp.WeaponsBuildingDefinitionId), maximumTicks: 18000);
        Building weapons = Assert.Single(match.State.Map.Entities.OfType<Building>(), building =>
            building.OwnerId == ArgonPlayerId && building.DefinitionId == camp.WeaponsBuildingDefinitionId);
        Building research = Assert.Single(match.State.Map.Entities.OfType<Building>(), building =>
            building.OwnerId == ArgonPlayerId && building.DefinitionId == camp.ResearchBuildingDefinitionId);

        AdvanceUntil(match, () => weapons.UpgradeLevel == 2, maximumTicks: 24000);
        for (int decision = 0; decision < 10; decision++)
        {
            AdvanceDecision(match);
            Assert.Equal(2, weapons.UpgradeLevel);
            Assert.False(HasUpgradeOrder(match, research.Id, weapons.Id));
        }

        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>The strategy starts two towers in total and waits for both to become operational.</summary>
    /// <param name="hasExistingTower">Whether one tower already exists before the economy sequence.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EconomyStartsTwoLongRangeTowers(bool hasExistingTower)
    {
        HeadlessMatch match = Create(argonFaction: GameSpriteFaction.Mechanoids);
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids);
        int towerDefinitionId = camp.LongRangeTowerDefinitionId;

        if (hasExistingTower)
        {
            BuildingDefinition definition = BuildingDefinitionCatalog.Get(towerDefinitionId);
            match.State.Map.AddEntity(new Tower(
                FixedVector2.FromPixels(60 * MapTile.WidthInPixels, 60 * MapTile.HeightInPixels),
                definition.MaximumHitPoints, ArgonPlayerId, definition.Id, definition.SpriteId,
                (TowerKind)(definition.Id - 103))
            {
                State = StructureState.Operational,
            });
        }

        int firstStartedCount = hasExistingTower ? 2 : 1;
        AdvanceUntil(match, () => StructureCount(match, towerDefinitionId) == firstStartedCount,
            maximumTicks: 50000);

        ProductionOrder order = Assert.Single(match.State.Production.Orders, candidate =>
            candidate.PlayerId == ArgonPlayerId && candidate.Kind == ProductionOrderKind.Product &&
            candidate.DefinitionId == towerDefinitionId);
        Assert.Contains(match.State.Map.Entities.OfType<StructureEntity>(), structure =>
            structure.Id == order.TargetEntityId);

        if (!hasExistingTower)
        {
            AdvanceDecision(match);
        }

        AdvanceUntil(match, () => StructureCount(match, towerDefinitionId) == 2, maximumTicks: 50000);
        Assert.Equal(1, OperationalStructureCount(match, towerDefinitionId));

        AdvanceDecision(match);

        AdvanceUntil(match, () => OperationalStructureCount(match, towerDefinitionId) == 2,
            maximumTicks: 50000);
        AdvanceDecision(match);
        Assert.Equal(2, StructureCount(match, towerDefinitionId));

        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>An existing power station lets the strategy start with the vehicle factory.</summary>
    [Fact]
    public void ExistingPowerStationIsNotBuiltAgain()
    {
        HeadlessMatch match = Create(HeadlessStartingForce.DeployedBase);
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(camp.PowerStationDefinitionId);
        match.State.Map.AddEntity(new Building(
            FixedVector2.FromPixels(60 * MapTile.WidthInPixels, 60 * MapTile.HeightInPixels),
            definition.MaximumHitPoints, ArgonPlayerId, definition.Id, definition.SpriteId)
        {
            State = StructureState.Operational,
        });

        AdvanceUntil(match, () => Opening(match).IsDeploymentComplete);

        Assert.Equal(0, OrderCount(match, camp.PowerStationDefinitionId));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>A power station lost during the opening is ordered again before the remaining goals advance.</summary>
    [Fact]
    public void LostPowerStationIsRebuiltDuringOpening()
    {
        HeadlessMatch match = Create();
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        AdvanceUntil(match, () => IsOperational(match, camp.PowerStationDefinitionId) &&
            IsOperational(match, camp.VehicleFactoryDefinitionId), maximumTicks: 18000);

        Building powerStation = Assert.Single(match.State.Map.Entities.OfType<Building>(), building =>
            building.OwnerId == ArgonPlayerId && building.DefinitionId == camp.PowerStationDefinitionId);
        Assert.False(Opening(match).IsCompleted);
        match.State.Map.RemoveEntity(powerStation);

        AdvanceUntil(match, () => HasStarted(match, camp.PowerStationDefinitionId), maximumTicks: 24000);
        Assert.InRange(OrderCount(match, camp.PowerStationDefinitionId), 0, 1);
        Assert.InRange(StructureCount(match, camp.PowerStationDefinitionId), 0, 1);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// A power station lost after the opening's oil route stands is ordered only once, although the opening and the
    /// supply manager both replace it from then on.
    /// </summary>
    [Fact]
    public void LostPowerStationAfterEconomyHandoverIsRebuiltOnce()
    {
        HeadlessMatch match = Create();
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        AdvanceUntil(match, () => Opening(match).IsEconomyComplete, maximumTicks: 30000);

        Building powerStation = Assert.Single(match.State.Map.Entities.OfType<Building>(), building =>
            building.OwnerId == ArgonPlayerId && building.DefinitionId == camp.PowerStationDefinitionId);
        Assert.False(Opening(match).IsCompleted);
        match.State.Map.RemoveEntity(powerStation);

        AdvanceUntil(match, () => HasStarted(match, camp.PowerStationDefinitionId),
            maximumTicks: match.CurrentTick + 6000);
        for (int decision = 0; decision < 20; decision++)
        {
            AdvanceDecision(match);
            Assert.InRange(OrderCount(match, camp.PowerStationDefinitionId), 0, 1);
            Assert.InRange(StructureCount(match, camp.PowerStationDefinitionId), 0, 1);
        }

        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>The opening finishes after every required building and four assigned technicians.</summary>
    [Fact]
    public void OpeningCompletesAfterTechniciansAreAssigned()
    {
        HeadlessMatch match = Create(argonFaction: GameSpriteFaction.Mechanoids);
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids);

        AdvanceUntil(match, () => Opening(match).IsCompleted, maximumTicks: 75000);

        Assert.Equal(2, OperationalStructureCount(match, camp.LongRangeTowerDefinitionId));
        Assert.True(IsOperational(match, camp.InfantryFactoryDefinitionId));
        MaintenanceManager maintenance = Player(match).Commander.Managers.OfType<MaintenanceManager>().Single();
        Assert.Equal(4, maintenance.AssignedUnitIds.Count);

        CampDefenseManager defense = Player(match).Commander.Managers.OfType<CampDefenseManager>().Single();
        int openingDefenders = defense.AssignedUnitIds.Count;
        AdvanceUntil(match, () => defense.AssignedUnitIds.Count > openingDefenders, maximumTicks: 90000);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Advances decisions until the expected state appears.</summary>
    /// <param name="match">The match to advance.</param>
    /// <param name="condition">The expected state.</param>
    /// <param name="maximumTicks">The tick limit for reaching the state.</param>
    private static void AdvanceUntil(HeadlessMatch match, Func<bool> condition, int maximumTicks = 9000)
    {
        while (!condition())
        {
            Assert.True(match.CurrentTick < maximumTicks, "The expected economy state was not reached.");
            AdvanceDecision(match);
        }
    }

    /// <summary>Checks whether a building exists or has an active production order.</summary>
    /// <param name="match">The match to inspect.</param>
    /// <param name="definitionId">The building definition.</param>
    /// <returns>Whether construction has started.</returns>
    private static bool HasStarted(HeadlessMatch match, int definitionId) =>
        StructureCount(match, definitionId) > 0 || OrderCount(match, definitionId) > 0;

    /// <summary>Checks whether an own building is operational.</summary>
    /// <param name="match">The match to inspect.</param>
    /// <param name="definitionId">The building definition.</param>
    /// <returns>Whether the completed building exists.</returns>
    private static bool IsOperational(HeadlessMatch match, int definitionId) =>
        match.State.Map.Entities.OfType<StructureEntity>().Any(structure =>
            structure.OwnerId == ArgonPlayerId && structure.DefinitionId == definitionId &&
            structure.State == StructureState.Operational);

    /// <summary>Counts own structures of a building definition.</summary>
    /// <param name="match">The match to inspect.</param>
    /// <param name="definitionId">The building definition.</param>
    /// <returns>The structure count.</returns>
    private static int StructureCount(HeadlessMatch match, int definitionId) =>
        match.State.Map.Entities.OfType<StructureEntity>().Count(structure =>
            structure.OwnerId == ArgonPlayerId && structure.DefinitionId == definitionId);

    /// <summary>Counts own operational structures of a building definition.</summary>
    /// <param name="match">The match to inspect.</param>
    /// <param name="definitionId">The building definition.</param>
    /// <returns>The operational structure count.</returns>
    private static int OperationalStructureCount(HeadlessMatch match, int definitionId) =>
        match.State.Map.Entities.OfType<StructureEntity>().Count(structure =>
            structure.OwnerId == ArgonPlayerId && structure.DefinitionId == definitionId &&
            structure.State == StructureState.Operational);

    /// <summary>Counts own running orders of a building definition.</summary>
    /// <param name="match">The match to inspect.</param>
    /// <param name="definitionId">The building definition.</param>
    /// <returns>The order count.</returns>
    private static int OrderCount(HeadlessMatch match, int definitionId) =>
        match.State.Production.Orders.Count(order => order.PlayerId == ArgonPlayerId &&
            order.Kind == ProductionOrderKind.Product && order.DefinitionId == definitionId);

    /// <summary>Checks whether one building is upgrading another.</summary>
    /// <param name="match">The match to inspect.</param>
    /// <param name="researchId">The research lab entity identifier.</param>
    /// <param name="targetId">The target building entity identifier.</param>
    /// <returns>Whether the matching upgrade order is active.</returns>
    private static bool HasUpgradeOrder(HeadlessMatch match, Guid researchId, Guid targetId) =>
        match.State.Production.Orders.Any(order => order.PlayerId == ArgonPlayerId &&
            order.Kind == ProductionOrderKind.BuildingUpgrade &&
            order.ProducerEntityId == researchId && order.TargetEntityId == targetId);
}
