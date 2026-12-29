/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Knowledge;
using GameCoreLib.Combat;
using GameCoreLib.Headless;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Verifies the facts Helium collects in headless matches against a passive opponent.</summary>
public sealed class SituationTests
{
    /// <summary>Counts the own inventory and sums the armed enemies at the start of a match.</summary>
    [Fact]
    public void TheFirstDecisionSeesTheStartingForces()
    {
        HeadlessMatch match = HeliumTestMatch.Create();
        HeliumTestMatch.AdvanceDecision(match);
        HeliumBrain brain = HeliumTestMatch.Player(match).Brain;
        Assert.NotNull(brain.Situation);
        Situation situation = brain.Situation;
        Assert.NotNull(brain.Roles);
        HeliumRoles roles = brain.Roles;

        Assert.Equal(1, situation.CountOwn(roles.Camp.MobileHeadquartersDefinitionId));
        Assert.Equal(2, situation.EnemyCombatantCount);
        Assert.True(situation.EnemyForces.GetHitPoints(DamageClass.Infantry) > 0);
        Assert.True(situation.EnemyForces.GetDamage(DamageClass.Infantry) > situation.EnemyForces.GetDamage(DamageClass.Aircraft));
        Assert.Equal(0, situation.EnemyAircraftCount);
        Assert.False(situation.HasEnemyBuildings);
        Assert.Equal(80, situation.EnemyWeightPercent);
        Assert.Equal(0, situation.PassiveIncomeValue);
    }

    /// <summary>Puts own units into the friendly profile and enemy units into the hostile profile of their regions.</summary>
    [Fact]
    public void RegionProfilesSeparateFriendAndFoe()
    {
        HeadlessMatch match = HeliumTestMatch.Create(startingForce: HeadlessStartingForce.DeployedBase, map: HeliumTestMap.Divided);
        HeliumTestMatch.AdvanceDecision(match);
        HeliumBrain brain = HeliumTestMatch.Player(match).Brain;
        Assert.NotNull(brain.Situation);
        Situation situation = brain.Situation;
        Assert.NotNull(brain.Regions);
        RegionGraph regions = brain.Regions;

        int ownRegion = regions.GetRegionId(situation.OwnStructures[0].Position);
        int enemyRegion = regions.GetRegionId(situation.EnemyStructures[0].Position);

        Assert.NotEqual(ownRegion, enemyRegion);
        Assert.True(situation.GetFriendlyProfile(ownRegion).HitPointSum > 0);
        Assert.Equal(0, situation.GetHostileProfile(ownRegion).HitPointSum);
        Assert.True(situation.GetHostileProfile(enemyRegion).HitPointSum > 0);
        Assert.Equal(0, situation.GetFriendlyProfile(enemyRegion).HitPointSum);
        Assert.True(situation.HasEnemyBuildings);
        Assert.True(situation.HasEnemyBuildingsIn(enemyRegion));
        Assert.False(situation.HasEnemyBuildingsIn(ownRegion));
        Assert.Contains(regions.GetEdges(ownRegion), edge => edge.NeighborRegionId == enemyRegion && edge.MovementMask == 2);
    }

    /// <summary>Prepares and thinks without failures for every faction, also against itself.</summary>
    /// <param name="faction">Helium's faction.</param>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void HeliumThinksWithoutFailures(GameSpriteFaction faction)
    {
        HeadlessMatch match = HeliumTestMatch.Create(heliumFaction: faction, opponentFaction: faction, heliumOpponent: true);
        for (int decision = 0; decision < 20; decision++)
        {
            HeliumTestMatch.AdvanceDecision(match);
        }

        Assert.Empty(match.CreateResult().AiFailures);
        Assert.All(match.ComputerPlayers.OfType<HeliumPlayerAi>(), player => Assert.NotNull(player.Brain.Situation));
    }
}
