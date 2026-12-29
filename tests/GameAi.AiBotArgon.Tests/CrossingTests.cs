/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon.Managers.Combat;
using GameAi.AiBotArgon.Managers.Units;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Entity;
using GameCoreLib.Headless;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;
using static GameAi.AiBotArgon.Tests.ArgonTestMatch;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Verifies that the army reaches an enemy across water (milestone A9).</summary>
public sealed class CrossingTests
{
    /// <summary>
    /// A band of deep water divides both starts: the army plans its route across the water, gathers on its own shore,
    /// sends only amphibious units over, destroys the passive enemy and eliminates it.
    /// </summary>
    [Fact]
    public void AmphibiousArmyCrossesTheWaterAndEliminatesTheEnemy()
    {
        var collector = new DecisionCollector();
        HeadlessMatch match = Create(observer: collector, water: true);
        for (int decision = 0; decision < 3600 && !match.IsComplete; decision++)
        {
            AdvanceUntilDecided(match);
        }

        Assert.True(match.IsComplete, "The enemy across the water was not eliminated.");
        Assert.Equal([ArgonPlayerId], match.CreateResult().WinningPlayerIds);
        AiDecisionRecord[] crossings = [.. collector.Combat("PlanRoute")
            .Where(record => (bool)record.Values["crossesWater"]!)];
        Assert.NotEmpty(crossings);
        Assert.All(crossings, record => Assert.True(((Point)record.Values["staging"]!).Y < WaterRows[0],
            "The squad gathers beyond the water."));
        Assert.All(match.State.Map.Entities.OfType<MobileEntity>()
                .Where(unit => unit.OwnerId == ArgonPlayerId && !unit.IsDestroyed &&
                    AiGeometry.GetTile(unit.Position).Y > WaterRows[^1]),
            unit => Assert.True(UnitMovement.IsAmphibious(unit.DefinitionId), $"Unit {unit.DefinitionId} crossed."));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// After a route across the water, which the Ashborn's ground units cannot follow, a new goal on the army's own shore
    /// takes them again, although the army has no unit left from which to plan the new route.
    /// </summary>
    [Fact]
    public void GroundUnitsJoinAgainForAGoalOnTheirShore()
    {
        HeadlessMatch match = Create(argonFaction: GameSpriteFaction.Ashborn, extraDefenders: 24, water: true);
        CombatManager combat = Player(match).Commander.Managers.OfType<CombatManager>().Single();
        for (int decision = 0; decision < 20; decision++)
        {
            AdvanceDecision(match);
        }

        combat.SetAttackTarget(new Point(100, 100));
        AdvanceDecision(match);
        Assert.True(combat.CrossesWater);
        Assert.Empty(combat.AssignedUnitIds);

        var shore = new Point(50, 45);
        combat.SetAttackTarget(shore);
        AdvanceDecision(match);
        AdvanceDecision(match);

        Assert.Equal(shore, combat.Route?.Target);
        Assert.False(combat.CrossesWater);
        Assert.NotEmpty(combat.AssignedUnitIds);
    }

    /// <summary>Advances one think interval, stopping early when the match is decided.</summary>
    private static void AdvanceUntilDecided(HeadlessMatch match)
    {
        for (int tick = 0; tick < Player(match).Profile.ThinkIntervalTicks && !match.IsComplete; tick++)
        {
            match.AdvanceTick();
        }
    }
}
