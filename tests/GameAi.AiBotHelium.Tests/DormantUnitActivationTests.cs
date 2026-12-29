/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Military;
using GameCoreLib.Ai;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using Xunit;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Verifies waiting inventory, activation deadlines, and optional enemy-sight activation.</summary>
public sealed class DormantUnitActivationTests
{
    /// <summary>The deadline and the optional sight trigger independently release a waiting unit.</summary>
    [Theory]
    [InlineData(0, false, false, true)]
    [InlineData(100, false, true, false)]
    [InlineData(100, true, true, true)]
    [InlineData(100, true, false, false)]
    public void UnitActivatesOnlyWhenItsConditionIsMet(int deadline, bool wakeOnSight, bool enemyInSight, bool expected)
    {
        var scenario = new BunkerTestScenario(0);
        MobileEntity unit = scenario.AddUnit(53, 1, 8, 8, 53);
        unit.SetDormant(deadline, wakeOnSight);
        int sight = CombatDefinitionCatalog.Get(53).SightRangeInTiles;
        scenario.AddUnit(53, 2, 8 + sight + (enemyInSight ? 0 : 1), 8, 200);
        AiWorldView world = PrototypeTestScenario.World(scenario.State);
        var (issuer, commands) = PrototypeTestScenario.Issuer(scenario.State, new AiCommandSequenceSource());
        DormantUnitActivation.Run(world, issuer, world.CreateMapSnapshot(ignoreFogOfWar: true));
        Assert.Equal(expected ? 1 : 0, commands.Count);
        Assert.DoesNotContain(scenario.Observe().Situation.OwnUnits, candidate => candidate.Id == unit.Id);
        if (expected)
        {
            GameCommand command = Assert.Single(commands);
            Assert.Equal(GameCommandKind.ActivateUnit, command.Kind);
            Assert.Equal(unit.Id, command.UnitId);
            scenario.State.ApplyTick(1, commands);
            Assert.Contains(scenario.Observe().Situation.OwnUnits, candidate => candidate.Id == unit.Id);
        }
    }

    /// <summary>Only the available command budget is spent; remaining due units stay dormant for the next decision.</summary>
    [Fact]
    public void ActivationRespectsCommandBudget()
    {
        var scenario = new BunkerTestScenario(0);
        scenario.Technician.SetDormant(0);
        MobileEntity jeep = scenario.AddUnit(53, 1, 8, 8, 53);
        jeep.SetDormant(0);
        AiWorldView world = PrototypeTestScenario.World(scenario.State);
        var (issuer, commands) = PrototypeTestScenario.Issuer(scenario.State, new AiCommandSequenceSource(), budget: 1);
        DormantUnitActivation.Run(world, issuer, world.CreateMapSnapshot(ignoreFogOfWar: true));
        Assert.Single(commands);
        scenario.State.ApplyTick(1, commands);
        Assert.Single(scenario.State.Map.Entities.OfType<MobileEntity>(), unit => unit.OwnerId == 1 && unit.IsDormant);
    }
}
