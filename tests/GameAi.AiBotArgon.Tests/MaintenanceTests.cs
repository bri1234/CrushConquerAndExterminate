/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/


using GameAi.AiBotArgon.Managers.CampDefense;
using GameAi.AiBotArgon.Managers.Maintenance;
using GameAi.AiBotArgon.Managers.Strategy;
using GameAi.BuildingPlacement.Common;
using GameCoreLib;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;
using static GameAi.AiBotArgon.Tests.ArgonTestMatch;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Verifies the maintenance: technicians repair buildings, a repair bay repairs vehicles.</summary>
public sealed class MaintenanceTests
{
    /// <summary>The enemy start, which a ring of rock keeps out of the army's reach.</summary>
    private static readonly Point EnemyStart = new(100, 100);

    /// <summary>The armed droid a technology bunker may release.</summary>
    private const int WatchDroidId = 150;

    /// <summary>A power station at half health gets a technician and regains most of its hit points.</summary>
    [Fact]
    public void DamagedPowerStationIsRepaired()
    {
        HeadlessMatch match = Create(isRock: IsWallAroundEnemy);
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        AdvanceUntil(match, () => Opening(match).IsCompleted, 75000);
        Building station = match.State.Map.Entities.OfType<Building>().First(building =>
            building.OwnerId == ArgonPlayerId && building.DefinitionId == camp.PowerStationDefinitionId &&
            building.State == StructureState.Operational);
        int technicians = Technicians(match, camp);
        station.ApplyDamage(station.MaximumHitPoints / 2);

        AdvanceUntil(match, () => station.HitPoints * 100 >= station.MaximumHitPoints * 85, match.CurrentTick + 2400);

        Assert.Equal(technicians - 1, Technicians(match, camp));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>After the opening, the camp builds a repair bay, and a badly damaged vehicle recovers there.</summary>
    [Fact]
    public void RecoveringVehicleIsRepairedAtTheRepairBay()
    {
        HeadlessMatch match = Create(isRock: IsWallAroundEnemy);
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        AdvanceUntil(match, () => Opening(match).IsCompleted, 75000);
        match.State.Production.Players[ArgonPlayerId].AddResources(5000);
        AdvanceUntil(match, () => match.State.Map.Entities.OfType<Building>().Any(building =>
            building.OwnerId == ArgonPlayerId && building.DefinitionId == camp.RepairBayDefinitionId &&
            building.State == StructureState.Operational), match.CurrentTick + 6000);

        CampDefenseManager defense = Defense(match);
        Vehicle vehicle = match.State.Map.Entities.OfType<Vehicle>()
            .Where(unit => defense.AssignedUnitIds.Contains(unit.Id))
            .OrderBy(unit => unit.Id)
            .First();
        vehicle.ApplyDamage(vehicle.MaximumHitPoints * 7 / 10);
        AdvanceDecision(match);
        AdvanceDecision(match);
        Assert.Contains(vehicle.Id, defense.RecoveringUnitIds);

        AdvanceUntil(match, () => !defense.RecoveringUnitIds.Contains(vehicle.Id), match.CurrentTick + 2400);

        Assert.True(vehicle.HitPoints * 100 >= vehicle.MaximumHitPoints * 80);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// The camp keeps two repair bays, and six badly damaged vehicles all leave recovery repaired within 2 min, which one
    /// bay alone does not manage.
    /// </summary>
    [Fact]
    public void SixRecoveringVehiclesAreRepairedWithinTwoMinutes()
    {
        HeadlessMatch match = Create(isRock: IsWallAroundEnemy, extraDefenders: 6);
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        AdvanceUntil(match, () => Opening(match).IsCompleted, 75000);
        match.State.Production.Players[ArgonPlayerId].AddResources(5000);
        AdvanceUntil(match, () => match.State.Map.Entities.OfType<Building>().Count(building =>
            building.OwnerId == ArgonPlayerId && building.DefinitionId == camp.RepairBayDefinitionId &&
            building.State == StructureState.Operational) == CampStandard.RepairBays, match.CurrentTick + 9000);

        CampDefenseManager defense = Defense(match);
        Vehicle[] vehicles = [.. match.State.Map.Entities.OfType<Vehicle>()
            .Where(unit => defense.AssignedUnitIds.Contains(unit.Id))
            .OrderBy(unit => unit.Id)
            .Take(6)];
        Assert.Equal(6, vehicles.Length);
        foreach (Vehicle vehicle in vehicles)
        {
            vehicle.ApplyDamage(vehicle.MaximumHitPoints * 7 / 10);
        }

        AdvanceDecision(match);
        AdvanceDecision(match);
        Assert.All(vehicles, vehicle => Assert.Contains(vehicle.Id, defense.RecoveringUnitIds));

        AdvanceUntil(match, () => vehicles.All(vehicle => !defense.RecoveringUnitIds.Contains(vehicle.Id)),
            match.CurrentTick + 2 * 60 * GameRules.TicksPerSecond);
        Assert.All(vehicles, vehicle => Assert.True(vehicle.HitPoints * 100 >= vehicle.MaximumHitPoints * 80));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Infantry that cannot heal stays fit for the frontline however damaged it is.</summary>
    [Fact]
    public void DamagedInfantryThatCannotHealIsNotParked()
    {
        HeadlessMatch match = Create(isRock: IsWallAroundEnemy);
        AdvanceUntil(match, () => Opening(match).IsCompleted, 75000);
        CampDefenseManager defense = Defense(match);
        Infantry infantry = match.State.Map.Entities.OfType<Infantry>()
            .Where(unit => defense.AssignedUnitIds.Contains(unit.Id) && unit.VeteranRank == 0)
            .OrderBy(unit => unit.Id)
            .First();
        infantry.ApplyDamage(infantry.MaximumHitPoints * 7 / 10);

        for (int decision = 0; decision < 5; decision++)
        {
            AdvanceDecision(match);
            Assert.DoesNotContain(infantry.Id, defense.RecoveringUnitIds);
        }

        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>After the opening, maintenance orders technicians again when fewer than two are left.</summary>
    [Fact]
    public void LostTechniciansAreReplaced()
    {
        HeadlessMatch match = Create(isRock: IsWallAroundEnemy);
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        AdvanceUntil(match, () => Opening(match).IsCompleted, 75000);
        foreach (Infantry technician in match.State.Map.Entities.OfType<Infantry>()
            .Where(unit => unit.OwnerId == ArgonPlayerId && unit.DefinitionId == camp.TechnicianDefinitionId)
            .OrderBy(unit => unit.Id)
            .ToArray())
        {
            match.State.Map.RemoveEntity(technician);
        }

        AdvanceUntil(match, () => Technicians(match, camp) >= MaintenanceManager.KeptTechnicians,
            match.CurrentTick + 2400);

        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// A technology bunker 20 tiles from the camp gets a technician once the opening is complete, and the army claims
    /// the unit the bunker releases.
    /// </summary>
    [Fact]
    public void TechnicianTakesANearbyBunkerAndTheArmyClaimsTheReward()
    {
        var collector = new DecisionCollector();
        HeadlessMatch match = Create(observer: collector, isRock: IsWallAroundEnemy, bunkers: [new Point(40, 8)]);
        TechBunker bunker = match.State.Map.Entities.OfType<TechBunker>().Single();

        // The match's draw would release an unarmed air transport, which the army leaves alone.
        bunker.SelectReward(WatchDroidId);

        AdvanceUntil(match, () => bunker.IsOpened, 90000);
        AdvanceDecision(match);
        AdvanceDecision(match);

        Assert.Single(collector.Maintenance("EnterBunker"));
        // The starting force's infantry, which no factory produces either, is no reward.
        Assert.Single(collector.Combat("ClaimUnits"), record => record.Reason == "a technology bunker released a unit");
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Counts the own technicians maintenance owns.</summary>
    private static int Technicians(HeadlessMatch match, CampBuildingSet camp)
    {
        MaintenanceManager maintenance = Player(match).Commander.Managers.OfType<MaintenanceManager>().Single();
        return match.State.Map.Entities.OfType<Infantry>().Count(unit =>
            unit.DefinitionId == camp.TechnicianDefinitionId && maintenance.AssignedUnitIds.Contains(unit.Id));
    }

    /// <summary>Gets the camp defense of the Argon player.</summary>
    private static CampDefenseManager Defense(HeadlessMatch match) =>
        Player(match).Commander.Managers.OfType<CampDefenseManager>().Single();

    /// <summary>Selects a ring of rock around the enemy start.</summary>
    private static bool IsWallAroundEnemy(Point tile) =>
        Math.Max(Math.Abs(tile.X - EnemyStart.X), Math.Abs(tile.Y - EnemyStart.Y)) is >= 10 and <= 14;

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
