/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Knowledge;
using GameCoreLib.Headless;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Verifies the defense points and the threat at home.</summary>
public sealed class HomeDefenseTests
{
    /// <summary>Puts the only defense point into the cliff gap and the back of the camp away from it.</summary>
    [Fact]
    public void TheCliffGapIsTheDefensePoint()
    {
        HeadlessMatch match = HeliumTestMatch.Create(startingForce: HeadlessStartingForce.DeployedBase, map: HeliumTestMap.Cliff);
        HeliumTestMatch.AdvanceDecision(match);
        HomeDefense home = HeliumTestMatch.Player(match).Brain.Home;

        Point point = Assert.Single(home.DefensePoints);
        Assert.Equal(HeliumTestMatch.CliffRow, point.Y);
        Assert.Contains(point.X, HeliumTestMatch.CliffGapColumns);
        Assert.Equal(point, home.GatheringPoint);
        Assert.True(home.BackPoint.Y < point.Y - 10);
        Assert.Equal(1, home.TechnicianTarget);
    }

    /// <summary>Names the movement bits that reach the enemy camp, and none without an enemy building.</summary>
    /// <param name="map">The terrain of the map.</param>
    /// <param name="startingForce">The starting force of both players.</param>
    /// <param name="expectedMask">The expected reach mask.</param>
    [Theory]
    [InlineData(HeliumTestMap.Open, HeadlessStartingForce.DeployedBase, 7)]
    [InlineData(HeliumTestMap.Cliff, HeadlessStartingForce.DeployedBase, 7)]
    [InlineData(HeliumTestMap.Divided, HeadlessStartingForce.DeployedBase, 2)]
    [InlineData(HeliumTestMap.Open, HeadlessStartingForce.Standard, 0)]
    public void TheReachMaskShowsWhoGetsToTheEnemyCamp(HeliumTestMap map, HeadlessStartingForce startingForce, int expectedMask)
    {
        HeadlessMatch match = HeliumTestMatch.Create(startingForce: startingForce, map: map);
        HeliumBrain brain = HeliumTestMatch.Player(match).Brain;
        while (brain.Situation?.CountOwn(brain.Roles!.Camp.HeadquartersDefinitionId) is null or 0)
        {
            HeliumTestMatch.AdvanceDecision(match);
        }

        HeliumTestMatch.AdvanceDecision(match);

        Assert.Equal(expectedMask, brain.Home.EnemyReachMask);
    }

    /// <summary>Allows buildings of priority 80 or less only after ten quiet seconds.</summary>
    [Fact]
    public void LowPriorityBuildingsWaitTenSeconds()
    {
        HeadlessMatch match = HeliumTestMatch.Create(startingForce: HeadlessStartingForce.DeployedBase);
        HeliumTestMatch.AdvanceDecision(match);
        HomeDefense home = HeliumTestMatch.Player(match).Brain.Home;
        int firstDecision = match.CurrentTick;
        Assert.False(home.AllowsLowPriorityBuildings);

        while (match.CurrentTick - firstDecision < HomeDefense.QuietTicksBeforeBuilding)
        {
            HeliumTestMatch.AdvanceDecision(match);
        }

        Assert.True(home.AllowsLowPriorityBuildings);
    }
}
