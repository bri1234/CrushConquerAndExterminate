/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Knowledge;
using GameAi.AiBotHelium.Military;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using Xunit;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Verifies that merged squads use their combined forces and movement capabilities immediately.</summary>
public sealed class SquadMergeTests
{
    /// <summary>Reevaluates a mixed squad before it can target an enemy across infantry-only terrain.</summary>
    /// <param name="vehicleRetreats">Whether the vehicle squad is retreating.</param>
    /// <param name="infantryRetreats">Whether the infantry squad is retreating.</param>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void MergedSquadsImmediatelyUseCombinedForcesAndReach(bool vehicleRetreats, bool infantryRetreats)
    {
        var (scenario, infantry, vehicle) = CreateScenario();
        SquadRoster roster = scenario.Roster;
        Squad vehicles = Assert.IsType<Squad>(roster.FormSquad(roster.Reserve, [vehicle.Id]));
        Squad soldiers = Assert.IsType<Squad>(roster.FormSquad(roster.Reserve, [infantry.Id]));
        vehicles.ThreatValue = 10;
        int expectedDamage = vehicles.Forces.DamageSum + soldiers.Forces.DamageSum;
        int expectedHitPoints = vehicles.Forces.HitPointSum + soldiers.Forces.HitPointSum;
        Assert.NotNull(soldiers.TargetId);
        Assert.Null(vehicles.TargetId);
        if (vehicleRetreats)
        {
            vehicles.State = SquadState.Retreating;
            roster.Retreat(vehicles);
        }

        if (infantryRetreats)
        {
            soldiers.State = SquadState.Retreating;
            roster.Retreat(soldiers);
        }

        var (situation, regions) = scenario.Observe();

        Assert.Equal(2, soldiers.Count);
        Assert.Equal(expectedDamage, soldiers.Forces.DamageSum);
        Assert.Equal(expectedHitPoints, soldiers.Forces.HitPointSum);
        Assert.Equal(1, soldiers.CommonMovementMask);
        Assert.Equal(5, soldiers.AnyMovementMask);
        Assert.Null(soldiers.TargetId);
        var search = new RegionSearch(regions, regionId => situation.GetHostileProfile(regionId).DamageSum, new Random(4711));
        Assert.Null(search.Find(soldiers.MainRegionId, soldiers.CommonMovementMask, situation.HasEnemyBuildingsIn));
    }

    /// <summary>Refreshes the reserve both during homecoming upkeep and when a squad returns directly.</summary>
    /// <param name="duringUpkeep">Whether the retreat is finished by the next roster update.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReturningSquadImmediatelyUpdatesTheReserve(bool duringUpkeep)
    {
        var (scenario, _, vehicle) = CreateScenario();
        SquadRoster roster = scenario.Roster;
        Squad returning = Assert.IsType<Squad>(roster.FormSquad(roster.Reserve, [vehicle.Id]));
        int expectedDamage = roster.Reserve.Forces.DamageSum + returning.Forces.DamageSum;
        int expectedHitPoints = roster.Reserve.Forces.HitPointSum + returning.Forces.HitPointSum;

        if (duringUpkeep)
        {
            returning.State = SquadState.Retreating;
            roster.Retreat(returning);
            scenario.Observe();
        }
        else
        {
            roster.ReturnToReserve(returning);
        }

        Assert.Empty(roster.ActiveSquads);
        Assert.Empty(roster.RetreatingSquads);
        Assert.Equal(2, roster.Reserve.Count);
        Assert.Equal(expectedDamage, roster.Reserve.Forces.DamageSum);
        Assert.Equal(expectedHitPoints, roster.Reserve.Forces.HitPointSum);
        Assert.Equal(1, roster.Reserve.CommonMovementMask);
        Assert.Null(roster.Reserve.TargetId);
    }

    /// <summary>Places infantry and a jeep at home, with the enemy headquarters beyond a forest band.</summary>
    /// <returns>The measured scenario and its two combat units.</returns>
    private static (BunkerTestScenario Scenario, MobileEntity Infantry, MobileEntity Vehicle) CreateScenario()
    {
        var scenario = new BunkerTestScenario(reserveCount: 0);
        for (int column = 0; column < scenario.State.Map.WidthInTiles; column++)
        {
            for (int row = 32; row <= 35; row++)
            {
                scenario.State.Map.Tiles[column, row].Terrain = TerrainAttribute.Trees;
            }
        }

        MobileEntity infantry = scenario.AddUnit(6, 1, 10, 18, 201);
        MobileEntity vehicle = scenario.AddUnit(53, 1, 12, 18, 202);
        scenario.Observe();
        return (scenario, infantry, vehicle);
    }
}
