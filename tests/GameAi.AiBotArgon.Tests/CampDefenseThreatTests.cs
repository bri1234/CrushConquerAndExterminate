/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon.Managers;
using GameAi.AiBotArgon.Managers.CampDefense;
using GameAi.AiBotArgon.Managers.Units;
using GameAi.AiBotArgon.Perception;
using GameAi.BuildingPlacement.Common;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;
using static GameAi.AiBotArgon.Tests.ArgonTestMatch;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Checks how camp defense recognizes and answers different kinds of threats.</summary>
public sealed class CampDefenseThreatTests
{
    /// <summary>Raises neither a threat nor a loss when the starting vehicles deploy.</summary>
    [Fact]
    public void DeploymentRaisesNoThreatOrLoss()
    {
        HeadlessMatch match = Create();
        CampDefenseManager defense = Defense(match);
        WorldModel worldModel = Player(match).Commander.WorldModel;
        for (int decision = 0; decision < 200 && !Opening(match).IsDeploymentComplete; decision++)
        {
            AdvanceDecision(match);
            Assert.Empty(defense.ActiveThreats);
            Assert.DoesNotContain(worldModel.Events, change => change.Kind == WorldEventKind.OwnUnitLost);
        }

        Assert.True(Opening(match).IsDeploymentComplete);
        AdvanceDecision(match);
        Assert.Empty(defense.ActiveThreats);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Lets the reserve hunt an intruder that has reached the headquarters.</summary>
    [Fact]
    public void ReserveHuntsAnIntruderNearTheHeadquarters()
    {
        HeadlessMatch match = Create(extraDefenders: 12);
        CampDefenseManager defense = Defense(match);
        AdvanceDecisions(match, 8);

        Point headquarters = Opening(match).Site!.HeadquartersAnchor;
        DefensePosition inner = defense.AvailablePositions
            .OrderBy(position => Distance(position.Anchor, headquarters))
            .First();
        Vehicle enemy = AddEnemyVehicle(match, inner.Anchor);

        AdvanceDecision(match);

        Assert.True(defense.ActiveThreats.ContainsKey(CampThreatTracker.InnerAreaId),
            string.Join(", ", defense.ActiveThreats.Keys));
        Assert.Contains(match.State.Map.Entities.OfType<MobileEntity>(), unit =>
            unit.TargetEntityId == enemy.Id &&
            defense.AssignedPositions.TryGetValue(unit.Id, out DefensePosition post) &&
            post.SectorId == CampThreatTracker.InnerAreaId);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Attacks an enemy tower that can fire at the defenders of an approach.</summary>
    [Fact]
    public void EnemyTowerNearAnApproachIsAttacked()
    {
        HeadlessMatch match = Create(extraDefenders: 12);
        CampDefenseManager defense = Defense(match);
        AdvanceDecisions(match, 8);

        DefensePosition site = defense.AvailablePositions.First(position =>
            position.Kind == DefensePositionKind.Support &&
            !defense.AssignedPositions.Values.Contains(position));
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(
            CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids).GuardTowerDefinitionId);
        var tower = new Tower(AiGeometry.GetPosition(site.Anchor), definition.MaximumHitPoints,
            ArgonPlayerId + 1, definition.Id, definition.SpriteId, (TowerKind)(definition.Id - 103))
        {
            State = StructureState.Operational,
        };
        match.State.Map.AddEntity(tower);

        AdvanceDecisions(match, 2);

        Assert.Contains(defense.ActiveThreats.Values, threat =>
            threat.VisibleStructures.Any(structure => structure.Id == tower.Id));
        Assert.Contains(match.State.Map.Entities.OfType<MobileEntity>(), unit =>
            unit.OwnerId == ArgonPlayerId && unit.TargetEntityId == tower.Id);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Sends one defender to look for an attacker that damages the camp without being seen.</summary>
    [Fact]
    public void DamageWithoutVisibleAttackerStartsAnInvestigation()
    {
        HeadlessMatch match = Create(extraDefenders: 12);
        CampDefenseManager defense = Defense(match);
        AdvanceDecisions(match, 8);

        Vehicle defender = match.State.Map.Entities.OfType<Vehicle>().First(vehicle =>
            defense.AssignedPositions.TryGetValue(vehicle.Id, out DefensePosition position) &&
            position.SectorId >= 0);
        defender.ApplyDamage(defender.MaximumHitPoints / 5);

        AdvanceDecision(match);

        Assert.Contains(defense.ActiveThreats.Values, threat => threat.UnseenAttack is not null);
        Guid investigator = Assert.Single(defense.InvestigatingUnitIds);
        Assert.Contains(investigator, defense.AssignedUnitIds);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Keeps a defender that retreated from an overwhelmed approach in the reserve until it recovers.</summary>
    [Fact]
    public void RetreatedDefenderStaysInReserveUntilRecovered()
    {
        HeadlessMatch match = Create(extraDefenders: 12);
        CampDefenseManager defense = Defense(match);
        AdvanceDecisions(match, 8);

        Vehicle defender = match.State.Map.Entities.OfType<Vehicle>().First(vehicle =>
            defense.AssignedPositions.TryGetValue(vehicle.Id, out DefensePosition position) &&
            position.SectorId >= 0);
        int sectorId = defense.AssignedPositions[defender.Id].SectorId;
        DefenseSector sector = new(defense.AvailablePositions
            .Where(position => position.SectorId == sectorId).ToArray());
        for (int attacker = 0; attacker < 6; attacker++)
        {
            AddEnemyVehicle(match, sector.Center);
        }

        defender.ApplyDamage(defender.MaximumHitPoints * 45 / 100);
        AdvanceDecision(match);
        Assert.Contains(defender.Id, defense.RecoveringUnitIds);

        for (int decision = 0; decision < 12 && !defender.IsDestroyed; decision++)
        {
            Assert.Equal(DefensePositionKind.Reserve, defense.AssignedPositions[defender.Id].Kind);
            AdvanceDecision(match);
        }

        if (!defender.IsDestroyed)
        {
            defender.RestoreHitPoints(defender.MaximumHitPoints);
            AdvanceDecision(match);
            Assert.DoesNotContain(defender.Id, defense.RecoveringUnitIds);
        }

        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Sends a badly damaged defender to an operational repair bay.</summary>
    [Fact]
    public void RecoveringVehicleDrivesToARepairBay()
    {
        HeadlessMatch match = Create(extraDefenders: 12);
        CampDefenseManager defense = Defense(match);
        AdvanceDecisions(match, 8);

        BuildingDefinition definition = BuildingDefinitionCatalog.All.First(building => building.IsRepairBay);
        match.State.Map.AddEntity(new Building(AiGeometry.GetPosition(new Point(40, 40)),
            definition.MaximumHitPoints, ArgonPlayerId, definition.Id, definition.SpriteId)
        {
            State = StructureState.Operational,
        });
        Vehicle defender = match.State.Map.Entities.OfType<Vehicle>().First(vehicle =>
            defense.AssignedPositions.TryGetValue(vehicle.Id, out DefensePosition position) &&
            position.SectorId >= 0);
        defender.ApplyDamage(defender.MaximumHitPoints * 7 / 10);

        AdvanceDecisions(match, 2);

        Assert.Contains(defender.Id, defense.RecoveringUnitIds);
        Assert.NotEqual(RepairBayState.None, defender.RepairBayState);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Raises an early warning for a visible enemy that approaches from outside the camp.</summary>
    [Fact]
    public void ApproachingEnemyRaisesAnEarlyWarning()
    {
        HeadlessMatch match = Create(extraDefenders: 12);
        CampDefenseManager defense = Defense(match);
        AdvanceDecisions(match, 8);

        Point headquarters = Opening(match).Site!.HeadquartersAnchor;
        Vehicle enemy = AddEnemyVehicle(match, new Point(headquarters.X + 56, headquarters.Y));
        AdvanceDecision(match);
        Assert.DoesNotContain(defense.ActiveThreats.Values, threat =>
            threat.VisibleEnemies.Any(observed => observed.Id == enemy.Id));

        enemy.Position = AiGeometry.GetPosition(new Point(headquarters.X + 50, headquarters.Y));
        AdvanceDecision(match);

        Assert.Contains(defense.ActiveThreats.Values, threat =>
            threat.VisibleEnemies.Any(observed => observed.Id == enemy.Id));
        Assert.DoesNotContain(match.State.Map.Entities.OfType<MobileEntity>(), unit =>
            unit.OwnerId == ArgonPlayerId && unit.TargetEntityId == enemy.Id);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// Ignores an enemy that waits inside the camp radius but far beyond every approach, like the units of the
    /// nearby enemy camp on MLTI_02, until it moves toward the camp.
    /// </summary>
    [Fact]
    public void WaitingEnemyBeyondTheApproachesCountsOnlyOnceItApproaches()
    {
        HeadlessMatch match = Create(extraDefenders: 12);
        CampDefenseManager defense = Defense(match);
        AdvanceDecisions(match, 8);

        Point headquarters = Opening(match).Site!.HeadquartersAnchor;
        Point[] centers = [.. defense.AvailablePositions
            .Select(position => position.SectorId).Distinct()
            .Select(sectorId => Sector(defense, sectorId).Center)];
        Point waiting = Enumerable.Range(24, 14)
            .Select(offset => new Point(headquarters.X, headquarters.Y + offset))
            .First(tile => centers.All(center => Distance(tile, center) > 20));
        Vehicle enemy = AddEnemyVehicle(match, waiting);

        AdvanceDecisions(match, 3);

        Assert.DoesNotContain(defense.ActiveThreats.Values, threat =>
            threat.VisibleEnemies.Any(observed => observed.Id == enemy.Id));

        enemy.Position = AiGeometry.GetPosition(new Point(waiting.X, waiting.Y - 2));
        AdvanceDecision(match);

        Assert.Contains(defense.ActiveThreats.Values, threat =>
            threat.VisibleEnemies.Any(observed => observed.Id == enemy.Id));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Answers an unarmed intruder without pulling reinforcements to its approach.</summary>
    [Fact]
    public void UnarmedEnemyDrawsNoReinforcements()
    {
        HeadlessMatch match = Create(extraDefenders: 12);
        CampDefenseManager defense = Defense(match);
        AdvanceDecisions(match, 8);

        DefensePosition approach = defense.AvailablePositions.First(position =>
            position.Kind != DefensePositionKind.Reserve && position.Kind != DefensePositionKind.Support);
        Dictionary<int, int> before = defense.AssignedPositions.Values
            .GroupBy(position => position.SectorId)
            .ToDictionary(group => group.Key, group => group.Count());
        UnitDefinition definition = UnitDefinitionCatalog.Get(
            CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids).TankerDefinitionId);
        match.State.Map.AddEntity(new Vehicle(AiGeometry.GetPosition(approach.Anchor),
            definition.MaximumHitPoints, ArgonPlayerId + 1, definition.DefinitionId, definition.SpriteId));

        AdvanceDecisions(match, 3);

        Assert.NotEmpty(defense.ActiveThreats);
        foreach (int areaId in defense.ActiveThreats.Keys.Where(id => id >= 0))
        {
            int minimum = new DefenseSector(defense.AvailablePositions
                .Where(position => position.SectorId == areaId).ToArray()).Minimum;
            int after = defense.AssignedPositions.Values.Count(position => position.SectorId == areaId);
            Assert.True(after <= Math.Max(before.GetValueOrDefault(areaId), minimum),
                $"area={areaId} before={before.GetValueOrDefault(areaId)} after={after} minimum={minimum}");
        }

        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Prepares air defense when enemy aircraft were seen earlier, before any attack.</summary>
    [Fact]
    public void SeenAircraftLeadToAirDefenseProduction()
    {
        HeadlessMatch match = Create(HeadlessStartingForce.ProducersWithoutHeadquarters);
        ProductionDefinition airDefense = ProductionDefinitionCatalog.All
            .Where(product => product.Faction == GameSpriteFaction.Remnants &&
                product.Kind is (ProductionProductKind.Vehicle or ProductionProductKind.Infantry) &&
                CombatLoadoutResolver.TryResolve(product.DefinitionId, 0, out CombatDefinition? combat) &&
                CombatPower.CanDamageAir(combat))
            .OrderBy(product => product.Cost)
            .First();
        BuildingDefinition producerDefinition = BuildingDefinitionCatalog.Get(airDefense.ProducerDefinitionId);
        var producer = new Building(AiGeometry.GetPosition(new Point(50, 50)),
            producerDefinition.MaximumHitPoints, ArgonPlayerId,
            producerDefinition.Id, producerDefinition.SpriteId)
        {
            State = StructureState.Operational,
        };
        producer.RestoreUpgradeLevel(airDefense.RequiredUpgradeLevel);
        match.State.Map.AddEntity(producer);

        ProductionDefinition aircraftProduct = ProductionDefinitionCatalog.All.First(product =>
            product.Faction == GameSpriteFaction.Mechanoids &&
            product.Kind == ProductionProductKind.Aircraft &&
            CombatDefinitionCatalog.TryGet(product.DefinitionId, out CombatDefinition? combat) &&
            combat.IsArmed && combat.HasUsableRange);
        UnitDefinition aircraftDefinition = UnitDefinitionCatalog.Get(aircraftProduct.DefinitionId);
        var enemy = new Aircraft(AiGeometry.GetPosition(new Point(90, 90)),
            aircraftDefinition.MaximumHitPoints, ArgonPlayerId + 1,
            aircraftDefinition.DefinitionId, aircraftDefinition.SpriteId);
        enemy.EnterFlightState(AircraftFlightState.Flying);
        match.State.Map.AddEntity(enemy);

        var scope = new AiDecisionScope();
        var world = new AiWorldView(match.State,
            match.State.Production.Players[ArgonPlayerId], scope);
        var commands = new AiCommandIssuer(match.State, ArgonPlayerId,
            new AiCommandSequenceSource(), _ => true, 0, scope);
        var worldModel = new WorldModel();
        worldModel.Update(world);
        var context = new DecisionContext(world, commands, worldModel, []);
        Assert.Contains(worldModel.EnemyUnitTypes, type => type.DefinitionId == aircraftDefinition.DefinitionId);

        UnitCandidate? selected = CampDefenseProductionPlanner.Select(
            context, new Dictionary<int, CampSectorThreat>(), []).FirstOrDefault();

        Assert.NotNull(selected);
        Assert.True(CombatLoadoutResolver.TryResolve(selected.DefinitionId, 0, out CombatDefinition? selectedCombat));
        Assert.True(CombatPower.CanDamageAir(selectedCombat));
        Assert.True(world.CanStart(selected.DefinitionId));
        scope.Invalidate();
    }

    /// <summary>Sends gathered reserve defenders to an approach whose attackers need more defenders than its posts hold.</summary>
    /// <remarks>The attackers wait beyond the defenders' leash, so the support gathers and advances without a fight.</remarks>
    [Fact]
    public void StrongAttackDrawsGatheredReserveSupport()
    {
        HeadlessMatch match = Create(extraDefenders: 24);
        CampDefenseManager defense = Defense(match);
        AdvanceDecisions(match, 8);

        int sectorId = defense.AvailablePositions.First(position => position.SectorId >= 0).SectorId;
        DefenseSector sector = Sector(defense, sectorId);
        Point headquarters = Opening(match).Site!.HeadquartersAnchor;
        var siege = new Point(sector.Center.X + Math.Sign(sector.Center.X - headquarters.X) * 14,
            sector.Center.Y + Math.Sign(sector.Center.Y - headquarters.Y) * 14);
        for (int attacker = 0; attacker < 12; attacker++)
        {
            AddEnemyVehicle(match, siege);
        }

        AdvanceDecision(match);

        Assert.Equal(sectorId, defense.SupportedAreaId);
        Assert.False(defense.IsSupportAdvancing);
        Assert.DoesNotContain(sectorId, defense.AbandonedAreaIds);
        bool hasAdvanced = false;
        for (int decision = 0; decision < 30 && !hasAdvanced; decision++)
        {
            AdvanceDecision(match);
            hasAdvanced = defense.SupportedAreaId == sectorId && defense.IsSupportAdvancing &&
                defense.SupportingUnitIds.Count > 0;
        }

        Assert.True(hasAdvanced);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Gives up an approach whose attackers outmatch the whole camp and pulls its defenders back together.</summary>
    [Fact]
    public void HopelessAttackPullsTheApproachBackToTheInnerCamp()
    {
        HeadlessMatch match = Create(extraDefenders: 2);
        CampDefenseManager defense = Defense(match);
        AdvanceDecisions(match, 8);

        int sectorId = defense.AssignedPositions.Values.First(position => position.SectorId >= 0).SectorId;
        DefenseSector sector = Sector(defense, sectorId);
        for (int attacker = 0; attacker < 12; attacker++)
        {
            AddEnemyVehicle(match, sector.Center);
        }

        AdvanceDecision(match);

        Assert.Contains(sectorId, defense.AbandonedAreaIds);
        Assert.DoesNotContain(defense.AssignedPositions.Values, position => position.SectorId == sectorId);
        Assert.Null(defense.SupportedAreaId);

        AdvanceDecisions(match, 3);

        Assert.DoesNotContain(defense.AssignedPositions.Values, position => position.SectorId == sectorId);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Lets a recovering defender fight an intruder of the inner camp close to it.</summary>
    /// <remarks>Only a unit that can heal recovers, so the defender is a vehicle.</remarks>
    [Fact]
    public void RecoveringDefenderFightsANearbyIntruder()
    {
        HeadlessMatch match = Create(extraDefenders: 1);
        CampDefenseManager defense = Defense(match);
        AdvanceDecisions(match, 8);

        MobileEntity defender = match.State.Map.Entities.OfType<Vehicle>()
            .First(unit => defense.AssignedUnitIds.Contains(unit.Id));
        defender.ApplyDamage(defender.MaximumHitPoints * 7 / 10);
        AdvanceDecisions(match, 15);
        Assert.Contains(defender.Id, defense.RecoveringUnitIds);
        Assert.Equal(CampThreatTracker.InnerAreaId, defense.AssignedPositions[defender.Id].SectorId);

        Assert.True(CombatLoadoutResolver.TryResolve(defender.DefinitionId, 0, out CombatDefinition? combat));
        int reach = combat.MaximumRangeInPixels / CombatDefinition.PixelsPerTile + 2;
        Point headquarters = Opening(match).Site!.HeadquartersAnchor;
        Point intrusion = defense.AvailablePositions
            .OrderBy(position => Distance(position.Anchor, headquarters))
            .First().Anchor;
        DefensePosition standby = defense.AvailablePositions.First(position =>
            position.SectorId == CampThreatTracker.InnerAreaId &&
            Distance(position.Anchor, intrusion) > reach && Distance(position.Anchor, intrusion) <= 10);
        defender.Position = AiGeometry.GetPosition(standby.Anchor);
        Vehicle enemy = AddEnemyVehicle(match, intrusion);

        AdvanceDecisions(match, 2);

        Assert.True(defense.ActiveThreats.ContainsKey(CampThreatTracker.InnerAreaId));
        Assert.Equal(enemy.Id, defender.TargetEntityId);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Sends a defender that can hit aircraft to an approach that aircraft and ground forces attack together.</summary>
    /// <remarks>The air defenders wait at the far side of the camp, so ground defenders would be nearer.</remarks>
    [Fact]
    public void MixedAttackDrawsAnAirDefenderToTheApproach()
    {
        HeadlessMatch match = Create(extraDefenders: 6, airDefenders: 2);
        CampDefenseManager defense = Defense(match);
        AdvanceDecisions(match, 8);

        MobileEntity[] airDefenders = [.. match.State.Map.Entities.OfType<MobileEntity>().Where(unit =>
            unit.OwnerId == ArgonPlayerId &&
            CombatLoadoutResolver.TryResolve(unit.DefinitionId, 0, out CombatDefinition? combat) &&
            CombatPower.CanDamageAir(combat))];
        Assert.NotEmpty(airDefenders);
        int sectorId = defense.AvailablePositions
            .Select(position => position.SectorId)
            .Where(id => id >= 0)
            .Distinct()
            .Where(id => !airDefenders.Any(unit =>
                defense.AssignedPositions.TryGetValue(unit.Id, out DefensePosition post) && post.SectorId == id))
            .OrderByDescending(id => airDefenders.Min(unit =>
                Distance(AiGeometry.GetTile(unit.Position), Sector(defense, id).Center)))
            .First();
        DefenseSector sector = Sector(defense, sectorId);
        Point[] farPosts = [.. defense.AvailablePositions
            .OrderByDescending(position => Distance(position.Anchor, sector.Center))
            .Select(position => position.Anchor)];
        for (int index = 0; index < airDefenders.Length; index++)
        {
            airDefenders[index].Position = AiGeometry.GetPosition(farPosts[index]);
        }

        AddEnemyVehicle(match, sector.Center);
        ProductionDefinition aircraftProduct = ProductionDefinitionCatalog.All.First(product =>
            product.Faction == GameSpriteFaction.Mechanoids &&
            product.Kind == ProductionProductKind.Aircraft &&
            CombatDefinitionCatalog.TryGet(product.DefinitionId, out CombatDefinition? combat) &&
            combat.IsArmed && combat.HasUsableRange);
        UnitDefinition aircraftDefinition = UnitDefinitionCatalog.Get(aircraftProduct.DefinitionId);
        var aircraft = new Aircraft(AiGeometry.GetPosition(sector.Center),
            aircraftDefinition.MaximumHitPoints, ArgonPlayerId + 1,
            aircraftDefinition.DefinitionId, aircraftDefinition.SpriteId);
        match.State.Map.AddEntity(aircraft);
        for (int decision = 0; decision < 3; decision++)
        {
            aircraft.EnterFlightState(AircraftFlightState.Flying);
            AdvanceDecision(match);
        }

        Assert.True(defense.ActiveThreats.TryGetValue(sectorId, out CampSectorThreat? threat));
        Assert.True(threat.AirPower > 0);
        Assert.Contains(match.State.Map.Entities.OfType<MobileEntity>(), unit =>
            defense.AssignedPositions.TryGetValue(unit.Id, out DefensePosition post) && post.SectorId == sectorId &&
            CombatLoadoutResolver.TryResolve(unit.DefinitionId, 0, out CombatDefinition? combat) &&
            CombatPower.CanDamageAir(combat));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Focuses the defenders on the enemy that is closest to death rather than on the nearest one.</summary>
    [Fact]
    public void DefendersFocusOnABadlyDamagedEnemy()
    {
        HeadlessMatch match = Create(extraDefenders: 12);
        CampDefenseManager defense = Defense(match);
        AdvanceDecisions(match, 8);

        int sectorId = defense.AssignedPositions.Values.First(position => position.SectorId >= 0).SectorId;
        DefenseSector sector = Sector(defense, sectorId);
        Point headquarters = Opening(match).Site!.HeadquartersAnchor;
        var outward = new Point(Math.Sign(sector.Center.X - headquarters.X), Math.Sign(sector.Center.Y - headquarters.Y));
        AddEnemyVehicle(match, sector.Center);
        Vehicle damaged = AddEnemyVehicle(match,
            new Point(sector.Center.X + outward.X * 3, sector.Center.Y + outward.Y * 3));
        damaged.ApplyDamage(damaged.MaximumHitPoints * 8 / 10);

        AdvanceDecisions(match, 2);

        Assert.Contains(match.State.Map.Entities.OfType<MobileEntity>(), unit =>
            unit.OwnerId == ArgonPlayerId && unit.TargetEntityId == damaged.Id);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Gets the camp defense manager of the Argon player.</summary>
    private static CampDefenseManager Defense(HeadlessMatch match) =>
        Player(match).Commander.Managers.OfType<CampDefenseManager>().Single();

    /// <summary>Builds the sector of one camp area from the prepared positions.</summary>
    private static DefenseSector Sector(CampDefenseManager defense, int sectorId) =>
        new([.. defense.AvailablePositions.Where(position => position.SectorId == sectorId)]);

    /// <summary>Advances the match by several Argon decisions.</summary>
    private static void AdvanceDecisions(HeadlessMatch match, int count)
    {
        for (int decision = 0; decision < count; decision++)
        {
            AdvanceDecision(match);
        }
    }

    /// <summary>Adds an enemy light assault vehicle at a tile.</summary>
    private static Vehicle AddEnemyVehicle(HeadlessMatch match, Point tile)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(
            CampBuildingSet.Resolve(GameSpriteFaction.Remnants).LightAssaultVehicleDefinitionId);
        var enemy = new Vehicle(AiGeometry.GetPosition(tile), definition.MaximumHitPoints,
            ArgonPlayerId + 1, definition.DefinitionId, definition.SpriteId);
        match.State.Map.AddEntity(enemy);
        return enemy;
    }

    /// <summary>Gets the Chebyshev distance between two tiles.</summary>
    private static int Distance(Point first, Point second) =>
        Math.Max(Math.Abs(first.X - second.X), Math.Abs(first.Y - second.Y));
}
